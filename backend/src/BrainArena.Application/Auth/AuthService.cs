using System.Text.RegularExpressions;
using BrainArena.Application.Abstractions;
using BrainArena.Application.Common;
using BrainArena.Domain.Entities;

namespace BrainArena.Application.Auth;

public partial class AuthService(
    IUserRepository users,
    IPasswordHasher passwordHasher,
    IJwtTokenService jwtTokenService,
    IGoogleTokenVerifier googleVerifier,
    IFacebookTokenVerifier facebookVerifier,
    ISmsSender smsSender,
    PhoneVerificationStore phoneCodes,
    ExternalAuthSettings settings,
    TimeProvider timeProvider) : IAuthService
{
    private enum Provider { Google, Facebook }

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken ct = default)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var displayName = request.DisplayName.Trim();

        if (!EmailRegex().IsMatch(email))
            throw new AppException("Enter a valid email address.");

        if (displayName.Length is < 2 or > 30)
            throw new AppException("Display name must be between 2 and 30 characters.");

        if (request.Password.Length < 8)
            throw new AppException("Password must be at least 8 characters.");

        if (await users.GetByEmailAsync(email, ct) is not null)
            throw new AppException("This email is already registered.", 409);

        var user = NewUser(email, displayName);
        // PBKDF2 via ASP.NET Core Identity's hasher (salted, versioned); the plain password is never stored.
        user.PasswordHash = passwordHasher.Hash(user, request.Password);

        await users.AddAsync(user, ct);
        await users.SaveChangesAsync(ct);

        return BuildResponse(user);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await users.GetByEmailAsync(email, ct);

        // Accounts created through Google/Facebook/phone have an empty hash, which never verifies.
        if (user is null || string.IsNullOrEmpty(user.PasswordHash) || !passwordHasher.Verify(user, user.PasswordHash, request.Password))
            throw new AppException("Invalid email or password.", 401);

        return BuildResponse(user);
    }

    public AuthProvidersDto GetProviders() =>
        new(NullIfBlank(settings.GoogleClientId), NullIfBlank(settings.FacebookAppId), settings.PhoneEnabled);

    public async Task<AuthResponse> GoogleAsync(ExternalLoginRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(settings.GoogleClientId))
            throw new AppException("Google sign-in isn't available.", 404);

        var identity = await googleVerifier.VerifyAsync(request.Token, ct)
            ?? throw new AppException("Google sign-in failed. Try again.", 401);
        return await SignInExternalAsync(Provider.Google, identity, ct);
    }

    public async Task<AuthResponse> FacebookAsync(ExternalLoginRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(settings.FacebookAppId))
            throw new AppException("Facebook sign-in isn't available.", 404);

        var identity = await facebookVerifier.VerifyAsync(request.Token, ct)
            ?? throw new AppException("Facebook sign-in failed. Try again.", 401);
        return await SignInExternalAsync(Provider.Facebook, identity, ct);
    }

    public async Task PhoneStartAsync(PhoneStartRequest request, CancellationToken ct = default)
    {
        EnsurePhoneEnabled();
        var phone = NormalizePhone(request.PhoneNumber);
        var code = phoneCodes.Issue(phone);

        try
        {
            await smsSender.SendAsync(phone, $"Tu código de BrainArena es {code}. Vence en 10 minutos.", ct);
        }
        catch (Exception ex) when (ex is not AppException)
        {
            phoneCodes.Revoke(phone);
            throw new AppException("We couldn't send the SMS. Check the number and try again.", 502);
        }
    }

    public async Task<AuthResponse> PhoneVerifyAsync(PhoneVerifyRequest request, CancellationToken ct = default)
    {
        EnsurePhoneEnabled();
        var phone = NormalizePhone(request.PhoneNumber);
        var user = await users.GetByPhoneNumberAsync(phone, ct);

        // Checked before the code is consumed, so a missing name doesn't burn a valid code.
        var displayName = request.DisplayName?.Trim() ?? string.Empty;
        if (user is null && displayName.Length is < 2 or > 30)
            throw new AppException("Enter your name (2-30 characters) to create your account.");

        if (!phoneCodes.TryConsume(phone, request.Code ?? string.Empty))
            throw new AppException("The code is wrong or has expired.", 401);

        if (user is null)
        {
            user = NewUser($"phone-{Guid.NewGuid():N}@phone.brainarena.local", displayName);
            user.PhoneNumber = phone;
            await users.AddAsync(user, ct);
            await users.SaveChangesAsync(ct);
        }

        return BuildResponse(user);
    }

    private async Task<AuthResponse> SignInExternalAsync(Provider provider, ExternalIdentity identity, CancellationToken ct)
    {
        var user = provider == Provider.Google
            ? await users.GetByGoogleSubjectAsync(identity.Subject, ct)
            : await users.GetByFacebookIdAsync(identity.Subject, ct);

        if (user is null)
        {
            var key = provider.ToString().ToLowerInvariant();
            string email;
            if (!string.IsNullOrWhiteSpace(identity.Email) && identity.EmailVerified)
            {
                email = identity.Email.Trim().ToLowerInvariant();
                // Not auto-linked: email/password sign-up doesn't verify the address, so someone could
                // pre-register a victim's email and then share that account once the victim used Google.
                if (await users.GetByEmailAsync(email, ct) is not null)
                    throw new AppException("An account with this email already exists. Sign in with your email and password.", 409);
            }
            else
            {
                email = $"{key}-{Guid.NewGuid():N}@{key}.brainarena.local";
            }

            user = NewUser(email, DisplayNameFrom(identity.Name));
            if (provider == Provider.Google) user.GoogleSubject = identity.Subject;
            else user.FacebookId = identity.Subject;

            await users.AddAsync(user, ct);
            await users.SaveChangesAsync(ct);
        }

        return BuildResponse(user);
    }

    private void EnsurePhoneEnabled()
    {
        if (!settings.PhoneEnabled)
            throw new AppException("Phone sign-in isn't available.", 404);
    }

    /// <summary>
    /// E.164 (+ and 8-15 digits). A bare 10-digit number starting with 3 is read as a Colombian mobile,
    /// since that's the app's home market (COP prices, PSE payments).
    /// </summary>
    public static string NormalizePhone(string? raw)
    {
        var digits = PhoneSeparatorRegex().Replace(raw ?? string.Empty, string.Empty);
        if (digits.Length == 10 && digits.StartsWith('3'))
            digits = "+57" + digits;

        if (!E164Regex().IsMatch(digits))
            throw new AppException("Enter a valid phone number with its country code, e.g. +57 300 123 4567.");
        return digits;
    }

    private User NewUser(string email, string displayName) => new()
    {
        Id = Guid.NewGuid(),
        Email = email,
        DisplayName = displayName,
        PasswordHash = string.Empty,
        CreatedAt = timeProvider.GetUtcNow()
    };

    private static string DisplayNameFrom(string? name)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length > 30) trimmed = trimmed[..30].TrimEnd();
        return trimmed.Length >= 2 ? trimmed : "Player";
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private AuthResponse BuildResponse(User user) =>
        new(jwtTokenService.GenerateToken(user), user.Id, user.DisplayName, user.Role.ToString());

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"[\s\-().]")]
    private static partial Regex PhoneSeparatorRegex();

    [GeneratedRegex(@"^\+[1-9]\d{7,14}$")]
    private static partial Regex E164Regex();
}
