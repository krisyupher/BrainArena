using System.Globalization;
using BrainArena.Application.Abstractions;
using BrainArena.Application.Common;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Matches;

/// <summary>Bound from the "FlashArithmetic" configuration section.</summary>
public class FlashArithmeticOptions
{
    public const string SectionName = "FlashArithmetic";

    /// <summary>
    /// Rounds go from one-digit sums to subtractions, multiplications and divisions (<see cref="FlashOperations"/>):
    /// up a level when somebody gets one right, down when nobody does, in every kind of room. Set to false to go back
    /// to sums of 1-2 digit numbers only, which adapt to the answers just in Solitary.
    /// </summary>
    public bool RisingOperations { get; set; } = true;
}

/// <summary>
/// Numbers flash on screen one at a time; the player types the result once they're all shown. Like
/// CalculationGameMode, every problem is a fresh, not-yet-persisted Question (Text = the comma-delimited
/// steps, e.g. "23,+7,−5,×2"; CorrectNumericAnswer = the result). Text is never sent to clients while a
/// question is live — MatchOrchestrator streams it one step at a time via GetFlashSequence, so the result
/// can't be read off the wire before the flash finishes.
///
/// Rounds are generated one at a time and are identical for every player in the match, so moving the Level
/// with the answers stays fair. With RisingOperations off, Multiplayer/Tournament rooms use the upfront
/// PrepareQuestionsAsync path instead.
///
/// Question.Difficulty (an existing int field, otherwise unused by this mode's siblings) is
/// repurposed here as the per-round numeric Level carrier so ToClientPayload can tell the client
/// what Level a round was — NOT the same concept as Domain.Enums.Difficulty (the Easy/Medium/Hard
/// tier taken from the players' rating), which only ever picks the *starting* Level.
/// </summary>
public class FlashArithmeticGameMode(FlashArithmeticOptions options) : IGameMode
{
    public const string Key = "flash-arithmetic";

    private const int MinLevel = 1;
    private const int MaxLevel = 20;

    // The constants below only apply when RisingOperations is off. Number-count growth is capped — beyond this, further Level increases only speed up the
    // flash (see GetFlashSequence) rather than adding more numbers.
    private const int MinNumberCount = 3;
    private const int MaxNumberCount = 8;

    private const int BaseVisibleMs = 900;
    private const int VisibleMsPerLevel = 30;
    private const int MinVisibleMs = 350;
    private const int MinGapMs = 150;
    private const double GapRatio = 0.35;

    public string ModeKey => Key;

    public Task<IReadOnlyList<Question>> PrepareQuestionsAsync(Room room, IQuestionRepository questionRepo, CancellationToken ct)
    {
        var level = StartingLevelForDifficulty(room.Difficulty);
        var questions = new List<Question>(room.QuestionCount);
        for (var i = 0; i < room.QuestionCount; i++)
        {
            questions.Add(GenerateProblem(room.Topic, Math.Min(level + MatchFormats.DifficultyStep(room, i), MaxLevel)));
        }

        return Task.FromResult<IReadOnlyList<Question>>(questions);
    }

    public bool RequiresIncrementalGeneration(Room room) => options.RisingOperations || room.Kind == RoomKind.Solitary;

