using System.Numerics;
using BrainArena.Application.Symbolic;

namespace BrainArena.Application.Tests.Symbolic;

public class SymbolicEquivalenceTests
{
    private static readonly string[] Parameters = ["a", "b", "c"];

    private static Rational R(long value) => new(value, 1);

    [Theory]
    [InlineData("(c - b)/a")]
    [InlineData("c/a - b/a")]
    [InlineData("(-b + c)/a")]
    [InlineData("x = (c - b)/a")]
    [InlineData("x=(c-b)/a")]
    [InlineData("(c−b)÷a")]
    [InlineData("2*(c-b)/(2*a)")]
    [InlineData("(c-b)*a^-1")]
    [InlineData("(c - b)·a^-1")]
    public void AcceptsEveryEquivalentFormOfTheSolution(string candidate)
    {
        Assert.True(SymbolicEquivalence.AreEquivalent(candidate, "(c - b)/a", Parameters));
    }

    [Theory]
    [InlineData("(c + b)/a")]
    [InlineData("c - b/a")]
    [InlineData("(c - b)/c")]
    [InlineData("(c - b)/(a + 1)")]
    [InlineData("x")]
    [InlineData("(c - b)/x")]
    [InlineData("(c - d)/a")]
    [InlineData("")]
    [InlineData("((c - b)/a")]
    [InlineData("c..b/a")]
    public void RejectsWrongOrInvalidAnswers(string candidate)
    {
        Assert.False(SymbolicEquivalence.AreEquivalent(candidate, "(c - b)/a", Parameters));
    }

    [Fact]
    public void ExpressionParser_ReadsImplicitMultiplication()
    {
        var expression = ExpressionParser.Parse("2a + 3(b - 1)");
        var values = new Dictionary<string, Rational> { ["a"] = R(4), ["b"] = R(2) };

        Assert.Equal(R(2 * 4 + 3 * (2 - 1)), expression.Evaluate(values));
    }

    [Fact]
    public void ExpressionParser_HonoursOperatorPrecedenceAndPowers()
    {
        var expression = ExpressionParser.Parse("-a^2 + b*c/2");
        var values = new Dictionary<string, Rational> { ["a"] = R(3), ["b"] = R(4), ["c"] = R(5) };

        // -(3^2) + (4*5)/2 = -9 + 10 = 1, since unary minus applies after the power.
        Assert.Equal(R(1), expression.Evaluate(values));
    }

    [Fact]
    public void ExpressionParser_ReturnsNullForDivisionByZero()
    {
        var expression = ExpressionParser.Parse("1/a");

        Assert.Null(expression.Evaluate(new Dictionary<string, Rational> { ["a"] = Rational.Zero }));
    }

    [Fact]
    public void ExpressionParser_RejectsNonIntegerExponents()
    {
        Assert.Throws<FormatException>(() => ExpressionParser.Parse("a^(1/2)").Evaluate(new Dictionary<string, Rational> { ["a"] = R(4) }));
    }

    [Fact]
    public void Rational_StaysExactWhereDoublesWouldDrift()
    {
        var third = new Rational(1, 3);
        var sum = third + third + third;

        Assert.Equal(R(1), sum);
        Assert.Equal(new Rational(BigInteger.Parse("1"), BigInteger.Parse("10")), Rational.FromDecimalString("0.1"));
    }
}
