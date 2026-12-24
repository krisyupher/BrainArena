using BrainArena.Application.Common;
using BrainArena.Application.Store;
using BrainArena.Application.Abstractions;
using BrainArena.Application.Tests.Fakes;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Tests.Store;

public class StoreServiceTests
{
    private static (StoreService Service, FakeStoreRepository Repository, FakePaymentGateway Payments) Build(
        bool completesImmediately = true, TimeProvider? clock = null)
    {
        var repository = new FakeStoreRepository();
        var payments = new FakePaymentGateway { CompletesImmediately = completesImmediately };
        return (new StoreService(repository, payments, clock ?? TimeProvider.System, new FreePlayOptions()), repository, payments);
    }

    [Fact]
    public async Task DisabledCheckout_PreservesOwnershipAndFreePlayWithoutCreatingPurchases()
    {
        var (service, repository, payments) = Build();
        var buyer = Guid.NewGuid();
        await service.PurchaseAsync(buyer, "flash-arithmetic");
        payments.Mode = "Disabled";

        var catalog = await service.GetCatalogAsync(buyer);
        Assert.Equal("Disabled", catalog.PaymentMode);
        Assert.True(catalog.Products.Single(p => p.Key == "flash-arithmetic").Owned);
        Assert.True(catalog.Products.Single(p => p.Key == "equations").FreeSecondsLeft > 0);
        var error = await Assert.ThrowsAsync<AppException>(() => service.PurchaseAsync(buyer, "equations"));
        Assert.Equal(503, error.StatusCode);
        Assert.Equal(1, repository.PurchaseCount);
        Assert.Equal(0, payments.CheckoutCount);
    }

    [Fact]
    public async Task EverythingFree_UnlocksAllProductsWithoutLimitsOrPurchases()
    {
        var repository = new FakeStoreRepository();
        var payments = new FakePaymentGateway();
        var service = new StoreService(repository, payments, new FixedClock(Now), new FreePlayOptions { EverythingFree = true });
        var player = Guid.NewGuid();
        repository.AddHostedMatch(player, Played("flash-arithmetic", Now.AddHours(-3), 60));

        foreach (var catalog in new[] { await service.GetCatalogAsync(player), await service.GetCatalogAsync(null) })
        {
            Assert.Equal("Free", catalog.PaymentMode);
            Assert.Equal(3, catalog.Products.Count);
            Assert.All(catalog.Products, p => Assert.True(p is { Owned: true, PriceCop: 0, FreeSecondsLeft: null }));
        }

        await service.EnsureCanHostRoomAsync(player, "flash-arithmetic");
        await service.EnsureOwnsGameAsync(player, "flash-arithmetic");

        var refused = await Assert.ThrowsAsync<AppException>(() => service.PurchaseAsync(player, "equations"));
        Assert.Equal(409, refused.StatusCode);
        Assert.Equal(0, repository.PurchaseCount);
        Assert.Equal(0, payments.CheckoutCount);
    }

