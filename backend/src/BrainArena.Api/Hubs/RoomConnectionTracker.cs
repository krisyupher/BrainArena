namespace BrainArena.Api.Hubs;

/// <summary>
/// Maps a live SignalR connection to the single room it's currently "in" (waiting room or
/// match), so OnDisconnectedAsync — which only gets a connection id — knows what to clean up.
/// A client is only ever considered to be in one room at a time in this app.
/// </summary>
public class RoomConnectionTracker
{
    private readonly Dictionary<string, (Guid RoomId, Guid UserId)> connections = new();

    public void Track(string connectionId, Guid roomId, Guid userId)
    {
        lock (connections) connections[connectionId] = (roomId, userId);
    }

    /// <summary>Remove one tab. Only the last tab may change the player's room presence.</summary>
    public bool RemoveLast(string connectionId, Guid? expectedRoom, out (Guid RoomId, Guid UserId) info)
    {
        lock (connections)
        {
            if (!connections.TryGetValue(connectionId, out info) ||
                (expectedRoom.HasValue && info.RoomId != expectedRoom.Value))
                return false;

            connections.Remove(connectionId);
            return !connections.ContainsValue(info);
        }
    }

    public bool IsInRoom(Guid roomId, Guid userId)
    {
        lock (connections) return connections.ContainsValue((roomId, userId));
    }
}
