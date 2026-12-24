using Microsoft.EntityFrameworkCore;
using TrainArena.Data;
using TrainArena.Data.Entities;
using TrainArena.Images;
using TrainArena.Import;

namespace TrainArena.Application;

/// <summary>A quiz as lists show it.</summary>
public sealed record QuizListItem(Guid Id, string Title, int QuestionCount, IReadOnlyList<string> Tags);

/// <summary>An uploaded image file.</summary>
public sealed record ImageUpload(Stream Content);

/// <summary>Outcome of an editor command: done, the quiz/question does not exist, or a user-facing error.</summary>
public sealed record EditorResult(bool NotFound = false, string? Error = null, string? Info = null)
{
    public static readonly EditorResult Ok = new();
    public static readonly EditorResult Missing = new(NotFound: true);
    public static EditorResult Fail(string error) => new(Error: error);
}

/// <summary>
/// Use cases of the quiz editor (#64): create, rename and delete quizzes; add, update, delete and
/// import questions. Owns the persistence and keeps image files consistent with the database: new
/// files are written before the save and removed again if it fails; replaced files are deleted only
/// after the save succeeded (#66). Writing several files is therefore not cancelled half-way.
/// </summary>
public sealed partial class QuizEditorService
{
    private readonly AppDbContext _db;
    private readonly QuestionImageStore _images;
    private readonly ILogger<QuizEditorService> _logger;

    public QuizEditorService(AppDbContext db, QuestionImageStore images, ILogger<QuizEditorService> logger)
    {
        _db = db;
        _images = images;
        _logger = logger;
    }

    // ── Quizzes ───────────────────────────────────────────────────────────

    /// <summary>All quizzes with question count and tags, by title. Loads no question texts.</summary>
    public async Task<IReadOnlyList<QuizListItem>> ListQuizzesAsync(CancellationToken ct = default)
    {
        var rows = await _db.Quizzes
            .AsNoTracking()
            .OrderBy(q => q.Title)
            .Select(q => new
            {
                q.Id,
                q.Title,
                QuestionCount = q.Questions.Count,
                Tags = q.Questions.Where(x => x.Tags != null).Select(x => x.Tags!).ToList(),
            })
            .ToListAsync(ct);
        return [.. rows.Select(q => new QuizListItem(q.Id, q.Title, q.QuestionCount, QuestionTags.Merge(q.Tags)))];
    }

    /// <summary>Tags of all questions of a quiz, or null if it does not exist.</summary>
    public async Task<IReadOnlyList<string>?> ListTagsAsync(Guid quizId, CancellationToken ct = default)
    {
        var stored = await _db.Quizzes
            .AsNoTracking()
            .Where(q => q.Id == quizId)
            .Select(q => q.Questions.Where(x => x.Tags != null).Select(x => x.Tags!).ToList())
            .FirstOrDefaultAsync(ct);
        return stored is null ? null : QuestionTags.Merge(stored);
    }

    public Task<Quiz?> LoadQuizAsync(Guid id, CancellationToken ct = default) =>
        _db.Quizzes
            .AsNoTracking()
            .Include(q => q.Questions)
            .FirstOrDefaultAsync(q => q.Id == id, ct);

    public async Task<(Guid? Id, string? Error)> CreateQuizAsync(string? title, CancellationToken ct = default)
    {
        if (QuizRules.ValidateTitle(title) is { } error)
        {
            return (null, error);
        }

        var quiz = new Quiz { Id = Guid.NewGuid(), Title = title!.Trim() };
        _db.Quizzes.Add(quiz);
        await _db.SaveChangesAsync(ct);
        return (quiz.Id, null);
    }

    public async Task<EditorResult> RenameQuizAsync(Guid id, string? title, CancellationToken ct = default)
    {
        var quiz = await _db.Quizzes.FindAsync([id], ct);
        if (quiz is null)
        {
            return EditorResult.Missing;
        }

        if (QuizRules.ValidateTitle(title) is { } error)
        {
            return EditorResult.Fail(error);
        }

        quiz.Title = title!.Trim();
        await _db.SaveChangesAsync(ct);
        return EditorResult.Ok;
    }

    /// <summary>Delete a quiz; its questions go by cascade, their images after the save.</summary>
    public async Task DeleteQuizAsync(Guid id, CancellationToken ct = default)
    {
        var quiz = await _db.Quizzes.FindAsync([id], ct);
        if (quiz is null)
        {
            return;
        }

        var images = new ImageChanges();
        var paths = await _db.Questions
            .Where(q => q.QuizId == id && q.ImagePath != null)
            .Select(q => q.ImagePath!)
            .ToListAsync(ct);
        paths.ForEach(images.MarkObsolete);
        _db.Quizzes.Remove(quiz);
        await SaveWithImagesAsync(images, ct);
        LogQuizDeleted(id);
    }

