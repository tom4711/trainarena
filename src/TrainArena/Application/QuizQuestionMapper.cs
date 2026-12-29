using TrainArena.Data;
using TrainArena.Data.Entities;
using TrainArena.Game;

namespace TrainArena.Application;

/// <summary>
/// Maps persisted questions into runtime <see cref="QuizQuestion"/> values, so neither the game rules
/// nor the database code know each other.
/// </summary>
public static class QuizQuestionMapper
{
    public static QuizQuestion FromEntity(Question q)
    {
        ArgumentNullException.ThrowIfNull(q);
        var kind = ToKind(q.DisplayKind);
        var correct = QuizRules.CorrectOptions(q);
        if (kind == QuestionKind.Estimate)
        {
            RequireEstimate(q);
        }

        return new QuizQuestion
        {
            Text = q.Text,
            // Ordering: stored in the right order, the room shuffles it (GameSession.SetQuestions).
            Options = QuestionTypes.For(q.DisplayKind).HasOptions ? [.. QuizRules.GetFilledOptions(q)] : [],
            CorrectIndex = correct.Count > 0 ? correct[0] : -1,
            IgnoreCase = QuestionTypes.For(q.DisplayKind).HasIgnoreCase && q.IgnoreCase,
            Kind = kind,
            CorrectIndexes = correct,
            EstimateTarget = q.EstimateTarget ?? 0,
            EstimateTolerance = q.EstimateTolerance ?? 0,
            EstimateUnit = QuizRules.NormalizeEstimateUnit(q.EstimateUnit),
            TimeLimitSeconds = QuizRules.NormalizeTimeLimit(q.TimeLimitSeconds),
            ImageUrl = string.IsNullOrWhiteSpace(q.ImagePath) ? null : q.ImagePath,
            Explanation = QuizRules.NormalizeExplanation(q.Explanation),
            Tags = QuestionTags.Parse(q.Tags),
            Points = QuizRules.NormalizePoints(q.Points),
        };
    }

    private static QuestionKind ToKind(QuestionDisplayKind kind) => kind switch
    {
        QuestionDisplayKind.Mc or QuestionDisplayKind.TrueFalse => QuestionKind.Single,
        QuestionDisplayKind.MultiSelect => QuestionKind.MultiSelect,
        QuestionDisplayKind.Ordering => QuestionKind.Ordering,
        QuestionDisplayKind.Text => QuestionKind.Text,
        QuestionDisplayKind.Poll => QuestionKind.Poll,
        QuestionDisplayKind.WordCloud => QuestionKind.WordCloud,
        QuestionDisplayKind.Estimate => QuestionKind.Estimate,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Fragetyp ohne Spielregel."),
    };

    /// <summary>True when a stored estimate has a finite target and a finite tolerance of 0 or more.</summary>
    public static bool HasValidEstimate(Question q) =>
        q.DisplayKind != QuestionDisplayKind.Estimate
        || (q.EstimateTarget is { } target && double.IsFinite(target)
            && q.EstimateTolerance is { } tolerance && double.IsFinite(tolerance) && tolerance >= 0);

    private static void RequireEstimate(Question q)
    {
        if (!HasValidEstimate(q))
        {
            throw new InvalidOperationException("Schätzfrage ohne gültigen Zielwert oder Toleranz.");
        }
    }
}
