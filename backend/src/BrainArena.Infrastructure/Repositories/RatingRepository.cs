using BrainArena.Application.Abstractions;
using BrainArena.Domain.Entities;
using BrainArena.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BrainArena.Infrastructure.Repositories;

public class RatingRepository(BrainArenaDbContext db) : IRatingRepository
{
    public Task<Match?> GetMatchForRatingAsync(Guid matchId, CancellationToken ct = default) =>
        db.Matches
            .Include(m => m.Room)
            .Include(m => m.Players).ThenInclude(p => p.User)
            .FirstOrDefaultAsync(m => m.Id == matchId, ct);

    public Task<List<PlayerRating>> GetRatingsAsync(IReadOnlyCollection<Guid> userIds, string? gameMode, CancellationToken ct = default) =>
        db.PlayerRatings
            .Where(r => userIds.Contains(r.UserId) && (gameMode == null || r.GameMode == gameMode))
            .ToListAsync(ct);

    public async Task AddAsync(PlayerRating rating, CancellationToken ct = default) =>
        await db.PlayerRatings.AddAsync(rating, ct);

    public async Task<List<LeaderboardRow>> GetLeaderboardAsync(string? gameMode, int take, CancellationToken ct = default)
    {
        if (gameMode is not null)
        {
            return await db.PlayerRatings
                .AsNoTracking()
                .Where(r => r.GameMode == gameMode && r.GamesPlayed > 0)
                .OrderByDescending(r => r.Rating)
                .ThenByDescending(r => r.GamesPlayed)
                .Take(take)
                .Select(r => new LeaderboardRow(r.UserId, r.User!.DisplayName, r.Rating, r.GamesPlayed))
                .ToListAsync(ct);
        }

        var top = await db.PlayerRatings
            .AsNoTracking()
            .Where(r => r.GamesPlayed > 0)
            .GroupBy(r => r.UserId)
            .Select(g => new { UserId = g.Key, Rating = g.Average(r => (double)r.Rating), Games = g.Sum(r => r.GamesPlayed) })
            .OrderByDescending(x => x.Rating)
            .ThenByDescending(x => x.Games)
            .Take(take)
            .ToListAsync(ct);

        var ids = top.Select(x => x.UserId).ToList();
        var names = await db.Users.AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);

        return top.Select(x => new LeaderboardRow(x.UserId, names.GetValueOrDefault(x.UserId, string.Empty), x.Rating, x.Games)).ToList();
    }

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}
