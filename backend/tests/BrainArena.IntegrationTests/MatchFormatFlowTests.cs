using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using BrainArena.Application.Auth;
using BrainArena.Application.Matches;
using BrainArena.Application.Ratings;
using BrainArena.Application.Rooms;
using BrainArena.Domain.Enums;
using BrainArena.Infrastructure.Data;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainArena.IntegrationTests;

public class MatchFormatTestFactory : IntegrationTestFactory
{
    protected override IReadOnlyDictionary<string, string?> ConfigOverrides =>
        new Dictionary<string, string?> { ["MultiplayerRooms:DefaultFormat"] = "LeadBy3" };
}

/// <summary>Matches that end by points instead of after a set number of questions, over the real API and hub.</summary>
public class MatchFormatFlowTests(MatchFormatTestFactory factory) : IClassFixture<MatchFormatTestFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>Who answers right on each question: 'h' host, 'g' guest, 'b' both (host first), 'n' nobody.</summary>
    [Theory]
    [InlineData(CalculationGameMode.Key, null, "hhh", 3, 0)] // the default, lead by 3: over after three questions
    [InlineData(CalculationGameMode.Key, MatchFormat.LeadBy2, "hgnhh", 3, 1)] // one each, so 2-1 isn't enough
    [InlineData(CalculationGameMode.Key, MatchFormat.BestOf5, "bghgb", 3, 2)] // both right: the point is for the fastest
    [InlineData(MultipleChoiceGameMode.Key, MatchFormat.SuddenDeath, "bnbh", 1, 0)] // goes on until exactly one is right
    public async Task MatchEndsAsSoonAsItIsDecided(string gameMode, MatchFormat? format, string script, int hostScore, int guestScore)
    {
        var client = factory.CreateClient();
        var host = await RegisterAsync(client, "formathost");
        var guest = await RegisterAsync(client, "formatguest");
        var bankBefore = await CountBankAsync();

        var create = await PostAsync(client, host.Token, "/api/rooms",
            new CreateRoomRequest("Format Room", RoomTopic.Math, 2, 2, 10, 20, false, gameMode, Format: format));
        create.EnsureSuccessStatusCode();
        var room = (await create.Content.ReadFromJsonAsync<CreateRoomResult>(JsonOptions))!.Room;
        Assert.Equal(format ?? MatchFormat.LeadBy3, room.Format);

        await using var hostConn = BuildHubConnection(host.Token);
        await using var guestConn = BuildHubConnection(guest.Token);
        var questions = new BlockingCollection<QuestionClientPayload>();
        var reveals = new ConcurrentQueue<QuestionRevealPayload>();
        var ended = new TaskCompletionSource<MatchEndedPayload>(TaskCreationOptions.RunContinuationsAsynchronously);
        hostConn.On<QuestionClientPayload>("QuestionStarted", questions.Add);
        hostConn.On<QuestionRevealPayload>("QuestionRevealed", reveals.Enqueue);
        hostConn.On<MatchEndedPayload>("MatchEnded", ended.SetResult);
        await hostConn.StartAsync();
        await guestConn.StartAsync();
        await hostConn.InvokeAsync("JoinRoomGroup", room.Id);
        (await PostAsync(client, guest.Token, $"/api/rooms/{room.Id}/join", new { })).EnsureSuccessStatusCode();
        await guestConn.InvokeAsync("JoinRoomGroup", room.Id);

        foreach (var turn in script)
        {
            Assert.True(questions.TryTake(out var question, TimeSpan.FromSeconds(15)), "The match ended too early.");
            await AnswerAsync(hostConn, room.Id, question!, turn is 'h' or 'b');
            await AnswerAsync(guestConn, room.Id, question!, turn is 'g' or 'b');
        }

        var result = await ended.Task.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Empty(questions);
        Assert.Equal((host.UserId, hostScore), (result.Ranking[0].UserId, result.Ranking[0].Score));
        Assert.Equal((guest.UserId, guestScore), (result.Ranking[1].UserId, result.Ranking[1].Score));
        Assert.True(result.Ranking[0].RatingAfter > result.Ranking[1].RatingAfter);
        Assert.Equal(script.Length, result.Review.Count); // only the questions that were asked

        Guid? Winner(char turn) => turn switch
        {
            'h' => host.UserId,
            'g' => guest.UserId,
            'b' when format != MatchFormat.SuddenDeath => host.UserId,
            _ => null
        };
        Assert.Equal(script.Select(Winner), reveals.Select(r => r.PointWinnerId));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", guest.Token);
        var saved = (await client.GetFromJsonAsync<MatchResultsDto>($"/api/rooms/{room.Id}/results", JsonOptions))!;
        Assert.Equal(room.Format, saved.Format);
        Assert.Equal(script.Length, saved.Review.Count);
        Assert.Equal([hostScore, guestScore], saved.Ranking.Select(r => r.Score));
        Assert.Equal(bankBefore, await CountBankAsync()); // questions from the bank are reused, never copied
    }

    [Fact]
    public async Task SettingsAndQuickMatchUseTheDefaultFormat()
    {
        var client = factory.CreateClient();
        var settings = await client.GetFromJsonAsync<RoomSettingsDto>("/api/rooms/settings", JsonOptions);
        Assert.Equal(new RoomSettingsDto(2, MatchFormat.LeadBy3), settings);

        var player = await RegisterAsync(client, "quick");
        var response = await PostAsync(client, player.Token, "/api/ratings/quick-match", new { gameMode = SimonMemoryGameMode.Key, topic = "Math", name = "Clasificatoria" });
        response.EnsureSuccessStatusCode();
        var match = (await response.Content.ReadFromJsonAsync<QuickMatchResultDto>(JsonOptions))!;
        var room = await client.GetFromJsonAsync<RoomDetailDto>($"/api/rooms/{match.RoomId}", JsonOptions);
        Assert.Equal(MatchFormat.LeadBy3, room!.Format);
    }

    private async Task AnswerAsync(HubConnection connection, Guid roomId, QuestionClientPayload question, bool right)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BrainArenaDbContext>();
        var stored = await db.MatchQuestions.Where(m => m.Id == question.MatchQuestionId).Select(m => m.Question!).SingleAsync();
        var wrong = right ? 0 : 1;
        await connection.InvokeAsync("SubmitAnswer", roomId, question.MatchQuestionId,
            stored.CorrectOptionIndex is { } option ? (option + wrong) % stored.Options!.Length : (int?)null,
            stored.CorrectNumericAnswer + wrong, null);
    }

    private async Task<int> CountBankAsync()
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<BrainArenaDbContext>()
            .Questions.CountAsync(q => q.Type == QuestionType.MultipleChoice);
    }

    private HubConnection BuildHubConnection(string token) =>
        new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, "hubs/room"), options =>
            {
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
                options.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .Build();

    private static async Task<AuthResponse> RegisterAsync(HttpClient client, string namePrefix)
    {
        var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest($"{namePrefix}-{Guid.NewGuid():N}@example.com", "P@ssw0rd123", namePrefix));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions))!;
    }

    private static Task<HttpResponseMessage> PostAsync<TBody>(HttpClient client, string token, string url, TBody body)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.PostAsJsonAsync(url, body, JsonOptions);
    }
}
