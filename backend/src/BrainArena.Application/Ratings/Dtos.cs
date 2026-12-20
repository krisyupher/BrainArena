namespace BrainArena.Application.Ratings;

/// <summary>"overall" is the average of the modes the player has played.</summary>
public static class RatingScopes
{
    public const string Overall = "overall";
}

public record ModeRatingDto(string GameMode, int Rating, int PeakRating, int GamesPlayed, int Wins, bool Provisional);

public record PlayerRatingsDto(Guid UserId, string DisplayName, int OverallRating, int TotalGames, bool Provisional, IReadOnlyList<ModeRatingDto> Modes);

public record LeaderboardEntryDto(int Rank, Guid UserId, string DisplayName, int Rating, int GamesPlayed, bool Provisional);

public record LeaderboardDto(string Scope, IReadOnlyList<LeaderboardEntryDto> Entries);

/// <summary>Topic only matters for bank-based modes; Name is the display name the client built (translated).</summary>
public record QuickMatchRequest(string GameMode, string Name, Domain.Enums.RoomTopic Topic = Domain.Enums.RoomTopic.Math);

public record QuickMatchResultDto(Guid RoomId, bool CreatedNewRoom, int YourRating, int? OpponentsRating);
