using BrainArena.Application.Abstractions;
using BrainArena.Application.Common;
using BrainArena.Application.Symbolic;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Matches;

/// <summary>
/// Players solve for x in a linear equation whose coefficients are symbols (a, b, c), so the answer
/// is an expression such as "(c - b)/a", not a number. Answers are compared symbolically
/// (<see cref="SymbolicEquivalence"/>), so any equivalent form is accepted. Problems are generated
/// per match — no admin authoring — and the reference solution lives only in
/// <see cref="Question.CorrectTextAnswer"/>, which is never sent before the question closes.
/// </summary>
public class EquationGameMode : IGameMode
{
    public const string Key = "equations";

    private static readonly string[] Parameters = ["a", "b", "c"];

    // Each template: the equation as displayed, its two sides with x (for the solution check in tests),
    // the solution for x, and the difficulty tier it belongs to (0 = easy, 1 = medium, 2 = hard;
    // 3 and 4 are only reached as a long match gets harder).
    public static readonly EquationTemplate[] Templates =
    [
        new("a·x + b = c", "a*x + b", "c", "(c - b)/a", 0),
        new("a·x - b = c", "a*x - b", "c", "(c + b)/a", 0),
        new("a·(x + b) = c", "a*(x + b)", "c", "c/a - b", 1),
        new("(x + b)/a = c", "(x + b)/a", "c", "a*c - b", 1),
        new("a·x + b = c·x", "a*x + b", "c*x", "b/(c - a)", 2),
        new("a·(x - b) = c·x", "a*(x - b)", "c*x", "a*b/(a - c)", 3),
        new("a·x + b = c·x + a", "a*x + b", "c*x + a", "(a - b)/(a - c)", 3),
        new("x/a + x/b = c", "x/a + x/b", "c", "a*b*c/(a + b)", 3),
        new("a·(x + b) = c·(x - b)", "a*(x + b)", "c*(x - b)", "b*(a + c)/(c - a)", 4),
        new("(x + a)/(x + b) = c", "(x + a)/(x + b)", "c", "(b*c - a)/(1 - c)", 4)
    ];

    private static readonly int HardestTier = Templates.Max(t => t.Tier);

    public string ModeKey => Key;

    public Task<IReadOnlyList<Question>> PrepareQuestionsAsync(Room room, IQuestionRepository questionRepo, CancellationToken ct)
    {
        var maxTier = MaxTierFor(room.Difficulty);
        var questions = new List<Question>(room.QuestionCount);
        for (var i = 0; i < room.QuestionCount; i++)
        {
            // Past its starting level, a match that gets harder stops asking the easiest kinds.
            var step = MatchFormats.DifficultyStep(room, i);
            var tier = Math.Min(maxTier + step, HardestTier);
            var eligible = Templates.Where(t => t.Tier <= tier && (step == 0 || t.Tier >= tier - 1)).ToArray();
            questions.Add(BuildQuestion(room.Topic, eligible[Random.Shared.Next(eligible.Length)]));
        }

        return Task.FromResult<IReadOnlyList<Question>>(questions);
    }

    public QuestionClientPayload ToClientPayload(MatchQuestion matchQuestion, int index, int totalQuestions, DateTimeOffset endsAtUtc)
    {
        var question = RequireQuestion(matchQuestion);
        return new QuestionClientPayload(
            matchQuestion.MatchId,
            matchQuestion.Id,
            index,
            totalQuestions,
            Key,
            question.Text,
            null,
            endsAtUtc);
    }

    public QuestionRevealPayload ToRevealPayload(
        MatchQuestion matchQuestion,
        int index,
        DateTimeOffset endsAtUtc,
        IReadOnlyList<ScoreboardEntry> scoreboard)
    {
        var question = RequireQuestion(matchQuestion);
        return new QuestionRevealPayload(
            matchQuestion.MatchId,
            matchQuestion.Id,
            index,
            Key,
            null,
            null,
            question.Explanation,
            endsAtUtc,
            scoreboard,
            RequireTextAnswer(question));
    }

    public QuestionReviewEntry ToReviewEntry(MatchQuestion matchQuestion, int index)
    {
        var question = RequireQuestion(matchQuestion);
        return new QuestionReviewEntry(
            index,
            Key,
            question.Text,
            null,
            null,
            null,
            question.Explanation,
            RequireTextAnswer(question));
    }

    public ScoreResult EvaluateAnswer(MatchQuestion matchQuestion, SubmittedAnswer answer, TimeSpan timeRemaining, TimeSpan timeLimit)
    {
        var question = RequireQuestion(matchQuestion);
        if (string.IsNullOrWhiteSpace(answer.TextValue) || answer.TextValue.Length > 200)
        {
            throw new AppException("Invalid answer.", 400);
        }

        var isCorrect = SymbolicEquivalence.AreEquivalent(answer.TextValue, RequireTextAnswer(question), Parameters);
        var points = ScoringService.ComputePoints(isCorrect, timeRemaining, timeLimit);
        return new ScoreResult(points, isCorrect);
    }

    public static int MaxTierFor(Difficulty difficulty) => difficulty switch
    {
        Difficulty.Easy => 0,
        Difficulty.Medium => 1,
        _ => 2
    };

    private static Question BuildQuestion(RoomTopic topic, EquationTemplate template)
    {
        return new Question
        {
            Id = Guid.NewGuid(),
            Topic = topic,
            Difficulty = template.Tier + 1,
            Type = QuestionType.Equation,
            Text = $"Despeja x en términos de a, b y c: {template.Display}",
            Options = null,
            CorrectOptionIndex = null,
            CorrectNumericAnswer = null,
            CorrectTextAnswer = template.Solution,
            Explanation = $"x = {template.Solution}",
            Language = "es"
        };
    }

    private static Question RequireQuestion(MatchQuestion matchQuestion) =>
        matchQuestion.Question ?? throw new InvalidOperationException("MatchQuestion.Question must be loaded.");

    private static string RequireTextAnswer(Question question) =>
        question.CorrectTextAnswer ?? throw new InvalidOperationException("Equation question is missing its solution.");
}

public sealed record EquationTemplate(string Display, string Lhs, string Rhs, string Solution, int Tier);
