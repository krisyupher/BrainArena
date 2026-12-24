using BrainArena.Application.Common;
using BrainArena.Application.Matches;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Tests.Matches;

public class SimonMemoryGameModeTests
{
    private readonly SimonMemoryGameMode mode = new(new SimonMemoryOptions());
    private readonly SimonMemoryGameMode fixedLength = new(new SimonMemoryOptions { RisingLength = false });

    private static MatchQuestion BuildMatchQuestion(string pattern = "0,1,2", int level = 1) => new()
    {
        Id = Guid.NewGuid(),
        MatchId = Guid.NewGuid(),
        QuestionId = Guid.NewGuid(),
        OrderIndex = 0,
        Question = new Question
        {
            Id = Guid.NewGuid(),
            Topic = RoomTopic.Math,
            Type = QuestionType.SimonMemory,
            Difficulty = level,
            Text = pattern,
            CorrectTextAnswer = pattern,
            Explanation = string.Empty
        }
    };

    [Fact]
    public async Task WithoutRisingLength_EveryPatternHasTheLengthOfTheChosenDifficulty()
    {
        var room = new Room
        {
            Id = Guid.NewGuid(),
            Name = "Simon room",
            Topic = RoomTopic.Math,
            QuestionCount = 6,
            Difficulty = Difficulty.Hard
        };

        Assert.False(fixedLength.RequiresIncrementalGeneration(room));
        var questions = await fixedLength.PrepareQuestionsAsync(room, questionRepo: null!, CancellationToken.None);

        Assert.Equal(6, questions.Count);
        Assert.All(questions, question =>
        {
            Assert.Equal(QuestionType.SimonMemory, question.Type);
            Assert.Equal(3, question.Difficulty);
            var colours = question.Text.Split(',').Select(int.Parse).ToArray();
            Assert.Equal(7, colours.Length);
            Assert.All(colours, colour => Assert.InRange(colour, 0, 3));
            Assert.Null(question.Options);
        });
    }

    private static int LengthOf(Question question) => question.Text.Split(',').Length;

    [Theory]
    [InlineData(Difficulty.Easy, 3)]
    [InlineData(Difficulty.Medium, 5)]
    [InlineData(Difficulty.Hard, 7)]
    public async Task FirstRound_StartsAtThePlayersLevel(Difficulty difficulty, int length)
    {
        var room = new Room { Name = "Simon", Difficulty = difficulty };

        Assert.True(mode.RequiresIncrementalGeneration(room));
        var (question, _) = await mode.PrepareNextQuestionAsync(room, 0, null, null!, CancellationToken.None);

        Assert.Equal(length, LengthOf(question));
    }

    [Fact]
    public async Task RightAnswers_KeepMakingTheSequenceLonger_UpToAHundredWithinTwentyRounds()
    {
        var room = new Room { Name = "Simon", Difficulty = Difficulty.Medium };
        var (question, level) = await mode.PrepareNextQuestionAsync(room, 0, null, null!, CancellationToken.None);
        var lengths = new List<int> { LengthOf(question) };
        for (var round = 2; round <= 20; round++)
        {
            (question, level) = await mode.PrepareNextQuestionAsync(room, level, true, null!, CancellationToken.None);
            lengths.Add(LengthOf(question));
        }

        Assert.Equal([5, 6, 7, 8, 9, 10, 12, 14, 16, 19, 22, 26, 31, 37, 44, 52, 62, 74, 88, 100], lengths);
        Assert.True(question.CorrectTextAnswer!.Length <= 1000); // the column's limit

        (question, _) = await mode.PrepareNextQuestionAsync(room, level, true, null!, CancellationToken.None);
        Assert.Equal(100, LengthOf(question));
    }

