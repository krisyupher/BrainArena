using BrainArena.Application.Common;
using BrainArena.Application.Matches;
using BrainArena.Application.Tests.Fakes;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Tests.Matches;

public class MultipleChoiceGameModeTests
{
    private readonly MultipleChoiceGameMode mode = new(new MultipleChoiceOptions());

    private static MatchQuestion BuildMatchQuestion(int correctOptionIndex = 1) => new()
    {
        Id = Guid.NewGuid(),
        MatchId = Guid.NewGuid(),
        QuestionId = Guid.NewGuid(),
        OrderIndex = 0,
        Question = new Question
        {
            Id = Guid.NewGuid(),
            Topic = RoomTopic.Math,
            Type = QuestionType.MultipleChoice,
            Text = "2 + 2 = ?",
            Options = ["3", "4", "5", "6"],
            CorrectOptionIndex = correctOptionIndex,
            Explanation = "2 + 2 = 4"
        }
    };

    [Fact]
    public void EvaluateAnswer_CorrectWithFullTimeRemaining_AwardsMaxSpeedBonus()
    {
        var matchQuestion = BuildMatchQuestion(correctOptionIndex: 1);

        var result = mode.EvaluateAnswer(matchQuestion, new SubmittedAnswer(1, null), TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(20));

        Assert.True(result.IsCorrect);
        Assert.Equal(150, result.Points);
    }

    [Fact]
    public void EvaluateAnswer_WrongOption_ScoresZero()
    {
        var matchQuestion = BuildMatchQuestion(correctOptionIndex: 1);

        var result = mode.EvaluateAnswer(matchQuestion, new SubmittedAnswer(2, null), TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(20));

        Assert.False(result.IsCorrect);
        Assert.Equal(0, result.Points);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    [InlineData(null)]
    public void EvaluateAnswer_OptionIndexOutOfRangeOrMissing_ThrowsAppException(int? optionIndex)
    {
        var matchQuestion = BuildMatchQuestion();

        var exception = Assert.Throws<AppException>(
            () => mode.EvaluateAnswer(matchQuestion, new SubmittedAnswer(optionIndex, null), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20)));

        Assert.Equal(400, exception.StatusCode);
    }

    [Fact]
    public void ToClientPayload_NeverIncludesTheCorrectAnswer()
    {
        var matchQuestion = BuildMatchQuestion(correctOptionIndex: 1);

        var payload = mode.ToClientPayload(matchQuestion, index: 0, totalQuestions: 5, DateTimeOffset.UtcNow);

        Assert.Equal(MultipleChoiceGameMode.Key, payload.Kind);
        Assert.Equal(4, payload.Options!.Count);
    }

    [Fact]
    public void ToRevealPayload_IncludesTheCorrectOptionButNoNumericAnswer()
    {
        var matchQuestion = BuildMatchQuestion(correctOptionIndex: 2);

        var payload = mode.ToRevealPayload(matchQuestion, index: 0, DateTimeOffset.UtcNow, []);

        Assert.Equal(MultipleChoiceGameMode.Key, payload.Kind);
        Assert.Equal(2, payload.CorrectOptionIndex);
        Assert.Null(payload.CorrectNumericAnswer);
    }

    private static async Task<FakeQuestionRepository> BuildBankAsync()
    {
        var bank = new FakeQuestionRepository();
        for (var i = 0; i < 80; i++)
        {
            await bank.AddAsync(new Question
            {
                Id = Guid.NewGuid(), Topic = i % 2 == 0 ? RoomTopic.Math : RoomTopic.Geography, Difficulty = i / 2 % 10 + 1,
                Text = $"Question {i}", Options = ["a", "b", "c", "d"], CorrectOptionIndex = 0, Explanation = "Because."
            });
        }
        return bank;
    }

    private static Room Room(Difficulty level, int count, MatchFormat format, RoomTopic topic = RoomTopic.Math) =>
        new() { Name = "Sala", Topic = topic, Difficulty = level, QuestionCount = count, Format = format };

    [Theory]
    [InlineData(Difficulty.Easy, 1)]
    [InlineData(Difficulty.Medium, 3)]
    [InlineData(Difficulty.Hard, 5)]
    public async Task Questions_StartAtThePlayersLevelAndGetHarder_InEveryKindOfMatch(Difficulty level, int first)
    {
        foreach (var format in new[] { MatchFormat.FixedQuestions, MatchFormat.LeadBy3 })
        {
            var questions = await mode.PrepareQuestionsAsync(Room(level, 10, format), await BuildBankAsync(), default);

            Assert.Equal(Enumerable.Range(0, 10).Select(i => first + i / 2), questions.Select(q => q.Difficulty));
            Assert.All(questions, q => Assert.Equal(RoomTopic.Math, q.Topic));
        }
    }

    [Fact]
    public async Task Questions_KeepRisingAndNeverRepeat_WhenALevelRunsOut()
    {
        var questions = await mode.PrepareQuestionsAsync(
            Room(Difficulty.Hard, MatchFormats.MaxQuestions, MatchFormat.LeadBy3), await BuildBankAsync(), default);

        Assert.Equal(MatchFormats.MaxQuestions, questions.Select(q => q.Id).Distinct().Count());
        Assert.Equal(questions.Select(q => q.Difficulty).Order(), questions.Select(q => q.Difficulty));
    }

    [Fact]
    public async Task AllTopics_MixesThem()
    {
        var questions = await mode.PrepareQuestionsAsync(
            Room(Difficulty.Easy, MatchFormats.MaxQuestions, MatchFormat.LeadBy3, RoomTopic.All), await BuildBankAsync(), default);

        Assert.Equal(2, questions.Select(q => q.Topic).Distinct().Count());
    }

    [Fact]
    public async Task RisingDifficultyCanBeSwitchedOff()
    {
        var random = new MultipleChoiceGameMode(new MultipleChoiceOptions { RisingDifficulty = false });

        var questions = await random.PrepareQuestionsAsync(Room(Difficulty.Hard, 10, MatchFormat.FixedQuestions), await BuildBankAsync(), default);

        Assert.Equal(1, questions[0].Difficulty); // the plain draw, not the players' level
    }
}
