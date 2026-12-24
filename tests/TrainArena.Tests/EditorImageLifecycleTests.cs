using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using TrainArena.Application;
using TrainArena.Data;
using TrainArena.Data.Entities;
using TrainArena.Images;
using TrainArena.Pages.Editor;

namespace TrainArena.Tests;

/// <summary>Image files and database saves stay consistent in the editor (#66).</summary>
public sealed class EditorImageLifecycleTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"ta-edit-{Guid.NewGuid():N}");
    private readonly string _dbPath;
    private readonly QuestionImageStore _images;
    private readonly FailingSaveInterceptor _failSave = new();
    private readonly Guid _quizId = Guid.NewGuid();

    public EditorImageLifecycleTests()
    {
        Directory.CreateDirectory(_root);
        _dbPath = Path.Combine(_root, "test.db");
        _images = new QuestionImageStore(_root, maxBytes: 1024 * 1024);
        using var db = CreateDb();
        db.Database.Migrate();
        db.Quizzes.Add(new Quiz { Id = _quizId, Title = "Q" });
        db.SaveChanges();
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task UpdateQuestion_ReplacingImage_DeletesOldFileAfterSave()
    {
        var questionId = await AddQuestionWithImageAsync();
        var oldPath = await ImagePathAsync(questionId);

        await using var db = CreateDb();
        await Page(db).OnPostUpdateQuestionAsync(
            _quizId, questionId, Form(Png("neu.png")));

        var newPath = await ImagePathAsync(questionId);
        Assert.NotEqual(oldPath, newPath);
        Assert.False(FileExists(oldPath));
        Assert.True(FileExists(newPath));
    }

    [Fact]
    public async Task UpdateQuestion_WhenSaveFails_KeepsOldImageAndRemovesNewFile()
    {
        var questionId = await AddQuestionWithImageAsync();
        var oldPath = await ImagePathAsync(questionId);
        var before = UploadedFiles();

        _failSave.Fail = true;
        await using (var db = CreateDb())
        {
            await Assert.ThrowsAnyAsync<Exception>(() => Page(db).OnPostUpdateQuestionAsync(
                _quizId, questionId, Form(Png("neu.png"))));
        }

        _failSave.Fail = false;
        Assert.Equal(oldPath, await ImagePathAsync(questionId));
        Assert.True(FileExists(oldPath));
        Assert.Equal(before, UploadedFiles());
    }

    [Fact]
    public async Task UpdateQuestion_RemoveImage_WhenSaveFails_KeepsImage()
    {
        var questionId = await AddQuestionWithImageAsync();
        var oldPath = await ImagePathAsync(questionId);

        _failSave.Fail = true;
        await using (var db = CreateDb())
        {
            await Assert.ThrowsAnyAsync<Exception>(() => Page(db).OnPostUpdateQuestionAsync(
                _quizId, questionId, Form(removeImage: true)));
        }

        _failSave.Fail = false;
        Assert.True(FileExists(oldPath));
    }

    [Fact]
    public async Task DeleteQuestion_WhenSaveFails_KeepsImage_OtherwiseDeletesIt()
    {
        var questionId = await AddQuestionWithImageAsync();
        var path = await ImagePathAsync(questionId);

        _failSave.Fail = true;
        await using (var db = CreateDb())
        {
            await Assert.ThrowsAnyAsync<Exception>(() => Page(db).OnPostDeleteQuestionAsync(_quizId, questionId));
        }

        _failSave.Fail = false;
        Assert.True(FileExists(path));

        await using (var db = CreateDb())
        {
            await Page(db).OnPostDeleteQuestionAsync(_quizId, questionId);
        }

        Assert.False(FileExists(path));
    }

    [Fact]
    public async Task AddQuestion_WhenSaveFails_LeavesNoOrphanFile()
    {
        _failSave.Fail = true;
        await using (var db = CreateDb())
        {
            await Assert.ThrowsAnyAsync<Exception>(() => Page(db).OnPostAddQuestionAsync(
                _quizId, Form(Png("bild.png"))));
        }

        _failSave.Fail = false;
        Assert.Empty(UploadedFiles());
    }

    [Fact]
    public async Task DeleteQuiz_DeletesImagesOfItsQuestions()
    {
        var questionId = await AddQuestionWithImageAsync();
        var path = await ImagePathAsync(questionId);

        await using (var db = CreateDb())
        {
            await new IndexModel(new QuizEditorService(db, _images, NullLogger<QuizEditorService>.Instance)).OnPostDeleteAsync(_quizId, CancellationToken.None);
        }

        Assert.False(FileExists(path));
    }

    private async Task<Guid> AddQuestionWithImageAsync()
    {
        await using (var db = CreateDb())
        {
            await Page(db).OnPostAddQuestionAsync(
                _quizId, Form(Png("bild.png")));
        }

        await using var read = CreateDb();
        var q = await read.Questions.SingleAsync(x => x.QuizId == _quizId);
        Assert.NotNull(q.ImagePath);
        return q.Id;
    }

    private async Task<string> ImagePathAsync(Guid questionId)
    {
        await using var db = CreateDb();
        return (await db.Questions.SingleAsync(q => q.Id == questionId)).ImagePath!;
    }

    private static QuestionFormModel Form(IFormFile? image = null, bool removeImage = false) => new()
    {
        Text = "Frage?",
        Option0 = "a",
        Option1 = "b",
        Image = image,
        RemoveImage = removeImage,
    };

    private EditModel Page(AppDbContext db) => new(new QuizEditorService(db, _images, NullLogger<QuizEditorService>.Instance));

    private AppDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={_dbPath}")
            .AddInterceptors(_failSave)
            .Options);

    private bool FileExists(string publicPath) =>
        File.Exists(Path.Combine(_images.UploadsPhysicalPath, Path.GetFileName(publicPath)));

    private string[] UploadedFiles() =>
        Directory.Exists(_images.UploadsPhysicalPath)
            ? Directory.GetFiles(_images.UploadsPhysicalPath).Order().ToArray()
            : [];

    private static IFormFile Png(string name)
    {
        byte[] bytes =
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
            0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
            0x08, 0x02, 0x00, 0x00, 0x00, 0x90, 0x77, 0x53,
            0xDE, 0x00, 0x00, 0x00, 0x0C, 0x49, 0x44, 0x41,
            0x54, 0x08, 0xD7, 0x63, 0xF8, 0xCF, 0xC0, 0x00,
            0x00, 0x00, 0x03, 0x00, 0x01, 0x00, 0x05, 0xFE,
            0xD4, 0xEF, 0x00, 0x00, 0x00, 0x00, 0x49, 0x45,
            0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82,
        ];
        return new FormFile(new MemoryStream(bytes), 0, bytes.Length, "image", name)
        {
            Headers = new HeaderDictionary(),
            ContentType = "image/png",
        };
    }

    private sealed class FailingSaveInterceptor : SaveChangesInterceptor
    {
        public bool Fail { get; set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default) =>
            Fail
                ? throw new DbUpdateException("simulated save failure")
                : base.SavingChangesAsync(eventData, result, cancellationToken);
    }
}
