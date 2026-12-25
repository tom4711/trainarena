using TrainArena.Contracts;
using TrainArena.Game;
using TrainArena.Game.PowerUps;

namespace TrainArena.Application;

/// <summary>
/// What the hub can ask for: every call of a host or player, checked and handed to the part that does
/// the work (<see cref="RoomConnections"/>, <see cref="RoundFlow"/>, <see cref="RaceFlow"/>). A singleton
/// that never touches a hub instance, so timer callbacks can use the same parts.
/// </summary>
public sealed partial class GameCoordinator
{
    private readonly GameSessionStore _sessions;
    private readonly IQuizQuestionSource _questions;
    private readonly RoomNotifier _notifier;
    private readonly RoomConnections _connections;
    private readonly RoundFlow _round;
    private readonly RaceFlow _race;
    private readonly RoomScheduler _scheduler;
    private readonly TimeProvider _time;
    private readonly ILogger<GameCoordinator> _logger;

    public GameCoordinator(
        GameSessionStore sessions,
        IQuizQuestionSource questions,
        RoomNotifier notifier,
        RoomConnections connections,
        RoundFlow round,
        RaceFlow race,
        RoomScheduler scheduler,
        TimeProvider time,
        ILogger<GameCoordinator> logger)
    {
        _sessions = sessions;
        _questions = questions;
        _notifier = notifier;
        _connections = connections;
        _round = round;
        _race = race;
        _scheduler = scheduler;
        _time = time;
        _logger = logger;
    }

    // ── Rooms and connections ─────────────────────────────────────────────

    public async Task CreateRoomAsync(
        string connectionId,
        Guid quizId,
        PowerUpConfigDto? powerUpConfig,
        AutoAdvanceConfigDto? autoAdvance,
        ExamConfigDto? exam,
        AsyncRaceConfigDto? asyncRace)
    {
        var caller = _notifier.Client(connectionId);
        var setup = RoomSetup.FromRequest(powerUpConfig, autoAdvance, exam, asyncRace);
        if (setup.Error is { } setupError)
        {
            await _notifier.SendErrorAsync(connectionId, setupError);
            return;
        }

        var options = setup.Value;
        var loaded = await _questions.LoadForRoomAsync(quizId, options.QuestionTags);
        if (loaded.Error is { } loadError)
        {
            await _notifier.SendErrorAsync(connectionId, loadError);
            return;
        }

        var questions = loaded.Value;

        await _connections.LeaveCurrentRoomAsync(connectionId);
        var session = _sessions.Create(connectionId, quizId, options.PowerUps, options.AutoAdvance, options.Mode);
        session.SetQuestions(questions);
        LogRoomCreated(session.Code, session.Mode, questions.Count);

        await _notifier.AddAsync(connectionId, session);
        await caller.RoomCreated(new RoomCreatedMessage(session.Code, session.HostToken));
        await caller.LobbyState(GameMessageMapper.ToLobbyState(session));
    }

    public Task JoinRoomAsync(string connectionId, string code, string nickname) =>
        _connections.JoinAsync(connectionId, code, nickname);

    /// <summary>Re-attach a player after SignalR reconnect (same room + nickname).</summary>
    public Task RejoinRoomAsync(string connectionId, string code, string nickname, string? rejoinToken) =>
        _connections.RejoinAsync(connectionId, code, nickname, rejoinToken);

    /// <summary>Re-attach the host after SignalR reconnect.</summary>
    public Task RejoinHostAsync(string connectionId, string code, string? hostToken) =>
        _connections.RejoinHostAsync(connectionId, code, hostToken);

    public Task HandleDisconnectAsync(string connectionId) => _connections.HandleDisconnectAsync(connectionId);

    // ── Host flow ─────────────────────────────────────────────────────────

