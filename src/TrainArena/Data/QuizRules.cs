using TrainArena.Data.Entities;

namespace TrainArena.Data;

public static class QuizRules
{
    public const int MinOptions = 2;
    public const int MaxOptions = 6;
    public const string TrueLabel = "Wahr";
    public const string FalseLabel = "Falsch";

    public const int DefaultTimeLimitSeconds = 20;
    public const int MinTimeLimitSeconds = 5;
    public const int MaxTimeLimitSeconds = 120;

    // Length limits. SQLite does not enforce HasMaxLength, so the checks below do; the database model
    // and the editor form use the same constants.
    public const int MaxTitleLength = 200;
    public const int MaxQuestionTextLength = 1000;
    public const int MaxOptionLength = 400;
    public const int MaxTypedAnswerLength = Game.PlayerAnswer.MaxTextLength;
    public const int MaxTagsLength = 400;
    public const int MaxExplanationLength = 2000;
    public const int MaxEstimateUnitLength = 40;

    /// <summary>
    /// The one rule for a question's time limit (editor, CSV/JSON import, runtime): missing or
    /// non-positive values get the default, everything else is clamped to 5–120 s.
    /// </summary>
    public static int NormalizeTimeLimit(int? seconds) =>
        seconds is null or <= 0
            ? DefaultTimeLimitSeconds
            : Math.Clamp(seconds.Value, MinTimeLimitSeconds, MaxTimeLimitSeconds);

    /// <summary>Trimmed explanation (max. 2000 characters), or null when empty.</summary>
    public static string? NormalizeExplanation(string? explanation)
    {
        if (string.IsNullOrWhiteSpace(explanation))
        {
            return null;
        }

        var trimmed = explanation.Trim();
        return trimmed.Length > MaxExplanationLength ? trimmed[..MaxExplanationLength] : trimmed;
    }

