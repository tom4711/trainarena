using System.Globalization;
using System.Text;
using TrainArena.Data;

namespace TrainArena.Import;

public sealed record QuizImportResult(
    IReadOnlyList<ImportedQuestion> Questions,
    IReadOnlyList<string> Errors);

public sealed record ImportedImage(byte[] Bytes);

public sealed record ImportedQuestion(QuestionDraft Draft, ImportedImage? Image = null);

/// <summary>
/// Parses TrainArena CSV / Kahoot CSV or JSON quiz packs into questions.
/// </summary>
public static class QuizImport
{
    private static readonly char[] CsvDelimiters = [',', ';', '\t'];

    /// <summary>Columns A–D must exist, E and F are optional.</summary>
    private const int RequiredOptionColumns = 4;

    /// <summary>
    /// Text of an uploaded file: byte order mark if present, else UTF-8, else Windows-1252
    /// (what German Excel writes for plain "CSV").
    /// </summary>
    public static string Decode(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        try
        {
            var strictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
            using var reader = new StreamReader(new MemoryStream(bytes), strictUtf8, detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }
        catch (DecoderFallbackException)
        {
            return CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetString(bytes);
        }
    }

    public static QuizImportResult ParseFile(string fileName, string content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var ext = Path.GetExtension(fileName ?? "").Trim().ToLowerInvariant();
        var trimmed = content.TrimStart('\uFEFF').TrimStart();
        if (ext is ".json" || trimmed.StartsWith('{') || trimmed.StartsWith('['))
        {
            return QuizJsonImport.Parse(content);
        }

        return Parse(content);
    }

    public static QuizImportResult Parse(string csv)
    {
        ArgumentNullException.ThrowIfNull(csv);
        csv = csv.TrimStart('\uFEFF');

        var questions = new List<ImportedQuestion>();
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(csv))
        {
            errors.Add("Datei ist leer.");
            return new QuizImportResult(questions, errors);
        }

        // German Excel separates with ";", others with "," or tab: take the one that yields known columns.
        IReadOnlyList<CsvRow> rows = [];
        ColumnMap? map = null;
        foreach (var delimiter in CsvDelimiters)
        {
            rows = CsvReader.Read(csv, delimiter);
            map = rows.Count > 0 ? BuildColumnMap(rows[0].Cells) : null;
            if (map is not null)
            {
                break;
            }
        }

        if (map is null)
        {
            errors.Add("Unbekannte CSV-Spalten. Erwartet TrainArena- oder Kahoot-ähnliche Header.");
            return new QuizImportResult(questions, errors);
        }

        foreach (var (rowNumber, cells, unclosedQuote) in rows.Skip(1))
        {
            if (unclosedQuote)
            {
                errors.Add($"Zeile {rowNumber}: Anführungszeichen nicht geschlossen — übersprungen.");
                continue;
            }

            if (cells.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            var text = Get(cells, map.Question);
            if (string.IsNullOrWhiteSpace(text))
            {
                errors.Add($"Zeile {rowNumber}: ungültig oder unvollständig — übersprungen.");
                continue;
            }

            var type = QuestionTypes.Parse(Get(cells, map.Type));
            var options = QuizRules.CollectOptions(map.Options.Select(column => Get(cells, column)));
            if (!TryParseSolution(type, Get(cells, map.Correct), map.CorrectIsOneBased, options.Count, out var correct))
            {
                errors.Add($"Zeile {rowNumber}: korrekte Antwort ungültig — übersprungen.");
                continue;
            }

            // The answer cell refers to the options in the file, so fixed options must match exactly.
            if (type.FixedOptions is { } labels && !options.SequenceEqual(labels))
            {
                errors.Add($"Zeile {rowNumber}: {QuizRules.FixedOptionsMessage(type)} — übersprungen.");
                continue;
            }

            var estimateTarget = FirstNonEmpty(Get(cells, map.Target), type.Solution == SolutionKind.Number ? Get(cells, map.Options[0]) : "");
            var estimateTolerance = FirstNonEmpty(Get(cells, map.Tolerance), type.Solution == SolutionKind.Number && map.Options.Count > 1 ? Get(cells, map.Options[1]) : "");
            var estimateUnit = FirstNonEmpty(Get(cells, map.Unit), type.Solution == SolutionKind.Number && map.Options.Count > 2 ? Get(cells, map.Options[2]) : "");
            var input = new QuestionInput(
                text,
                type.JsonName,
                options,
                correct.FirstOrDefault(),
                ParseSeconds(Get(cells, map.TimeLimit)),
                CorrectIndexes: correct,
                EstimateTarget: estimateTarget,
                EstimateTolerance: estimateTolerance,
                EstimateUnit: estimateUnit);
            if (!QuestionDraft.TryCreate(input, out var draft, out var error))
            {
                errors.Add($"Zeile {rowNumber}: {error} — übersprungen.");
                continue;
            }

            questions.Add(new ImportedQuestion(draft));
        }

        if (questions.Count == 0 && errors.Count == 0)
        {
            errors.Add("Keine Fragen gefunden.");
        }

        return new QuizImportResult(questions, errors);
    }

    /// <summary>Column numbers; -1 where the file has no such column.</summary>
    private sealed record ColumnMap(
        int Question,
        IReadOnlyList<int> Options,
        int Correct,
        int TimeLimit,
        int Type,
        bool CorrectIsOneBased,
        int Target,
        int Tolerance,
        int Unit);

    private static ColumnMap? BuildColumnMap(IReadOnlyList<string> header)
    {
        var norm = header.Select(NormalizeHeader).ToList();

        // TrainArena: Question, OptionA..D, Correct, TimeLimitSeconds?
        return Map(
                IndexOfAny(norm, "question", "frage", "fragetext"),
                [.. Enumerable.Range(0, QuizRules.MaxOptions).Select(i =>
                    IndexOfAny(norm, $"option{(char)('a' + i)}", $"option{i}", $"{(char)('a' + i)}"))],
                IndexOfAny(norm, "correct", "correctindex", "richtig", "richtigeantwort"),
                IndexOfAny(norm, "timelimitseconds", "timelimit", "zeit", "zeitlimit"),
                IndexOfAny(norm, "typ", "type", "fragetyp", "displaykind"),
                correctIsOneBased: false,
                IndexOfAny(norm, "zielwert", "target", "sollwert"),
                IndexOfAny(norm, "toleranz", "tolerance"),
                IndexOfAny(norm, "einheit", "unit"))
            // Kahoot-like: Question, Answer 1..4, Correct answer(s), Time limit
            ?? Map(
                IndexOfAny(norm, "question"),
                [.. Enumerable.Range(1, QuizRules.MaxOptions).Select(i => IndexOfAny(norm, $"answer{i}"))],
                IndexOfAny(norm, "correctanswers", "correctanswer"),
                IndexOfAny(norm, "timelimit"),
                type: -1,
                correctIsOneBased: true,
                target: -1,
                tolerance: -1,
                unit: -1);

        static ColumnMap? Map(int question, int[] options, int correct, int timeLimit, int type, bool correctIsOneBased, int target, int tolerance, int unit) =>
            question >= 0 && correct >= 0 && options.Take(RequiredOptionColumns).All(column => column >= 0)
                ? new ColumnMap(question, options, correct, timeLimit, type, correctIsOneBased, target, tolerance, unit)
                : null;
    }

    private static string NormalizeHeader(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(ch);
            }
        }