    /// <summary>Start the selected quiz from the first question (or start the race).</summary>
    public async Task StartGameAsync(string connectionId)
    {
        if (!TryGetHostSession(connectionId, out var session))
        {
            return;
        }

        if (session.QuestionCount == 0)
        {
            await _notifier.SendErrorAsync(connectionId, GameError.QuizHasNoQuestions);
            return;
        }

        if (session.RaceEnabled)
        {
            await _race.StartAsync(session, connectionId);
            return;
        }

        await _round.StartNextQuestionAsync(session, notifyConnectionId: connectionId);
    }

    public async Task NextQuestionAsync(string connectionId)
    {
        if (!TryGetHostSession(connectionId, out var session))
        {
            return;
        }

        await _round.CancelAutoAdvanceAsync(session, announce: true);
        await _round.AdvanceFromLeaderboardAsync(session, notifyConnectionId: connectionId);
    }

    public async Task PauseQuestionAsync(string connectionId)
    {
        if (!TryGetHostSession(connectionId, out var session))
        {
            return;
        }

        var paused = session.TryPauseQuestion(connectionId, _time.GetUtcNow());
        if (paused.Error is { } error)
        {
            await _notifier.SendErrorAsync(connectionId, error);
            return;
        }

        _scheduler.CancelRoundTimer(session.Code);
        await _notifier.Room(session).QuestionPaused(new QuestionPausedMessage(session.QuestionIndex, (int)paused.Value.TotalMilliseconds));
    }

    public async Task ResumeQuestionAsync(string connectionId)
    {
        if (!TryGetHostSession(connectionId, out var session))
        {
            return;
        }

        var resumed = session.TryResumeQuestion(connectionId, _time.GetUtcNow());
        if (resumed.Error is { } error)
        {
            await _notifier.SendErrorAsync(connectionId, error);
            return;
        }

        var active = resumed.Value;
        _round.ScheduleQuestionEnd(session);
        await _notifier.Room(session).QuestionResumed(new QuestionResumedMessage(active.Index, active.StartedAtUtc, active.EndsAtUtc));
    }

    public async Task HostArenaEventAsync(string connectionId, string powerUpId)
    {
        if (!_sessions.TryGetByConnection(connectionId, out var session))
        {
            await _notifier.SendPowerUpErrorAsync(connectionId, GameError.NotInRoom);
            return;
        }

        if (!session.IsHost(connectionId))
        {
            await _notifier.SendPowerUpErrorAsync(connectionId, GameError.HostOnly);
            return;
        }

        if (!PowerUpIdParser.TryParse(powerUpId, out var id))
        {
            await _notifier.SendPowerUpErrorAsync(connectionId, GameError.UnknownPowerUp);
            return;
        }

        var applied = session.TryHostArenaEvent(connectionId, id);
        if (applied.Error is { } error)
        {
            await _notifier.SendPowerUpErrorAsync(connectionId, error);
            return;
        }

        var newEndsAt = applied.Value;
        await _notifier.Room(session).ArenaEvent(new ArenaEventMessage(PowerUpIdParser.ToWire(id), newEndsAt));
        if (newEndsAt is not null)
        {
            _round.ScheduleQuestionEnd(session);
        }
    }

    private bool TryGetHostSession(string connectionId, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out GameSession? session) =>
        _sessions.TryGetByConnection(connectionId, out session) && session.IsHost(connectionId);

    // ── Player actions ────────────────────────────────────────────────────

    public Task SubmitAnswerAsync(string connectionId, int optionIndex, int? questionIndex) =>
        SubmitAnswerAsync(connectionId, PlayerAnswer.Choice(optionIndex), questionIndex);

