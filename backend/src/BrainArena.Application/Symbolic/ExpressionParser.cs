using System.Text;

namespace BrainArena.Application.Symbolic;

/// <summary>
/// Parses the algebraic answers a player types: numbers, letters as variables, + - * / ^, parentheses,
/// implicit multiplication ("2a", "2(c-b)"), and the common typing variants ("·", "×", "÷", "²", "³").
/// Only integer exponents are accepted, which keeps evaluation exact.
/// </summary>
public static class ExpressionParser
{
    public static Expression Parse(string input)
    {
        var tokens = Tokenize(Normalize(input));
        var parser = new Parser(tokens);
        var expression = parser.ParseExpression();
        if (!parser.AtEnd)
        {
            throw new FormatException("Unexpected token.");
        }

        return expression;
    }

    private static string Normalize(string input)
    {
        var builder = new StringBuilder(input.Trim());
        builder.Replace('·', '*').Replace('⋅', '*').Replace('×', '*').Replace('÷', '/').Replace('−', '-');
        builder.Replace("²", "^2").Replace("³", "^3");
        return builder.ToString();
    }

    private static List<Token> Tokenize(string text)
    {
        var tokens = new List<Token>();
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
            }
            else if (char.IsDigit(c) || (c == '.' && i + 1 < text.Length && char.IsDigit(text[i + 1])))
            {
                var start = i;
                while (i < text.Length && (char.IsDigit(text[i]) || text[i] == '.'))
                {
                    i++;
                }

                var number = text[start..i];
                if (number.Count(ch => ch == '.') > 1 || number.EndsWith('.'))
                {
                    throw new FormatException($"Invalid number '{number}'.");
                }

                tokens.Add(new Token(TokenKind.Number, number));
            }
            else if (char.IsLetter(c))
            {
                var start = i;
                while (i < text.Length && char.IsLetter(text[i]))
                {
                    i++;
                }

                // "ab" is a product of two variables, not one variable named "ab": split letter runs.
                for (var j = start; j < i; j++)
                {
                    tokens.Add(new Token(TokenKind.Identifier, text[j].ToString()));
                }
            }
            else
            {
                var kind = c switch
                {
                    '+' => TokenKind.Plus,
                    '-' => TokenKind.Minus,
                    '*' => TokenKind.Star,
                    '/' => TokenKind.Slash,
                    '^' => TokenKind.Caret,
                    '(' => TokenKind.LParen,
                    ')' => TokenKind.RParen,
                    _ => throw new FormatException($"Unsupported character '{c}'.")
                };
                tokens.Add(new Token(kind, c.ToString()));
                i++;
            }
        }

        tokens.Add(new Token(TokenKind.End, string.Empty));
        return tokens;
    }

    private enum TokenKind
    {
        Number,
        Identifier,
        Plus,
        Minus,
        Star,
        Slash,
        Caret,
        LParen,
        RParen,
        End
    }

    private readonly record struct Token(TokenKind Kind, string Text);

    private sealed class Parser(List<Token> tokens)
    {
        private int _position;

        public bool AtEnd => Peek().Kind == TokenKind.End;

        private Token Peek() => tokens[_position];

        private Token Consume() => tokens[_position++];

        public Expression ParseExpression()
        {
            var left = ParseTerm();
            while (Peek().Kind is TokenKind.Plus or TokenKind.Minus)
            {
                var op = Consume().Kind;
                var right = ParseTerm();
                left = op == TokenKind.Plus ? new Binary(BinaryOp.Add, left, right) : new Binary(BinaryOp.Subtract, left, right);
            }

            return left;
        }

        private Expression ParseTerm()
        {
            var left = ParseUnary();
            while (true)
            {
                var kind = Peek().Kind;
                if (kind == TokenKind.Star)
                {
                    Consume();
                    left = new Binary(BinaryOp.Multiply, left, ParseUnary());
                }
                else if (kind == TokenKind.Slash)
                {
                    Consume();
                    left = new Binary(BinaryOp.Divide, left, ParseUnary());
                }
                else if (StartsFactor(kind))
                {
                    // Implicit multiplication binds like an explicit one: "2a" and "2(c-b)".
                    left = new Binary(BinaryOp.Multiply, left, ParseUnary());
                }
                else
                {
                    return left;
                }
            }
        }

        private Expression ParseUnary()
        {
            switch (Peek().Kind)
            {
                case TokenKind.Minus:
                    Consume();
                    return new Negate(ParseUnary());
                case TokenKind.Plus:
                    Consume();
                    return ParseUnary();
                default:
                    return ParsePower();
            }
        }

        private Expression ParsePower()
        {
            var baseExpression = ParsePrimary();
            if (Peek().Kind != TokenKind.Caret)
            {
                return baseExpression;
            }

            Consume();
            var exponent = ParseUnary();
            if (!exponent.TryEvaluateInteger(out var power))
            {
                throw new FormatException("Only integer exponents are supported.");
            }

            return new Power(baseExpression, power);
        }

        private Expression ParsePrimary()
        {
            var token = Consume();
            switch (token.Kind)
            {
                case TokenKind.Number:
                    return new Literal(Rational.FromDecimalString(token.Text));
                case TokenKind.Identifier:
                    return new Variable(token.Text);
                case TokenKind.LParen:
                    var inner = ParseExpression();
                    if (Consume().Kind != TokenKind.RParen)
                    {
                        throw new FormatException("Missing closing parenthesis.");
                    }

                    return inner;
                default:
                    throw new FormatException("Unexpected token.");
            }
        }

        private static bool StartsFactor(TokenKind kind) =>
            kind is TokenKind.Number or TokenKind.Identifier or TokenKind.LParen;
    }
}

