using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using BrainArena.Application.Auth;
using BrainArena.Application.Matches;
using BrainArena.Application.Rooms;
using BrainArena.Application.Store;

namespace BrainArena.IntegrationTests;

/// <summary>
/// The store gate through the real API: anyone can practise a store game alone, but only a buyer can
/// open a shared server for it, and a guest session can't buy at all.
/// </summary>
public class StoreFlowTests(IntegrationTestFactory factory) : IClassFixture<IntegrationTestFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task BuyerCanHostSharedServers_OthersCannot_AndGuestsCannotBuy()
    {
        var anonymous = factory.CreateClient();
        var catalog = (await (await anonymous.GetAsync("/api/store/products")).Content.ReadFromJsonAsync<CatalogDto>(JsonOptions))!;
        Assert.Contains(catalog.Products, p => p.Key == EquationGameMode.Key && !p.Owned);

        var buyer = await RegisterAsync("storebuyer");
        var buyerClient = ClientFor(buyer.Token);
        var refused = await buyerClient.PostAsJsonAsync("/api/rooms", SharedEquationsRoom(), JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);

        var purchase = await buyerClient.PostAsync($"/api/store/products/{EquationGameMode.Key}/purchase", null);
        purchase.EnsureSuccessStatusCode();
        var result = (await purchase.Content.ReadFromJsonAsync<PurchaseResultDto>(JsonOptions))!;
        Assert.Equal("Completed", result.Status);

        var owned = await buyerClient.GetFromJsonAsync<CatalogDto>("/api/store/products", JsonOptions);
        Assert.True(owned!.Products.Single(p => p.Key == EquationGameMode.Key).Owned);

        var created = await buyerClient.PostAsJsonAsync("/api/rooms", SharedEquationsRoom(), JsonOptions);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var roomId = (await created.Content.ReadFromJsonAsync<CreateRoomResult>(JsonOptions))!.Room.Id;

        // Anyone registered can join a buyer's server, even without buying the game.
        var friend = await RegisterAsync("storefriend");
        var joined = await ClientFor(friend.Token).PostAsync($"/api/rooms/{roomId}/join", null);
        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);

        // A guest session can practise alone but can't buy or open shared servers.
        var guestCreate = await anonymous.PostAsJsonAsync("/api/rooms", SoloEquationsRoom(), JsonOptions);
        var guest = (await guestCreate.Content.ReadFromJsonAsync<CreateRoomResult>(JsonOptions))!.GuestAuth!;
        var guestClient = ClientFor(guest.Token);

        var guestBuy = await guestClient.PostAsync($"/api/store/products/{EquationGameMode.Key}/purchase", null);
        Assert.Equal(HttpStatusCode.Forbidden, guestBuy.StatusCode);

        var guestShared = await guestClient.PostAsJsonAsync("/api/rooms", SharedEquationsRoom(), JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, guestShared.StatusCode);
    }

    [Fact]
    public async Task SoloPracticeOfAStoreGame_NeedsNoPurchase()
    {
        var anonymous = factory.CreateClient();

        var response = await anonymous.PostAsJsonAsync("/api/rooms", SoloEquationsRoom(), JsonOptions);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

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
