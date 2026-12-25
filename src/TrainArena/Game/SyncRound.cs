namespace TrainArena.Game;

/// <summary>
/// The question the whole room answers together (classic and exam mode, #61): the shared clock,
/// who answered what and whether it counted. Not thread-safe on its own — <see cref="GameSession"/>
/// only calls it while holding its lock.
/// </summary>
internal sealed class SyncRound
{
    private readonly Dictionary<string, PlayerAnswer> _answers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, bool> _countsAsCorrect = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, RoundResult> _results = new(StringComparer.OrdinalIgnoreCase);
    private bool _extraTimeUsed;

    public QuizQuestion? Question { get; private set; }
    public DateTimeOffset? StartedAtUtc { get; private set; }
    public DateTimeOffset? EndsAtUtc { get; private set; }

    /// <summary>The time window used for speed scoring (the original limit, not extensions).</summary>
    public TimeSpan ScoreLimit { get; private set; }

    /// <summary>Set while the host paused the question; the clock does not run then.</summary>
    public DateTimeOffset? PausedAtUtc { get; private set; }

    public bool IsPaused => PausedAtUtc is not null;

    public int AnswerCount => _answers.Count;
    public IReadOnlyDictionary<string, PlayerAnswer> AnswersByPlayer => _answers;

    public void Start(QuizQuestion question, DateTimeOffset nowUtc)
    {
        var limit = TimeSpan.FromSeconds(Math.Max(1, question.TimeLimitSeconds));
        ScoreLimit = limit;
        Question = question;
        StartedAtUtc = nowUtc;
        EndsAtUtc = nowUtc + limit;
        _answers.Clear();
        _countsAsCorrect.Clear();
        _results.Clear();
        _extraTimeUsed = false;
        PausedAtUtc = null;
    }

    public bool HasAnswered(string nickname) => _answers.ContainsKey(nickname);

    public void RecordAnswer(string nickname, PlayerAnswer answer, bool countsAsCorrect)
    {
        _answers[nickname] = answer;
        _countsAsCorrect[nickname] = countsAsCorrect;
    }

    /// <summary>Keep what the answer was worth until the reveal; the player must not learn it earlier.</summary>
    public void RecordResult(string nickname, RoundResult result) => _results[nickname] = result;

    /// <summary>The player's result of a scored question; null for polls and word clouds.</summary>
    public RoundResult? ResultOf(string nickname) =>
        Question is not { IsScored: true }
            ? null
            : _results.GetValueOrDefault(nickname, new RoundResult(AnswerOutcome.Missed, 0));

    /// <summary>True when the player answered correctly and the answer counted (not disrupted).</summary>
    public bool AnsweredCorrectly(string nickname) =>
        _countsAsCorrect.TryGetValue(nickname, out var ok) && ok;

    /// <summary>Streaks were applied; correctness must not count twice.</summary>
    public void ForgetCorrectness() => _countsAsCorrect.Clear();

    /// <summary>Stop the clock; returns the time that was left.</summary>
    public TimeSpan Pause(DateTimeOffset nowUtc)
    {
        PausedAtUtc = nowUtc;
        var left = EndsAtUtc!.Value - nowUtc;
        return left < TimeSpan.Zero ? TimeSpan.Zero : left;
    }

    /// <summary>
    /// Restart the clock. Start and end move by the paused time, so neither the time left nor the
    /// speed bonus changes because of the pause.
    /// </summary>
    public void Resume(DateTimeOffset nowUtc)
    {
        var paused = nowUtc - PausedAtUtc!.Value;
        StartedAtUtc = StartedAtUtc!.Value + paused;
        EndsAtUtc = EndsAtUtc!.Value + paused;
        PausedAtUtc = null;
    }

    /// <summary>Extend the shared clock (host TimePlus); returns the new end.</summary>
    public DateTimeOffset? Extend(TimeSpan by)
    {
        EndsAtUtc = EndsAtUtc!.Value + by;
        return EndsAtUtc;
    }

    /// <summary>Player ExtraTime extends the shared clock only once per question; null when already used.</summary>
    public DateTimeOffset? ExtendOnce(TimeSpan by)
    {
        if (_extraTimeUsed)
        {
            return null;
        }

        _extraTimeUsed = true;
        return Extend(by);
    }
}
