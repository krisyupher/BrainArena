using BrainArena.Application.Common;
using BrainArena.Application.Store;
using BrainArena.Application.Abstractions;
using BrainArena.Application.Tests.Fakes;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Tests.Store;

public class StoreServiceTests
{
    private static (StoreService Service, FakeStoreRepository Repository, FakePaymentGateway Payments) Build(bool completesImmediately = true)
    {
        var repository = new FakeStoreRepository();
        var payments = new FakePaymentGateway { CompletesImmediately = completesImmediately };
        return (new StoreService(repository, payments, TimeProvider.System), repository, payments);
    }

    [Fact]
    public async Task Catalog_ListsProductsAndReportsOwnershipPerUser()
    {
        var (service, _, _) = Build();
        var buyer = Guid.NewGuid();
        await service.PurchaseAsync(buyer, "flash-arithmetic");

        var catalog = await service.GetCatalogAsync(buyer);

        Assert.Equal(2, catalog.Products.Count);
        Assert.True(catalog.Products.Single(p => p.Key == "flash-arithmetic").Owned);
        Assert.False(catalog.Products.Single(p => p.Key == "equations").Owned);
        Assert.Equal("Simulated", catalog.PaymentMode);
    }

    [Fact]
    public async Task Catalog_ForAnonymousVisitors_OwnsNothing()
    {
        var (service, _, _) = Build();

        var catalog = await service.GetCatalogAsync(null);

        Assert.All(catalog.Products, p => Assert.False(p.Owned));
    }

    [Fact]
    public async Task Purchase_IsIdempotent()
    {
        var (service, repository, _) = Build();
        var buyer = Guid.NewGuid();

        await service.PurchaseAsync(buyer, "equations");
        var again = await service.PurchaseAsync(buyer, "equations");

        Assert.Equal("Completed", again.Status);
        Assert.Equal(1, repository.PurchaseCount);
    }

    [Fact]
    public async Task Purchase_UnknownProduct_Is404()
    {
        var (service, _, _) = Build();

        var exception = await Assert.ThrowsAsync<AppException>(() => service.PurchaseAsync(Guid.NewGuid(), "nope"));

        Assert.Equal(404, exception.StatusCode);
    }

    [Fact]
    public async Task EnsureCanHost_RefusesAStoreModeWithoutPurchase()
    {
        var (service, _, _) = Build();

        var exception = await Assert.ThrowsAsync<AppException>(
            () => service.EnsureCanHostAsync(Guid.NewGuid(), "flash-arithmetic"));

        Assert.Equal(403, exception.StatusCode);
        Assert.Contains("Suma rápida", exception.Message);
    }

    [Fact]
    public async Task EnsureCanHost_AllowsAfterPurchase()
    {
        var (service, _, _) = Build();
        var buyer = Guid.NewGuid();
        await service.PurchaseAsync(buyer, "flash-arithmetic");

        await service.EnsureCanHostAsync(buyer, "flash-arithmetic");
    }

    [Fact]
    public async Task EnsureCanHost_IsOwnershipOnlyForTheSameProduct()
    {
        var (service, _, _) = Build();
        var buyer = Guid.NewGuid();
        await service.PurchaseAsync(buyer, "flash-arithmetic");

        await Assert.ThrowsAsync<AppException>(() => service.EnsureCanHostAsync(buyer, "equations"));
    }

    [Fact]
    public async Task EnsureCanHost_NonStoreModesAreAlwaysAllowed()
    {
        var (service, _, _) = Build();

        await service.EnsureCanHostAsync(Guid.NewGuid(), "multiple-choice");
        await service.EnsureCanHostAsync(Guid.NewGuid(), "calculation");
    }

    [Fact]
    public async Task RealPayment_StaysPendingUntilTheProviderConfirms()
    {
        var (service, _, payments) = Build(completesImmediately: false);
        var buyer = Guid.NewGuid();

        var result = await service.PurchaseAsync(buyer, "equations");

        Assert.Equal("Pending", result.Status);
        Assert.Equal("https://pay.example/checkout/1", result.CheckoutUrl);
        Assert.Equal(1, payments.CheckoutCount);
        await Assert.ThrowsAsync<AppException>(() => service.EnsureCanHostAsync(buyer, "equations"));
    }

