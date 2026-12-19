using System.Numerics;

namespace BrainArena.Application.Symbolic;

/// <summary>Exact rational number, so symbolic answers are compared without floating-point error.</summary>
public readonly record struct Rational
{
    public BigInteger Numerator { get; }
    public BigInteger Denominator { get; }

    public Rational(BigInteger numerator, BigInteger denominator)
    {
        if (denominator.IsZero)
        {
            throw new DivideByZeroException();
        }

        if (denominator.Sign < 0)
        {
            numerator = -numerator;
            denominator = -denominator;
        }

        var gcd = BigInteger.GreatestCommonDivisor(BigInteger.Abs(numerator), denominator);
        if (!gcd.IsZero && !gcd.IsOne)
        {
            numerator /= gcd;
            denominator /= gcd;
        }

        Numerator = numerator;
        Denominator = denominator;
    }

    public bool IsZero => Numerator.IsZero;

    public static Rational Zero => new(BigInteger.Zero, BigInteger.One);

    public static Rational FromDecimalString(string text)
    {
        var negative = text.StartsWith('-');
        var unsigned = negative ? text[1..] : text;
        var dot = unsigned.IndexOf('.');
        var digits = unsigned.Replace(".", string.Empty);
        var scale = dot < 0 ? 0 : unsigned.Length - dot - 1;
        var value = new Rational(BigInteger.Parse(digits), BigInteger.Pow(10, scale));
        return negative ? -value : value;
    }

    public static Rational operator +(Rational a, Rational b) =>
        new(a.Numerator * b.Denominator + b.Numerator * a.Denominator, a.Denominator * b.Denominator);

    public static Rational operator -(Rational a, Rational b) =>
        new(a.Numerator * b.Denominator - b.Numerator * a.Denominator, a.Denominator * b.Denominator);

    public static Rational operator -(Rational a) => new(-a.Numerator, a.Denominator);

    public static Rational operator *(Rational a, Rational b) =>
        new(a.Numerator * b.Numerator, a.Denominator * b.Denominator);

    public static Rational operator /(Rational a, Rational b)
    {
        if (b.IsZero)
        {
            throw new DivideByZeroException();
        }

        return new Rational(a.Numerator * b.Denominator, a.Denominator * b.Numerator);
    }

    public Rational Pow(int exponent)
    {
        if (exponent == 0)
        {
            return new Rational(BigInteger.One, BigInteger.One);
        }

        var magnitude = exponent < 0 ? Reciprocal() : this;
        var count = BigInteger.Abs(exponent);
        return new Rational(BigInteger.Pow(magnitude.Numerator, (int)count), BigInteger.Pow(magnitude.Denominator, (int)count));
    }

    private Rational Reciprocal() => new(Denominator, Numerator);
}
