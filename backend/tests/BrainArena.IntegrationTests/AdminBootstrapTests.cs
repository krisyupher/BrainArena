using System.Net.Http.Json;
using BrainArena.Application.Auth;
using BrainArena.Domain.Enums;
using BrainArena.Infrastructure.Auth;
using BrainArena.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BrainArena.IntegrationTests;

public class AdminBootstrapTests(IntegrationTestFactory factory) : IClassFixture<IntegrationTestFactory>
{
    [Fact]
    public async Task Bootstrap_CreatesAnAdminOnce_AndNeverPromotesAnExistingPlayer()
    {
        var client = factory.CreateClient();
        const string existing = "player@arena.test";
        const string admin = "admin@arena.test";
        var registration = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(existing, "Test-only-password", "Player"));
        registration.EnsureSuccessStatusCode();

        var config = factory.Services.GetRequiredService<IConfiguration>();
        config["Admin:Password"] = Guid.NewGuid().ToString("N");
        config["Admin:Email"] = admin;
        await AdminSeeder.SeedAsync(factory.Services);
        await AdminSeeder.SeedAsync(factory.Services);
        config["Admin:Email"] = existing;
        await Assert.ThrowsAsync<InvalidOperationException>(() => AdminSeeder.SeedAsync(factory.Services));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BrainArenaDbContext>();
        Assert.Equal(UserRole.Player, (await db.Users.SingleAsync(u => u.Email == existing)).Role);
        Assert.Equal(UserRole.Admin, (await db.Users.SingleAsync(u => u.Email == admin)).Role);
    }
}
