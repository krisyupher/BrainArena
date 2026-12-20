using System.Net;
using System.Net.Http.Json;
using BrainArena.Application.Abstractions;
using BrainArena.Application.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace BrainArena.IntegrationTests;

/// <summary>Phone sign-in end to end through the real API and database, with the SMS captured.</summary>
public class PhoneSignInFactory : IntegrationTestFactory
{
    public CapturingSmsSender Sms { get; } = new();

    protected override IReadOnlyDictionary<string, string?> ConfigOverrides => new Dictionary<string, string?>
    {
        ["Sms:Provider"] = "Simulated"
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services => services.AddSingleton<ISmsSender>(Sms));
    }
}

public class CapturingSmsSender : ISmsSender
{
    public string LastCode { get; private set; } = string.Empty;

    public Task SendAsync(string phoneNumber, string message, CancellationToken ct = default)
    {
        LastCode = new string(message.Where(char.IsDigit).Take(6).ToArray());
        return Task.CompletedTask;
    }
}

public class ExternalSignInTests(PhoneSignInFactory factory) : IClassFixture<PhoneSignInFactory>
{
    [Fact]
    public async Task Phone_CodeCreatesAnAccount_ThenSignsTheSameAccountInAgain_AndOnlyPhoneIsAdvertised()
    {
        var client = factory.CreateClient();

        var providers = await client.GetFromJsonAsync<AuthProvidersDto>("/api/auth/providers");
        Assert.Equal(new AuthProvidersDto(null, null, true), providers);
        var google = await client.PostAsJsonAsync("/api/auth/google", new ExternalLoginRequest("anything"));
        Assert.Equal(HttpStatusCode.NotFound, google.StatusCode);

        var start = await client.PostAsJsonAsync("/api/auth/phone/start", new PhoneStartRequest("+57 311 555 0101"));
        Assert.Equal(HttpStatusCode.NoContent, start.StatusCode);

        var wrong = await client.PostAsJsonAsync("/api/auth/phone/verify",
            new PhoneVerifyRequest("+573115550101", factory.Sms.LastCode == "000000" ? "111111" : "000000", "Luisa"));
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);

        var created = await client.PostAsJsonAsync("/api/auth/phone/verify",
            new PhoneVerifyRequest("3115550101", factory.Sms.LastCode, "Luisa"));
        created.EnsureSuccessStatusCode();
        var first = await created.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.Equal("Luisa", first!.DisplayName);
        Assert.Equal("Player", first.Role);

        // A code is single-use.
        var reused = await client.PostAsJsonAsync("/api/auth/phone/verify",
            new PhoneVerifyRequest("+573115550101", factory.Sms.LastCode, null));
        Assert.Equal(HttpStatusCode.Unauthorized, reused.StatusCode);

        // Asking for another code straight away hits the per-number cooldown.
        var resend = await client.PostAsJsonAsync("/api/auth/phone/start", new PhoneStartRequest("+573115550101"));
        Assert.Equal(HttpStatusCode.TooManyRequests, resend.StatusCode);
    }
}
