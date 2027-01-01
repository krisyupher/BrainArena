using BrainArena.Application.Matches;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Tests.Matches;

public class MatchFormatsTests
{
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly Guid Luis = Guid.NewGuid();

    [Theory]
    [InlineData(MatchFormat.BestOf5, 2, 2, false)]
    [InlineData(MatchFormat.BestOf5, 3, 2, true)]
    [InlineData(MatchFormat.BestOf7, 3, 0, false)]
    [InlineData(MatchFormat.BestOf7, 4, 3, true)]
    [InlineData(MatchFormat.BestOf9, 4, 4, false)]
    [InlineData(MatchFormat.BestOf9, 5, 0, true)]
    [InlineData(MatchFormat.LeadBy2, 8, 7, false)]
    [InlineData(MatchFormat.LeadBy2, 7, 9, true)]
    [InlineData(MatchFormat.LeadBy3, 5, 3, false)]
    [InlineData(MatchFormat.LeadBy3, 3, 0, true)]
    [InlineData(MatchFormat.SuddenDeath, 0, 0, false)]
    [InlineData(MatchFormat.SuddenDeath, 0, 1, true)]
    [InlineData(MatchFormat.FixedQuestions, 900, 0, false)]
    public void IsDecided_FollowsEachFormat(MatchFormat format, int ana, int luis, bool decided) =>
        Assert.Equal(decided, MatchFormats.IsDecided(format, [ana, luis]));

    [Fact]
    public void PointGoesToTheOnlyOneRight_OrTheFastest_ExceptInSuddenDeath()
    {
        var ana = (Ana, TimeSpan.FromSeconds(4));
        var luis = (Luis, TimeSpan.FromSeconds(3));

        Assert.Null(MatchFormats.PointWinner(MatchFormat.LeadBy2, []));
        Assert.Equal(Ana, MatchFormats.PointWinner(MatchFormat.LeadBy2, [ana]));
        Assert.Equal(Luis, MatchFormats.PointWinner(MatchFormat.BestOf5, [ana, luis]));
        Assert.Null(MatchFormats.PointWinner(MatchFormat.LeadBy2, [ana, (Luis, ana.Item2)]));
        Assert.Null(MatchFormats.PointWinner(MatchFormat.SuddenDeath, [ana, luis]));
        Assert.Equal(Ana, MatchFormats.PointWinner(MatchFormat.SuddenDeath, [ana]));
    }

    [Theory]
    [InlineData(CalculationGameMode.Key)]
    [InlineData(FlashArithmeticGameMode.Key)]
    [InlineData(SimonMemoryGameMode.Key)]
    [InlineData(EquationGameMode.Key)]
    public async Task GeneratedQuestionsGetHarderOnlyWithoutAFixedLength(string key)
    {
        IGameMode mode = new IGameMode[]
        {
            new CalculationGameMode(), new FlashArithmeticGameMode(new FlashArithmeticOptions { RisingOperations = false }), new SimonMemoryGameMode(new SimonMemoryOptions { RisingLength = false }), new EquationGameMode()
        }.Single(m => m.ModeKey == key);
        Room Room(MatchFormat format) => new()
        {
            Name = "Duelo", QuestionCount = MatchFormats.MaxQuestions, Difficulty = Difficulty.Easy, Format = format
        };

        var rising = await mode.PrepareQuestionsAsync(Room(MatchFormat.LeadBy3), null!, CancellationToken.None);
        var flat = await mode.PrepareQuestionsAsync(Room(MatchFormat.FixedQuestions), null!, CancellationToken.None);

        Assert.Equal(1, rising[0].Difficulty);
        Assert.True(rising[^1].Difficulty >= 4, $"ended at {rising[^1].Difficulty}");
        Assert.All(flat, q => Assert.Equal(1, q.Difficulty));
        // Every level must still be playable: the presentation is built from the stored question.
        Assert.All(rising, q => mode.GetFlashSequence(new MatchQuestion { Question = q }));
    }
}
