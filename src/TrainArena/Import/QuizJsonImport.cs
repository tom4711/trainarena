using System.Text.Json;
using TrainArena.Data;
using TrainArena.Images;

namespace TrainArena.Import;

/// <summary>
/// JSON quiz-pack parser used by <see cref="QuizImport.ParseFile"/>.
/// </summary>
public static class QuizJsonImport
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static QuizImportResult Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        json = json.TrimStart('\uFEFF').Trim();

        var questions = new List<ImportedQuestion>();
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(json))
        {
            errors.Add("Datei ist leer.");
            return new QuizImportResult(questions, errors);
        }

        QuizJsonPack? pack;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                pack = new QuizJsonPack { Questions = doc.RootElement.Deserialize<List<QuizJsonQuestion>>(JsonOptions) };
            }
            else
            {
                pack = JsonSerializer.Deserialize<QuizJsonPack>(json, JsonOptions);
            }
        }
        catch (JsonException ex)
        {
            errors.Add($"JSON ungültig: {ex.Message}");
            return new QuizImportResult(questions, errors);
        }

        if (pack?.Questions is null || pack.Questions.Count == 0)
        {
            errors.Add("Keine Fragen im JSON gefunden (Feld „questions“ oder Array).");
            return new QuizImportResult(questions, errors);
        }

        for (var i = 0; i < pack.Questions.Count; i++)
        {
            var raw = pack.Questions[i];
            var label = $"Frage {i + 1}";
            if (raw is null)
            {
                errors.Add($"{label}: leer — übersprungen.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(raw.Text))
            {
                errors.Add($"{label}: Fragetext fehlt — übersprungen.");
                continue;
            }

            var input = new QuestionInput(
                raw.Text,
                raw.DisplayKind,
                raw.Options ?? [],
                raw.CorrectIndex,
                raw.TimeLimitSeconds,
                raw.Explanation,
                QuestionTags.NormalizeStorage(raw.Tags),
                raw.Points,
                raw.CorrectIndexes,
                raw.IgnoreCase ?? false,
                FormatNumber(raw.Target),
                FormatNumber(raw.Tolerance),
                raw.Unit);
            if (!QuestionDraft.TryCreate(input, out var draft, out var error))
            {
                errors.Add($"{label}: {error} — übersprungen.");
                continue;
            }

            ImportedImage? image = null;
            if (raw.Image is not null)
            {
                var (img, imgError) = DecodeImage(raw.Image, label);
                if (imgError is not null)
                {
                    errors.Add(imgError);
                    continue;
                }

                image = img;
            }

            questions.Add(new ImportedQuestion(draft, image));
        }

        if (questions.Count == 0 && errors.Count == 0)
        {
            errors.Add("Keine Fragen gefunden.");
        }

        return new QuizImportResult(questions, errors);
    }

    private static (ImportedImage? Image, string? Error) DecodeImage(QuizJsonImage raw, string label)
    {
        if (string.IsNullOrWhiteSpace(raw.Base64))
        {
            return (null, $"{label}: image.base64 fehlt — übersprungen.");
        }

        var b64 = raw.Base64.Trim();
        if (b64.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            var comma = b64.IndexOf(',');
            if (comma <= 0)
            {
                return (null, $"{label}: data-URL ungültig — übersprungen.");
            }

            b64 = b64[(comma + 1)..];
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(b64);
        }
        catch (FormatException)
        {
            return (null, $"{label}: image.base64 ungültig — übersprungen.");
        }

        if (bytes.Length == 0)
        {
            return (null, $"{label}: Bild ist leer — übersprungen.");
        }

        if (bytes.Length > QuestionImageStore.DefaultMaxBytes)
        {
            return (null, $"{label}: Bild zu groß (max. 2 MB) — übersprungen.");
        }

        if (ImageFormat.Detect(bytes) is null)
        {
            return (null, $"{label}: {QuestionImageStore.NotAnImageMessage} — übersprungen.");
        }

        return (new ImportedImage(bytes), null);
    }

    private sealed class QuizJsonPack
    {
        public string? Title { get; set; }
        public List<QuizJsonQuestion>? Questions { get; set; }
    }

    private sealed class QuizJsonQuestion
    {
        public string? Text { get; set; }
        public string? DisplayKind { get; set; }
        public List<string>? Options { get; set; }
        public int CorrectIndex { get; set; }
        public List<int>? CorrectIndexes { get; set; }
        public int? TimeLimitSeconds { get; set; }
        public QuizJsonImage? Image { get; set; }
        public string? Explanation { get; set; }
        public List<string>? Tags { get; set; }
        public int? Points { get; set; }
        public bool? IgnoreCase { get; set; }
        public double? Target { get; set; }
        public double? Tolerance { get; set; }
        public string? Unit { get; set; }
    }

    private static string? FormatNumber(double? value) =>
        value is { } n && double.IsFinite(n)
            ? n.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : null;

    /// <summary>Packs also carry <c>fileName</c> and <c>contentType</c>; the format is read from the image itself.</summary>
    private sealed class QuizJsonImage
    {
        public string? Base64 { get; set; }
    }
}
