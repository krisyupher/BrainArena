using BrainArena.Application.Common;
using BrainArena.Domain.Entities;

namespace BrainArena.Application.Rooms;

internal static class RoomVisibility
{
    // Do not distinguish a hidden room from a missing one, including on the join path.
    public static void EnsureVisible(Room room, Guid? userId)
    {
        if (room.IsPrivate && room.Players.All(p => p.UserId != userId))
            throw new AppException("Room not found.", 404);
    }
}
