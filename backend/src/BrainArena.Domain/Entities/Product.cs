using BrainArena.Domain.Enums;

namespace BrainArena.Domain.Entities;

/// <summary>
/// A store item. A game's key is the game mode it unlocks, so buying "flash-arithmetic" lets the buyer
/// host multiplayer servers of that mode (solo practice stays free for everyone). A theme's key is
/// "theme-" + the style name the frontend applies; dark and light are free and never sold.
/// </summary>
public class Product
{
    public required string Key { get; set; }
    public required string Name { get; set; }
    public ProductKind Kind { get; set; } = ProductKind.Game;
    public int PriceCop { get; set; }
    public bool IsActive { get; set; } = true;
}
