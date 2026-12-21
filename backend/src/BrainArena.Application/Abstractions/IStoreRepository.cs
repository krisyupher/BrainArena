using BrainArena.Domain.Entities;

namespace BrainArena.Application.Abstractions;

public interface IStoreRepository
{
    Task<List<Product>> GetActiveProductsAsync(CancellationToken ct = default);
    Task<Product?> GetProductAsync(string key, CancellationToken ct = default);
    Task<Purchase?> GetPurchaseAsync(Guid userId, string productKey, CancellationToken ct = default);
    Task<Purchase?> GetPurchaseByIdAsync(Guid purchaseId, CancellationToken ct = default);
    Task<HashSet<string>> GetCompletedProductKeysAsync(Guid userId, CancellationToken ct = default);
    Task AddPurchaseAsync(Purchase purchase, CancellationToken ct = default);

    /// <summary>
    /// Matches started since <paramref name="since"/> in rooms the user created themselves (tournament round
    /// rooms excluded). This is what spends a game's daily free time.
    /// </summary>
    Task<List<HostedMatchTime>> GetHostedMatchTimesAsync(Guid userId, DateTimeOffset since, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}

/// <param name="EndedAt">Null while the match is still being played.</param>
public record HostedMatchTime(string GameMode, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, int QuestionCount, int SecondsPerQuestion);
