namespace BrainArena.Application.Store;

/// <param name="Kind">"Game" or "Theme".</param>
/// <param name="FreeSecondsLeft">Games only, when not owned: free play left today for this user. Null means no limit.</param>
public record ProductDto(string Key, string Name, int PriceCop, bool Owned, string Kind, int? FreeSecondsLeft = null);

/// <param name="PaymentMode">The payment gateway's mode, or <see cref="FreeMode"/> while nothing is charged.</param>
/// <param name="FreeMinutesPerDay">Free play per game per day before it has to be bought.</param>
public record CatalogDto(IReadOnlyList<ProductDto> Products, string PaymentMode, int FreeMinutesPerDay)
{
    public const string FreeMode = "Free";
}

/// <summary>CheckoutUrl is set only when the buyer must leave the app to pay.</summary>
public record PurchaseResultDto(string Status, string? CheckoutUrl);

public record PaymentWebhookRequest(string? Type, string? DataId, string? Signature, string? RequestId);

public enum PaymentWebhookOutcome
{
    Ignored,
    Unauthorized,
    Processed
}
