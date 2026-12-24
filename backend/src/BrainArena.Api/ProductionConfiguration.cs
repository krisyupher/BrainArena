using System.Net;
using System.Net.Mail;
using System.Text;
using BrainArena.Application.Abstractions;
using BrainArena.Infrastructure.Data;
using Npgsql;

namespace BrainArena.Api;

/// <summary>Validate before registration, migrations or seeding. Diagnostics contain keys, never values.</summary>
internal static class ProductionConfiguration
{
    public static void Validate(IConfiguration config)
    {
        var errors = new List<string>();
        bool Missing(string key) => string.IsNullOrWhiteSpace(config[key]);

        if (!ValidDatabase(config.GetConnectionString("Default"), onRender: config["RENDER"] == "true"))
            errors.Add("ConnectionStrings:Default (PostgreSQL credentials and SSL Mode=VerifyFull)");

        var key = config["Jwt:SigningKey"]?.Trim() ?? "";
        if (Encoding.UTF8.GetByteCount(key) < 32 || key.StartsWith("dev-only-", StringComparison.OrdinalIgnoreCase))
            errors.Add("Jwt:SigningKey (at least 32 random bytes)");
        if (Missing("Jwt:Issuer") || Missing("Jwt:Audience") ||
            !int.TryParse(config["Jwt:ExpiryDays"], out var days) || days <= 0)
            errors.Add("Jwt:Issuer, Jwt:Audience and positive Jwt:ExpiryDays");

        // Leaving both unset disables bootstrap. Existing admins do not need a stored bootstrap password.
        if (!Missing("Admin:Email") || !Missing("Admin:Password"))
        {
            var email = config["Admin:Email"]?.Trim();
            if (!MailAddress.TryCreate(email, out var address) || address.Address != email || !address.Host.Contains('.'))
                errors.Add("Admin:Email");
            var password = config["Admin:Password"]?.Trim();
            if (password is not { Length: >= 16 } || password == key)
                errors.Add("Admin:Password (at least 16 characters, distinct from the JWT key)");
        }

        if (!IsHttpsOrigin(config["Cors:AllowedOrigin"]))
            errors.Add("Cors:AllowedOrigin (one HTTPS origin without a trailing slash)");
        var hosts = (config["AllowedHosts"] ?? "").Split(';', StringSplitOptions.TrimEntries);
        if (hosts.Any(host => Uri.CheckHostName(host) == UriHostNameType.Unknown || host.Contains('*')))
            errors.Add("AllowedHosts (explicit host names separated by semicolons)");

        // The built-in opt-in accepts forwarded headers without our proxy allowlist.
        if (string.Equals(config["FORWARDEDHEADERS_ENABLED"], "true", StringComparison.OrdinalIgnoreCase))
            errors.Add("ASPNETCORE_FORWARDEDHEADERS_ENABLED (use ForwardedHeaders:Enabled with KnownProxies)");
        if (!bool.TryParse(config["ForwardedHeaders:Enabled"] ?? "false", out var enabled))
            errors.Add("ForwardedHeaders:Enabled (true or false)");
        if (enabled)
        {
            var proxies = config.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>();
            if (proxies is not { Length: > 0 } || proxies.Any(value => !IPAddress.TryParse(value, out _)))
                errors.Add("ForwardedHeaders:KnownProxies (explicit proxy IP addresses)");
        }

        if (Missing("Auth:Facebook:AppId") != Missing("Auth:Facebook:AppSecret"))
            errors.Add("Auth:Facebook:AppId and Auth:Facebook:AppSecret");
        if (config["Sms:Provider"] is not ("None" or "Twilio"))
            errors.Add("Sms:Provider (None or Twilio)");
        if (config["Sms:Provider"] == "Twilio" &&
            (Missing("Sms:Twilio:AccountSid") || Missing("Sms:Twilio:AuthToken") || Missing("Sms:Twilio:From")))
            errors.Add("Sms:Twilio:AccountSid, AuthToken and From");

        if (config["Store:PaymentProvider"] is not (IPaymentGateway.DisabledMode or "MercadoPago"))
            errors.Add("Store:PaymentProvider (Disabled or MercadoPago)");
        if (config["Store:PaymentProvider"] == "MercadoPago")
        {
            if (Missing("MercadoPago:AccessToken") || Missing("MercadoPago:WebhookSecret"))
                errors.Add("MercadoPago:AccessToken and MercadoPago:WebhookSecret");
            if (config["MercadoPago:ApiBaseUrl"] != "https://api.mercadopago.com" ||
                !IsHttpsOrigin(config["MercadoPago:PublicApiBaseUrl"]) ||
                config["MercadoPago:FrontendBaseUrl"] != config["Cors:AllowedOrigin"])
                errors.Add("MercadoPago:ApiBaseUrl, PublicApiBaseUrl and FrontendBaseUrl (match the web origin)");
        }

        if (errors.Count > 0)
            throw new InvalidOperationException("Invalid production configuration. Check " + string.Join(", ", errors));
    }

    private static bool IsHttpsOrigin(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
        !uri.IsLoopback && uri.UserInfo.Length == 0 && uri.GetLeftPart(UriPartial.Authority) == value;

    private static bool ValidDatabase(string? value, bool onRender)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;
        try
        {
            var db = new NpgsqlConnectionStringBuilder(PostgresConnection.Normalize(value));
            return !string.IsNullOrWhiteSpace(db.Host) && !string.IsNullOrWhiteSpace(db.Database) &&
                   !string.IsNullOrWhiteSpace(db.Username) && !string.IsNullOrWhiteSpace(db.Password) &&
                   db.Password != "brainarena_dev_password" &&
                   (db.SslMode == SslMode.VerifyFull ||
                    (onRender && db.SslMode == SslMode.Require && IsRenderPrivateDatabase(db.Host))) &&
                   !db.IncludeErrorDetail && !db.LogParameters;
        }
        catch (Exception error) when (error is ArgumentException or FormatException or OverflowException)
        {
            // A parser exception can include parts of the connection string.
            return false;
        }
    }

    /// <summary>
    /// Render's private database names have no domain and resolve only inside its network, where the server
    /// certificate is self-signed and cannot be verified. Public names contain dots and still need VerifyFull.
    /// </summary>
    private static bool IsRenderPrivateDatabase(string host) =>
        host.StartsWith("dpg-", StringComparison.Ordinal) && host.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
}
