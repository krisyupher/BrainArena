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
    Task SaveChangesAsync(CancellationToken ct = default);
}
