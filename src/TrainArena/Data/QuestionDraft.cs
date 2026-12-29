using System.Diagnostics.CodeAnalysis;
using TrainArena.Data.Entities;

namespace TrainArena.Data;

/// <summary>Raw fields of one question, as typed in the editor or read from a file.</summary>
public sealed record QuestionInput(
    string? Text,
    string? DisplayKind,
    IReadOnlyList<string?> RawOptions,
    int CorrectIndex,
    int? TimeLimitSeconds,
    string? Explanation = null,
    string? Tags = null,
    int? Points = null,
    IReadOnlyList<int>? CorrectIndexes = null,
    bool IgnoreCase = false,
    string? EstimateTarget = null,
    string? EstimateTolerance = null,
    string? EstimateUnit = null);

/// <summary>
/// A checked and normalized question that is not stored yet. The editor and both importers create it
/// from a <see cref="QuestionInput"/>, so the same rules apply everywhere (#105).
/// </summary>
public sealed record QuestionDraft
{
    private QuestionDraft()
    {
    }

    public required string Text { get; init; }
    public required QuestionDisplayKind DisplayKind { get; init; }
    public required IReadOnlyList<string> Options { get; init; }
    public required int CorrectIndex { get; init; }

    /// <summary>All right options, sorted; only for types with <see cref="SolutionKind.SeveralOptions"/>.</summary>
    public required IReadOnlyList<int>? CorrectIndexes { get; init; }
    public required int TimeLimitSeconds { get; init; }
    public required string? Explanation { get; init; }
    public required IReadOnlyList<string> Tags { get; init; }
    public required int Points { get; init; }
    public required bool IgnoreCase { get; init; }
    public required double? EstimateTarget { get; init; }
    public required double? EstimateTolerance { get; init; }
    public required string? EstimateUnit { get; init; }

    /// <summary>Checks and normalizes <paramref name="input"/>; false sets a user-facing <paramref name="error"/>.</summary>
    public static bool TryCreate(
        QuestionInput input,
        [NotNullWhen(true)] out QuestionDraft? draft,
        [NotNullWhen(false)] out string? error)
    {
        ArgumentNullException.ThrowIfNull(input);
        draft = null;
        var type = QuestionTypes.Parse(input.DisplayKind);
        var options = type.HasOptions ? QuizRules.CollectOptions(type.FixedOptions ?? input.RawOptions) : [];

        var correctIndexes = type.Solution == SolutionKind.SeveralOptions
            ? (input.CorrectIndexes ?? []).Distinct().Order().ToList()
            : null;
        var correctIndex = type.Solution switch
        {
            SolutionKind.OneOption => input.CorrectIndex,
            SolutionKind.SeveralOptions => correctIndexes!.FirstOrDefault(),
            _ => 0,
        };
        var tags = QuestionTags.NormalizeStorage(input.Tags);
        double? estimateTarget = null;
        double? estimateTolerance = null;
        var estimateUnit = type.Solution == SolutionKind.Number ? QuizRules.NormalizeEstimateUnit(input.EstimateUnit) : null;
        if (type.Solution == SolutionKind.Number)
        {
            if (!string.IsNullOrWhiteSpace(input.EstimateTarget) && !QuizRules.TryParseNumber(input.EstimateTarget, out _))
            {
                error = "Schätzen braucht einen gültigen Zielwert.";
                return false;
            }

            if (!string.IsNullOrWhiteSpace(input.EstimateTolerance) && !QuizRules.TryParseNumber(input.EstimateTolerance, out _))
            {
                error = "Schätzen braucht eine Toleranz von 0 oder mehr.";
                return false;
            }

            if (QuizRules.TryParseNumber(input.EstimateTarget, out var target))
            {
                estimateTarget = target;
            }

            if (QuizRules.TryParseNumber(input.EstimateTolerance, out var tolerance))
            {
                estimateTolerance = tolerance;
            }
        }

        error = QuizRules.ValidateQuestion(
                input.Text ?? "", options, correctIndex, type.Kind, correctIndexes, estimateTarget, estimateTolerance, estimateUnit)
            ?? QuizRules.ValidateTags(tags);
        if (error is not null)
        {
            return false;
        }

        draft = new QuestionDraft
        {
            Text = input.Text!.Trim(),
            DisplayKind = type.Kind,
            Options = options,
            CorrectIndex = correctIndex,
            CorrectIndexes = correctIndexes,
            TimeLimitSeconds = QuizRules.NormalizeTimeLimit(input.TimeLimitSeconds),
            Explanation = QuizRules.NormalizeExplanation(input.Explanation),
            Tags = QuestionTags.Parse(tags),
            Points = QuizRules.NormalizePoints(input.Points),
            IgnoreCase = type.HasIgnoreCase && input.IgnoreCase,
            EstimateTarget = estimateTarget,
            EstimateTolerance = estimateTolerance,
            EstimateUnit = estimateUnit,
        };
        return true;
    }

    /// <summary>Copies every field onto <paramref name="question"/>; id, order and image stay.</summary>
    public void ApplyTo(Question question)
    {
        ArgumentNullException.ThrowIfNull(question);
        question.Text = Text;
        question.DisplayKind = DisplayKind;
        question.CorrectIndex = CorrectIndex;
        question.CorrectIndexes = CorrectIndexes is null ? null : QuizRules.FormatIndexes(CorrectIndexes);
        question.TimeLimitSeconds = TimeLimitSeconds;
        question.Explanation = Explanation;
        question.Tags = Tags.Count == 0 ? null : QuestionTags.NormalizeStorage(Tags);
        question.Points = Points;
        question.IgnoreCase = IgnoreCase;
        question.EstimateTarget = EstimateTarget;
        question.EstimateTolerance = EstimateTolerance;
        question.EstimateUnit = EstimateUnit;
        QuizRules.ApplyOptions(question, Options);
    }
}