    public async Task SubmitAnswerAsync(string connectionId, PlayerAnswer answer, int? questionIndex)
    {
        var caller = _notifier.Client(connectionId);
        if (!_sessions.TryGetByConnection(connectionId, out var session))
        {
            await caller.AnswerAccepted(new AnswerAcceptedMessage(false, GameErrorMessages.For(GameError.NotInRoom), null));
            return;
        }

        var now = _time.GetUtcNow();
        if (session.Phase == GamePhase.Racing)
        {
            await _race.SubmitAnswerAsync(session, connectionId, answer, questionIndex, now);
            return;
        }

        var submitted = session.SubmitAnswer(connectionId, answer, now, questionIndex);
        if (submitted.Error is { } error)
        {
            await caller.AnswerAccepted(new AnswerAcceptedMessage(false, GameErrorMessages.For(error), null));
            return;
        }

        await caller.AnswerAccepted(new AnswerAcceptedMessage(true, null, Points: null));

        var closed = session.CloseQuestionIfDue(now);
        if (closed is not null)
        {
            await _round.PublishQuestionClosedAsync(session, closed);
        }
    }

    /// <summary>Eligible Störimpuls targets during race (open question, not self).</summary>
    public string[] ListRaceDisruptTargets(string connectionId) =>
        _sessions.TryGetByConnection(connectionId, out var session)
            ? session.GetRaceDisruptTargets(connectionId).ToArray()
            : [];

    public async Task UsePowerUpAsync(string connectionId, string powerUpId, string? targetNickname)
    {
        var caller = _notifier.Client(connectionId);
        if (!_sessions.TryGetByConnection(connectionId, out var session))
        {
            await _notifier.SendPowerUpErrorAsync(connectionId, GameError.NotInRoom);
            return;
        }

        if (!PowerUpIdParser.TryParse(powerUpId, out var id))
        {
            await _notifier.SendPowerUpErrorAsync(connectionId, GameError.UnknownPowerUp);
            return;
        }

        var usage = session.TryUsePowerUp(connectionId, id, targetNickname);
        if (usage.Error is { } error)
        {
            await _notifier.SendPowerUpErrorAsync(connectionId, error);
            return;
        }

        var result = usage.Value;
        var wire = PowerUpIdParser.ToWire(result.Id);
        var used = new PowerUpUsedMessage(
            wire,
            true,
            result.MaskedWrongIndexes,
            result.NewEndsAtUtc,
            result.ActorNickname,
            result.TargetNickname,
            result.BlockedByShield,
            GameMessageMapper.ToFxKind(result));
        await caller.PowerUpUsed(used);

        if (result.ActorNickname is not null)
        {
            await _notifier.SendInventoryAsync(session, result.ActorNickname);
        }

        var room = _notifier.Room(session);
        var others = _notifier.Others(session, connectionId);
        if (result.Id == PowerUpId.Shield)
        {
            await room.PowerUpFx(new PowerUpFxMessage(PowerUpFxKinds.ShieldUp, wire, result.ActorNickname, null));
        }
        else if (result.Id == PowerUpId.Disrupt)
        {
            await room.PowerUpFx(new PowerUpFxMessage(PowerUpFxKinds.AttackLaunch, wire, result.ActorNickname, result.TargetNickname));
            if (result.BlockedByShield)
            {
                await room.PowerUpFx(new PowerUpFxMessage(PowerUpFxKinds.ShieldBreak, "shield", result.TargetNickname, result.ActorNickname));
                await room.PowerUpFx(new PowerUpFxMessage(PowerUpFxKinds.AttackBlocked, wire, result.ActorNickname, result.TargetNickname));
            }
            else
            {
                await room.PowerUpFx(new PowerUpFxMessage(PowerUpFxKinds.AttackHit, wire, result.ActorNickname, result.TargetNickname));
            }

            // Others (host + opponents) see the attack outcome; the caller already got PowerUpUsed.
            await others.PowerUpUsed(used);
        }

        if (result.NewEndsAtUtc is not null)
        {
            if (session.Phase == GamePhase.Racing)
            {
                _race.ScheduleTimeouts(session.Code);
            }
            else
            {
                await others.PowerUpUsed(used);
                _round.ScheduleQuestionEnd(session);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Room {RoomCode} created ({Mode}, {QuestionCount} questions)")]
    private partial void LogRoomCreated(string roomCode, GameMode mode, int questionCount);
}
