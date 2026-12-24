using BrainArena.Application.Tournaments;

namespace BrainArena.Application.Tests.Tournaments;

public class RoundRoomNameTests
{
    [Theory]
    [InlineData("Mini Cup", 1, 2, "Mini Cup — Round 1 — Room 2")]
    [InlineData("Torneo: Opción múltiple · Matemáticas", 1, 1, "Torneo: Opción múlti… — Round 1 — Room 1")]
    [InlineData("Torneo: Opción múltiple · Matemáticas", 10, 12, "Torneo: Opción múl… — Round 10 — Room 12")]
    public void FitsInARoomNameAndKeepsTheNumbers(string tournament, int round, int room, string expected)
    {
        var name = TournamentService.RoundRoomName(tournament, round, room);

        Assert.Equal(expected, name);
        Assert.True(name.Length <= 40);
    }
}
