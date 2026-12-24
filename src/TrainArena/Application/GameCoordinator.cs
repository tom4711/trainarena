using Microsoft.AspNetCore.SignalR;
using TrainArena.Contracts;
using TrainArena.Game;
using TrainArena.Game.PowerUps;
using TrainArena.Hubs;

namespace TrainArena.Application;

/// <summary>
/// Application service for live rooms: runs the game flow (start, answer, reveal, advance, finish),
/// owns the room timers and broadcasts results. A singleton that sends exclusively through
/// <see cref="IHubContext{THub,T}"/>, so timer callbacks never touch a disposed hub instance.
/// <see cref="GameHub"/> only forwards client calls here together with the caller's connection id.
/// </summary>
public sealed partial class GameCoordinator
{
    private readonly GameSessionStore _sessions;
    private readonly IHubContext<GameHub, IGameClient> _hub;
    private readonly RoomScheduler _scheduler;
    private readonly IQuizQuestionSource _questions;
    private readonly TimeProvider _time;
    private readonly ILogger<GameCoordinator> _logger;

    public GameCoordinator(
        GameSessionStore sessions,
        IHubContext<GameHub, IGameClient> hub,
        RoomScheduler scheduler,
        IQuizQuestionSource questions,
        TimeProvider time,
        ILogger<GameCoordinator> logger)
    {
        _sessions = sessions;
        _hub = hub;
        _scheduler = scheduler;
        _questions = questions;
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
        var caller = Client(connectionId);
        var (options, setupError) = RoomSetup.FromRequest(powerUpConfig, autoAdvance, exam, asyncRace);
        if (setupError is not null)
        {
            await caller.JoinError(new JoinErrorMessage(setupError));
            return;
        }

        var (questions, loadError) = await _questions.LoadForRoomAsync(quizId, options!.QuestionTags);
        if (loadError is not null)
        {
            await caller.JoinError(new JoinErrorMessage(Text(loadError.Value)));
            return;
        }

        await LeaveCurrentRoomAsync(connectionId);
        var session = _sessions.Create(connectionId, quizId, options.PowerUps, options.AutoAdvance, options.Mode);
        session.SetQuestions(questions);
        LogRoomCreated(session.Code, session.Mode, questions.Count);

        await _hub.Groups.AddToGroupAsync(connectionId, GameHub.RoomGroup(session.Code));
        await caller.RoomCreated(new RoomCreatedMessage(session.Code, session.HostToken));
        await caller.LobbyState(ToLobbyState(session));
    }

    public async Task JoinRoomAsync(string connectionId, string code, string nickname)
    {
        var caller = Client(connectionId);
        if (!_sessions.TryGet(code, out var session))
        {
            await caller.JoinError(new JoinErrorMessage(Text(GameError.RoomNotFound)));
            return;
        }

        var (ok, error) = session.TryJoin(nickname, connectionId);
        if (!ok)
        {
            await caller.JoinError(new JoinErrorMessage(Text(error ?? GameError.JoinFailed)));
            return;
        }

        await LeaveOtherRoomAsync(connectionId, session);
        await AttachToRoomAsync(connectionId, session);
        await SendJoinedAsync(caller, session, nickname);
        await Room(session).PlayerJoined(new PlayerJoinedMessage(nickname.Trim(), session.ConnectedPlayerCount));
        await Room(session).LobbyState(ToLobbyState(session));
        await SendInventoryUpdateAsync(session, nickname.Trim());
    }

    /// <summary>Re-attach a player after SignalR reconnect (same room + nickname).</summary>
    public async Task RejoinRoomAsync(string connectionId, string code, string nickname, string? rejoinToken = null)
    {
        var caller = Client(connectionId);
        if (!_sessions.TryGet(code, out var session))
        {
            await caller.JoinError(new JoinErrorMessage(Text(GameError.RoomNotFound)));
            return;
        }

        var (ok, error) = session.TryRejoin(nickname, connectionId, rejoinToken);
        if (!ok)
        {
            await caller.JoinError(new JoinErrorMessage(Text(error ?? GameError.ReconnectFailed)));
            return;
        }

        await LeaveOtherRoomAsync(connectionId, session);
        await AttachToRoomAsync(connectionId, session);
        await SendJoinedAsync(caller, session, nickname);
        await Room(session).LobbyState(ToLobbyState(session));
        await SendInventoryUpdateAsync(session, nickname.Trim());
        await SyncToCurrentPhaseAsync(session, connectionId);
    }

