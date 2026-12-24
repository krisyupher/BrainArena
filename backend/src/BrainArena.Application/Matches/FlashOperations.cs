namespace BrainArena.Application.Matches;

/// <summary>One flashed item: a number and what to do with it. The first item of a round has no operation.</summary>
public readonly record struct FlashStep(char? Operation, int Value)
{
    public const char Plus = '+';
    public const char Minus = '−';
    public const char Times = '×';
    public const char DividedBy = '÷';

    public int ApplyTo(int total) => Operation switch
    {
        null => Value,
        Plus => total + Value,
        Minus => total - Value,
        Times => total * Value,
        DividedBy => total / Value,
        _ => throw new InvalidOperationException($"Unknown operation '{Operation}'.")
    };

    public override string ToString() => $"{Operation}{Value}";
}

/// <summary>
/// The rounds of flash arithmetic when it rises through the operations: one-digit sums, round tens, two digits,
/// subtractions, multiplications, divisions and finally hundreds. Operations are done in the order they appear,
/// on the running total, which always stays a whole number of at least 1.
/// </summary>
public static class FlashOperations
{
    /// <summary>
    /// What a level asks for. Min to Max are the numbers added and subtracted, in multiples of Unit. A level that
    /// brings something new shows fewer numbers, for longer, than the one before it.
    /// </summary>
    private sealed record Level(
        int Count, int Min, int Max, int VisibleMs, int Unit = 1, bool Subtracts = false, int Multiplications = 0, int Divisions = 0);

    private static readonly Level[] Levels =
    [
        new(3, 1, 9, 1000),
        new(4, 1, 9, 950),
        new(3, 10, 90, 1000, Unit: 10),
        new(4, 10, 90, 950, Unit: 10),
        new(3, 10, 99, 1150),
        new(4, 10, 99, 1100),
        new(4, 1, 20, 1150, Subtracts: true),
        new(4, 10, 99, 1200, Subtracts: true),
        new(5, 10, 99, 1150, Subtracts: true),
        new(3, 1, 9, 1300, Multiplications: 1),
        new(4, 1, 20, 1300, Subtracts: true, Multiplications: 1),
        new(4, 10, 50, 1300, Subtracts: true, Multiplications: 1),
        new(3, 1, 20, 1450, Divisions: 1),
        new(4, 1, 20, 1400, Subtracts: true, Divisions: 1),
        new(5, 1, 20, 1400, Subtracts: true, Multiplications: 1, Divisions: 1),
        new(5, 10, 50, 1400, Subtracts: true, Multiplications: 1, Divisions: 1),
        new(5, 10, 99, 1400, Subtracts: true, Multiplications: 1, Divisions: 1),
        new(4, 100, 999, 1500, Subtracts: true),
        new(5, 100, 999, 1500, Subtracts: true, Divisions: 1),
        new(6, 100, 999, 1500, Subtracts: true, Multiplications: 1, Divisions: 1)
    ];

    public static int MaxLevel => Levels.Length;

    public static TimeSpan VisibleFor(int level) => TimeSpan.FromMilliseconds(At(level).VisibleMs);

    public static IReadOnlyList<FlashStep> Generate(int level, Random random)
    {
        // Some draws have no valid continuation (nothing divides a prime total): draw the round again.
        while (true)
        {
            if (TryGenerate(At(level), random) is { } steps) return steps;
        }
    }

    private static Level At(int level) => Levels[Math.Clamp(level, 1, MaxLevel) - 1];

    private static List<FlashStep>? TryGenerate(Level level, Random random)
    {
        var operations = new char[level.Count - 1];
        Array.Fill(operations, FlashStep.Plus);
        var next = 0;
        for (var i = 0; i < level.Multiplications; i++) operations[next++] = FlashStep.Times;
        for (var i = 0; i < level.Divisions; i++) operations[next++] = FlashStep.DividedBy;
        // At least one subtraction, and any other plain operation is a coin toss.
        if (level.Subtracts) operations[next++] = FlashStep.Minus;
        for (; level.Subtracts && next < operations.Length; next++)
        {
            if (random.Next(2) == 0) operations[next] = FlashStep.Minus;
        }
        random.Shuffle(operations);

        int Number() => level.Unit * random.Next(level.Min / level.Unit, level.Max / level.Unit + 1);

        var steps = new List<FlashStep>(level.Count) { new(null, Number()) };
        var total = steps[0].Value;
        foreach (var operation in operations)
        {
            int value;
            switch (operation)
            {
                case FlashStep.Times:
                    // The bigger the running total, the smaller the factor, so it can be done in the head.
                    value = random.Next(2, total <= 12 ? 10 : total <= 50 ? 6 : 4);
                    break;
                case FlashStep.DividedBy:
                    // Exact, never down to 1, and never just undoing the multiplication before it.
                    var divisors = Enumerable.Range(2, 8)
                        .Where(d => total % d == 0 && total / d > 1 && steps[^1] != new FlashStep(FlashStep.Times, d))
                        .ToArray();
                    if (divisors.Length == 0) return null;
                    value = divisors[random.Next(divisors.Length)];
                    break;
                default:
                    value = Number();
                    if (operation == FlashStep.Minus && value >= total) return null;
                    break;
            }

            steps.Add(new FlashStep(operation, value));
            total = steps[^1].ApplyTo(total);
        }

        return steps;
    }
}
