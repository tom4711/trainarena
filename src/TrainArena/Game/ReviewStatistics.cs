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
    private Dictionary<string, int>[]? _raceTexts;
    public const int MaxTextAnswers = 30;

    // nickname → question index (quiz order in races, play order otherwise) → answered correctly
    private readonly Dictionary<string, Dictionary<int, bool>> _perPlayer = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<QuestionReviewStat> Snapshot() => _stats.ToList();

    /// <summary>Per player and question: whether the answer was right; missing = not answered.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<int, bool>> PlayerResults() =>
        _perPlayer.ToDictionary(
            kv => kv.Key,
            kv => (IReadOnlyDictionary<int, bool>)new Dictionary<int, bool>(kv.Value),
            StringComparer.OrdinalIgnoreCase);

    private void RecordPlayer(string nickname, int questionIndex, bool correct)
    {
        if (!_perPlayer.TryGetValue(nickname, out var byQuestion))
        {
            byQuestion = [];
            _perPlayer[nickname] = byQuestion;
        }

        byQuestion[questionIndex] = correct;
    }

    public void Reset()
    {
        _stats.Clear();
        _raceQuestions = [];
        _raceOptionCounts = null;
        _raceAnswered = null;
        _raceCorrect = null;
        _racePlayers = 0;
        _raceTexts = null;
        _perPlayer.Clear();
    }

    /// <summary>Sync round: record how the room answered <paramref name="question"/>.</summary>
    public void CaptureQuestion(
        int questionIndex,
        QuizQuestion question,
        IReadOnlyDictionary<string, PlayerAnswer> answersByPlayer,
        int connectedPlayers,
        int ihkPoints)
    {
        var counts = new int[question.Options.Length];
        var correct = 0;
        var texts = new Dictionary<string, int>(TextKeyComparer(question));
        foreach (var (nickname, answer) in answersByPlayer)
        {
            var right = Count(question, answer, counts);
            Tally(question, answer, texts);
            if (question.IsScored)
            {
                RecordPlayer(nickname, questionIndex, right);
            }

            if (right)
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
            TextAnswers = TopTexts(question, texts),
            AnsweredCount = answersByPlayer.Count,
            PlayerCount = Math.Max(connectedPlayers, answersByPlayer.Count),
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
        _raceTexts = new Dictionary<string, int>[questions.Count];
        for (var i = 0; i < questions.Count; i++)
        {
            _raceTexts[i] = new Dictionary<string, int>(TextKeyComparer(questions[i]));
            _raceOptionCounts[i] = new int[questions[i].Options.Length];
        }
    }

    public void RecordRaceAnswer(string nickname, QuizQuestion question, PlayerAnswer answer)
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
        var right = Count(question, answer, _raceOptionCounts[index]);
        if (_raceTexts is not null)
        {
            Tally(question, answer, _raceTexts[index]);
        }

        if (question.IsScored)
        {
            RecordPlayer(nickname, index, right);
        }
        if (right)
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
                TextAnswers = _raceTexts is null ? [] : TopTexts(question, _raceTexts[i]),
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
        if (question.IsTyped)
        {
            // Code output: count which accepted answer was typed.
            if (invalid is null && question.Kind == QuestionKind.Text)
            {
                var match = AnswerGrading.MatchingAnswer(question, AnswerGrading.NormalizeTyped(answer.Text));
                if (match >= 0 && match < counts.Length)
                {
                    counts[match]++;
                }
            }

            return invalid is null && correct;
        }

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

    /// <summary>Word clouds ignore case ("Docker" = "docker"); code output follows the question.</summary>
    private static StringComparer TextKeyComparer(QuizQuestion question) =>
        question.Kind == QuestionKind.WordCloud || question.IgnoreCase
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;

    private static void Tally(QuizQuestion question, PlayerAnswer answer, Dictionary<string, int> texts)
    {
        if (!question.IsTyped)
        {
            return;
        }

        var typed = AnswerGrading.NormalizeTyped(answer.Text);
        if (typed.Length == 0)
        {
            return;
        }

        texts[typed] = texts.TryGetValue(typed, out var n) ? n + 1 : 1;
    }

    private static IReadOnlyList<TextAnswerCount> TopTexts(QuizQuestion question, Dictionary<string, int> texts) =>
        texts
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .Take(MaxTextAnswers)
            .Select(kv => new TextAnswerCount(
                kv.Key,
                kv.Value,
                question.Kind == QuestionKind.Text && AnswerGrading.MatchingAnswer(question, kv.Key) >= 0))
            .ToList();
}
