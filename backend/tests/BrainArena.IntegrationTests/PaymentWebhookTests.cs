using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using BrainArena.Infrastructure.Payments;

namespace BrainArena.IntegrationTests;

/// <summary>Mercado Pago's signature check, which decides whether a webhook is trusted at all.</summary>
public class MercadoPagoSignatureTests
{
    private const string Secret = "webhook-secret-test";

    [Fact]
    public void ValidSignature_IsAccepted()
    {
        var header = Sign("123", "req-1", "1700000000", Secret);

        Assert.True(MercadoPagoSignature.IsValid(header, "req-1", "123", Secret));
    }

    [Fact]
    public void AlphanumericIdsAreLowercasedBeforeSigning()
    {
        var header = Sign("abc123", "req-2", "1700000001", Secret);

        Assert.True(MercadoPagoSignature.IsValid(header, "req-2", "ABC123", Secret));
    }

    [Theory]
    [InlineData("wrong-secret", "123", "req-1")]
    [InlineData("webhook-secret-test", "999", "req-1")]
    [InlineData("webhook-secret-test", "123", "req-other")]
    public void TamperedOrForeignRequests_AreRejected(string secret, string dataId, string requestId)
    {
        var header = Sign("123", "req-1", "1700000000", Secret);

        Assert.False(MercadoPagoSignature.IsValid(header, requestId, dataId, secret));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ts=1700000000")]
    [InlineData("v1=abcd")]
    [InlineData("ts=1700000000,v1=not-hex-at-all")]
    public void MalformedHeaders_AreRejected(string? header)
    {
        Assert.False(MercadoPagoSignature.IsValid(header, "req-1", "123", Secret));
    }

    [Fact]
    public void MissingSecret_RejectsEverything()
    {
        var header = Sign("123", "req-1", "1700000000", Secret);

        Assert.False(MercadoPagoSignature.IsValid(header, "req-1", "123", string.Empty));
    }

    private static string Sign(string dataId, string requestId, string timestamp, string secret)
    {
        var id = dataId.All(char.IsLetterOrDigit) ? dataId.ToLowerInvariant() : dataId;
        var manifest = $"id:{id};request-id:{requestId};ts:{timestamp};";
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(manifest));
        return $"ts={timestamp},v1={Convert.ToHexStringLower(hash)}";
    }
}

public class PaymentWebhookTests(IntegrationTestFactory factory) : IClassFixture<IntegrationTestFactory>
{
    [Fact]
    public async Task UnsignedPaymentWebhook_IsRefused_WhenNoProviderIsConfigured()
    {
        // The default test provider is "Simulated", which never trusts a webhook.
        var response = await factory.CreateClient().PostAsJsonAsync("/api/store/webhooks/mercadopago", new
        {
            type = "payment",
            data = new { id = "123456" }
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task NonPaymentNotifications_AreAcknowledgedAndIgnored()
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/store/webhooks/mercadopago", new
        {
            type = "merchant_order",
            data = new { id = "42" }
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task MalformedBody_IsIgnoredWithoutCrashing()
    {
        using var content = new StringContent("{not json", Encoding.UTF8, "application/json");

        var response = await factory.CreateClient().PostAsync("/api/store/webhooks/mercadopago", content);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
