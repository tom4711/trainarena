namespace TrainArena.Game;

/// <summary>Runtime question used by live rooms (mapped from persisted entities).</summary>
public sealed class QuizQuestion
{
    public required string Text { get; init; }
    public required string[] Options { get; init; }
    public required int CorrectIndex { get; init; }

    /// <summary>How players answer and how the answer is graded.</summary>
    public QuestionKind Kind { get; init; } = QuestionKind.Single;

    private readonly IReadOnlyList<int>? _correctIndexes;

    /// <summary>
    /// The right options: one index for single choice, the full set for multi-select.
    /// Defaults to <see cref="CorrectIndex"/>.
    /// </summary>
    public IReadOnlyList<int> CorrectIndexes
    {
        get => _correctIndexes ?? [CorrectIndex];
        init => _correctIndexes = value;
    }

    public int TimeLimitSeconds { get; init; } = 20;
    public string? ImageUrl { get; init; }
    public string? Explanation { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = [];
    public int Points { get; init; }
}

/// <summary>Answer mechanics of a question (true/false is single choice with two options).</summary>
public enum QuestionKind
{
    Single,
    MultiSelect,

    /// <summary>Put all options in the right order; <see cref="QuizQuestion.CorrectIndexes"/> is the sequence.</summary>
    Ordering,
}

public enum GamePhase
{
    Lobby,
    Racing,
    QuestionActive,
    Leaderboard,
    Finished
}

public sealed class LeaderboardEntry
{
    public required string Nickname { get; init; }
    public required int Score { get; init; }
}
