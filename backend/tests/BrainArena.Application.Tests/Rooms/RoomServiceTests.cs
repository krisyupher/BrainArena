using BrainArena.Application.Abstractions;
using BrainArena.Application.Common;
using BrainArena.Application.Matches;
using BrainArena.Application.Rooms;
using BrainArena.Application.Tests.Fakes;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Tests.Rooms;

public class RoomServiceTests
{
    private static CreateRoomRequest Request(int maxPlayers = 3, int minPlayersToStart = 2, bool isPrivate = false, RoomKind kind = RoomKind.Multiplayer, MatchFormat? format = null) => new(
        Name: "Geo Trivia",
        Topic: RoomTopic.Geography,
        MaxPlayers: maxPlayers,
        MinPlayersToStart: minPlayersToStart,
        QuestionCount: 10,
        SecondsPerQuestion: 20,
        IsPrivate: isPrivate,
        Kind: kind,
        Format: format);

    private static (RoomService Service, FakeUserRepository Users, FakeRoomRepository Rooms, FakeRoomNotifier Notifier, FakeMatchOrchestrator MatchOrchestrator) BuildService(FakeStoreRepository? store = null, int fixedPlayers = 0, MatchFormat defaultFormat = MatchFormat.LeadBy3)
    {
        store ??= new FakeStoreRepository();
        var users = new FakeUserRepository();
        var rooms = new FakeRoomRepository();
        var notifier = new FakeRoomNotifier();
        var matchOrchestrator = new FakeMatchOrchestrator();
        var gameModeRegistry = new GameModeRegistry([new MultipleChoiceGameMode(new MultipleChoiceOptions()), new CalculationGameMode(), new FlashArithmeticGameMode(new FlashArithmeticOptions()), new EquationGameMode()]);
        var service = new RoomService(
            rooms, users, notifier, matchOrchestrator, gameModeRegistry,
            new FakePasswordHasher(), new FakeJwtTokenService(), new BrainArena.Application.Store.StoreService(store, new FakePaymentGateway(), TimeProvider.System, new BrainArena.Application.Store.FreePlayOptions()),
            new MultiplayerRoomOptions { FixedPlayers = fixedPlayers, DefaultFormat = defaultFormat });
        return (service, users, rooms, notifier, matchOrchestrator);
    }

    [Theory]
    [InlineData(RoomKind.Multiplayer, null, MatchFormat.LeadBy3, MatchFormat.LeadBy3, MatchFormats.MaxQuestions)]
    [InlineData(RoomKind.Multiplayer, MatchFormat.SuddenDeath, MatchFormat.LeadBy3, MatchFormat.SuddenDeath, MatchFormats.MaxQuestions)]
    [InlineData(RoomKind.Solitary, MatchFormat.BestOf5, MatchFormat.LeadBy3, MatchFormat.FixedQuestions, 10)]
    [InlineData(RoomKind.Multiplayer, MatchFormat.BestOf5, MatchFormat.FixedQuestions, MatchFormat.FixedQuestions, 10)] // switched off
    public async Task CreateRoomAsync_PicksHowTheMatchIsWon(
        RoomKind kind, MatchFormat? asked, MatchFormat byDefault, MatchFormat expected, int expectedQuestions)
    {
        var (service, users, _, _, _) = BuildService(defaultFormat: byDefault);

        var room = (await service.CreateRoomAsync(users.Seed("Ana").Id, Request(kind: kind, format: asked))).Room;

        Assert.Equal(expected, room.Format);
        Assert.Equal(expectedQuestions, room.QuestionCount);
    }

    [Fact]
    public async Task CreateRoomAsync_AddsTheHostAsTheFirstPlayer()
    {
        var (service, users, _, notifier, _) = BuildService();
        var host = users.Seed("Host Hernandez");

        var room = (await service.CreateRoomAsync(host.Id, Request())).Room;

        var player = Assert.Single(room.Players);
        Assert.Equal(host.Id, player.UserId);
        Assert.Equal(host.Id, room.HostUserId);
        Assert.Equal(1, notifier.NotificationCount);
    }