public abstract record Expression
{
    /// <summary>Evaluates with the given variable values; returns null where the expression is undefined (division by zero).</summary>
    public abstract Rational? Evaluate(IReadOnlyDictionary<string, Rational> variables);

    public abstract IEnumerable<string> Variables();

    /// <summary>Pure constant (no variables) that evaluates to an integer — used for exponents only.</summary>
    internal bool TryEvaluateInteger(out int value)
    {
        value = 0;
        if (Variables().Any())
        {
            return false;
        }

        var result = Evaluate(new Dictionary<string, Rational>());
        if (result is not { } rational || !rational.Denominator.IsOne)
        {
            return false;
        }

        if (rational.Numerator < int.MinValue || rational.Numerator > int.MaxValue)
        {
            return false;
        }

        value = (int)rational.Numerator;
        return true;
    }
}

public sealed record Literal(Rational Value) : Expression
{
    public override Rational? Evaluate(IReadOnlyDictionary<string, Rational> variables) => Value;

    public override IEnumerable<string> Variables() => [];
}

public sealed record Variable(string Name) : Expression
{
    public override Rational? Evaluate(IReadOnlyDictionary<string, Rational> variables) =>
        variables.TryGetValue(Name, out var value)
            ? value
            : throw new FormatException($"Unknown symbol '{Name}'.");

    public override IEnumerable<string> Variables() => [Name];
}

public sealed record Negate(Expression Operand) : Expression
{
    public override Rational? Evaluate(IReadOnlyDictionary<string, Rational> variables) =>
        Operand.Evaluate(variables) is { } value ? -value : null;

    public override IEnumerable<string> Variables() => Operand.Variables();
}

public enum BinaryOp
{
    Add,
    Subtract,
    Multiply,
    Divide
}

public sealed record Binary(BinaryOp Op, Expression Left, Expression Right) : Expression
{
    public override Rational? Evaluate(IReadOnlyDictionary<string, Rational> variables)
    {
        var left = Left.Evaluate(variables);
        var right = Right.Evaluate(variables);
        if (left is null || right is null)
        {
            return null;
        }

        return Op switch
        {
            BinaryOp.Add => left.Value + right.Value,
            BinaryOp.Subtract => left.Value - right.Value,
            BinaryOp.Multiply => left.Value * right.Value,
            _ => right.Value.IsZero ? null : left.Value / right.Value
        };
    }

    public override IEnumerable<string> Variables() => Left.Variables().Concat(Right.Variables());
}

public sealed record Power(Expression Base, int Exponent) : Expression
{
    public override Rational? Evaluate(IReadOnlyDictionary<string, Rational> variables)
    {
        var value = Base.Evaluate(variables);
        if (value is null)
        {
            return null;
        }

        if (Exponent < 0 && value.Value.IsZero)
        {
            return null;
        }

        return value.Value.Pow(Exponent);
    }

    public override IEnumerable<string> Variables() => Base.Variables();
}
