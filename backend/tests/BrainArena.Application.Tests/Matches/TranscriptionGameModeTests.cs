using BrainArena.Application.Common;
using BrainArena.Application.Matches;
using BrainArena.Application.Questions;
using BrainArena.Application.Transcription;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Tests.Matches;

public class TranscriptionGameModeTests
{
    private readonly TranscriptionGameMode mode = new();

    private static MatchQuestion BuildMatchQuestion(string transcript = "Hola, ¿cómo estás?") => new()
    {
        Id = Guid.NewGuid(),
        MatchId = Guid.NewGuid(),
        QuestionId = Guid.NewGuid(),
        OrderIndex = 0,
        Question = new Question
        {
            Id = Guid.NewGuid(),
            Topic = RoomTopic.Geography,
            Type = QuestionType.Transcription,
            Text = "Escucha el audio y escribe exactamente lo que oyes.",
            CorrectTextAnswer = transcript,
            Explanation = string.Empty
        }
    };

    [Fact]
    public void ExactTranscription_IsCorrectAndEarnsTheSpeedBonus()
    {
        var result = mode.EvaluateAnswer(
            BuildMatchQuestion(),
            new SubmittedAnswer(null, null, "Hola, ¿cómo estás?"),
            TimeSpan.FromSeconds(20),
            TimeSpan.FromSeconds(20));

        Assert.True(result.IsCorrect);
        Assert.Equal(ScoringService.BasePoints + ScoringService.MaxSpeedBonus, result.Points);
    }

    [Fact]
    public void AccentMistakeOnly_IsStillCorrectAndEarnsTheBonus()
    {
        var accuracy = TranscriptionScorer.Accuracy("Hola, ¿cómo estás?", "Hola, ¿como estás?");

        var result = mode.EvaluateAnswer(
            BuildMatchQuestion(),
            new SubmittedAnswer(null, null, "Hola, ¿como estás?"),
            TimeSpan.FromSeconds(20),
            TimeSpan.FromSeconds(20));

        Assert.True(result.IsCorrect);
        Assert.Equal((int)Math.Round(accuracy * ScoringService.BasePoints) + ScoringService.MaxSpeedBonus, result.Points);
    }

    [Fact]
    public void TooManyMistakes_EarnPartialCreditWithoutTheSpeedBonus()
    {
        var accuracy = TranscriptionScorer.Accuracy("Hola, ¿cómo estás?", "Hola ¿como estás?");

        var result = mode.EvaluateAnswer(
            BuildMatchQuestion(),
            new SubmittedAnswer(null, null, "Hola ¿como estás?"),
            TimeSpan.FromSeconds(20),
            TimeSpan.FromSeconds(20));

        Assert.False(result.IsCorrect);
        Assert.Equal((int)Math.Round(accuracy * ScoringService.BasePoints), result.Points);
    }

    [Fact]
    public void WrongTranscription_ScoresLowAndIsNotCorrect()
    {
        var result = mode.EvaluateAnswer(
            BuildMatchQuestion(),
            new SubmittedAnswer(null, null, "perro gato casa"),
            TimeSpan.FromSeconds(20),
            TimeSpan.FromSeconds(20));

        Assert.False(result.IsCorrect);
        Assert.True(result.Points < 50);
    }

    [Fact]
    public void BlankSubmission_IsRejected()
    {
        var exception = Assert.Throws<AppException>(
            () => mode.EvaluateAnswer(BuildMatchQuestion(), new SubmittedAnswer(null, null, "   "), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20)));

        Assert.Equal(400, exception.StatusCode);
    }

    [Fact]
    public void ToClientPayload_NeverIncludesTheTranscript()
    {
        var matchQuestion = BuildMatchQuestion("Hola, ¿cómo estás?");

        var payload = mode.ToClientPayload(matchQuestion, index: 0, totalQuestions: 3, DateTimeOffset.UtcNow);

        Assert.Equal(TranscriptionGameMode.Key, payload.Kind);
        Assert.DoesNotContain("Hola", payload.Text);
    }

    [Fact]
    public void ToRevealPayload_IncludesTheTranscriptAsText()
    {
        var payload = mode.ToRevealPayload(BuildMatchQuestion("Hola, ¿cómo estás?"), 0, DateTimeOffset.UtcNow, []);

        Assert.Equal("Hola, ¿cómo estás?", payload.CorrectTextAnswer);
        Assert.Null(payload.CorrectNumericAnswer);
    }

    [Fact]
    public void UploadValidation_RejectsOversizedOrUnsupportedAudio()
    {
        var tooBig = new TranscriptionUploadRequest(RoomTopic.Geography, "es", "Hola a todos", new byte[TranscriptionUploadValidation.MaxAudioBytes + 1], "audio/mpeg");
        var wrongType = new TranscriptionUploadRequest(RoomTopic.Geography, "es", "Hola a todos", [1, 2, 3], "image/png");

        Assert.Throws<AppException>(() => TranscriptionUploadValidation.Validate(tooBig));
        Assert.Throws<AppException>(() => TranscriptionUploadValidation.Validate(wrongType));
    }
}
