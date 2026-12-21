using BrainArena.Domain.Enums;

namespace BrainArena.Application.Ratings;

/// <summary>
/// A room's difficulty comes from its players' Elo in that game, not from the creator's choice:
/// the average rating at match start picks one level for everyone (fair in shared rooms; in solo
/// practice it is only the starting point, since adaptive modes move it round to round).
/// </summary>
public static class RatingDifficulty
{
    /// <summary>Below this average the room plays Easy. New players (1200) land on Medium.</summary>
    public const int MediumFrom = 1150;

    /// <summary>From this average the room plays Hard.</summary>
    public const int HardFrom = 1350;

    public static Difficulty FromRating(int averageRating) => averageRating switch
    {
        < MediumFrom => Difficulty.Easy,
        < HardFrom => Difficulty.Medium,
        _ => Difficulty.Hard
    };
}
