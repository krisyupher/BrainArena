namespace BrainArena.Application.Abstractions;

public interface IPaymentGateway
{
    const string DisabledMode = "Disabled";

    /// <summary>Shown to the frontend: "Disabled", "Simulated" or "MercadoPago".</summary>
    string Mode { get; }

    /// <summary>True only for the test gateway, which completes purchases without the buyer leaving the app.</summary>
    bool CompletesImmediately { get; }

    /// <summary>Returns the page where the buyer pays; null when there is nothing to pay.</summary>
    Task<string?> CreateCheckoutAsync(CheckoutRequest request, CancellationToken ct = default);

    /// <summary>Asks the provider for the authoritative state of a payment. Never trust the webhook body alone.</summary>
    Task<PaymentStatusDto?> GetPaymentAsync(string paymentId, CancellationToken ct = default);

    /// <summary>Checks that a webhook really came from the provider, using the provider's signing secret.</summary>
    bool IsWebhookAuthentic(string? signatureHeader, string? requestId, string dataId);
}

public record CheckoutRequest(Guid PurchaseId, string ProductKey, string ProductName, int PriceCop);

public record PaymentStatusDto(string PaymentId, string? ExternalReference, bool Approved, int AmountCop);
