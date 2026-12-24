using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using TrainArena.Application;
using TrainArena.Data;
using TrainArena.Data.Entities;
using TrainArena.Images;

namespace TrainArena.Tests;

/// <summary>Quiz list of the editor and <c>/api/quizzes</c> (#111).</summary>
public class QuizListTests : IClassFixture<TrainArenaWebAppFactory>
{
    private readonly TrainArenaWebAppFactory _factory;

    public QuizListTests(TrainArenaWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task List_HasCountAndTags_WithoutLoadingTexts()
    {
        var quizId = await _factory.SeedQuizAsync(
            new Question { Text = "A?", Option0 = "a", Option1 = "b", Tags = "sql,join" },
            new Question { Text = "B?", Option0 = "a", Option1 = "b", Tags = "netz,sql" },
            new Question { Text = "C?", Option0 = "a", Option1 = "b" });
        using var scope = _factory.Services.CreateScope();
        var connection = scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.GetConnectionString();
        var sql = new List<string>();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .LogTo(sql.Add, [RelationalEventId.CommandExecuted])
            .Options);
        var service = new QuizEditorService(db, new QuestionImageStore(Path.GetTempPath()), NullLogger<QuizEditorService>.Instance);

        var item = Assert.Single(await service.ListQuizzesAsync(), q => q.Id == quizId);

        Assert.Equal(3, item.QuestionCount);
        Assert.Equal(["join", "netz", "sql"], item.Tags);
        Assert.NotEmpty(sql);
        Assert.DoesNotContain(sql, s => s.Contains("\"Text\"", StringComparison.Ordinal)
            || s.Contains("\"Explanation\"", StringComparison.Ordinal)
            || s.Contains("\"Option0\"", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Api_KeepsItsJson()
    {
        await using var factory = new TrainArenaWebAppFactory();
        var client = factory.CreateClient();
        const string id = "11111111-1111-1111-1111-111111111111";

        Assert.Equal(
            $$"""[{"id":"{{id}}","title":"Ausbildung Basics","questionCount":4}]""",
            await client.GetStringAsync("/api/quizzes"));
        Assert.Equal($$"""{"id":"{{id}}","tags":[]}""", await client.GetStringAsync($"/api/quizzes/{id}/tags"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/quizzes/{Guid.NewGuid()}/tags")).StatusCode);
    }
}
