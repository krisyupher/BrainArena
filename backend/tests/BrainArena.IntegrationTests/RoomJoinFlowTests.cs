using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using BrainArena.Application.Auth;
using BrainArena.Application.Rooms;
using BrainArena.Domain.Enums;

namespace BrainArena.IntegrationTests;

/// <summary>
/// Simulates three players registering, one creating a room and the other two joining it —
/// the Phase 1 slice of the brief's "3 players join a room and finish a match" scenario.
/// The match-play/finish portion is added once Phase 2 (match flow) exists.
/// </summary>
public class RoomJoinFlowTests(IntegrationTestFactory factory) : IClassFixture<IntegrationTestFactory>
{
    // Must mirror the server's JsonStringEnumConverter (configured in Program.cs) — the
    // System.Net.Http.Json extension methods don't pick up ASP.NET Core's MVC JSON options.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task TwoPlayers_CanRegisterCreateAndFillARoom()
    {
        var client = factory.CreateClient();

        var host = await RegisterAsync(client, "host");
        var second = await RegisterAsync(client, "second");

        var createResponse = await PostAsync(client, host.Token, "/api/rooms", new CreateRoomRequest(
            Name: "Trivia Night",
            Topic: RoomTopic.Geography,
            MaxPlayers: 2,
            MinPlayersToStart: 2,
            QuestionCount: 10,
            SecondsPerQuestion: 20,
            IsPrivate: false));

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var room = (await createResponse.Content.ReadFromJsonAsync<CreateRoomResult>(JsonOptions))!.Room;
        Assert.Single(room.Players);

        Assert.Equal(RoomStatus.Waiting, room.Status);
        Assert.Equal(2, room.MaxPlayers);

        var finalRoom = await JoinAsync(client, second.Token, room.Id); // the opponent arrives: it starts by itself

        Assert.Equal(2, finalRoom.Players.Count);
        Assert.Equal(RoomStatus.InProgress, finalRoom.Status);
        Assert.Contains(finalRoom.Players, p => p.UserId == host.UserId);
        Assert.Contains(finalRoom.Players, p => p.UserId == second.UserId);

        var lobbyResponse = await GetAsync(client, host.Token, "/api/rooms");
        var openRooms = (await lobbyResponse.Content.ReadFromJsonAsync<List<RoomSummaryDto>>(JsonOptions))!;
        var listedRoom = Assert.Single(openRooms, r => r.Id == room.Id);
        Assert.Equal(2, listedRoom.PlayerCount);
        Assert.Equal(finalRoom.Status, listedRoom.Status);
    }

    [Fact]
    public async Task JoinRoomAsync_RejectsAThirdPlayer_EvenIfTheClientAskedForABiggerRoom()
    {
        var client = factory.CreateClient();

        var host = await RegisterAsync(client, "fullhost");
        var second = await RegisterAsync(client, "fullsecond");
        var third = await RegisterAsync(client, "fullthird");

        var createResponse = await PostAsync(client, host.Token, "/api/rooms", new
        {
            name = "Full House",
            topic = "Chemistry",
            maxPlayers = 6, // ignored: MultiplayerRooms:FixedPlayers is 2
            minPlayersToStart = 3,
            questionCount = 5,
            secondsPerQuestion = 15,
            isPrivate = false
        });
        var room = (await createResponse.Content.ReadFromJsonAsync<CreateRoomResult>(JsonOptions))!.Room;

        Assert.Equal(2, room.MaxPlayers);
        Assert.Equal(2, room.MinPlayersToStart);
        await JoinAsync(client, second.Token, room.Id);

        var rejected = await PostAsync(client, third.Token, $"/api/rooms/{room.Id}/join");

        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
    }

    [Fact]
    public async Task PlayersJoiningAtTheSameMoment_OnlyOneGetsTheSeat()
    {
        var client = factory.CreateClient();
        var host = await RegisterAsync(client, "racehost");
        var rivals = new List<AuthResponse>();
        for (var i = 0; i < 6; i++) rivals.Add(await RegisterAsync(client, $"rival{i}"));

        var createResponse = await PostAsync(client, host.Token, "/api/rooms", new CreateRoomRequest(
            Name: "One Seat Left",
            Topic: RoomTopic.Geography,
            MaxPlayers: 2,
            MinPlayersToStart: 2,
            QuestionCount: 5,
            SecondsPerQuestion: 15,
            IsPrivate: false));
        var room = (await createResponse.Content.ReadFromJsonAsync<CreateRoomResult>(JsonOptions))!.Room;

        // One client each: PostAsync sets the token on the client's shared headers.
        var responses = await Task.WhenAll(rivals.Select(r => PostAsync(factory.CreateClient(), r.Token, $"/api/rooms/{room.Id}/join")));

        Assert.Single(responses, r => r.IsSuccessStatusCode);
        Assert.All(responses.Where(r => !r.IsSuccessStatusCode), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        var final = (await (await GetAsync(client, host.Token, $"/api/rooms/{room.Id}")).Content.ReadFromJsonAsync<RoomDetailDto>(JsonOptions))!;
        Assert.Equal(2, final.Players.Count);
    }

    private static async Task<AuthResponse> RegisterAsync(HttpClient client, string namePrefix)
    {
        var email = $"{namePrefix}-{Guid.NewGuid():N}@example.com";
        var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(
            Email: email,
            Password: "P@ssw0rd123",
            DisplayName: namePrefix));

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions))!;
    }

    private static async Task<RoomDetailDto> JoinAsync(HttpClient client, string token, Guid roomId)
    {
        var response = await PostAsync(client, token, $"/api/rooms/{roomId}/join");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<RoomDetailDto>(JsonOptions))!;
    }

    private static Task<HttpResponseMessage> PostAsync<TBody>(HttpClient client, string token, string url, TBody body)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.PostAsJsonAsync(url, body, JsonOptions);
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string token, string url)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.PostAsync(url, null);
    }

    private static Task<HttpResponseMessage> GetAsync(HttpClient client, string token, string url)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.GetAsync(url);
    }
}
