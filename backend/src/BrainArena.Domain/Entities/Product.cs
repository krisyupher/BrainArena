namespace BrainArena.Domain.Entities;

/// <summary>
/// A store item. Its key is the game mode it unlocks, so buying "flash-arithmetic" lets the buyer host
/// multiplayer servers of that mode. Solo practice of every product stays free for everyone.
/// </summary>
public class Product
{
    public required string Key { get; set; }
    public required string Name { get; set; }
    public int PriceCop { get; set; }
    public bool IsActive { get; set; } = true;
}
