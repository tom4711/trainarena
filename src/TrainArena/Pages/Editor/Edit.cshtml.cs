using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TrainArena.Application;
using TrainArena.Data;
using TrainArena.Data.Entities;

namespace TrainArena.Pages.Editor;

/// <summary>Quiz editor page: binds the forms and delegates to <see cref="QuizEditorService"/>.</summary>
public sealed class EditModel : PageModel
{
    private readonly QuizEditorService _editor;

    public EditModel(QuizEditorService editor)
    {
        _editor = editor;
    }

    public Quiz? Quiz { get; private set; }
    public string? ErrorMessage { get; private set; }
    public string? InfoMessage { get; private set; }
    public Guid? EditingQuestionId { get; private set; }

    public async Task<IActionResult> OnGetAsync(Guid id, Guid? edit = null)
    {
        Quiz = await _editor.LoadQuizAsync(id);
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
        var result = await _editor.RenameQuizAsync(id, title);
        return await ToResponseAsync(id, result, editingQuestionId: null);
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
        IFormFile? image = null,
        int[]? correctIndexes = null,
        bool ignoreCase = false)
    {
        var input = new QuestionInput(
            text, displayKind, [option0, option1, option2, option3, option4, option5],
            correctIndex, timeLimitSeconds, explanation, tags, points, correctIndexes, ignoreCase);

        await using var upload = OpenUpload(image);
        var result = await _editor.AddQuestionAsync(id, input, upload?.Image);
        return await ToResponseAsync(id, result, editingQuestionId: null);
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
        bool removeImage = false,
        int[]? correctIndexes = null,
        bool ignoreCase = false)
    {
        var input = new QuestionInput(
            text, displayKind, [option0, option1, option2, option3, option4, option5],
            correctIndex, timeLimitSeconds, explanation, tags, points, correctIndexes, ignoreCase);

        await using var upload = OpenUpload(image);
        var result = await _editor.UpdateQuestionAsync(id, questionId, input, upload?.Image, removeImage);
        return await ToResponseAsync(id, result, questionId);
    }

    public async Task<IActionResult> OnPostDeleteQuestionAsync(Guid id, Guid questionId)
    {
        await _editor.DeleteQuestionAsync(id, questionId);
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostImportAsync(Guid id, IFormFile? file)
    {
        if (file is null || file.Length == 0)
        {
            Quiz = await _editor.LoadQuizAsync(id);
            if (Quiz is null)
            {
                return NotFound();
            }

            ErrorMessage = "Bitte eine CSV- oder JSON-Datei wählen.";
            return Page();
        }

        string content;
        using (var buffer = new MemoryStream())
        {
            await file.CopyToAsync(buffer);
            content = QuizImport.Decode(buffer.ToArray());
        }

        var result = await _editor.ImportAsync(id, file.FileName, content);
        if (result.NotFound)
        {
            return NotFound();
        }

        // The import stays on the page (with the result message) instead of redirecting.
        ErrorMessage = result.Error;
        InfoMessage = result.Info;
        Quiz = await _editor.LoadQuizAsync(id);
        return Page();
    }

    /// <summary>Not found → 404; error → page with message; success → redirect (PRG).</summary>
    private async Task<IActionResult> ToResponseAsync(Guid id, EditorResult result, Guid? editingQuestionId)
    {
        if (result.NotFound)
        {
            return NotFound();
        }

        if (result.Error is null)
        {
            return RedirectToPage(new { id });
        }

        ErrorMessage = result.Error;
        EditingQuestionId = editingQuestionId;
        Quiz = await _editor.LoadQuizAsync(id);
        return Page();
    }

    private static OpenedUpload? OpenUpload(IFormFile? file) =>
        file is { Length: > 0 }
            ? new OpenedUpload(new ImageUpload(file.OpenReadStream(), file.FileName, file.ContentType))
            : null;

    /// <summary>Keeps the upload stream open for the request and disposes it afterwards.</summary>
    private sealed class OpenedUpload(ImageUpload image) : IAsyncDisposable
    {
        public ImageUpload Image { get; } = image;

        public ValueTask DisposeAsync() => Image.Content.DisposeAsync();
    }
}
