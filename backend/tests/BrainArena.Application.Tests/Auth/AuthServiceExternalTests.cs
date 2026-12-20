using BrainArena.Application.Abstractions;
using BrainArena.Application.Auth;
using BrainArena.Application.Common;
using BrainArena.Application.Tests.Fakes;
using BrainArena.Domain.Entities;

namespace BrainArena.Application.Tests.Auth;

public class AuthServiceExternalTests
{
    private readonly FakeUserRepository _users = new();
    private readonly StubGoogle _google = new();
    private readonly CapturingSms _sms = new();
    private readonly ManualTime _time = new();
    private readonly PhoneVerificationStore _codes;
    private readonly AuthService _service;

    public AuthServiceExternalTests()
    {
        _codes = new PhoneVerificationStore(_time);
        _service = Build(new ExternalAuthSettings("google-client", "fb-app", PhoneEnabled: true));
    }

    private AuthService Build(ExternalAuthSettings settings) => new(
        _users, new FakePasswordHasher(), new FakeJwtTokenService(), _google, new StubFacebook(), _sms, _codes, settings, _time);

    [Fact]
    public async Task Google_FirstSignIn_CreatesAccountLinkedToTheGoogleSubject_WithNoPassword()
    {
        _google.Identity = new ExternalIdentity("sub-1", "Ana@Gmail.com", true, "Ana Pérez");

        var first = await _service.GoogleAsync(new ExternalLoginRequest("id-token"));
        var second = await _service.GoogleAsync(new ExternalLoginRequest("id-token"));

        var user = Assert.Single(_users.All);
        Assert.Equal("sub-1", user.GoogleSubject);
        Assert.Equal("ana@gmail.com", user.Email);
        Assert.Equal("Ana Pérez", user.DisplayName);
        Assert.Equal(string.Empty, user.PasswordHash);
        Assert.Equal(first.UserId, second.UserId);
    }

    [Fact]
    public async Task Google_EmailAlreadyRegisteredWithPassword_IsNotSilentlyLinked()
    {
        await _service.RegisterAsync(new RegisterRequest("ana@gmail.com", "password123", "Ana"));
        _google.Identity = new ExternalIdentity("sub-1", "ana@gmail.com", true, "Ana");

        var ex = await Assert.ThrowsAsync<AppException>(() => _service.GoogleAsync(new ExternalLoginRequest("t")));
        Assert.Equal(409, ex.StatusCode);
        Assert.Null(Assert.Single(_users.All).GoogleSubject);
    }

    [Fact]
    public async Task Google_InvalidToken_Is401_AndNotConfigured_Is404()
    {
        _google.Identity = null;
        Assert.Equal(401, (await Assert.ThrowsAsync<AppException>(() => _service.GoogleAsync(new ExternalLoginRequest("bad")))).StatusCode);

        var off = Build(new ExternalAuthSettings(null, null, false));
        Assert.Equal(404, (await Assert.ThrowsAsync<AppException>(() => off.GoogleAsync(new ExternalLoginRequest("t")))).StatusCode);
        Assert.Equal(new AuthProvidersDto(null, null, false), off.GetProviders());
    }

    [Fact]
    public async Task PasswordLogin_NeverWorksForAPasswordlessAccount()
    {
        _google.Identity = new ExternalIdentity("sub-1", "ana@gmail.com", true, "Ana");
        await _service.GoogleAsync(new ExternalLoginRequest("t"));

        var ex = await Assert.ThrowsAsync<AppException>(() => _service.LoginAsync(new LoginRequest("ana@gmail.com", "")));
        Assert.Equal(401, ex.StatusCode);
    }

    [Fact]
    public async Task Phone_CodeFromSms_CreatesTheAccountOnce_AndSignsInAgainLater()
    {
        await _service.PhoneStartAsync(new PhoneStartRequest("300 123 4567"));
        Assert.Equal("+573001234567", _sms.LastNumber);

        var created = await _service.PhoneVerifyAsync(new PhoneVerifyRequest("+57 300-123-4567", _sms.LastCode, "Luis"));
        var user = Assert.Single(_users.All);
        Assert.Equal("+573001234567", user.PhoneNumber);
        Assert.Equal("Luis", user.DisplayName);

        _time.Advance(PhoneVerificationStore.ResendCooldown);
        await _service.PhoneStartAsync(new PhoneStartRequest("+573001234567"));
        var again = await _service.PhoneVerifyAsync(new PhoneVerifyRequest("+573001234567", _sms.LastCode, null));
        Assert.Equal(created.UserId, again.UserId);
        Assert.Single(_users.All);
    }

