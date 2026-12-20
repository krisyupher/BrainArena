namespace BrainArena.Application.Auth;

public interface IAuthService
{
    Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken ct = default);
    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct = default);
    AuthProvidersDto GetProviders();
    Task<AuthResponse> GoogleAsync(ExternalLoginRequest request, CancellationToken ct = default);
    Task<AuthResponse> FacebookAsync(ExternalLoginRequest request, CancellationToken ct = default);
    Task PhoneStartAsync(PhoneStartRequest request, CancellationToken ct = default);
    Task<AuthResponse> PhoneVerifyAsync(PhoneVerifyRequest request, CancellationToken ct = default);
}
