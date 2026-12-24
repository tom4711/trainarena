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
    public const int MaxTagsLength = 400;
    public const int MaxExplanationLength = 2000;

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
        IReadOnlyList<int>? correctIndexes = null)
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

        if (kind == QuestionDisplayKind.WordCloud)
        {
            return null; // free words, nothing to configure
        }

        for (var i = 0; i < options.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(options[i]))
            {
                return "Antwortoptionen dürfen keine Lücken haben.";
            }
        }

        if (kind == QuestionDisplayKind.Text)
        {
            if (options.Count == 0)
            {
                return "Mindestens eine richtige Antwort eintragen.";
            }

            if (options.Count > MaxOptions)
            {
                return "Maximal sechs richtige Antworten erlaubt.";
            }

            return options.Any(o => o.Length > Game.PlayerAnswer.MaxTextLength)
                ? $"Eine Antwort darf höchstens {Game.PlayerAnswer.MaxTextLength} Zeichen haben."
                : null;
        }

        if (options.Count < MinOptions)
        {
            return "Mindestens zwei Antwortoptionen sind Pflicht.";
        }

        if (options.Count > MaxOptions)
        {
            return "Maximal sechs Antwortoptionen erlaubt.";
        }

        if (options.Any(o => LengthOf(o) > MaxOptionLength))
        {
            return $"Eine Antwortoption darf höchstens {MaxOptionLength} Zeichen haben.";
        }

        if (kind == QuestionDisplayKind.TrueFalse && options.Count != 2)
        {
            return "Wahr/Falsch erlaubt genau zwei Optionen.";
        }

        if (kind == QuestionDisplayKind.TrueFalse
            && (options[0] != TrueLabel || options[1] != FalseLabel))
        {
            return "Wahr/Falsch erfordert die Optionen Wahr und Falsch.";
        }

        if (kind == QuestionDisplayKind.Poll)
        {
            return null; // no right answer
        }

        if (kind == QuestionDisplayKind.Ordering)
        {
            return options.Count < 3 ? "Sortieren braucht 3 bis 6 Begriffe." : null;
        }

        if (kind == QuestionDisplayKind.MultiSelect)
        {
            var set = correctIndexes ?? [];
            return set.Count == 0 || set.Any(i => i < 0 || i >= options.Count)
                ? "Mindestens eine richtige Antwort innerhalb der Optionen wählen."
                : null;
        }

        if (correctIndex < 0 || correctIndex >= options.Count)
        {
            return "Genau eine richtige Antwort innerhalb der Optionen wählen.";
        }

        return null;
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
