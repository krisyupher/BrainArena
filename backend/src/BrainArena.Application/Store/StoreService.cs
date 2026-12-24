using BrainArena.Application.Abstractions;
using BrainArena.Application.Common;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Store;

public class StoreService(IStoreRepository store, IPaymentGateway payments, TimeProvider clock, FreePlayOptions freePlay) : IStoreService
{
    public async Task<CatalogDto> GetCatalogAsync(Guid? userId, CancellationToken ct = default)
    {
        var products = await store.GetActiveProductsAsync(ct);
        if (freePlay.EverythingFree)
        {
            // Reported as owned, without a price or a limit, so every client unlocks them.
            return new CatalogDto(
                products.Select(p => new ProductDto(p.Key, p.Name, 0, Owned: true, p.Kind.ToString())).ToList(),
                CatalogDto.FreeMode,
                freePlay.DailyMinutes);
        }

        var owned = userId is null ? [] : await store.GetCompletedProductKeysAsync(userId.Value, ct);
        var used = userId is null ? [] : await SecondsUsedTodayAsync(userId.Value, ct);

        return new CatalogDto(
            products.Select(p =>
            {
                var isOwned = owned.Contains(p.Key);
                int? freeLeft = p.Kind == ProductKind.Game && !isOwned
                    ? Math.Max(0, FreeSecondsPerDay - used.GetValueOrDefault(p.Key))
                    : null;
                return new ProductDto(p.Key, p.Name, p.PriceCop, isOwned, p.Kind.ToString(), freeLeft);
            }).ToList(),
            payments.Mode,
            freePlay.DailyMinutes);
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

        if (freePlay.EverythingFree)
        {
            throw new AppException("Todo es gratis: no hace falta comprar nada.", 409);
        }

        // Never create a pending order or give away a product when checkout is offline.
        if (payments.Mode == IPaymentGateway.DisabledMode)
        {
            throw new AppException("Las compras no están disponibles en este momento.", 503);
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

    public async Task EnsureCanHostRoomAsync(Guid userId, string modeKey, CancellationToken ct = default)
    {
        var product = await GetSellableGameAsync(modeKey, ct);
        if (product is null || (await store.GetCompletedProductKeysAsync(userId, ct)).Contains(modeKey))
        {
            return;
        }

        var used = await SecondsUsedTodayAsync(userId, ct);
        if (used.GetValueOrDefault(modeKey) >= FreeSecondsPerDay)
        {
            var nextStep = payments.Mode == IPaymentGateway.DisabledMode
                ? "Puedes unirte a la sala de otro jugador."
                : "Cómpralo en la tienda para jugarlo sin límite, o únete a la sala de alguien que lo tenga.";
            throw new AppException($"Ya usaste tus {freePlay.DailyMinutes} minutos gratis de hoy en «{product.Name}». {nextStep}", 403);
        }
    }

    public async Task EnsureOwnsGameAsync(Guid userId, string modeKey, CancellationToken ct = default)
    {
        var product = await GetSellableGameAsync(modeKey, ct);
        if (product is not null && !(await store.GetCompletedProductKeysAsync(userId, ct)).Contains(modeKey))
        {
            throw new AppException(payments.Mode == IPaymentGateway.DisabledMode
                ? $"Para crear este torneo necesitas tener «{product.Name}». Las compras están desactivadas."
                : $"Compra «{product.Name}» en la tienda para crear torneos de este juego.", 403);
        }
    }

    private int FreeSecondsPerDay => Math.Max(0, freePlay.DailyMinutes) * 60;

    /// <summary>The game's product, or null when the mode isn't sold right now (then it's free without limit).</summary>
    private async Task<Product?> GetSellableGameAsync(string modeKey, CancellationToken ct)
    {
        if (freePlay.EverythingFree)
        {
            return null;
        }

        var product = await store.GetProductAsync(modeKey, ct);
        return product is { IsActive: true, Kind: ProductKind.Game } ? product : null;
    }

    private async Task<Dictionary<string, int>> SecondsUsedTodayAsync(Guid userId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var dayStart = FreePlayUsage.DayStartUtc(now, freePlay);
        // A match that began shortly before midnight still spends today's time for the part after it.
        var matches = await store.GetHostedMatchTimesAsync(userId, dayStart.AddHours(-3), ct);
        return FreePlayUsage.SecondsTodayByMode(matches, dayStart, now);
    }

    private void Complete(Purchase purchase, string? paymentId)
    {
        purchase.Status = PurchaseStatus.Completed;
        purchase.CompletedAt = clock.GetUtcNow();
        purchase.ExternalPaymentId = paymentId;
    }
}
