using System.Text.Json;
using BrainArena.Api.Auth;
using BrainArena.Api.Extensions;
using BrainArena.Application.Store;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BrainArena.Api.Controllers;

[ApiController]
[Route("api/store")]
public class StoreController(IStoreService storeService) : ControllerBase
{
    [HttpGet("products")]
    [AllowAnonymous]
    public async Task<ActionResult<CatalogDto>> GetCatalog(CancellationToken ct)
    {
        return Ok(await storeService.GetCatalogAsync(User.GetUserIdOrNull(), ct));
    }

    [HttpPost("products/{key}/purchase")]
    [Authorize(Policy = AuthPolicies.RegisteredUser)]
    public async Task<ActionResult<PurchaseResultDto>> Purchase(string key, CancellationToken ct)
    {
        return Ok(await storeService.PurchaseAsync(User.GetUserId(), key, ct));
    }

    /// <summary>
    /// Mercado Pago's payment notifications. The body is only a pointer ("payment X changed"); the purchase
    /// is granted only after the provider confirms it, and only with a valid signature.
    /// </summary>
    [HttpPost("webhooks/mercadopago")]
    [AllowAnonymous]
    public async Task<IActionResult> MercadoPagoWebhook(CancellationToken ct)
    {
        JsonElement body;
        try
        {
            using var document = await JsonDocument.ParseAsync(Request.Body, cancellationToken: ct);
            body = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            body = default;
        }

        var type = Request.Query["type"].FirstOrDefault()
                   ?? (body.ValueKind == JsonValueKind.Object && body.TryGetProperty("type", out var t) ? t.GetString() : null);
        var dataId = Request.Query["data.id"].FirstOrDefault()
                     ?? (body.ValueKind == JsonValueKind.Object && body.TryGetProperty("data", out var data)
                         && data.TryGetProperty("id", out var id)
                         ? id.ToString()
                         : null);

        var outcome = await storeService.HandlePaymentWebhookAsync(new PaymentWebhookRequest(
            type,
            dataId,
            Request.Headers["x-signature"].FirstOrDefault(),
            Request.Headers["x-request-id"].FirstOrDefault()), ct);

        return outcome == PaymentWebhookOutcome.Unauthorized ? Unauthorized() : Ok();
    }
}
