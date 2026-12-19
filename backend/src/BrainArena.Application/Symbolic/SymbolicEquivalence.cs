using System.Numerics;
using System.Text.RegularExpressions;

namespace BrainArena.Application.Symbolic;

/// <summary>
/// Decides whether a typed answer equals the reference solution as an algebraic expression. Both sides
/// are evaluated with exact rationals at fixed sample points for the problem's parameters; two
/// expressions are equivalent when they agree at every point where both are defined. So "(c-b)/a",
/// "c/a - b/a" and "x = (-b + c)/a" all match, and nothing is ever compared as floating point.
/// </summary>
public static class SymbolicEquivalence
{
    private const int SamplePoints = 12;
    private const int MinComparedPoints = 6;

    private static readonly BigInteger[] Pool =
    [
        2, -3, 5, 7, -4, 11, 13, -6, 3, 9, -8, 17
    ];

    private static readonly Regex LeadingUnknown = new(@"^\s*x\s*=\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool AreEquivalent(string candidate, string reference, IReadOnlyList<string> parameters)
    {
        Expression candidateExpression;
        Expression referenceExpression;
        try
        {
            candidateExpression = ExpressionParser.Parse(LeadingUnknown.Replace(candidate, string.Empty));
            referenceExpression = ExpressionParser.Parse(reference);
        }
        catch (FormatException)
        {
            return false;
        }

        var compared = 0;
        for (var sample = 0; sample < SamplePoints; sample++)
        {
            var values = BuildAssignment(parameters, sample);
            Rational? expected;
            Rational? actual;
            try
            {
                expected = referenceExpression.Evaluate(values);
                actual = candidateExpression.Evaluate(values);
            }
            catch (FormatException)
            {
                // The answer uses a symbol the problem doesn't define (e.g. still "x" on the right-hand side).
                return false;
            }

            if (expected is null)
            {
                continue;
            }

            if (actual is null || actual.Value != expected.Value)
            {
                return false;
            }

            compared++;
        }

        return compared >= MinComparedPoints;
    }

    private static Dictionary<string, Rational> BuildAssignment(IReadOnlyList<string> parameters, int sample)
    {
        var values = new Dictionary<string, Rational>();
        for (var p = 0; p < parameters.Count; p++)
        {
            var index = (sample * 7 + p * 5 + 1) % Pool.Length;
            values[parameters[p]] = new Rational(Pool[index], BigInteger.One);
        }

        return values;
    }
}
