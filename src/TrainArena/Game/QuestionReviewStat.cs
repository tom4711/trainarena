namespace TrainArena.Game;

public sealed class QuestionReviewStat
{
    public required int QuestionIndex { get; init; }
    public required string Text { get; init; }
    public required string[] Options { get; init; }
    public required int CorrectIndex { get; init; }
    public required int[] Counts { get; init; }
    public required int AnsweredCount { get; init; }
    public required int PlayerCount { get; init; }
    public required int CorrectCount { get; init; }
    public string? Explanation { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = [];
    public int IhkPoints { get; init; }
    public QuestionKind Kind { get; init; } = QuestionKind.Single;
    public IReadOnlyList<int> CorrectIndexes { get; init; } = [];

    /// <summary>Typed questions: the most frequent answers (word cloud, wrong code outputs).</summary>
    public IReadOnlyList<TextAnswerCount> TextAnswers { get; init; } = [];

    public double? EstimateTarget { get; init; }
    public double? EstimateTolerance { get; init; }
    public string? EstimateUnit { get; init; }

    /// <summary>Estimate: who came closest to the target.</summary>
    public IReadOnlyList<ClosestGuess> Closest { get; init; } = [];
}
