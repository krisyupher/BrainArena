namespace BrainArena.Domain.Entities;

/// <summary>The recording for a transcription question. Served only while that question is open for answering.</summary>
public class QuestionAudio
{
    public Guid QuestionId { get; set; }
    public required byte[] Data { get; set; }
    public required string ContentType { get; set; }

    public Question? Question { get; set; }
}
