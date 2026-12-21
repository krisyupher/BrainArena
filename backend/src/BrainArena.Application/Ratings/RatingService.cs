using BrainArena.Application.Abstractions;
using BrainArena.Application.Common;
using BrainArena.Application.Matches;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Ratings;

public interface IRatingService
{
    /// <summary>
    /// Applies a finished match to its players' Elo for the room's game mode and records each player's
    /// before/after on MatchPlayer. Idempotent; a no-op for practice rooms or fewer than two rated players.
    /// </summary>
    /// <returns>userId → (before, after) for the rated players; empty when the match isn't rated.</returns>
    Task<IReadOnlyDictionary<Guid, (int Before, int After)>> ApplyMatchResultAsync(Guid matchId, CancellationToken ct = default);

    Task<PlayerRatingsDto> GetPlayerRatingsAsync(Guid userId, CancellationToken ct = default);

    /// <param name="scope">"overall" or a game mode key.</param>
    Task<LeaderboardDto> GetLeaderboardAsync(string scope, int take, CancellationToken ct = default);

    /// <summary>The player's rating in a mode, or the starting rating if they've never played it.</summary>
    Task<int> GetModeRatingAsync(Guid userId, string gameMode, CancellationToken ct = default);

    /// <summary>Average rating of these players in a mode; anyone unrated counts as the starting rating.</summary>
    Task<int> GetAverageModeRatingAsync(IReadOnlyCollection<Guid> userIds, string gameMode, CancellationToken ct = default);
}

public class RatingService(
    IRatingRepository ratings,
    IUserRepository users,
    IGameModeRegistry gameModes,
    TimeProvider timeProvider) : IRatingService
{
    /// <summary>Below this many games in a mode a rating is shown as provisional ("?"), like chess.com.</summary>
    public const int ProvisionalBelowGames = 10;
    public const int MaxLeaderboardSize = 100;

    // Rating rows are read-modify-written; two matches finishing at once can share a player. The app
    // runs as a single instance (MatchOrchestrator is in-memory), so a process-wide gate is enough.
    private static readonly SemaphoreSlim ApplyGate = new(1, 1);

    public async Task<IReadOnlyDictionary<Guid, (int Before, int After)>> ApplyMatchResultAsync(Guid matchId, CancellationToken ct = default)
    {
        var empty = new Dictionary<Guid, (int Before, int After)>();

        await ApplyGate.WaitAsync(ct);
        try
        {
            var match = await ratings.GetMatchForRatingAsync(matchId, ct);
            if (match?.Room is not { } room
                || match.Status != MatchStatus.Finished
                || room.Kind != RoomKind.Multiplayer
                || match.Players.Any(p => p.RatingAfter is not null))
            {
                return empty;
            }

            // Guests never reach shared rooms, but they are excluded here too rather than trusted.
            var rated = match.Players.Where(p => p.User is { Role: not UserRole.Guest }).ToList();
            if (rated.Count < 2)
            {
                return empty;
            }

            var userIds = rated.Select(p => p.UserId).ToList();
            var rows = (await ratings.GetRatingsAsync(userIds, room.GameMode, ct)).ToDictionary(r => r.UserId);
            var now = timeProvider.GetUtcNow();
            foreach (var userId in userIds.Where(id => !rows.ContainsKey(id)))
            {
                var fresh = new PlayerRating
                {
                    UserId = userId,
                    GameMode = room.GameMode,
                    Rating = EloCalculator.StartingRating,
                    PeakRating = EloCalculator.StartingRating,
                    UpdatedAt = now
                };
                await ratings.AddAsync(fresh, ct);
                rows[userId] = fresh;
            }

            var updated = EloCalculator.Calculate(
                rated.Select(p => new EloParticipant(p.UserId, rows[p.UserId].Rating, rows[p.UserId].GamesPlayed, p.Score)).ToList());

            var changes = new Dictionary<Guid, (int Before, int After)>();
            foreach (var player in rated)
            {
                var row = rows[player.UserId];
                var before = row.Rating;
                var after = updated[player.UserId];

                row.Rating = after;
                row.PeakRating = Math.Max(row.PeakRating, after);
                row.GamesPlayed++;
                if (player.FinalRank == 1) row.Wins++;
                row.UpdatedAt = now;

                player.RatingBefore = before;
                player.RatingAfter = after;
                changes[player.UserId] = (before, after);
            }

            await ratings.SaveChangesAsync(ct);
            return changes;
        }
        finally
        {
            ApplyGate.Release();
        }
    }

    public async Task<PlayerRatingsDto> GetPlayerRatingsAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await users.GetByIdAsync(userId, ct) ?? throw new AppException("Player not found.", 404);
        var rows = await ratings.GetRatingsAsync([userId], null, ct);

        var modes = rows
            .Where(r => r.GamesPlayed > 0)
            .OrderByDescending(r => r.Rating)
            .Select(r => new ModeRatingDto(r.GameMode, r.Rating, r.PeakRating, r.GamesPlayed, r.Wins, r.GamesPlayed < ProvisionalBelowGames))
            .ToList();
        var totalGames = modes.Sum(m => m.GamesPlayed);

        return new PlayerRatingsDto(user.Id, user.DisplayName, Overall(modes.Select(m => m.Rating)), totalGames,
            totalGames < ProvisionalBelowGames, modes);
    }

    public async Task<LeaderboardDto> GetLeaderboardAsync(string scope, int take, CancellationToken ct = default)
    {
        var isOverall = string.Equals(scope, RatingScopes.Overall, StringComparison.OrdinalIgnoreCase);
        if (!isOverall && !gameModes.ModeKeys.Contains(scope))
        {
            throw new AppException("Unknown ranking.", 404);
        }

        var rows = await ratings.GetLeaderboardAsync(isOverall ? null : scope, Math.Clamp(take, 1, MaxLeaderboardSize), ct);
        var entries = rows
            .Select((row, index) => new LeaderboardEntryDto(
                index + 1, row.UserId, row.DisplayName, (int)Math.Round(row.Rating, MidpointRounding.AwayFromZero),
                row.GamesPlayed, row.GamesPlayed < ProvisionalBelowGames))
            .ToList();
        return new LeaderboardDto(isOverall ? RatingScopes.Overall : scope, entries);
    }

    public async Task<int> GetModeRatingAsync(Guid userId, string gameMode, CancellationToken ct = default)
    {
        var rows = await ratings.GetRatingsAsync([userId], gameMode, ct);
        return rows.FirstOrDefault()?.Rating ?? EloCalculator.StartingRating;
    }

    public async Task<int> GetAverageModeRatingAsync(IReadOnlyCollection<Guid> userIds, string gameMode, CancellationToken ct = default)
    {
        if (userIds.Count == 0)
        {
            return EloCalculator.StartingRating;
        }

        var rows = (await ratings.GetRatingsAsync(userIds, gameMode, ct)).ToDictionary(r => r.UserId, r => r.Rating);
        var average = userIds.Average(id => rows.TryGetValue(id, out var rating) ? rating : EloCalculator.StartingRating);
        return (int)Math.Round(average, MidpointRounding.AwayFromZero);
    }

    /// <summary>Average of the per-mode ratings a player has; the starting rating before any rated game.</summary>
    public static int Overall(IEnumerable<int> modeRatings)
    {
        var list = modeRatings.ToList();
        return list.Count == 0 ? EloCalculator.StartingRating : (int)Math.Round(list.Average(), MidpointRounding.AwayFromZero);
    }
}
