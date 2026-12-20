using BrainArena.Domain.Entities;

namespace BrainArena.Application.Abstractions;

public record LeaderboardRow(Guid UserId, string DisplayName, double Rating, int GamesPlayed);

public interface IRatingRepository
{
    /// <summary>The match with its Room and Players (+ User), tracked, for applying a result.</summary>
    Task<Match?> GetMatchForRatingAsync(Guid matchId, CancellationToken ct = default);

    /// <summary>Tracked rows for these users; all modes when <paramref name="gameMode"/> is null.</summary>
    Task<List<PlayerRating>> GetRatingsAsync(IReadOnlyCollection<Guid> userIds, string? gameMode, CancellationToken ct = default);

    Task AddAsync(PlayerRating rating, CancellationToken ct = default);

    /// <summary>Highest first. For a null mode, each user's average over the modes they've played.</summary>
    Task<List<LeaderboardRow>> GetLeaderboardAsync(string? gameMode, int take, CancellationToken ct = default);

    Task SaveChangesAsync(CancellationToken ct = default);
}
