using System.Collections.Concurrent;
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
/// Exercises a real shared Simon match: three independent players see the same server-paced
/// colour sequence, answer only after the answer window opens, and receive one common ranking.
/// </summary>
public class FullSimonMemoryMatchFlowTests(IntegrationTestFactory factory) : IClassFixture<IntegrationTestFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    // Difficulty comes from the players' Elo (RatingDifficulty): unrated players average 1200 -> Medium.
    private const int MediumPatternLength = 5;

    [Fact]
    public async Task ThreePlayers_RepeatTheSamePatternsAndFinishOneSharedMatch()
    {
        var client = factory.CreateClient();
        var host = await RegisterAsync(client, "simonhost");
        var second = await RegisterAsync(client, "simonsecond");
        var third = await RegisterAsync(client, "simonthird");

        var createResponse = await PostAsync(client, host.Token, "/api/rooms", new
        {
            name = "Simon Room",
            topic = "Math",
            maxPlayers = 3,
            minPlayersToStart = 3,
            questionCount = 5,
            secondsPerQuestion = 10,
            isPrivate = false,
            gameMode = SimonMemoryGameMode.Key,
            difficulty = "Easy" // ignored: three new players (1200 Elo) play Medium
        });
        createResponse.EnsureSuccessStatusCode();
        var roomId = (await createResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("room").GetProperty("id").GetGuid();

        await using var hostConnection = BuildHubConnection(host.Token);
        await using var secondConnection = BuildHubConnection(second.Token);
        await using var thirdConnection = BuildHubConnection(third.Token);

        var questions = new ConcurrentDictionary<int, QuestionClientPayload>();
        var sequences = new ConcurrentDictionary<Guid, List<int>>();
        var answerWindows = new ConcurrentDictionary<Guid, byte>();
        var sequenceLock = new object();
        var matchEnded = new TaskCompletionSource<MatchEndedPayload>(TaskCreationOptions.RunContinuationsAsynchronously);

        hostConnection.On<QuestionClientPayload>("QuestionStarted", question => questions[question.Index] = question);
        hostConnection.On<FlashNumberPayload>("FlashNumber", flash =>
        {
            lock (sequenceLock)
            {
                var sequence = sequences.GetOrAdd(flash.MatchQuestionId, _ => []);
                sequence.Add(flash.Value);
            }
        });
        hostConnection.On<AnswerWindowOpenedPayload>("AnswerWindowOpened", opened => answerWindows.TryAdd(opened.MatchQuestionId, 0));
        hostConnection.On<MatchEndedPayload>("MatchEnded", ended => matchEnded.TrySetResult(ended));

        await hostConnection.StartAsync();
        await secondConnection.StartAsync();
        await thirdConnection.StartAsync();
        await hostConnection.InvokeAsync("JoinRoomGroup", roomId);

        await JoinRoomAsync(client, second.Token, roomId);
        await secondConnection.InvokeAsync("JoinRoomGroup", roomId);
        await JoinRoomAsync(client, third.Token, roomId); // fills the room and starts the match
        await thirdConnection.InvokeAsync("JoinRoomGroup", roomId);

        var answered = new HashSet<int>();
        var deadline = DateTime.UtcNow.AddSeconds(90);
        while (!matchEnded.Task.IsCompleted && DateTime.UtcNow < deadline)
        {
            foreach (var (index, question) in questions)
            {
                List<int>? pattern;
                lock (sequenceLock)
                {
                    pattern = sequences.TryGetValue(question.MatchQuestionId, out var current) ? [.. current] : null;
                }

                if (!answered.Add(index) || pattern is null || pattern.Count != MediumPatternLength || !answerWindows.ContainsKey(question.MatchQuestionId))
                {
                    if (answered.Contains(index) && (pattern is null || pattern.Count != MediumPatternLength || !answerWindows.ContainsKey(question.MatchQuestionId)))
                    {
                        answered.Remove(index);
                    }
                    continue;
                }

                Assert.Equal(SimonMemoryGameMode.Key, question.Kind);
                Assert.Equal(string.Empty, question.Text); // no pattern is leaked in QuestionStarted
                Assert.Null(question.Options);

                var correct = string.Join(',', pattern);
                var wrong = string.Join(',', pattern.AsEnumerable().Reverse());
                if (wrong == correct)
                {
                    wrong = string.Join(',', pattern.Select(colour => (colour + 1) % 4));
                }

                await hostConnection.InvokeAsync("SubmitAnswer", roomId, question.MatchQuestionId, null, null, correct);
                await secondConnection.InvokeAsync("SubmitAnswer", roomId, question.MatchQuestionId, null, null, wrong);
                await thirdConnection.InvokeAsync("SubmitAnswer", roomId, question.MatchQuestionId, null, null, correct);
            }

            await Task.Delay(100);
        }

        Assert.True(matchEnded.Task.IsCompletedSuccessfully, "The Simon match did not finish within the expected time.");
        var ended = await matchEnded.Task;
        Assert.Equal(3, ended.Ranking.Count);
        Assert.Equal(5, ended.Review.Count);
        Assert.All(ended.Review, review =>
        {
            Assert.Equal(SimonMemoryGameMode.Key, review.Kind);
            Assert.Null(review.Options);
            Assert.NotNull(review.CorrectTextAnswer);
        });
        Assert.True(ended.Ranking.Single(entry => entry.UserId == host.UserId).Score > 0);
        Assert.Equal(0, ended.Ranking.Single(entry => entry.UserId == second.UserId).Score);
        Assert.True(ended.Ranking.Single(entry => entry.UserId == third.UserId).Score > 0);

        var resultsResponse = await GetAsync(client, host.Token, $"/api/rooms/{roomId}/results");
        resultsResponse.EnsureSuccessStatusCode();
        var results = (await resultsResponse.Content.ReadFromJsonAsync<MatchResultsDto>(JsonOptions))!;
        Assert.Equal(5, results.Review.Count);
        Assert.All(results.Review, review => Assert.Equal(SimonMemoryGameMode.Key, review.Kind));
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
        var email = $"{namePrefix}-{Guid.NewGuid():N}@example.com";
        var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, "P@ssw0rd123", namePrefix));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions))!;
    }

    private static async Task JoinRoomAsync(HttpClient client, string token, Guid roomId)
    {
        var response = await PostAsync(client, token, $"/api/rooms/{roomId}/join");
        response.EnsureSuccessStatusCode();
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
