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
    private bool _extraTimeUsed;

    public QuizQuestion? Question { get; private set; }
    public DateTimeOffset? StartedAtUtc { get; private set; }
    public DateTimeOffset? EndsAtUtc { get; private set; }

    /// <summary>The time window used for speed scoring (the original limit, not extensions).</summary>
    public TimeSpan ScoreLimit { get; private set; }

    public int AnswerCount => _answers.Count;
    public IReadOnlyCollection<PlayerAnswer> Answers => _answers.Values;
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
        _extraTimeUsed = false;
    }

    public bool HasAnswered(string nickname) => _answers.ContainsKey(nickname);

    public void RecordAnswer(string nickname, PlayerAnswer answer, bool countsAsCorrect)
    {
        _answers[nickname] = answer;
        _countsAsCorrect[nickname] = countsAsCorrect;
    }

    /// <summary>True when the player answered correctly and the answer counted (not disrupted).</summary>
    public bool AnsweredCorrectly(string nickname) =>
        _countsAsCorrect.TryGetValue(nickname, out var ok) && ok;

    /// <summary>Streaks were applied; correctness must not count twice.</summary>
    public void ForgetCorrectness() => _countsAsCorrect.Clear();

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
