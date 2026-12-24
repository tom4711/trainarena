namespace TrainArena.Game;

/// <summary>
/// The one place that decides whether an answer is valid for a question and whether it is right.
/// Grading is all or nothing (like the IHK): a multi-select answer counts only with exactly the
/// correct set (duplicate indexes are treated as one), an ordering answer only with the full sequence.
/// </summary>
public static class AnswerGrading
{
    /// <summary>Is the answer right? An answer that does not fit the question is an error.</summary>
    public static Result<bool> Grade(QuizQuestion question, PlayerAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(answer);

        if (question.IsTyped)
        {
            var typed = NormalizeTyped(answer.Text);
            if (typed.Length == 0 || typed.Length > PlayerAnswer.MaxTextLength || answer.Indexes.Count > 0)
            {
                return GameError.InvalidOption;
            }

            return question.Kind == QuestionKind.Text && MatchingAnswer(question, typed) >= 0;
        }

        var chosen = answer.Indexes;
        if (chosen.Count == 0 || chosen.Any(i => i < 0 || i >= question.Options.Length))
        {
            return GameError.InvalidOption;
        }

        switch (question.Kind)
        {
            case QuestionKind.Ordering:
            {
                // Every option exactly once, in the player's order.
                if (chosen.Count != question.Options.Length || chosen.Distinct().Count() != chosen.Count)
                {
                    return GameError.InvalidOption;
                }

                return chosen.SequenceEqual(question.CorrectIndexes);
            }
            case QuestionKind.MultiSelect:
            {
                var set = chosen.ToHashSet();
                return set.SetEquals(question.CorrectIndexes);
            }
            default:
                if (chosen.Count != 1)
                {
                    return GameError.InvalidOption;
                }

                return question.IsScored && chosen[0] == question.CorrectIndex;
        }
    }

    /// <summary>
    /// Typed answers: surrounding whitespace never counts and line endings are unified; everything
    /// else must match exactly. Case matters unless the question ignores it.
    /// </summary>
    public static string NormalizeTyped(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "";
        }

        return text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim();
    }

    /// <summary>Index of the accepted answer that <paramref name="typed"/> matches, or -1.</summary>
    public static int MatchingAnswer(QuizQuestion question, string typed)
    {
        var comparison = question.IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        for (var i = 0; i < question.Options.Length; i++)
        {
            if (string.Equals(NormalizeTyped(question.Options[i]), typed, comparison))
            {
                return i;
            }
        }

        return -1;
    }
}
