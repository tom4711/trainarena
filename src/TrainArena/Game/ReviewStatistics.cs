namespace TrainArena.Game;

/// <summary>
/// Per-question answer statistics for the end-of-game review. Sync rounds capture one stat when a
/// question closes; async races count answers as they come and materialize the stats once at the end.
/// Not thread-safe on its own — <see cref="GameSession"/> calls it under its lock.
/// </summary>
internal sealed class ReviewStatistics
{
    private readonly List<QuestionReviewStat> _stats = [];
    private IReadOnlyList<QuizQuestion> _raceQuestions = [];
    private int[][]? _raceOptionCounts;
    private int[]? _raceAnswered;
    private int[]? _raceCorrect;
    private int _racePlayers;

    public IReadOnlyList<QuestionReviewStat> Snapshot() => _stats.ToList();

    public void Reset()
    {
        _stats.Clear();
        _raceQuestions = [];
        _raceOptionCounts = null;
        _raceAnswered = null;
        _raceCorrect = null;
        _racePlayers = 0;
    }

    /// <summary>Sync round: record how the room answered <paramref name="question"/>.</summary>
    public void CaptureQuestion(
        int questionIndex,
        QuizQuestion question,
        IReadOnlyCollection<PlayerAnswer> answers,
        int connectedPlayers,
        int ihkPoints)
    {
        var counts = new int[question.Options.Length];
        var correct = 0;
        foreach (var answer in answers)
        {
            if (Count(question, answer, counts))
            {
                correct++;
            }
        }

        _stats.Add(new QuestionReviewStat
        {
            QuestionIndex = questionIndex,
            Text = question.Text,
            Options = question.Options.ToArray(),
            CorrectIndex = question.CorrectIndex,
            CorrectIndexes = question.CorrectIndexes.ToArray(),
            Kind = question.Kind,
            Counts = counts,
            AnsweredCount = answers.Count,
            PlayerCount = Math.Max(connectedPlayers, answers.Count),
            CorrectCount = correct,
            Explanation = question.Explanation,
            Tags = question.Tags,
            IhkPoints = ihkPoints,
        });
    }

    /// <summary>Race: start counting answers per question of the quiz.</summary>
    public void BeginRace(IReadOnlyList<QuizQuestion> questions, int playerCount)
    {
        _raceQuestions = questions;
        _racePlayers = playerCount;
        _raceOptionCounts = new int[questions.Count][];
        _raceAnswered = new int[questions.Count];
        _raceCorrect = new int[questions.Count];
        for (var i = 0; i < questions.Count; i++)
        {
            _raceOptionCounts[i] = new int[questions[i].Options.Length];
        }
    }

    public void RecordRaceAnswer(QuizQuestion question, PlayerAnswer answer)
    {
        if (_raceOptionCounts is null || _raceAnswered is null || _raceCorrect is null)
        {
            return;
        }

        var index = -1;
        for (var i = 0; i < _raceQuestions.Count; i++)
        {
            if (ReferenceEquals(_raceQuestions[i], question))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            return;
        }

        _raceAnswered[index]++;
        if (Count(question, answer, _raceOptionCounts[index]))
        {
            _raceCorrect[index]++;
        }
    }

    /// <summary>Race finished: turn the counters into review stats (once).</summary>
    public void CompleteRace()
    {
        if (_raceOptionCounts is null || _raceAnswered is null || _raceCorrect is null || _stats.Count > 0)
        {
            return;
        }

        for (var i = 0; i < _raceQuestions.Count; i++)
        {
            var question = _raceQuestions[i];
            _stats.Add(new QuestionReviewStat
            {
                QuestionIndex = i,
                Text = question.Text,
                Options = question.Options.ToArray(),
                CorrectIndex = question.CorrectIndex,
                CorrectIndexes = question.CorrectIndexes.ToArray(),
                Kind = question.Kind,
                Counts = _raceOptionCounts[i].ToArray(),
                AnsweredCount = _raceAnswered[i],
                PlayerCount = Math.Max(_racePlayers, _raceAnswered[i]),
                CorrectCount = _raceCorrect[i],
                Explanation = question.Explanation,
                Tags = question.Tags,
                IhkPoints = 0,
            });
        }
    }

    /// <summary>Multi/single: adds each chosen option (once) to <paramref name="counts"/>; returns whether the answer is right.</summary>
    private static bool Count(QuizQuestion question, PlayerAnswer answer, int[] counts)
    {
        var (invalid, correct) = AnswerGrading.Grade(question, answer);
        if (question.Kind == QuestionKind.Ordering)
        {
            // Ordering: count how often each option sat at its correct place.
            if (invalid is null)
            {
                for (var pos = 0; pos < answer.Indexes.Count; pos++)
                {
                    if (answer.Indexes[pos] == question.CorrectIndexes[pos])
                    {
                        counts[answer.Indexes[pos]]++;
                    }
                }
            }

            return invalid is null && correct;
        }

        foreach (var optionIndex in answer.Indexes.Distinct())
        {
            if (optionIndex >= 0 && optionIndex < counts.Length)
            {
                counts[optionIndex]++;
            }
        }

        return invalid is null && correct;
    }
}
