using BrainArena.Api.Extensions;
using BrainArena.Application.Abstractions;
using BrainArena.Application.Common;
using BrainArena.Application.Questions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BrainArena.Api.Controllers;

[ApiController]
[Route("api/matches")]
public class MatchAudioController(IMatchOrchestrator orchestrator, IQuestionService questionService) : ControllerBase
{
    /// <summary>
    /// The recording only plays while its question is open for answering — spectators hear it live, but
    /// nobody can download it ahead of time or after the question closes.
    /// </summary>
    [HttpGet("questions/{matchQuestionId:guid}/audio")]
    [AllowAnonymous]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetAudio(Guid matchQuestionId, CancellationToken ct)
    {
        var questionId = orchestrator.OpenQuestionId(matchQuestionId, User.GetUserIdOrNull());
        if (questionId is null)
        {
            return NotFound();
        }

        var audio = await questionService.GetAudioAsync(questionId.Value, ct);
        if (audio is null)
        {
            return NotFound();
        }

        return File(audio.Data, audio.ContentType, enableRangeProcessing: true);
    }
}
