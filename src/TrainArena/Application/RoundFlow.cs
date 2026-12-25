using TrainArena.Contracts;
using TrainArena.Game;

namespace TrainArena.Application;

/// <summary>A normal round: question, reveal, leaderboard, next question, end; including its timers.</summary>
public sealed partial class RoundFlow
{
    /// <summary>
    /// The pages show the solution this long before the leaderboard (REVEAL_BEAT_MS in shared.js).
    /// Auto-advance waits for it, so the chosen delay still counts from the leaderboard.
    /// </summary>
    public static readonly TimeSpan RevealBeat = TimeSpan.FromSeconds(2);

    private readonly GameSessionStore _sessions;
    private readonly RoomNotifier _notifier;
    private readonly RoomScheduler _scheduler;
    private readonly GameFinisher _finisher;
    private readonly TimeProvider _time;
    private readonly ILogger<RoundFlow> _logger;

    public RoundFlow(
        GameSessionStore sessions,
        RoomNotifier notifier,
        RoomScheduler scheduler,
        GameFinisher finisher,
        TimeProvider time,
        ILogger<RoundFlow> logger)
    {
        _sessions = sessions;
        _notifier = notifier;
        _scheduler = scheduler;
        _finisher = finisher;
        _time = time;
        _logger = logger;
    }

    /// <summary>
    /// Start the next quiz question. <paramref name="notifyConnectionId"/> receives errors when the
    /// host triggered the start; timer-driven starts (auto-advance) pass null and fail silently.
    /// </summary>
    public async Task StartNextQuestionAsync(GameSession session, string? notifyConnectionId)
    {
        await CancelAutoAdvanceAsync(session, announce: false);

        var next = session.PeekNextQuestion();
        if (next is null)
        {
            await _notifier.SendErrorAsync(notifyConnectionId, GameError.NoQuestionAvailable);
            return;
        }

        if (session.StartQuestion(next, _time.GetUtcNow()).Error is { } error)
        {
            await _notifier.SendErrorAsync(notifyConnectionId, error);
            return;
        }

        var active = ScheduleQuestionEnd(session);
        if (active is not null)
        {
            if (active.Index == 0)
            {
                LogGameStarted(session.Code, session.ConnectedPlayerCount);
            }

            await _notifier.Room(session).QuestionStarted(GameMessageMapper.ToQuestionStarted(active));
        }
    }

    /// <summary>Broadcast a closed question: reveal, streak inventories, leaderboard, auto-advance.</summary>
    public async Task PublishQuestionClosedAsync(GameSession session, QuestionClosed closed)
    {
        // The question-end timer is deliberately not cancelled here: a leftover timer finds nothing
        // due and does nothing, while cancelling could hit the timer of a question started meanwhile.
        var room = _notifier.Room(session);
        await room.QuestionEnded(GameMessageMapper.ToQuestionEnded(closed));
        await _notifier.BroadcastInventoriesAsync(session);
        await room.Leaderboard(GameMessageMapper.ToLeaderboard(session));
        await ScheduleAutoAdvanceAsync(session);
    }

    public async Task AdvanceFromLeaderboardAsync(GameSession session, string? notifyConnectionId)
    {
        if (session.Phase != GamePhase.Leaderboard)
        {
            return;
        }

        await CancelAutoAdvanceAsync(session, announce: false);

        if (session.HasMoreQuestions)
        {
            await StartNextQuestionAsync(session, notifyConnectionId);
            return;
        }

        if (session.TryFinish().Error is { } error)
        {
            await _notifier.SendErrorAsync(notifyConnectionId, error);
            return;
        }

        await _finisher.FinishAsync(session);
    }

    /// <summary>
    /// (Re)arm the room's question-end timer from the session's current state, read atomically, so a
    /// late caller (e.g. ExtraTime processed after the question closed) can never arm a stale deadline.
    /// When the timer fires it closes the question only if it is due; otherwise (deadline moved, or a
    /// newer question replaced it) it re-arms for the current deadline. Returns the active question,
    /// or null when none is active.
    /// </summary>
    public ActiveQuestion? ScheduleQuestionEnd(GameSession session)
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
        await CancelAutoAdvanceAsync(session, announce: false);

        var delay = RevealBeat + TimeSpan.FromSeconds(session.AutoAdvance.DelaySeconds);
        _scheduler.ScheduleAutoAdvance(code, delay, async _ =>
        {
            if (_sessions.TryGet(code, out var live))
            {
                await AdvanceFromLeaderboardAsync(live, notifyConnectionId: null);
            }
        });

        await _notifier.Room(session).AutoAdvanceScheduled(new AutoAdvanceScheduledMessage(_time.GetUtcNow() + delay));
    }

    public async Task CancelAutoAdvanceAsync(GameSession session, bool announce)
    {
        if (_scheduler.CancelAutoAdvance(session.Code) && announce)
        {
            await _notifier.Room(session).AutoAdvanceCancelled(new AutoAdvanceCancelledMessage());
        }
    }

    /// <summary>
    /// The player who left may have been the last one without an answer. Check after a short grace
    /// period, so a page reload does not cost that player the question.
    /// </summary>
    public void ScheduleDisconnectCheck(string code) =>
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Room {RoomCode} started with {PlayerCount} players")]
    private partial void LogGameStarted(string roomCode, int playerCount);
}
