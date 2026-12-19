namespace BrainArena.Infrastructure.Payments;

public class MercadoPagoOptions
{
    public const string SectionName = "MercadoPago";

    public string AccessToken { get; set; } = string.Empty;

    /// <summary>The "secret signature" shown in the Mercado Pago dashboard for the webhook.</summary>
    public string WebhookSecret { get; set; } = string.Empty;

    public string ApiBaseUrl { get; set; } = "https://api.mercadopago.com";

    /// <summary>Public URL of this API, so Mercado Pago can reach the webhook.</summary>
    public string PublicApiBaseUrl { get; set; } = string.Empty;

    /// <summary>Public URL of the web app, where buyers return after paying.</summary>
    public string FrontendBaseUrl { get; set; } = string.Empty;
}
