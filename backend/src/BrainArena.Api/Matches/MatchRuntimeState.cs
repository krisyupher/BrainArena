using System.Collections.Concurrent;
using BrainArena.Application.Common;
using BrainArena.Application.Matches;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Api.Matches;

internal enum MatchPhase
{
    Countdown,
    /// <summary>A server-paced number sequence is being shown; answering isn't open yet.</summary>
    Flash,
    Question,
    Reveal,
    Finished
}

/// <summary>All the live, in-memory state for one active match, keyed by RoomId in the orchestrator.</summary>
internal class MatchRuntimeState
{
    public required Guid MatchId { get; init; }
    public required Guid RoomId { get; init; }
    public required bool IsPrivate { get; init; }
    public required IGameMode GameMode { get; init; }
    public required int SecondsPerQuestion { get; init; }
    public required List<MatchQuestionRuntime> Questions { get; init; }
    public required Dictionary<Guid, PlayerRuntime> Players { get; init; }

    /// <summary>
    /// Cached off Room at match start rather than re-queried per round — everything an
    /// incrementally-generating mode needs is immutable for the match's lifetime, so caching avoids
    /// both an extra DB round-trip per round and the EF Core stale-read trap this project has
    /// already hit twice (see CLAUDE.md's Mini-tournaments and "Rooms have a Kind" sections).
    /// </summary>
    public required RoomTopic Topic { get; init; }
    public required Difficulty Difficulty { get; init; }

    /// <summary>
    /// The match's true round count — for an incrementally-generating mode, Questions.Count starts
    /// at 1 and grows as rounds are generated, so payloads must report this instead (see
    /// RunMatchLoopAsync/Join/Snapshot) or a client would see "Question 1 of 1" grow live.
    /// </summary>
    public required int TargetQuestionCount { get; init; }

    public MatchFormat Format { get; init; } = MatchFormat.FixedQuestions;

    /// <summary>
    /// Prepared but not yet asked, for the formats without a fixed length: each becomes a MatchQuestion only when its
    /// turn comes, so results never list questions nobody saw. Stored = it already exists in the question bank.
    /// </summary>
    public Queue<(Question Question, bool Stored)> Upcoming { get; init; } = new();

    public bool IsDecided => MatchFormats.IsDecided(Format, Players.Values.Select(p => p.Score));

    /// <summary>Opaque to the orchestrator — only the mode itself assigns meaning (Level, for flash arithmetic and Simon).</summary>
    public int AdaptiveState { get; set; }

    public TimeSpan AnswerTime(MatchQuestion question) =>
        GameMode.AnswerTime(question, TimeSpan.FromSeconds(SecondsPerQuestion));

    // Per match, never held across database I/O, SignalR sends or delays.
    public object Gate { get; } = new();

    public void OpenPhase(int index, MatchPhase phase, DateTimeOffset deadline)
    {
        lock (Gate)
        {
            CurrentIndex = index;
            PhaseEndsAtUtc = deadline;
            Phase = phase;
        }
    }

    public IReadOnlyList<ScoreboardEntry> Reveal(DateTimeOffset deadline)
    {
        lock (Gate)
        {
            if (Phase != MatchPhase.Question)
                throw new InvalidOperationException("Only an open question can be revealed.");

            // Publish points and tie-breaks together. Neither rank nor score may hint at a live answer.
            var onePointPerQuestion = Format != MatchFormat.FixedQuestions;
            if (onePointPerQuestion)
            {
                CurrentQuestion.PointWinnerId = MatchFormats.PointWinner(
                    Format, CurrentQuestion.Answers.Where(a => a.Value.IsCorrect).Select(a => (a.Key, a.Value.TimeTaken)));
            }

            foreach (var (id, answer) in CurrentQuestion.Answers)
            {
                var player = Players[id];
                player.Score += !onePointPerQuestion ? answer.PointsAwarded : id == CurrentQuestion.PointWinnerId ? 1 : 0;
                if (answer.IsCorrect)
                {
                    player.CorrectAnswers++;
                    player.CorrectAnswerTime += answer.TimeTaken;
                }
            }
            Phase = MatchPhase.Reveal;
            PhaseEndsAtUtc = deadline;
            return BuildScoreboard();
        }
    }

