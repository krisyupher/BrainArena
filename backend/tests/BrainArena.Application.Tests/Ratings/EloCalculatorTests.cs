using BrainArena.Application.Ratings;

namespace BrainArena.Application.Tests.Ratings;

public class EloCalculatorTests
{
    private static readonly Guid A = Guid.NewGuid();
    private static readonly Guid B = Guid.NewGuid();
    private static readonly Guid C = Guid.NewGuid();

    [Fact]
    public void EqualPlayers_NewWinnerGainsHalfOfK()
    {
        var result = EloCalculator.Calculate([new(A, 1200, 0, 300), new(B, 1200, 0, 100)]);
        Assert.Equal(1220, result[A]); // K 40 × (1 − 0.5)
        Assert.Equal(1180, result[B]);
    }

    [Fact]
    public void BeatingAStrongerOpponent_IsWorthMoreThanBeatingAWeakerOne()
    {
        var upset = EloCalculator.Calculate([new(A, 1200, 50, 300), new(B, 1600, 50, 100)]);
        var expected = EloCalculator.Calculate([new(A, 1600, 50, 300), new(B, 1200, 50, 100)]);

        var upsetGain = upset[A] - 1200;
        var expectedGain = expected[A] - 1600;
        Assert.True(upsetGain > 15, $"upset gain {upsetGain}");
        Assert.True(expectedGain < 5, $"expected gain {expectedGain}");
        Assert.Equal(18, upsetGain); // 20 × (1 − 0.0909)
        Assert.Equal(2, expectedGain);
    }

    [Fact]
    public void PointsGetHarderToEarn_AsGamesAndRatingGrow()
    {
        Assert.Equal(40, EloCalculator.KFactor(1200, 0));
        Assert.Equal(40, EloCalculator.KFactor(1200, EloCalculator.ProvisionalGames - 1));
        Assert.Equal(20, EloCalculator.KFactor(1200, EloCalculator.ProvisionalGames));
        Assert.Equal(10, EloCalculator.KFactor(2400, 100));

        var newcomer = EloCalculator.Calculate([new(A, 1500, 0, 1), new(B, 1500, 100, 0)]);
        Assert.Equal(1520, newcomer[A]);
        Assert.Equal(1490, newcomer[B]);
    }

    [Fact]
    public void EqualScores_AreADraw_AndOnlyMoveRatingsTowardEachOther()
    {
        var result = EloCalculator.Calculate([new(A, 1400, 50, 0), new(B, 1200, 50, 0)]);
        Assert.True(result[A] < 1400);
        Assert.True(result[B] > 1200);
    }

    [Fact]
    public void Multiplayer_AveragesPairwiseResults_AndRespectsTheFloor()
    {
        var result = EloCalculator.Calculate([new(A, 1200, 0, 300), new(B, 1200, 0, 200), new(C, 100, 0, 0)]);
        Assert.Equal(1210, result[A]); // vs B: 1 − 0.5; vs C: 1 − 0.998 → 40 × 0.502 / 2 opponents ≈ +10
        Assert.True(result[B] < result[A]);
        Assert.Equal(EloCalculator.MinimumRating, result[C]);
    }
}
