using BrainArena.Application.Abstractions;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;
using BrainArena.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BrainArena.Infrastructure.Repositories;

public class StoreRepository(BrainArenaDbContext db) : IStoreRepository
{
    public Task<List<Product>> GetActiveProductsAsync(CancellationToken ct = default) =>
        db.Products.Where(p => p.IsActive).OrderBy(p => p.PriceCop).ToListAsync(ct);

    public Task<Product?> GetProductAsync(string key, CancellationToken ct = default) =>
        db.Products.FirstOrDefaultAsync(p => p.Key == key, ct);

    public Task<Purchase?> GetPurchaseAsync(Guid userId, string productKey, CancellationToken ct = default) =>
        db.Purchases.FirstOrDefaultAsync(p => p.UserId == userId && p.ProductKey == productKey, ct);

    public Task<Purchase?> GetPurchaseByIdAsync(Guid purchaseId, CancellationToken ct = default) =>
        db.Purchases.FirstOrDefaultAsync(p => p.Id == purchaseId, ct);

    public Task<HashSet<string>> GetCompletedProductKeysAsync(Guid userId, CancellationToken ct = default) =>
        db.Purchases
            .Where(p => p.UserId == userId && p.Status == PurchaseStatus.Completed)
            .Select(p => p.ProductKey)
            .ToHashSetAsync(ct);

    public async Task AddPurchaseAsync(Purchase purchase, CancellationToken ct = default) =>
        await db.Purchases.AddAsync(purchase, ct);

    public Task<List<HostedMatchTime>> GetHostedMatchTimesAsync(Guid userId, DateTimeOffset since, CancellationToken ct = default) =>
        db.Matches
            .Where(m => m.StartedAt != null
                        && m.StartedAt >= since
                        && m.Room!.HostUserId == userId
                        && !db.TournamentRoundRooms.Any(t => t.RoomId == m.RoomId))
            .Select(m => new HostedMatchTime(m.Room!.GameMode, m.StartedAt!.Value, m.EndedAt, m.Room.QuestionCount, m.Room.SecondsPerQuestion))
            .ToListAsync(ct);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}
