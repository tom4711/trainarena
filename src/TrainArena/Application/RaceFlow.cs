using TrainArena.Contracts;
using TrainArena.Game;

namespace TrainArena.Application;

/// <summary>A race: every player has their own questions and clock; including the timeouts.</summary>
public sealed partial class RaceFlow
{
    private readonly GameSessionStore _sessions;
    private readonly RoomNotifier _notifier;
    private readonly RoomScheduler _scheduler;
    private readonly GameFinisher _finisher;
    private readonly TimeProvider _time;
    private readonly ILogger<RaceFlow> _logger;

    public RaceFlow(
        GameSessionStore sessions,
        RoomNotifier notifier,
        RoomScheduler scheduler,
        GameFinisher finisher,
        TimeProvider time,
        ILogger<RaceFlow> logger)
    {
        _sessions = sessions;
        _notifier = notifier;
        _scheduler = scheduler;
        _finisher = finisher;
        _time = time;
        _logger = logger;
    }

    public async Task StartAsync(GameSession session, string hostConnectionId)
    {
        if (session.StartRace(_time.GetUtcNow()).Error is { } error)
        {
            await _notifier.SendErrorAsync(hostConnectionId, error);
            return;
        }

        LogGameStarted(session.Code, session.ConnectedPlayerCount);
        foreach (var player in session.Players.Where(p => p.IsConnected && p.ConnectionId.Length > 0))
        {
            var race = session.GetRaceState(player.Nickname);
            if (race?.Current is not null && !race.Finished)
            {
                await _notifier.Client(player.ConnectionId).QuestionStarted(GameMessageMapper.ToQuestionStarted(race));
            }
        }

        await BroadcastScoreboardAsync(session);
        ScheduleTimeouts(session.Code);
    }

    public async Task SubmitAnswerAsync(
        GameSession session,
        string connectionId,
        PlayerAnswer answer,
        int? questionIndex,
        DateTimeOffset now)
    {
        var caller = _notifier.Client(connectionId);
        var player = session.FindPlayerByConnection(connectionId);
        if (player is null)
        {
            await caller.AnswerAccepted(new AnswerAcceptedMessage(false, GameErrorMessages.For(GameError.NotAPlayer), null));
            return;
        }

        var submitted = session.SubmitRaceAnswer(player.Nickname, answer, now, questionIndex);
        if (submitted.Error is { } error)
        {
            await caller.AnswerAccepted(new AnswerAcceptedMessage(false, GameErrorMessages.For(error), null));
            return;
        }

        var result = submitted.Value;
        await caller.AnswerAccepted(new AnswerAcceptedMessage(true, null, result.PointsAwarded));

        await _notifier.SendInventoryAsync(session, player.Nickname);
        await DeliverResultAsync(session, player, result, announceRaceFinish: true);
        if (session.Phase != GamePhase.Finished)
        {
            await BroadcastScoreboardAsync(session);
        }

        await ProcessTimeoutsAsync(session);
        ScheduleTimeouts(session.Code);
    }

    /// <summary>Send the player the reveal of their answered question and, if any, their next question.</summary>
    private async Task DeliverResultAsync(
        GameSession session,
        PlayerSnapshot player,
        RaceSubmitResult result,
        bool announceRaceFinish)
    {
        if (string.IsNullOrEmpty(player.ConnectionId))
        {
            return;
        }

        var client = _notifier.Client(player.ConnectionId);
        await client.QuestionEnded(GameMessageMapper.ToQuestionEnded(result));
        if (result.Next is { } next)
        {
            await client.QuestionStarted(GameMessageMapper.ToQuestionStarted(next));
        }

        if (announceRaceFinish && result.RaceFinished)
        {
            await _finisher.FinishAsync(session);
        }
    }

    /// <summary>Time out every player whose race question expired; finish the race if all are done.</summary>
    private async Task ProcessTimeoutsAsync(GameSession session)
    {
        var now = _time.GetUtcNow();
        var anyTimeout = false;
        var raceFinished = false;
        foreach (var player in session.Players)
        {
            var result = session.TryTimeoutRacePlayer(player.Nickname, now);
            if (result is null)
            {
                continue;
            }

            anyTimeout = true;
            raceFinished |= result.RaceFinished;

            if (player.IsConnected && !string.IsNullOrEmpty(player.ConnectionId))
            {
                await _notifier.SendInventoryAsync(session, player.Nickname);
                await DeliverResultAsync(session, player, result, announceRaceFinish: false);
            }
        }

        if (raceFinished)
        {
            await _finisher.FinishAsync(session);
        }
        else if (anyTimeout)
        {
            await BroadcastScoreboardAsync(session);
        }
    }

    public void ScheduleTimeouts(string code)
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

            await ProcessTimeoutsAsync(live);
            ScheduleTimeouts(code);
        });
    }

    private Task BroadcastScoreboardAsync(GameSession session) =>
        _notifier.Room(session).AsyncScoreboard(new AsyncScoreboardMessage(GameMessageMapper.ToRaceScoreboard(session)));

    [LoggerMessage(Level = LogLevel.Information, Message = "Room {RoomCode} started with {PlayerCount} players")]
    private partial void LogGameStarted(string roomCode, int playerCount);
}
