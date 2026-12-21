using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using BrainArena.Application.Auth;
using BrainArena.Application.Rooms;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;
using BrainArena.Infrastructure.Data;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainArena.IntegrationTests;

/// <summary>
/// A room left "in progress" with nothing running it (the server restarted mid-match) must not trap anyone on
/// a frozen countdown: joining it says the match is unavailable, and startup closes such rooms.
/// </summary>
public class AbandonedMatchTests(IntegrationTestFactory factory) : IClassFixture<IntegrationTestFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task JoiningARoomWithNoRunningMatch_SaysSo_AndStartupClosesIt()
    {
        var host = await RegisterAsync("abandonhost");
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", host.Token);
        var created = await client.PostAsJsonAsync("/api/rooms", new
        {
            name = "Partida cortada",
            topic = "Math",
            maxPlayers = 2,
            minPlayersToStart = 2,
            questionCount = 5,
            secondsPerQuestion = 10,
            isPrivate = false
        }, JsonOptions);
        created.EnsureSuccessStatusCode();
        var roomId = (await created.Content.ReadFromJsonAsync<CreateRoomResult>(JsonOptions))!.Room.Id;

        // What a restart leaves behind: the row says "in progress", but no match is running in memory.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BrainArenaDbContext>();
            var room = await db.Rooms.SingleAsync(r => r.Id == roomId);
            room.Status = RoomStatus.InProgress;
            db.Matches.Add(new Match
            {
                Id = Guid.NewGuid(),
                RoomId = roomId,
                Status = MatchStatus.InProgress,
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-2),
                StartedAt = DateTimeOffset.UtcNow.AddMinutes(-2)
            });
            await db.SaveChangesAsync();
        }

        var unavailable = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var connection = BuildHubConnection(host.Token);
        connection.On("MatchUnavailable", () => unavailable.TrySetResult());
        await connection.StartAsync();
        await connection.InvokeAsync("JoinRoomGroup", roomId);

        await unavailable.Task.WaitAsync(TimeSpan.FromSeconds(10));

        await AbandonedMatches.CloseAllAsync(factory.Services);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BrainArenaDbContext>();
            Assert.Equal(RoomStatus.Finished, (await db.Rooms.SingleAsync(r => r.Id == roomId)).Status);
            var match = await db.Matches.SingleAsync(m => m.RoomId == roomId);
            Assert.Equal(MatchStatus.Finished, match.Status);
            Assert.NotNull(match.EndedAt);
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

    private async Task<AuthResponse> RegisterAsync(string namePrefix)
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/register", new RegisterRequest(
            Email: $"{namePrefix}-{Guid.NewGuid():N}@example.com",
            Password: "P@ssw0rd123",
            DisplayName: namePrefix));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions))!;
    }
}
