using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Matches;

/// <summary>
/// The rules of the formats without a fixed number of questions. Each question is worth one point, which goes to
/// whoever gets it right, or to the fastest if several do; if nobody does, nobody scores. "Best of N" ends when
/// someone has the majority of N; "lead by N" when someone is N points ahead. In sudden death speed doesn't
/// count: the match goes on until exactly one player gets the question right. Questions get harder as it goes on.
/// </summary>
public static class MatchFormats
{
    /// <summary>
    /// Safety limit so a match always ends (two evenly matched players, or two who left): whoever is ahead then
    /// wins. It is stored as the room's QuestionCount. A question bank with fewer questions ends the match sooner.
    /// </summary>
    public const int MaxQuestions = 30;

    /// <summary>Fewest questions a topic needs for a match without a fixed length to be worth starting.</summary>
    public const int MinQuestions = 5;

    /// <summary>The difficulty goes up one step every this many questions.</summary>
    public const int QuestionsPerStep = 2;

    public static bool IsDecided(MatchFormat format, IEnumerable<int> scores)
    {
        var top = scores.OrderDescending().Take(2).ToArray();
        if (top.Length == 0) return false;
        var lead = top[0] - (top.Length > 1 ? top[1] : 0);

        return format switch
        {
            MatchFormat.BestOf5 => top[0] >= 3,
            MatchFormat.BestOf7 => top[0] >= 4,
            MatchFormat.BestOf9 => top[0] >= 5,
            MatchFormat.LeadBy2 => lead >= 2,
            MatchFormat.LeadBy3 => lead >= 3,
            MatchFormat.SuddenDeath => lead >= 1,
            _ => false
        };
    }

    /// <summary>Who takes the question's point, given how long each correct answer took. Null when nobody does.</summary>
    public static Guid? PointWinner(MatchFormat format, IEnumerable<(Guid UserId, TimeSpan TimeTaken)> correctAnswers)
    {
        var fastest = correctAnswers.OrderBy(a => a.TimeTaken).Take(2).ToArray();
        return fastest switch
        {
            [] => null,
            [var only] => only.UserId,
            [var first, var second] when format != MatchFormat.SuddenDeath && first.TimeTaken < second.TimeTaken => first.UserId,
            _ => null
        };
    }

    /// <summary>How many steps harder than the room's difficulty the question at this position is.</summary>
    public static int DifficultyStep(Room room, int index) =>
        room.Format == MatchFormat.FixedQuestions ? 0 : index / QuestionsPerStep;

    /// <summary>Questions drawn from the bank, easiest first when the match gets harder as it goes on.</summary>
    public static IReadOnlyList<Question> InPlayOrder(Room room, IReadOnlyList<Question> drawn) =>
        room.Format == MatchFormat.FixedQuestions ? drawn : drawn.OrderBy(q => q.Difficulty).ToList();
}
