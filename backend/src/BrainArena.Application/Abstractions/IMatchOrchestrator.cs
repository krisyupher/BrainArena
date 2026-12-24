using BrainArena.Application.Matches;

namespace BrainArena.Application.Abstractions;

/// <summary>
/// Drives the live match state machine (countdown -> question -> reveal -> ... -> results) and
/// owns all in-memory match state. The interface lives in Application so RoomService and the
/// SignalR hub can depend on it without either one owning SignalR/timer details directly; the
/// concrete implementation lives in the Api project since it needs IHubContext&lt;RoomHub&gt;.
/// </summary>
public interface IMatchOrchestrator
{
    bool HasActiveMatch(Guid roomId);

    /// <summary>No-ops if the room isn't full or a match is already running.</summary>
    Task TryAutoStartAsync(Guid roomId, CancellationToken ct = default);

    /// <summary>Throws AppException if the requester isn't the host or the room can't start yet.</summary>
    Task StartNowAsync(Guid roomId, Guid requestingUserId, CancellationToken ct = default);

    /// <summary>Throws HubException-friendly errors via AppException for invalid submissions.</summary>
    Task SubmitAnswerAsync(Guid roomId, Guid userId, Guid matchQuestionId, SubmittedAnswer answer);

    /// <summary>Null if there's no active match for this room (caller should treat it as a waiting-room join instead).</summary>
    MatchResyncPayload? Join(Guid roomId, Guid userId);

    /// <summary>Non-personalized equivalent of <see cref="Join"/> for a spectator; null if there's no active match.</summary>
    MatchSpectatorSyncPayload? Snapshot(Guid roomId);

    void MarkDisconnected(Guid roomId, Guid userId);

    /// <summary>The question id behind a match question only while it is open for answering; null otherwise. Gates audio playback.</summary>
    Guid? OpenQuestionId(Guid matchQuestionId, Guid? userId);
}