    [Fact]
    public async Task Catalog_ListsProductsAndReportsOwnershipPerUser()
    {
        var (service, _, _) = Build();
        var buyer = Guid.NewGuid();
        await service.PurchaseAsync(buyer, "flash-arithmetic");

        var catalog = await service.GetCatalogAsync(buyer);

        Assert.Equal(3, catalog.Products.Count);
        Assert.True(catalog.Products.Single(p => p.Key == "flash-arithmetic").Owned);
        Assert.Equal("Game", catalog.Products.Single(p => p.Key == "flash-arithmetic").Kind);
        Assert.Equal("Theme", catalog.Products.Single(p => p.Key == "theme-neon").Kind);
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
    public async Task Theme_IsBoughtLikeAGame_AndNeverGatesHosting()
    {
        var (service, _, _) = Build();
        var buyer = Guid.NewGuid();

        var result = await service.PurchaseAsync(buyer, "theme-neon");

        Assert.Equal("Completed", result.Status);
        Assert.True((await service.GetCatalogAsync(buyer)).Products.Single(p => p.Key == "theme-neon").Owned);
        // A theme key is not a game mode: checking it as one must never refuse anything.
        await service.EnsureOwnsGameAsync(Guid.NewGuid(), "theme-neon");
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
    public async Task EnsureOwnsGame_RefusesAStoreModeWithoutPurchase()
    {
        var (service, _, _) = Build();

        var exception = await Assert.ThrowsAsync<AppException>(
            () => service.EnsureOwnsGameAsync(Guid.NewGuid(), "flash-arithmetic"));

        Assert.Equal(403, exception.StatusCode);
        Assert.Contains("Suma rápida", exception.Message);
    }

    [Fact]
    public async Task EnsureOwnsGame_AllowsAfterPurchase()
    {
        var (service, _, _) = Build();
        var buyer = Guid.NewGuid();
        await service.PurchaseAsync(buyer, "flash-arithmetic");

        await service.EnsureOwnsGameAsync(buyer, "flash-arithmetic");
    }

    [Fact]
    public async Task EnsureOwnsGame_IsOwnershipOnlyForTheSameProduct()
    {
        var (service, _, _) = Build();
        var buyer = Guid.NewGuid();
        await service.PurchaseAsync(buyer, "flash-arithmetic");

        await Assert.ThrowsAsync<AppException>(() => service.EnsureOwnsGameAsync(buyer, "equations"));
    }

    [Fact]
    public async Task EnsureOwnsGame_ModesThatArentSoldAreAlwaysAllowed()
    {
        var (service, _, _) = Build();

        await service.EnsureOwnsGameAsync(Guid.NewGuid(), "not-for-sale");
        await service.EnsureCanHostRoomAsync(Guid.NewGuid(), "not-for-sale");
    }

    // ---- Daily free play ----

    // 15:00 in Bogotá (UTC-5); the free-play day started at 05:00 UTC.
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 20, 0, 0, TimeSpan.Zero);

    private static HostedMatchTime Played(string mode, DateTimeOffset start, int minutes) =>
        new(mode, start, start.AddMinutes(minutes), QuestionCount: 20, SecondsPerQuestion: 60);

    [Fact]
    public async Task Catalog_ReportsFreeTimeLeftForGamesNotOwned()
    {
        var (service, repository, _) = Build(clock: new FixedClock(Now));
        var player = Guid.NewGuid();
        await service.PurchaseAsync(player, "equations");
        repository.AddHostedMatch(player, Played("flash-arithmetic", Now.AddHours(-2), 7));

        var catalog = await service.GetCatalogAsync(player);

        Assert.Equal(20, catalog.FreeMinutesPerDay);
        Assert.Equal(13 * 60, catalog.Products.Single(p => p.Key == "flash-arithmetic").FreeSecondsLeft);
        Assert.Null(catalog.Products.Single(p => p.Key == "equations").FreeSecondsLeft);
        Assert.Null(catalog.Products.Single(p => p.Key == "theme-neon").FreeSecondsLeft);
        Assert.All((await service.GetCatalogAsync(null)).Products.Where(p => p.Kind == "Game"),
            p => Assert.Equal(20 * 60, p.FreeSecondsLeft));
    }

    [Fact]
    public async Task HostingARoom_IsAllowedWhileFreeTimeLasts_ThenNeedsThePurchase()
    {
        var (service, repository, _) = Build(clock: new FixedClock(Now));
        var player = Guid.NewGuid();
        repository.AddHostedMatch(player, Played("flash-arithmetic", Now.AddHours(-3), 12));

        await service.EnsureCanHostRoomAsync(player, "flash-arithmetic");

        repository.AddHostedMatch(player, Played("flash-arithmetic", Now.AddHours(-1), 8));
        var refused = await Assert.ThrowsAsync<AppException>(() => service.EnsureCanHostRoomAsync(player, "flash-arithmetic"));
        Assert.Equal(403, refused.StatusCode);
        Assert.Contains("Suma rápida", refused.Message);

        // Free time is per game, and buying the game removes the limit.
        await service.EnsureCanHostRoomAsync(player, "equations");
        await service.PurchaseAsync(player, "flash-arithmetic");
        await service.EnsureCanHostRoomAsync(player, "flash-arithmetic");
    }

    [Fact]
    public async Task FreeTime_ComesBackTheNextDay()
    {
        var (service, repository, _) = Build(clock: new FixedClock(Now));
        var player = Guid.NewGuid();
        // 04:50 UTC is 23:50 the previous day in Bogotá.
        repository.AddHostedMatch(player, Played("flash-arithmetic", new DateTimeOffset(2026, 12, 20, 4, 50, 0, TimeSpan.Zero), 30));

        var catalog = await service.GetCatalogAsync(player);

        // Only the part after midnight (05:00 UTC) counts: 20 of its 30 minutes.
        Assert.Equal(0, catalog.Products.Single(p => p.Key == "flash-arithmetic").FreeSecondsLeft);
        var tomorrow = new StoreService(repository, new FakePaymentGateway(), new FixedClock(Now.AddDays(1)), new FreePlayOptions());
        await tomorrow.EnsureCanHostRoomAsync(player, "flash-arithmetic");
    }

    [Fact]
    public void Usage_OfAMatchThatNeverEnded_IsCappedAtItsLongestPossibleLength()
    {
        var dayStart = FreePlayUsage.DayStartUtc(Now, new FreePlayOptions());
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 5, 0, 0, TimeSpan.Zero), dayStart);

        var stuck = new HostedMatchTime("calculation", Now.AddHours(-6), EndedAt: null, QuestionCount: 5, SecondsPerQuestion: 10);
        // 5 × (10 + 30) + 30 seconds.
        Assert.Equal(230, FreePlayUsage.SecondsToday(stuck, dayStart, Now));

        var running = new HostedMatchTime("calculation", Now.AddSeconds(-45), EndedAt: null, QuestionCount: 5, SecondsPerQuestion: 10);
        Assert.Equal(45, FreePlayUsage.SecondsToday(running, dayStart, Now));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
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
        await Assert.ThrowsAsync<AppException>(() => service.EnsureOwnsGameAsync(buyer, "equations"));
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
        await service.EnsureOwnsGameAsync(buyer, "equations");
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

        await Assert.ThrowsAsync<AppException>(() => service.EnsureOwnsGameAsync(buyer, "equations"));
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

        await Assert.ThrowsAsync<AppException>(() => service.EnsureOwnsGameAsync(buyer, "equations"));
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
