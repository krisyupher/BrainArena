using BrainArena.Api.Hubs;

namespace BrainArena.IntegrationTests;

public class RoomConnectionTrackerTests
{
    [Fact]
    public void OnlyLastConnectionLeavesAndStaleLeaveCannotRemoveAnotherRoom()
    {
        var tracker = new RoomConnectionTracker();
        var room = Guid.NewGuid();
        var user = Guid.NewGuid();
        tracker.Track("a", room, user);
        tracker.Track("b", room, user);
        Assert.False(tracker.RemoveLast("a", Guid.NewGuid(), out _));
        Assert.False(tracker.RemoveLast("b", null, out _));
        Assert.True(tracker.IsInRoom(room, user));
        Assert.True(tracker.RemoveLast("a", room, out var last));
        Assert.Equal((room, user), last);
        Assert.False(tracker.IsInRoom(room, user));
        Assert.False(tracker.RemoveLast("a", null, out _));
    }
}
