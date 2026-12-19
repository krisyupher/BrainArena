using BrainArena.Domain.Enums;

namespace BrainArena.Domain.Entities;

public class Purchase
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public required string ProductKey { get; set; }
    public PurchaseStatus Status { get; set; } = PurchaseStatus.Pending;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? ExternalPaymentId { get; set; }

    public User? User { get; set; }
    public Product? Product { get; set; }
}
