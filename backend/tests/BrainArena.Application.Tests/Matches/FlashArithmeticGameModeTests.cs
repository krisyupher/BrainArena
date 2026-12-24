using BrainArena.Application.Common;
using BrainArena.Application.Matches;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Tests.Matches;

public class FlashArithmeticGameModeTests
{
    private readonly FlashArithmeticGameMode mode = new(new FlashArithmeticOptions());
    private readonly FlashArithmeticGameMode sumsOnly = new(new FlashArithmeticOptions { RisingOperations = false });

    private static MatchQuestion BuildMatchQuestion(string text = "20,22", decimal correctAnswer = 42m, int level = 3) => new()
    {
        Id = Guid.NewGuid(),
        MatchId = Guid.NewGuid(),
        QuestionId = Guid.NewGuid(),
        OrderIndex = 0,
        Question = new Question
        {
            Id = Guid.NewGuid(),
            Topic = RoomTopic.Math,
            Type = QuestionType.FlashArithmetic,
            Difficulty = level,
            Text = text,
            Options = null,
            CorrectOptionIndex = null,
            CorrectNumericAnswer = correctAnswer,
            Explanation = "20 + 22 = 42"
        }
    };

    [Fact]
    public void EvaluateAnswer_CorrectSum_AwardsPoints()
    {
        var matchQuestion = BuildMatchQuestion(correctAnswer: 42m);

        var result = mode.EvaluateAnswer(matchQuestion, new SubmittedAnswer(null, 42m), TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(20));

        Assert.True(result.IsCorrect);
        Assert.Equal(150, result.Points);
    }

    [Fact]
    public void EvaluateAnswer_WrongSum_ScoresZero()
    {
        var matchQuestion = BuildMatchQuestion(correctAnswer: 42m);

        var result = mode.EvaluateAnswer(matchQuestion, new SubmittedAnswer(null, 41m), TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(20));

        Assert.False(result.IsCorrect);
        Assert.Equal(0, result.Points);
    }

    [Fact]
    public void EvaluateAnswer_MissingNumericValue_ThrowsAppException()
    {
        var matchQuestion = BuildMatchQuestion();

        var exception = Assert.Throws<AppException>(
            () => mode.EvaluateAnswer(matchQuestion, new SubmittedAnswer(null, null), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20)));