    /// <summary>Error message for a quiz title, or null when it is fine.</summary>
    public static string? ValidateTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return "Titel ist Pflicht.";
        }

        return LengthOf(title) > MaxTitleLength ? $"Titel darf höchstens {MaxTitleLength} Zeichen haben." : null;
    }

    /// <summary>Error message for tags in storage form (see <see cref="QuestionTags"/>), or null when they are fine.</summary>
    public static string? ValidateTags(string? storedTags) =>
        LengthOf(storedTags) > MaxTagsLength ? $"Tags dürfen zusammen höchstens {MaxTagsLength} Zeichen haben." : null;

    /// <summary>Length as browsers count it for <c>maxlength</c>: trimmed here, a line break is one character.</summary>
    private static int LengthOf(string? value) =>
        value is null ? 0 : value.Trim().Replace("\r\n", "\n", StringComparison.Ordinal).Length;

    /// <summary>IHK weight of a question; missing or negative values become 0.</summary>
    public static int NormalizePoints(int? points) => points is > 0 ? points.Value : 0;

    /// <summary>
    /// Trims each slot and drops trailing empty slots. Interior empties are kept as "" so
    /// <see cref="ValidateQuestion"/> reports the gap instead of silently losing later options.
    /// </summary>
    public static List<string> CollectOptions(IEnumerable<string?> raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        var list = raw.Select(o => o?.Trim() ?? "").ToList();
        while (list.Count > 0 && list[^1].Length == 0)
        {
            list.RemoveAt(list.Count - 1);
        }

        return list;
    }

    public static string? ValidateQuestion(
        string text,
        IReadOnlyList<string> options,
        int correctIndex,
        QuestionDisplayKind kind = QuestionDisplayKind.Mc,
        IReadOnlyList<int>? correctIndexes = null,
        double? estimateTarget = null,
        double? estimateTolerance = null,
        string? estimateUnit = null)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "Fragetext darf nicht leer sein.";
        }

        if (LengthOf(text) > MaxQuestionTextLength)
        {
            return $"Fragetext darf höchstens {MaxQuestionTextLength} Zeichen haben.";
        }

        ArgumentNullException.ThrowIfNull(options);

        var type = QuestionTypes.For(kind);
        if (type.Solution == SolutionKind.Number)
        {
            return ValidateEstimate(estimateTarget, estimateTolerance, estimateUnit);
        }

        if (!type.HasOptions)
        {
            return null; // free words, nothing to configure
        }

        if (options.Any(string.IsNullOrWhiteSpace))
        {
            return "Antwortoptionen dürfen keine Lücken haben.";
        }

        if (options.Count < type.MinOptions)
        {
            return type.TooFewOptions;
        }

        if (options.Count > type.MaxOptions)
        {
            return type.TooManyOptions;
        }

        if (options.Any(o => LengthOf(o) > type.MaxOptionLength))
        {
            return type.OptionTooLong;
        }

        if (type.FixedOptions is { } labels && !options.SequenceEqual(labels))
        {
            return FixedOptionsMessage(type);
        }

        return type.Solution switch
        {
            SolutionKind.OneOption when !IsOption(correctIndex) =>
                "Genau eine richtige Antwort innerhalb der Optionen wählen.",
            SolutionKind.SeveralOptions when correctIndexes is not { Count: > 0 } || !correctIndexes.All(IsOption) =>
                "Mindestens eine richtige Antwort innerhalb der Optionen wählen.",
            _ => null,
        };

        bool IsOption(int index) => index >= 0 && index < options.Count;
    }

    /// <summary>Reads a number from the editor, CSV or JSON; comma and point both count as the decimal mark.</summary>
    public static bool TryParseNumber(string? raw, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var normalized = raw.Trim().Replace(" ", "", StringComparison.Ordinal).Replace(',', '.');
        return double.TryParse(
                normalized,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out value)
            && double.IsFinite(value);
    }

    /// <summary>Trimmed unit, or null when empty. Longer than <see cref="MaxEstimateUnitLength"/> is rejected later.</summary>
    public static string? NormalizeEstimateUnit(string? unit)
    {
        if (string.IsNullOrWhiteSpace(unit))
        {
            return null;
        }

        return unit.Trim();
    }

    private static string? ValidateEstimate(double? target, double? tolerance, string? unit)
    {
        if (target is not { } t || !double.IsFinite(t))
        {
            return "Schätzen braucht einen gültigen Zielwert.";
        }

        if (tolerance is not { } band || !double.IsFinite(band) || band < 0)
        {
            return "Schätzen braucht eine Toleranz von 0 oder mehr.";
        }

        return LengthOf(unit) > MaxEstimateUnitLength
            ? $"Die Einheit darf höchstens {MaxEstimateUnitLength} Zeichen haben."
            : null;
    }

    public static string FixedOptionsMessage(QuestionTypeDefinition type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return $"{type.DisplayName} erfordert die Optionen {string.Join(" und ", type.FixedOptions ?? [])}.";
    }

    /// <summary>Indexes of the right options: one, several, all (their order or every accepted answer) or none.</summary>
    public static IReadOnlyList<int> CorrectOptions(Question q)
    {
        ArgumentNullException.ThrowIfNull(q);
        return QuestionTypes.For(q.DisplayKind).Solution switch
        {
            SolutionKind.OneOption => [q.CorrectIndex],
            SolutionKind.SeveralOptions => ParseIndexes(q.CorrectIndexes),
            SolutionKind.AllOptions => [.. Enumerable.Range(0, GetFilledOptions(q).Count)],
            _ => [],
        };
    }

    /// <summary>Storage form of a set of option indexes: sorted, distinct, comma-separated.</summary>
    public static string FormatIndexes(IEnumerable<int> indexes) =>
        string.Join(",", indexes.Distinct().Order());

    /// <summary>Reads <see cref="FormatIndexes"/> back; ignores anything that is not a number.</summary>
    public static int[] ParseIndexes(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
        {
            return [];
        }

        return stored
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => int.TryParse(t, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n) ? (int?)n : null)
            .Where(n => n is not null)
            .Select(n => n!.Value)
            .Distinct()
            .Order()
            .ToArray();
    }

    public static IReadOnlyList<string> GetFilledOptions(Question q)
    {
        ArgumentNullException.ThrowIfNull(q);
        string[] all = [q.Option0, q.Option1, q.Option2, q.Option3, q.Option4, q.Option5];
        var list = new List<string>(MaxOptions);
        foreach (var opt in all)
        {
            if (string.IsNullOrWhiteSpace(opt))
            {
                break;
            }

            list.Add(opt.Trim());
        }

        return list;
    }

    public static void ApplyOptions(Question q, IReadOnlyList<string> options)
    {
        ArgumentNullException.ThrowIfNull(q);
        ArgumentNullException.ThrowIfNull(options);
        string[] slots = ["", "", "", "", "", ""];
        for (var i = 0; i < options.Count && i < MaxOptions; i++)
        {
            slots[i] = options[i].Trim();
        }

        q.Option0 = slots[0];
        q.Option1 = slots[1];
        q.Option2 = slots[2];
        q.Option3 = slots[3];
        q.Option4 = slots[4];
        q.Option5 = slots[5];
    }
}
