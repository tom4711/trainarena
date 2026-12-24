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
        var options = q.DisplayKind == QuestionDisplayKind.WordCloud
            ? []
            : QuizRules.GetFilledOptions(q).ToArray();
        var (kind, correct) = q.DisplayKind switch
        {
            QuestionDisplayKind.MultiSelect => (QuestionKind.MultiSelect, QuizRules.ParseIndexes(q.CorrectIndexes)),
            // Stored in the right order; the room shuffles it (GameSession.SetQuestions).
            QuestionDisplayKind.Ordering => (QuestionKind.Ordering, Enumerable.Range(0, options.Length).ToArray()),
            // Every accepted answer is right; options are never sent to players before the reveal.
            QuestionDisplayKind.Text => (QuestionKind.Text, Enumerable.Range(0, options.Length).ToArray()),
            QuestionDisplayKind.Poll => (QuestionKind.Poll, Array.Empty<int>()),
            QuestionDisplayKind.WordCloud => (QuestionKind.WordCloud, Array.Empty<int>()),
            _ => (QuestionKind.Single, new[] { q.CorrectIndex }),
        };
        return new QuizQuestion
        {
            Text = q.Text,
            Options = options,
            CorrectIndex = kind == QuestionKind.Single ? q.CorrectIndex : correct.Length > 0 ? correct[0] : -1,
            IgnoreCase = kind == QuestionKind.Text && q.IgnoreCase,
            Kind = kind,
            CorrectIndexes = correct,
            TimeLimitSeconds = QuizRules.NormalizeTimeLimit(q.TimeLimitSeconds),
            ImageUrl = string.IsNullOrWhiteSpace(q.ImagePath) ? null : q.ImagePath,
            Explanation = QuizRules.NormalizeExplanation(q.Explanation),
            Tags = QuestionTags.Parse(q.Tags),
            Points = QuizRules.NormalizePoints(q.Points),
        };
    }
}
