using System.Collections.Concurrent;
using BrainArena.Api.Hubs;
using BrainArena.Application.Abstractions;
using BrainArena.Application.Common;
using BrainArena.Application.Matches;
using BrainArena.Application.Ratings;
using BrainArena.Application.Tournaments;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;
using BrainArena.Infrastructure.Data;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BrainArena.Api.Matches;

/// <summary>
/// Singleton that owns every active match's in-memory state and drives its countdown -> question
/// -> reveal -> ... -> finished loop with a plain async delay loop (one background Task per
/// active match — plenty for this app's scale). Persists match/answer rows as it goes so results
/// survive a client disconnect, but a full server restart mid-match does lose live state; that
/// tradeoff is accepted for this phase (see the project plan's cross-cutting architecture notes).
/// </summary>
public class MatchOrchestrator(
    IServiceScopeFactory scopeFactory,
    IHubContext<RoomHub> hub,
    IGameModeRegistry gameModeRegistry,
    IOptions<MatchTimingOptions> timingOptions,
    ILogger<MatchOrchestrator> logger,
    RoomConnectionTracker connectionTracker,
    TimeProvider clock) : IMatchOrchestrator
{
    private readonly TimeSpan _countdownDuration = TimeSpan.FromSeconds(timingOptions.Value.CountdownSeconds);
    private readonly TimeSpan _revealDuration = TimeSpan.FromSeconds(timingOptions.Value.RevealSeconds);

    private readonly ConcurrentDictionary<Guid, byte> _startingRooms = new();
    private readonly ConcurrentDictionary<Guid, MatchRuntimeState> _matches = new();

    public bool HasActiveMatch(Guid roomId) => _matches.ContainsKey(roomId) || _startingRooms.ContainsKey(roomId);

    public async Task TryAutoStartAsync(Guid roomId, CancellationToken ct = default)
    {
        if (HasActiveMatch(roomId))
        {
            return;
        }

        using var scope = scopeFactory.CreateScope();
        var rooms = scope.ServiceProvider.GetRequiredService<IRoomRepository>();
        var room = await rooms.GetByIdAsync(roomId, ct);
        if (room is null || !MatchStartRules.CanAutoStart(room))
        {
            return;
        }

        await StartMatchAsync(room, scope, ct);
    }

    public async Task StartNowAsync(Guid roomId, Guid requestingUserId, CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        var rooms = scope.ServiceProvider.GetRequiredService<IRoomRepository>();
        var room = await rooms.GetByIdAsync(roomId, ct) ?? throw new AppException("Room not found.", 404);

        if (HasActiveMatch(roomId))
        {
            throw new AppException("The match has already started.", 409);
        }

        MatchStartRules.EnsureCanStartNow(room, requestingUserId);

        await StartMatchAsync(room, scope, ct);
    }

    public async Task SubmitAnswerAsync(Guid roomId, Guid userId, Guid matchQuestionId, SubmittedAnswer answer)
    {
        if (!_matches.TryGetValue(roomId, out var state))
        {
            throw new AppException("No active match for this room.", 404);
        }

        var (result, acceptedAt) = state.AcceptAnswer(userId, matchQuestionId, answer, clock);

        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BrainArenaDbContext>();
        db.MatchAnswers.Add(new MatchAnswer
        {
            MatchQuestionId = matchQuestionId,
            UserId = userId,
            SelectedOptionIndex = answer.OptionIndex,
            NumericAnswer = answer.NumericValue,
            PointsAwarded = result.Points,
            AnsweredAt = acceptedAt
        });
        await db.SaveChangesAsync();
    }

    public MatchResyncPayload? Join(Guid roomId, Guid userId)
    {
        if (!_matches.TryGetValue(roomId, out var state) || !state.Players.TryGetValue(userId, out var player))
        {
            return null;
        }

        lock (state.Gate)
        {
            var wasConnected = player.IsConnected;
            player.IsConnected = true;
            player.DisconnectedAt = null;
            if (!wasConnected) BroadcastConnection(roomId, player);

            var scoreboard = state.BuildScoreboard();

            return state.Phase switch
            {
                MatchPhase.Question or MatchPhase.Flash => new MatchResyncPayload(
                    state.MatchId,
                    state.Phase.ToString(),
                    state.GameMode.ToClientPayload(state.CurrentQuestion.MatchQuestion, state.CurrentIndex, state.TargetQuestionCount, state.PhaseEndsAtUtc) with { RoomId = roomId },
                    null,
                    player.Score,
                    scoreboard,
                    state.CurrentQuestion.Answers.ContainsKey(userId)),
                MatchPhase.Reveal => new MatchResyncPayload(
                    state.MatchId,
                    "Reveal",
                    null,
                    state.GameMode.ToRevealPayload(state.CurrentQuestion.MatchQuestion, state.CurrentIndex, state.PhaseEndsAtUtc, scoreboard) with { RoomId = roomId, PointWinnerId = state.CurrentQuestion.PointWinnerId },
                    player.Score,
                    scoreboard),
                MatchPhase.Countdown => new MatchResyncPayload(state.MatchId, "Countdown", null, null, player.Score, scoreboard),
                _ => null
            };
        }
    }

    /// <summary>
    /// Tells everyone in the room right away; otherwise a player who arrives after the others got their
    /// scoreboard (whoever filled the room always does) looks disconnected until the first reveal.
    /// Called under the state's gate, so changes go out in order. Not awaited: a failed send only
    /// delays the update until that reveal.
    /// </summary>
    private void BroadcastConnection(Guid roomId, PlayerRuntime player) =>
        _ = hub.Clients.Group(RoomHub.RoomGroupName(roomId)).SendAsync(
            "PlayerConnectionChanged", new PlayerConnectionPayload(roomId, player.UserId, player.IsConnected));

    public MatchSpectatorSyncPayload? Snapshot(Guid roomId)
    {
        if (!_matches.TryGetValue(roomId, out var state))
        {
            return null;
        }

        lock (state.Gate)
        {
            var scoreboard = state.BuildScoreboard();

            return state.Phase switch
            {
                MatchPhase.Question or MatchPhase.Flash => new MatchSpectatorSyncPayload(
                    state.MatchId,
                    state.Phase.ToString(),
                    state.GameMode.ToClientPayload(state.CurrentQuestion.MatchQuestion, state.CurrentIndex, state.TargetQuestionCount, state.PhaseEndsAtUtc) with { RoomId = roomId },
                    null,
                    scoreboard),
                MatchPhase.Reveal => new MatchSpectatorSyncPayload(
                    state.MatchId,
                    "Reveal",
                    null,
                    state.GameMode.ToRevealPayload(state.CurrentQuestion.MatchQuestion, state.CurrentIndex, state.PhaseEndsAtUtc, scoreboard) with { RoomId = roomId, PointWinnerId = state.CurrentQuestion.PointWinnerId },
                    scoreboard),
                MatchPhase.Countdown => new MatchSpectatorSyncPayload(state.MatchId, "Countdown", null, null, scoreboard),
                _ => null
            };
        }
    }

    public Guid? OpenQuestionId(Guid matchQuestionId, Guid? userId)
    {
        foreach (var state in _matches.Values)
        {
            lock (state.Gate)
            {
                if (state.Phase == MatchPhase.Question && state.CurrentIndex >= 0
                    && state.CurrentQuestion.MatchQuestion.Id == matchQuestionId
                    && clock.GetUtcNow() < state.PhaseEndsAtUtc
                    && !state.CurrentQuestion.EveryoneAnswered.Task.IsCompleted
                    && (!state.IsPrivate || (userId.HasValue && state.Players.ContainsKey(userId.Value))))
                {
                    return state.CurrentQuestion.MatchQuestion.QuestionId;
                }
            }
        }

        return null;
    }

    public void MarkDisconnected(Guid roomId, Guid userId)
    {
        if (_matches.TryGetValue(roomId, out var state) && state.Players.TryGetValue(userId, out var player))
        {
            lock (state.Gate)
            {
                // A replacement connection may have joined since the old one was removed.
                if (connectionTracker.IsInRoom(roomId, userId)) return;
                var wasConnected = player.IsConnected;
                player.IsConnected = false;
                player.DisconnectedAt = clock.GetUtcNow();
                if (wasConnected) BroadcastConnection(roomId, player);
                state.CloseQuestionIfEveryoneAnswered();
            }
        }
    }

    private async Task StartMatchAsync(Room room, IServiceScope scope, CancellationToken ct)
    {
        if (!_startingRooms.TryAdd(room.Id, 0))
        {
            return;
        }

        try
        {
            var db = scope.ServiceProvider.GetRequiredService<BrainArenaDbContext>();
            var questionRepo = scope.ServiceProvider.GetRequiredService<IQuestionRepository>();
            var gameMode = gameModeRegistry.Resolve(room.GameMode);

            // Difficulty follows the players' Elo in this game, decided now that the line-up is final
            // (saved with the room below, so every later read — and the generated rounds — agree).
            var ratingService = scope.ServiceProvider.GetRequiredService<IRatingService>();
            var averageRating = await ratingService.GetAverageModeRatingAsync(
                room.Players.Select(p => p.UserId).ToList(), room.GameMode, ct);
            room.Difficulty = RatingDifficulty.FromRating(averageRating);

            IReadOnlyList<Question> questions;
            var initialAdaptiveState = 0;
            var targetQuestionCount = room.QuestionCount;
            var upcoming = new Queue<(Question, bool)>();

            if (gameMode.RequiresIncrementalGeneration(room))
            {
                // Live-adaptive difficulty (Solitary flash-arithmetic): only round 0's content can
                // be decided upfront — every later round depends on whether the previous one was
                // answered correctly, which isn't known yet. RunMatchLoopAsync generates the rest
                // just in time.
                var (question, nextAdaptiveState) = await gameMode.PrepareNextQuestionAsync(room, 0, null, questionRepo, ct);
                questions = new List<Question> { question };
                initialAdaptiveState = nextAdaptiveState;
            }
            else
            {
                questions = await gameMode.PrepareQuestionsAsync(room, questionRepo, ct);
                var needed = room.Format == MatchFormat.FixedQuestions ? room.QuestionCount : MatchFormats.MinQuestions;
                if (questions.Count < needed)
                {
                    await hub.Clients.Group(RoomHub.RoomGroupName(room.Id)).SendAsync(
                        "MatchStartFailed",
                        $"Not enough questions available for this topic yet (need {needed}, have {questions.Count}).",
                        ct);
                    return;
                }

                if (room.Format != MatchFormat.FixedQuestions)
                {
                    // Nobody knows yet how many will be asked: store the first and keep the rest in memory.
                    // What came from the bank is tracked by this context; generated questions aren't.
                    targetQuestionCount = questions.Count;
                    foreach (var question in questions.Skip(1))
                        upcoming.Enqueue((question, db.Entry(question).State != EntityState.Detached));
                    questions = [questions[0]];
                }
            }

            var matchId = Guid.NewGuid();
            var match = new Match
            {
                Id = matchId,
                RoomId = room.Id,
                Status = MatchStatus.Countdown,
                CreatedAt = clock.GetUtcNow(),
                StartedAt = clock.GetUtcNow()
            };

            var matchQuestions = questions
                .Select((q, index) => new MatchQuestion
                {
                    Id = Guid.NewGuid(),
                    MatchId = matchId,
                    QuestionId = q.Id,
                    OrderIndex = index,
                    Question = q
                })
                .ToList();

            var matchPlayers = room.Players
                .Select(p => new MatchPlayer { MatchId = matchId, UserId = p.UserId, Score = 0 })
                .ToList();

            db.Matches.Add(match);
            db.MatchQuestions.AddRange(matchQuestions);
            db.MatchPlayers.AddRange(matchPlayers);
            room.Status = RoomStatus.InProgress;

            await db.SaveChangesAsync(ct);

            var runtimePlayers = room.Players
                .OrderBy(p => p.JoinedAt)
                .ThenBy(p => p.UserId)
                .Select((p, joinOrder) => new PlayerRuntime
                {
                    UserId = p.UserId,
                    DisplayName = p.User?.DisplayName ?? string.Empty,
                    JoinOrder = joinOrder
                })
                .ToDictionary(p => p.UserId);

            var state = new MatchRuntimeState
            {
                MatchId = matchId,
                RoomId = room.Id,
                IsPrivate = room.IsPrivate,
                GameMode = gameMode,
                SecondsPerQuestion = room.SecondsPerQuestion,
                Topic = room.Topic,
                Difficulty = room.Difficulty,
                TargetQuestionCount = targetQuestionCount,
                Format = room.Format,
                Upcoming = upcoming,
                AdaptiveState = initialAdaptiveState,
                Questions = matchQuestions.Select(mq => new MatchQuestionRuntime { MatchQuestion = mq }).ToList(),
                Players = runtimePlayers
            };
            // Publish under the same gate used by Join/MarkDisconnected. Connections changing
            // during startup either appear in this snapshot or update the published state.
            lock (state.Gate)
            {
                _matches[room.Id] = state;
                foreach (var player in state.Players.Values)
                    player.IsConnected = connectionTracker.IsInRoom(room.Id, player.UserId);
            }

            await hub.Clients.Group("lobby").SendAsync("RoomListChanged", cancellationToken: ct);
            await hub.Clients.Group(RoomHub.RoomGroupName(room.Id)).SendAsync(
                "MatchStarting", matchId, (int)_countdownDuration.TotalSeconds, ct);

            _ = Task.Run(() => RunMatchLoopAsync(room.Id));
        }
        finally
        {
            _startingRooms.TryRemove(room.Id, out _);
        }
    }

    private async Task RunMatchLoopAsync(Guid roomId)
    {
        try
        {
            var state = _matches[roomId];
            var groupName = RoomHub.RoomGroupName(roomId);

            await Task.Delay(_countdownDuration);

            for (var i = 0; i < state.TargetQuestionCount; i++)
            {
                if (i >= state.Questions.Count)
                {
                    await AddNextRoundAsync(state, i);
                }

                var current = state.Questions[i];
                var answerWindow = TimeSpan.FromSeconds(state.SecondsPerQuestion);
                var flash = state.GameMode.GetFlashSequence(current.MatchQuestion);

                if (flash is not null)
                {
                    // Answering — and with it the speed-bonus clock — only opens after the final
                    // server-paced presentation item (a number or Simon colour).
                    var projectedEndsAt = clock.GetUtcNow() + flash.TotalDuration + answerWindow;
                    state.OpenPhase(i, MatchPhase.Flash, projectedEndsAt);
                    await hub.Clients.Group(groupName).SendAsync(
                        "QuestionStarted",
                        state.GameMode.ToClientPayload(current.MatchQuestion, i, state.TargetQuestionCount, projectedEndsAt) with { RoomId = roomId });
                    await RunFlashSequenceAsync(groupName, current.MatchQuestion.Id, flash);
                }

                var endsAt = clock.GetUtcNow() + answerWindow;
                state.OpenPhase(i, MatchPhase.Question, endsAt);

                if (flash is null)
                {
                    await hub.Clients.Group(groupName).SendAsync(
                        "QuestionStarted",
                        state.GameMode.ToClientPayload(current.MatchQuestion, i, state.TargetQuestionCount, endsAt) with { RoomId = roomId });
                }
                else
                {
                    await hub.Clients.Group(groupName).SendAsync(
                        "AnswerWindowOpened", new AnswerWindowOpenedPayload(current.MatchQuestion.Id, endsAt));
                }

                // An answer may have landed in the instant between opening and this check.
                lock (state.Gate) state.CloseQuestionIfEveryoneAnswered();
                var remaining = endsAt - clock.GetUtcNow();
                if (remaining > TimeSpan.Zero)
                {
                    // Ends at the deadline, or as soon as every connected player has answered.
                    await Task.WhenAny(Task.Delay(remaining), current.EveryoneAnswered.Task);
                }

                var revealEndsAt = clock.GetUtcNow().Add(_revealDuration);
                var scoreboard = state.Reveal(revealEndsAt);
                var revealPayload = state.GameMode.ToRevealPayload(current.MatchQuestion, i, revealEndsAt, scoreboard);
                await hub.Clients.Group(groupName).SendAsync("QuestionRevealed", revealPayload with { RoomId = roomId, PointWinnerId = current.PointWinnerId });

                await Task.Delay(_revealDuration);
                if (state.IsDecided) break;
            }

            lock (state.Gate) state.Phase = MatchPhase.Finished;
            await FinalizeMatchAsync(state);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Match loop for room {RoomId} failed", roomId);
            _matches.TryRemove(roomId, out _);
            await AbandonAsync(roomId);
        }
    }

    /// <summary>Closes a match that can't go on, and tells whoever is watching it instead of leaving them on a frozen screen.</summary>
    private async Task AbandonAsync(Guid roomId)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<BrainArenaDbContext>();
            await AbandonedMatches.CloseAsync(db, [roomId]);
            await hub.Clients.Group(RoomHub.RoomGroupName(roomId)).SendAsync("MatchUnavailable");
            await hub.Clients.Group("lobby").SendAsync("RoomListChanged");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Closing the abandoned match of room {RoomId} failed", roomId);
        }
    }

    private async Task RunFlashSequenceAsync(string groupName, Guid matchQuestionId, FlashSequence flash)
    {
        var visibleMs = (int)flash.VisibleFor.TotalMilliseconds;
        for (var position = 0; position < flash.Numbers.Count; position++)
        {
            await hub.Clients.Group(groupName).SendAsync(
                // Kept as FlashNumber for compatibility with the existing flash-arithmetic UI.
                // The payload's Value is mode-defined, so Simon uses it as a colour index.
                "FlashNumber",
                new FlashNumberPayload(matchQuestionId, position, flash.Numbers.Count, flash.Numbers[position], visibleMs));

            var isLast = position == flash.Numbers.Count - 1;
            await Task.Delay(isLast ? flash.VisibleFor : flash.VisibleFor + flash.GapAfter);
        }
    }

    /// <summary>
    /// Adds round `index` when its turn comes: the next prepared question in a match without a fixed
    /// length or, for a mode with RequiresIncrementalGeneration, one decided now, based on whether
    /// the previous round was answered correctly. A fresh scope per call
    /// (same pattern StartMatchAsync/FinalizeMatchAsync already use), and deliberately does NOT
    /// re-fetch Room — Topic/Difficulty were cached on MatchRuntimeState at match start, since a
    /// re-query here would risk the exact EF Core stale-read trap already documented twice in
    /// CLAUDE.md (Mini-tournaments, "Rooms have a Kind"). This runs fully to completion (the
    /// generated MatchQuestion is committed) before the caller advances CurrentIndex/Phase, so a
    /// concurrent hub reconnect (Join/Snapshot) never observes a half-generated round.
    /// </summary>
    private async Task AddNextRoundAsync(MatchRuntimeState state, int index)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BrainArenaDbContext>();

        Question question;
        if (state.Upcoming.TryDequeue(out var prepared))
        {
            question = prepared.Question;
            // Already in the bank: without this, adding the round would insert the question again.
            if (prepared.Stored) db.Attach(question);
        }
        else
        {
            question = await GenerateNextQuestionAsync(state, index, scope);
        }

        var matchQuestion = new MatchQuestion
        {
            Id = Guid.NewGuid(),
            MatchId = state.MatchId,
            QuestionId = question.Id,
            OrderIndex = index,
            Question = question
        };

        db.MatchQuestions.Add(matchQuestion);
        await db.SaveChangesAsync();

        lock (state.Gate) state.Questions.Add(new MatchQuestionRuntime { MatchQuestion = matchQuestion });
    }

    private static async Task<Question> GenerateNextQuestionAsync(MatchRuntimeState state, int index, IServiceScope scope)
    {
        // Solitary is always exactly 1 player, so there's at most one answer entry; never
        // answering in time counts as a miss, same as a wrong answer.
        var previousAnswerWasCorrect = state.Questions[index - 1].Answers.Values.FirstOrDefault()?.IsCorrect ?? false;

        var questionRepo = scope.ServiceProvider.GetRequiredService<IQuestionRepository>();
        var roomForGeneration = new Room { Name = string.Empty, Topic = state.Topic, Difficulty = state.Difficulty };

        var (question, nextAdaptiveState) = await state.GameMode.PrepareNextQuestionAsync(
            roomForGeneration, state.AdaptiveState, previousAnswerWasCorrect, questionRepo, CancellationToken.None);
        state.AdaptiveState = nextAdaptiveState;
        return question;
    }

    private async Task FinalizeMatchAsync(MatchRuntimeState state)
    {
        var ranked = state.RankedPlayers()
            .Select((p, index) => new RankingEntry(p.UserId, p.DisplayName, p.Score, index + 1))
            .ToList();

        var review = state.Questions
            .Select((q, index) => state.GameMode.ToReviewEntry(q.MatchQuestion, index))
            .ToList();

        using (var scope = scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BrainArenaDbContext>();

            var match = await db.Matches.Include(m => m.Players).FirstAsync(m => m.Id == state.MatchId);
            match.Status = MatchStatus.Finished;
            match.EndedAt = clock.GetUtcNow();

            foreach (var rankEntry in ranked)
            {
                var matchPlayer = match.Players.First(p => p.UserId == rankEntry.UserId);
                matchPlayer.Score = rankEntry.Score;
                matchPlayer.FinalRank = rankEntry.Rank;
            }

            var room = await db.Rooms.FirstAsync(r => r.Id == state.RoomId);
            room.Status = RoomStatus.Finished;

            await db.SaveChangesAsync();

            // Elo for the room's game mode (no-op for practice rooms). A rating failure must never
            // stop the match from finishing or a tournament from advancing, so it's contained here.
            try
            {
                var ratingService = scope.ServiceProvider.GetRequiredService<IRatingService>();
                var changes = await ratingService.ApplyMatchResultAsync(state.MatchId);
                ranked = ranked
                    .Select(r => changes.TryGetValue(r.UserId, out var change)
                        ? r with { RatingBefore = change.Before, RatingAfter = change.After }
                        : r)
                    .ToList();
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Applying ratings for match {MatchId} failed", state.MatchId);
            }

            // No-ops for an ordinary room; advances the bracket if this room belongs to an
            // active tournament round. Resolved from this same scope (not constructor-injected —
            // TournamentService is Scoped, MatchOrchestrator is a Singleton and can't hold a
            // direct reference to a scoped service without a captive-dependency violation).
            var tournamentService = scope.ServiceProvider.GetRequiredService<ITournamentService>();
            await tournamentService.HandleRoomMatchFinishedAsync(state.RoomId);
        }

        var payload = new MatchEndedPayload(state.MatchId, ranked, review) { RoomId = state.RoomId };
        await hub.Clients.Group(RoomHub.RoomGroupName(state.RoomId)).SendAsync("MatchEnded", payload);
        await hub.Clients.Group("lobby").SendAsync("RoomListChanged");

        _matches.TryRemove(state.RoomId, out _);
    }
}
