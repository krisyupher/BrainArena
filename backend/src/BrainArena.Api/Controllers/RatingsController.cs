using BrainArena.Api.Auth;
using BrainArena.Api.Extensions;
using BrainArena.Application.Ratings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using BrainArena.Api.RateLimiting;

namespace BrainArena.Api.Controllers;

/// <summary>Elo ratings (per game mode + overall), the leaderboards built on them, and rated matchmaking.</summary>
[ApiController]
[Route("api/ratings")]
public class RatingsController(IRatingService ratingService, IMatchmakingService matchmakingService) : ControllerBase
{
    /// <param name="scope">"overall" or a game mode key.</param>
    [HttpGet("leaderboard/{scope}")]
    [AllowAnonymous]
    public async Task<ActionResult<LeaderboardDto>> Leaderboard(string scope, [FromQuery] int take = 50, CancellationToken ct = default) =>
        Ok(await ratingService.GetLeaderboardAsync(scope, take, ct));

    [HttpGet("players/{userId:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<PlayerRatingsDto>> Player(Guid userId, CancellationToken ct) =>
        Ok(await ratingService.GetPlayerRatingsAsync(userId, ct));

    [HttpGet("me")]
    [Authorize(Policy = AuthPolicies.RegisteredUser)]
    public async Task<ActionResult<PlayerRatingsDto>> Me(CancellationToken ct) =>
        Ok(await ratingService.GetPlayerRatingsAsync(User.GetUserId(), ct));

    /// <summary>Find an opponent near your Elo in that game mode (joins or opens a rated 1v1 room).</summary>
    [HttpPost("quick-match")]
    [Authorize(Policy = AuthPolicies.RegisteredUser)]
    [EnableRateLimiting(RateLimitPolicies.RoomCreation)]
    public async Task<ActionResult<QuickMatchResultDto>> QuickMatch(QuickMatchRequest request, CancellationToken ct) =>
        Ok(await matchmakingService.QuickMatchAsync(User.GetUserId(), request, ct));
}
