using Microsoft.Extensions.Options;
using TrainArena.Game;

namespace TrainArena.Application;

/// <summary>
/// Removes rooms that nobody is connected to any more (host closed the page in the lobby or mid-game).
/// Finished rooms with people still connected are handled by the cleanup timer of the game flow.
/// Not thread-safe: only <see cref="AbandonedRoomCleanupService"/> calls <see cref="Sweep"/>, one run at a time.
/// </summary>
public sealed partial class AbandonedRoomSweeper
{
    private readonly GameSessionStore _sessions;
    private readonly RoomScheduler _scheduler;
    private readonly TimeProvider _time;
    private readonly TimeSpan _retention;
    private readonly ILogger<AbandonedRoomSweeper> _logger;
    private readonly Dictionary<GameSession, DateTimeOffset> _emptySince = [];

    public AbandonedRoomSweeper(GameSessionStore sessions, RoomScheduler scheduler, IOptions<RoomRetentionOptions> options, TimeProvider time, ILogger<AbandonedRoomSweeper> logger)
    {
        _sessions = sessions;
        _scheduler = scheduler;
        _retention = options.Value.Retention;
        _time = time;
        _logger = logger;
    }

    /// <summary>One pass over all rooms; returns how many were removed.</summary>
    public int Sweep()
    {
        var now = _time.GetUtcNow();
        var empty = _sessions.Sessions.Where(s => !s.HasConnections).ToHashSet();

        // Forget rooms that are in use again or already gone.
        foreach (var session in _emptySince.Keys.Where(s => !empty.Contains(s)).ToList())
        {
            _emptySince.Remove(session);
        }

        var removed = 0;
        foreach (var session in empty)
        {
            if (!_emptySince.TryGetValue(session, out var since))
            {
                _emptySince[session] = now;
                continue;
            }

            if (now - since < _retention)
            {
                continue;
            }

            _scheduler.CancelAll(session.Code);
            _sessions.Remove(session.Code);
            _emptySince.Remove(session);
            LogAbandonedRoomRemoved(session.Code);
            removed++;
        }

        return removed;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Room {RoomCode} removed, nobody was connected any more")]
    private partial void LogAbandonedRoomRemoved(string roomCode);
}
