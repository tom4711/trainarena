using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TrainArena.Application;
using TrainArena.Data;
using TrainArena.Data.Entities;
using TrainArena.Import;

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

    /// <summary>Fields of the "add question" form: empty, or what was typed when saving failed.</summary>
    public QuestionFormModel NewQuestion { get; private set; } = new();

    private QuestionFormModel? _submittedEdit;

    /// <summary>Fields of the edit form: the stored question, or what was typed when saving failed.</summary>
    public QuestionFormModel FormFor(Question question)
    {
        ArgumentNullException.ThrowIfNull(question);
        var form = _submittedEdit ?? QuestionFormModel.From(question);
        form.QuestionId = question.Id;
        form.Number = question.SortOrder + 1;
        form.ImagePath = question.ImagePath;
        return form;
    }

    public async Task<IActionResult> OnGetAsync(Guid id, Guid? edit = null, CancellationToken ct = default)
    {
        Quiz = await _editor.LoadQuizAsync(id, ct);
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

    public async Task<IActionResult> OnPostSaveTitleAsync(Guid id, string title, CancellationToken ct)
    {
        var result = await _editor.RenameQuizAsync(id, title, ct);
        return await ToResponseAsync(id, result, editingQuestionId: null, ct);
    }

    public async Task<IActionResult> OnPostAddQuestionAsync(
        Guid id,
        [FromForm(Name = "")] QuestionFormModel form,
        CancellationToken ct = default)
    {
        NewQuestion = form;
        await using var upload = OpenUpload(form.Image);
        var result = await _editor.AddQuestionAsync(id, form.ToInput(), upload?.Image, ct);
        return await ToResponseAsync(id, result, editingQuestionId: null, ct);
    }

    public async Task<IActionResult> OnPostUpdateQuestionAsync(
        Guid id,
        Guid questionId,
        [FromForm(Name = "")] QuestionFormModel form,
        CancellationToken ct = default)
    {
        _submittedEdit = form;
        await using var upload = OpenUpload(form.Image);
        var result = await _editor.UpdateQuestionAsync(id, questionId, form.ToInput(), upload?.Image, form.RemoveImage, ct);
        return await ToResponseAsync(id, result, questionId, ct);
    }

    public async Task<IActionResult> OnPostDeleteQuestionAsync(Guid id, Guid questionId, CancellationToken ct = default)
    {
        await _editor.DeleteQuestionAsync(id, questionId, ct);
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostImportAsync(Guid id, IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            Quiz = await _editor.LoadQuizAsync(id, ct);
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
            await file.CopyToAsync(buffer, ct);
            content = QuizImport.Decode(buffer.ToArray());
        }

        var result = await _editor.ImportAsync(id, file.FileName, content, ct);
        if (result.NotFound)
        {
            return NotFound();
        }

        // The import stays on the page (with the result message) instead of redirecting.
        ErrorMessage = result.Error;
        InfoMessage = result.Info;
        Quiz = await _editor.LoadQuizAsync(id, ct);
        return Page();
    }

    /// <summary>Not found → 404; error → page with message; success → redirect (PRG).</summary>
    private async Task<IActionResult> ToResponseAsync(Guid id, EditorResult result, Guid? editingQuestionId, CancellationToken ct)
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
        Quiz = await _editor.LoadQuizAsync(id, ct);
        return Page();
    }

    private static OpenedUpload? OpenUpload(IFormFile? file) =>
        file is { Length: > 0 }
            ? new OpenedUpload(new ImageUpload(file.OpenReadStream()))
            : null;

    /// <summary>Keeps the upload stream open for the request and disposes it afterwards.</summary>
    private sealed class OpenedUpload(ImageUpload image) : IAsyncDisposable
    {
        public ImageUpload Image { get; } = image;

        public ValueTask DisposeAsync() => Image.Content.DisposeAsync();
    }
}
