using BrainArena.Application.Abstractions;
using BrainArena.Application.Common;
using BrainArena.Application.Transcription;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Matches;

/// <summary>
/// Players hear a recording and type what they heard, with punctuation and spelling. The questions are
/// admin-recorded (audio plus the reference transcript) from the bank, so the audio is the only thing
/// players ever receive before the question closes — the transcript itself is revealed afterwards.
/// </summary>
public class TranscriptionGameMode : IGameMode
{
    public const string Key = "transcription";

    private const int MaxAnswerLength = 1000;

    public string ModeKey => Key;

    public async Task<IReadOnlyList<Question>> PrepareQuestionsAsync(Room room, IQuestionRepository questionRepo, CancellationToken ct) =>
        MatchFormats.InPlayOrder(room, await questionRepo.GetRandomByTypeAndTopicAsync(QuestionType.Transcription, room.Topic, room.QuestionCount, ct));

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
            string.Empty,
            endsAtUtc,
            scoreboard,
            RequireTranscript(question));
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
            string.Empty,
            RequireTranscript(question));
    }

    public ScoreResult EvaluateAnswer(MatchQuestion matchQuestion, SubmittedAnswer answer, TimeSpan timeRemaining, TimeSpan timeLimit)
    {
        var question = RequireQuestion(matchQuestion);
        var typed = answer.TextValue?.Trim();
        if (string.IsNullOrEmpty(typed) || typed.Length > MaxAnswerLength)
        {
            throw new AppException("Escribe lo que escuchas (máximo 1000 caracteres).", 400);
        }

        var accuracy = TranscriptionScorer.Accuracy(RequireTranscript(question), typed);
        var isCorrect = TranscriptionScorer.IsCorrect(accuracy);

        // Accuracy earns partial credit; the speed bonus only applies once the transcription counts as correct.
        var points = (int)Math.Round(accuracy * ScoringService.BasePoints)
                     + (isCorrect ? ScoringService.SpeedBonus(timeRemaining, timeLimit) : 0);
        return new ScoreResult(points, isCorrect);
    }

    private static Question RequireQuestion(MatchQuestion matchQuestion) =>
        matchQuestion.Question ?? throw new InvalidOperationException("MatchQuestion.Question must be loaded.");

    private static string RequireTranscript(Question question) =>
        question.CorrectTextAnswer ?? throw new InvalidOperationException("Transcription question is missing its transcript.");
}
