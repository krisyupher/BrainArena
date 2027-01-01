using BrainArena.Application.Abstractions;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;
using BrainArena.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BrainArena.Infrastructure.Repositories;

public class QuestionRepository(BrainArenaDbContext db) : IQuestionRepository
{
    // Calculation, flash and equation questions are generated per match and persisted only as a side
    // effect of the match, so the bank queries must always filter by type to exclude them.
    public Task<List<Question>> GetRandomByTopicAsync(RoomTopic topic, int count, CancellationToken ct = default) =>
        GetRandomByTypeAndTopicAsync(QuestionType.MultipleChoice, topic, count, ct);

    public Task<List<Question>> GetRandomByTypeAndTopicAsync(QuestionType type, RoomTopic topic, int count, CancellationToken ct = default) =>
        db.Questions
            .Where(q => q.Type == type && (topic == RoomTopic.All || q.Topic == topic))
            .OrderBy(_ => EF.Functions.Random())
            .Take(count)
            .ToListAsync(ct);

    public Task<List<QuestionLevel>> GetLevelsByTopicAsync(RoomTopic topic, CancellationToken ct = default) =>
        db.Questions
            .Where(q => q.Type == QuestionType.MultipleChoice && (topic == RoomTopic.All || q.Topic == topic))
            .Select(q => new QuestionLevel(q.Id, q.Difficulty))
            .ToListAsync(ct);

    public Task<List<Question>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        db.Questions.Where(q => ids.Contains(q.Id)).ToListAsync(ct);

    public Task<int> CountAsync(CancellationToken ct = default) => db.Questions.CountAsync(ct);

    public Task<List<Question>> GetAllAsync(RoomTopic? topic, CancellationToken ct = default) =>
        db.Questions
            .Where(q => q.Type == QuestionType.MultipleChoice)
            .Where(q => topic == null || q.Topic == topic)
            .OrderBy(q => q.Topic).ThenBy(q => q.Text)
            .ToListAsync(ct);

    public Task<Question?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.Questions.FirstOrDefaultAsync(q => q.Id == id, ct);

    public async Task AddAsync(Question question, CancellationToken ct = default) =>
        await db.Questions.AddAsync(question, ct);

    public async Task AddAudioAsync(QuestionAudio audio, CancellationToken ct = default) =>
        await db.QuestionAudios.AddAsync(audio, ct);

    public Task<QuestionAudio?> GetAudioAsync(Guid questionId, CancellationToken ct = default) =>
        db.QuestionAudios.AsNoTracking().FirstOrDefaultAsync(a => a.QuestionId == questionId, ct);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}
