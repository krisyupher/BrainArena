using BrainArena.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainArena.Infrastructure.Data;

/// <summary>
/// A match's live state is only in memory, so a restart (or a crashed match loop) leaves its room marked
/// "in progress" forever: the lobby lists it as live and anyone opening it waits on a countdown that never
/// moves. This closes such rooms and their unfinished matches, so they read as finished everywhere.
/// </summary>
public static class AbandonedMatches
{
    /// <summary>At startup nothing is running yet, so every room still marked in progress was abandoned.</summary>
    public static async Task CloseAllAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BrainArenaDbContext>();
        var roomIds = await db.Rooms.Where(r => r.Status == RoomStatus.InProgress).Select(r => r.Id).ToListAsync();
        await CloseAsync(db, roomIds);
    }

    public static async Task CloseAsync(BrainArenaDbContext db, IReadOnlyCollection<Guid> roomIds, CancellationToken ct = default)
    {
        if (roomIds.Count == 0)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        await db.Matches
            .Where(m => roomIds.Contains(m.RoomId) && m.EndedAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.Status, MatchStatus.Finished)
                .SetProperty(m => m.EndedAt, now), ct);
        await db.Rooms
            .Where(r => roomIds.Contains(r.Id) && r.Status == RoomStatus.InProgress)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, RoomStatus.Finished), ct);
    }
}
