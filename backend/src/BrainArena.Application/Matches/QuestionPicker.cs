using BrainArena.Application.Abstractions;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Matches;

/// <summary>
/// Chooses bank questions by their difficulty score (1 to 10): the match starts at the level of its players and
/// goes up one point every <see cref="MatchFormats.QuestionsPerStep"/> questions, in every kind of room.
/// </summary>
public static class QuestionPicker
{
    public const int HardestScore = 10;

    /// <summary>The score of the first question. The room's difficulty comes from the players' Elo.</summary>
    public static int StartingScore(Difficulty difficulty) => difficulty switch
    {
        Difficulty.Easy => 1,
        Difficulty.Medium => 3,
        _ => 5
    };

    /// <summary>
    /// The questions in the order they will be asked, never easier than the one before. When a score runs out,
    /// the closest one left is used, so a small bank still fills the match.
    /// </summary>
    public static IReadOnlyList<Guid> PickRising(IEnumerable<QuestionLevel> bank, Difficulty difficulty, int count)
    {
        var left = bank.ToArray();
        Random.Shared.Shuffle(left);
        var available = left.ToList();
        var chosen = new List<QuestionLevel>(count);

        for (var i = 0; i < count && available.Count > 0; i++)
        {
            var target = Math.Min(StartingScore(difficulty) + i / MatchFormats.QuestionsPerStep, HardestScore);
            var next = available.MinBy(q => Math.Abs(q.Difficulty - target))!;
            available.Remove(next);
            chosen.Add(next);
        }

        return chosen.OrderBy(q => q.Difficulty).Select(q => q.Id).ToList();
    }
}
