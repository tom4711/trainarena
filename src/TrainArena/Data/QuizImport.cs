using System.Globalization;
using System.Text;
using TrainArena.Data.Entities;

namespace TrainArena.Data;

public sealed record QuizImportResult(
    IReadOnlyList<ImportedQuestion> Questions,
    IReadOnlyList<string> Errors);

public sealed record ImportedImage(
    string FileName,
    string ContentType,
    byte[] Bytes);

public sealed record ImportedQuestion(
    string Text,
    IReadOnlyList<string> Options,
    int CorrectIndex,
    int TimeLimitSeconds,
    QuestionDisplayKind DisplayKind = QuestionDisplayKind.Mc,
    ImportedImage? Image = null,
    string? Explanation = null,
    IReadOnlyList<string>? Tags = null,
    int Points = 0,
    IReadOnlyList<int>? CorrectIndexes = null,
    bool IgnoreCase = false);

/// <summary>
/// Parses TrainArena CSV / Kahoot CSV or JSON quiz packs into questions.
/// </summary>
public static class QuizImport
{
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

        var lines = SplitLines(csv);
        var questions = new List<ImportedQuestion>();
        var errors = new List<string>();

        if (lines.Count == 0)
        {
            errors.Add("Datei ist leer.");
            return new QuizImportResult(questions, errors);
        }

        var header = ParseCsvLine(lines[0]);
        var map = BuildColumnMap(header);
        if (map is null)
        {
            errors.Add("Unbekannte CSV-Spalten. Erwartet TrainArena- oder Kahoot-ähnliche Header.");
            return new QuizImportResult(questions, errors);
        }

