using BrainArena.Domain.Enums;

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

    /// <summary>
    /// How multiplayer matches are won when the host doesn't choose (quick match included). Set to
    /// FixedQuestions to bring back "number of questions": the form asks for it again and the other formats are off.
    /// </summary>
    public MatchFormat DefaultFormat { get; set; } = MatchFormat.LeadBy3;
}

/// <summary>
/// What the create form needs to know. FixedPlayers is null when the host chooses; DefaultFormat is null when
/// matches have a set number of questions.
/// </summary>
public record RoomSettingsDto(int? FixedPlayers, MatchFormat? DefaultFormat);
