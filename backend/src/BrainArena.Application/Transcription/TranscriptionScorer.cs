using System.Globalization;
using System.Text;

namespace BrainArena.Application.Transcription;

/// <summary>
/// Scores a typed transcription against the reference text, token by token, with a weighted edit
/// distance. Words count fully; punctuation counts half. A word that differs only in case or accents
/// (ortografía de tildes y mayúsculas) costs a quarter of a mistake; a near-miss spelling (one or two
/// letters off) costs half; anything else costs a full mistake. Deterministic and instant — no AI call,
/// so two players who type the same text always get the same score.
/// </summary>
public static class TranscriptionScorer
{
    public const double CorrectThreshold = 0.85;

    private const double PunctuationWeight = 0.5;
    private const double AccentOrCaseCost = 0.25;
    private const double MisspellingCost = 0.5;
    private const double WordWeight = 1.0;

    private const string PunctuationMarks = ".,;:!?¡¿()\"'-";

    public static double Accuracy(string reference, string submitted)
    {
        var expected = Tokenize(reference);
        var typed = Tokenize(submitted);

        var referenceWeight = expected.Sum(t => Weight(t));
        if (referenceWeight == 0)
        {
            return typed.Count == 0 ? 1 : 0;
        }

        var cost = WeightedEditDistance(expected, typed);
        return Math.Max(0, 1 - cost / referenceWeight);
    }

    public static bool IsCorrect(double accuracy) => accuracy >= CorrectThreshold;

    private static double Weight(Token token) => token.IsWord ? WordWeight : PunctuationWeight;

    private static double WeightedEditDistance(IReadOnlyList<Token> expected, IReadOnlyList<Token> typed)
    {
        var previous = new double[typed.Count + 1];
        var current = new double[typed.Count + 1];

        for (var j = 1; j <= typed.Count; j++)
        {
            previous[j] = previous[j - 1] + Weight(typed[j - 1]);
        }

        for (var i = 1; i <= expected.Count; i++)
        {
            current[0] = previous[0] + Weight(expected[i - 1]);
            for (var j = 1; j <= typed.Count; j++)
            {
                var substitute = previous[j - 1] + SubstitutionCost(expected[i - 1], typed[j - 1]);
                var delete = previous[j] + Weight(expected[i - 1]);
                var insert = current[j - 1] + Weight(typed[j - 1]);
                current[j] = Math.Min(substitute, Math.Min(delete, insert));
            }

            (previous, current) = (current, previous);
        }

        return previous[typed.Count];
    }

    private static double SubstitutionCost(Token expected, Token typed)
    {
        if (expected.IsWord != typed.IsWord)
        {
            return 1;
        }

        if (!expected.IsWord)
        {
            return expected.Text == typed.Text ? 0 : PunctuationWeight;
        }

        if (expected.Text == typed.Text)
        {
            return 0;
        }

        var expectedFolded = Fold(expected.Text);
        var typedFolded = Fold(typed.Text);
        if (expectedFolded == typedFolded)
        {
            return AccentOrCaseCost;
        }

        var allowed = expectedFolded.Length >= 6 ? 2 : 1;
        return EditDistance(expectedFolded, typedFolded) <= allowed ? MisspellingCost : WordWeight;
    }

    private static string Fold(string word)
    {
        var decomposed = word.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToLowerInvariant(c));
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    private static int EditDistance(string a, string b)
    {
        var previous = Enumerable.Range(0, b.Length + 1).ToArray();
        var current = new int[b.Length + 1];
        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }

    private static List<Token> Tokenize(string text)
    {
        var tokens = new List<Token>();
        var word = new StringBuilder();

        void FlushWord()
        {
            if (word.Length > 0)
            {
                tokens.Add(new Token(word.ToString(), true));
                word.Clear();
            }
        }

        foreach (var c in text)
        {
            if (char.IsLetterOrDigit(c))
            {
                word.Append(c);
            }
            else
            {
                FlushWord();
                if (PunctuationMarks.Contains(c))
                {
                    tokens.Add(new Token(c.ToString(), false));
                }
            }
        }

        FlushWord();
        return tokens;
    }

    private readonly record struct Token(string Text, bool IsWord);
}
