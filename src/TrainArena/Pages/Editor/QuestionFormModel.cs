using Microsoft.AspNetCore.Mvc.ModelBinding;
using TrainArena.Data;
using TrainArena.Data.Entities;

namespace TrainArena.Pages.Editor;

/// <summary>
/// Fields of the question form (<c>_QuestionForm.cshtml</c>). The page shows the same object again when
/// saving fails, so nothing that was typed gets lost. Only a chosen image file has to be picked again.
/// </summary>
public sealed class QuestionFormModel
{
    public string? Text { get; set; }
    public string? DisplayKind { get; set; }
    public string? Option0 { get; set; }
    public string? Option1 { get; set; }
    public string? Option2 { get; set; }
    public string? Option3 { get; set; }
    public string? Option4 { get; set; }
    public string? Option5 { get; set; }
    public int CorrectIndex { get; set; }
    public int[]? CorrectIndexes { get; set; }
    public bool IgnoreCase { get; set; }
    public string? EstimateTarget { get; set; }
    public string? EstimateTolerance { get; set; }
    public string? EstimateUnit { get; set; }
    public int TimeLimitSeconds { get; set; } = QuizRules.DefaultTimeLimitSeconds;
    public int Points { get; set; }
    public string? Explanation { get; set; }
    public string? Tags { get; set; }
    public IFormFile? Image { get; set; }
    public bool RemoveImage { get; set; }

    // Set by the page, not by the form.

    /// <summary>Null for a new question.</summary>
    [BindNever]
    public Guid? QuestionId { get; set; }

    [BindNever]
    public int Number { get; set; }

    /// <summary>Stored image, shown as a thumbnail.</summary>
    [BindNever]
    public string? ImagePath { get; set; }

    public IReadOnlyList<string?> Options => [Option0, Option1, Option2, Option3, Option4, Option5];

    public static QuestionFormModel From(Question question)
    {
        ArgumentNullException.ThrowIfNull(question);
        return new QuestionFormModel
        {
            Text = question.Text,
            DisplayKind = question.DisplayKind.ToString(),
            Option0 = question.Option0,
            Option1 = question.Option1,
            Option2 = question.Option2,
            Option3 = question.Option3,
            Option4 = question.Option4,
            Option5 = question.Option5,
            CorrectIndex = question.CorrectIndex,
            CorrectIndexes = QuizRules.ParseIndexes(question.CorrectIndexes),
            IgnoreCase = question.IgnoreCase,
            EstimateTarget = FormatEstimate(question.EstimateTarget),
            EstimateTolerance = FormatEstimate(question.EstimateTolerance),
            EstimateUnit = question.EstimateUnit,
            TimeLimitSeconds = question.TimeLimitSeconds,
            Points = question.Points,
            Explanation = question.Explanation,
            Tags = string.Join(", ", QuestionTags.Parse(question.Tags)),
        };
    }

    public QuestionInput ToInput() => new(
        Text, DisplayKind, Options, CorrectIndex, TimeLimitSeconds, Explanation, Tags, Points, CorrectIndexes, IgnoreCase,
        EstimateTarget, EstimateTolerance, EstimateUnit);

    public static string? FormatEstimate(double? value) =>
        value is { } n ? n.ToString(System.Globalization.CultureInfo.GetCultureInfo("de-DE")) : null;
}
