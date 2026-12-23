using BrainArena.Application.Abstractions;

namespace BrainArena.Infrastructure.Payments;

/// <summary>The catalog and owned products remain available without a payment provider.</summary>
public sealed class DisabledPaymentGateway : IPaymentGateway
{
    public string Mode => IPaymentGateway.DisabledMode;
    public bool CompletesImmediately => false;

    public Task<string?> CreateCheckoutAsync(CheckoutRequest request, CancellationToken ct = default) =>
        throw new InvalidOperationException("Checkout is disabled.");

    public Task<PaymentStatusDto?> GetPaymentAsync(string paymentId, CancellationToken ct = default) =>
        Task.FromResult<PaymentStatusDto?>(null);

    public bool IsWebhookAuthentic(string? signatureHeader, string? requestId, string dataId) => false;
}