    /// <summary>Re-attach the host after SignalR reconnect.</summary>
    public async Task RejoinHostAsync(string connectionId, string code, string? hostToken)
    {
        var caller = Client(connectionId);
        if (!_sessions.TryGet(code, out var session))
        {
            await caller.JoinError(new JoinErrorMessage(Text(GameError.RoomNotFound)));
            return;
        }

        if (!session.TryRebindHost(connectionId, hostToken))
        {
            await caller.JoinError(new JoinErrorMessage(Text(GameError.HostTokenInvalid)));
            return;
        }

        await LeaveOtherRoomAsync(connectionId, session);
        await AttachToRoomAsync(connectionId, session);
        await caller.RoomCreated(new RoomCreatedMessage(session.Code, session.HostToken));
        await Room(session).LobbyState(ToLobbyState(session));
        await SyncToCurrentPhaseAsync(session, connectionId);
    }

    private static async Task SendJoinedAsync(IGameClient caller, GameSession session, string nickname)
    {
        var token = session.RejoinTokenFor(nickname);
        if (token is not null)
        {
            await caller.Joined(new JoinedMessage(nickname.Trim(), token));
        }
    }

    /// <summary>A connection that opens a new room gives up its old one, so that room can be cleaned up.</summary>
    private async Task LeaveCurrentRoomAsync(string connectionId)
    {
        if (!_sessions.TryGetByConnection(connectionId, out var previous))
        {
            return;
        }

        await _hub.Groups.RemoveFromGroupAsync(connectionId, GameHub.RoomGroup(previous.Code));
        await HandleDisconnectAsync(connectionId);
    }

    /// <summary>A connection is in one room at a time; without this the old room would count it as connected forever.</summary>
    private async Task LeaveOtherRoomAsync(string connectionId, GameSession joined)
    {
        if (_sessions.TryGetByConnection(connectionId, out var current) && !ReferenceEquals(current, joined))
        {
            await LeaveCurrentRoomAsync(connectionId);
        }
    }

    public async Task HandleDisconnectAsync(string connectionId)
    {
        if (!_sessions.TryGetByConnection(connectionId, out var session))
        {
            return;
        }

        var isHost = session.IsHost(connectionId);
        var wasPlayer = session.MarkDisconnected(connectionId, _time.GetUtcNow() + RoomScheduler.DisconnectGrace);
        _sessions.UnbindConnection(connectionId);

        if (isHost)
        {
            await CancelAutoAdvanceAsync(session.Code, announce: true);
        }

        if (wasPlayer)
        {
            ScheduleDisconnectCheck(session.Code);
            await Room(session).LobbyState(ToLobbyState(session));
        }
    }

    /// <summary>
    /// The player who left may have been the last one without an answer. Check after a short grace
    /// period, so a page reload does not cost that player the question.
    /// </summary>
    private void ScheduleDisconnectCheck(string code) =>
        _scheduler.ScheduleDisconnectCheck(code, RoomScheduler.DisconnectGrace, async _ =>
        {
            if (!_sessions.TryGet(code, out var live))
            {
                return;
            }

            var closed = live.CloseQuestionIfDue(_time.GetUtcNow(), graceIsOver: true);
            if (closed is not null)
            {
                await PublishQuestionClosedAsync(live, closed);
            }
        });

    // ── Host flow ─────────────────────────────────────────────────────────

    /// <summary>Phase 0 single-question demo (ignores the quiz's question list).</summary>
    public async Task StartDemoAsync(string connectionId)
    {
        if (!TryGetHostSession(connectionId, out var session))
        {
            return;
        }

        session.SetQuestions([SeedQuestions.ClassicDemo]);
        await StartNextQuestionAsync(session, notifyConnectionId: connectionId);
    }

    /// <summary>Start the selected quiz from the first question (or start the race).</summary>
    public async Task StartGameAsync(string connectionId)
    {
        if (!TryGetHostSession(connectionId, out var session))
        {
            return;
        }

        if (session.QuestionCount == 0)
        {
            await Client(connectionId).JoinError(new JoinErrorMessage(Text(GameError.QuizHasNoQuestions)));
            return;
        }

        if (session.RaceEnabled)
        {
            await StartRaceAsync(session, connectionId);
            return;
        }

        await StartNextQuestionAsync(session, notifyConnectionId: connectionId);
    }

    public async Task NextQuestionAsync(string connectionId)
    {
        if (!TryGetHostSession(connectionId, out var session))
        {
            return;
        }

        await CancelAutoAdvanceAsync(session.Code, announce: true);
        await AdvanceFromLeaderboardAsync(session, notifyConnectionId: connectionId);
    }

