namespace BrainArena.Application.Store;

public interface IStoreService
{
    Task<CatalogDto> GetCatalogAsync(Guid? userId, CancellationToken ct = default);
    Task<PurchaseResultDto> PurchaseAsync(Guid userId, string productKey, CancellationToken ct = default);
    Task<PaymentWebhookOutcome> HandlePaymentWebhookAsync(PaymentWebhookRequest request, CancellationToken ct = default);

    /// <summary>Throws 403 when the mode is a store product the user hasn't bought. Solo practice never calls this.</summary>
    Task EnsureCanHostAsync(Guid userId, string modeKey, CancellationToken ct = default);
}
