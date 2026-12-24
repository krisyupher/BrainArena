using BrainArena.Application.Abstractions;
using BrainArena.Application.Common;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Matches;

/// <summary>Bound from the "SimonMemory" configuration section.</summary>
public class SimonMemoryOptions
{
    public const string SectionName = "SimonMemory";

    /// <summary>
    /// Every round somebody gets right makes the next sequence longer, and one nobody gets right makes it shorter.
    /// Set to false to go back to a length that depends on the players' level, with little or no growth.
    /// </summary>
    public bool RisingLength { get; set; } = true;
}

/// <summary>
/// A multiplayer Simon-style memory round. The server streams a four-colour pattern one item at a
/// time and only accepts a complete, ordered colour sequence after the presentation has ended.
/// The pattern is stored internally as comma-separated colour indexes (0-3), never in the live
/// question payload.
/// The sequence's length follows <see cref="Lengths"/>, one round at a time: everyone in the match sees the same
/// sequence, so growing with the best answer stays fair.
/// </summary>
public sealed class SimonMemoryGameMode(SimonMemoryOptions options) : IGameMode
{
    public const string Key = "simon-memory";

    private const int ColourCount = 4;
    private const int MaxLength = 12;
    public const int LongestSequence = 100;

    /// <summary>
    /// Colours to remember at each level (level 1 first). One more each time at first, then a fifth more, so that
    /// 100 is within reach of a 20 round practice: 3, 4, 5, 6, 7, 8, 9, 10, 12, 14, 16, 19, 22 ... 88, 100.
    /// </summary>
    public static readonly IReadOnlyList<int> Lengths = BuildLengths();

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

    public bool RequiresIncrementalGeneration(Room room) => options.RisingLength;

    /// <summary>The adaptive state is the level: a position in <see cref="Lengths"/>, counted from 1.</summary>
    public Task<(Question Question, int NextAdaptiveState)> PrepareNextQuestionAsync(
        Room room, int currentAdaptiveState, bool? previousAnswerWasCorrect, IQuestionRepository questionRepo, CancellationToken ct)
    {
        var level = previousAnswerWasCorrect switch
        {
            null => StartingLevel(room.Difficulty),
            true => Math.Min(currentAdaptiveState + 1, Lengths.Count),
            false => Math.Max(currentAdaptiveState - 1, 1)
        };

        return Task.FromResult((GeneratePattern(room.Topic, RisingSettings(level)), level));
    }

    /// <summary>A long sequence can't be repeated in the room's usual time: allow at least a second per colour.</summary>
    public TimeSpan AnswerTime(MatchQuestion matchQuestion, TimeSpan roomLimit)
    {
        if (!options.RisingLength) return roomLimit;
        var needed = TimeSpan.FromSeconds(5 + ParsePattern(RequireQuestion(matchQuestion)).Count);
        return needed > roomLimit ? needed : roomLimit;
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
        var settings = options.RisingLength ? RisingSettings(question.Difficulty) : SettingsForLevel(question.Difficulty);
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

    private static int[] BuildLengths()
    {
        var lengths = new List<int> { 3 };
        while (lengths[^1] < LongestSequence)
        {
            lengths.Add(Math.Min(lengths[^1] + Math.Max(1, lengths[^1] / 5), LongestSequence));
        }

        return [.. lengths];
    }

    private static int StartingLevel(Difficulty difficulty) => difficulty switch
    {
        Difficulty.Easy => 1,
        Difficulty.Hard => 5,
        _ => 3
    };

    /// <summary>Longer sequences are also shown a little faster, down to a pace that can still be followed.</summary>
    private static SimonSettings RisingSettings(int level)
    {
        var length = Lengths[Math.Clamp(level, 1, Lengths.Count) - 1];
        var visibleMs = Math.Max(350, 800 - 50 * (length - Lengths[0]));
        return new SimonSettings(
            level, length, TimeSpan.FromMilliseconds(visibleMs), TimeSpan.FromMilliseconds(Math.Max(150, visibleMs * 0.3)));
    }

    // Lengths and pace used when RisingLength is off.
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