    public async Task PauseQuestionAsync(string connectionId)
    {
        if (!TryGetHostSession(connectionId, out var session))
        {
            return;
        }

        var (ok, error, remaining) = session.TryPauseQuestion(connectionId, _time.GetUtcNow());
        if (!ok)
        {
            await NotifyErrorAsync(connectionId, error ?? GameError.PauseNotPossible);
            return;
        }

        _scheduler.CancelRoundTimer(session.Code);
        await Room(session).QuestionPaused(new QuestionPausedMessage(session.QuestionIndex, (int)remaining.TotalMilliseconds));
    }

    public async Task ResumeQuestionAsync(string connectionId)
    {
        if (!TryGetHostSession(connectionId, out var session))
        {
            return;
        }

        var (ok, error, active) = session.TryResumeQuestion(connectionId, _time.GetUtcNow());
        if (!ok || active is null)
        {
            await NotifyErrorAsync(connectionId, error ?? GameError.PauseNotPossible);
            return;
        }

        ScheduleQuestionEnd(session);
        await Room(session).QuestionResumed(new QuestionResumedMessage(active.Index, active.StartedAtUtc, active.EndsAtUtc));
    }

    public async Task HostArenaEventAsync(string connectionId, string powerUpId)
    {
        var caller = Client(connectionId);
        if (!_sessions.TryGetByConnection(connectionId, out var session))
        {
            await caller.PowerUpError(new PowerUpErrorMessage(Text(GameError.NotInRoom)));
            return;
        }

        if (!session.IsHost(connectionId))
        {
            await caller.PowerUpError(new PowerUpErrorMessage(Text(GameError.HostOnly)));
            return;
        }

        if (!PowerUpIdParser.TryParse(powerUpId, out var id))
        {
            await caller.PowerUpError(new PowerUpErrorMessage(Text(GameError.UnknownPowerUp)));
            return;
        }

        var (ok, error, newEndsAt) = session.TryHostArenaEvent(connectionId, id);
        if (!ok)
        {
            await caller.PowerUpError(new PowerUpErrorMessage(Text(error ?? GameError.ArenaEventFailed)));
            return;
        }

        await Room(session).ArenaEvent(new ArenaEventMessage(PowerUpIdParser.ToWire(id), newEndsAt));
        if (newEndsAt is not null)
        {
            ScheduleQuestionEnd(session);
        }
    }

    // ── Player actions ────────────────────────────────────────────────────

    public Task SubmitAnswerAsync(string connectionId, int optionIndex, int? questionIndex) =>
        SubmitAnswerAsync(connectionId, PlayerAnswer.Choice(optionIndex), questionIndex);

    public async Task SubmitAnswerAsync(string connectionId, PlayerAnswer answer, int? questionIndex)
    {
        var caller = Client(connectionId);
        if (!_sessions.TryGetByConnection(connectionId, out var session))
        {
            await caller.AnswerAccepted(new AnswerAcceptedMessage(false, Text(GameError.NotInRoom), 0));
            return;
        }

        var now = _time.GetUtcNow();
        if (session.Phase == GamePhase.Racing)
        {
            await SubmitRaceAnswerAsync(session, connectionId, answer, questionIndex, now);
            return;
        }

        var (ok, error, points) = session.SubmitAnswer(connectionId, answer, now, questionIndex);
        await caller.AnswerAccepted(new AnswerAcceptedMessage(ok, error is null ? null : Text(error.Value), points));
        if (!ok)
        {
            return;
        }

        var player = session.FindPlayerByConnection(connectionId);
        if (player is not null)
        {
            await Room(session).ScoreUpdate(new ScoreUpdateMessage(player.Nickname, player.Score, points));
        }

        var closed = session.CloseQuestionIfDue(now);
        if (closed is not null)
        {
            await PublishQuestionClosedAsync(session, closed);
        }
    }

    /// <summary>Eligible Störimpuls targets during race (open question, not self).</summary>
    public string[] ListRaceDisruptTargets(string connectionId) =>
        _sessions.TryGetByConnection(connectionId, out var session)
            ? session.GetRaceDisruptTargets(connectionId).ToArray()
            : [];