    [Fact]
    public async Task Phone_CodeIsSingleUse_ExpiresAndLocksAfterTooManyWrongGuesses()
    {
        await _service.PhoneStartAsync(new PhoneStartRequest("+573001234567"));
        var code = _sms.LastCode;
        await _service.PhoneVerifyAsync(new PhoneVerifyRequest("+573001234567", code, "Luis"));
        await Assert.ThrowsAsync<AppException>(() => _service.PhoneVerifyAsync(new PhoneVerifyRequest("+573001234567", code, null)));

        _time.Advance(PhoneVerificationStore.ResendCooldown);
        await _service.PhoneStartAsync(new PhoneStartRequest("+573001234567"));
        _time.Advance(PhoneVerificationStore.CodeLifetime);
        await Assert.ThrowsAsync<AppException>(() => _service.PhoneVerifyAsync(new PhoneVerifyRequest("+573001234567", _sms.LastCode, null)));

        await _service.PhoneStartAsync(new PhoneStartRequest("+573001234567"));
        var good = _sms.LastCode;
        var wrong = good == "000000" ? "111111" : "000000";
        for (var i = 0; i < PhoneVerificationStore.MaxAttempts; i++)
        {
            await Assert.ThrowsAsync<AppException>(() => _service.PhoneVerifyAsync(new PhoneVerifyRequest("+573001234567", wrong, null)));
        }
        await Assert.ThrowsAsync<AppException>(() => _service.PhoneVerifyAsync(new PhoneVerifyRequest("+573001234567", good, null)));
    }

    [Fact]
    public async Task Phone_ResendWithinCooldown_Is429_AndNewNumberWithoutName_KeepsTheCode()
    {
        await _service.PhoneStartAsync(new PhoneStartRequest("+573001234567"));
        var ex = await Assert.ThrowsAsync<AppException>(() => _service.PhoneStartAsync(new PhoneStartRequest("+573001234567")));
        Assert.Equal(429, ex.StatusCode);

        await Assert.ThrowsAsync<AppException>(() => _service.PhoneVerifyAsync(new PhoneVerifyRequest("+573001234567", _sms.LastCode, " ")));
        var ok = await _service.PhoneVerifyAsync(new PhoneVerifyRequest("+573001234567", _sms.LastCode, "Luis"));
        Assert.NotEqual(Guid.Empty, ok.UserId);
    }

    [Fact]
    public async Task Phone_CooldownSurvivesBurningOrUsingTheCode()
    {
        // Burned by wrong guesses: asking again right away is still throttled.
        await _service.PhoneStartAsync(new PhoneStartRequest("+573001234567"));
        var wrong = _sms.LastCode == "000000" ? "111111" : "000000";
        for (var i = 0; i <= PhoneVerificationStore.MaxAttempts; i++)
        {
            await Assert.ThrowsAsync<AppException>(() => _service.PhoneVerifyAsync(new PhoneVerifyRequest("+573001234567", wrong, "Luis")));
        }
        var burned = await Assert.ThrowsAsync<AppException>(() => _service.PhoneStartAsync(new PhoneStartRequest("+573001234567")));
        Assert.Equal(429, burned.StatusCode);

        // Used successfully: same.
        _time.Advance(PhoneVerificationStore.ResendCooldown);
        await _service.PhoneStartAsync(new PhoneStartRequest("+573001234567"));
        await _service.PhoneVerifyAsync(new PhoneVerifyRequest("+573001234567", _sms.LastCode, "Luis"));
        var used = await Assert.ThrowsAsync<AppException>(() => _service.PhoneStartAsync(new PhoneStartRequest("+573001234567")));
        Assert.Equal(429, used.StatusCode);

        _time.Advance(PhoneVerificationStore.ResendCooldown);
        await _service.PhoneStartAsync(new PhoneStartRequest("+573001234567"));
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("abc")]
    [InlineData("+0123456789")]
    public void NormalizePhone_RejectsInvalidNumbers(string raw) =>
        Assert.Throws<AppException>(() => AuthService.NormalizePhone(raw));

    private sealed class StubGoogle : IGoogleTokenVerifier
    {
        public ExternalIdentity? Identity { get; set; }
        public Task<ExternalIdentity?> VerifyAsync(string idToken, CancellationToken ct = default) => Task.FromResult(Identity);
    }

    private sealed class StubFacebook : IFacebookTokenVerifier
    {
        public Task<ExternalIdentity?> VerifyAsync(string accessToken, CancellationToken ct = default) =>
            Task.FromResult<ExternalIdentity?>(null);
    }

    private sealed class CapturingSms : ISmsSender
    {
        public string LastNumber { get; private set; } = string.Empty;
        public string LastCode { get; private set; } = string.Empty;

        public Task SendAsync(string phoneNumber, string message, CancellationToken ct = default)
        {
            LastNumber = phoneNumber;
            LastCode = new string(message.Where(char.IsDigit).Take(6).ToArray());
            return Task.CompletedTask;
        }
    }

    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }
}