        return sb.ToString();
    }

    private static int IndexOfAny(IReadOnlyList<string> headers, params string[] names)
    {
        for (var i = 0; i < headers.Count; i++)
        {
            foreach (var name in names)
            {
                if (headers[i] == name)
                {
                    return i;
                }
            }
        }

        return -1;
    }

    private static string Get(IReadOnlyList<string> cells, int index) =>
        index >= 0 && index < cells.Count ? cells[index] : "";

    private static string FirstNonEmpty(string first, string second) =>
        string.IsNullOrWhiteSpace(first) ? second : first;

    private static int? ParseSeconds(string raw) =>
        int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds) ? seconds : null;

    /// <summary>Reads the right answer(s) as far as the type has one; false when the cell is not valid.</summary>
    private static bool TryParseSolution(
        QuestionTypeDefinition type, string raw, bool oneBased, int optionCount, out List<int> correct)
    {
        correct = [];
        if (type.Solution is not (SolutionKind.OneOption or SolutionKind.SeveralOptions))
        {
            return true;
        }

        foreach (var token in type.Solution == SolutionKind.OneOption ? [raw] : SplitCorrect(raw))
        {
            if (!TryParseCorrect(token, oneBased, optionCount, out var index))
            {
                return false;
            }

            correct.Add(index);
        }

        return correct.Count > 0;
    }

    private static string[] SplitCorrect(string raw) =>
        raw.Split([';', ',', '|', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static bool TryParseCorrect(string raw, bool oneBased, int optionCount, out int index)
    {
        index = -1;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        raw = raw.Trim();

        // Take first token if Kahoot lists multiple: "1" or "1;2"
        var token = SplitCorrect(raw).FirstOrDefault() ?? raw;

        if (token.Length == 1 && char.IsLetter(token[0]))
        {
            var letter = char.ToUpperInvariant(token[0]);
            if (letter is >= 'A' and <= 'F')
            {
                index = letter - 'A';
                return index < optionCount;
            }
        }

        if (!int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
        {
            return false;
        }

        if (oneBased)
        {
            if (n is >= 1 and <= 6 && n <= optionCount)
            {
                index = n - 1;
                return true;
            }

            return false;
        }

        // TrainArena: prefer 0–5; also accept 1–6 as convenience
        if (n is >= 0 and <= 5 && n < optionCount)
        {
            index = n;
            return true;
        }

        if (n is >= 1 and <= 6 && n <= optionCount)
        {
            index = n - 1;
            return true;
        }

        return false;
    }
}
