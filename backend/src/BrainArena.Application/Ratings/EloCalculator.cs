namespace BrainArena.Application.Ratings;

public record EloParticipant(Guid UserId, int Rating, int GamesPlayed, int Score);

/// <summary>
/// Chess-style Elo, extended to matches of more than two players by scoring every pair: against each
/// opponent a player "wins" (1), "draws" (0.5, equal score) or "loses" (0), and the expected result
/// against that opponent comes from the rating gap. So beating a stronger player is worth more than
/// beating a weaker one, and losing to a weaker one costs more.
///
/// Points get harder to earn over time through the K-factor (FIDE's tiers): 40 while a player is
/// new (fewer than 30 rated games, so their rating finds its level fast), 20 afterwards, and 10 from
/// 2400 up. Each player uses their own K, so a match isn't necessarily zero-sum (same as FIDE).
/// </summary>
public static class EloCalculator
{
    public const int StartingRating = 1200;
    public const int MinimumRating = 100;
    public const int ProvisionalGames = 30;
    public const int MasterRating = 2400;

    public static int KFactor(int rating, int gamesPlayed) =>
        gamesPlayed < ProvisionalGames ? 40 : rating >= MasterRating ? 10 : 20;

    /// <summary>Expected score (0..1) of a player rated <paramref name="rating"/> against <paramref name="opponent"/>.</summary>
    public static double Expected(int rating, int opponent) =>
        1.0 / (1.0 + Math.Pow(10, (opponent - rating) / 400.0));

    /// <returns>Each participant's new rating.</returns>
    public static IReadOnlyDictionary<Guid, int> Calculate(IReadOnlyList<EloParticipant> participants)
    {
        if (participants.Count < 2)
        {
            return participants.ToDictionary(p => p.UserId, p => p.Rating);
        }

        var result = new Dictionary<Guid, int>();
        foreach (var player in participants)
        {
            var surplus = 0.0;
            foreach (var opponent in participants)
            {
                if (opponent.UserId == player.UserId) continue;
                var actual = player.Score > opponent.Score ? 1.0 : player.Score == opponent.Score ? 0.5 : 0.0;
                surplus += actual - Expected(player.Rating, opponent.Rating);
            }

            // Averaged over opponents so a 6-player match moves ratings about as much as a duel.
            var delta = KFactor(player.Rating, player.GamesPlayed) * surplus / (participants.Count - 1);
            result[player.UserId] = Math.Max(MinimumRating, (int)Math.Round(player.Rating + delta, MidpointRounding.AwayFromZero));
        }

        return result;
    }
}
