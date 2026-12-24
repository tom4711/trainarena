using Microsoft.Extensions.Options;
using TrainArena.Game;

namespace TrainArena.Application;

/// <summary>Ends a round or a race: final results, then the room stays for a while and is removed.</summary>
public sealed partial class GameFinisher
{
    private readonly GameSessionStore _sessions;
    private readonly RoomNotifier _notifier;
    private readonly RoomScheduler _scheduler;
    private readonly TimeSpan _retention;
    private readonly ILogger<GameFinisher> _logger;

    public GameFinisher(
        GameSessionStore sessions,
        RoomNotifier notifier,
        RoomScheduler scheduler,
        IOptions<RoomRetentionOptions> options,
        ILogger<GameFinisher> logger)
    {
        _sessions = sessions;
        _notifier = notifier;
        _scheduler = scheduler;
        _retention = options.Value.Retention;
        _logger = logger;
    }

    public async Task FinishAsync(GameSession session)
    {
        await _notifier.Room(session).GameFinished(GameMessageMapper.ToFinished(session));
        await _notifier.Client(session.HostConnectionId).HostResults(GameMessageMapper.ToHostResults(session));
        ScheduleRoomCleanup(session.Code);
    }

    /// <summary>
    /// Stop gameplay timers and schedule deferred store removal so host/player can still
    /// <c>RejoinHost</c>/<c>RejoinRoom</c> briefly to restore the Finished/review payload.
    /// </summary>
    private void ScheduleRoomCleanup(string code)
    {
        LogGameFinished(code);
        _scheduler.CancelGameplay(code);
        _scheduler.ScheduleCleanup(code, _retention, _ =>
        {
            _sessions.Remove(code);
            LogRoomRemoved(code);
            return Task.CompletedTask;
        });
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Room {RoomCode} finished")]
    private partial void LogGameFinished(string roomCode);

    [LoggerMessage(Level = LogLevel.Information, Message = "Room {RoomCode} removed")]
    private partial void LogRoomRemoved(string roomCode);
}
