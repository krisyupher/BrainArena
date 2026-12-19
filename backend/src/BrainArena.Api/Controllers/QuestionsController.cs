using BrainArena.Application.Common;
using BrainArena.Application.Questions;
using BrainArena.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BrainArena.Api.Controllers;

[ApiController]
[Route("api/questions")]
[Authorize(Roles = "Admin")]
public class QuestionsController(IQuestionService questionService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<QuestionDto>>> GetAll([FromQuery] RoomTopic? topic, CancellationToken ct)
    {
        return Ok(await questionService.GetAllAsync(topic, ct));
    }

    [HttpPost]
    public async Task<ActionResult<QuestionDto>> Create(QuestionUpsertRequest request, CancellationToken ct)
    {
        var created = await questionService.CreateAsync(request, ct);
        return CreatedAtAction(nameof(GetAll), created);
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<QuestionDto>> Update(Guid id, QuestionUpsertRequest request, CancellationToken ct)
    {
        return Ok(await questionService.UpdateAsync(id, request, ct));
    }

    [HttpPost("import")]
    public async Task<ActionResult<QuestionImportResult>> Import(List<QuestionUpsertRequest> requests, CancellationToken ct)
    {
        return Ok(await questionService.ImportAsync(requests, ct));
    }

    [HttpPost("transcription")]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<TranscriptionQuestionDto>> CreateTranscription([FromForm] TranscriptionForm form, CancellationToken ct)
    {
        if (!Enum.TryParse<RoomTopic>(form.Topic, ignoreCase: true, out var topic))
        {
            throw new AppException("Tema no válido.");
        }

        if (form.Audio is null)
        {
            throw new AppException("Falta el archivo de audio.");
        }

        if (form.Audio.Length > TranscriptionUploadValidation.MaxAudioBytes)
        {
            throw new AppException("El audio debe pesar máximo 2 MB.");
        }

        await using var stream = form.Audio.OpenReadStream();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, ct);

        var created = await questionService.CreateTranscriptionAsync(
            new TranscriptionUploadRequest(topic, form.Language, form.Transcript, buffer.ToArray(), form.Audio.ContentType),
            ct);
        return Ok(created);
    }
}
