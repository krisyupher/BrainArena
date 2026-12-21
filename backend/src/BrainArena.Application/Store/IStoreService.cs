namespace BrainArena.Application.Store;

public interface IStoreService
{
    Task<CatalogDto> GetCatalogAsync(Guid? userId, CancellationToken ct = default);
    Task<PurchaseResultDto> PurchaseAsync(Guid userId, string productKey, CancellationToken ct = default);
    Task<PaymentWebhookOutcome> HandlePaymentWebhookAsync(PaymentWebhookRequest request, CancellationToken ct = default);

    /// <summary>
    /// Creating a room (solo or shared): allowed when the user owns the game or still has free time today for it;
    /// otherwise 403. Joining someone else's room never calls this.
    /// </summary>
    Task EnsureCanHostRoomAsync(Guid userId, string modeKey, CancellationToken ct = default);

    /// <summary>Creating a tournament needs the game bought outright: its rounds don't spend free time. 403 otherwise.</summary>
    Task EnsureOwnsGameAsync(Guid userId, string modeKey, CancellationToken ct = default);
}
