using TrainArena.Game.PowerUps;

namespace TrainArena.Game;

public sealed record AsyncSubmitResult(
    bool Ok,
    string? Error,
    int PointsAwarded,
    bool Correct,
    bool CountsAsCorrect,
    int CorrectIndex,
    string? Explanation,
    bool PlayerFinished,
    bool RaceFinished,
    QuizQuestion? NextQuestion,
    DateTimeOffset? NextStartedAtUtc,
    DateTimeOffset? NextEndsAtUtc,
    int NextIndex,
    int Total,
    StreakGrant? StreakGrant = null);

/// <summary>
/// In-memory state for one live room (aggregate root). All state changes happen under one lock;
/// only immutable snapshots leave the session. Power-up rules live in <see cref="PowerUpEngine"/>,
/// review statistics in <see cref="ReviewStatistics"/>.
/// </summary>
public sealed class GameSession
{
    private const int ExtraTimeSeconds = 5;

    private readonly object _gate = new();
    private readonly Random _random;
    private readonly List<PlayerInfo> _players = new();
    private readonly Dictionary<string, int> _answersThisQuestion =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, bool> _correctThisQuestion =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, PlayerRaceState> _races =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly PowerUpEngine _powerUps;
    private readonly ReviewStatistics _review = new();
    private List<QuizQuestion> _quizQuestions = new();
    private bool _roomExtraTimeExtendedThisQuestion;
    private TimeSpan _questionScoreLimit;
    private int[] _ihkPointsPerQuestion = [];

    public GameSession(
        string code,
        string hostConnectionId,
        Guid quizId,
        PowerUpRoomConfig? powerUpConfig = null,
        AutoAdvanceOptions? autoAdvance = null,
        bool examMode = false,
        bool asyncRaceEnabled = false,
        Random? random = null)
        : this(
            code,
            hostConnectionId,
            quizId,
            powerUpConfig,
            autoAdvance,
            GameModes.Resolve(examMode, asyncRaceEnabled),
            random)
    {
    }

    public GameSession(
        string code,
        string hostConnectionId,
        Guid quizId,
        PowerUpRoomConfig? powerUpConfig,
        AutoAdvanceOptions? autoAdvance,
        GameMode mode,
        Random? random = null)
    {
        Code = code;
        HostConnectionId = hostConnectionId;
        QuizId = quizId;
        Mode = mode;
        _random = random ?? Random.Shared;

        var pu = powerUpConfig ?? PowerUpRoomConfig.CreateDefault();
        if (mode == GameMode.Exam)
        {
            pu.Enabled = false;
            pu.HostEventsEnabled = false;
        }

        _powerUps = new PowerUpEngine(pu, _random);
        AutoAdvance = autoAdvance ?? AutoAdvanceOptions.CreateDefault();
        if (mode == GameMode.AsyncRace)
        {
            AutoAdvance.Enabled = false;
        }
    }

    public PowerUpRoomConfig PowerUpConfig => _powerUps.Config;
    public AutoAdvanceOptions AutoAdvance { get; }
    public GameMode Mode { get; }
    public bool ExamMode => Mode == GameMode.Exam;
    public bool AsyncRaceEnabled => Mode == GameMode.AsyncRace;

    public string Code { get; }
    public string HostConnectionId { get; private set; }
    public Guid QuizId { get; }
    // Round state is written under _gate; the getters lock too, so readers never see torn
    // DateTimeOffset? values (Monitor is reentrant, so internal use under the lock is fine).
    private GamePhase _phase = GamePhase.Lobby;
    private QuizQuestion? _currentQuestion;
    private DateTimeOffset? _questionStartedAtUtc;
    private DateTimeOffset? _questionEndsAtUtc;
    private int _questionIndex = -1;

    public GamePhase Phase
    {
        get { lock (_gate) { return _phase; } }
        private set => _phase = value;
    }

    public QuizQuestion? CurrentQuestion
    {
        get { lock (_gate) { return _currentQuestion; } }
        private set => _currentQuestion = value;
    }

