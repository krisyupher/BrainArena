namespace BrainArena.Application.Rooms;

/// <summary>How many players a multiplayer room has. Bound from the "MultiplayerRooms" configuration section.</summary>
public class MultiplayerRoomOptions
{
    public const string SectionName = "MultiplayerRooms";

    /// <summary>
    /// Every multiplayer room has exactly this many players, whatever the client sends, and the create form
    /// doesn't ask. Set to 0 to let the host choose the maximum and the minimum to start again (2 to 10).
    /// Tournaments have their own sizes and ignore this.
    /// </summary>
    public int FixedPlayers { get; set; } = 2;
}

/// <summary>What the create form needs to know. FixedPlayers is null when the host chooses.</summary>
public record RoomSettingsDto(int? FixedPlayers);
