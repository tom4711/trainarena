using TrainArena.Game.PowerUps;

namespace TrainArena.Game;

/// <summary>
/// In-memory state for one live room (aggregate root). All state changes happen under one lock;
/// only immutable snapshots leave the session. Power-up rules live in <see cref="PowerUpEngine"/>,
/// review statistics in <see cref="ReviewStatistics"/>.
/// </summary>
public sealed class GameSession
{
    /// <summary>Same value as <c>maxlength</c> of the nickname field in <c>wwwroot/player/index.html</c>.</summary>
    public const int MaxNicknameLength = 24;

    /// <summary>Far above a class, low enough that nobody can fill the server with players.</summary>
    public const int MaxPlayers = 100;

    private const int ExtraTimeSeconds = 5;

    private readonly object _gate = new();
    private readonly Random _random;
    private readonly List<PlayerInfo> _players = new();
    private readonly SyncRound _round = new();
    private readonly RaceTrack _race = new();
    private readonly PowerUpEngine _powerUps;
    private readonly ReviewStatistics _review = new();
    private List<QuizQuestion> _quizQuestions = new();
    private int[] _ihkPointsPerQuestion = [];

    public GameSession(
        string code,
        string hostConnectionId,
        Guid quizId,
        PowerUpRoomConfig? powerUpConfig = null,
        AutoAdvanceOptions? autoAdvance = null,
        GameMode mode = GameMode.Classic,
        Random? random = null)
    {
        Code = code;
        HostConnectionId = hostConnectionId;
        HostToken = SessionTokens.New();
        QuizId = quizId;
        Mode = mode;
        _random = random ?? Random.Shared;

        // Exam rooms never use power-ups and race rooms never auto-advance. The inputs are
        // immutable, so the session keeps adjusted copies instead of mutating the caller's objects.
        var pu = powerUpConfig ?? PowerUpRoomConfig.CreateDefault();
        if (mode == GameMode.Exam)
        {
            pu = pu with { Enabled = false, HostEventsEnabled = false };
        }

        _powerUps = new PowerUpEngine(pu, _random);
        var autoAdvanceOptions = autoAdvance ?? AutoAdvanceOptions.CreateDefault();
        AutoAdvance = mode == GameMode.Race ? autoAdvanceOptions with { Enabled = false } : autoAdvanceOptions;
    }

    public PowerUpRoomConfig PowerUpConfig => _powerUps.Config;
    public AutoAdvanceOptions AutoAdvance { get; }
    public GameMode Mode { get; }
    public bool ExamMode => Mode == GameMode.Exam;
    public bool RaceEnabled => Mode == GameMode.Race;

    public string Code { get; }
    public string HostConnectionId { get; private set; }

    /// <summary>
    /// Secret given only to the browser that created the room. The room code is shown on the
    /// projector, so it cannot prove host ownership on its own (<see cref="TryRebindHost"/>).
    /// </summary>
    public string HostToken { get; }
    public Guid QuizId { get; }
    // Round state is written under _gate; the getters lock too, so readers never see torn
    // DateTimeOffset? values (Monitor is reentrant, so internal use under the lock is fine).
    private GamePhase _phase = GamePhase.Lobby;
    private int _questionIndex = -1;
    private bool _hostConnected = true;

    public GamePhase Phase
    {
        get { lock (_gate) { return _phase; } }
        private set => _phase = value;
    }

    public QuizQuestion? CurrentQuestion
    {
        get { lock (_gate) { return _round.Question; } }
    }

    public DateTimeOffset? QuestionStartedAtUtc
    {
        get { lock (_gate) { return _round.StartedAtUtc; } }
    }

