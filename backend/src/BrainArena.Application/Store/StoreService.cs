using BrainArena.Application.Abstractions;
using BrainArena.Application.Common;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Store;

public class StoreService(IStoreRepository store, IPaymentGateway payments, TimeProvider clock) : IStoreService
{
    public async Task<CatalogDto> GetCatalogAsync(Guid? userId, CancellationToken ct = default)
    {
        var products = await store.GetActiveProductsAsync(ct);
        var owned = userId is null ? [] : await store.GetCompletedProductKeysAsync(userId.Value, ct);

        return new CatalogDto(
            products.Select(p => new ProductDto(p.Key, p.Name, p.PriceCop, owned.Contains(p.Key))).ToList(),
            payments.Mode);
    }

    public async Task<PurchaseResultDto> PurchaseAsync(Guid userId, string productKey, CancellationToken ct = default)
    {
        var product = await store.GetProductAsync(productKey, ct)
            ?? throw new AppException("Ese producto no existe.", 404);
        if (!product.IsActive)
        {
            throw new AppException("Ese producto ya no está disponible.", 404);
        }

        var purchase = await store.GetPurchaseAsync(userId, productKey, ct);
        if (purchase is { Status: PurchaseStatus.Completed })
        {
            return new PurchaseResultDto("Completed", null);
        }

        if (purchase is null)
        {
            purchase = new Purchase
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                ProductKey = productKey,
                CreatedAt = clock.GetUtcNow()
            };
            await store.AddPurchaseAsync(purchase, ct);
            await store.SaveChangesAsync(ct);
        }

        if (payments.CompletesImmediately)
        {
            Complete(purchase, paymentId: null);
            await store.SaveChangesAsync(ct);
            return new PurchaseResultDto("Completed", null);
        }

        var checkoutUrl = await payments.CreateCheckoutAsync(
            new CheckoutRequest(purchase.Id, product.Key, product.Name, product.PriceCop), ct);
        return new PurchaseResultDto("Pending", checkoutUrl);
    }

    public async Task<PaymentWebhookOutcome> HandlePaymentWebhookAsync(PaymentWebhookRequest request, CancellationToken ct = default)
    {
        if (request.Type != "payment" || string.IsNullOrEmpty(request.DataId))
        {
            return PaymentWebhookOutcome.Ignored;
        }

        if (!payments.IsWebhookAuthentic(request.Signature, request.RequestId, request.DataId))
        {
            return PaymentWebhookOutcome.Unauthorized;
        }

        // The webhook only says "something changed"; the provider's own record decides what happened.
        var payment = await payments.GetPaymentAsync(request.DataId, ct);
        if (payment is null || !payment.Approved || !Guid.TryParse(payment.ExternalReference, out var purchaseId))
        {
            return PaymentWebhookOutcome.Processed;
        }

        var purchase = await store.GetPurchaseByIdAsync(purchaseId, ct);
        if (purchase is null || purchase.Status == PurchaseStatus.Completed)
        {
            return PaymentWebhookOutcome.Processed;
        }

        var product = await store.GetProductAsync(purchase.ProductKey, ct);
        if (product is null || payment.AmountCop != product.PriceCop)
        {
            // The amount doesn't match what was sold — never grant access for it.
            return PaymentWebhookOutcome.Processed;
        }

        Complete(purchase, payment.PaymentId);
        await store.SaveChangesAsync(ct);
        return PaymentWebhookOutcome.Processed;
    }

    public async Task EnsureCanHostAsync(Guid userId, string modeKey, CancellationToken ct = default)
    {
        var product = await store.GetProductAsync(modeKey, ct);
        if (product is null || !product.IsActive)
        {
            return;
        }

        var owned = await store.GetCompletedProductKeysAsync(userId, ct);
        if (!owned.Contains(modeKey))
        {
            throw new AppException($"Compra «{product.Name}» en la tienda para crear servidores de este juego.", 403);
        }
    }

    private void Complete(Purchase purchase, string? paymentId)
    {
        purchase.Status = PurchaseStatus.Completed;
        purchase.CompletedAt = clock.GetUtcNow();
        purchase.ExternalPaymentId = paymentId;
    }
}