    [Fact]
    public async Task CreateRoomAsync_PrivateRoomGetsAShareCode()
    {
        var (service, users, _, _, _) = BuildService();
        var host = users.Seed();

        var room = (await service.CreateRoomAsync(host.Id, Request(isPrivate: true))).Room;

        Assert.False(string.IsNullOrWhiteSpace(room.ShareCode));
    }

    [Fact]
    public async Task PrivateRoomRequiresAnInvitationAndRejoiningIsIdempotent()
    {
        var (service, users, _, _, _) = BuildService();
        var host = users.Seed();
        var guest = users.Seed();
        var room = (await service.CreateRoomAsync(host.Id, Request(isPrivate: true))).Room;
        var denied = await Assert.ThrowsAsync<AppException>(() => service.JoinRoomAsync(guest.Id, room.Id));
        Assert.Equal(404, denied.StatusCode);
        Assert.Single((await service.GetRoomDetailAsync(room.Id)).Players);
        var joined = await service.JoinByCodeAsync(guest.Id, $" {room.ShareCode!.ToLowerInvariant()} ");
        Assert.Equal(room.Id, joined.Id);
        Assert.Equal(2, (await service.JoinRoomAsync(guest.Id, room.Id)).Players.Count);
    }

    [Fact]
    public async Task JoinRoomAsync_AddsANewPlayerToAWaitingRoom()
    {
        var (service, users, _, _, _) = BuildService();
        var host = users.Seed();
        var joiner = users.Seed();
        var room = (await service.CreateRoomAsync(host.Id, Request())).Room;

        var updated = await service.JoinRoomAsync(joiner.Id, room.Id);

        Assert.Equal(2, updated.Players.Count);
        Assert.Contains(updated.Players, p => p.UserId == joiner.Id);
    }

    [Fact]
    public async Task JoinRoomAsync_IsIdempotentForAPlayerAlreadyInTheRoom()
    {
        var (service, users, _, _, _) = BuildService();
        var host = users.Seed();
        var room = (await service.CreateRoomAsync(host.Id, Request())).Room;

        var result = await service.JoinRoomAsync(host.Id, room.Id);

        Assert.Single(result.Players);
    }