    public Task<(Question Question, int NextAdaptiveState)> PrepareNextQuestionAsync(
        Room room, int currentAdaptiveState, bool? previousAnswerWasCorrect, IQuestionRepository questionRepo, CancellationToken ct)
    {
        var level = previousAnswerWasCorrect switch
        {
            null => StartingLevelForDifficulty(room.Difficulty), // first round of the match
            true => Math.Min(currentAdaptiveState + 1, MaxLevel),
            false => Math.Max(currentAdaptiveState - 1, MinLevel) // wrong or timed out — both count as a miss
        };

        return Task.FromResult((GenerateProblem(room.Topic, level), level));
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
            string.Empty, // the numbers ARE the answer — they only ever go out via FlashNumber events
            null,
            endsAtUtc,
            question.Difficulty);
    }

    public FlashSequence GetFlashSequence(MatchQuestion matchQuestion)
    {
        var question = RequireQuestion(matchQuestion);
        var steps = question.Text.Split(',').Select(ParseStep).ToList();
        var visibleMs = options.RisingOperations
            ? (int)FlashOperations.VisibleFor(question.Difficulty).TotalMilliseconds
            : Math.Max(MinVisibleMs, BaseVisibleMs - question.Difficulty * VisibleMsPerLevel);
        var gapMs = Math.Max(MinGapMs, (int)Math.Round(visibleMs * GapRatio));
        return new FlashSequence(
            steps.Select(s => s.Value).ToList(),
            TimeSpan.FromMilliseconds(visibleMs),
            TimeSpan.FromMilliseconds(gapMs),
            steps.Select(s => s.Operation?.ToString()).ToList());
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
            RequireNumericAnswer(question),
            question.Explanation,
            endsAtUtc,
            scoreboard);
    }

    public QuestionReviewEntry ToReviewEntry(MatchQuestion matchQuestion, int index)
    {
        var question = RequireQuestion(matchQuestion);
        return new QuestionReviewEntry(
            index,
            Key,
            question.Text.Replace(",", ", "),
            null,
            null,
            RequireNumericAnswer(question),
            question.Explanation);
    }

    public ScoreResult EvaluateAnswer(MatchQuestion matchQuestion, SubmittedAnswer answer, TimeSpan timeRemaining, TimeSpan timeLimit)
    {
        var question = RequireQuestion(matchQuestion);
        if (answer.NumericValue is null)
        {
            throw new AppException("Invalid answer.", 400);
        }

        var isCorrect = answer.NumericValue.Value == RequireNumericAnswer(question);
        var points = ScoringService.ComputePoints(isCorrect, timeRemaining, timeLimit);
        return new ScoreResult(points, isCorrect);
    }

    private int StartingLevelForDifficulty(Difficulty difficulty) => difficulty switch
    {
        // New players are Medium: they start on the one-digit sums too. Hard starts on two-digit sums.
        Difficulty.Medium when options.RisingOperations => 2,
        Difficulty.Easy => 1,
        Difficulty.Medium => 3,
        Difficulty.Hard => 5,
        _ => 3
    };

    private Question GenerateProblem(RoomTopic topic, int level) =>
        options.RisingOperations ? GenerateOperations(topic, level) : GenerateSum(topic, level);

    private static Question GenerateOperations(RoomTopic topic, int level)
    {
        var steps = FlashOperations.Generate(level, Random.Shared);
        var total = steps[0].Value;
        var workings = new List<string>();
        foreach (var step in steps.Skip(1))
        {
            var result = step.ApplyTo(total);
            workings.Add($"{total} {step.Operation} {step.Value} = {result}");
            total = result;
        }

        // Step by step: written as one expression, × and ÷ would seem to go first.
        return BuildQuestion(topic, level, string.Join(",", steps), total, string.Join(" → ", workings));
    }

    private static Question GenerateSum(RoomTopic topic, int level)
    {
        var random = Random.Shared;
        var numberCount = Math.Clamp(2 + level, MinNumberCount, MaxNumberCount);

        var numbers = new List<int>(numberCount);
        for (var i = 0; i < numberCount; i++)
        {
            numbers.Add(random.Next(1, 100)); // 1-2 digit positive integers
        }

        var sum = numbers.Sum();
        return BuildQuestion(topic, level, string.Join(",", numbers), sum, $"{string.Join(" + ", numbers)} = {sum}");
    }

    private static Question BuildQuestion(RoomTopic topic, int level, string text, int result, string explanation) => new()
    {
        Id = Guid.NewGuid(),
        Topic = topic,
        Difficulty = level,
        Type = QuestionType.FlashArithmetic,
        Text = text,
        Options = null,
        CorrectOptionIndex = null,
        CorrectNumericAnswer = result,
        Explanation = explanation,
        Language = "es"
    };

    private static FlashStep ParseStep(string text)
    {
        char? operation = char.IsAsciiDigit(text[0]) ? null : text[0];
        return new FlashStep(operation, int.Parse(operation is null ? text : text[1..], CultureInfo.InvariantCulture));
    }

    private static Question RequireQuestion(MatchQuestion matchQuestion) =>
        matchQuestion.Question ?? throw new InvalidOperationException("MatchQuestion.Question must be loaded.");

    private static decimal RequireNumericAnswer(Question question) =>
        question.CorrectNumericAnswer ?? throw new InvalidOperationException("Flash-arithmetic question is missing its answer.");
}
