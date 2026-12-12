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
        var multi = q.DisplayKind == QuestionDisplayKind.MultiSelect;
        return new QuizQuestion
        {
            Text = q.Text,
            Options = QuizRules.GetFilledOptions(q).ToArray(),
            CorrectIndex = q.CorrectIndex,
            Kind = multi ? QuestionKind.MultiSelect : QuestionKind.Single,
            CorrectIndexes = multi ? QuizRules.ParseIndexes(q.CorrectIndexes) : [q.CorrectIndex],
            TimeLimitSeconds = QuizRules.NormalizeTimeLimit(q.TimeLimitSeconds),
            ImageUrl = string.IsNullOrWhiteSpace(q.ImagePath) ? null : q.ImagePath,
            Explanation = QuizRules.NormalizeExplanation(q.Explanation),
            Tags = QuestionTags.Parse(q.Tags),
            Points = QuizRules.NormalizePoints(q.Points),
        };
    }
}
