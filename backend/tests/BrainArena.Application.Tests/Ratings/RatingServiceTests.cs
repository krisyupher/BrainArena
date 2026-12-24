using BrainArena.Application.Abstractions;
using BrainArena.Application.Common;
using BrainArena.Application.Matches;
using BrainArena.Application.Ratings;
using BrainArena.Application.Rooms;
using BrainArena.Application.Tests.Fakes;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Tests.Ratings;

public class FakeRatingRepository : IRatingRepository
{
    public Dictionary<Guid, Match> Matches { get; } = new();
    public List<PlayerRating> Rows { get; } = new();

    public Task<Match?> GetMatchForRatingAsync(Guid matchId, CancellationToken ct = default) =>
        Task.FromResult(Matches.GetValueOrDefault(matchId));

    public Task<List<PlayerRating>> GetRatingsAsync(IReadOnlyCollection<Guid> userIds, string? gameMode, CancellationToken ct = default) =>
        Task.FromResult(Rows.Where(r => userIds.Contains(r.UserId) && (gameMode == null || r.GameMode == gameMode)).ToList());

    public Task AddAsync(PlayerRating rating, CancellationToken ct = default)
    {
        Rows.Add(rating);
        return Task.CompletedTask;
    }

    public Task<List<LeaderboardRow>> GetLeaderboardAsync(string? gameMode, int take, CancellationToken ct = default) =>
        Task.FromResult(gameMode is null
            ? Rows.Where(r => r.GamesPlayed > 0).GroupBy(r => r.UserId)
                .Select(g => new LeaderboardRow(g.Key, "p", g.Average(r => (double)r.Rating), g.Sum(r => r.GamesPlayed)))
                .OrderByDescending(r => r.Rating).Take(take).ToList()
            : Rows.Where(r => r.GameMode == gameMode && r.GamesPlayed > 0).OrderByDescending(r => r.Rating)
                .Select(r => new LeaderboardRow(r.UserId, "p", r.Rating, r.GamesPlayed)).Take(take).ToList());

    public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
}

public class StubModes : IGameModeRegistry
{
    public IGameMode Resolve(string modeKey) => throw new NotSupportedException();
    public IReadOnlyCollection<string> ModeKeys { get; } = ["multiple-choice", "calculation"];
}

public class RatingServiceTests
{
    private readonly FakeRatingRepository _ratings = new();
    private readonly FakeUserRepository _users = new();
    private readonly RatingService _service;

    public RatingServiceTests() => _service = new RatingService(_ratings, _users, new StubModes(), TimeProvider.System);

    private Match FinishedMatch(RoomKind kind, string mode, params (User User, int Score, int Rank)[] players)
    {
        var match = new Match
        {
            Id = Guid.NewGuid(),
            Status = MatchStatus.Finished,
            Room = new Room { Name = "r", Kind = kind, GameMode = mode }
        };
        foreach (var (user, score, rank) in players)
            match.Players.Add(new MatchPlayer { MatchId = match.Id, UserId = user.Id, User = user, Score = score, FinalRank = rank });
        _ratings.Matches[match.Id] = match;
        return match;
    }

    [Fact]
    public async Task FirstRatedMatch_StartsBothAt1200_MovesThem_AndRecordsBeforeAfter_Once()
    {
        var ana = _users.Seed("Ana");
        var luis = _users.Seed("Luis");
        var match = FinishedMatch(RoomKind.Multiplayer, "calculation", (ana, 400, 1), (luis, 100, 2));

        var changes = await _service.ApplyMatchResultAsync(match.Id);

        Assert.Equal((1200, 1220), changes[ana.Id]);
        Assert.Equal((1200, 1180), changes[luis.Id]);
        Assert.Equal(1220, match.Players.Single(p => p.UserId == ana.Id).RatingAfter);
        var anaRow = _ratings.Rows.Single(r => r.UserId == ana.Id);
        Assert.Equal((1, 1, 1220), (anaRow.GamesPlayed, anaRow.Wins, anaRow.PeakRating));

        Assert.Empty(await _service.ApplyMatchResultAsync(match.Id));
        Assert.Equal(1220, _ratings.Rows.Single(r => r.UserId == ana.Id).Rating);
    }