    public DateTimeOffset? QuestionStartedAtUtc
    {
        get { lock (_gate) { return _questionStartedAtUtc; } }
        private set => _questionStartedAtUtc = value;
    }

    public DateTimeOffset? QuestionEndsAtUtc
    {
        get { lock (_gate) { return _questionEndsAtUtc; } }
        private set => _questionEndsAtUtc = value;
    }

    public int QuestionIndex
    {
        get { lock (_gate) { return _questionIndex; } }
        private set => _questionIndex = value;
    }

    /// <summary>
    /// The active sync-round question with its timing, read in one step under the lock, or null
    /// when no question is active.
    /// </summary>
    public ActiveQuestion? GetActiveQuestion()
    {
        lock (_gate)
        {
            if (_phase != GamePhase.QuestionActive || _currentQuestion is null
                || _questionStartedAtUtc is null || _questionEndsAtUtc is null)
            {
                return null;
            }

            return new ActiveQuestion(
                _questionIndex,
                _quizQuestions.Count,
                _currentQuestion,
                _questionStartedAtUtc.Value,
                _questionEndsAtUtc.Value);
        }
    }

    /// <summary>Leaderboard position (index, count, more questions) read in one step under the lock.</summary>
    public RoundProgress GetRoundProgress()
    {
        lock (_gate)
        {
            return new RoundProgress(_questionIndex, _quizQuestions.Count, _questionIndex + 1 < _quizQuestions.Count);
        }
    }

    public IReadOnlyList<QuestionReviewStat> Review
    {
        get
        {
            lock (_gate)
            {
                return _review.Snapshot();
            }
        }
    }

    public int QuestionCount
    {
        get
        {
            lock (_gate)
            {
                return _quizQuestions.Count;
            }
        }
    }

    public int ConnectedPlayerCount
    {
        get
        {
            lock (_gate)
            {
                return _players.Count(p => p.IsConnected);
            }
        }
    }

    public bool HasMoreQuestions
    {
        get
        {
            lock (_gate)
            {
                return QuestionIndex + 1 < _quizQuestions.Count;
            }
        }
    }

    /// <summary>Immutable copies of all players, taken under the lock.</summary>
    public IReadOnlyList<PlayerSnapshot> Players
    {
        get
        {
            lock (_gate)
            {
                return _players.Select(p => p.ToSnapshot()).ToList();
            }
        }
    }

    public bool IsHost(string connectionId) =>
        string.Equals(HostConnectionId, connectionId, StringComparison.Ordinal);

    public PlayerSnapshot? FindPlayerByConnection(string connectionId)
    {
        lock (_gate)
        {
            return _players.FirstOrDefault(p => p.ConnectionId == connectionId)?.ToSnapshot();
        }
    }

    public PlayerSnapshot? FindPlayer(string nickname)
    {
        lock (_gate)
        {
            return FindPlayerByNickname(nickname)?.ToSnapshot();
        }
    }

    // ── Setup ──────────────────────────────────────────────────────────────

    public void SetQuestions(IReadOnlyList<QuizQuestion> questions)
    {
        ArgumentNullException.ThrowIfNull(questions);
        lock (_gate)
        {
            _quizQuestions = questions.ToList();
            QuestionIndex = -1;
            _review.Reset();
            _ihkPointsPerQuestion = ExamMode
                ? IhkGrading.NormalizeToHundred(_quizQuestions.Select(q => q.Points).ToList())
                : [];
        }
    }

    public int GetIhkPointsForQuestion(int index)
    {
        lock (_gate)
        {
            return IhkPointsAt(index);
        }
    }

    public IReadOnlyList<IhkPlayerResult> GetIhkResults()
    {
        lock (_gate)
        {
            return _players
                .OrderByDescending(p => p.Score)
                .ThenBy(p => p.Nickname, StringComparer.OrdinalIgnoreCase)
                .Select(p =>
                {
                    var points = Math.Clamp(p.Score, 0, IhkGrading.MaxPoints);
                    var grade = IhkGrading.GradeFromPoints(points);
                    return new IhkPlayerResult(p.Nickname, points, grade, IhkGrading.IsPassed(points));
                })
                .ToList();
        }
    }