    [Fact]
    public async Task JoinRoomAsync_ThrowsWhenTheRoomIsFull()
    {
        var (service, users, _, _, _) = BuildService();
        var host = users.Seed();
        var room = (await service.CreateRoomAsync(host.Id, Request(maxPlayers: 2))).Room;
        var secondPlayer = users.Seed();
        await service.JoinRoomAsync(secondPlayer.Id, room.Id);

        var thirdPlayer = users.Seed();
        var exception = await Assert.ThrowsAsync<AppException>(
            () => service.JoinRoomAsync(thirdPlayer.Id, room.Id));

        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public async Task GetOpenRoomsAsync_OrdersWaitingRoomsBeforeInProgressRooms()
    {
        var (service, users, roomsRepo, _, _) = BuildService();
        var host = users.Seed();
        var waitingRoom = (await service.CreateRoomAsync(host.Id, Request())).Room;
        var inProgressRoomHost = users.Seed();
        var inProgressRoom = (await service.CreateRoomAsync(inProgressRoomHost.Id, Request())).Room;
        (await roomsRepo.GetByIdAsync(inProgressRoom.Id))!.Status = RoomStatus.InProgress;

        var summaries = await service.GetOpenRoomsAsync();

        Assert.Equal(waitingRoom.Id, summaries[0].Id);
        Assert.Equal(inProgressRoom.Id, summaries[1].Id);
    }

    [Fact]
    public async Task GetRoomByShareCodeAsync_ThrowsForAnUnknownCode()
    {
        var (service, _, _, _, _) = BuildService();

        var exception = await Assert.ThrowsAsync<AppException>(
            () => service.GetRoomByShareCodeAsync("ZZZZZZ"));

        Assert.Equal(404, exception.StatusCode);
    }

    [Fact]
    public async Task LeaveRoomAsync_NonHostLeaving_RemovesThemWithoutChangingHost()
    {
        var (service, users, _, _, _) = BuildService();
        var host = users.Seed();
        var other = users.Seed();
        var room = (await service.CreateRoomAsync(host.Id, Request())).Room;
        await service.JoinRoomAsync(other.Id, room.Id);

        await service.LeaveRoomAsync(other.Id, room.Id);

        var updated = await service.GetRoomDetailAsync(room.Id);
        Assert.Single(updated.Players);
        Assert.Equal(host.Id, updated.HostUserId);
    }

    [Fact]
    public async Task LeaveRoomAsync_HostLeaving_PassesHostToTheEarliestRemainingPlayer()
    {
        var (service, users, _, _, _) = BuildService();
        var host = users.Seed();
        var second = users.Seed();
        var third = users.Seed();
        var room = (await service.CreateRoomAsync(host.Id, Request(maxPlayers: 3))).Room;
        await service.JoinRoomAsync(second.Id, room.Id);
        await service.JoinRoomAsync(third.Id, room.Id);

        await service.LeaveRoomAsync(host.Id, room.Id);

        var updated = await service.GetRoomDetailAsync(room.Id);
        Assert.Equal(2, updated.Players.Count);
        Assert.Equal(second.Id, updated.HostUserId);
    }

    [Fact]
    public async Task LeaveRoomAsync_OnceTheRoomHasStarted_DoesNothing()
    {
        var (service, users, roomsRepo, _, _) = BuildService();
        var host = users.Seed();
        var second = users.Seed();
        var room = (await service.CreateRoomAsync(host.Id, Request())).Room;
        await service.JoinRoomAsync(second.Id, room.Id);
        (await roomsRepo.GetByIdAsync(room.Id))!.Status = RoomStatus.InProgress;

        await service.LeaveRoomAsync(second.Id, room.Id);

        var updated = await service.GetRoomDetailAsync(room.Id);
        Assert.Equal(2, updated.Players.Count);
    }

    [Fact]
    public async Task CreateRoomAsync_ForASolitaryRoom_ForcesOnePlayerAndNeverPrivate()
    {
        var (service, users, _, _, _) = BuildService();
        var host = users.Seed();

        // A crafted payload trying to smuggle a many-player/private "solitary" room through.
        var room = (await service.CreateRoomAsync(
            host.Id, Request(maxPlayers: 8, minPlayersToStart: 4, isPrivate: true, kind: RoomKind.Solitary))).Room;

        Assert.Equal(1, room.MaxPlayers);
        Assert.Equal(1, room.MinPlayersToStart);
        Assert.False(room.IsPrivate);
        Assert.Null(room.ShareCode);
        Assert.Equal(RoomKind.Solitary, room.Kind);
    }

    [Fact]
    public async Task CreateRoomAsync_WithAFixedSize_IgnoresTheSizeTheClientSent()
    {
        var (service, users, _, _, _) = BuildService(fixedPlayers: 2);

        var room = (await service.CreateRoomAsync(users.Seed().Id, Request(maxPlayers: 6, minPlayersToStart: 3))).Room;
        var practice = (await service.CreateRoomAsync(users.Seed().Id, Request(kind: RoomKind.Solitary))).Room;

        Assert.Equal(2, room.MaxPlayers);
        Assert.Equal(2, room.MinPlayersToStart);
        Assert.Equal(1, practice.MaxPlayers);
    }

    [Fact]
    public async Task CreateRoomAsync_WithoutAFixedSize_LetsTheHostChoose()
    {
        var (service, users, _, _, _) = BuildService(fixedPlayers: 0);

        var room = (await service.CreateRoomAsync(users.Seed().Id, Request(maxPlayers: 6, minPlayersToStart: 3))).Room;

        Assert.Equal(6, room.MaxPlayers);
        Assert.Equal(3, room.MinPlayersToStart);
    }

    [Fact]
    public async Task CreateRoomAsync_ForASolitaryRoom_AttemptsAutoStart()
    {
        var (service, users, _, _, matchOrchestrator) = BuildService();
        var host = users.Seed();

        var room = (await service.CreateRoomAsync(host.Id, Request(kind: RoomKind.Solitary))).Room;

        Assert.Equal(1, matchOrchestrator.AutoStartAttempts);
        Assert.Equal(room.Id, matchOrchestrator.LastAutoStartRoomId);
    }

    [Fact]
    public async Task CreateRoomAsync_ForAMultiplayerRoom_NeverAttemptsAutoStart()
    {
        var (service, users, _, _, matchOrchestrator) = BuildService();
        var host = users.Seed();

        await service.CreateRoomAsync(host.Id, Request());

        Assert.Equal(0, matchOrchestrator.AutoStartAttempts);
    }

    [Fact]
    public async Task CreateRoomAsync_AnonymousCallerCreatingAMultiplayerRoom_Throws401()
    {
        var (service, _, _, _, _) = BuildService();

        var exception = await Assert.ThrowsAsync<AppException>(
            () => service.CreateRoomAsync(null, Request()));

        Assert.Equal(401, exception.StatusCode);
    }

    [Fact]
    public async Task CreateRoomAsync_AnonymousCallerCreatingASolitaryRoom_CreatesAGuestAccountAndReturnsItsAuth()
    {
        var (service, users, _, _, _) = BuildService();

        var result = await service.CreateRoomAsync(null, Request(kind: RoomKind.Solitary));

        Assert.NotNull(result.GuestAuth);
        var guestId = result.GuestAuth!.UserId;
        Assert.Equal(guestId, result.Room.HostUserId);
        var player = Assert.Single(result.Room.Players);
        Assert.Equal(guestId, player.UserId);
        Assert.NotNull(await users.GetByIdAsync(guestId));
        Assert.False(string.IsNullOrWhiteSpace(result.GuestAuth.Token));
        Assert.Equal(nameof(UserRole.Guest), result.GuestAuth.Role);
    }

    [Fact]
    public async Task CreateRoomAsync_GuestCreatingAMultiplayerRoom_Throws403()
    {
        var (service, _, _, _, _) = BuildService();
        var guestId = (await service.CreateRoomAsync(null, Request(kind: RoomKind.Solitary))).GuestAuth!.UserId;

        var exception = await Assert.ThrowsAsync<AppException>(
            () => service.CreateRoomAsync(guestId, Request(kind: RoomKind.Multiplayer)));

        Assert.Equal(403, exception.StatusCode);
    }

    [Fact]
    public async Task CreateRoomAsync_GuestStartingAnotherPracticeRoom_IsAllowedWithoutMintingAnotherGuest()
    {
        var (service, _, _, _, _) = BuildService();
        var guestId = (await service.CreateRoomAsync(null, Request(kind: RoomKind.Solitary))).GuestAuth!.UserId;

        var second = await service.CreateRoomAsync(guestId, Request(kind: RoomKind.Solitary));

        Assert.Null(second.GuestAuth);
        Assert.Equal(guestId, second.Room.HostUserId);
    }

    [Fact]
    public async Task CreateRoomAsync_AnyRoomOfAGameNotBought_IsAllowedWithinTheDailyFreeTime()
    {
        var (service, users, _, _, _) = BuildService();
        var host = users.Seed();

        var shared = await service.CreateRoomAsync(host.Id, Request() with { GameMode = FlashArithmeticGameMode.Key, MaxPlayers = 4 });
        var solo = await service.CreateRoomAsync(host.Id, Request(kind: RoomKind.Solitary) with { GameMode = FlashArithmeticGameMode.Key });

        Assert.Equal(host.Id, shared.Room.HostUserId);
        Assert.Equal(host.Id, solo.Room.HostUserId);
    }

    [Fact]
    public async Task CreateRoomAsync_OnceTodaysFreeTimeIsUsed_NeedsThePurchase()
    {
        var store = new FakeStoreRepository();
        var (service, users, _, _, _) = BuildService(store);
        var host = users.Seed();
        var now = DateTimeOffset.UtcNow;
        store.AddHostedMatch(host.Id, new HostedMatchTime(FlashArithmeticGameMode.Key, now.AddMinutes(-21), now.AddMinutes(-1), 20, 60));

        var exception = await Assert.ThrowsAsync<AppException>(() =>
            service.CreateRoomAsync(host.Id, Request(kind: RoomKind.Solitary) with { GameMode = FlashArithmeticGameMode.Key }));

        Assert.Equal(403, exception.StatusCode);
    }
}
