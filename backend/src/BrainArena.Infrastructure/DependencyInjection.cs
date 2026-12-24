using BrainArena.Application.Abstractions;
using BrainArena.Application.Matches;
using BrainArena.Infrastructure.Auth;
using BrainArena.Infrastructure.Data;
using BrainArena.Infrastructure.ExternalAuth;
using BrainArena.Infrastructure.Payments;
using System.Net.Http.Headers;
using Microsoft.Extensions.Options;
using BrainArena.Infrastructure.Matches;
using BrainArena.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace BrainArena.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<BrainArenaDbContext>(options =>
            options.UseNpgsql(PooledConnectionString(PostgresConnection.Normalize(config.GetConnectionString("Default")))));

        services.Configure<JwtOptions>(config.GetSection(JwtOptions.SectionName));

        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IStoreRepository, StoreRepository>();
        services.Configure<MercadoPagoOptions>(config.GetSection(MercadoPagoOptions.SectionName));
        services.AddHttpClient<MercadoPagoGateway>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<MercadoPagoOptions>>().Value;
            client.BaseAddress = new Uri(options.ApiBaseUrl);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.AccessToken);
        });
        var paymentProvider = config["Store:PaymentProvider"];
        services.AddScoped<IPaymentGateway>(sp => paymentProvider switch
        {
            "MercadoPago" => sp.GetRequiredService<MercadoPagoGateway>(),
            "Simulated" => new SimulatedPaymentGateway(),
            _ => new DisabledPaymentGateway()
        });
        services.AddScoped<IGuestCleanup, GuestCleanup>();
        services.AddScoped<IRoomRepository, RoomRepository>();
        services.AddScoped<IRatingRepository, RatingRepository>();
        services.AddScoped<IQuestionRepository, QuestionRepository>();
        services.AddScoped<IChatRepository, ChatRepository>();
        services.AddScoped<ITournamentRepository, TournamentRepository>();
        services.AddScoped<IMatchResultsService, MatchResultsService>();
        services.AddScoped<IPasswordHasher, PasswordHasher>();
        services.AddScoped<IJwtTokenService, JwtTokenService>();

        // Sign-in with Google / Facebook / phone. Each one is off until its settings are filled in.
        services.Configure<FacebookOptions>(config.GetSection(FacebookOptions.SectionName));
        services.Configure<SmsOptions>(config.GetSection(SmsOptions.SectionName));
        var smsProvider = config[$"{SmsOptions.SectionName}:Provider"] ?? "None";
        var facebookConfigured = !string.IsNullOrWhiteSpace(config["Auth:Facebook:AppId"])
            && !string.IsNullOrWhiteSpace(config["Auth:Facebook:AppSecret"]);
        services.AddSingleton(new ExternalAuthSettings(
            config["Auth:Google:ClientId"],
            facebookConfigured ? config["Auth:Facebook:AppId"] : null,
            PhoneEnabled: smsProvider is "Simulated" or "Twilio"));
        services.AddHttpClient<IGoogleTokenVerifier, GoogleTokenVerifier>();
        services.AddHttpClient<IFacebookTokenVerifier, FacebookTokenVerifier>();
        services.AddHttpClient<TwilioSmsSender>();
        services.AddScoped<ISmsSender>(sp => smsProvider switch
        {
            "Twilio" => sp.GetRequiredService<TwilioSmsSender>(),
            "Simulated" => ActivatorUtilities.CreateInstance<SimulatedSmsSender>(sp),
            _ => new DisabledSmsSender()
        });

        return services;
    }

    /// <summary>
    /// Npgsql's default of 100 connections can use up every slot of a small managed PostgreSQL. A 300-player load
    /// test failed with it and passed with 20. An explicit, different "Maximum Pool Size" is respected.
    /// </summary>
    private static string? PooledConnectionString(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return value;
        var builder = new NpgsqlConnectionStringBuilder(value);
        if (builder.MaxPoolSize == 100)
            builder.MaxPoolSize = 20;
        return builder.ConnectionString;
    }
}