    // ── Players / connections ─────────────────────────────────────────────

    public (bool ok, string? error) TryJoin(string nickname, string connectionId)
    {
        var trimmed = nickname?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            return (false, GameErrors.NicknameRequired);
        }

        lock (_gate)
        {
            if (Phase != GamePhase.Lobby)
            {
                return (false, GameErrors.GameAlreadyStarted);
            }

            var existing = FindPlayerByNickname(trimmed);
            if (existing is not null)
            {
                if (existing.IsConnected)
                {
                    return (false, GameErrors.NicknameTaken);
                }

                // Soft rejoin via JoinRoom after disconnect.
                existing.ConnectionId = connectionId;
                existing.IsConnected = true;
                _powerUps.EnsureState(trimmed);
                return (true, null);
            }

            _players.Add(new PlayerInfo
            {
                Nickname = trimmed,
                ConnectionId = connectionId,
                IsConnected = true
            });
            _powerUps.GrantStarter(trimmed);
            return (true, null);
        }
    }

    public (bool ok, string? error) TryRejoin(string nickname, string connectionId)
    {
        var trimmed = nickname?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            return (false, GameErrors.NicknameRequired);
        }

        lock (_gate)
        {
            var player = FindPlayerByNickname(trimmed);
            if (player is null)
            {
                return (false, GameErrors.UnknownNickname);
            }

            player.ConnectionId = connectionId;
            player.IsConnected = true;
            _powerUps.EnsureState(trimmed);
            return (true, null);
        }
    }

    public bool TryRebindHost(string connectionId)
    {
        lock (_gate)
        {
            HostConnectionId = connectionId;
            return true;
        }
    }

    public bool MarkDisconnected(string connectionId)
    {
        lock (_gate)
        {
            var player = _players.FirstOrDefault(p => p.ConnectionId == connectionId);
            if (player is null)
            {
                return false;
            }

            player.IsConnected = false;
            return true;
        }
    }

    /// <summary>Immutable copy of the player's power-up state, or null for unknown players.</summary>
    public PowerUpStateSnapshot? GetPowerUpState(string nickname)
    {
        lock (_gate)
        {
            return _powerUps.Snapshot(nickname);
        }
    }

    // ── Sync rounds (classic / exam) ──────────────────────────────────────

    public QuizQuestion? PeekNextQuestion()
    {
        lock (_gate)
        {
            var next = QuestionIndex + 1;
            if (next < 0 || next >= _quizQuestions.Count)
            {
                return null;
            }

            return _quizQuestions[next];
        }
    }

    public (bool ok, string? error) StartQuestion(QuizQuestion question, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(question);
        var n = question.Options.Length;
        if (n is < 2 or > 6)
        {
            return (false, GameErrors.OptionsRange);
        }

        if (question.CorrectIndex < 0 || question.CorrectIndex >= n)
        {
            return (false, GameErrors.InvalidCorrectIndex);
        }

        lock (_gate)
        {
            if (_players.Count < 1)
            {
                return (false, GameErrors.NeedPlayer);
            }

            if (Phase is not (GamePhase.Lobby or GamePhase.Leaderboard))
            {
                return (false, GameErrors.CannotStartQuestion);
            }

            var limit = TimeSpan.FromSeconds(Math.Max(1, question.TimeLimitSeconds));
            _questionScoreLimit = limit;
            CurrentQuestion = question;
            QuestionIndex++;
            QuestionStartedAtUtc = nowUtc;
            QuestionEndsAtUtc = nowUtc + limit;
            _answersThisQuestion.Clear();
            _correctThisQuestion.Clear();
            _powerUps.ResetForNewQuestion();
            _roomExtraTimeExtendedThisQuestion = false;
            Phase = GamePhase.QuestionActive;
            return (true, null);
        }
    }

    public (bool ok, string? error, int points) SubmitAnswer(
        string connectionId,
        int optionIndex,
        DateTimeOffset serverUtc)
    {
        lock (_gate)
        {
            if (Phase != GamePhase.QuestionActive || CurrentQuestion is null
                || QuestionStartedAtUtc is null || QuestionEndsAtUtc is null)
            {
                return (false, GameErrors.NoActiveQuestion, 0);
            }

            if (serverUtc > QuestionEndsAtUtc.Value)
            {
                return (false, GameErrors.QuestionEnded, 0);
            }

            var player = FindConnectedPlayer(connectionId);
            if (player is null)
            {
                return (false, GameErrors.NotInRoom, 0);
            }

            if (_answersThisQuestion.ContainsKey(player.Nickname))
            {
                return (false, GameErrors.AlreadyAnswered, 0);
            }

            if (optionIndex < 0 || optionIndex >= CurrentQuestion.Options.Length)
            {
                return (false, GameErrors.InvalidOption, 0);
            }

            _answersThisQuestion[player.Nickname] = optionIndex;
            var correct = optionIndex == CurrentQuestion.CorrectIndex;
            // Disrupted answers never score and do not count for streak.
            var countsAsCorrect = correct && !_powerUps.IsDisrupted(player.Nickname);
            _correctThisQuestion[player.Nickname] = countsAsCorrect;
            var points = ScoreAnswer(
                player.Nickname,
                countsAsCorrect,
                serverUtc,
                QuestionStartedAtUtc.Value,
                _questionScoreLimit);

            player.Score += points;
            return (true, null, points);
        }
    }

    /// <summary>True when the clock ran out or every connected player has answered.</summary>
    public bool ShouldEndQuestion(DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            return CanEndQuestionNow(nowUtc);
        }
    }

    public bool TryEndQuestion(DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            if (!CanEndQuestionNow(nowUtc))
            {
                return false;
            }

            RevealCurrentQuestion();
            return true;
        }
    }

    /// <summary>
    /// End the active question now (reveal): captures review stats, expires unused Double and
    /// applies streak rewards. Returns false when no question is active.
    /// </summary>
    public bool ForceEndQuestion()
    {
        lock (_gate)
        {
            if (Phase != GamePhase.QuestionActive)
            {
                return false;
            }

            RevealCurrentQuestion();
            return true;
        }
    }

    /// <summary>
    /// The full end-of-question transition in one atomic step: reveal (stats, streak rewards) and
    /// move to the leaderboard. Returns null when no question is active (e.g. a timer lost the race).
    /// </summary>
    public QuestionClosed? CloseQuestion()
    {
        lock (_gate)
        {
            return CloseQuestionUnlocked();
        }
    }

    /// <summary>
    /// <see cref="CloseQuestion"/>, but only when the active question is due at
    /// <paramref name="nowUtc"/> (clock ran out or every connected player answered). Check and close
    /// happen under one lock, so a stale timer or a late caller cannot close a newer question early.
    /// </summary>
    public QuestionClosed? CloseQuestionIfDue(DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            if (!CanEndQuestionNow(nowUtc))
            {
                return null;
            }

            return CloseQuestionUnlocked();
        }
    }

    private QuestionClosed? CloseQuestionUnlocked()
    {
        if (_phase != GamePhase.QuestionActive || _currentQuestion is null)
        {
            return null;
        }

        var question = _currentQuestion;
        var grants = RevealCurrentQuestion();
        _phase = GamePhase.Leaderboard;
        return new QuestionClosed(
            question.CorrectIndex,
            _questionIndex,
            _quizQuestions.Count,
            ExamMode ? null : question.Explanation,
            grants);
    }

    public void ShowLeaderboard()
    {
        lock (_gate)
        {
            if (Phase != GamePhase.Reveal)
            {
                return;
            }

            Phase = GamePhase.Leaderboard;
        }
    }

    public (bool ok, string? error) TryFinish()
    {
        lock (_gate)
        {
            if (Phase != GamePhase.Leaderboard)
            {
                return (false, GameErrors.FinishOnlyLeaderboard);
            }

            if (QuestionIndex + 1 < _quizQuestions.Count)
            {
                return (false, GameErrors.MoreQuestions);
            }

            Phase = GamePhase.Finished;
            return (true, null);
        }
    }

    public IReadOnlyList<LeaderboardEntry> GetLeaderboard()
    {
        lock (_gate)
        {
            return _players
                .OrderByDescending(p => p.Score)
                .ThenBy(p => p.Nickname, StringComparer.OrdinalIgnoreCase)
                .Select(p => new LeaderboardEntry { Nickname = p.Nickname, Score = p.Score })
                .ToList();
        }
    }

    // ── Power-ups ─────────────────────────────────────────────────────────

    public (bool ok, string? error, PowerUpUseResult? result) TryUsePowerUp(
        string connectionId,
        PowerUpId powerUpId,
        string? targetNickname = null)
    {
        lock (_gate)
        {
            if (!PowerUpConfig.Enabled)
            {
                return (false, GameErrors.PowerUpsDisabled, null);
            }

            var asyncRace = AsyncRaceEnabled && Phase == GamePhase.AsyncRacing;
            if (!asyncRace && (Phase != GamePhase.QuestionActive || CurrentQuestion is null))
            {
                return (false, GameErrors.NoActiveQuestion, null);
            }

            var player = FindConnectedPlayer(connectionId);
            if (player is null)
            {
                return (false, GameErrors.NotInRoom, null);
            }

            return asyncRace
                ? UseRacePowerUp(player, powerUpId, targetNickname)
                : UseRoundPowerUp(player, powerUpId, targetNickname);
        }
    }

    public (bool ok, string? error, DateTimeOffset? newEndsAtUtc) TryHostArenaEvent(
        string hostConnectionId,
        PowerUpId powerUpId)
    {
        lock (_gate)
        {
            if (!PowerUpConfig.Enabled)
            {
                return (false, GameErrors.PowerUpsDisabled, null);
            }

            if (!PowerUpConfig.HostEventsEnabled)
            {
                return (false, GameErrors.HostEventsDisabled, null);
            }

            if (Phase != GamePhase.QuestionActive || CurrentQuestion is null)
            {
                return (false, GameErrors.NoActiveQuestion, null);
            }

            if (!string.Equals(HostConnectionId, hostConnectionId, StringComparison.Ordinal))
            {
                return (false, GameErrors.HostOnly, null);
            }

            return _powerUps.UseHostEvent(powerUpId, () =>
            {
                QuestionEndsAtUtc = QuestionEndsAtUtc!.Value.AddSeconds(ExtraTimeSeconds);
                return QuestionEndsAtUtc;
            });
        }
    }

    public IReadOnlyList<string> GetAsyncDisruptTargets(string connectionId)
    {
        lock (_gate)
        {
            if (!AsyncRaceEnabled || Phase != GamePhase.AsyncRacing)
            {
                return Array.Empty<string>();
            }

            var player = FindConnectedPlayer(connectionId);
            if (player is null)
            {
                return Array.Empty<string>();
            }

            return GetRaceDisruptCandidates(player.Nickname);
        }
    }

    // ── Async race ────────────────────────────────────────────────────────

    public (bool ok, string? error) StartAsyncRace(DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            if (!AsyncRaceEnabled) return (false, GameErrors.NoAsyncMode);
            if (Phase != GamePhase.Lobby) return (false, GameErrors.InvalidPhase);
            if (_quizQuestions.Count == 0) return (false, GameErrors.NoQuestions);
            if (_players.Count == 0) return (false, GameErrors.NoPlayers);

            _races.Clear();
            foreach (var p in _players)
            {
                var order = ShuffleCopy(_quizQuestions, _random);
                _races[p.Nickname] = new PlayerRaceState
                {
                    Order = order,
                    Index = 0,
                    QuestionStartedAtUtc = nowUtc,
                    EndsAtUtc = nowUtc + QuestionTimeLimit(order[0]),
                };
            }

            _review.BeginRace(_quizQuestions, _players.Count);
            Phase = GamePhase.AsyncRacing;
            return (true, null);
        }
    }

    public IReadOnlyList<AsyncScoreboardEntry> GetAsyncScoreboard()
    {
        lock (_gate)
        {
            return _players
                .Select(p =>
                {
                    var race = _races.GetValueOrDefault(p.Nickname);
                    var total = race?.Order.Count ?? _quizQuestions.Count;
                    var answered = race?.AnsweredCount ?? 0;
                    return new AsyncScoreboardEntry(p.Nickname, p.Score, answered, total);
                })
                .OrderByDescending(e => e.Score)
                .ThenBy(e => e.Nickname, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    public PlayerRaceSnapshot? GetRaceState(string nickname)
    {
        lock (_gate)
        {
            if (!_races.TryGetValue(nickname, out var race))
            {
                return null;
            }

            return new PlayerRaceSnapshot(
                race.Order,
                race.Index,
                race.QuestionStartedAtUtc,
                race.EndsAtUtc);
        }
    }

    /// <summary>Earliest per-player question deadline of the running race, or null.</summary>
    public DateTimeOffset? GetNextRaceDeadline()
    {
        lock (_gate)
        {
            if (Phase != GamePhase.AsyncRacing)
            {
                return null;
            }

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
    }

    /// <summary>
    /// Answer the player's current race question: scores it, advances the player and applies the
    /// streak reward (see <see cref="AsyncSubmitResult.StreakGrant"/>).
    /// </summary>
    public AsyncSubmitResult SubmitAsyncAnswer(
        string nickname,
        int optionIndex,
        DateTimeOffset nowUtc,
        int? expectedQuestionIndex = null)
    {
        lock (_gate)
        {
            if (Phase != GamePhase.AsyncRacing)
            {
                return AsyncSubmitFail(GameErrors.NoAsyncRace);
            }

            var player = FindPlayerByNickname(nickname);
            if (player is null)
            {
                return AsyncSubmitFail(GameErrors.NotInRoom);
            }

            if (!_races.TryGetValue(player.Nickname, out var race) || race.Finished)
            {
                return AsyncSubmitFail(GameErrors.NoActiveQuestion);
            }

            if (expectedQuestionIndex is not null && expectedQuestionIndex.Value != race.Index)
            {
                return AsyncSubmitFail(GameErrors.QuestionAlreadyAdvanced);
            }

            var question = race.Current;
            if (question is null)
            {
                return AsyncSubmitFail(GameErrors.NoActiveQuestion);
            }

            if (race.EndsAtUtc is not null && nowUtc >= race.EndsAtUtc.Value)
            {
                return AsyncSubmitFail(GameErrors.QuestionEnded);
            }

            if (optionIndex < 0 || optionIndex >= question.Options.Length)
            {
                return AsyncSubmitFail(GameErrors.InvalidOption);
            }

            var correct = optionIndex == question.CorrectIndex;
            var countsAsCorrect = correct && !_powerUps.IsDisrupted(player.Nickname);
            var startedAt = race.QuestionStartedAtUtc ?? nowUtc;
            var points = ScoreAnswer(player.Nickname, countsAsCorrect, nowUtc, startedAt, QuestionTimeLimit(question));
            player.Score += points;
            _review.RecordRaceAnswer(question, optionIndex);

            return AdvanceRacePlayer(player.Nickname, race, question, nowUtc, points, correct, countsAsCorrect);
        }
    }

    /// <summary>
    /// If the player's race question has expired, count it as wrong (streak reset) and advance them.
    /// </summary>
    public (bool timedOut, AsyncSubmitResult? result) TryTimeoutAsyncPlayer(
        string nickname,
        DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            if (Phase != GamePhase.AsyncRacing)
            {
                return (false, null);
            }

            if (!_races.TryGetValue(nickname, out var race) || race.Finished)
            {
                return (false, null);
            }

            if (race.EndsAtUtc is null || nowUtc < race.EndsAtUtc.Value)
            {
                return (false, null);
            }

            var question = race.Current;
            if (question is null)
            {
                return (false, null);
            }

            // Consume one-shot effects (Double, Disrupt) exactly as a wrong answer would.
            _ = _powerUps.ApplyScoreModifiers(nickname, 0, ExamMode);

            var result = AdvanceRacePlayer(
                nickname,
                race,
                question,
                nowUtc,
                pointsAwarded: 0,
                correct: false,
                countsAsCorrect: false);

            return (true, result);
        }
    }

    // ── Private helpers (all called under _gate) ──────────────────────────

    private PlayerInfo? FindPlayerByNickname(string nickname) =>
        _players.FirstOrDefault(p =>
            string.Equals(p.Nickname, nickname, StringComparison.OrdinalIgnoreCase));

    private PlayerInfo? FindConnectedPlayer(string connectionId) =>
        _players.FirstOrDefault(p => p.ConnectionId == connectionId && p.IsConnected);

    private int IhkPointsAt(int index) =>
        index >= 0 && index < _ihkPointsPerQuestion.Length ? _ihkPointsPerQuestion[index] : 0;

    private bool CanEndQuestionNow(DateTimeOffset nowUtc)
    {
        if (Phase != GamePhase.QuestionActive || QuestionEndsAtUtc is null)
        {
            return false;
        }

        var expectedAnswers = Math.Max(1, _players.Count(p => p.IsConnected));
        return nowUtc >= QuestionEndsAtUtc.Value || _answersThisQuestion.Count >= expectedAnswers;
    }

    /// <summary>QuestionActive → Reveal: review stats, Double expires, streak rewards.</summary>
    private IReadOnlyList<StreakGrant> RevealCurrentQuestion()
    {
        if (CurrentQuestion is not null)
        {
            _review.CaptureQuestion(
                QuestionIndex,
                CurrentQuestion,
                _answersThisQuestion.Values.ToList(),
                _players.Count(p => p.IsConnected),
                IhkPointsAt(QuestionIndex));
        }

        _powerUps.ClearDoubleForAll();
        var grants = new List<StreakGrant>();
        foreach (var player in _players)
        {
            var answeredCorrectly = _correctThisQuestion.TryGetValue(player.Nickname, out var ok) && ok;
            var grant = _powerUps.AdvanceStreak(player.Nickname, answeredCorrectly);
            if (grant is not null)
            {
                grants.Add(grant);
            }
        }

        _correctThisQuestion.Clear();
        Phase = GamePhase.Reveal;
        return grants;
    }

    private (bool ok, string? error, PowerUpUseResult? result) UseRoundPowerUp(
        PlayerInfo player,
        PowerUpId powerUpId,
        string? targetNickname)
    {
        if (_answersThisQuestion.ContainsKey(player.Nickname))
        {
            return (false, GameErrors.AlreadyAnswered, null);
        }

        return _powerUps.UsePlayerPowerUp(
            player.Nickname,
            powerUpId,
            targetNickname,
            CurrentQuestion!,
            () => GetRoundDisruptCandidates(player.Nickname),
            () =>
            {
                // ExtraTime extends the shared room clock once per question.
                if (_roomExtraTimeExtendedThisQuestion)
                {
                    return null;
                }

                QuestionEndsAtUtc = QuestionEndsAtUtc!.Value.AddSeconds(ExtraTimeSeconds);
                _roomExtraTimeExtendedThisQuestion = true;
                return QuestionEndsAtUtc;
            });
    }

    private (bool ok, string? error, PowerUpUseResult? result) UseRacePowerUp(
        PlayerInfo player,
        PowerUpId powerUpId,
        string? targetNickname)
    {
        if (!_races.TryGetValue(player.Nickname, out var race) || race.Finished || race.Current is null)
        {
            return (false, GameErrors.NoActiveQuestion, null);
        }

        return _powerUps.UsePlayerPowerUp(
            player.Nickname,
            powerUpId,
            targetNickname,
            race.Current,
            () => GetRaceDisruptCandidates(player.Nickname),
            () =>
            {
                // ExtraTime extends only this player's race clock.
                if (race.EndsAtUtc is null)
                {
                    return null;
                }

                race.EndsAtUtc = race.EndsAtUtc.Value.AddSeconds(ExtraTimeSeconds);
                return race.EndsAtUtc;
            });
    }

    private List<string> GetRaceDisruptCandidates(string actorNickname) =>
        _players
            .Where(p =>
                p.IsConnected
                && !string.Equals(p.Nickname, actorNickname, StringComparison.OrdinalIgnoreCase)
                && _races.TryGetValue(p.Nickname, out var race)
                && !race.Finished
                && race.Current is not null)
            .Select(p => p.Nickname)
            .ToList();

    private List<string> GetRoundDisruptCandidates(string actorNickname) =>
        _players
            .Where(p =>
                p.IsConnected
                && !string.Equals(p.Nickname, actorNickname, StringComparison.OrdinalIgnoreCase)
                && !_answersThisQuestion.ContainsKey(p.Nickname))
            .Select(p => p.Nickname)
            .ToList();

    private int ScoreAnswer(
        string nickname,
        bool countsAsCorrect,
        DateTimeOffset answeredAtUtc,
        DateTimeOffset questionStartedAtUtc,
        TimeSpan scoreLimit)
    {
        var basePoints = ExamMode
            ? (countsAsCorrect ? IhkPointsAt(QuestionIndex) : 0)
            : Scoring.Score(countsAsCorrect, answeredAtUtc - questionStartedAtUtc, scoreLimit);
        return _powerUps.ApplyScoreModifiers(nickname, basePoints, ExamMode);
    }

    private AsyncSubmitResult AdvanceRacePlayer(
        string nickname,
        PlayerRaceState race,
        QuizQuestion answeredQuestion,
        DateTimeOffset nowUtc,
        int pointsAwarded,
        bool correct,
        bool countsAsCorrect)
    {
        _powerUps.ResetPlayerForNextQuestion(nickname);
        var streakGrant = _powerUps.AdvanceStreak(nickname, countsAsCorrect);

        race.Index++;
        var playerFinished = race.Finished;
        QuizQuestion? nextQuestion = null;
        DateTimeOffset? nextStartedAtUtc = null;
        DateTimeOffset? nextEndsAtUtc = null;

        if (!playerFinished)
        {
            nextQuestion = race.Current;
            nextStartedAtUtc = nowUtc;
            race.QuestionStartedAtUtc = nowUtc;
            nextEndsAtUtc = nowUtc + QuestionTimeLimit(nextQuestion!);
            race.EndsAtUtc = nextEndsAtUtc;
        }
        else
        {
            race.QuestionStartedAtUtc = null;
            race.EndsAtUtc = null;
        }

        var raceFinished = TryFinishRaceIfAllPlayersDone();

        return new AsyncSubmitResult(
            Ok: true,
            Error: null,
            PointsAwarded: pointsAwarded,
            Correct: correct,
            CountsAsCorrect: countsAsCorrect,
            CorrectIndex: answeredQuestion.CorrectIndex,
            Explanation: answeredQuestion.Explanation,
            PlayerFinished: playerFinished,
            RaceFinished: raceFinished,
            NextQuestion: nextQuestion,
            NextStartedAtUtc: nextStartedAtUtc,
            NextEndsAtUtc: nextEndsAtUtc,
            NextIndex: race.Index,
            Total: race.Order.Count,
            StreakGrant: streakGrant);
    }

    private bool TryFinishRaceIfAllPlayersDone()
    {
        if (_players.Count == 0)
        {
            return false;
        }

        foreach (var p in _players)
        {
            if (!_races.TryGetValue(p.Nickname, out var race) || !race.Finished)
            {
                return false;
            }
        }

        Phase = GamePhase.Finished;
        _review.CompleteRace();
        return true;
    }

    private static TimeSpan QuestionTimeLimit(QuizQuestion question) =>
        TimeSpan.FromSeconds(question.TimeLimitSeconds <= 0 ? 20 : question.TimeLimitSeconds);

    private static AsyncSubmitResult AsyncSubmitFail(string error) =>
        new(false, error, 0, false, false, 0, null, false, false, null, null, null, 0, 0);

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