    public async Task UsePowerUpAsync(string connectionId, string powerUpId, string? targetNickname)
    {
        var caller = Client(connectionId);
        if (!_sessions.TryGetByConnection(connectionId, out var session))
        {
            await caller.PowerUpError(new PowerUpErrorMessage(Text(GameError.NotInRoom)));
            return;
        }

        if (!PowerUpIdParser.TryParse(powerUpId, out var id))
        {
            await caller.PowerUpError(new PowerUpErrorMessage(Text(GameError.UnknownPowerUp)));
            return;
        }

        var (ok, error, result) = session.TryUsePowerUp(connectionId, id, targetNickname);
        if (!ok || result is null)
        {
            await caller.PowerUpError(new PowerUpErrorMessage(Text(error ?? GameError.PowerUpFailed)));
            return;
        }

        var wire = PowerUpIdParser.ToWire(result.Id);
        var used = new PowerUpUsedMessage(
            wire,
            true,
            result.MaskedWrongIndexes,
            result.NewEndsAtUtc,
            result.ActorNickname,
            result.TargetNickname,
            result.BlockedByShield,
            ToFxKind(result));
        await caller.PowerUpUsed(used);

        if (result.ActorNickname is not null)
        {
            await SendInventoryUpdateAsync(session, result.ActorNickname);
        }

        var room = Room(session);
        var others = _hub.Clients.GroupExcept(GameHub.RoomGroup(session.Code), connectionId);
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
                ScheduleRaceTimeouts(session.Code);
            }
            else
            {
                await others.PowerUpUsed(used);
                ScheduleQuestionEnd(session);
            }
        }
    }

    // ── Sync round flow ───────────────────────────────────────────────────

    /// <summary>
    /// Start the next quiz question. <paramref name="notifyConnectionId"/> receives errors when the
    /// host triggered the start; timer-driven starts (auto-advance) pass null and fail silently.
    /// </summary>
    private async Task StartNextQuestionAsync(GameSession session, string? notifyConnectionId)
    {
        await CancelAutoAdvanceAsync(session.Code, announce: false);

        var next = session.PeekNextQuestion();
        if (next is null)
        {
            await NotifyErrorAsync(notifyConnectionId, GameError.NoQuestionAvailable);
            return;
        }

        var (ok, error) = session.StartQuestion(next, _time.GetUtcNow());
        if (!ok)
        {
            await NotifyErrorAsync(notifyConnectionId, error ?? GameError.CannotStart);
            return;
        }

        var active = ScheduleQuestionEnd(session);
        if (active is not null)
        {
            if (active.Index == 0)
            {
                LogGameStarted(session.Code, session.ConnectedPlayerCount);
            }

            await Room(session).QuestionStarted(ToQuestionStartedMessage(active));
        }
    }

    /// <summary>Broadcast a closed question: reveal, streak inventories, leaderboard, auto-advance.</summary>
    private async Task PublishQuestionClosedAsync(GameSession session, QuestionClosed closed)
    {
        // The question-end timer is deliberately not cancelled here: a leftover timer finds nothing
        // due and does nothing, while cancelling could hit the timer of a question started meanwhile.
        var room = Room(session);
        await room.QuestionEnded(new QuestionEndedMessage(
            closed.CorrectIndex,
            closed.QuestionIndex,
            closed.QuestionCount,
            closed.Explanation,
            closed.CorrectIndexes?.ToArray(),
            QuestionKinds.ToWire(closed.Kind),
            closed.AcceptedAnswers,
            closed.Counts?.ToArray(),
            ToTextAnswers(closed.TextAnswers)));
        await BroadcastInventoryUpdatesAsync(session);
        await room.Leaderboard(ToLeaderboard(session));
        await ScheduleAutoAdvanceAsync(session);
    }

    private async Task AdvanceFromLeaderboardAsync(GameSession session, string? notifyConnectionId)
    {
        if (session.Phase != GamePhase.Leaderboard)
        {
            return;
        }

        await CancelAutoAdvanceAsync(session.Code, announce: false);

        if (session.HasMoreQuestions)
        {
            await StartNextQuestionAsync(session, notifyConnectionId);
            return;
        }

        var (ok, error) = session.TryFinish();
        if (!ok)
        {
            await NotifyErrorAsync(notifyConnectionId, error ?? GameError.FinishFailed);
            return;
        }

        await Room(session).GameFinished(ToFinished(session));
        await Client(session.HostConnectionId).HostResults(ToHostResults(session));
        ScheduleRoomCleanup(session.Code);
    }

    /// <summary>
    /// (Re)arm the room's question-end timer from the session's current state, read atomically, so a
    /// late caller (e.g. ExtraTime processed after the question closed) can never arm a stale deadline.
    /// When the timer fires it closes the question only if it is due; otherwise (deadline moved, or a
    /// newer question replaced it) it re-arms for the current deadline. Returns the active question,
    /// or null when none is active.
    /// </summary>
    private ActiveQuestion? ScheduleQuestionEnd(GameSession session)
    {
        var active = session.GetActiveQuestion();
        if (active is null)
        {
            return null;
        }

        // Paused: no timer; ResumeQuestionAsync arms it again for the shifted deadline.
        if (session.PausedRemaining is not null)
        {
            _scheduler.CancelRoundTimer(session.Code);
            return active;
        }

        var code = session.Code;
        _scheduler.ScheduleRoundTimer(code, active.EndsAtUtc - _time.GetUtcNow(), async _ =>
        {
            if (!_sessions.TryGet(code, out var live))
            {
                return;
            }

            var closed = live.CloseQuestionIfDue(_time.GetUtcNow());
            if (closed is not null)
            {
                await PublishQuestionClosedAsync(live, closed);
            }
            else
            {
                ScheduleQuestionEnd(live);
            }
        });

        return active;
    }

    private async Task ScheduleAutoAdvanceAsync(GameSession session)
    {
        if (!session.AutoAdvance.Enabled || session.Phase != GamePhase.Leaderboard)
        {
            return;
        }

        var code = session.Code;
        await CancelAutoAdvanceAsync(code, announce: false);

        var delay = TimeSpan.FromSeconds(session.AutoAdvance.DelaySeconds);
        _scheduler.ScheduleAutoAdvance(code, delay, async _ =>
        {
            if (_sessions.TryGet(code, out var live))
            {
                await AdvanceFromLeaderboardAsync(live, notifyConnectionId: null);
            }
        });

        await Room(session).AutoAdvanceScheduled(new AutoAdvanceScheduledMessage(_time.GetUtcNow() + delay));
    }

    private async Task CancelAutoAdvanceAsync(string code, bool announce)
    {
        if (_scheduler.CancelAutoAdvance(code) && announce)
        {
            await _hub.Clients.Group(GameHub.RoomGroup(code)).AutoAdvanceCancelled(new AutoAdvanceCancelledMessage());
        }
    }

    // ── Race flow ───────────────────────────────────────────────────

    private async Task StartRaceAsync(GameSession session, string hostConnectionId)
    {
        await CancelAutoAdvanceAsync(session.Code, announce: false);

        var (ok, error) = session.StartRace(_time.GetUtcNow());
        if (!ok)
        {
            await NotifyErrorAsync(hostConnectionId, error ?? GameError.CannotStart);
            return;
        }

        LogGameStarted(session.Code, session.ConnectedPlayerCount);
        foreach (var player in session.Players.Where(p => p.IsConnected && p.ConnectionId.Length > 0))
        {
            var race = session.GetRaceState(player.Nickname);
            if (race?.Current is not null && !race.Finished)
            {
                await Client(player.ConnectionId).QuestionStarted(ToRaceQuestionStartedMessage(race));
            }
        }

        await BroadcastRaceScoreboardAsync(session);
        ScheduleRaceTimeouts(session.Code);
    }

    private async Task SubmitRaceAnswerAsync(
        GameSession session,
        string connectionId,
        PlayerAnswer answer,
        int? questionIndex,
        DateTimeOffset now)
    {
        var caller = Client(connectionId);
        var player = session.FindPlayerByConnection(connectionId);
        if (player is null)
        {
            await caller.AnswerAccepted(new AnswerAcceptedMessage(false, Text(GameError.NotAPlayer), 0));
            return;
        }

        var result = session.SubmitRaceAnswer(player.Nickname, answer, now, questionIndex);
        await caller.AnswerAccepted(new AnswerAcceptedMessage(result.Ok, result.Error is null ? null : Text(result.Error.Value), result.PointsAwarded));
        if (!result.Ok)
        {
            return;
        }

        await SendInventoryUpdateAsync(session, player.Nickname);
        await DeliverRaceResultAsync(session, player, result, announceRaceFinish: true);
        if (session.Phase != GamePhase.Finished)
        {
            await BroadcastRaceScoreboardAsync(session);
        }

        await ProcessRaceTimeoutsAsync(session);
        ScheduleRaceTimeouts(session.Code);
    }

    /// <summary>Send the player the reveal of their answered question and, if any, their next question.</summary>
    private async Task DeliverRaceResultAsync(
        GameSession session,
        PlayerSnapshot player,
        RaceSubmitResult result,
        bool announceRaceFinish)
    {
        if (string.IsNullOrEmpty(player.ConnectionId))
        {
            return;
        }

        var client = Client(player.ConnectionId);
        await client.QuestionEnded(new QuestionEndedMessage(
            result.CorrectIndex,
            result.NextIndex - 1,
            result.Total,
            result.Explanation,
            result.CorrectIndexes?.ToArray(),
            QuestionKinds.ToWire(result.Kind),
            result.AcceptedAnswers));

        if (!result.PlayerFinished && result.NextQuestion is not null
            && result.NextStartedAtUtc is not null && result.NextEndsAtUtc is not null)
        {
            await client.QuestionStarted(ToQuestionStarted(
                result.NextIndex,
                result.Total,
                result.NextQuestion,
                result.NextStartedAtUtc.Value,
                result.NextEndsAtUtc.Value));
        }

        if (announceRaceFinish && result.RaceFinished)
        {
            await FinishRaceAsync(session);
        }
    }

    /// <summary>Time out every player whose race question expired; finish the race if all are done.</summary>
    private async Task ProcessRaceTimeoutsAsync(GameSession session)
    {
        var now = _time.GetUtcNow();
        var anyTimeout = false;
        var raceFinished = false;
        foreach (var player in session.Players)
        {
            var (timedOut, result) = session.TryTimeoutRacePlayer(player.Nickname, now);
            if (!timedOut || result is null)
            {
                continue;
            }

            anyTimeout = true;
            raceFinished |= result.RaceFinished;

            if (player.IsConnected && !string.IsNullOrEmpty(player.ConnectionId))
            {
                await SendInventoryUpdateAsync(session, player.Nickname);
                await DeliverRaceResultAsync(session, player, result, announceRaceFinish: false);
            }
        }

        if (raceFinished)
        {
            await FinishRaceAsync(session);
        }
        else if (anyTimeout)
        {
            await BroadcastRaceScoreboardAsync(session);
        }
    }

    private void ScheduleRaceTimeouts(string code)
    {
        _scheduler.CancelRoundTimer(code);
        if (!_sessions.TryGet(code, out var session))
        {
            return;
        }

        var deadline = session.GetNextRaceDeadline();
        if (deadline is null)
        {
            return;
        }

        _scheduler.ScheduleRoundTimer(code, deadline.Value - _time.GetUtcNow(), async _ =>
        {
            if (!_sessions.TryGet(code, out var live) || live.Phase != GamePhase.Racing)
            {
                return;
            }

            await ProcessRaceTimeoutsAsync(live);
            ScheduleRaceTimeouts(code);
        });
    }

    private async Task FinishRaceAsync(GameSession session)
    {
        await Room(session).GameFinished(ToRaceFinished(session));
        await Client(session.HostConnectionId).HostResults(ToHostResults(session));
        ScheduleRoomCleanup(session.Code);
    }

    private Task BroadcastRaceScoreboardAsync(GameSession session) =>
        Room(session).AsyncScoreboard(new AsyncScoreboardMessage(ToRaceScoreboard(session)));

    // ── Reconnect sync ────────────────────────────────────────────────────

    private async Task SyncToCurrentPhaseAsync(GameSession session, string connectionId)
    {
        var caller = Client(connectionId);
        switch (session.Phase)
        {
            case GamePhase.QuestionActive when session.GetActiveQuestion() is { } active:
                await caller.QuestionStarted(ToQuestionStartedMessage(active));
                if (session.PausedRemaining is { } left)
                {
                    await caller.QuestionPaused(new QuestionPausedMessage(active.Index, (int)left.TotalMilliseconds));
                }

                break;
            case GamePhase.Leaderboard:
                await caller.Leaderboard(ToLeaderboard(session));
                break;
            case GamePhase.Finished:
                await caller.GameFinished(session.RaceEnabled ? ToRaceFinished(session) : ToFinished(session));
                if (session.IsHost(connectionId))
                {
                    await caller.HostResults(ToHostResults(session));
                }

                break;
            case GamePhase.Racing:
                await SyncToRacePhaseAsync(session, connectionId);
                break;
        }
    }

    private async Task SyncToRacePhaseAsync(GameSession session, string connectionId)
    {
        var caller = Client(connectionId);
        var scoreboard = new AsyncScoreboardMessage(ToRaceScoreboard(session));
        if (session.IsHost(connectionId))
        {
            await caller.AsyncScoreboard(scoreboard);
            return;
        }

        var player = session.FindPlayerByConnection(connectionId);
        var race = player is null ? null : session.GetRaceState(player.Nickname);
        if (race is null)
        {
            return;
        }

        if (race.Finished)
        {
            await caller.AsyncScoreboard(scoreboard);
            if (race.Index > 0)
            {
                var last = race.Order[race.Index - 1];
                await caller.QuestionEnded(new QuestionEndedMessage(
                    last.CorrectIndex,
                    race.Index - 1,
                    race.Order.Count,
                    last.Explanation,
                    last.CorrectIndexes.ToArray(),
                    QuestionKinds.ToWire(last.Kind),
                    last.Kind == QuestionKind.Text ? last.Options : null));
            }

            return;
        }

        if (race.Current is null || race.QuestionStartedAtUtc is null || race.EndsAtUtc is null)
        {
            return;
        }

        await caller.AsyncScoreboard(scoreboard);
        await caller.QuestionStarted(ToRaceQuestionStartedMessage(race));
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private IGameClient Client(string connectionId) => _hub.Clients.Client(connectionId);

    private IGameClient Room(GameSession session) => _hub.Clients.Group(GameHub.RoomGroup(session.Code));

    private async Task AttachToRoomAsync(string connectionId, GameSession session)
    {
        _sessions.BindConnection(connectionId, session.Code);
        await _hub.Groups.AddToGroupAsync(connectionId, GameHub.RoomGroup(session.Code));
    }

    private bool TryGetHostSession(string connectionId, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out GameSession? session) =>
        _sessions.TryGetByConnection(connectionId, out session) && session.IsHost(connectionId);

    private Task NotifyErrorAsync(string? connectionId, GameError error) =>
        connectionId is null
            ? Task.CompletedTask
            : Client(connectionId).JoinError(new JoinErrorMessage(Text(error)));

    /// <summary>Domain error code → German text for the client (the only place codes become UI text).</summary>
    private static string Text(GameError error) => GameErrorMessages.For(error);

    /// <summary>
    /// Stop gameplay timers and schedule deferred store removal so host/player can still
    /// <c>RejoinHost</c>/<c>RejoinRoom</c> briefly to restore the Finished/review payload.
    /// </summary>
    private void ScheduleRoomCleanup(string code)
    {
        LogGameFinished(code);
        _scheduler.CancelGameplay(code);
        _scheduler.ScheduleCleanup(code, RoomScheduler.FinishedRetention, _ =>
        {
            _sessions.Remove(code);
            LogRoomRemoved(code);
            return Task.CompletedTask;
        });
    }

    private async Task SendInventoryUpdateAsync(GameSession session, string nickname)
    {
        var state = session.GetPowerUpState(nickname);
        var player = session.FindPlayer(nickname);
        if (state is null || player is null || string.IsNullOrEmpty(player.ConnectionId))
        {
            return;
        }

        await Client(player.ConnectionId).InventoryUpdate(ToInventoryUpdateMessage(state));
    }

    private async Task BroadcastInventoryUpdatesAsync(GameSession session)
    {
        foreach (var player in session.Players.Where(p => p.IsConnected && p.ConnectionId.Length > 0))
        {
            var state = session.GetPowerUpState(player.Nickname);
            if (state is not null)
            {
                await Client(player.ConnectionId).InventoryUpdate(ToInventoryUpdateMessage(state));
            }
        }
    }

    // ── Message mapping ───────────────────────────────────────────────────

    /// <summary>Client animation for the actor's own PowerUpUsed message (presentation, not domain).</summary>
    private static string? ToFxKind(PowerUpUseResult result) => result.Id switch
    {
        PowerUpId.Shield => PowerUpFxKinds.ShieldUp,
        PowerUpId.Disrupt => result.BlockedByShield ? PowerUpFxKinds.AttackBlocked : PowerUpFxKinds.AttackHit,
        _ => null,
    };

    private static QuestionStartedMessage ToQuestionStartedMessage(ActiveQuestion active) =>
        ToQuestionStarted(active.Index, active.Count, active.Question, active.StartedAtUtc, active.EndsAtUtc);

    private static QuestionStartedMessage ToRaceQuestionStartedMessage(PlayerRaceSnapshot race) =>
        ToQuestionStarted(race.Index, race.Order.Count, race.Current!, race.QuestionStartedAtUtc!.Value, race.EndsAtUtc!.Value);

    private static QuestionStartedMessage ToQuestionStarted(
        int index,
        int total,
        QuizQuestion question,
        DateTimeOffset startedAtUtc,
        DateTimeOffset endsAtUtc) =>
        new(
            index,
            total,
            question.Text,
            // Typed questions: the accepted answers must not reach the phones before the reveal.
            question.IsTyped ? [] : question.Options,
            startedAtUtc,
            endsAtUtc,
            question.ImageUrl,
            QuestionKinds.ToWire(question.Kind));

    private static LobbyStateMessage ToLobbyState(GameSession session)
    {
        var players = session.Players;
        return new LobbyStateMessage(
            players.Select(p => new LobbyPlayerDto(p.Nickname, p.IsConnected)).ToList(),
            players.Count(p => p.IsConnected));
    }

    private static LeaderboardMessage ToLeaderboard(GameSession session)
    {
        var progress = session.GetRoundProgress();
        return new LeaderboardMessage(
            ToLeaderboardEntries(session),
            progress.QuestionIndex,
            progress.QuestionCount,
            progress.HasMoreQuestions);
    }

    private static List<LeaderboardEntryDto> ToLeaderboardEntries(GameSession session) =>
        session.GetLeaderboard()
            .Select(e => new LeaderboardEntryDto(e.Nickname, e.Score))
            .ToList();

    private static IReadOnlyList<AsyncScoreboardEntryDto> ToRaceScoreboard(GameSession session) =>
        session.GetRaceScoreboard()
            .Select(e => new AsyncScoreboardEntryDto(e.Nickname, e.Score, e.AnsweredCount, e.Total))
            .ToList();

    private static IReadOnlyList<QuestionReviewDto> ToReview(GameSession session) =>
        session.Review.Select(r => new QuestionReviewDto(
            r.QuestionIndex,
            r.Text,
            r.Options,
            r.CorrectIndex,
            r.Counts,
            r.AnsweredCount,
            r.PlayerCount,
            r.CorrectCount,
            r.Explanation,
            r.Tags.ToList(),
            r.IhkPoints,
            QuestionKinds.ToWire(r.Kind),
            r.CorrectIndexes.ToArray(),
            ToTextAnswers(r.TextAnswers))).ToList();

    private static IReadOnlyList<TextAnswerDto>? ToTextAnswers(IReadOnlyList<TextAnswerCount>? answers) =>
        answers is null || answers.Count == 0
            ? null
            : answers.Select(a => new TextAnswerDto(a.Text, a.Count, a.Correct)).ToList();

    private static GameFinishedMessage ToFinished(GameSession session)
    {
        IReadOnlyList<IhkResultDto>? ihk = null;
        if (session.ExamMode)
        {
            ihk = session.GetIhkResults()
                .Select(r => new IhkResultDto(r.Nickname, r.Points, r.Grade, r.Passed))
                .ToList();
        }

        return new GameFinishedMessage(ToLeaderboardEntries(session), ToReview(session), session.ExamMode, ihk);
    }

    private static HostResultsMessage ToHostResults(GameSession session)
    {
        var questionCount = session.Review.Count;
        var results = session.PlayerResults;
        var players = session.Players
            .OrderByDescending(p => p.Score)
            .ThenBy(p => p.Nickname, StringComparer.OrdinalIgnoreCase)
            .Select(p =>
            {
                results.TryGetValue(p.Nickname, out var byQuestion);
                var answers = Enumerable.Range(0, questionCount)
                    .Select(i => byQuestion is not null && byQuestion.TryGetValue(i, out var ok) ? ok : (bool?)null)
                    .ToList();
                return new PlayerResultDto(p.Nickname, p.Score, answers);
            })
            .ToList();
        return new HostResultsMessage(players);
    }

    private static GameFinishedMessage ToRaceFinished(GameSession session) =>
        new(ToLeaderboardEntries(session), ToReview(session), false, null);

    private static InventoryUpdateMessage ToInventoryUpdateMessage(PowerUpStateSnapshot state) =>
        new(
            state.Inventory.ToDictionary(
                kv => PowerUpIdParser.ToWire(kv.Key),
                kv => kv.Value),
            state.Streak);

    // ── Log messages: room code only, never nicknames or tokens ───────────

    [LoggerMessage(Level = LogLevel.Information, Message = "Room {RoomCode} created ({Mode}, {QuestionCount} questions)")]
    private partial void LogRoomCreated(string roomCode, GameMode mode, int questionCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "Room {RoomCode} started with {PlayerCount} players")]
    private partial void LogGameStarted(string roomCode, int playerCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "Room {RoomCode} finished")]
    private partial void LogGameFinished(string roomCode);

    [LoggerMessage(Level = LogLevel.Information, Message = "Room {RoomCode} removed")]
    private partial void LogRoomRemoved(string roomCode);
}