        Assert.Equal(400, exception.StatusCode);
    }

    [Fact]
    public void ToClientPayload_NeverIncludesTheNumbers_ButDoesIncludeTheLevel()
    {
        var matchQuestion = BuildMatchQuestion(text: "20,22", level: 5);

        var payload = mode.ToClientPayload(matchQuestion, index: 0, totalQuestions: 5, DateTimeOffset.UtcNow);

        Assert.Equal(FlashArithmeticGameMode.Key, payload.Kind);
        // The numbers are the answer — they're only streamed one at a time via GetFlashSequence.
        Assert.Equal(string.Empty, payload.Text);
        Assert.Null(payload.Options);
        Assert.Equal(5, payload.Level);
    }

    [Fact]
    public void GetFlashSequence_ParsesTheNumbersInOrder()
    {
        var matchQuestion = BuildMatchQuestion(text: "23,7,45,12", correctAnswer: 87m, level: 3);

        var sequence = mode.GetFlashSequence(matchQuestion);

        Assert.Equal([23, 7, 45, 12], sequence.Numbers);
    }

    [Fact]
    public void GetFlashSequence_ShowsEachNumberForLessTimeAsLevelRises()
    {
        var slow = sumsOnly.GetFlashSequence(BuildMatchQuestion(level: 1));
        var fast = sumsOnly.GetFlashSequence(BuildMatchQuestion(level: 10));

        Assert.True(fast.VisibleFor < slow.VisibleFor);
        Assert.True(fast.GapAfter < slow.GapAfter);
    }

    [Fact]
    public void GetFlashSequence_NeverDropsBelowAReadableMinimum()
    {
        var sequence = sumsOnly.GetFlashSequence(BuildMatchQuestion(level: 20));

        Assert.Equal(TimeSpan.FromMilliseconds(350), sequence.VisibleFor);
        Assert.Equal(TimeSpan.FromMilliseconds(150), sequence.GapAfter);
    }

    [Fact]
    public void FlashSequence_TotalDuration_HasNoTrailingGapAfterTheLastNumber()
    {
        var sequence = new FlashSequence([1, 2, 3], TimeSpan.FromMilliseconds(800), TimeSpan.FromMilliseconds(300));

        Assert.Equal(TimeSpan.FromMilliseconds(3 * 800 + 2 * 300), sequence.TotalDuration);
    }

    [Fact]
    public void OtherModes_AreNotFlashSequences()
    {
        IGameMode calculation = new CalculationGameMode();

        Assert.Null(calculation.GetFlashSequence(BuildMatchQuestion()));
    }

    [Fact]
    public void ToRevealPayload_IncludesTheCorrectSumButNoOptionIndex()
    {
        var matchQuestion = BuildMatchQuestion(correctAnswer: 42m);

        var payload = mode.ToRevealPayload(matchQuestion, index: 0, DateTimeOffset.UtcNow, []);

        Assert.Equal(FlashArithmeticGameMode.Key, payload.Kind);
        Assert.Equal(42m, payload.CorrectNumericAnswer);
        Assert.Null(payload.CorrectOptionIndex);
    }

    [Theory]
    [InlineData(RoomKind.Multiplayer)]
    [InlineData(RoomKind.Solitary)]
    public void RequiresIncrementalGeneration_InEveryRoom_ButOnlyInSolitaryWithSumsOnly(RoomKind kind)
    {
        var room = new Room { Id = Guid.NewGuid(), Name = "Flash Room", Kind = kind };

        Assert.True(mode.RequiresIncrementalGeneration(room));
        Assert.Equal(kind == RoomKind.Solitary, sumsOnly.RequiresIncrementalGeneration(room));
    }

    [Fact]
    public async Task SumsOnly_PrepareQuestionsAsync_GeneratesExactlyTheRequestedCount_AllAtTheSameFixedLevel()
    {
        var room = new Room { Id = Guid.NewGuid(), Name = "Flash Room", Topic = RoomTopic.Math, QuestionCount = 8, Difficulty = Difficulty.Hard };

        var questions = await sumsOnly.PrepareQuestionsAsync(room, questionRepo: null!, CancellationToken.None);

        Assert.Equal(8, questions.Count);
        Assert.All(questions, q => Assert.Equal(QuestionType.FlashArithmetic, q.Type));
        Assert.All(questions, q => Assert.NotNull(q.CorrectNumericAnswer));
        Assert.All(questions, q => Assert.Null(q.Options));
        // Every round is generated at the identical Level, never adapting mid-match.
        Assert.All(questions, q => Assert.Equal(questions[0].Difficulty, q.Difficulty));
    }

    [Fact]
    public async Task SumsOnly_PrepareQuestionsAsync_TextIsACommaDelimitedSequenceWhoseSumIsTheCorrectAnswer()
    {
        var room = new Room { Id = Guid.NewGuid(), Name = "Flash Room", Topic = RoomTopic.Math, QuestionCount = 5 };

        var questions = await sumsOnly.PrepareQuestionsAsync(room, questionRepo: null!, CancellationToken.None);

        Assert.All(questions, q =>
        {
            var numbers = q.Text.Split(',').Select(int.Parse).ToList();
            Assert.Equal(numbers.Sum(), q.CorrectNumericAnswer);
            Assert.All(numbers, n => Assert.InRange(n, 1, 99));
        });
    }

    [Fact]
    public async Task PrepareNextQuestionAsync_FirstRound_ResetsToTheStartingLevelForDifficulty_RegardlessOfPassedInState()
    {
        var room = new Room { Id = Guid.NewGuid(), Name = "Flash Room", Topic = RoomTopic.Math, Difficulty = Difficulty.Hard };

        var (question, nextState) = await mode.PrepareNextQuestionAsync(room, currentAdaptiveState: 99, previousAnswerWasCorrect: null, questionRepo: null!, CancellationToken.None);

        Assert.Equal(5, nextState); // Hard's starting Level
        Assert.Equal(5, question.Difficulty);
    }

    [Fact]
    public async Task PrepareNextQuestionAsync_CorrectAnswer_StepsTheLevelUp()
    {
        var room = new Room { Id = Guid.NewGuid(), Name = "Flash Room", Topic = RoomTopic.Math };

        var (_, nextState) = await mode.PrepareNextQuestionAsync(room, currentAdaptiveState: 4, previousAnswerWasCorrect: true, questionRepo: null!, CancellationToken.None);

        Assert.Equal(5, nextState);
    }

    [Fact]
    public async Task PrepareNextQuestionAsync_WrongOrMissedAnswer_StepsTheLevelDown()
    {
        var room = new Room { Id = Guid.NewGuid(), Name = "Flash Room", Topic = RoomTopic.Math };

        var (_, nextState) = await mode.PrepareNextQuestionAsync(room, currentAdaptiveState: 4, previousAnswerWasCorrect: false, questionRepo: null!, CancellationToken.None);

        Assert.Equal(3, nextState);
    }

    [Fact]
    public async Task PrepareNextQuestionAsync_LevelNeverDropsBelowOne()
    {
        var room = new Room { Id = Guid.NewGuid(), Name = "Flash Room", Topic = RoomTopic.Math };

        var (_, nextState) = await mode.PrepareNextQuestionAsync(room, currentAdaptiveState: 1, previousAnswerWasCorrect: false, questionRepo: null!, CancellationToken.None);

        Assert.Equal(1, nextState);
    }

    [Fact]
    public async Task PrepareNextQuestionAsync_LevelNeverExceedsTheCeiling()
    {
        var room = new Room { Id = Guid.NewGuid(), Name = "Flash Room", Topic = RoomTopic.Math };

        var (_, nextState) = await mode.PrepareNextQuestionAsync(room, currentAdaptiveState: 20, previousAnswerWasCorrect: true, questionRepo: null!, CancellationToken.None);

        Assert.Equal(20, nextState);
    }

    [Theory]
    [InlineData(Difficulty.Easy, 1)]
    [InlineData(Difficulty.Medium, 2)]
    [InlineData(Difficulty.Hard, 5)]
    public async Task FirstRound_StartsAtThePlayersLevel(Difficulty difficulty, int expected)
    {
        var room = new Room { Id = Guid.NewGuid(), Name = "Flash Room", Topic = RoomTopic.Math, Difficulty = difficulty };

        var (question, level) = await mode.PrepareNextQuestionAsync(room, 0, null, null!, CancellationToken.None);

        Assert.Equal(expected, level);
        Assert.Equal(expected, question.Difficulty);
    }

    [Fact]
    public async Task EveryLevel_StreamsStepsThatLeadToTheStoredAnswer()
    {
        var room = new Room { Id = Guid.NewGuid(), Name = "Flash Room", Topic = RoomTopic.Math };
        for (var level = 1; level <= 20; level++)
        {
            for (var i = 0; i < 200; i++)
            {
                var (question, _) = await mode.PrepareNextQuestionAsync(room, level - 1, true, null!, CancellationToken.None);
                Assert.Equal(level, question.Difficulty);
                var sequence = mode.GetFlashSequence(new MatchQuestion { Question = question });

                Assert.Null(sequence.Operations![0]);
                decimal total = sequence.Numbers[0];
                for (var n = 1; n < sequence.Numbers.Count; n++)
                {
                    var value = sequence.Numbers[n];
                    total = sequence.Operations[n] switch
                    {
                        "+" => total + value,
                        "−" => total - value,
                        "×" => total * value,
                        "÷" => total / value, // decimal: an inexact division would fail the check below
                        var other => throw new InvalidOperationException($"Unexpected operation {other}")
                    };
                    Assert.True(total >= 1 && total == decimal.Truncate(total), $"{question.Text} passes through {total}");
                }

                Assert.Equal(question.CorrectNumericAnswer, total);
                Assert.EndsWith($"= {total}", question.Explanation);
            }
        }
    }

    [Fact]
    public void Operations_ArriveInOrder_SumsThenSubtractionsThenMultiplicationsThenDivisions()
    {
        static HashSet<char> Used(int level) => Enumerable.Range(0, 300)
            .SelectMany(_ => FlashOperations.Generate(level, Random.Shared))
            .Where(s => s.Operation is not null).Select(s => s.Operation!.Value).ToHashSet();
        static IEnumerable<int> Numbers(int level) => Enumerable.Range(0, 300)
            .SelectMany(_ => FlashOperations.Generate(level, Random.Shared)).Select(s => s.Value);

        Assert.All(Numbers(2), n => Assert.InRange(n, 1, 9));
        Assert.All(Numbers(3), n => Assert.True(n % 10 == 0 && n is >= 10 and <= 90));
        Assert.All(Numbers(5), n => Assert.InRange(n, 10, 99));
        for (var level = 1; level <= 6; level++) Assert.Equal(['+'], Used(level));
        for (var level = 7; level <= 9; level++) Assert.True(Used(level).SetEquals(['+', '−']));
        for (var level = 10; level <= 12; level++) Assert.True(Used(level) is var u && u.Contains('×') && !u.Contains('÷'));
        Assert.Contains('÷', Used(13));
        Assert.True(Used(20).SetEquals(['+', '−', '×', '÷']));
    }

    [Fact]
    public async Task Explanation_ShowsTheRunningTotalStepByStep()
    {
        var room = new Room { Id = Guid.NewGuid(), Name = "Flash Room", Topic = RoomTopic.Math };

        var (question, _) = await mode.PrepareNextQuestionAsync(room, 0, true, null!, CancellationToken.None);

        var numbers = mode.GetFlashSequence(new MatchQuestion { Question = question }).Numbers;
        var partial = numbers[0] + numbers[1];
        Assert.Equal($"{numbers[0]} + {numbers[1]} = {partial} → {partial} + {numbers[2]} = {partial + numbers[2]}", question.Explanation);
    }
}
