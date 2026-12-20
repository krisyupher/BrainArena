namespace BrainArena.Domain.Entities;

/// <summary>A player's Elo in one game mode. The overall rating is the average of these (never stored).</summary>
public class PlayerRating
{
    public Guid UserId { get; set; }
    /// <summary>The game mode key (same string as Room.GameMode).</summary>
    public required string GameMode { get; set; }
    public int Rating { get; set; }
    public int PeakRating { get; set; }
    public int GamesPlayed { get; set; }
    /// <summary>Matches finished in first place.</summary>
    public int Wins { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public User? User { get; set; }
}
