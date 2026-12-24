using BrainArena.Application.Abstractions;

namespace BrainArena.Application.Store;

/// <summary>
/// Every game is playable for free for a while each day; buying it removes the limit. Bound from the
/// "FreePlay" configuration section.
/// </summary>
public class FreePlayOptions
{
    public const string SectionName = "FreePlay";

    /// <summary>
    /// The store charges for nothing: every game is unlimited, every style is available and purchases are refused.
    /// Set to false to bring back prices and the daily limit.
    /// </summary>
    public bool EverythingFree { get; set; }

    /// <summary>Free minutes per game per day for someone who hasn't bought that game.</summary>
    public int DailyMinutes { get; set; } = 20;

    /// <summary>Where the day starts, as a fixed offset from UTC. -5 is Colombia (no daylight saving).</summary>
    public int UtcOffsetHours { get; set; } = -5;
}

/// <summary>How much of today's free time a user's hosted matches have used. Pure, so it is unit-tested directly.</summary>
public static class FreePlayUsage
{
    /// <summary>
    /// Countdown, reveal and flash phases on top of each answer window. Only used to bound a match that never
    /// recorded an end (a restart mid-match), so it can't keep eating someone's free time.
    /// </summary>
    private const int OverheadPerQuestionSeconds = 30;

    public static DateTimeOffset DayStartUtc(DateTimeOffset now, FreePlayOptions options)
    {
        var offset = TimeSpan.FromHours(options.UtcOffsetHours);
        var local = now.ToOffset(offset);
        return new DateTimeOffset(local.Date, offset).ToUniversalTime();
    }

    /// <summary>The part of a match that falls inside today, in whole seconds rounded up.</summary>
    public static int SecondsToday(HostedMatchTime match, DateTimeOffset dayStart, DateTimeOffset now)
    {
        var longest = TimeSpan.FromSeconds(match.QuestionCount * (match.SecondsPerQuestion + OverheadPerQuestionSeconds) + OverheadPerQuestionSeconds);
        var end = match.EndedAt ?? now;
        if (end > match.StartedAt + longest) end = match.StartedAt + longest;
        if (end > now) end = now;

        var start = match.StartedAt < dayStart ? dayStart : match.StartedAt;
        return end > start ? (int)Math.Ceiling((end - start).TotalSeconds) : 0;
    }

    /// <summary>Seconds used today per game mode.</summary>
    public static Dictionary<string, int> SecondsTodayByMode(IEnumerable<HostedMatchTime> matches, DateTimeOffset dayStart, DateTimeOffset now) =>
        matches
            .GroupBy(m => m.GameMode)
            .ToDictionary(g => g.Key, g => g.Sum(m => SecondsToday(m, dayStart, now)));
}