        for (var i = 1; i < lines.Count; i++)
        {
            var rowNumber = i + 1;
            var cells = ParseCsvLine(lines[i]);
            if (cells.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            var text = Get(cells, map.Question);
            var o0 = Get(cells, map.Option0);
            var o1 = Get(cells, map.Option1);
            var o2 = Get(cells, map.Option2);
            var o3 = Get(cells, map.Option3);
            var o4 = map.Option4 is int eIdx ? Get(cells, eIdx) : "";
            var o5 = map.Option5 is int fIdx ? Get(cells, fIdx) : "";
            var correctRaw = Get(cells, map.Correct);
            var timeRaw = map.TimeLimit is int tIdx ? Get(cells, tIdx) : "";
            var kind = map.Type is int kIdx ? QuizJsonImport.ParseKind(Get(cells, kIdx)) : QuestionDisplayKind.Mc;

            if (string.IsNullOrWhiteSpace(text))
            {
                errors.Add($"Zeile {rowNumber}: ungültig oder unvollständig — übersprungen.");
                continue;
            }

            var filled = QuizRules.CollectOptions([o0, o1, o2, o3, o4, o5]);
            if (filled.Any(string.IsNullOrEmpty))
            {
                errors.Add($"Zeile {rowNumber}: Antwortoptionen dürfen keine Lücken haben. — übersprungen.");
                continue;
            }

            List<int>? correctIndexes = null;
            int correctIndex;
            if (kind is QuestionDisplayKind.Ordering or QuestionDisplayKind.Text
                or QuestionDisplayKind.Poll or QuestionDisplayKind.WordCloud)
            {
                // Ordering: the option order is the solution. Code output: all options are accepted
                // answers. Poll / word cloud: no right answer.
                correctIndex = 0;
                if (kind == QuestionDisplayKind.WordCloud)
                {
                    filled = [];
                }
            }
            else if (kind == QuestionDisplayKind.MultiSelect)
            {
                correctIndexes = [];
                foreach (var token in SplitCorrect(correctRaw))
                {
                    if (!TryParseCorrect(token, map.CorrectIsOneBased, filled.Count, out var idx))
                    {
                        correctIndexes = null;
                        break;
                    }

                    correctIndexes.Add(idx);
                }

                if (correctIndexes is null || correctIndexes.Count == 0)
                {
                    errors.Add($"Zeile {rowNumber}: korrekte Antwort ungültig — übersprungen.");
                    continue;
                }

                correctIndexes = correctIndexes.Distinct().Order().ToList();
                correctIndex = correctIndexes[0];
            }
            else if (!TryParseCorrect(correctRaw, map.CorrectIsOneBased, filled.Count, out correctIndex))
            {
                errors.Add($"Zeile {rowNumber}: korrekte Antwort ungültig — übersprungen.");
                continue;
            }

            var validation = QuizRules.ValidateQuestion(text, filled, correctIndex, kind, correctIndexes);
            if (validation is not null)
            {
                errors.Add($"Zeile {rowNumber}: {validation} — übersprungen.");
                continue;
            }

            int? rawSeconds = !string.IsNullOrWhiteSpace(timeRaw)
                && int.TryParse(timeRaw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                    ? parsed
                    : null;
            var seconds = QuizRules.NormalizeTimeLimit(rawSeconds);

            questions.Add(new ImportedQuestion(
                text.Trim(),
                filled,
                correctIndex,
                seconds,
                kind,
                CorrectIndexes: correctIndexes));
        }

        if (questions.Count == 0 && errors.Count == 0)
        {
            errors.Add("Keine Fragen gefunden.");
        }

        return new QuizImportResult(questions, errors);
    }

    public static Question ToEntity(ImportedQuestion q, Guid quizId, int sortOrder, string? imagePath = null)
    {
        var entity = new Question
        {
            Id = Guid.NewGuid(),
            QuizId = quizId,
            Text = q.Text,
            CorrectIndex = q.CorrectIndex,
            TimeLimitSeconds = QuizRules.NormalizeTimeLimit(q.TimeLimitSeconds),
            SortOrder = sortOrder,
            DisplayKind = q.DisplayKind,
            ImagePath = imagePath,
            Explanation = QuizRules.NormalizeExplanation(q.Explanation),
            Tags = QuestionTags.NormalizeStorage(q.Tags),
            Points = QuizRules.NormalizePoints(q.Points),
            IgnoreCase = q.DisplayKind == QuestionDisplayKind.Text && q.IgnoreCase,
            CorrectIndexes = q.DisplayKind == QuestionDisplayKind.MultiSelect && q.CorrectIndexes is { Count: > 0 }
                ? QuizRules.FormatIndexes(q.CorrectIndexes)
                : null,
        };
        if (string.IsNullOrEmpty(entity.Tags))
        {
            entity.Tags = null;
        }

        QuizRules.ApplyOptions(entity, q.Options);
        return entity;
    }

    private sealed record ColumnMap(
        int Question,
        int Option0,
        int Option1,
        int Option2,
        int Option3,
        int? Option4,
        int? Option5,
        int Correct,
        int? TimeLimit,
        bool CorrectIsOneBased,
        int? Type = null);

    private static ColumnMap? BuildColumnMap(IReadOnlyList<string> header)
    {
        var norm = header.Select(NormalizeHeader).ToList();

        // TrainArena: Question, OptionA..D, Correct, TimeLimitSeconds?
        var q = IndexOfAny(norm, "question", "frage", "fragetext");
        var a = IndexOfAny(norm, "optiona", "option0", "a");
        var b = IndexOfAny(norm, "optionb", "option1", "b");
        var c = IndexOfAny(norm, "optionc", "option2", "c");
        var d = IndexOfAny(norm, "optiond", "option3", "d");
        var e = IndexOfAny(norm, "optione", "option4", "e");
        var f = IndexOfAny(norm, "optionf", "option5", "f");
        var correct = IndexOfAny(norm, "correct", "correctindex", "richtig", "richtigeantwort");
        var time = IndexOfAny(norm, "timelimitseconds", "timelimit", "zeit", "zeitlimit");
        var type = IndexOfAny(norm, "typ", "type", "fragetyp", "displaykind");

        if (q >= 0 && a >= 0 && b >= 0 && c >= 0 && d >= 0 && correct >= 0)
        {
            return new ColumnMap(
                q, a, b, c, d,
                e >= 0 ? e : null,
                f >= 0 ? f : null,
                correct,
                time >= 0 ? time : null,
                CorrectIsOneBased: false,
                type >= 0 ? type : null);
        }

        // Kahoot-like: Question, Answer 1..4, Correct answer(s), Time limit
        q = IndexOfAny(norm, "question");
        a = IndexOfAny(norm, "answer1");
        b = IndexOfAny(norm, "answer2");
        c = IndexOfAny(norm, "answer3");
        d = IndexOfAny(norm, "answer4");
        e = IndexOfAny(norm, "answer5");
        f = IndexOfAny(norm, "answer6");
        correct = IndexOfAny(norm, "correctanswers", "correctanswer");
        time = IndexOfAny(norm, "timelimit");

        if (q >= 0 && a >= 0 && b >= 0 && c >= 0 && d >= 0 && correct >= 0)
        {
            return new ColumnMap(
                q, a, b, c, d,
                e >= 0 ? e : null,
                f >= 0 ? f : null,
                correct,
                time >= 0 ? time : null,
                CorrectIsOneBased: true);
        }

        return null;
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

    private static string[] SplitCorrect(string raw) =>
        (raw ?? "").Split([';', ',', '|', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static bool TryParseCorrect(string raw, bool oneBased, int optionCount, out int index)
    {
        index = -1;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        raw = raw.Trim();

        // Take first token if Kahoot lists multiple: "1" or "1;2"
        var token = raw.Split([';', ',', '|', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault() ?? raw;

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

    private static List<string> SplitLines(string csv)
    {
        var lines = new List<string>();
        using var reader = new StringReader(csv);
        while (reader.ReadLine() is { } line)
        {
            lines.Add(line);
        }

        return lines;
    }

    /// <summary>Minimal CSV line parser (quotes + commas).</summary>
    internal static List<string> ParseCsvLine(string line)
    {
        var cells = new List<string>();
        var sb = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"')
                    {
                        sb.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    sb.Append(ch);
                }
            }
            else if (ch == '"')
            {
                inQuotes = true;
            }
            else if (ch == ',')
            {
                cells.Add(sb.ToString());
                sb.Clear();
            }
            else
            {
                sb.Append(ch);
            }
        }

        cells.Add(sb.ToString());
        return cells;
    }
}