    [Fact]
    public async Task PracticeRooms_AndGuests_AreNeverRated()
    {
        var ana = _users.Seed("Ana");
        var guest = _users.Seed("Guest");
        guest.Role = UserRole.Guest;

        var solo = FinishedMatch(RoomKind.Solitary, "calculation", (ana, 400, 1));
        var withGuest = FinishedMatch(RoomKind.Multiplayer, "calculation", (ana, 400, 1), (guest, 0, 2));

        Assert.Empty(await _service.ApplyMatchResultAsync(solo.Id));
        Assert.Empty(await _service.ApplyMatchResultAsync(withGuest.Id));
        Assert.Empty(_ratings.Rows);
    }

    [Fact]
    public async Task Overall_IsTheAverageOfPlayedModes_AndLeaderboardsRankByIt()
    {
        var ana = _users.Seed("Ana");
        var luis = _users.Seed("Luis");
        _ratings.Rows.AddRange([
            new PlayerRating { UserId = ana.Id, GameMode = "calculation", Rating = 1500, PeakRating = 1500, GamesPlayed = 12 },
            new PlayerRating { UserId = ana.Id, GameMode = "multiple-choice", Rating = 1300, PeakRating = 1300, GamesPlayed = 3 },
            new PlayerRating { UserId = luis.Id, GameMode = "calculation", Rating = 1450, PeakRating = 1450, GamesPlayed = 40 }
        ]);

        var me = await _service.GetPlayerRatingsAsync(ana.Id);
        Assert.Equal(1400, me.OverallRating);
        Assert.Equal(15, me.TotalGames);
        Assert.True(me.Modes.Single(m => m.GameMode == "multiple-choice").Provisional);
        Assert.False(me.Modes.Single(m => m.GameMode == "calculation").Provisional);

        var overall = await _service.GetLeaderboardAsync("overall", 10);
        Assert.Equal([luis.Id, ana.Id], overall.Entries.Select(e => e.UserId));
        var calculation = await _service.GetLeaderboardAsync("calculation", 10);
        Assert.Equal([ana.Id, luis.Id], calculation.Entries.Select(e => e.UserId));
        await Assert.ThrowsAsync<AppException>(() => _service.GetLeaderboardAsync("nope", 10));
    }

    [Fact]
    public void NoRatedGames_MeansTheStartingRating() =>
        Assert.Equal(EloCalculator.StartingRating, RatingService.Overall([]));
}

public class MatchmakingServiceTests
{
    private readonly FakeRoomRepository _rooms = new();
    private readonly FakeRatingRepository _ratings = new();
    private readonly FakeUserRepository _users = new();
    private readonly RecordingRoomService _roomService = new();
    private readonly MatchmakingService _service;
    private readonly DateTimeOffset _now = DateTimeOffset.UtcNow;

    public MatchmakingServiceTests()
    {
        var ratingService = new RatingService(_ratings, _users, new StubModes(), TimeProvider.System);
        _service = new MatchmakingService(_rooms, _roomService, ratingService, _ratings, new StubModes(), TimeProvider.System);
    }

    private async Task<Room> WaitingRoom(int hostRating, TimeSpan age, string mode = "calculation")
    {
        var host = Guid.NewGuid();
        _ratings.Rows.Add(new PlayerRating { UserId = host, GameMode = mode, Rating = hostRating, GamesPlayed = 5 });
        var room = new Room
        {
            Id = Guid.NewGuid(), Name = "r", GameMode = mode, MaxPlayers = 2, Status = RoomStatus.Waiting,
            Kind = RoomKind.Multiplayer, CreatedAt = _now - age
        };
        room.Players.Add(new RoomPlayer { RoomId = room.Id, UserId = host });
        await _rooms.AddAsync(room);
        return room;
    }

