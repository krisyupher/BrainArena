using BrainArena.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace BrainArena.Infrastructure.ExternalAuth;

/// <summary>
/// Validates Google ID tokens locally against Google's published signing keys (cached, refreshed on an
/// unknown key id), so no extra NuGet package and no per-login call to Google beyond the key fetch.
/// </summary>
public class GoogleTokenVerifier(HttpClient http, ExternalAuthSettings settings, ILogger<GoogleTokenVerifier> logger)
    : IGoogleTokenVerifier
{
    private const string KeysUrl = "https://www.googleapis.com/oauth2/v3/certs";
    private static readonly TimeSpan KeysLifetime = TimeSpan.FromHours(6);
    private static readonly SemaphoreSlim KeysGate = new(1, 1);
    private static JsonWebKeySet? _keys;
    private static DateTimeOffset _keysFetchedAt;

    public async Task<ExternalIdentity?> VerifyAsync(string idToken, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(settings.GoogleClientId) || string.IsNullOrWhiteSpace(idToken))
            return null;

        try
        {
            var result = await ValidateAsync(idToken, await GetKeysAsync(forceRefresh: false, ct));
            if (!result.IsValid && result.Exception is SecurityTokenSignatureKeyNotFoundException)
            {
                // Google rotated its keys since the last fetch.
                result = await ValidateAsync(idToken, await GetKeysAsync(forceRefresh: true, ct));
            }

            if (!result.IsValid)
            {
                logger.LogInformation("Rejected Google ID token: {Reason}", result.Exception?.GetType().Name);
                return null;
            }

            var claims = result.Claims;
            var subject = claims.TryGetValue("sub", out var sub) ? sub?.ToString() : null;
            if (string.IsNullOrEmpty(subject)) return null;

            return new ExternalIdentity(
                subject,
                claims.TryGetValue("email", out var email) ? email?.ToString() : null,
                claims.TryGetValue("email_verified", out var verified) && string.Equals(verified?.ToString(), "true", StringComparison.OrdinalIgnoreCase),
                claims.TryGetValue("name", out var name) ? name?.ToString() : null);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Couldn't fetch Google's signing keys");
            return null;
        }
    }

    private Task<TokenValidationResult> ValidateAsync(string idToken, JsonWebKeySet keys) =>
        new JsonWebTokenHandler().ValidateTokenAsync(idToken, new TokenValidationParameters
        {
            ValidIssuers = ["accounts.google.com", "https://accounts.google.com"],
            ValidAudience = settings.GoogleClientId,
            IssuerSigningKeys = keys.GetSigningKeys(),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1)
        });

    private async Task<JsonWebKeySet> GetKeysAsync(bool forceRefresh, CancellationToken ct)
    {
        if (!forceRefresh && _keys is not null && DateTimeOffset.UtcNow - _keysFetchedAt < KeysLifetime)
            return _keys;

        await KeysGate.WaitAsync(ct);
        try
        {
            if (forceRefresh || _keys is null || DateTimeOffset.UtcNow - _keysFetchedAt >= KeysLifetime)
            {
                var json = await http.GetStringAsync(KeysUrl, ct);
                _keys = new JsonWebKeySet(json);
                _keysFetchedAt = DateTimeOffset.UtcNow;
            }
            return _keys;
        }
        finally
        {
            KeysGate.Release();
        }
    }
}
