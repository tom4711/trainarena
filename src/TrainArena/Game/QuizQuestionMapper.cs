using TrainArena.Data;
using TrainArena.Data.Entities;

namespace TrainArena.Game;

/// <summary>
/// Maps persisted questions into runtime <see cref="QuizQuestion"/> values.
/// Lives in Game (not Data) so the persistence layer does not own live-game types.
/// </summary>
public static class QuizQuestionMapper
{
    public static QuizQuestion FromEntity(Question q)
    {
        ArgumentNullException.ThrowIfNull(q);
        var options = QuizRules.GetFilledOptions(q).ToArray();
        var (kind, correct) = q.DisplayKind switch
        {
            QuestionDisplayKind.MultiSelect => (QuestionKind.MultiSelect, QuizRules.ParseIndexes(q.CorrectIndexes)),
            // Stored in the right order; the room shuffles it (GameSession.SetQuestions).
            QuestionDisplayKind.Ordering => (QuestionKind.Ordering, Enumerable.Range(0, options.Length).ToArray()),
            _ => (QuestionKind.Single, new[] { q.CorrectIndex }),
        };
        return new QuizQuestion
        {
            Text = q.Text,
            Options = options,
            CorrectIndex = kind == QuestionKind.Single ? q.CorrectIndex : correct.FirstOrDefault(),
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