    [Fact]
    public async Task ApprovedWebhook_GrantsTheProductOnce()
    {
        var (service, repository, payments) = Build(completesImmediately: false);
        var buyer = Guid.NewGuid();
        await service.PurchaseAsync(buyer, "equations");
        var purchaseId = await PendingPurchaseIdAsync(repository, buyer, "equations");
        payments.Payment = new PaymentStatusDto("pay-1", purchaseId.ToString(), Approved: true, AmountCop: 14900);

        var first = await service.HandlePaymentWebhookAsync(new PaymentWebhookRequest("payment", "pay-1", "ts=1,v1=x", "req-1"));
        var second = await service.HandlePaymentWebhookAsync(new PaymentWebhookRequest("payment", "pay-1", "ts=1,v1=x", "req-2"));

        Assert.Equal(PaymentWebhookOutcome.Processed, first);
        Assert.Equal(PaymentWebhookOutcome.Processed, second);
        await service.EnsureCanHostAsync(buyer, "equations");
        Assert.Equal("pay-1", (await repository.GetPurchaseByIdAsync(purchaseId))!.ExternalPaymentId);
    }

    [Fact]
    public async Task Webhook_WithAnInvalidSignature_IsRejected()
    {
        var (service, _, payments) = Build(completesImmediately: false);
        payments.Authentic = false;

        var outcome = await service.HandlePaymentWebhookAsync(new PaymentWebhookRequest("payment", "pay-1", "ts=1,v1=forged", "req-1"));

        Assert.Equal(PaymentWebhookOutcome.Unauthorized, outcome);
    }

    [Fact]
    public async Task Webhook_ForARejectedPayment_GrantsNothing()
    {
        var (service, repository, payments) = Build(completesImmediately: false);
        var buyer = Guid.NewGuid();
        await service.PurchaseAsync(buyer, "equations");
        var purchaseId = await PendingPurchaseIdAsync(repository, buyer, "equations");
        payments.Payment = new PaymentStatusDto("pay-2", purchaseId.ToString(), Approved: false, AmountCop: 14900);

        await service.HandlePaymentWebhookAsync(new PaymentWebhookRequest("payment", "pay-2", "ts=1,v1=x", "req-1"));

        await Assert.ThrowsAsync<AppException>(() => service.EnsureCanHostAsync(buyer, "equations"));
    }

    [Fact]
    public async Task Webhook_WithAWrongAmount_GrantsNothing()
    {
        var (service, repository, payments) = Build(completesImmediately: false);
        var buyer = Guid.NewGuid();
        await service.PurchaseAsync(buyer, "equations");
        var purchaseId = await PendingPurchaseIdAsync(repository, buyer, "equations");
        payments.Payment = new PaymentStatusDto("pay-3", purchaseId.ToString(), Approved: true, AmountCop: 100);

        await service.HandlePaymentWebhookAsync(new PaymentWebhookRequest("payment", "pay-3", "ts=1,v1=x", "req-1"));

        await Assert.ThrowsAsync<AppException>(() => service.EnsureCanHostAsync(buyer, "equations"));
    }

    [Fact]
    public async Task Webhook_ForAnotherTopic_IsIgnored()
    {
        var (service, _, payments) = Build(completesImmediately: false);

        var outcome = await service.HandlePaymentWebhookAsync(new PaymentWebhookRequest("merchant_order", "1", "ts=1,v1=x", "req-1"));

        Assert.Equal(PaymentWebhookOutcome.Ignored, outcome);
        Assert.Null(payments.Payment);
    }

    private static async Task<Guid> PendingPurchaseIdAsync(IStoreRepository repository, Guid buyer, string productKey)
    {
        var purchase = await repository.GetPurchaseAsync(buyer, productKey);
        return purchase!.Id;
    }
}
