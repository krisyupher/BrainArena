using BrainArena.Application.Common;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Questions;

public record TranscriptionUploadRequest(RoomTopic Topic, string Language, string Transcript, byte[] Audio, string ContentType);

public record TranscriptionQuestionDto(Guid Id, RoomTopic Topic, string Language, string Transcript);

public record QuestionAudioDto(byte[] Data, string ContentType);

public static class TranscriptionUploadValidation
{
    public const int MaxAudioBytes = 2 * 1024 * 1024;
    public const int MinTranscriptLength = 5;
    public const int MaxTranscriptLength = 1000;

    private static readonly string[] SupportedLanguages = ["es", "en"];
    private static readonly string[] SupportedAudioTypes =
        ["audio/mpeg", "audio/wav", "audio/x-wav", "audio/ogg", "audio/mp4", "audio/x-m4a", "audio/webm"];

    public static void Validate(TranscriptionUploadRequest request)
    {
        QuestionValidation.RequireOwnTopic(request.Topic);

        var transcript = request.Transcript.Trim();
        if (transcript.Length is < MinTranscriptLength or > MaxTranscriptLength)
        {
            throw new AppException($"La transcripción debe tener entre {MinTranscriptLength} y {MaxTranscriptLength} caracteres.");
        }

        if (!SupportedLanguages.Contains(request.Language))
        {
            throw new AppException("Idioma no soportado.");
        }

        if (request.Audio.Length == 0 || request.Audio.Length > MaxAudioBytes)
        {
            throw new AppException("El audio debe pesar entre 1 byte y 2 MB.");
        }

        if (!SupportedAudioTypes.Contains(request.ContentType))
        {
            throw new AppException("Formato de audio no soportado. Usa MP3, WAV, OGG, M4A o WebM.");
        }
    }
}
