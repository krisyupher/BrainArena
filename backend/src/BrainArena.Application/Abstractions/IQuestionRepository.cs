using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;

namespace BrainArena.Application.Abstractions;

/// <summary>What is needed to choose a question by its difficulty score (1 to 10).</summary>
public record QuestionLevel(Guid Id, int Difficulty);

public interface IQuestionRepository
{
    /// <summary>Random admin-authored multiple-choice questions for a topic (every topic for RoomTopic.All).</summary>
    Task<List<Question>> GetRandomByTopicAsync(RoomTopic topic, int count, CancellationToken ct = default);
    Task<List<Question>> GetRandomByTypeAndTopicAsync(QuestionType type, RoomTopic topic, int count, CancellationToken ct = default);

    /// <summary>Id and difficulty of every multiple-choice question of a topic (every topic for RoomTopic.All).</summary>
    Task<List<QuestionLevel>> GetLevelsByTopicAsync(RoomTopic topic, CancellationToken ct = default);

    /// <summary>These questions, in no particular order.</summary>
    Task<List<Question>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);
    Task<int> CountAsync(CancellationToken ct = default);
    Task<List<Question>> GetAllAsync(RoomTopic? topic, CancellationToken ct = default);
    Task<Question?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(Question question, CancellationToken ct = default);
    Task AddAudioAsync(QuestionAudio audio, CancellationToken ct = default);
    Task<QuestionAudio?> GetAudioAsync(Guid questionId, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}
