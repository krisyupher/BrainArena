using BrainArena.Api.RateLimiting;
using BrainArena.Application.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BrainArena.Api.Controllers;

[ApiController]
[Route("api/auth")]
[EnableRateLimiting(RateLimitPolicies.Auth)]
public class AuthController(IAuthService authService) : ControllerBase
{
    [HttpPost("register")]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request, CancellationToken ct)
    {
        var result = await authService.RegisterAsync(request, ct);
        return Ok(result);
    }

    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken ct)
    {
        var result = await authService.LoginAsync(request, ct);
        return Ok(result);
    }

    /// <summary>Which sign-in buttons to show. Read on every login page load, so not rate-limited.</summary>
    [HttpGet("providers")]
    [DisableRateLimiting]
    public ActionResult<AuthProvidersDto> Providers() => Ok(authService.GetProviders());

    [HttpPost("google")]
    public async Task<ActionResult<AuthResponse>> Google(ExternalLoginRequest request, CancellationToken ct) =>
        Ok(await authService.GoogleAsync(request, ct));

    [HttpPost("facebook")]
    public async Task<ActionResult<AuthResponse>> Facebook(ExternalLoginRequest request, CancellationToken ct) =>
        Ok(await authService.FacebookAsync(request, ct));

    /// <summary>Texts a 6-digit code. Rate-limited per IP by the class policy, plus a 60 s cooldown per number.</summary>
    [HttpPost("phone/start")]
    public async Task<IActionResult> PhoneStart(PhoneStartRequest request, CancellationToken ct)
    {
        await authService.PhoneStartAsync(request, ct);
        return NoContent();
    }

    [HttpPost("phone/verify")]
    public async Task<ActionResult<AuthResponse>> PhoneVerify(PhoneVerifyRequest request, CancellationToken ct) =>
        Ok(await authService.PhoneVerifyAsync(request, ct));
}
