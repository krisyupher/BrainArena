using BrainArena.Api;
using BrainArena.Application.Abstractions;
using BrainArena.Infrastructure;
using BrainArena.Infrastructure.Data;
using BrainArena.Infrastructure.Payments;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace BrainArena.IntegrationTests;

public class ProductionConfigurationTests
{
    private const string Database = "Host=db.test;Database=game;Username=test;Password=test-only;SSL Mode=VerifyFull";

    private static IConfigurationRoot Settings() => new ConfigurationBuilder()
        .SetBasePath(AppContext.BaseDirectory)
        .AddJsonFile("appsettings.json")
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = Database,
            ["Jwt:SigningKey"] = Guid.NewGuid().ToString("N"),
            ["AllowedHosts"] = "api.test;arena.test",
            ["Cors:AllowedOrigin"] = "https://arena.test"
        }).Build();

    [Fact]
    public void SharedSettings_HaveNoBootstrapSecretsOrDevelopmentFallbacks()
    {
        var settings = new ConfigurationBuilder().SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json").Build();
        foreach (var name in new[] { "Jwt:SigningKey", "ConnectionStrings:Default", "Admin:Email", "Admin:Password" })
            Assert.True(string.IsNullOrEmpty(settings[name]));
        Assert.Equal("None", settings["Sms:Provider"]);
        Assert.Equal("Disabled", settings["Store:PaymentProvider"]);
        var error = Assert.Throws<InvalidOperationException>(() => ProductionConfiguration.Validate(settings));
        Assert.Contains("ConnectionStrings:Default", error.Message);
        Assert.Contains("Jwt:SigningKey", error.Message);
        Assert.Contains("AllowedHosts", error.Message);
        Assert.Contains("Cors:AllowedOrigin", error.Message);
    }

    [Fact]
    public void MinimalSettings_AllowPlayWithoutAnAdminOrExternalAccountsOrCheckout()
    {
        var settings = Settings();
        ProductionConfiguration.Validate(settings);
        using var services = new ServiceCollection().AddInfrastructure(settings).BuildServiceProvider();
        using var scope = services.CreateScope();
        var gateway = scope.ServiceProvider.GetRequiredService<IPaymentGateway>();
        Assert.IsType<DisabledPaymentGateway>(gateway);
        Assert.False(gateway.CompletesImmediately);
        Assert.False(gateway.IsWebhookAuthentic(null, null, "123"));
    }

    [Theory]
    [InlineData("Jwt:SigningKey", "too-short")]
    [InlineData("Jwt:SigningKey", "dev-only-signing-key-change-before-any-real-deployment-32bytes+")]
    [InlineData("Jwt:ExpiryDays", "0")]
    [InlineData("Admin:Password", "ChangeMe123!")]
    [InlineData("Admin:Email", "not-an-email")]
    [InlineData("AllowedHosts", "api.test;*")]
    [InlineData("AllowedHosts", "https://api.test")]
    [InlineData("Cors:AllowedOrigin", "http://localhost:4200")]
    [InlineData("Cors:AllowedOrigin", "https://*")]
    [InlineData("Cors:AllowedOrigin", "https://arena.test/")]
    [InlineData("Cors:AllowedOrigin", "https://arena.test/path")]
    [InlineData("Cors:AllowedOrigin", "https://name:password@arena.test")]
    [InlineData("Store:PaymentProvider", "Simulated")]
    [InlineData("Store:PaymentProvider", "Mercadopago")]
    [InlineData("Sms:Provider", "Simulated")]
    [InlineData("ForwardedHeaders:Enabled", "invalid")]
    [InlineData("Auth:Facebook:AppId", "123")]
    public void UnsafeOrIncompleteDefaults_AreRejected(string name, string value)
    {
        var settings = Settings();
        settings[name] = value;
        var error = Assert.Throws<InvalidOperationException>(() => ProductionConfiguration.Validate(settings));
        Assert.Contains(name, error.Message);
    }

    [Theory]
    [InlineData("Host=test;Port=not-a-number;Password=secret-value")]
    [InlineData("Host=test;Username=test;Database=db;Password=secret-value")]
    [InlineData("Host=test;Username=test;Database=db;Password=secret-value;SSL Mode=Require")]
    [InlineData("Host=test;Username=test;Database=db;Password=brainarena_dev_password;SSL Mode=VerifyFull")]
    [InlineData(Database + ";Include Error Detail=true")]
    [InlineData(Database + ";Log Parameters=true")]
    public void InvalidDatabase_DoesNotDiscloseConnectionStringOrParserErrors(string value)
    {
        var settings = Settings();
        settings["ConnectionStrings:Default"] = value;
        var error = Assert.Throws<InvalidOperationException>(() => ProductionConfiguration.Validate(settings));
        Assert.Contains("ConnectionStrings:Default", error.Message);
        Assert.DoesNotContain("Password=", error.ToString());
        Assert.DoesNotContain("secret-value", error.ToString());
        Assert.Null(error.InnerException);
    }

    [Theory]
    [InlineData("true", "dpg-abc123-a", "Require", true)]
    [InlineData("true", "dpg-abc123-a", "Prefer", false)]
    [InlineData("true", "dpg-abc123-a.ohio-postgres.render.com", "Require", false)]
    [InlineData("true", "dpg-abc123-a,db.test", "Require", false)]
    [InlineData("true", "db.test", "Require", false)]
    [InlineData(null, "dpg-abc123-a", "Require", false)]
    public void UnverifiedCertificate_IsAcceptedOnlyForRendersPrivateDatabase(
        string? render, string host, string sslMode, bool accepted)
    {
        var settings = Settings();
        settings["RENDER"] = render;
        settings["ConnectionStrings:Default"] =
            $"Host={host};Database=game;Username=test;Password=test-only;SSL Mode={sslMode}";
        var error = Record.Exception(() => ProductionConfiguration.Validate(settings));
        Assert.Equal(accepted, error is null);
    }

    [Fact]
    public void DatabaseAddress_IsConvertedWithItsPasswordAndTls()
    {
        var db = new NpgsqlConnectionStringBuilder(
            PostgresConnection.Normalize("postgresql://game_user:p%40ss%3Aword@dpg-abc123-a/game"));
        Assert.Equal(("dpg-abc123-a", 5432, "game", "game_user", "p@ss:word", SslMode.Require),
            (db.Host, db.Port, db.Database, db.Username, db.Password, db.SslMode));

        var remote = new NpgsqlConnectionStringBuilder(
            PostgresConnection.Normalize("postgres://game_user:secret@db.test:6432/game"));
        Assert.Equal((6432, SslMode.VerifyFull), (remote.Port, remote.SslMode));
        Assert.Equal(Database, PostgresConnection.Normalize(Database));
    }

    [Theory]
    [InlineData("true", "postgresql://test:secret-value@dpg-abc123-a/game", true)]
    [InlineData(null, "postgresql://test:secret-value@dpg-abc123-a/game", false)]
    [InlineData(null, "postgresql://test:secret-value@db.test/game", true)]
    [InlineData("true", "postgresql://test:secret-value@dpg-abc123-a/game?sslmode=disable", false)]
    [InlineData("true", "postgresql://test:secret-value@/game", false)]
    [InlineData("true", "postgresql://test@dpg-abc123-a/game", false)]
    public void DatabaseAddress_FollowsTheSameRules(string? render, string address, bool accepted)
    {
        var settings = Settings();
        settings["RENDER"] = render;
        settings["ConnectionStrings:Default"] = address;
        var error = Record.Exception(() => ProductionConfiguration.Validate(settings));
        Assert.Equal(accepted, error is null);
        Assert.DoesNotContain("secret-value", error?.ToString() ?? "");
    }

    [Fact]
    public void Bootstrap_RequiresBothFieldsAndASeparateStrongPassword()
    {
        var settings = Settings();
        settings["Admin:Email"] = "owner@arena.test";
        foreach (var password in new[] { null, "ChangeMe123!", settings["Jwt:SigningKey"] })
        {
            settings["Admin:Password"] = password;
            var error = Assert.Throws<InvalidOperationException>(() => ProductionConfiguration.Validate(settings));
            Assert.Contains("Admin:Password", error.Message);
            if (password is not null)
                Assert.DoesNotContain(password, error.Message);
        }
        settings["Admin:Password"] = Guid.NewGuid().ToString("N");
        ProductionConfiguration.Validate(settings);
    }

    [Fact]
    public void Forwarding_RequiresTrustedAddressesAndRefusesTheGlobalSwitch()
    {
        var settings = Settings();
        settings["ForwardedHeaders:Enabled"] = "true";
        Assert.Throws<InvalidOperationException>(() => ProductionConfiguration.Validate(settings));
        settings["ForwardedHeaders:KnownProxies:0"] = "*";
        Assert.Throws<InvalidOperationException>(() => ProductionConfiguration.Validate(settings));
        settings["ForwardedHeaders:KnownProxies:0"] = "192.0.2.15";
        ProductionConfiguration.Validate(settings);
        settings["FORWARDEDHEADERS_ENABLED"] = "true";
        Assert.Throws<InvalidOperationException>(() => ProductionConfiguration.Validate(settings));
    }

    [Fact]
    public void ExternalProviders_RequireCompleteSettingsAndTrustedUrls()
    {
        var settings = Settings();
        settings["Sms:Provider"] = "Twilio";
        settings["Store:PaymentProvider"] = "MercadoPago";
        var error = Assert.Throws<InvalidOperationException>(() => ProductionConfiguration.Validate(settings));
        Assert.Contains("Sms:Twilio", error.Message);
        Assert.Contains("MercadoPago:AccessToken", error.Message);

        foreach (var key in new[] { "Sms:Twilio:AccountSid", "Sms:Twilio:AuthToken", "Sms:Twilio:From",
                     "MercadoPago:AccessToken", "MercadoPago:WebhookSecret", "Auth:Facebook:AppId", "Auth:Facebook:AppSecret" })
            settings[key] = "test-only";
        settings["MercadoPago:PublicApiBaseUrl"] = "https://api.test";
        settings["MercadoPago:FrontendBaseUrl"] = settings["Cors:AllowedOrigin"];
        ProductionConfiguration.Validate(settings);
        settings["MercadoPago:ApiBaseUrl"] = "https://other.test";
        Assert.Throws<InvalidOperationException>(() => ProductionConfiguration.Validate(settings));
    }
}
