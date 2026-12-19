namespace BrainArena.Application.Store;

public record ProductDto(string Key, string Name, int PriceCop, bool Owned);

public record CatalogDto(IReadOnlyList<ProductDto> Products, string PaymentMode);

/// <summary>CheckoutUrl is set only when the buyer must leave the app to pay.</summary>
public record PurchaseResultDto(string Status, string? CheckoutUrl);

public record PaymentWebhookRequest(string? Type, string? DataId, string? Signature, string? RequestId);

public enum PaymentWebhookOutcome
{
    Ignored,
    Unauthorized,
    Processed
}
