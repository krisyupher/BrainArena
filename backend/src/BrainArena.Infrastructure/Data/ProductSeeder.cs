using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;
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
        // Every game is a product: free for FreePlay:DailyMinutes a day, unlimited once bought.
        new() { Key = "multiple-choice", Name = "Opción múltiple", PriceCop = 9900 },
        new() { Key = "calculation", Name = "Cálculo", PriceCop = 9900 },
        new() { Key = "simon-memory", Name = "Memoria Simón", PriceCop = 9900 },
        new() { Key = "flash-arithmetic", Name = "Suma rápida", PriceCop = 9900 },
        new() { Key = "equations", Name = "Resolver ecuaciones", PriceCop = 14900 },
        new() { Key = "transcription", Name = "Transcripción", PriceCop = 14900 },

        // Styles for the whole app. About US$2 (7.900) and US$3 (11.900) at ~4.000 COP per dollar.
        new() { Key = "theme-ocean", Name = "Océano profundo", Kind = ProductKind.Theme, PriceCop = 7900 },
        new() { Key = "theme-forest", Name = "Bosque esmeralda", Kind = ProductKind.Theme, PriceCop = 7900 },
        new() { Key = "theme-sunset", Name = "Atardecer", Kind = ProductKind.Theme, PriceCop = 7900 },
        new() { Key = "theme-neon", Name = "Neón synthwave", Kind = ProductKind.Theme, PriceCop = 11900 },
        new() { Key = "theme-royal", Name = "Oro real", Kind = ProductKind.Theme, PriceCop = 11900 },
        new() { Key = "theme-sakura", Name = "Sakura", Kind = ProductKind.Theme, PriceCop = 11900 }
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
