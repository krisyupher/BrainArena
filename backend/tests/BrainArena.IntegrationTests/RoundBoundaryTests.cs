using BrainArena.Api.Matches;
using BrainArena.Application.Common;
using BrainArena.Application.Matches;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.IntegrationTests;

public class RoundBoundaryTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private readonly DateTimeOffset deadline = DateTimeOffset.UnixEpoch.AddSeconds(20);
    private readonly Guid user = Guid.NewGuid();
    private readonly Guid question = Guid.NewGuid();
    private readonly MatchRuntimeState state;

    public RoundBoundaryTests()
    {
        state = new MatchRuntimeState
        {
            MatchId = Guid.NewGuid(), RoomId = Guid.NewGuid(), IsPrivate = false, GameMode = new CalculationGameMode(),
            SecondsPerQuestion = 20, TargetQuestionCount = 1, Topic = RoomTopic.Math, Difficulty = Difficulty.Medium,
            Players = new() { [user] = new PlayerRuntime { UserId = user, DisplayName = "Ana", JoinOrder = 0 } },
            Questions = [new MatchQuestionRuntime
            {
                MatchQuestion = new MatchQuestion
                {
                    Id = question,
                    Question = new Question { Text = "2 + 2", Explanation = "", CorrectNumericAnswer = 4 }
                }
            }]
        };
        state.OpenPhase(0, MatchPhase.Question, deadline);
    }

    [Fact]
    public void CurrentRoundCannotChangePublicScoreOrTieBreaksUntilReveal()
    {
        var second = Guid.NewGuid();
        state.Players[second] = new PlayerRuntime { UserId = second, DisplayName = "Luis", JoinOrder = 1 };
        state.AcceptAnswer(second, question, new(null, 4), new Clock(deadline.AddSeconds(-10)));
        var board = state.BuildScoreboard();
        Assert.Equal(user, board[0].UserId);
        Assert.All(board, row => Assert.Equal(0, row.Score));
        var revealed = state.Reveal(deadline.AddSeconds(5));
        Assert.Equal(second, revealed[0].UserId);
        Assert.Equal(125, revealed[0].Score);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void DeadlineIsExclusiveEvenBeforeDelayContinuationRuns(int ticks)
    {
        var error = Assert.Throws<AppException>(() =>
            state.AcceptAnswer(user, question, new(null, 4), new Clock(deadline.AddTicks(ticks))));
        Assert.Equal(409, error.StatusCode);
        Assert.Empty(state.CurrentQuestion.Answers);
        Assert.Equal(0, state.Players[user].Score);
    }

    [Fact]
    public void LastTickCountsOnceAndEarlyCloseIsFinal()
    {
        var clock = new Clock(deadline.AddTicks(-1));
        var answer = state.AcceptAnswer(user, question, new(null, 4), clock);
        Assert.Equal(100, answer.Result.Points);
        Assert.True(state.CurrentQuestion.EveryoneAnswered.Task.IsCompleted);
        var late = Guid.NewGuid();
        state.Players[late] = new PlayerRuntime { UserId = late, DisplayName = "Luis", JoinOrder = 1 };
        Assert.Throws<AppException>(() => state.AcceptAnswer(late, question, new(null, 4), clock));
        state.Reveal(deadline.AddSeconds(5));
        Assert.Throws<AppException>(() => state.AcceptAnswer(user, question, new(null, 4), clock));
        Assert.Single(state.CurrentQuestion.Answers);
        Assert.Equal(100, state.Players[user].Score);
    }
}
