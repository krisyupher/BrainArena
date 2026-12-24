using System.Net;
using System.Text;
using System.Text.Json.Serialization;
using BrainArena.Api;
using BrainArena.Api.Auth;
using BrainArena.Api.Background;
using BrainArena.Api.Hubs;
using BrainArena.Api.Matches;
using BrainArena.Api.Middleware;
using BrainArena.Api.RateLimiting;
using BrainArena.Application;
using BrainArena.Application.Abstractions;
using BrainArena.Application.Matches;
using BrainArena.Application.Rooms;
using BrainArena.Application.Store;
using BrainArena.Infrastructure;
using BrainArena.Infrastructure.Auth;
using BrainArena.Infrastructure.Data;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

var checkConfig = args.Contains("--check-config", StringComparer.Ordinal);
if (!builder.Environment.IsDevelopment() || checkConfig)
{
    try
    {
        ProductionConfiguration.Validate(builder.Configuration);
    }
    catch (InvalidOperationException error)
    {
        Console.Error.WriteLine(error.Message);
        Environment.ExitCode = 1;
        return;
    }

    if (checkConfig)
    {
        Console.WriteLine("Production configuration validated. No database connection was opened.");
        return;
    }
}

var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
    ?? throw new InvalidOperationException("Jwt configuration section is missing.");
var allowedOrigin = builder.Configuration["Cors:AllowedOrigin"]
    ?? throw new InvalidOperationException("Cors:AllowedOrigin is missing.");

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<IRoomNotifier, RoomNotifier>();
builder.Services.AddScoped<ITournamentNotifier, TournamentNotifier>();
builder.Services.AddSingleton<RoomConnectionTracker>();
builder.Services.AddSingleton<IMatchOrchestrator, MatchOrchestrator>();
builder.Services.Configure<MatchTimingOptions>(builder.Configuration.GetSection(MatchTimingOptions.SectionName));
// Read when first resolved, so a test host's configuration overrides apply.
builder.Services.AddSingleton(sp =>
    sp.GetRequiredService<IConfiguration>().GetSection(FreePlayOptions.SectionName).Get<FreePlayOptions>() ?? new FreePlayOptions());
builder.Services.AddSingleton(sp =>
    sp.GetRequiredService<IConfiguration>().GetSection(MultiplayerRoomOptions.SectionName).Get<MultiplayerRoomOptions>() ?? new MultiplayerRoomOptions());
builder.Services.AddSingleton(sp =>
    sp.GetRequiredService<IConfiguration>().GetSection(MultipleChoiceOptions.SectionName).Get<MultipleChoiceOptions>() ?? new MultipleChoiceOptions());
builder.Services.AddSingleton(sp =>
    sp.GetRequiredService<IConfiguration>().GetSection(SimonMemoryOptions.SectionName).Get<SimonMemoryOptions>() ?? new SimonMemoryOptions());
builder.Services.AddSingleton(sp =>
    sp.GetRequiredService<IConfiguration>().GetSection(FlashArithmeticOptions.SectionName).Get<FlashArithmeticOptions>() ?? new FlashArithmeticOptions());
builder.Services.Configure<GuestCleanupOptions>(builder.Configuration.GetSection(GuestCleanupOptions.SectionName));
builder.Services.AddHostedService<GuestCleanupService>();
builder.Services.AddBrainArenaRateLimiting(builder.Configuration);

// Only the isolated development Compose network can opt in without an explicit proxy list.
var trustForwardedHeaders = builder.Configuration.GetValue<bool>("ForwardedHeaders:Enabled");
if (trustForwardedHeaders)
{
    var proxies = builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [];
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        foreach (var proxy in proxies)
            options.KnownProxies.Add(IPAddress.Parse(proxy));
    });
}

builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi();
builder.Services.AddSignalR();

builder.Services.AddCors(options =>
{
    options.AddPolicy("WebClient", policy =>
        policy.WithOrigins(allowedOrigin)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials());
});

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1)
        };
        options.Events = new JwtBearerEvents
        {
            // SignalR's WebSocket handshake can't send an Authorization header, so it passes
            // the token as a query string parameter instead.
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(accessToken) &&
                    context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization(AuthPolicies.Configure);

// JWTs use Jwt:SigningKey. No Data Protection payload needs to outlive this API instance.
// Configure the repository itself, as the framework also warms up the key ring on startup.
if (!builder.Environment.IsDevelopment())
    builder.Services.AddDataProtection()
        .AddKeyManagementOptions(options => options.XmlRepository = new InMemoryKeyRepository());

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<BrainArenaDbContext>();
    await db.Database.MigrateAsync();
}
await AdminSeeder.SeedAsync(app.Services);
await QuestionSeeder.SeedAsync(app.Services);
await ProductSeeder.SeedAsync(app.Services);
// Matches live in memory: any room still "in progress" now was cut off by the restart.
await AbandonedMatches.CloseAllAsync(app.Services);

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

if (trustForwardedHeaders)
{
    app.UseForwardedHeaders();
}

app.UseMiddleware<ExceptionHandlingMiddleware>();

app.UseCors("WebClient");

if (!app.Environment.IsDevelopment())
{
    // Browser WebSocket handshakes do not use CORS preflight.
    app.UseWebSockets(new WebSocketOptions { AllowedOrigins = { allowedOrigin } });
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter(); // after authentication: the room-creation policy partitions by user id

// Liveness never touches the database, so frequent polling cannot keep a serverless one awake.
app.MapGet("/health/live", () => Results.Ok(new { status = "ok" })).ExcludeFromDescription();
// Readiness is for confirming a release: the process is up and its database answers.
app.MapGet("/health/ready", async (BrainArenaDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct)
        ? Results.Ok(new { status = "ok" })
        : Results.Json(new { status = "unavailable" }, statusCode: StatusCodes.Status503ServiceUnavailable))
    .ExcludeFromDescription();

app.MapControllers();
app.MapHub<RoomHub>("/hubs/room");

app.Run();

// Marker so WebApplicationFactory<Program> in BrainArena.IntegrationTests can find the entry point.
public partial class Program;
