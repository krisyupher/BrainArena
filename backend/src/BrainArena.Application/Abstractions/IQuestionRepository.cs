using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Abstractions;

public interface IQuestionRepository
{
    /// <summary>Random admin-authored multiple-choice questions for a topic.</summary>
    Task<List<Question>> GetRandomByTopicAsync(RoomTopic topic, int count, CancellationToken ct = default);
    Task<List<Question>> GetRandomByTypeAndTopicAsync(QuestionType type, RoomTopic topic, int count, CancellationToken ct = default);
    Task<int> CountAsync(CancellationToken ct = default);
    Task<List<Question>> GetAllAsync(RoomTopic? topic, CancellationToken ct = default);
    Task<Question?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(Question question, CancellationToken ct = default);
    Task AddAudioAsync(QuestionAudio audio, CancellationToken ct = default);
    Task<QuestionAudio?> GetAudioAsync(Guid questionId, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}
