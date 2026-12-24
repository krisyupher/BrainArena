using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using BrainArena.Application.Auth;
using BrainArena.Application.Matches;
using BrainArena.Application.Rooms;
using BrainArena.Application.Store;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;
using BrainArena.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;

namespace BrainArena.IntegrationTests;

/// <summary>The store as shipped: everything is free, for accounts and anonymous visitors alike.</summary>
public class FreeStoreTests(IntegrationTestFactory factory) : IClassFixture<IntegrationTestFactory>
{
    [Fact]
    public async Task Catalog_UnlocksEverythingWithoutPrices()
    {
        var catalog = (await factory.CreateClient().GetFromJsonAsync<CatalogDto>("/api/store/products"))!;

        Assert.Equal("Free", catalog.PaymentMode);
        Assert.Equal(12, catalog.Products.Count);
        Assert.All(catalog.Products, p => Assert.True(p is { Owned: true, PriceCop: 0, FreeSecondsLeft: null }));
    }
}

/// <summary>
/// The store gate through the real API: every game is free for a while each day, after which creating rooms
/// of it needs the purchase; anyone can still join a buyer's room, and a guest session can't buy at all.
/// </summary>
public class StoreFlowTests(StoreFlowTestFactory factory) : IClassFixture<StoreFlowTestFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task Catalog_SellsEveryGameAndTheStyles()
    {
        var catalog = (await (await factory.CreateClient().GetAsync("/api/store/products")).Content.ReadFromJsonAsync<CatalogDto>(JsonOptions))!;

        Assert.Equal(20, catalog.FreeMinutesPerDay);
        var games = catalog.Products.Where(p => p.Kind == "Game").ToList();
        foreach (var mode in new[] { MultipleChoiceGameMode.Key, CalculationGameMode.Key, FlashArithmeticGameMode.Key,
                     SimonMemoryGameMode.Key, EquationGameMode.Key, TranscriptionGameMode.Key })
        {
            var game = Assert.Single(games, g => g.Key == mode);
            Assert.False(game.Owned);
            Assert.Equal(20 * 60, game.FreeSecondsLeft);
        }

        // Styles are sold too; dark and light are free and never listed.
        var themes = catalog.Products.Where(p => p.Kind == "Theme").ToList();
        Assert.Equal(6, themes.Count);
        Assert.All(themes, t => Assert.StartsWith("theme-", t.Key));
        Assert.All(themes, t => Assert.Null(t.FreeSecondsLeft));
    }

    [Fact]
    public async Task FreeTimeRunsOut_ThenTheBuyerHostsWithoutLimit_AndOthersStillJoinFree()
    {
        var buyer = await RegisterAsync("storebuyer");
        var buyerClient = ClientFor(buyer.Token);

        // Within today's free time, any room of a game not bought can be created.
        var firstRoom = await buyerClient.PostAsJsonAsync("/api/rooms", SharedEquationsRoom(), JsonOptions);
        Assert.Equal(HttpStatusCode.Created, firstRoom.StatusCode);

        await SeedPlayedMatchAsync(buyer.UserId, EquationGameMode.Key, TimeSpan.FromMinutes(21));
        var catalog = await buyerClient.GetFromJsonAsync<CatalogDto>("/api/store/products", JsonOptions);
        Assert.Equal(0, catalog!.Products.Single(p => p.Key == EquationGameMode.Key).FreeSecondsLeft);
        Assert.Equal(20 * 60, catalog.Products.Single(p => p.Key == CalculationGameMode.Key).FreeSecondsLeft);

        Assert.Equal(HttpStatusCode.Forbidden, (await buyerClient.PostAsJsonAsync("/api/rooms", SoloEquationsRoom(), JsonOptions)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await buyerClient.PostAsJsonAsync("/api/rooms", SharedEquationsRoom(), JsonOptions)).StatusCode);

        var purchase = await buyerClient.PostAsync($"/api/store/products/{EquationGameMode.Key}/purchase", null);
        purchase.EnsureSuccessStatusCode();
        Assert.Equal("Completed", (await purchase.Content.ReadFromJsonAsync<PurchaseResultDto>(JsonOptions))!.Status);

        var owned = await buyerClient.GetFromJsonAsync<CatalogDto>("/api/store/products", JsonOptions);
        var equations = owned!.Products.Single(p => p.Key == EquationGameMode.Key);
        Assert.True(equations.Owned);
        Assert.Null(equations.FreeSecondsLeft);

        var created = await buyerClient.PostAsJsonAsync("/api/rooms", SharedEquationsRoom(), JsonOptions);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var roomId = (await created.Content.ReadFromJsonAsync<CreateRoomResult>(JsonOptions))!.Room.Id;

        // Anyone registered can join a buyer's room, even with no free time left and without buying.
        var friend = await RegisterAsync("storefriend");
        await SeedPlayedMatchAsync(friend.UserId, EquationGameMode.Key, TimeSpan.FromMinutes(30));
        var joined = await ClientFor(friend.Token).PostAsync($"/api/rooms/{roomId}/join", null);
        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
    }

    [Fact]
    public async Task Tournaments_NeedTheGameBought()
    {
        var creator = await RegisterAsync("storetourney");
        var client = ClientFor(creator.Token);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/tournaments", EquationsTournament(), JsonOptions)).StatusCode);

        (await client.PostAsync($"/api/store/products/{EquationGameMode.Key}/purchase", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/tournaments", EquationsTournament(), JsonOptions)).StatusCode);
    }

    [Fact]
    public async Task Guests_PractiseWithinTheFreeTime_ButCannotBuyOrShare()
    {
        var anonymous = factory.CreateClient();
        var guestCreate = await anonymous.PostAsJsonAsync("/api/rooms", SoloEquationsRoom(), JsonOptions);
        Assert.Equal(HttpStatusCode.Created, guestCreate.StatusCode);
        var guest = (await guestCreate.Content.ReadFromJsonAsync<CreateRoomResult>(JsonOptions))!.GuestAuth!;
        var guestClient = ClientFor(guest.Token);

        var guestBuy = await guestClient.PostAsync($"/api/store/products/{EquationGameMode.Key}/purchase", null);
        Assert.Equal(HttpStatusCode.Forbidden, guestBuy.StatusCode);

        var guestShared = await guestClient.PostAsJsonAsync("/api/rooms", SharedEquationsRoom(), JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, guestShared.StatusCode);
    }

    /// <summary>A finished solo match hosted by the user that ended a minute ago and lasted <paramref name="length"/>.</summary>
    private async Task SeedPlayedMatchAsync(Guid userId, string gameMode, TimeSpan length)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BrainArenaDbContext>();
        var end = DateTimeOffset.UtcNow.AddMinutes(-1);
        var room = new Room
        {
            Id = Guid.NewGuid(),
            Name = "Partida jugada",
            Topic = RoomTopic.Math,
            MaxPlayers = 1,
            MinPlayersToStart = 1,
            QuestionCount = 20,
            SecondsPerQuestion = 60,
            Kind = RoomKind.Solitary,
            Status = RoomStatus.Finished,
            GameMode = gameMode,
            HostUserId = userId,
            CreatedAt = end - length
        };
        db.Rooms.Add(room);
        db.Matches.Add(new Match
        {
            Id = Guid.NewGuid(),
            RoomId = room.Id,
            Status = MatchStatus.Finished,
            CreatedAt = end - length,
            StartedAt = end - length,
            EndedAt = end
        });
        await db.SaveChangesAsync();
    }

    private static object EquationsTournament() => new
    {
        name = "Copa Ecuaciones",
        topic = "Math",
        gameMode = EquationGameMode.Key,
        questionCount = 5,
        secondsPerQuestion = 10,
        tournamentSize = 4,
        roomSize = 2,
        advancesPerRoom = 1,
        minPlayersToStart = 4
    };

    private static object SoloEquationsRoom() => new
    {
        name = "Practica Ecuaciones",
        topic = "Math",
        maxPlayers = 1,
        minPlayersToStart = 1,
        questionCount = 5,
        secondsPerQuestion = 10,
        isPrivate = false,
        gameMode = EquationGameMode.Key,
        kind = "Solitary",
        difficulty = "Easy"
    };

    private static object SharedEquationsRoom() => new
    {
        name = "Servidor Ecuaciones",
        topic = "Math",
        maxPlayers = 4,
        minPlayersToStart = 2,
        questionCount = 5,
        secondsPerQuestion = 20,
        isPrivate = false,
        gameMode = EquationGameMode.Key,
        kind = "Multiplayer",
        difficulty = "Easy"
    };

    private HttpClient ClientFor(string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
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

/// <summary>
/// Runs the store as it works when it charges (it ships with everything free), and puts the free-play day's midnight about 12 hours away, so a test that seeds "21 minutes played today" never
/// straddles a day boundary whatever time it runs.
/// </summary>
public class StoreFlowTestFactory : IntegrationTestFactory
{
    protected override IReadOnlyDictionary<string, string?> ConfigOverrides => new Dictionary<string, string?>
    {
        ["FreePlay:EverythingFree"] = "false",
        ["FreePlay:UtcOffsetHours"] = NoonOffsetHours().ToString(System.Globalization.CultureInfo.InvariantCulture)
    };

    private static int NoonOffsetHours()
    {
        var offset = 12 - DateTimeOffset.UtcNow.Hour;
        return offset < -12 ? offset + 24 : offset;
    }
}
