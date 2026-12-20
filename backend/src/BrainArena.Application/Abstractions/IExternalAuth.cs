namespace BrainArena.Application.Abstractions;

/// <summary>What a provider vouches for once its token has been verified server-side.</summary>
public record ExternalIdentity(string Subject, string? Email, bool EmailVerified, string? Name);

/// <summary>Verifies a Google Identity Services ID token (signature, issuer, audience, expiry).</summary>
public interface IGoogleTokenVerifier
{
    /// <returns>The identity, or null when the token is invalid or Google sign-in isn't configured.</returns>
    Task<ExternalIdentity?> VerifyAsync(string idToken, CancellationToken ct = default);
}

/// <summary>Verifies a Facebook user access token against this app (debug_token), then reads the profile.</summary>
public interface IFacebookTokenVerifier
{
    Task<ExternalIdentity?> VerifyAsync(string accessToken, CancellationToken ct = default);
}

/// <summary>Sends an SMS. Chosen by `Sms:Provider`: None (phone sign-in off), Simulated (logs it) or Twilio.</summary>
public interface ISmsSender
{
    Task SendAsync(string phoneNumber, string message, CancellationToken ct = default);
}

/// <summary>
/// Which sign-in methods are switched on. Plain values (not IOptions) because Application doesn't
/// reference Microsoft.Extensions.Options; Infrastructure binds it from configuration.
/// </summary>
public record ExternalAuthSettings(string? GoogleClientId, string? FacebookAppId, bool PhoneEnabled);