    /// <summary>The quiz as a JSON quiz pack (same format as the import), or null if it does not exist.</summary>
    public async Task<(string FileName, string Json)?> ExportQuizAsync(Guid id, CancellationToken ct = default)
    {
        var quiz = await LoadQuizAsync(id, ct);
        if (quiz is null)
        {
            return null;
        }

        return (QuizJsonExport.FileName(quiz.Title), QuizJsonExport.Export(quiz, _images.TryRead));
    }

    /// <summary>
    /// Copy a quiz with all questions as "… (Kopie)". Images are copied to new files, because
    /// deleting one quiz deletes its image files.
    /// </summary>
    public async Task<Guid?> DuplicateQuizAsync(Guid id, CancellationToken ct = default)
    {
        var source = await LoadQuizAsync(id, ct);
        if (source is null)
        {
            return null;
        }

        var copy = new Quiz { Id = Guid.NewGuid(), Title = CopyTitle(source.Title) };
        _db.Quizzes.Add(copy);
        var images = new ImageChanges();
        foreach (var q in source.Questions.OrderBy(q => q.SortOrder))
        {
            string? imagePath = null;
            var stored = _images.TryRead(q.ImagePath);
            if (stored is not null)
            {
                await using var ms = new MemoryStream(stored.Bytes);
                imagePath = await _images.SaveAsync(ms, CancellationToken.None);
                images.Written.Add(imagePath);
            }

            _db.Questions.Add(new Question
            {
                Id = Guid.NewGuid(),
                QuizId = copy.Id,
                Text = q.Text,
                Option0 = q.Option0,
                Option1 = q.Option1,
                Option2 = q.Option2,
                Option3 = q.Option3,
                Option4 = q.Option4,
                Option5 = q.Option5,
                DisplayKind = q.DisplayKind,
                CorrectIndex = q.CorrectIndex,
                CorrectIndexes = q.CorrectIndexes,
                TimeLimitSeconds = q.TimeLimitSeconds,
                SortOrder = q.SortOrder,
                ImagePath = imagePath,
                Explanation = q.Explanation,
                Tags = q.Tags,
                Points = q.Points,
                IgnoreCase = q.IgnoreCase,
            });
        }

        await SaveWithImagesAsync(images, ct);
        return copy.Id;
    }

    private static string CopyTitle(string title)
    {
        const string suffix = " (Kopie)";
        var room = QuizRules.MaxTitleLength - suffix.Length;
        return (title.Length > room ? title[..room].TrimEnd() : title) + suffix;
    }

    // ── Questions ─────────────────────────────────────────────────────────

    public async Task<EditorResult> AddQuestionAsync(Guid quizId, QuestionInput input, ImageUpload? image, CancellationToken ct = default)
    {
        if (!await _db.Quizzes.AnyAsync(q => q.Id == quizId, ct))
        {
            return EditorResult.Missing;
        }

        var question = new Question { Id = Guid.NewGuid(), QuizId = quizId };
        var images = new ImageChanges();
        var error = await ApplyInputAsync(question, input, image, removeImage: false, images, ct);
        if (error is not null)
        {
            return EditorResult.Fail(error);
        }

        await SaveWithImagesAsync(images, ct, async () =>
        {
            var maxSort = await _db.Questions
                .Where(q => q.QuizId == quizId)
                .MaxAsync(q => (int?)q.SortOrder, ct);
            question.SortOrder = maxSort is null ? 0 : maxSort.Value + 1;
            _db.Questions.Add(question);
        });
        return EditorResult.Ok;
    }

    public async Task<EditorResult> UpdateQuestionAsync(
        Guid quizId,
        Guid questionId,
        QuestionInput input,
        ImageUpload? image,
        bool removeImage,
        CancellationToken ct = default)
    {
        var question = await _db.Questions.FirstOrDefaultAsync(q => q.Id == questionId && q.QuizId == quizId, ct);
        if (question is null)
        {
            return EditorResult.Missing;
        }

        var images = new ImageChanges();
        var error = await ApplyInputAsync(question, input, image, removeImage, images, ct);
        if (error is not null)
        {
            return EditorResult.Fail(error);
        }

        await SaveWithImagesAsync(images, ct);
        return EditorResult.Ok;
    }

    public async Task DeleteQuestionAsync(Guid quizId, Guid questionId, CancellationToken ct = default)
    {
        var question = await _db.Questions.FirstOrDefaultAsync(q => q.Id == questionId && q.QuizId == quizId, ct);
        if (question is null)
        {
            return;
        }

        // Delete the file only after the row is gone, so a failed save keeps the image.
        var images = new ImageChanges();
        images.MarkObsolete(question.ImagePath);
        _db.Questions.Remove(question);
        await SaveWithImagesAsync(images, ct);
    }

