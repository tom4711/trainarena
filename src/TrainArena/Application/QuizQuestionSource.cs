using Microsoft.EntityFrameworkCore;
using TrainArena.Data;
using TrainArena.Game;

namespace TrainArena.Application;

/// <summary>Loads the runtime questions for a new room.</summary>
public interface IQuizQuestionSource
{
    /// <summary>
    /// Questions of <paramref name="quizId"/> in sort order, filtered by <paramref name="tags"/> when any
    /// are given. Returns an error when the quiz is missing/empty or no question matches.
    /// </summary>
    Task<Result<IReadOnlyList<QuizQuestion>>> LoadForRoomAsync(
        Guid quizId,
        IReadOnlyList<string> tags,
        CancellationToken ct = default);
}

/// <summary>EF Core implementation; opens its own scope so it can be used from singletons.</summary>
public sealed class EfQuizQuestionSource : IQuizQuestionSource
{
    private readonly IServiceScopeFactory _scopeFactory;

    public EfQuizQuestionSource(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<Result<IReadOnlyList<QuizQuestion>>> LoadForRoomAsync(
        Guid quizId,
        IReadOnlyList<string> tags,
        CancellationToken ct = default)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var quiz = await db.Quizzes
            .AsNoTracking()
            .Include(q => q.Questions)
            .FirstOrDefaultAsync(q => q.Id == quizId, ct);

        if (quiz is null || quiz.Questions.Count == 0)
        {
            return GameError.QuizNotFoundOrEmpty;
        }

        var selected = quiz.Questions
            .OrderBy(q => q.SortOrder)
            .Where(q => tags.Count == 0 || QuestionTags.MatchesAny(q.Tags, tags))
            .ToList();

        if (selected.Count == 0)
        {
            return GameError.NoQuestionsForTags;
        }

        if (selected.Any(q => !QuizQuestionMapper.HasValidEstimate(q)))
        {
            return GameError.InvalidEstimateQuestion;
        }

        var questions = selected.Select(QuizQuestionMapper.FromEntity).ToList();

        return Result.Ok<IReadOnlyList<QuizQuestion>>(questions);
    }
}
