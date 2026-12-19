using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TrainArena.Application;
using TrainArena.Data.Entities;

namespace TrainArena.Pages.Editor;

/// <summary>Quiz list: binds the forms and delegates to <see cref="QuizEditorService"/>.</summary>
public sealed class IndexModel : PageModel
{
    private readonly QuizEditorService _editor;

    public IndexModel(QuizEditorService editor) => _editor = editor;

    public IList<Quiz> Quizzes { get; private set; } = new List<Quiz>();

    public async Task OnGetAsync()
    {
        Quizzes = await _editor.ListQuizzesAsync();
    }

    public async Task<IActionResult> OnPostCreateAsync(string title)
    {
        var (id, error) = await _editor.CreateQuizAsync(title);
        if (error is not null)
        {
            ModelState.AddModelError(string.Empty, error);
            await OnGetAsync();
            return Page();
        }

        return RedirectToPage("Edit", new { id });
    }

    /// <summary>Download the quiz as a JSON quiz pack (re-importable).</summary>
    public async Task<IActionResult> OnGetExportAsync(Guid id)
    {
        var export = await _editor.ExportQuizAsync(id);
        if (export is null)
        {
            return NotFound();
        }

        var (fileName, json) = export.Value;
        return File(System.Text.Encoding.UTF8.GetBytes(json), "application/json; charset=utf-8", fileName);
    }

    public async Task<IActionResult> OnPostDuplicateAsync(Guid id)
    {
        var copyId = await _editor.DuplicateQuizAsync(id);
        return copyId is null ? NotFound() : RedirectToPage("Edit", new { id = copyId });
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id)
    {
        await _editor.DeleteQuizAsync(id);
        return RedirectToPage();
    }
}
