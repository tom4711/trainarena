using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TrainArena.Application;
using TrainArena.Data;
using TrainArena.Data.Entities;
using TrainArena.Images;
using TrainArena.Import;

namespace TrainArena.Tests;

/// <summary>Quiz export (JSON pack, re-importable) and duplicate in the editor.</summary>
public sealed class QuizExportTests : IDisposable
{
    private static readonly byte[] PngBytes = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"ta-export-{Guid.NewGuid():N}");
    private readonly QuestionImageStore _images;
    private readonly Guid _quizId = Guid.NewGuid();

    public QuizExportTests()
    {
        Directory.CreateDirectory(_root);
        _images = new QuestionImageStore(_root);
        using var db = CreateDb();
        db.Database.Migrate();
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task Export_ThenImport_KeepsEveryQuestionType()
    {
        await SeedQuizAsync();
        await using var db = CreateDb();
        var service = new QuizEditorService(db, _images, NullLogger<QuizEditorService>.Instance);

        var export = await service.ExportQuizAsync(_quizId);
        Assert.NotNull(export);
        Assert.Equal("netzwerk-grundlagen.json", export.Value.FileName);

        var (copyId, _) = await service.CreateQuizAsync("Import");
        var result = await service.ImportAsync(copyId!.Value, "pack.json", export.Value.Json);
        Assert.Null(result.Error);

        var original = await service.LoadQuizAsync(_quizId);
        var imported = await service.LoadQuizAsync(copyId.Value);
        var a = original!.Questions.OrderBy(q => q.SortOrder).ToList();
        var b = imported!.Questions.OrderBy(q => q.SortOrder).ToList();
        Assert.Equal(a.Count, b.Count);
        for (var i = 0; i < a.Count; i++)
        {
            Assert.Equal(a[i].Text, b[i].Text);
            Assert.Equal(a[i].DisplayKind, b[i].DisplayKind);
            Assert.Equal(QuizRules.GetFilledOptions(a[i]), QuizRules.GetFilledOptions(b[i]));
            Assert.Equal(a[i].CorrectIndex, b[i].CorrectIndex);
            Assert.Equal(a[i].CorrectIndexes, b[i].CorrectIndexes);
            Assert.Equal(a[i].TimeLimitSeconds, b[i].TimeLimitSeconds);
            Assert.Equal(a[i].Explanation, b[i].Explanation);
            Assert.Equal(a[i].Tags, b[i].Tags);
            Assert.Equal(a[i].Points, b[i].Points);
            Assert.Equal(a[i].ImagePath is null, b[i].ImagePath is null);
        }

        var withImage = b.Single(q => q.ImagePath is not null);
        Assert.Equal(PngBytes, _images.TryRead(withImage.ImagePath)!.Bytes);
    }

    [Fact]
    public async Task Export_UsesImportFieldNames()
    {
        await SeedQuizAsync();
        await using var db = CreateDb();
        var export = await new QuizEditorService(db, _images, NullLogger<QuizEditorService>.Instance).ExportQuizAsync(_quizId);
        using var doc = JsonDocument.Parse(export!.Value.Json);
        var questions = doc.RootElement.GetProperty("questions");
        Assert.Equal("Netzwerk-Grundlagen", doc.RootElement.GetProperty("title").GetString());
        Assert.Equal("multi", questions[2].GetProperty("displayKind").GetString());
        Assert.Equal(2, questions[2].GetProperty("correctIndexes").GetArrayLength());
        Assert.False(questions[2].TryGetProperty("correctIndex", out _));
        Assert.Equal("order", questions[3].GetProperty("displayKind").GetString());
    }

    [Fact]
    public async Task Export_UnknownQuiz_ReturnsNull()
    {
        await using var db = CreateDb();
        Assert.Null(await new QuizEditorService(db, _images, NullLogger<QuizEditorService>.Instance).ExportQuizAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task Duplicate_CopiesQuestionsAndImages()
    {
        await SeedQuizAsync();
        Guid copyId;
        await using (var db = CreateDb())
        {
            copyId = (await new QuizEditorService(db, _images, NullLogger<QuizEditorService>.Instance).DuplicateQuizAsync(_quizId))!.Value;
        }

        await using (var db = CreateDb())
        {
            var copy = await db.Quizzes.Include(q => q.Questions).SingleAsync(q => q.Id == copyId);
            Assert.Equal("Netzwerk-Grundlagen (Kopie)", copy.Title);
            Assert.Equal(4, copy.Questions.Count);

            // Deleting the original must not take the copy's image with it.
            await new QuizEditorService(db, _images, NullLogger<QuizEditorService>.Instance).DeleteQuizAsync(_quizId);
        }

        await using (var db = CreateDb())
        {
            var path = await db.Questions.Where(q => q.QuizId == copyId && q.ImagePath != null).Select(q => q.ImagePath).SingleAsync();
            Assert.NotNull(_images.TryRead(path));
        }
    }

    [Theory]
    [InlineData("Übung: C# & .NET!", "uebung-c-net.json")]
    [InlineData("   ", "quiz.json")]
    public void FileName_IsSafeSlug(string title, string expected) =>
        Assert.Equal(expected, QuizJsonExport.FileName(title));

    private async Task SeedQuizAsync()
    {
        await using var ms = new MemoryStream(PngBytes);
        var imagePath = await _images.SaveAsync(ms);
        await using var db = CreateDb();
        var quiz = new Quiz { Id = _quizId, Title = "Netzwerk-Grundlagen" };
        db.Quizzes.Add(quiz);
        db.Questions.AddRange(
            new Question
            {
                Id = Guid.NewGuid(),
                QuizId = _quizId,
                SortOrder = 0,
                Text = "Port von HTTPS?",
                Option0 = "80",
                Option1 = "443",
                Option2 = "22",
                CorrectIndex = 1,
                TimeLimitSeconds = 25,
                Explanation = "TLS",
                Tags = "netz,ports",
                Points = 4,
                ImagePath = imagePath,
            },
            new Question
            {
                Id = Guid.NewGuid(),
                QuizId = _quizId,
                SortOrder = 1,
                Text = "UDP ist verbindungslos.",
                DisplayKind = QuestionDisplayKind.TrueFalse,
                Option0 = QuizRules.TrueLabel,
                Option1 = QuizRules.FalseLabel,
                CorrectIndex = 0,
                TimeLimitSeconds = 20,
            },
            new Question
            {
                Id = Guid.NewGuid(),
                QuizId = _quizId,
                SortOrder = 2,
                Text = "Private Netze?",
                DisplayKind = QuestionDisplayKind.MultiSelect,
                Option0 = "10.0.0.0/8",
                Option1 = "8.8.8.0/24",
                Option2 = "192.168.0.0/16",
                CorrectIndex = 0,
                CorrectIndexes = "0,2",
                TimeLimitSeconds = 30,
            },
            new Question
            {
                Id = Guid.NewGuid(),
                QuizId = _quizId,
                SortOrder = 3,
                Text = "OSI von unten",
                DisplayKind = QuestionDisplayKind.Ordering,
                Option0 = "Physical",
                Option1 = "Data Link",
                Option2 = "Network",
                CorrectIndex = 0,
                TimeLimitSeconds = 40,
            });
        await db.SaveChangesAsync();
    }

    private AppDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={Path.Combine(_root, "test.db")}")
            .Options);
}

public class QuizExportPageTests
{
    [Fact]
    public async Task EditorList_OffersExport_AndDownloadIsJson()
    {
        await using var factory = new TrainArenaWebAppFactory();
        var client = factory.CreateClient();
        var html = await client.GetStringAsync("/Editor");
        Assert.Contains("Exportieren", html, StringComparison.Ordinal);
        Assert.Contains("Duplizieren", html, StringComparison.Ordinal);

        var res = await client.GetAsync("/Editor?handler=Export&id=11111111-1111-1111-1111-111111111111");
        res.EnsureSuccessStatusCode();
        Assert.Equal("application/json", res.Content.Headers.ContentType?.MediaType);
        Assert.EndsWith(".json", res.Content.Headers.ContentDisposition?.FileNameStar ?? res.Content.Headers.ContentDisposition?.FileName?.Trim('"'), StringComparison.Ordinal);
        using var doc = System.Text.Json.JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        Assert.True(doc.RootElement.GetProperty("questions").GetArrayLength() > 0);
    }
}
