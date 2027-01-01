using BrainArena.Domain.Enums;

namespace BrainArena.Application.Matches;

public record PlayerAnswer(Guid UserId, int? SelectedOptionIndex);

/// <summary>
/// A raw answer submission, shape-agnostic across game modes. Only one field is populated,
/// depending on which mode the room is running — each IGameMode validates the field it expects
/// and ignores the others. Free text (algebraic or transcribed answers) is the third shape.
/// </summary>
public readonly record struct SubmittedAnswer(int? OptionIndex, decimal? NumericValue, string? TextValue = null);

public record ScoreResult(int Points, bool IsCorrect);

public record QuestionClientPayload(
    Guid MatchId,
    Guid MatchQuestionId,
    int Index,
    int TotalQuestions,
    string Kind,
    string Text,
    IReadOnlyList<string>? Options,
    DateTimeOffset EndsAtUtc,
    int? Level = null)
{
    public Guid RoomId { get; init; }
}

/// <summary>
/// A question whose content the server reveals one item at a time on its own clock, instead of
/// sending it whole. The value is mode-defined (a number for flash arithmetic, a colour index for
/// Simon memory); answering opens only after the final item. Operations, when present, says what to do
/// with each number (null for the one a round starts from).
/// </summary>
public record FlashSequence(IReadOnlyList<int> Numbers, TimeSpan VisibleFor, TimeSpan GapAfter, IReadOnlyList<string?>? Operations = null)
{
    public TimeSpan TotalDuration => VisibleFor * Numbers.Count + GapAfter * Math.Max(0, Numbers.Count - 1);
}

/// <summary>One server-paced presentation item. The historic event name is retained for wire compatibility.</summary>
public record FlashNumberPayload(Guid MatchQuestionId, int Position, int Count, int Value, int VisibleMs, string? Operation = null);

public record AnswerWindowOpenedPayload(Guid MatchQuestionId, DateTimeOffset EndsAtUtc);

public record ScoreboardEntry(Guid UserId, string DisplayName, int Score, bool IsConnected);

/// <summary>A player arrived at or dropped out of a running match, so standings already on screen can show it.</summary>
public record PlayerConnectionPayload(Guid RoomId, Guid UserId, bool IsConnected);

public record QuestionRevealPayload(
    Guid MatchId,
    Guid MatchQuestionId,
    int Index,
    string Kind,
    int? CorrectOptionIndex,
    decimal? CorrectNumericAnswer,
    string Explanation,
    DateTimeOffset EndsAtUtc,
    IReadOnlyList<ScoreboardEntry> Scoreboard,
    string? CorrectTextAnswer = null)
{
    public Guid RoomId { get; init; }

    /// <summary>Who took this question's point; null if nobody did, or if the match has a fixed number of questions.</summary>
    public Guid? PointWinnerId { get; init; }
}

/// <summary>RatingBefore/After: the player's Elo in this game mode around the match; null when the match is unrated.</summary>
public record RankingEntry(Guid UserId, string DisplayName, int Score, int Rank, int? RatingBefore = null, int? RatingAfter = null);

public record QuestionReviewEntry(
    int Index,
    string Kind,
    string Text,
    IReadOnlyList<string>? Options,
    int? CorrectOptionIndex,
    decimal? CorrectNumericAnswer,
    string Explanation,
    string? CorrectTextAnswer = null);

public record MatchEndedPayload(Guid MatchId, IReadOnlyList<RankingEntry> Ranking, IReadOnlyList<QuestionReviewEntry> Review)
{
    public Guid RoomId { get; init; }
}

public record MatchResyncPayload(
    Guid MatchId,
    string Phase,
    QuestionClientPayload? CurrentQuestion,
    QuestionRevealPayload? CurrentReveal,
    int YourScore,
    IReadOnlyList<ScoreboardEntry> Scoreboard,
    bool HasAnsweredCurrentQuestion = false)
{
    public Guid RoomId { get; init; }
}

/// <summary>
/// Sync payload for a spectator joining mid-match — a deliberate sibling of
/// <see cref="MatchResyncPayload"/>, not a reuse of it, so it can never structurally carry a
/// personalized score for a non-participant.
/// </summary>
public record MatchSpectatorSyncPayload(
    Guid MatchId,
    string Phase,
    QuestionClientPayload? CurrentQuestion,
    QuestionRevealPayload? CurrentReveal,
    IReadOnlyList<ScoreboardEntry> Scoreboard)
{
    public Guid RoomId { get; init; }
}

public record MatchResultsDto(
    Guid MatchId,
    Guid RoomId,
    string RoomName,
    IReadOnlyList<RankingEntry> Ranking,
    IReadOnlyList<QuestionReviewEntry> Review,
    MatchFormat Format = MatchFormat.FixedQuestions);
