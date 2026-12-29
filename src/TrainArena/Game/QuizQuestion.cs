namespace TrainArena.Game;

/// <summary>Runtime question used by live rooms (mapped from persisted entities).</summary>
public sealed class QuizQuestion
{
    public required string Text { get; init; }
    public required string[] Options { get; init; }
    public required int CorrectIndex { get; init; }

    /// <summary>How players answer and how the answer is graded.</summary>
    public QuestionKind Kind { get; init; } = QuestionKind.Single;

    public QuestionKindTraits Traits => QuestionKindTraits.For(Kind);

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

    /// <summary>Typed answers (<see cref="QuestionKind.Text"/>): compare without case.</summary>
    public bool IgnoreCase { get; init; }

    /// <summary>Estimate: the right value. Secret until the reveal.</summary>
    public double EstimateTarget { get; init; }

    /// <summary>Estimate: allowed absolute distance from <see cref="EstimateTarget"/>.</summary>
    public double EstimateTolerance { get; init; }

    /// <summary>Estimate: optional unit shown while answering.</summary>
    public string? EstimateUnit { get; init; }

    /// <summary>False for polls and word clouds: no right answer, no points, no streak.</summary>
    public bool IsScored => Traits.IsScored;

    /// <summary>Players type their answer; <see cref="Options"/> (accepted answers) stay secret until the reveal.</summary>
    public bool IsTyped => Traits.IsTyped;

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

    /// <summary>Type the answer (e.g. code output); <see cref="QuizQuestion.Options"/> are the accepted answers.</summary>
    Text,

    /// <summary>Pick one option; no right answer, no points (opinion poll).</summary>
    Poll,

    /// <summary>Type a word; no right answer, no points; the reveal shows a word cloud.</summary>
    WordCloud,

    /// <summary>Type a number; right when it stays within <see cref="QuizQuestion.EstimateTolerance"/> of the target.</summary>
    Estimate,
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

    /// <summary>Result of the question that was just revealed; null outside the leaderboard phase and for unscored questions.</summary>
    public RoundResult? Round { get; init; }
}

/// <summary>What one question brought a player.</summary>
public readonly record struct RoundResult(AnswerOutcome Outcome, int Points);

public enum AnswerOutcome
{
    /// <summary>No answer in time.</summary>
    Missed,
    Wrong,
    /// <summary>Hit by a Störimpuls: the answer did not count, right or wrong.</summary>
    Disrupted,
    Correct
}
