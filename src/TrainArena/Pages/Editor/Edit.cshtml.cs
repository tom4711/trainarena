using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using TrainArena.Data;
using TrainArena.Data.Entities;

namespace TrainArena.Pages.Editor;

public sealed class EditModel : PageModel
{
    private readonly AppDbContext _db;
    private readonly QuestionImageStore _images;

    public EditModel(AppDbContext db, QuestionImageStore images)
    {
        _db = db;
        _images = images;
    }

    public Quiz? Quiz { get; private set; }
    public string? ErrorMessage { get; private set; }
    public string? InfoMessage { get; private set; }
    public Guid? EditingQuestionId { get; private set; }

    public async Task<IActionResult> OnGetAsync(Guid id, Guid? edit = null)
    {
        Quiz = await LoadAsync(id);
        if (Quiz is null)
        {
            return NotFound();
        }

        if (edit is Guid editId && Quiz.Questions.Any(q => q.Id == editId))
        {
            EditingQuestionId = editId;
        }

        return Page();
    }

    public async Task<IActionResult> OnPostSaveTitleAsync(Guid id, string title)
    {
        var quiz = await _db.Quizzes.FindAsync(id);
        if (quiz is null)
        {
            return NotFound();
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            ErrorMessage = "Titel ist Pflicht.";
            Quiz = await LoadAsync(id);
            return Page();
        }

        quiz.Title = title.Trim();
        await _db.SaveChangesAsync();
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostAddQuestionAsync(
        Guid id,
        string text,
        string? displayKind,
        string? option0,
        string? option1,
        string? option2,
        string? option3,
        string? option4,
        string? option5,
        int correctIndex,
        int timeLimitSeconds = 20,
        string? explanation = null,
        string? tags = null,
        int points = 0,
        IFormFile? image = null)
    {
        var quiz = await _db.Quizzes.FirstOrDefaultAsync(q => q.Id == id);
        if (quiz is null)
        {
            return NotFound();
        }

        var question = new Question { Id = Guid.NewGuid(), QuizId = id };
        var form = new QuestionForm(
            text, displayKind, [option0, option1, option2, option3, option4, option5],
            correctIndex, timeLimitSeconds, explanation, tags, points);

        var error = await ApplyQuestionFormAsync(question, form, image, removeImage: false);
        if (error is not null)
        {
            return await ShowErrorAsync(id, error, editingQuestionId: null);
        }

        var maxSort = await _db.Questions
            .Where(q => q.QuizId == id)
            .MaxAsync(q => (int?)q.SortOrder);
        question.SortOrder = maxSort is null ? 0 : maxSort.Value + 1;
        _db.Questions.Add(question);
        await _db.SaveChangesAsync();
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostUpdateQuestionAsync(
        Guid id,
        Guid questionId,
        string text,
        string? displayKind,
        string? option0,
        string? option1,
        string? option2,
        string? option3,
        string? option4,
        string? option5,
        int correctIndex,
        int timeLimitSeconds = 20,
        string? explanation = null,
        string? tags = null,
        int points = 0,
        IFormFile? image = null,
        bool removeImage = false)
    {
        var question = await _db.Questions.FirstOrDefaultAsync(q => q.Id == questionId && q.QuizId == id);
        if (question is null)
        {
            return NotFound();
        }

        var form = new QuestionForm(
            text, displayKind, [option0, option1, option2, option3, option4, option5],
            correctIndex, timeLimitSeconds, explanation, tags, points);

        var error = await ApplyQuestionFormAsync(question, form, image, removeImage);
        if (error is not null)
        {
            return await ShowErrorAsync(id, error, questionId);
        }

        await _db.SaveChangesAsync();
        return RedirectToPage(new { id });
    }

    /// <summary>Form fields shared by the add and update question handlers.</summary>
    private sealed record QuestionForm(
        string Text,
        string? DisplayKind,
        string?[] RawOptions,
        int CorrectIndex,
        int TimeLimitSeconds,
        string? Explanation,
        string? Tags,
        int Points);

    /// <summary>
    /// Shared path for adding and updating a question: validates the form, handles the
    /// image (upload replaces, <paramref name="removeImage"/> clears) and copies all fields
    /// onto <paramref name="question"/>. Returns an error message and leaves the question
    /// untouched when validation or the image upload fails.
    /// </summary>
    private async Task<string?> ApplyQuestionFormAsync(
        Question question,
        QuestionForm form,
        IFormFile? image,
        bool removeImage)
    {
        var kind = string.Equals(form.DisplayKind, "TrueFalse", StringComparison.OrdinalIgnoreCase)
            ? QuestionDisplayKind.TrueFalse
            : QuestionDisplayKind.Mc;

        string?[] raw = kind == QuestionDisplayKind.TrueFalse
            ? [QuizRules.TrueLabel, QuizRules.FalseLabel, "", "", "", ""]
            : form.RawOptions;
        var options = QuizRules.CollectOptions(raw);

        var error = QuizRules.ValidateQuestion(form.Text, options, form.CorrectIndex, kind);
        if (error is not null)
        {
            return error;
        }

        if (removeImage)
        {
            _images.TryDelete(question.ImagePath);
            question.ImagePath = null;
        }
        else if (image is { Length: > 0 })
        {
            try
            {
                await using var stream = image.OpenReadStream();
                var newPath = await _images.SaveAsync(stream, image.FileName, image.ContentType);
                _images.TryDelete(question.ImagePath);
                question.ImagePath = newPath;
            }
            catch (InvalidOperationException ex)
            {
                return ex.Message;
            }
        }

        question.Text = form.Text.Trim();
        question.DisplayKind = kind;
        question.CorrectIndex = form.CorrectIndex;
        question.TimeLimitSeconds = form.TimeLimitSeconds <= 0 ? 20 : form.TimeLimitSeconds;

        var explanation = string.IsNullOrWhiteSpace(form.Explanation) ? null : form.Explanation.Trim();
        question.Explanation = explanation is { Length: > 2000 } ? explanation[..2000] : explanation;

        var tagStorage = QuestionTags.NormalizeStorage(form.Tags);
        question.Tags = string.IsNullOrEmpty(tagStorage) ? null : tagStorage;
        question.Points = form.Points < 0 ? 0 : form.Points;
        QuizRules.ApplyOptions(question, options);
        return null;
    }

    private async Task<IActionResult> ShowErrorAsync(Guid id, string error, Guid? editingQuestionId)
    {
        ErrorMessage = error;
        EditingQuestionId = editingQuestionId;
        Quiz = await LoadAsync(id);
        return Page();
    }

    public async Task<IActionResult> OnPostDeleteQuestionAsync(Guid id, Guid questionId)
    {
        var question = await _db.Questions.FirstOrDefaultAsync(q => q.Id == questionId && q.QuizId == id);
        if (question is not null)
        {
            _images.TryDelete(question.ImagePath);
            _db.Questions.Remove(question);
            await _db.SaveChangesAsync();
        }

        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostImportAsync(Guid id, IFormFile? file)
    {
        var quiz = await _db.Quizzes.Include(q => q.Questions).FirstOrDefaultAsync(q => q.Id == id);
        if (quiz is null)
        {
            return NotFound();
        }

        if (file is null || file.Length == 0)
        {
            ErrorMessage = "Bitte eine CSV- oder JSON-Datei wählen.";
            Quiz = quiz;
            return Page();
        }

        string content;
        using (var reader = new StreamReader(file.OpenReadStream()))
        {
            content = await reader.ReadToEndAsync();
        }

        var parsed = QuizImport.ParseFile(file.FileName, content);
        if (parsed.Questions.Count == 0)
        {
            ErrorMessage = parsed.Errors.Count > 0
                ? string.Join(" ", parsed.Errors)
                : "Keine Fragen importiert.";
            Quiz = quiz;
            return Page();
        }

        var sort = quiz.Questions.Count == 0 ? 0 : quiz.Questions.Max(q => q.SortOrder) + 1;
        foreach (var q in parsed.Questions)
        {
            string? imagePath = null;
            if (q.Image is not null)
            {
                try
                {
                    await using var ms = new MemoryStream(q.Image.Bytes);
                    imagePath = await _images.SaveAsync(ms, q.Image.FileName, q.Image.ContentType);
                }
                catch (InvalidOperationException ex)
                {
                    ErrorMessage = $"Bild bei „{q.Text}“: {ex.Message}";
                    Quiz = await LoadAsync(id);
                    return Page();
                }
            }

            // Must use DbSet.Add (like AddQuestion): navigation Add + client Guid keys
            // makes EF issue UPDATE for non-existent rows → DbUpdateConcurrencyException / HTTP 500.
            _db.Questions.Add(QuizImport.ToEntity(q, id, sort++, imagePath));
        }

        await _db.SaveChangesAsync();
        InfoMessage = $"{parsed.Questions.Count} Fragen importiert."
            + (parsed.Errors.Count > 0 ? $" ({parsed.Errors.Count} Einträge übersprungen.)" : "");
        Quiz = await LoadAsync(id);
        return Page();
    }

    private Task<Quiz?> LoadAsync(Guid id) =>
        _db.Quizzes
            .AsNoTracking()
            .Include(q => q.Questions)
            .FirstOrDefaultAsync(q => q.Id == id);
}
