namespace BrainArena.Application.Auth;

public record RegisterRequest(string Email, string Password, string DisplayName);

public record LoginRequest(string Email, string Password);

public record AuthResponse(string Token, Guid UserId, string DisplayName, string Role);

/// <summary>Which sign-in buttons the frontend should show. Ids are public by design (they ship to browsers).</summary>
public record AuthProvidersDto(string? GoogleClientId, string? FacebookAppId, bool Phone);

public record ExternalLoginRequest(string Token);

public record PhoneStartRequest(string PhoneNumber);

/// <summary>DisplayName is only used (and then required) when the number has no account yet.</summary>
public record PhoneVerifyRequest(string PhoneNumber, string Code, string? DisplayName);
