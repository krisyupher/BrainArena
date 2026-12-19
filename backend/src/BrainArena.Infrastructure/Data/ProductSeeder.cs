using BrainArena.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainArena.Infrastructure.Data;

/// <summary>
/// Adds any store product that's missing, so new products ship by adding a row here. Prices are
/// placeholders in COP — change them before opening the store to real payments.
/// </summary>
public static class ProductSeeder
{
    private static readonly Product[] Catalog =
    [
        new() { Key = "flash-arithmetic", Name = "Suma rápida", PriceCop = 9900 },
        new() { Key = "equations", Name = "Resolver ecuaciones", PriceCop = 14900 },
        new() { Key = "transcription", Name = "Transcripción", PriceCop = 14900 }
    ];

    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BrainArenaDbContext>();

        var existing = await db.Products.Select(p => p.Key).ToListAsync();
        var missing = Catalog.Where(p => !existing.Contains(p.Key)).ToList();
        if (missing.Count == 0)
        {
            return;
        }

        db.Products.AddRange(missing);
        await db.SaveChangesAsync();
    }
}
