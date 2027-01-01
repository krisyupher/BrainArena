using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using BrainArena.Application.Auth;
using BrainArena.Application.Matches;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace BrainArena.IntegrationTests;

/// <summary>
/// A question closes as soon as every connected player has answered, instead of running its full
/// answer window; a player who leaves stops holding it open. The match is also rated (Elo).
/// </summary>
public class EarlyCloseMatchFlowTests(IntegrationTestFactory factory) : IClassFixture<IntegrationTestFactory>
{
    private const int SecondsPerQuestion = 30;
    private const int QuestionCount = 5; // RoomValidation's minimum

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task QuestionClosesOnceEveryConnectedPlayerHasAnswered()
    {
        var client = factory.CreateClient();
        var host = await RegisterAsync(client, "earlyhost");
        var guest = await RegisterAsync(client, "earlyguest");

        var create = await PostAsync(client, host.Token, "/api/rooms", new
        {
            name = "Early Close Room",
            topic = "Math",
            maxPlayers = 2,
            minPlayersToStart = 2,
            questionCount = QuestionCount,
            secondsPerQuestion = SecondsPerQuestion,
            isPrivate = false
        });
        create.EnsureSuccessStatusCode();
        var roomId = (await create.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("room").GetProperty("id").GetGuid();

        await using var hostConn = BuildHubConnection(host.Token);
        await using var guestConn = BuildHubConnection(guest.Token);

        var started = new Dictionary<int, (QuestionClientPayload Payload, Stopwatch Clock)>();
        var revealed = new Dictionary<int, TimeSpan>();
        var matchEnded = new TaskCompletionSource<MatchEndedPayload>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new object();

        hostConn.On<QuestionClientPayload>("QuestionStarted", q =>
        {
            lock (gate) started[q.Index] = (q, Stopwatch.StartNew());
        });
        hostConn.On<QuestionRevealPayload>("QuestionRevealed", r =>
        {
            lock (gate) revealed[r.Index] = started[r.Index].Clock.Elapsed;
        });
        hostConn.On<MatchEndedPayload>("MatchEnded", m => matchEnded.TrySetResult(m));

        // The guest fills the room before opening the match, so the host first sees them as absent.
        var guestConnection = new List<bool>();
        hostConn.On<PlayerConnectionPayload>("PlayerConnectionChanged", c =>
        {
            Assert.Equal(guest.UserId, c.UserId);
            lock (gate) guestConnection.Add(c.IsConnected);
        });

        await hostConn.StartAsync();
        await guestConn.StartAsync();
        await hostConn.InvokeAsync("JoinRoomGroup", roomId);
        await JoinRoomAsync(client, guest.Token, roomId); // fills 2/2 -> auto-start
        await guestConn.InvokeAsync("JoinRoomGroup", roomId);

        await WaitUntilAsync(() => { lock (gate) return guestConnection is [true]; }, TimeSpan.FromSeconds(3));

        // A second tab of the same account closes while the original is still playing.
        await using var duplicate = BuildHubConnection(guest.Token);
        await duplicate.StartAsync();
        await duplicate.InvokeAsync("JoinRoomGroup", roomId);
        await duplicate.StopAsync();

        // Question 1: both answer, so it must close long before its 30 s window.
        var first = await WaitForQuestionAsync(started, gate, 0);
        await hostConn.InvokeAsync("SubmitAnswer", roomId, first.MatchQuestionId, 0, null, null);
        var snapshot = new TaskCompletionSource<MatchResyncPayload>(TaskCreationOptions.RunContinuationsAsynchronously);
        hostConn.On<MatchResyncPayload>("MatchResync", m => snapshot.TrySetResult(m));
        await hostConn.InvokeAsync("JoinRoomGroup", roomId);
        var sync = await snapshot.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal("Question", sync.Phase);
        Assert.True(sync.Scoreboard.Single(p => p.UserId == guest.UserId).IsConnected);
        await guestConn.InvokeAsync("SubmitAnswer", roomId, first.MatchQuestionId, 1, null, null);
        await WaitUntilAsync(() => { lock (gate) return revealed.ContainsKey(0); }, TimeSpan.FromSeconds(10));

        // Then the guest leaves; the host's answer alone is enough to close each remaining question.
        await guestConn.StopAsync();
        // Exactly one change each way: the duplicate tab closing above announced nothing.
        await WaitUntilAsync(() => { lock (gate) return guestConnection is [true, false]; }, TimeSpan.FromSeconds(3));
        for (var i = 1; i < QuestionCount; i++)
        {
            var next = await WaitForQuestionAsync(started, gate, i);
            await hostConn.InvokeAsync("SubmitAnswer", roomId, next.MatchQuestionId, 0, null, null);
        }

        // Without the early close this match would take 5 × 30 s of answer windows alone.
        var ended = await matchEnded.Task.WaitAsync(TimeSpan.FromSeconds(30));
        lock (gate)
        {
            Assert.Equal(QuestionCount, revealed.Count);
            Assert.All(revealed.Values, elapsed => Assert.True(elapsed < TimeSpan.FromSeconds(SecondsPerQuestion / 2), $"revealed after {elapsed}"));
        }

        // Two registered players in a Multiplayer room: the match is rated.
        Assert.All(ended.Ranking, r =>
        {
            Assert.Equal(1200, r.RatingBefore);
            Assert.NotNull(r.RatingAfter);
        });
    }

    private static async Task<QuestionClientPayload> WaitForQuestionAsync(
        Dictionary<int, (QuestionClientPayload Payload, Stopwatch Clock)> started, object gate, int index)
    {
        QuestionClientPayload? found = null;
        await WaitUntilAsync(() =>
        {
            lock (gate)
            {
                if (started.TryGetValue(index, out var s)) found = s.Payload;
                return found is not null;
            }
        }, TimeSpan.FromSeconds(20));
        return found!;
    }

    private static async Task WaitUntilAsync(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for the match to progress.");
            await Task.Delay(100);
        }
    }

    private HubConnection BuildHubConnection(string token)
    {
        var uri = new Uri(factory.Server.BaseAddress, "hubs/room");
        return new HubConnectionBuilder()
            .WithUrl(uri, options =>
            {
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
                options.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .Build();
    }

    private static async Task<AuthResponse> RegisterAsync(HttpClient client, string namePrefix)
    {
        var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(
            Email: $"{namePrefix}-{Guid.NewGuid():N}@example.com",
            Password: "P@ssw0rd123",
            DisplayName: namePrefix));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions))!;
    }

    private static async Task JoinRoomAsync(HttpClient client, string token, Guid roomId)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        (await client.PostAsync($"/api/rooms/{roomId}/join", null)).EnsureSuccessStatusCode();
    }

    private static Task<HttpResponseMessage> PostAsync<TBody>(HttpClient client, string token, string url, TBody body)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.PostAsJsonAsync(url, body, JsonOptions);
    }
}
