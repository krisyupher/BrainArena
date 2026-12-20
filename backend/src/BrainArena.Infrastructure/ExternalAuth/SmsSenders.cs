using System.Net.Http.Headers;
using System.Text;
using BrainArena.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BrainArena.Infrastructure.ExternalAuth;

public class SmsOptions
{
    public const string SectionName = "Sms";
    /// <summary>None (phone sign-in hidden), Simulated (code only in the server log — dev only) or Twilio.</summary>
    public string Provider { get; set; } = "None";
    public TwilioOptions Twilio { get; set; } = new();
}

public class TwilioOptions
{
    public string AccountSid { get; set; } = string.Empty;
    public string AuthToken { get; set; } = string.Empty;
    /// <summary>A Twilio number in E.164, or a Messaging Service SID (starts with MG).</summary>
    public string From { get; set; } = string.Empty;
}

/// <summary>Never use outside local development: anyone reading the log can sign in as that number.</summary>
public class SimulatedSmsSender(ILogger<SimulatedSmsSender> logger) : ISmsSender
{
    public Task SendAsync(string phoneNumber, string message, CancellationToken ct = default)
    {
        logger.LogWarning("[Simulated SMS] to {Phone}: {Message}", phoneNumber, message);
        return Task.CompletedTask;
    }
}

public class DisabledSmsSender : ISmsSender
{
    public Task SendAsync(string phoneNumber, string message, CancellationToken ct = default) =>
        throw new InvalidOperationException("SMS is not configured.");
}

public class TwilioSmsSender(HttpClient http, IOptions<SmsOptions> options) : ISmsSender
{
    public async Task SendAsync(string phoneNumber, string message, CancellationToken ct = default)
    {
        var o = options.Value.Twilio;
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"https://api.twilio.com/2010-04-01/Accounts/{Uri.EscapeDataString(o.AccountSid)}/Messages.json");
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{o.AccountSid}:{o.AuthToken}")));

        var fromKey = o.From.StartsWith("MG", StringComparison.Ordinal) ? "MessagingServiceSid" : "From";
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["To"] = phoneNumber,
            [fromKey] = o.From,
            ["Body"] = message
        });

        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
    }
}