    /// <summary>Import questions from a CSV or JSON file; all or nothing.</summary>
    public async Task<EditorResult> ImportAsync(Guid quizId, string fileName, string content, CancellationToken ct = default)
    {
        var quiz = await _db.Quizzes.Include(q => q.Questions).FirstOrDefaultAsync(q => q.Id == quizId, ct);
        if (quiz is null)
        {
            return EditorResult.Missing;
        }

        var parsed = QuizImport.ParseFile(fileName, content);
        if (parsed.Questions.Count == 0)
        {
            return EditorResult.Fail(parsed.Errors.Count > 0
                ? string.Join(" ", parsed.Errors)
                : "Keine Fragen importiert.");
        }

        var sort = quiz.Questions.Count == 0 ? 0 : quiz.Questions.Max(q => q.SortOrder) + 1;
        var images = new ImageChanges();
        foreach (var q in parsed.Questions)
        {
            string? imagePath = null;
            if (q.Image is not null)
            {
                try
                {
                    await using var ms = new MemoryStream(q.Image.Bytes);
                    imagePath = await _images.SaveAsync(ms, CancellationToken.None);
                    images.Written.Add(imagePath);
                }
                catch (ImageRejectedException ex)
                {
                    // Nothing is saved for this import, so drop the images written so far.
                    DeleteImages(images.Written);
                    _db.ChangeTracker.Clear();
                    return EditorResult.Fail($"Bild bei „{q.Draft.Text}“: {ex.Message}");
                }
            }

            // Must use DbSet.Add (like AddQuestion): navigation Add + client Guid keys
            // makes EF issue UPDATE for non-existent rows → DbUpdateConcurrencyException / HTTP 500.
            var question = new Question { Id = Guid.NewGuid(), QuizId = quizId, SortOrder = sort++, ImagePath = imagePath };
            q.Draft.ApplyTo(question);
            _db.Questions.Add(question);
        }

        await SaveWithImagesAsync(images, ct);
        LogImported(quizId, parsed.Questions.Count, parsed.Errors.Count);
        var info = $"{parsed.Questions.Count} Fragen importiert."
            + SkippedInfo(parsed.Errors);
        return new EditorResult(Info: info);
    }

    /// <summary>Says how many entries were skipped and why, for the first few.</summary>
    private static string SkippedInfo(IReadOnlyList<string> errors)
    {
        const int shown = 3;
        if (errors.Count == 0)
        {
            return "";
        }

        var more = errors.Count > shown ? " …" : "";
        return $" ({errors.Count} Einträge übersprungen.) {string.Join(" ", errors.Take(shown))}{more}";
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    /// <summary>
    /// Validates the input, handles the image (upload replaces, <paramref name="removeImage"/>
    /// clears) and copies all fields onto <paramref name="question"/>. Returns an error message and
    /// leaves the question untouched when validation or the image upload fails. Files are only
    /// recorded in <paramref name="images"/>; <see cref="SaveWithImagesAsync"/> deletes them.
    /// </summary>
    private async Task<string?> ApplyInputAsync(
        Question question,
        QuestionInput input,
        ImageUpload? image,
        bool removeImage,
        ImageChanges images,
        CancellationToken ct)
    {
        if (!QuestionDraft.TryCreate(input, out var draft, out var error))
        {
            return error;
        }

        if (removeImage)
        {
            images.MarkObsolete(question.ImagePath);
            question.ImagePath = null;
        }
        else if (image is not null)
        {
            try
            {
                var newPath = await _images.SaveAsync(image.Content, ct);
                images.Written.Add(newPath);
                images.MarkObsolete(question.ImagePath);
                question.ImagePath = newPath;
            }
            catch (ImageRejectedException ex)
            {
                return ex.Message;
            }
        }

        draft.ApplyTo(question);
        return null;
    }

    /// <summary>
    /// Run <paramref name="beforeSave"/> and save. If anything fails, the files written for this
    /// request are removed again (no orphans) and the old files stay (no lost images); on success the
    /// replaced files are deleted.
    /// </summary>
    private async Task SaveWithImagesAsync(ImageChanges images, CancellationToken ct, Func<Task>? beforeSave = null)
    {
        try
        {
            if (beforeSave is not null)
            {
                await beforeSave();
            }

            await _db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            LogSaveFailed(ex, images.Written.Count);
            DeleteImages(images.Written);
            throw;
        }

        DeleteImages(images.Obsolete);
    }

    private void DeleteImages(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            _images.TryDelete(path);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Quiz {QuizId} deleted")]
    private partial void LogQuizDeleted(Guid quizId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Quiz {QuizId}: {QuestionCount} questions imported, {SkippedCount} skipped")]
    private partial void LogImported(Guid quizId, int questionCount, int skippedCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Saving the quiz failed, removing {FileCount} new image files")]
    private partial void LogSaveFailed(Exception exception, int fileCount);

    /// <summary>Image files touched by one editor command.</summary>
    private sealed class ImageChanges
    {
        public List<string> Written { get; } = [];
        public List<string> Obsolete { get; } = [];

        public void MarkObsolete(string? path)
        {
            if (!string.IsNullOrWhiteSpace(path))
            {
                Obsolete.Add(path);
            }
        }
    }
}
