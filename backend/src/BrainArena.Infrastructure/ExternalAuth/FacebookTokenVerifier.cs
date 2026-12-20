using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using BrainArena.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BrainArena.Infrastructure.ExternalAuth;

public class FacebookOptions
{
    public const string SectionName = "Auth:Facebook";
    public string AppId { get; set; } = string.Empty;
    public string AppSecret { get; set; } = string.Empty;
    public string GraphBaseUrl { get; set; } = "https://graph.facebook.com/v21.0";
}

/// <summary>
/// A Facebook access token proves nothing on its own (any app's token looks alike), so it is checked with
/// debug_token against this app's id before the profile is read.
/// </summary>
public class FacebookTokenVerifier(HttpClient http, IOptions<FacebookOptions> options, ILogger<FacebookTokenVerifier> logger)
    : IFacebookTokenVerifier
{
    public async Task<ExternalIdentity?> VerifyAsync(string accessToken, CancellationToken ct = default)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.AppId) || string.IsNullOrWhiteSpace(o.AppSecret) || string.IsNullOrWhiteSpace(accessToken))
            return null;

        try
        {
            var appToken = Uri.EscapeDataString($"{o.AppId}|{o.AppSecret}");
            var debug = await http.GetFromJsonAsync<DebugTokenResponse>(
                $"{o.GraphBaseUrl}/debug_token?input_token={Uri.EscapeDataString(accessToken)}&access_token={appToken}", ct);
            if (debug?.Data is not { IsValid: true } data || data.AppId != o.AppId || string.IsNullOrEmpty(data.UserId))
            {
                logger.LogInformation("Rejected Facebook token (invalid or issued to another app)");
                return null;
            }

            var proof = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(o.AppSecret), Encoding.UTF8.GetBytes(accessToken)));
            var me = await http.GetFromJsonAsync<MeResponse>(
                $"{o.GraphBaseUrl}/me?fields=id,name,email&access_token={Uri.EscapeDataString(accessToken)}&appsecret_proof={proof}", ct);
            if (me?.Id != data.UserId) return null;

            // Facebook only returns an email the user has confirmed with it.
            return new ExternalIdentity(me.Id, me.Email, EmailVerified: me.Email is not null, me.Name);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Facebook token check failed");
            return null;
        }
    }

    private record DebugTokenResponse([property: JsonPropertyName("data")] DebugTokenData? Data);

    private record DebugTokenData(
        [property: JsonPropertyName("is_valid")] bool IsValid,
        [property: JsonPropertyName("app_id")] string? AppId,
        [property: JsonPropertyName("user_id")] string? UserId);

    private record MeResponse(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("email")] string? Email);
}
