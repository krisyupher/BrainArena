using BrainArena.Application.Abstractions;

namespace BrainArena.Infrastructure.Payments;

/// <summary>For development and tests: purchases complete instantly and nothing is charged.</summary>
public class SimulatedPaymentGateway : IPaymentGateway
{
    public string Mode => "Simulated";

    public bool CompletesImmediately => true;

    public Task<string?> CreateCheckoutAsync(CheckoutRequest request, CancellationToken ct = default) =>
        Task.FromResult<string?>(null);

    public Task<PaymentStatusDto?> GetPaymentAsync(string paymentId, CancellationToken ct = default) =>
        Task.FromResult<PaymentStatusDto?>(null);

    public bool IsWebhookAuthentic(string? signatureHeader, string? requestId, string dataId) => false;
}