    public (ScoreResult Result, DateTimeOffset AcceptedAt) AcceptAnswer(
        Guid userId, Guid matchQuestionId, SubmittedAnswer answer, TimeProvider clock)
    {
        lock (Gate)
        {
            if (Phase == MatchPhase.Flash)
            {
                throw new AppException("Wait until the presentation has finished.", 409);
            }

            if (Phase != MatchPhase.Question)
            {
                throw new AppException("This question is closed.", 409);
            }

            var current = CurrentQuestion;
            if (current.MatchQuestion.Id != matchQuestionId)
            {
                throw new AppException("That's not the current question.", 409);
            }

            if (!Players.ContainsKey(userId))
            {
                throw new AppException("You're not part of this match.", 403);
            }

            var now = clock.GetUtcNow();
            var timeRemaining = PhaseEndsAtUtc - now;
            if (timeRemaining <= TimeSpan.Zero || current.EveryoneAnswered.Task.IsCompleted)
            {
                throw new AppException("This question is closed.", 409);
            }

            var timeLimit = AnswerTime(current.MatchQuestion);
            // EvaluateAnswer validates the shape (e.g. an option index in range) itself — that check
            // belongs to whichever mode defines the shape, not to the orchestrator.
            var result = GameMode.EvaluateAnswer(current.MatchQuestion, answer, timeRemaining, timeLimit);
            var timeTaken = timeLimit - timeRemaining;
            if (timeTaken < TimeSpan.Zero)
            {
                timeTaken = TimeSpan.Zero;
            }

            if (!current.Answers.TryAdd(userId, new PlayerAnswerRuntime(answer, result.Points, result.IsCorrect, timeTaken)))
            {
                throw new AppException("You already answered this question.", 409);
            }

            CloseQuestionIfEveryoneAnswered();
            return (result, now);
        }
    }

    public MatchPhase Phase { get; set; } = MatchPhase.Countdown;
    public int CurrentIndex { get; set; } = -1;
    public DateTimeOffset PhaseEndsAtUtc { get; set; }

    public MatchQuestionRuntime CurrentQuestion => Questions[CurrentIndex];

    /// <summary>
    /// Closes the open question early once every connected player has answered (there is nothing
    /// left to wait for). Players who disconnected or never opened the match don't hold it open;
    /// at least one answer is required, so a round with nobody present still runs its full clock.
    /// </summary>
    public void CloseQuestionIfEveryoneAnswered()
    {
        if (Phase != MatchPhase.Question || CurrentIndex < 0)
        {
            return;
        }

        var current = CurrentQuestion;
        if (current.Answers.IsEmpty)
        {
            return;
        }

        if (Players.Values.Where(p => p.IsConnected).All(p => current.Answers.ContainsKey(p.UserId)))
        {
            current.EveryoneAnswered.TrySetResult();
        }
    }

    public IReadOnlyList<ScoreboardEntry> BuildScoreboard() =>
        RankedPlayers()
            .Select(p => new ScoreboardEntry(p.UserId, p.DisplayName, p.Score, p.IsConnected))
            .ToList();

    public IReadOnlyList<PlayerRuntime> RankedPlayers()
    {
        var candidates = Players.Values.Select(p =>
            new RankingCandidate(p.UserId, p.Score, p.CorrectAnswers, p.CorrectAnswerTime, p.JoinOrder));
        return MatchRanking.Order(candidates).Select(c => Players[c.UserId]).ToList();
    }
}

internal class MatchQuestionRuntime
{
    public required MatchQuestion MatchQuestion { get; init; }

    /// <summary>userId -> the answer they submitted for this question.</summary>
    public ConcurrentDictionary<Guid, PlayerAnswerRuntime> Answers { get; } = new();

    /// <summary>Set at the reveal, in the formats where each question is worth one point.</summary>
    public Guid? PointWinnerId { get; set; }

    /// <summary>Completed once every connected player has answered, so the round can close early.</summary>
    public TaskCompletionSource EveryoneAnswered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

internal record PlayerAnswerRuntime(SubmittedAnswer Answer, int PointsAwarded, bool IsCorrect, TimeSpan TimeTaken);

internal class PlayerRuntime
{
    public required Guid UserId { get; init; }
    public required string DisplayName { get; init; }
    /// <summary>Position in the room's join order — the final tie-breaker (see MatchRanking).</summary>
    public required int JoinOrder { get; init; }
    public int Score { get; set; }
    public int CorrectAnswers { get; set; }
    public TimeSpan CorrectAnswerTime { get; set; }
    public bool IsConnected { get; set; } = true;
    public DateTimeOffset? DisconnectedAt { get; set; }
}
