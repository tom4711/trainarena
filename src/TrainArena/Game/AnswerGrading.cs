namespace TrainArena.Game;

/// <summary>
/// The one place that decides whether an answer is valid for a question and whether it is right.
/// Grading is all or nothing (like the IHK): a multi-select answer counts only with exactly the
/// correct set (duplicate indexes are treated as one), an ordering answer only with the full sequence.
/// </summary>
public static class AnswerGrading
{
    public static (GameError? Error, bool Correct) Grade(QuizQuestion question, PlayerAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(answer);

        var chosen = answer.Indexes;
        if (chosen.Count == 0 || chosen.Any(i => i < 0 || i >= question.Options.Length))
        {
            return (GameError.InvalidOption, false);
        }

        switch (question.Kind)
        {
            case QuestionKind.Ordering:
            {
                // Every option exactly once, in the player's order.
                if (chosen.Count != question.Options.Length || chosen.Distinct().Count() != chosen.Count)
                {
                    return (GameError.InvalidOption, false);
                }

                return (null, chosen.SequenceEqual(question.CorrectIndexes));
            }
            case QuestionKind.MultiSelect:
            {
                var set = chosen.ToHashSet();
                return (null, set.SetEquals(question.CorrectIndexes));
            }
            default:
                if (chosen.Count != 1)
                {
                    return (GameError.InvalidOption, false);
                }

                return (null, chosen[0] == question.CorrectIndex);
        }
    }
}
