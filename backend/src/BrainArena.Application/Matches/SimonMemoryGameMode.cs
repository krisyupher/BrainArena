using BrainArena.Application.Abstractions;
using BrainArena.Application.Common;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Matches;

/// <summary>
/// A multiplayer Simon-style memory round. The server streams a four-colour pattern one item at a
/// time and only accepts a complete, ordered colour sequence after the presentation has ended.
/// The pattern is stored internally as comma-separated colour indexes (0-3), never in the live
/// question payload.
/// </summary>
public sealed class SimonMemoryGameMode : IGameMode
{
    public const string Key = "simon-memory";

    private const int ColourCount = 4;
    private const int MaxLength = 12;

    public string ModeKey => Key;

    public Task<IReadOnlyList<Question>> PrepareQuestionsAsync(Room room, IQuestionRepository questionRepo, CancellationToken ct)
    {
        var level = SettingsFor(room.Difficulty).Level;
        var questions = new List<Question>(room.QuestionCount);
        for (var i = 0; i < room.QuestionCount; i++)
        {
            questions.Add(GeneratePattern(room.Topic, SettingsForLevel(level + MatchFormats.DifficultyStep(room, i))));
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
            string.Empty,
            null,
            endsAtUtc,
            question.Difficulty);
    }

    public FlashSequence GetFlashSequence(MatchQuestion matchQuestion)
    {
        var question = RequireQuestion(matchQuestion);
        var settings = SettingsForLevel(question.Difficulty);
        return new FlashSequence(ParsePattern(question), settings.VisibleFor, settings.GapAfter);
    }

    public QuestionRevealPayload ToRevealPayload(
        MatchQuestion matchQuestion,
        int index,
        DateTimeOffset endsAtUtc,
        IReadOnlyList<ScoreboardEntry> scoreboard)
    {
        var question = RequireQuestion(matchQuestion);
        var pattern = DescribePattern(ParsePattern(question));
        return new QuestionRevealPayload(
            matchQuestion.MatchId,
            matchQuestion.Id,
            index,
            Key,
            null,
            null,
            $"Patrón correcto: {pattern}",
            endsAtUtc,
            scoreboard,
            pattern);
    }

    public QuestionReviewEntry ToReviewEntry(MatchQuestion matchQuestion, int index)
    {
        var question = RequireQuestion(matchQuestion);
        var pattern = DescribePattern(ParsePattern(question));
        return new QuestionReviewEntry(
            index,
            Key,
            "Patrón de colores",
            null,
            null,
            null,
            $"Patrón correcto: {pattern}",
            pattern);
    }

    public ScoreResult EvaluateAnswer(MatchQuestion matchQuestion, SubmittedAnswer answer, TimeSpan timeRemaining, TimeSpan timeLimit)
    {
        var expected = ParsePattern(RequireQuestion(matchQuestion));
        var submitted = ParseSubmittedPattern(answer.TextValue, expected.Count);
        var isCorrect = expected.SequenceEqual(submitted);
        return new ScoreResult(ScoringService.ComputePoints(isCorrect, timeRemaining, timeLimit), isCorrect);
    }

    private static Question GeneratePattern(RoomTopic topic, SimonSettings settings)
    {
        var pattern = Enumerable.Range(0, settings.Length)
            .Select(_ => Random.Shared.Next(ColourCount))
            .ToArray();

        return new Question
        {
            Id = Guid.NewGuid(),
            Topic = topic,
            Difficulty = settings.Level,
            Type = QuestionType.SimonMemory,
            Text = string.Join(',', pattern),
            Options = null,
            CorrectOptionIndex = null,
            CorrectNumericAnswer = null,
            CorrectTextAnswer = string.Join(',', pattern),
            Explanation = "",
            Language = "es"
        };
    }

    private static IReadOnlyList<int> ParsePattern(Question question)
    {
        var parts = question.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || parts.Any(part => !int.TryParse(part, out var colour) || colour is < 0 or >= ColourCount))
        {
            throw new InvalidOperationException("Simon-memory question has an invalid pattern.");
        }

        return parts.Select(int.Parse).ToArray();
    }

    private static IReadOnlyList<int> ParseSubmittedPattern(string? rawAnswer, int expectedLength)
    {
        if (string.IsNullOrWhiteSpace(rawAnswer))
        {
            throw new AppException("Invalid pattern.", 400);
        }

        var parts = rawAnswer.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length != expectedLength || parts.Any(part => !int.TryParse(part, out var colour) || colour is < 0 or >= ColourCount))
        {
            throw new AppException("Invalid pattern.", 400);
        }

        return parts.Select(int.Parse).ToArray();
    }

    private static string DescribePattern(IEnumerable<int> pattern) => string.Join(" → ", pattern.Select(colour => colour switch
    {
        0 => "rojo",
        1 => "azul",
        2 => "verde",
        3 => "amarillo",
        _ => throw new InvalidOperationException("Simon-memory question has an invalid colour.")
    }));

    private static SimonSettings SettingsFor(Difficulty difficulty) => difficulty switch
    {
        Difficulty.Easy => new SimonSettings(1, 3, TimeSpan.FromMilliseconds(800), TimeSpan.FromMilliseconds(240)),
        Difficulty.Medium => new SimonSettings(2, 5, TimeSpan.FromMilliseconds(620), TimeSpan.FromMilliseconds(190)),
        Difficulty.Hard => new SimonSettings(3, 7, TimeSpan.FromMilliseconds(470), TimeSpan.FromMilliseconds(150)),
        _ => new SimonSettings(2, 5, TimeSpan.FromMilliseconds(620), TimeSpan.FromMilliseconds(190))
    };

    private static SimonSettings SettingsForLevel(int level) => level switch
    {
        1 => SettingsFor(Difficulty.Easy),
        3 => SettingsFor(Difficulty.Hard),
        // Past Hard, only reached as a long match gets harder: one more colour per level and a little faster.
        > 3 => new SimonSettings(
            level,
            Math.Min(4 + level, MaxLength),
            TimeSpan.FromMilliseconds(Math.Max(300, 470 - 30 * (level - 3))),
            TimeSpan.FromMilliseconds(150)),
        _ => SettingsFor(Difficulty.Medium)
    };

    private static Question RequireQuestion(MatchQuestion matchQuestion) =>
        matchQuestion.Question ?? throw new InvalidOperationException("MatchQuestion.Question must be loaded.");

    private sealed record SimonSettings(int Level, int Length, TimeSpan VisibleFor, TimeSpan GapAfter);
}
