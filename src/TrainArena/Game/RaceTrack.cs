namespace TrainArena.Game;

/// <summary>
/// Per-player progress of a race (#61): each player gets their own shuffled question order and
/// clock. Owns the race-only state that classic and exam rooms never need. Not thread-safe on its
/// own — <see cref="GameSession"/> only calls it while holding its lock.
/// </summary>
internal sealed class RaceTrack
{
    private const int DefaultTimeLimitSeconds = 20;

    private readonly Dictionary<string, PlayerRaceState> _races = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Give every player a shuffled copy of <paramref name="questions"/> and start their first clock.</summary>
    public void Start(IEnumerable<string> nicknames, IReadOnlyList<QuizQuestion> questions, DateTimeOffset nowUtc, Random random)
    {
        _races.Clear();
        foreach (var nickname in nicknames)
        {
            var order = ShuffleCopy(questions, random);
            _races[nickname] = new PlayerRaceState
            {
                Order = order,
                Index = 0,
                QuestionStartedAtUtc = nowUtc,
                EndsAtUtc = nowUtc + TimeLimit(order[0]),
            };
        }
    }

    /// <summary>The player's race when it still has an open question.</summary>
    public bool TryGetOpen(string nickname, out PlayerRaceState race)
    {
        if (_races.TryGetValue(nickname, out var found) && !found.Finished && found.Current is not null)
        {
            race = found;
            return true;
        }

        race = null!;
        return false;
    }

    public bool HasOpenQuestion(string nickname) => TryGetOpen(nickname, out _);

    public PlayerRaceSnapshot? Snapshot(string nickname) =>
        _races.TryGetValue(nickname, out var race)
            ? new PlayerRaceSnapshot(race.Order, race.Index, race.QuestionStartedAtUtc, race.EndsAtUtc)
            : null;

    /// <summary>(answered, total) for the scoreboard; players without a race show <paramref name="defaultTotal"/>.</summary>
    public (int Answered, int Total) Progress(string nickname, int defaultTotal) =>
        _races.TryGetValue(nickname, out var race)
            ? (race.AnsweredCount, race.Order.Count)
            : (0, defaultTotal);

    /// <summary>Earliest open question deadline over all players, or null.</summary>
    public DateTimeOffset? NextDeadline()
    {
        DateTimeOffset? earliest = null;
        foreach (var race in _races.Values)
        {
            if (race.Finished || race.EndsAtUtc is null)
            {
                continue;
            }

            if (earliest is null || race.EndsAtUtc.Value < earliest.Value)
            {
                earliest = race.EndsAtUtc;
            }
        }

        return earliest;
    }

    /// <summary>True when every one of <paramref name="nicknames"/> has a finished race.</summary>
    public bool AllFinished(IEnumerable<string> nicknames)
    {
        var any = false;
        foreach (var nickname in nicknames)
        {
            any = true;
            if (!_races.TryGetValue(nickname, out var race) || !race.Finished)
            {
                return false;
            }
        }

        return any;
    }

    /// <summary>Move the player to their next question (or finish them) and start its clock.</summary>
    public static ActiveQuestion? Advance(
        PlayerRaceState race,
        DateTimeOffset nowUtc)
    {
        race.Index++;
        if (race.Finished)
        {
            race.QuestionStartedAtUtc = null;
            race.EndsAtUtc = null;
            return null;
        }

        var next = race.Current!;
        race.QuestionStartedAtUtc = nowUtc;
        var endsAtUtc = nowUtc + TimeLimit(next);
        race.EndsAtUtc = endsAtUtc;
        return new ActiveQuestion(race.Index, race.Order.Count, next, nowUtc, endsAtUtc);
    }

    public static TimeSpan TimeLimit(QuizQuestion question) =>
        TimeSpan.FromSeconds(question.TimeLimitSeconds <= 0 ? DefaultTimeLimitSeconds : question.TimeLimitSeconds);

    private static List<T> ShuffleCopy<T>(IReadOnlyList<T> source, Random rng)
    {
        var list = source.ToList();
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }

        return list;
    }
}
