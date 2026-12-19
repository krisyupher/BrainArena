using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using BrainArena.Application.Matches;
using BrainArena.Application.Rooms;
using BrainArena.Infrastructure.Data;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainArena.IntegrationTests;

/// <summary>
/// A solo equations match end to end: the question text carries no solution, the reference answer only
/// appears in the reveal, and a correct answer typed in a different algebraic form is accepted.
/// </summary>
public class EquationsSolitaryMatchFlowTests(IntegrationTestFactory factory) : IClassFixture<IntegrationTestFactory>
{
    private const int QuestionCount = 5;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task EquationsMatch_HidesTheSolutionUntilReveal_AndAcceptsEquivalentForms()
    {
        var client = factory.CreateClient();
        var createResponse = await client.PostAsJsonAsync("/api/rooms", new
        {
            name = "Ecuaciones Practica",
            topic = "Math",
            maxPlayers = 1,
            minPlayersToStart = 1,
            questionCount = QuestionCount,
            secondsPerQuestion = 10,
            isPrivate = false,
            gameMode = EquationGameMode.Key,
            kind = "Solitary",
            difficulty = "Hard"
        }, JsonOptions);
        createResponse.EnsureSuccessStatusCode();
        var created = (await createResponse.Content.ReadFromJsonAsync<CreateRoomResult>(JsonOptions))!;
        var roomId = created.Room.Id;

        var started = new ConcurrentQueue<QuestionClientPayload>();
        var revealed = new ConcurrentDictionary<Guid, string?>();
        var matchEnded = new TaskCompletionSource<MatchEndedPayload>();

        await using var conn = BuildHubConnection(created.GuestAuth!.Token);
        conn.On<QuestionClientPayload>("QuestionStarted", q => started.Enqueue(q));
        conn.On<QuestionRevealPayload>("QuestionRevealed", r => revealed[r.MatchQuestionId] = r.CorrectTextAnswer);
        conn.On<MatchEndedPayload>("MatchEnded", m => matchEnded.TrySetResult(m));
        await conn.StartAsync();
        await conn.InvokeAsync("JoinRoomGroup", roomId);

        var answered = 0;
        var deadline = DateTime.UtcNow.AddSeconds(90);
        while (!matchEnded.Task.IsCompleted && DateTime.UtcNow < deadline)
        {
            while (started.TryDequeue(out var question))
            {
                var reference = await ReferenceSolutionAsync(question.MatchQuestionId);

                // The solution must not be visible to players while the question is open.
                Assert.DoesNotContain(reference, question.Text);

                // Type the same answer in a different algebraic form ("x = ..." with reordered terms).
                var typed = answered % 2 == 0 ? $"x = {reference}" : $"({reference})*1";
                await conn.InvokeAsync("SubmitAnswer", roomId, question.MatchQuestionId, null, null, typed);
                answered++;
            }

            await Task.Delay(50);
        }

        Assert.True(matchEnded.Task.IsCompletedSuccessfully, "The equations match did not finish within the expected time.");
        var ended = await matchEnded.Task;

        var review = ended.Review.OrderBy(r => r.Index).ToList();
        Assert.Equal(QuestionCount, review.Count);
        Assert.All(review, entry => Assert.False(string.IsNullOrWhiteSpace(entry.CorrectTextAnswer)));
        var onlyEntry = Assert.Single(ended.Ranking);
        Assert.True(onlyEntry.Score > 0);
    }

    private async Task<string> ReferenceSolutionAsync(Guid matchQuestionId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BrainArenaDbContext>();
        var matchQuestion = await db.MatchQuestions.Include(mq => mq.Question)
            .SingleAsync(mq => mq.Id == matchQuestionId);
        return matchQuestion.Question!.CorrectTextAnswer!;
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
}
