using BrainArena.Application.Transcription;

namespace BrainArena.Application.Tests.Transcription;

public class TranscriptionScorerTests
{
    private const string Reference = "Hola, ¿cómo estás?";

    [Fact]
    public void ExactTranscription_IsPerfect()
    {
        Assert.Equal(1.0, TranscriptionScorer.Accuracy(Reference, Reference));
    }

    [Fact]
    public void MissingComma_CostsHalfOfAPunctuationMark()
    {
        // 3 words (1 each) + 3 punctuation marks (0.5 each) = 4.5; a missing comma costs 0.5.
        var accuracy = TranscriptionScorer.Accuracy(Reference, "Hola ¿cómo estás?");

        Assert.Equal(1 - 0.5 / 4.5, accuracy, precision: 9);
        Assert.True(TranscriptionScorer.IsCorrect(accuracy));
    }

    [Fact]
    public void MissingAccent_IsAnOrthographyMistakeNotAFullOne()
    {
        var accuracy = TranscriptionScorer.Accuracy(Reference, "Hola, ¿como estás?");

        Assert.Equal(1 - 0.25 / 4.5, accuracy, precision: 9);
    }

    [Fact]
    public void WrongCase_IsAnOrthographyMistakeNotAFullOne()
    {
        var accuracy = TranscriptionScorer.Accuracy("hola, ¿cómo estás?", "Hola, ¿cómo estás?");

        Assert.Equal(1 - 0.25 / 4.5, accuracy, precision: 9);
    }

    [Fact]
    public void OneLetterOff_IsAMisspellingCostingHalf()
    {
        var accuracy = TranscriptionScorer.Accuracy(Reference, "Hola, ¿cómo estaz?");

        Assert.Equal(1 - 0.5 / 4.5, accuracy, precision: 9);
    }

    [Fact]
    public void UnrelatedWord_CostsAFullMistake()
    {
        var accuracy = TranscriptionScorer.Accuracy(Reference, "Hola, ¿cómo perro?");

        Assert.Equal(1 - 1.0 / 4.5, accuracy, precision: 9);
    }

    [Fact]
    public void EmptyAnswer_ScoresZero()
    {
        Assert.Equal(0, TranscriptionScorer.Accuracy(Reference, string.Empty));
    }

    [Fact]
    public void Gibberish_IsNotCorrect()
    {
        var accuracy = TranscriptionScorer.Accuracy("El perro corre rápido por el parque.", "xx yy zz");

        Assert.False(TranscriptionScorer.IsCorrect(accuracy));
    }

    [Fact]
    public void SameTypedText_AlwaysScoresTheSame()
    {
        var first = TranscriptionScorer.Accuracy("El perro corre rápido.", "El perro corre rapido");
        var second = TranscriptionScorer.Accuracy("El perro corre rápido.", "El perro corre rapido");

        Assert.Equal(first, second);
    }
}
