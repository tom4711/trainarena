using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TrainArena.Application;

namespace TrainArena.Pages.Editor;

/// <summary>Quiz list: binds the forms and delegates to <see cref="QuizEditorService"/>.</summary>
public sealed class IndexModel : PageModel
{
    private readonly QuizEditorService _editor;

    public IndexModel(QuizEditorService editor) => _editor = editor;

    public IReadOnlyList<QuizListItem> Quizzes { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        Quizzes = await _editor.ListQuizzesAsync(ct);
    }

    public async Task<IActionResult> OnPostCreateAsync(string title, CancellationToken ct)
    {
        var (id, error) = await _editor.CreateQuizAsync(title, ct);
        if (error is not null)
        {
            ModelState.AddModelError(string.Empty, error);
            await OnGetAsync(ct);
            return Page();
        }

        return RedirectToPage("Edit", new { id });
    }

    /// <summary>Download the quiz as a JSON quiz pack (re-importable).</summary>
    public async Task<IActionResult> OnGetExportAsync(Guid id, CancellationToken ct)
    {
        var export = await _editor.ExportQuizAsync(id, ct);
        if (export is null)
        {
            return NotFound();
        }

        var (fileName, json) = export.Value;
        return File(System.Text.Encoding.UTF8.GetBytes(json), "application/json; charset=utf-8", fileName);
    }

    public async Task<IActionResult> OnPostDuplicateAsync(Guid id, CancellationToken ct)
    {
        var copyId = await _editor.DuplicateQuizAsync(id, ct);
        return copyId is null ? NotFound() : RedirectToPage("Edit", new { id = copyId });
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id, CancellationToken ct)
    {
        await _editor.DeleteQuizAsync(id, ct);
        return RedirectToPage();
    }
}
