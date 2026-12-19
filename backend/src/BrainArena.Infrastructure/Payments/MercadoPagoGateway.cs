using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BrainArena.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace BrainArena.Infrastructure.Payments;

/// <summary>Mercado Pago Checkout Pro: creates a payment page and later confirms the payment with the provider.</summary>
public class MercadoPagoGateway(HttpClient http, IOptions<MercadoPagoOptions> options) : IPaymentGateway
{
    private readonly MercadoPagoOptions _options = options.Value;

    public string Mode => "MercadoPago";

    public bool CompletesImmediately => false;

    public async Task<string?> CreateCheckoutAsync(CheckoutRequest request, CancellationToken ct = default)
    {
        var front = _options.FrontendBaseUrl.TrimEnd('/');
        var body = new
        {
            items = new[]
            {
                new { id = request.ProductKey, title = request.ProductName, quantity = 1, currency_id = "COP", unit_price = request.PriceCop }
            },
            external_reference = request.PurchaseId.ToString(),
            back_urls = new
            {
                success = $"{front}/tienda?pago=aprobado",
                failure = $"{front}/tienda?pago=rechazado",
                pending = $"{front}/tienda?pago=pendiente"
            },
            auto_return = "approved",
            notification_url = $"{_options.PublicApiBaseUrl.TrimEnd('/')}/api/store/webhooks/mercadopago"
        };

        using var response = await http.PostAsJsonAsync("/checkout/preferences", body, ct);
        response.EnsureSuccessStatusCode();
        var created = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        return created.GetProperty("init_point").GetString();
    }

    public async Task<PaymentStatusDto?> GetPaymentAsync(string paymentId, CancellationToken ct = default)
    {
        using var response = await http.GetAsync($"/v1/payments/{Uri.EscapeDataString(paymentId)}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        var payment = await response.Content.ReadFromJsonAsync<JsonElement>(ct);

        var status = payment.GetProperty("status").GetString();
        var reference = payment.TryGetProperty("external_reference", out var refElement) ? refElement.GetString() : null;
        var amount = payment.GetProperty("transaction_amount").GetDecimal();

        return new PaymentStatusDto(paymentId, reference, status == "approved", (int)Math.Round(amount));
    }

    public bool IsWebhookAuthentic(string? signatureHeader, string? requestId, string dataId) =>
        MercadoPagoSignature.IsValid(signatureHeader, requestId, dataId, _options.WebhookSecret);
}
