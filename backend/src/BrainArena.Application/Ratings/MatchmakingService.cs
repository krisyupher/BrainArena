using BrainArena.Application.Abstractions;
using BrainArena.Application.Common;
using BrainArena.Application.Matches;
using BrainArena.Application.Rooms;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Ratings;

public interface IMatchmakingService
{
    /// <summary>
    /// Puts the player in the open room of that game mode whose players' Elo is closest to theirs, or
    /// opens a new 1v1 room for others to find when nothing is close enough.
    /// </summary>
    Task<QuickMatchResultDto> QuickMatchAsync(Guid userId, QuickMatchRequest request, CancellationToken ct = default);
}

public class MatchmakingService(
    IRoomRepository roomRepository,
    IRoomService roomService,
    IRatingService ratingService,
    IRatingRepository ratingRepository,
    IGameModeRegistry gameModes,
    TimeProvider timeProvider) : IMatchmakingService
{
    /// <summary>
    /// Acceptable Elo gap. It starts narrow and widens the longer a room has been waiting (like
    /// chess.com widening its search), so nobody waits forever for a perfect match.
    /// </summary>
    public const int InitialRatingBand = 150;
    public const int BandGrowthPerTenSeconds = 50;
    public const int MaxRatingBand = 800;

    public const int QuickMatchPlayers = 2;
    public const int QuickMatchQuestions = 10;
    public const int QuickMatchSecondsPerQuestion = 20;

    // Serialises find-or-create so two people searching at once pair up instead of each opening a room.
    private static readonly SemaphoreSlim SearchGate = new(1, 1);

    public static int RatingBand(TimeSpan roomWaiting) =>
        Math.Min(MaxRatingBand, InitialRatingBand + (int)(Math.Max(0, roomWaiting.TotalSeconds) / 10) * BandGrowthPerTenSeconds);

    public async Task<QuickMatchResultDto> QuickMatchAsync(Guid userId, QuickMatchRequest request, CancellationToken ct = default)
    {
        if (!gameModes.ModeKeys.Contains(request.GameMode))
        {
            throw new AppException("Unknown game mode.");
        }

        var myRating = await ratingService.GetModeRatingAsync(userId, request.GameMode, ct);

        await SearchGate.WaitAsync(ct);
        try
        {
            var candidates = (await roomRepository.GetOpenRoomsAsync(ct))
                .Where(r => r.Kind == RoomKind.Multiplayer
                    && r.Status == RoomStatus.Waiting
                    && !r.IsPrivate
                    && r.GameMode == request.GameMode)
                .ToList();

            // Already waiting in one (e.g. searched twice): go back to it rather than opening another.
            var mine = candidates.FirstOrDefault(r => r.Players.Any(p => p.UserId == userId));
            if (mine is not null)
            {
                return new QuickMatchResultDto(mine.Id, false, myRating, null);
            }

            var best = await PickClosestAsync(candidates.Where(r => r.Players.Count < r.MaxPlayers).ToList(), request.GameMode, myRating, ct);
            if (best is { } found)
            {
                await roomService.JoinRoomAsync(userId, found.Room.Id, ct);
                return new QuickMatchResultDto(found.Room.Id, false, myRating, found.AverageRating);
            }

            var created = await roomService.CreateRoomAsync(userId, new CreateRoomRequest(
                string.IsNullOrWhiteSpace(request.Name) ? "Ranked" : request.Name.Trim(),
                request.Topic,
                MaxPlayers: QuickMatchPlayers,
                MinPlayersToStart: QuickMatchPlayers,
                QuestionCount: QuickMatchQuestions,
                SecondsPerQuestion: QuickMatchSecondsPerQuestion,
                IsPrivate: false,
                GameMode: request.GameMode,
                Kind: RoomKind.Multiplayer), ct);
            return new QuickMatchResultDto(created.Room.Id, true, myRating, null);
        }
        finally
        {
            SearchGate.Release();
        }
    }

    private async Task<(Room Room, int AverageRating)?> PickClosestAsync(List<Room> rooms, string gameMode, int myRating, CancellationToken ct)
    {
        if (rooms.Count == 0) return null;

        var playerIds = rooms.SelectMany(r => r.Players.Select(p => p.UserId)).Distinct().ToList();
        var ratingByUser = (await ratingRepository.GetRatingsAsync(playerIds, gameMode, ct)).ToDictionary(r => r.UserId, r => r.Rating);
        var now = timeProvider.GetUtcNow();

        return rooms
            .Where(r => r.Players.Count > 0)
            .Select(r =>
            {
                var average = (int)Math.Round(r.Players.Average(p => ratingByUser.GetValueOrDefault(p.UserId, EloCalculator.StartingRating)));
                return (Room: r, AverageRating: average, Gap: Math.Abs(average - myRating), Band: RatingBand(now - r.CreatedAt));
            })
            .Where(c => c.Gap <= c.Band)
            .OrderBy(c => c.Gap)
            .ThenBy(c => c.Room.CreatedAt)
            .Select(c => ((Room, int)?)(c.Room, c.AverageRating))
            .FirstOrDefault();
    }
}
