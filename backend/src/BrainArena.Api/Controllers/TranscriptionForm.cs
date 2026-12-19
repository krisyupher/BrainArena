using Microsoft.AspNetCore.Http;

namespace BrainArena.Api.Controllers;

/// <summary>Multipart form for uploading a transcription question: the recording plus its reference transcript.</summary>
public sealed class TranscriptionForm
{
    public string Topic { get; set; } = string.Empty;
    public string Language { get; set; } = "es";
    public string Transcript { get; set; } = string.Empty;
    public IFormFile? Audio { get; set; }
}
