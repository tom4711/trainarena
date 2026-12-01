using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using TrainArena.Data;
using TrainArena.Data.Entities;

namespace TrainArena.Pages.Editor;

public sealed class IndexModel : PageModel
{
    private readonly AppDbContext _db;
    private readonly QuestionImageStore _images;

    public IndexModel(AppDbContext db, QuestionImageStore images)
    {
        _db = db;
        _images = images;
    }

    public IList<Quiz> Quizzes { get; private set; } = new List<Quiz>();

    public async Task OnGetAsync()
    {
        Quizzes = await _db.Quizzes
            .AsNoTracking()
            .Include(q => q.Questions)
            .OrderBy(q => q.Title)
            .ToListAsync();
    }

    public async Task<IActionResult> OnPostCreateAsync(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            ModelState.AddModelError(string.Empty, "Titel ist Pflicht.");
            await OnGetAsync();
            return Page();
        }

        var quiz = new Quiz
        {
            Id = Guid.NewGuid(),
            Title = title.Trim()
        };
        _db.Quizzes.Add(quiz);
        await _db.SaveChangesAsync();
        return RedirectToPage("Edit", new { id = quiz.Id });
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id)
    {
        var quiz = await _db.Quizzes.FindAsync(id);
        if (quiz is not null)
        {
            // Questions are removed by cascade; their image files are deleted after the save
            // succeeded, so nothing is orphaned and a failed delete keeps the images.
            var imagePaths = await _db.Questions
                .Where(q => q.QuizId == id && q.ImagePath != null)
                .Select(q => q.ImagePath!)
                .ToListAsync();
            _db.Quizzes.Remove(quiz);
            await _db.SaveChangesAsync();
            foreach (var path in imagePaths)
            {
                _images.TryDelete(path);
            }
        }

        return RedirectToPage();
    }
}
