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

        if (question.Kind == QuestionKind.Estimate)
        {
            if (answer.Number is not { } guess || !double.IsFinite(guess) || answer.Indexes.Count > 0 || answer.Text is not null)
            {
                return GameError.InvalidOption;
            }

            return WithinEstimateBand(guess, question.EstimateTarget, question.EstimateTolerance);
        }

        if (question.IsTyped)
        {
            var typed = NormalizeTyped(answer.Text);
            if (typed.Length == 0 || typed.Length > PlayerAnswer.MaxTextLength || answer.Indexes.Count > 0 || answer.Number is not null)
            {
                return GameError.InvalidOption;
            }

            return question.Kind == QuestionKind.Text && MatchingAnswer(question, typed) >= 0;
        }

        if (answer.Number is not null || answer.Text is not null)
        {
            return GameError.InvalidOption;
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

    /// <summary>
    /// Inclusive band |guess − target| ≤ tolerance. Classroom decimals are compared after
    /// rounding to 10 places so binary dust cannot reject an answer that sits on the edge
    /// (1 ± 0.1 includes 1.1).
    /// </summary>
    public static bool WithinEstimateBand(double guess, double target, double tolerance)
    {
        if (!double.IsFinite(guess) || !double.IsFinite(target) || !double.IsFinite(tolerance) || tolerance < 0)
        {
            return false;
        }

        try
        {
            var roundedGuess = RoundEstimate(guess);
            var roundedTarget = RoundEstimate(target);
            var roundedTolerance = RoundEstimate(tolerance);
            return Math.Abs(roundedGuess - roundedTarget) <= roundedTolerance;
        }
        catch (OverflowException)
        {
            var distance = Math.Abs(guess - target);
            if (distance <= tolerance)
            {
                return true;
            }

            var scale = Math.Max(Math.Abs(distance), Math.Abs(tolerance));
            var ulp = scale == 0 ? double.Epsilon : Math.BitIncrement(scale) - scale;
            return distance - tolerance <= 8 * ulp;
        }
    }

    private static decimal RoundEstimate(double value) =>
        Math.Round((decimal)value, 10, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Who came closest to the target. Empty when nobody submitted a valid estimate.
    /// Ties share the mention; names follow ordinal-ignore-case order.
    /// </summary>
    public static IReadOnlyList<ClosestGuess> Closest(
        QuizQuestion question,
        IReadOnlyDictionary<string, PlayerAnswer> answers)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(answers);
        if (question.Kind != QuestionKind.Estimate)
        {
            return [];
        }

        var guesses = new List<ClosestGuess>();
        foreach (var (nickname, answer) in answers)
        {
            var graded = Grade(question, answer);
            if (graded.IsOk && answer.Number is { } value)
            {
                guesses.Add(new ClosestGuess(nickname, value, Math.Abs(value - question.EstimateTarget)));
            }
        }

        if (guesses.Count == 0)
        {
            return [];
        }

        var best = guesses.Min(g => g.Distance);
        return guesses
            .Where(g => g.Distance == best)
            .OrderBy(g => g.Nickname, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}

/// <summary>One player's estimate and how far it was from the target.</summary>
public sealed record ClosestGuess(string Nickname, double Value, double Distance);
