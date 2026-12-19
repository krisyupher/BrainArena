using BrainArena.Application.Common;
using BrainArena.Application.Matches;
using BrainArena.Application.Symbolic;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Tests.Matches;

public class EquationGameModeTests
{
    private readonly EquationGameMode mode = new();

    private static MatchQuestion BuildMatchQuestion(string solution = "(c - b)/a") => new()
    {
        Id = Guid.NewGuid(),
        MatchId = Guid.NewGuid(),
        QuestionId = Guid.NewGuid(),
        OrderIndex = 0,
        Question = new Question
        {
            Id = Guid.NewGuid(),
            Topic = RoomTopic.Math,
            Type = QuestionType.Equation,
            Text = "Despeja x en términos de a, b y c: a·x + b = c",
            CorrectTextAnswer = solution,
            Explanation = $"x = {solution}"
        }
    };

    [Fact]
    public void EveryTemplateSolutionSatisfiesItsOwnEquation()
    {
        var assignments = new[]
        {
            (A: 2L, B: 3L, C: 7L),
            (A: -5L, B: 4L, C: 1L),
            (A: 3L, B: -6L, C: 11L),
            (A: 7L, B: 2L, C: -9L)
        };

        foreach (var template in EquationGameMode.Templates)
        {
            foreach (var (a, b, c) in assignments)
            {
                var values = new Dictionary<string, Rational>
                {
                    ["a"] = new(a, 1),
                    ["b"] = new(b, 1),
                    ["c"] = new(c, 1)
                };
                var x = ExpressionParser.Parse(template.Solution).Evaluate(values)!.Value;
                values["x"] = x;

                var left = ExpressionParser.Parse(template.Lhs).Evaluate(values);
                var right = ExpressionParser.Parse(template.Rhs).Evaluate(values);

                Assert.True(left == right, $"'{template.Display}' is not solved by x = {template.Solution} for a={a}, b={b}, c={c}");
            }
        }
    }

    [Fact]
    public async Task PrepareQuestionsAsync_GeneratesTheRequestedCountOfSymbolicQuestions()
    {
        var room = new Room { Id = Guid.NewGuid(), Name = "Ecuaciones", Topic = RoomTopic.Math, QuestionCount = 8, Difficulty = Difficulty.Hard };

        var questions = await mode.PrepareQuestionsAsync(room, questionRepo: null!, CancellationToken.None);

        Assert.Equal(8, questions.Count);
        Assert.All(questions, q => Assert.Equal(QuestionType.Equation, q.Type));
        Assert.All(questions, q => Assert.Null(q.CorrectNumericAnswer));
        Assert.All(questions, q => Assert.False(string.IsNullOrWhiteSpace(q.CorrectTextAnswer)));
    }

    [Fact]
    public async Task PrepareQuestionsAsync_EasyRoomsOnlyUseEasyTemplates()
    {
        var room = new Room { Id = Guid.NewGuid(), Name = "Ecuaciones", Topic = RoomTopic.Math, QuestionCount = 30, Difficulty = Difficulty.Easy };

        var questions = await mode.PrepareQuestionsAsync(room, questionRepo: null!, CancellationToken.None);

        var easy = EquationGameMode.Templates.Where(t => t.Tier == 0).Select(t => t.Solution).ToHashSet();
        Assert.All(questions, q => Assert.Contains(q.CorrectTextAnswer!, easy));
    }

    [Fact]
    public void ToClientPayload_NeverIncludesTheSolution()
    {
        var matchQuestion = BuildMatchQuestion("(c - b)/a");

        var payload = mode.ToClientPayload(matchQuestion, index: 0, totalQuestions: 5, DateTimeOffset.UtcNow);

        Assert.Equal(EquationGameMode.Key, payload.Kind);
        Assert.DoesNotContain("(c - b)/a", payload.Text);
        Assert.Null(payload.Options);
    }

    [Fact]
    public void ToRevealPayload_IncludesTheSolutionAsText()
    {
        var matchQuestion = BuildMatchQuestion("(c - b)/a");

        var payload = mode.ToRevealPayload(matchQuestion, index: 0, DateTimeOffset.UtcNow, []);

        Assert.Equal("(c - b)/a", payload.CorrectTextAnswer);
        Assert.Null(payload.CorrectNumericAnswer);
    }

    [Theory]
    [InlineData("(c - b)/a", true)]
    [InlineData("x = (-b + c)/a", true)]
    [InlineData("c/a - b/a", true)]
    [InlineData("(c + b)/a", false)]
    [InlineData("c/a + b/a", false)]
    public void EvaluateAnswer_ScoresSymbolicAnswers(string typed, bool expectedCorrect)
    {
        var matchQuestion = BuildMatchQuestion("(c - b)/a");

        var result = mode.EvaluateAnswer(matchQuestion, new SubmittedAnswer(null, null, typed), TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(20));

        Assert.Equal(expectedCorrect, result.IsCorrect);
        Assert.Equal(expectedCorrect ? 150 : 0, result.Points);
    }

    [Fact]
    public void EvaluateAnswer_RejectsMissingText()
    {
        var matchQuestion = BuildMatchQuestion();

        var exception = Assert.Throws<AppException>(
            () => mode.EvaluateAnswer(matchQuestion, new SubmittedAnswer(null, 4m), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20)));

        Assert.Equal(400, exception.StatusCode);
    }
}
