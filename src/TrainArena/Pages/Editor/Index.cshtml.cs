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

    public async Task<IActionResult> OnPostDeleteAsync(Guid id)
    {
        await _editor.DeleteQuizAsync(id);
        return RedirectToPage();
    }
}