    [Fact]
    public async Task AMiss_MakesTheNextSequenceShorter_ButNeverUnderThree()
    {
        var room = new Room { Name = "Simon", Difficulty = Difficulty.Medium };
        var (_, level) = await mode.PrepareNextQuestionAsync(room, 0, null, null!, CancellationToken.None);
        var lengths = new List<int>();
        for (var i = 0; i < 4; i++)
        {
            (var question, level) = await mode.PrepareNextQuestionAsync(room, level, false, null!, CancellationToken.None);
            lengths.Add(LengthOf(question));
        }

        Assert.Equal([4, 3, 3, 3], lengths);
    }

    [Theory]
    [InlineData(5, 20, 20)]
    [InlineData(5, 10, 10)]
    [InlineData(22, 20, 27)]
    [InlineData(100, 20, 105)]
    public void AnswerTime_GrowsOnlyWhenTheSequenceNeedsIt(int length, int roomSeconds, int expected)
    {
        var question = BuildMatchQuestion(string.Join(',', Enumerable.Repeat(1, length)));
        var limit = TimeSpan.FromSeconds(roomSeconds);

        Assert.Equal(TimeSpan.FromSeconds(expected), mode.AnswerTime(question, limit));
        Assert.Equal(limit, fixedLength.AnswerTime(question, limit));
    }

    [Fact]
    public void ToClientPayload_HidesThePatternUntilTheServerStreamsIt()
    {
        var payload = mode.ToClientPayload(BuildMatchQuestion("0,1,2"), 0, 5, DateTimeOffset.UtcNow);

        Assert.Equal(SimonMemoryGameMode.Key, payload.Kind);
        Assert.Equal(string.Empty, payload.Text);
        Assert.Null(payload.Options);
    }

    [Fact]
    public void GetFlashSequence_StreamsColourIndexesInOrder()
    {
        var sequence = fixedLength.GetFlashSequence(BuildMatchQuestion("3,0,3,2", level: 2));

        Assert.Equal([3, 0, 3, 2], sequence.Numbers);
        Assert.Equal(TimeSpan.FromMilliseconds(620), sequence.VisibleFor);
        Assert.Equal(TimeSpan.FromMilliseconds(190), sequence.GapAfter);
    }

    [Fact]
    public void EvaluateAnswer_ExactOrderedPattern_AwardsSpeedAdjustedPoints()
    {
        var result = mode.EvaluateAnswer(
            BuildMatchQuestion("0,1,2"),
            new SubmittedAnswer(null, null, "0,1,2"),
            TimeSpan.FromSeconds(10),
            TimeSpan.FromSeconds(20));

        Assert.True(result.IsCorrect);
        Assert.Equal(125, result.Points);
    }

    [Fact]
    public void EvaluateAnswer_SameColoursInTheWrongOrder_ScoresZero()
    {
        var result = mode.EvaluateAnswer(
            BuildMatchQuestion("0,1,2"),
            new SubmittedAnswer(null, null, "2,1,0"),
            TimeSpan.FromSeconds(20),
            TimeSpan.FromSeconds(20));

        Assert.False(result.IsCorrect);
        Assert.Equal(0, result.Points);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0,1")]
    [InlineData("0,1,4")]
    [InlineData("red,blue,green")]
    public void EvaluateAnswer_MissingOrMalformedPattern_Throws(string? pattern)
    {
        var exception = Assert.Throws<AppException>(() =>
            mode.EvaluateAnswer(BuildMatchQuestion(), new SubmittedAnswer(null, null, pattern), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20)));

        Assert.Equal(400, exception.StatusCode);
    }

    [Fact]
    public void RevealAndReview_OnlyExposeThePatternAfterTheRoundCloses()
    {
        var matchQuestion = BuildMatchQuestion("0,1,2");

        var reveal = mode.ToRevealPayload(matchQuestion, 0, DateTimeOffset.UtcNow, []);
        var review = mode.ToReviewEntry(matchQuestion, 0);

        Assert.Equal("rojo → azul → verde", reveal.CorrectTextAnswer);
        Assert.Contains("Patrón correcto", reveal.Explanation);
        Assert.Equal("rojo → azul → verde", review.CorrectTextAnswer);
    }
}