    public DateTimeOffset? QuestionEndsAtUtc
    {
        get { lock (_gate) { return _round.EndsAtUtc; } }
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
            if (_phase != GamePhase.QuestionActive || _round.Question is null
                || _round.StartedAtUtc is null || _round.EndsAtUtc is null)
            {
                return null;
            }

            return new ActiveQuestion(
                _questionIndex,
                _quizQuestions.Count,
                _round.Question,
                _round.StartedAtUtc.Value,
                _round.EndsAtUtc.Value);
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

    /// <summary>Per player and question index (same indexes as <see cref="Review"/>): answered correctly?</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<int, bool>> PlayerResults
    {
        get
        {
            lock (_gate)
            {
                return _review.PlayerResults();
            }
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

    /// <summary>True while the host or at least one player has a live connection.</summary>
    public bool HasConnections
    {
        get
        {
            lock (_gate)
            {
                return _hostConnected || _players.Any(p => p.IsConnected);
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

    /// <summary>Only before the game starts: a running question must never lose its list.</summary>
    public void SetQuestions(IReadOnlyList<QuizQuestion> questions)
    {
        ArgumentNullException.ThrowIfNull(questions);
        lock (_gate)
        {
            if (Phase != GamePhase.Lobby)
            {
                throw new InvalidOperationException("Questions can only be set in the lobby.");
            }

            // Ordering questions are stored in the right order; each room shows them shuffled once,
            // the same for every player (classic and race).
            _quizQuestions = questions
                .Select(q => q.Kind == QuestionKind.Ordering ? ShuffleOrdering(q) : q)
                .ToList();
            _ihkPointsPerQuestion = ExamMode ? ExamWeights(_quizQuestions) : [];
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

    public Result TryJoin(string nickname, string connectionId)
    {
        var trimmed = nickname?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            return GameError.NicknameRequired;
        }

        if (trimmed.Length > MaxNicknameLength)
        {
            return GameError.NicknameTooLong;
        }

        if (trimmed.Any(char.IsControl))
        {
            return GameError.NicknameInvalid;
        }

        lock (_gate)
        {
            if (Phase != GamePhase.Lobby)
            {
                return GameError.GameAlreadyStarted;
            }

            if (IsUsedByOther(connectionId, trimmed))
            {
                return GameError.ConnectionInUse;
            }

            var existing = FindPlayerByNickname(trimmed);
            if (existing is not null)
            {
                if (existing.IsConnected)
                {
                    return GameError.NicknameTaken;
                }

                // Soft rejoin via JoinRoom after disconnect. The token rotates, so a browser that
                // still holds the old one cannot take the slot back while this one is connected.
                existing.ConnectionId = connectionId;
                existing.IsConnected = true;
                existing.RejoinToken = SessionTokens.New();
                _powerUps.EnsureState(trimmed);
                return Result.Success;
            }

            if (_players.Count >= MaxPlayers)
            {
                return GameError.RoomFull;
            }

            _players.Add(new PlayerInfo
            {
                Nickname = trimmed,
                ConnectionId = connectionId,
                IsConnected = true
            });
            _powerUps.GrantStarter(trimmed);
            return Result.Success;
        }
    }

    /// <summary>
    /// Re-attach a player after a reconnect or reload. With the player's rejoin token this always
    /// works. Without it (lost browser storage) only a player who is currently disconnected can be
    /// reclaimed, so nobody can take over a classmate who is still playing.
    /// </summary>
    public Result TryRejoin(string nickname, string connectionId, string? rejoinToken = null)
    {
        var trimmed = nickname?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            return GameError.NicknameRequired;
        }

        lock (_gate)
        {
            var player = FindPlayerByNickname(trimmed);
            if (player is null)
            {
                return GameError.UnknownNickname;
            }

            var tokenMatches = SessionTokens.Matches(player.RejoinToken, rejoinToken);
            if (!tokenMatches && player.IsConnected && player.ConnectionId != connectionId)
            {
                return GameError.NicknameTaken;
            }

            if (IsUsedByOther(connectionId, trimmed))
            {
                return GameError.ConnectionInUse;
            }

            player.ConnectionId = connectionId;
            player.IsConnected = true;
            if (!tokenMatches)
            {
                player.RejoinToken = SessionTokens.New();
            }

            _powerUps.EnsureState(trimmed);
            return Result.Success;
        }
    }

    /// <summary>One connection plays as one player: it is the host's or already belongs to someone else.</summary>
    private bool IsUsedByOther(string connectionId, string nickname) =>
        (_hostConnected && IsHost(connectionId))
        || (FindConnectedPlayer(connectionId) is { } player
            && !string.Equals(player.Nickname, nickname, StringComparison.OrdinalIgnoreCase));

    /// <summary>The player's current rejoin token (sent only to that player's connection).</summary>
    public string? RejoinTokenFor(string nickname)
    {
        lock (_gate)
        {
            return FindPlayerByNickname(nickname?.Trim() ?? "")?.RejoinToken;
        }
    }

    /// <summary>Move the host role to a new connection; requires <see cref="HostToken"/>.</summary>
    public bool TryRebindHost(string connectionId, string? hostToken)
    {
        if (!SessionTokens.Matches(HostToken, hostToken))
        {
            return false;
        }

        lock (_gate)
        {
            HostConnectionId = connectionId;
            _hostConnected = true;
            return true;
        }
    }

    /// <summary>
    /// The connection is gone (host or player); returns whether a player was attached to it.
    /// Until <paramref name="holdsQuestionUntil"/> the player still keeps the question open, so a page
    /// reload does not cost the question when the last other player answers meanwhile.
    /// </summary>
    public bool MarkDisconnected(string connectionId, DateTimeOffset? holdsQuestionUntil = null)
    {
        lock (_gate)
        {
            if (IsHost(connectionId))
            {
                _hostConnected = false;
            }

            var player = _players.FirstOrDefault(p => p.ConnectionId == connectionId);
            if (player is null)
            {
                return false;
            }

            // Forget the id: the same browser may come back under another name.
            player.IsConnected = false;
            player.HoldsQuestionUntilUtc = holdsQuestionUntil;
            player.ConnectionId = "";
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

    public Result StartQuestion(QuizQuestion question, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(question);
        var n = question.Options.Length;
        if (n < question.Traits.MinOptions || n > question.Traits.MaxOptions)
        {
            return GameError.OptionsRange;
        }

        if (question.Kind == QuestionKind.Estimate)
        {
            if (IsInvalidEstimate(question))
            {
                return GameError.InvalidEstimateQuestion;
            }
        }
        else if (question.IsScored && question.CorrectIndexes.Count == 0
            || question.CorrectIndexes.Any(i => i < 0 || i >= n)
            || (question.IsScored && (question.CorrectIndex < 0 || question.CorrectIndex >= n)))
        {
            return GameError.InvalidCorrectIndex;
        }

        lock (_gate)
        {
            if (_players.Count < 1)
            {
                return GameError.NeedPlayer;
            }

            if (Phase is not (GamePhase.Lobby or GamePhase.Leaderboard))
            {
                return GameError.CannotStartQuestion;
            }

            QuestionIndex++;
            _round.Start(question, nowUtc);
            _powerUps.ResetForNewQuestion();
            Phase = GamePhase.QuestionActive;
            return Result.Success;
        }
    }

    /// <summary>Single-choice submit (classic clients); same as a one-option <see cref="PlayerAnswer"/>.</summary>
    public Result<int> SubmitAnswer(
        string connectionId,
        int optionIndex,
        DateTimeOffset serverUtc,
        int? expectedQuestionIndex = null) =>
        SubmitAnswer(connectionId, PlayerAnswer.Choice(optionIndex), serverUtc, expectedQuestionIndex);

    /// <param name="expectedQuestionIndex">
    /// The question the player saw. An answer that arrives after the host moved on is rejected instead
    /// of counting for the next question (#115). Null skips the check.
    /// </param>
    public Result<int> SubmitAnswer(
        string connectionId,
        PlayerAnswer answer,
        DateTimeOffset serverUtc,
        int? expectedQuestionIndex = null)
    {
        lock (_gate)
        {
            var question = _round.Question;
            if (_phase != GamePhase.QuestionActive || question is null
                || _round.StartedAtUtc is null || _round.EndsAtUtc is null)
            {
                return GameError.NoActiveQuestion;
            }

            if (expectedQuestionIndex is not null && expectedQuestionIndex.Value != _questionIndex)
            {
                return GameError.QuestionAlreadyAdvanced;
            }

            if (_round.IsPaused)
            {
                return GameError.QuestionPaused;
            }

            if (serverUtc > _round.EndsAtUtc.Value)
            {
                return GameError.QuestionEnded;
            }

            var player = FindConnectedPlayer(connectionId);
            if (player is null)
            {
                return GameError.NotInRoom;
            }

            if (_round.HasAnswered(player.Nickname))
            {
                return GameError.AlreadyAnswered;
            }

            var graded = AnswerGrading.Grade(question, answer);
            if (graded.Error is { } invalid)
            {
                return invalid;
            }

            var correct = graded.Value;

            if (!question.IsScored)
            {
                // Poll / word cloud: no points, power-ups (Double, Störimpuls) stay for the next question.
                _round.RecordAnswer(player.Nickname, answer, countsAsCorrect: false);
                return 0;
            }

            // Disrupted answers never score and do not count for streak.
            var disrupted = _powerUps.IsDisrupted(player.Nickname);
            var countsAsCorrect = correct && !disrupted;
            _round.RecordAnswer(player.Nickname, answer, countsAsCorrect);
            var points = ScoreAnswer(
                player.Nickname,
                countsAsCorrect,
                serverUtc,
                _round.StartedAtUtc.Value,
                _round.ScoreLimit);

            player.Score += points;
            var outcome = disrupted ? AnswerOutcome.Disrupted : correct ? AnswerOutcome.Correct : AnswerOutcome.Wrong;
            _round.RecordResult(player.Nickname, new RoundResult(outcome, points));
            return points;
        }
    }

    /// <summary>Time left while the active question is paused; null when nothing is paused.</summary>
    public TimeSpan? PausedRemaining
    {
        get
        {
            lock (_gate)
            {
                return _phase == GamePhase.QuestionActive && _round.IsPaused
                    ? _round.EndsAtUtc!.Value - _round.PausedAtUtc!.Value
                    : null;
            }
        }
    }

    /// <summary>Host pauses the running question (classic and exam rooms, not races).</summary>
    public Result<TimeSpan> TryPauseQuestion(string hostConnectionId, DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            if (!IsHost(hostConnectionId))
            {
                return GameError.HostOnly;
            }

            if (_phase != GamePhase.QuestionActive || _round.Question is null || _round.IsPaused
                || _round.EndsAtUtc is null || nowUtc >= _round.EndsAtUtc.Value)
            {
                return GameError.PauseNotPossible;
            }

            return _round.Pause(nowUtc);
        }
    }

    /// <summary>Continue a paused question; returns the shifted question window.</summary>
    public Result<ActiveQuestion> TryResumeQuestion(string hostConnectionId, DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            if (!IsHost(hostConnectionId))
            {
                return GameError.HostOnly;
            }

            if (_phase != GamePhase.QuestionActive || !_round.IsPaused)
            {
                return GameError.PauseNotPossible;
            }

            _round.Resume(nowUtc);
            return GetActiveQuestion()!;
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
    /// <param name="nowUtc">Current time.</param>
    /// <param name="graceIsOver">Set by the timer that ends the grace period, so clock rounding cannot make it miss.</param>
    public QuestionClosed? CloseQuestionIfDue(DateTimeOffset nowUtc, bool graceIsOver = false)
    {
        lock (_gate)
        {
            if (!CanEndQuestionNow(nowUtc, graceIsOver))
            {
                return null;
            }

            return CloseQuestionUnlocked();
        }
    }

    private QuestionClosed? CloseQuestionUnlocked()
    {
        if (_phase != GamePhase.QuestionActive || _round.Question is null)
        {
            return null;
        }

        var question = _round.Question;
        var grants = RevealCurrentQuestion();
        _phase = GamePhase.Leaderboard;
        var stat = _review.Snapshot() is [.., var last] ? last : null;
        return new QuestionClosed(
            question.CorrectIndex,
            _questionIndex,
            _quizQuestions.Count,
            ExamMode ? null : question.Explanation,
            grants,
            question.CorrectIndexes,
            question.Kind,
            question.Kind == QuestionKind.Text ? question.Options : null,
            question.IsScored ? null : stat?.Counts,
            question.IsTyped || question.Kind == QuestionKind.Estimate ? stat?.TextAnswers : null,
            question.Kind == QuestionKind.Estimate ? question.EstimateTarget : null,
            question.Kind == QuestionKind.Estimate ? question.EstimateTolerance : null,
            question.Kind == QuestionKind.Estimate ? question.EstimateUnit : null,
            question.Kind == QuestionKind.Estimate ? stat?.Closest : null);
    }

    public Result TryFinish()
    {
        lock (_gate)
        {
            if (Phase != GamePhase.Leaderboard)
            {
                return GameError.FinishOnlyLeaderboard;
            }

            if (QuestionIndex + 1 < _quizQuestions.Count)
            {
                return GameError.MoreQuestions;
            }

            Phase = GamePhase.Finished;
            return Result.Success;
        }
    }

    public IReadOnlyList<LeaderboardEntry> GetLeaderboard()
    {
        lock (_gate)
        {
            return _players
                .OrderByDescending(p => p.Score)
                .ThenBy(p => p.Nickname, StringComparer.OrdinalIgnoreCase)
                .Select(p => new LeaderboardEntry
                {
                    Nickname = p.Nickname,
                    Score = p.Score,
                    Round = _phase == GamePhase.Leaderboard ? _round.ResultOf(p.Nickname) : null,
                })
                .ToList();
        }
    }

    // ── Power-ups ─────────────────────────────────────────────────────────

    public Result<PowerUpUseResult> TryUsePowerUp(
        string connectionId,
        PowerUpId powerUpId,
        string? targetNickname = null)
    {
        lock (_gate)
        {
            if (!PowerUpConfig.Enabled)
            {
                return GameError.PowerUpsDisabled;
            }

            var asyncRace = RaceEnabled && Phase == GamePhase.Racing;
            if (!asyncRace && (Phase != GamePhase.QuestionActive || CurrentQuestion is null))
            {
                return GameError.NoActiveQuestion;
            }

            if (!asyncRace && _round.IsPaused)
            {
                return GameError.QuestionPaused;
            }

            var player = FindConnectedPlayer(connectionId);
            if (player is null)
            {
                return GameError.NotInRoom;
            }

            return asyncRace
                ? UseRacePowerUp(player, powerUpId, targetNickname)
                : UseRoundPowerUp(player, powerUpId, targetNickname);
        }
    }

    public Result<DateTimeOffset?> TryHostArenaEvent(
        string hostConnectionId,
        PowerUpId powerUpId)
    {
        lock (_gate)
        {
            if (!PowerUpConfig.Enabled)
            {
                return GameError.PowerUpsDisabled;
            }

            if (!PowerUpConfig.HostEventsEnabled)
            {
                return GameError.HostEventsDisabled;
            }

            if (Phase != GamePhase.QuestionActive || CurrentQuestion is null)
            {
                return GameError.NoActiveQuestion;
            }

            if (!string.Equals(HostConnectionId, hostConnectionId, StringComparison.Ordinal))
            {
                return GameError.HostOnly;
            }

            if (_round.IsPaused)
            {
                return GameError.QuestionPaused;
            }

            return _powerUps.UseHostEvent(powerUpId, () => _round.Extend(TimeSpan.FromSeconds(ExtraTimeSeconds)));
        }
    }

    public IReadOnlyList<string> GetRaceDisruptTargets(string connectionId)
    {
        lock (_gate)
        {
            if (!RaceEnabled || Phase != GamePhase.Racing)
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

    // ── Race ────────────────────────────────────────────────────────

    public Result StartRace(DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            if (!RaceEnabled) return GameError.NoRaceMode;
            if (Phase != GamePhase.Lobby) return GameError.InvalidPhase;
            if (_quizQuestions.Count == 0) return GameError.NoQuestions;
            if (_players.Count == 0) return GameError.NoPlayers;
            if (_quizQuestions.Any(IsInvalidEstimate)) return GameError.InvalidEstimateQuestion;

            _race.Start(_players.Select(p => p.Nickname), _quizQuestions, nowUtc, _random);

            _review.BeginRace(_quizQuestions, _players.Count);
            Phase = GamePhase.Racing;
            return Result.Success;
        }
    }

    public IReadOnlyList<RaceScoreboardEntry> GetRaceScoreboard()
    {
        lock (_gate)
        {
            return _players
                .Select(p =>
                {
                    var (answered, total) = _race.Progress(p.Nickname, _quizQuestions.Count);
                    return new RaceScoreboardEntry(p.Nickname, p.Score, answered, total);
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
            return _race.Snapshot(nickname);
        }
    }

    /// <summary>Earliest per-player question deadline of the running race, or null.</summary>
    public DateTimeOffset? GetNextRaceDeadline()
    {
        lock (_gate)
        {
            return _phase == GamePhase.Racing ? _race.NextDeadline() : null;
        }
    }

    /// <summary>
    /// Answer the player's current race question: scores it, advances the player and applies the
    /// streak reward (see <see cref="RaceSubmitResult.StreakGrant"/>).
    /// </summary>
    public Result<RaceSubmitResult> SubmitRaceAnswer(
        string nickname,
        int optionIndex,
        DateTimeOffset nowUtc,
        int? expectedQuestionIndex = null) =>
        SubmitRaceAnswer(nickname, PlayerAnswer.Choice(optionIndex), nowUtc, expectedQuestionIndex);

    public Result<RaceSubmitResult> SubmitRaceAnswer(
        string nickname,
        PlayerAnswer answer,
        DateTimeOffset nowUtc,
        int? expectedQuestionIndex = null)
    {
        lock (_gate)
        {
            if (Phase != GamePhase.Racing)
            {
                return GameError.NoRace;
            }

            var player = FindPlayerByNickname(nickname);
            if (player is null)
            {
                return GameError.NotInRoom;
            }

            if (!_race.TryGetOpen(player.Nickname, out var race))
            {
                return GameError.NoActiveQuestion;
            }

            if (expectedQuestionIndex is not null && expectedQuestionIndex.Value != race.Index)
            {
                return GameError.QuestionAlreadyAdvanced;
            }

            var question = race.Current!;

            if (race.EndsAtUtc is not null && nowUtc >= race.EndsAtUtc.Value)
            {
                return GameError.QuestionEnded;
            }

            var graded = AnswerGrading.Grade(question, answer);
            if (graded.Error is { } invalid)
            {
                return invalid;
            }

            var correct = graded.Value;

            if (!question.IsScored)
            {
                _review.RecordRaceAnswer(player.Nickname, question, answer);
                return AdvanceRacePlayer(player.Nickname, race, question, nowUtc, 0, correct: false, countsAsCorrect: false);
            }

            var countsAsCorrect = correct && !_powerUps.IsDisrupted(player.Nickname);
            var startedAt = race.QuestionStartedAtUtc ?? nowUtc;
            var points = ScoreAnswer(player.Nickname, countsAsCorrect, nowUtc, startedAt, RaceTrack.TimeLimit(question));
            player.Score += points;
            _review.RecordRaceAnswer(player.Nickname, question, answer);

            return AdvanceRacePlayer(player.Nickname, race, question, nowUtc, points, correct, countsAsCorrect);
        }
    }

    /// <summary>
    /// If the player's race question has expired, count it as wrong (streak reset) and advance them;
    /// null when it has not.
    /// </summary>
    public RaceSubmitResult? TryTimeoutRacePlayer(
        string nickname,
        DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            if (Phase != GamePhase.Racing)
            {
                return null;
            }

            if (!_race.TryGetOpen(nickname, out var race)
                || race.EndsAtUtc is null || nowUtc < race.EndsAtUtc.Value)
            {
                return null;
            }

            var question = race.Current!;

            // Consume one-shot effects (Double, Disrupt) exactly as a wrong answer would.
            if (question.IsScored)
            {
                _ = _powerUps.ApplyScoreModifiers(nickname, 0, ExamMode);
            }

            return AdvanceRacePlayer(
                nickname,
                race,
                question,
                nowUtc,
                pointsAwarded: 0,
                correct: false,
                countsAsCorrect: false);
        }
    }

    // ── Private helpers (all called under _gate) ──────────────────────────

    private PlayerInfo? FindPlayerByNickname(string nickname) =>
        _players.FirstOrDefault(p =>
            string.Equals(p.Nickname, nickname, StringComparison.OrdinalIgnoreCase));

    private PlayerInfo? FindConnectedPlayer(string connectionId) =>
        _players.FirstOrDefault(p => p.ConnectionId == connectionId && p.IsConnected);

    /// <summary>IHK points per question; polls and word clouds get none and do not dilute the rest.</summary>
    private static int[] ExamWeights(IReadOnlyList<QuizQuestion> questions)
    {
        var scored = questions.Select((q, i) => (q, i)).Where(x => x.q.IsScored).ToList();
        var normalized = IhkGrading.NormalizeToHundred(scored.Select(x => x.q.Points).ToList());
        var result = new int[questions.Count];
        for (var k = 0; k < scored.Count; k++)
        {
            result[scored[k].i] = normalized[k];
        }

        return result;
    }

    private int IhkPointsAt(int index) =>
        index >= 0 && index < _ihkPointsPerQuestion.Length ? _ihkPointsPerQuestion[index] : 0;

    private bool CanEndQuestionNow(DateTimeOffset nowUtc, bool graceIsOver)
    {
        if (_phase != GamePhase.QuestionActive || _round.EndsAtUtc is null || _round.IsPaused)
        {
            return false;
        }

        if (nowUtc >= _round.EndsAtUtc.Value)
        {
            return true;
        }

        // Only connected players hold the question open; answers of players who left do not stand in
        // for them. With nobody connected (e.g. a Wi-Fi outage) the clock keeps running.
        if (!graceIsOver && _players.Any(p =>
                !p.IsConnected && p.HoldsQuestionUntilUtc > nowUtc && !_round.HasAnswered(p.Nickname)))
        {
            return false;
        }

        var connected = _players.Where(p => p.IsConnected).ToList();
        return connected.Count > 0 && connected.All(p => _round.HasAnswered(p.Nickname));
    }

    /// <summary>Reveal the active question: review stats, Double expires, streak rewards.</summary>
    private IReadOnlyList<StreakGrant> RevealCurrentQuestion()
    {
        if (_round.Question is not null)
        {
            _review.CaptureQuestion(
                QuestionIndex,
                _round.Question,
                new Dictionary<string, PlayerAnswer>(_round.AnswersByPlayer, StringComparer.OrdinalIgnoreCase),
                _players.Count(p => p.IsConnected),
                IhkPointsAt(QuestionIndex));
        }

        var grants = new List<StreakGrant>();
        if (_round.Question is { IsScored: false })
        {
            // Polls and word clouds neither extend nor break a streak, and Double stays armed.
            _round.ForgetCorrectness();
            return grants;
        }

        _powerUps.ClearDoubleForAll();
        foreach (var player in _players)
        {
            var grant = _powerUps.AdvanceStreak(player.Nickname, _round.AnsweredCorrectly(player.Nickname));
            if (grant is not null)
            {
                grants.Add(grant);
            }
        }

        _round.ForgetCorrectness();
        return grants;
    }

    private Result<PowerUpUseResult> UseRoundPowerUp(
        PlayerInfo player,
        PowerUpId powerUpId,
        string? targetNickname)
    {
        if (_round.HasAnswered(player.Nickname))
        {
            return GameError.AlreadyAnswered;
        }

        return _powerUps.UsePlayerPowerUp(
            player.Nickname,
            powerUpId,
            targetNickname,
            _round.Question!,
            () => GetRoundDisruptCandidates(player.Nickname),
            // ExtraTime extends the shared room clock once per question.
            () => _round.ExtendOnce(TimeSpan.FromSeconds(ExtraTimeSeconds)));
    }

    private Result<PowerUpUseResult> UseRacePowerUp(
        PlayerInfo player,
        PowerUpId powerUpId,
        string? targetNickname)
    {
        if (!_race.TryGetOpen(player.Nickname, out var race))
        {
            return GameError.NoActiveQuestion;
        }

        return _powerUps.UsePlayerPowerUp(
            player.Nickname,
            powerUpId,
            targetNickname,
            race.Current!,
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
                && _race.HasOpenQuestion(p.Nickname))
            .Select(p => p.Nickname)
            .ToList();

    private List<string> GetRoundDisruptCandidates(string actorNickname) =>
        _players
            .Where(p =>
                p.IsConnected
                && !string.Equals(p.Nickname, actorNickname, StringComparison.OrdinalIgnoreCase)
                && !_round.HasAnswered(p.Nickname))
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

    private RaceSubmitResult AdvanceRacePlayer(
        string nickname,
        PlayerRaceState race,
        QuizQuestion answeredQuestion,
        DateTimeOffset nowUtc,
        int pointsAwarded,
        bool correct,
        bool countsAsCorrect)
    {
        _powerUps.ResetPlayerForNextQuestion(nickname);
        var streakGrant = answeredQuestion.IsScored ? _powerUps.AdvanceStreak(nickname, countsAsCorrect) : null;

        var answeredIndex = race.Index;
        var next = RaceTrack.Advance(race, nowUtc);
        return new RaceSubmitResult(
            answeredQuestion,
            answeredIndex,
            race.Order.Count,
            pointsAwarded,
            correct,
            countsAsCorrect,
            next,
            RaceFinished: TryFinishRaceIfAllPlayersDone(),
            streakGrant);
    }

    private bool TryFinishRaceIfAllPlayersDone()
    {
        if (!_race.AllFinished(_players.Select(p => p.Nickname)))
        {
            return false;
        }

        Phase = GamePhase.Finished;
        _review.CompleteRace();
        return true;
    }

    /// <summary>
    /// A copy of an ordering question with shuffled options (never the solved order) and
    /// <see cref="QuizQuestion.CorrectIndexes"/> pointing at the displayed positions.
    /// </summary>
    private QuizQuestion ShuffleOrdering(QuizQuestion q)
    {
        var n = q.Options.Length;
        if (n < 2)
        {
            return q;
        }

        var perm = Enumerable.Range(0, n).ToArray(); // perm[displayed] = original index
        do
        {
            for (var i = n - 1; i > 0; i--)
            {
                var j = _random.Next(i + 1);
                (perm[i], perm[j]) = (perm[j], perm[i]);
            }
        }
        while (q.CorrectIndexes.SequenceEqual(perm));

        var correct = q.CorrectIndexes.Select(original => Array.IndexOf(perm, original)).ToArray();
        return new QuizQuestion
        {
            Text = q.Text,
            Options = perm.Select(i => q.Options[i]).ToArray(),
            CorrectIndex = correct[0],
            Kind = q.Kind,
            CorrectIndexes = correct,
            TimeLimitSeconds = q.TimeLimitSeconds,
            ImageUrl = q.ImageUrl,
            Explanation = q.Explanation,
            Tags = q.Tags,
            Points = q.Points,
        };
    }

    private static bool IsInvalidEstimate(QuizQuestion question) =>
        question.Kind == QuestionKind.Estimate
        && (!double.IsFinite(question.EstimateTarget)
            || !double.IsFinite(question.EstimateTolerance)
            || question.EstimateTolerance < 0);
}
