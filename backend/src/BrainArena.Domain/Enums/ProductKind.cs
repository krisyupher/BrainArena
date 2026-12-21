namespace BrainArena.Domain.Enums;

/// <summary>What a store product unlocks.</summary>
public enum ProductKind
{
    /// <summary>A game mode: its key is the mode key, and buying it lets you host shared rooms of it.</summary>
    Game,

    /// <summary>A visual style for the whole app: its key is "theme-" + the style's name in the frontend.</summary>
    Theme
}
