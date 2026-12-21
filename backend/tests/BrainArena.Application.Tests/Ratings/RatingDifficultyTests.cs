using BrainArena.Application.Ratings;
using BrainArena.Application.Tests.Fakes;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Tests.Ratings;

public class RatingDifficultyTests
{
    [Theory]
    [InlineData(100, Difficulty.Easy)]
    [InlineData(1149, Difficulty.Easy)]
    [InlineData(1150, Difficulty.Medium)]
    [InlineData(1200, Difficulty.Medium)] // a brand-new player
    [InlineData(1349, Difficulty.Medium)]
    [InlineData(1350, Difficulty.Hard)]
    [InlineData(2400, Difficulty.Hard)]
    public void FromRating_MapsTheAverageEloToOneLevel(int rating, Difficulty expected) =>
        Assert.Equal(expected, RatingDifficulty.FromRating(rating));

    [Fact]
    public async Task AverageModeRating_CountsUnratedPlayersAtTheStartingRating_AndIgnoresOtherModes()
    {
        var ratings = new FakeRatingRepository();
        var users = new FakeUserRepository();
        var service = new RatingService(ratings, users, new StubModes(), TimeProvider.System);
        var ana = users.Seed("Ana");
        var luis = users.Seed("Luis");
        ratings.Rows.AddRange([
            new PlayerRating { UserId = ana.Id, GameMode = "calculation", Rating = 1500, PeakRating = 1500, GamesPlayed = 12 },
            new PlayerRating { UserId = luis.Id, GameMode = "multiple-choice", Rating = 2000, PeakRating = 2000, GamesPlayed = 40 }
        ]);

        // Ana 1500 + Luis unrated in calculation (1200) -> 1350 -> Hard.
        var average = await service.GetAverageModeRatingAsync([ana.Id, luis.Id], "calculation");
        Assert.Equal(1350, average);
        Assert.Equal(Difficulty.Hard, RatingDifficulty.FromRating(average));

        Assert.Equal(1200, await service.GetAverageModeRatingAsync([], "calculation"));
    }
}
