using BrainArena.Application.Questions;
using BrainArena.Domain.Entities;
using BrainArena.Domain.Enums;
using BrainArena.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainArena.IntegrationTests;

public class QuestionBankTests(IntegrationTestFactory factory) : IClassFixture<IntegrationTestFactory>
{
    private static readonly RoomTopic[] Topics = [RoomTopic.Math, RoomTopic.Geography, RoomTopic.Chemistry, RoomTopic.IcfesGeneral];

    [Fact]
    public async Task EveryTopicHasValidQuestionsAtEveryLevel()
    {
        using var scope = factory.Services.CreateScope();
        var questions = await scope.ServiceProvider.GetRequiredService<BrainArenaDbContext>().Questions
            .Where(q => q.Type == QuestionType.MultipleChoice).ToListAsync();

        Assert.Equal(questions.Count, questions.Select(q => q.Text).Distinct().Count());
        foreach (var q in questions)
        {
            QuestionValidation.Validate(new QuestionUpsertRequest(
                q.Topic, q.Difficulty, q.Text, q.Options!, q.CorrectOptionIndex!.Value, q.Explanation, q.Language));
            Assert.Equal(4, q.Options!.Distinct().Count());
        }
        foreach (var topic in Topics)
        {
            for (var level = 1; level <= QuestionValidation.MaxDifficulty; level++)
            {
                var count = questions.Count(q => q.Topic == topic && q.Difficulty == level);
                Assert.True(count >= 5, $"{topic} has {count} questions of level {level}");
            }
        }
        // Always answering the same letter must not pay off.
        var bank = LeveledQuestionBank.Build();
        Assert.All(bank.GroupBy(q => q.CorrectOptionIndex), g => Assert.InRange(g.Count(), bank.Count / 6, bank.Count / 3));
    }

    [Fact]
    public async Task ADatabaseWithOnlyTheFirstQuestionsGetsTheNewOnesOnce()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BrainArenaDbContext>();
        var newIds = LeveledQuestionBank.Build().Select(q => q.Id).ToList();
        var total = await db.Questions.CountAsync();

        // As the published databases are now: the first 80, all stored with difficulty 1.
        await db.Questions.Where(q => newIds.Contains(q.Id)).ExecuteDeleteAsync();
        await db.Questions.ExecuteUpdateAsync(s => s.SetProperty(q => q.Difficulty, 1));
        await QuestionSeeder.SeedAsync(factory.Services);

        Assert.Equal(total, await db.Questions.CountAsync());
        Assert.Equal(5, await db.Questions.Where(q => q.Text.StartsWith("¿Cuál es el desierto más grande")).Select(q => q.Difficulty).SingleAsync());

        // What an admin deletes afterwards doesn't come back.
        await db.Questions.Where(q => q.Id == newIds[0]).ExecuteDeleteAsync();
        await QuestionSeeder.SeedAsync(factory.Services);
        Assert.Equal(total - 1, await db.Questions.CountAsync());
        db.Questions.Add(LeveledQuestionBank.Build()[0]);
        await db.SaveChangesAsync();
    }
}