    [Fact]
    public async Task JoinsTheClosestRatedRoom_WithinTheBand()
    {
        var me = Guid.NewGuid();
        _ratings.Rows.Add(new PlayerRating { UserId = me, GameMode = "calculation", Rating = 1500, GamesPlayed = 5 });
        await WaitingRoom(1300, TimeSpan.Zero);
        var close = await WaitingRoom(1560, TimeSpan.Zero);
        await WaitingRoom(1520, TimeSpan.Zero, mode: "multiple-choice");

        var result = await _service.QuickMatchAsync(me, new QuickMatchRequest("calculation", "Ranked"));

        Assert.Equal(close.Id, result.RoomId);
        Assert.False(result.CreatedNewRoom);
        Assert.Equal(1560, result.OpponentsRating);
        Assert.Equal(close.Id, _roomService.JoinedRoomId);
    }

    [Fact]
    public async Task OpensANewRatedDuel_WhenNobodyIsCloseEnough_ButAcceptsWiderGapsAsRoomsWait()
    {
        var me = Guid.NewGuid();
        var far = await WaitingRoom(1600, TimeSpan.Zero); // gap 400 from a new 1200 player

        var created = await _service.QuickMatchAsync(me, new QuickMatchRequest("calculation", "Ranked"));
        Assert.True(created.CreatedNewRoom);
        Assert.Equal(2, _roomService.LastCreate!.MaxPlayers);
        Assert.Equal(RoomKind.Multiplayer, _roomService.LastCreate.Kind);

        far.CreatedAt = _now - TimeSpan.FromSeconds(60); // band 150 → 450
        var later = await _service.QuickMatchAsync(Guid.NewGuid(), new QuickMatchRequest("calculation", "Ranked"));
        Assert.Equal(far.Id, later.RoomId);
    }

    [Fact]
    public void Band_Widens_AndIsCapped()
    {
        Assert.Equal(150, MatchmakingService.RatingBand(TimeSpan.Zero));
        Assert.Equal(250, MatchmakingService.RatingBand(TimeSpan.FromSeconds(25)));
        Assert.Equal(MatchmakingService.MaxRatingBand, MatchmakingService.RatingBand(TimeSpan.FromHours(1)));
    }

    public class RecordingRoomService : IRoomService
    {
        public Guid? JoinedRoomId { get; private set; }
        public CreateRoomRequest? LastCreate { get; private set; }

        public Task<RoomDetailDto> JoinRoomAsync(Guid userId, Guid roomId, CancellationToken ct = default)
        {
            JoinedRoomId = roomId;
            return Task.FromResult<RoomDetailDto>(null!);
        }

        public Task<CreateRoomResult> CreateRoomAsync(Guid? hostUserId, CreateRoomRequest request, CancellationToken ct = default)
        {
            LastCreate = request;
            var dto = (RoomDetailDto)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(RoomDetailDto));
            typeof(RoomDetailDto).GetProperty(nameof(RoomDetailDto.Id))!.SetValue(dto, Guid.NewGuid());
            return Task.FromResult(new CreateRoomResult(dto, null));
        }

        public Task<IReadOnlyList<RoomSummaryDto>> GetOpenRoomsAsync(CancellationToken ct = default) => throw new NotSupportedException();
        public Task<RoomDetailDto> JoinByCodeAsync(Guid userId, string code, CancellationToken ct = default) => throw new NotSupportedException();
        public Task LeaveRoomAsync(Guid userId, Guid roomId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<RoomDetailDto> GetRoomByShareCodeAsync(string shareCode, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<RoomDetailDto> GetRoomDetailAsync(Guid roomId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<RoomDetailDto> GetVisibleRoomDetailAsync(Guid roomId, Guid? requestingUserId, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
