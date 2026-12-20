namespace BrainArena.Domain.Entities;

public class MatchPlayer
{
    public Guid MatchId { get; set; }
    public Guid UserId { get; set; }
    public int Score { get; set; }
    public int? FinalRank { get; set; }

    /// <summary>Elo in the room's game mode before/after this match. Null for unrated matches (practice, guests).</summary>
    public int? RatingBefore { get; set; }
    public int? RatingAfter { get; set; }

    public Match? Match { get; set; }
    public User? User { get; set; }
}
