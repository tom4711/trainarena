using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using TrainArena.Data;
using TrainArena.Data.Entities;
using TrainArena.Images;

namespace TrainArena.Import;

/// <summary>
/// Writes a quiz as a JSON quiz pack in exactly the format <see cref="QuizJsonImport"/> reads,
/// images included as base64, so a pack can be shared with other trainers or kept as a backup.
/// </summary>
public static class QuizJsonExport
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Export(Quiz quiz, Func<string, StoredImage?> readImage)
    {
        ArgumentNullException.ThrowIfNull(quiz);
        var pack = new
        {
            title = quiz.Title,
            questions = quiz.Questions
                .OrderBy(q => q.SortOrder)
                .Select(q => ToJson(q, readImage))
                .ToList(),
        };
        return JsonSerializer.Serialize(pack, JsonOptions);
    }

    /// <summary>File name for the download, e.g. "csharp-grundlagen.json".</summary>
    public static string FileName(string title)
    {
        var slug = new string(title.Trim().ToLowerInvariant()
            .Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue").Replace("ß", "ss")
            .Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-')
            .ToArray());
        while (slug.Contains("--", StringComparison.Ordinal))
        {
            slug = slug.Replace("--", "-", StringComparison.Ordinal);
        }

        slug = slug.Trim('-');
        return (slug.Length == 0 ? "quiz" : slug) + ".json";
    }

    private static ExportedQuestion ToJson(Question q, Func<string, StoredImage?> readImage)
    {
        var image = q.ImagePath is null ? null : readImage(q.ImagePath);
        var tags = QuestionTags.Parse(q.Tags);
        var type = QuestionTypes.For(q.DisplayKind);
        return new ExportedQuestion(
            q.Text,
            type.JsonName,
            type.HasOptions && type.FixedOptions is null ? QuizRules.GetFilledOptions(q) : null,
            type.Solution == SolutionKind.OneOption ? q.CorrectIndex : null,
            type.Solution == SolutionKind.SeveralOptions ? QuizRules.ParseIndexes(q.CorrectIndexes) : null,
            q.TimeLimitSeconds,
            q.Explanation,
            tags.Count > 0 ? tags : null,
            q.Points > 0 ? q.Points : null,
            image is null ? null : new ExportedImage(image.FileName, image.ContentType, Convert.ToBase64String(image.Bytes)),
            type.HasIgnoreCase && q.IgnoreCase ? true : null,
            type.Solution == SolutionKind.Number ? q.EstimateTarget : null,
            type.Solution == SolutionKind.Number ? q.EstimateTolerance : null,
            type.Solution == SolutionKind.Number ? q.EstimateUnit : null);
    }

    private sealed record ExportedQuestion(
        string Text,
        string DisplayKind,
        IReadOnlyList<string>? Options,
        int? CorrectIndex,
        IReadOnlyList<int>? CorrectIndexes,
        int TimeLimitSeconds,
        string? Explanation,
        IReadOnlyList<string>? Tags,
        int? Points,
        ExportedImage? Image,
        bool? IgnoreCase,
        double? Target,
        double? Tolerance,
        string? Unit);

    private sealed record ExportedImage(string FileName, string ContentType, string Base64);
}
