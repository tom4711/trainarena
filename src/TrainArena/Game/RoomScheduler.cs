using System.Collections.Concurrent;
using Microsoft.Extensions.Logging.Abstractions;

namespace TrainArena.Game;

/// <summary>
/// Process-wide delay scheduler for room timers (question end, auto-advance, async timeouts, cleanup).
/// Replaces static ConcurrentDictionaries on <c>GameHub</c>.
/// </summary>
public sealed partial class RoomScheduler : IDisposable
{
    /// <summary>How long Finished rooms stay available for RejoinHost / review restore.</summary>
    public static readonly TimeSpan FinishedRetention = TimeSpan.FromMinutes(30);

    /// <summary>Time a disconnected player has to come back (page reload) before the question may close without them.</summary>
    public static readonly TimeSpan DisconnectGrace = TimeSpan.FromSeconds(3);

    private readonly ConcurrentDictionary<string, CancellationTokenSource> _roundTimers =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _autoAdvanceTimers =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _cleanupTimers =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _disconnectTimers =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private bool _disposed;

    public RoomScheduler(TimeProvider? time = null, ILogger<RoomScheduler>? logger = null)
    {
        _logger = logger ?? NullLogger<RoomScheduler>.Instance;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>Schedule (or replace) the question-end / async-timeout timer for a room.</summary>
    public void ScheduleRoundTimer(string code, TimeSpan delay, Func<CancellationToken, Task> action) =>
        Schedule(_roundTimers, code, delay, action);

    /// <summary>Schedule (or replace) the auto-advance timer for a room.</summary>
    public void ScheduleAutoAdvance(string code, TimeSpan delay, Func<CancellationToken, Task> action) =>
        Schedule(_autoAdvanceTimers, code, delay, action);

    /// <summary>Schedule (or replace) deferred session removal after Finished.</summary>
    public void ScheduleCleanup(string code, TimeSpan delay, Func<CancellationToken, Task> action) =>
        Schedule(_cleanupTimers, code, delay, action);

    /// <summary>Schedule (or replace) the check whether the question can close after a player left.</summary>
    public void ScheduleDisconnectCheck(string code, TimeSpan delay, Func<CancellationToken, Task> action) =>
        Schedule(_disconnectTimers, code, delay, action);

    private void Schedule(
        ConcurrentDictionary<string, CancellationTokenSource> map,
        string code,
        TimeSpan delay,
        Func<CancellationToken, Task> action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentNullException.ThrowIfNull(action);
        ObjectDisposedException.ThrowIf(_disposed, this);

        var cts = new CancellationTokenSource();
        var token = cts.Token;

        // Replace in one step: two callers at once must not leave a timer behind that nobody can cancel.
        CancellationTokenSource? replaced = null;
        map.AddOrUpdate(code, cts, (_, existing) =>
        {
            replaced = existing;
            return cts;
        });
        replaced?.Cancel();
        var due = Task.Delay(delay < TimeSpan.Zero ? TimeSpan.Zero : delay, _time, token);
        _ = Task.Run(async () =>
        {
            try
            {
                await due;
                if (map.TryRemove(KeyValuePair.Create(code, cts)))
                {
                    await action(token);
                }
            }
            catch (OperationCanceledException)
            {
                // Superseded or cancelled.
            }
            catch (Exception ex)
            {
                // The room stays alive (the host can go on by hand), but the cause must be visible.
                LogTimerFailed(ex, code);
            }
        }, CancellationToken.None);
    }

    public bool CancelRoundTimer(string code) => Cancel(_roundTimers, code);

    public bool CancelAutoAdvance(string code) => Cancel(_autoAdvanceTimers, code);

    public bool CancelDisconnectCheck(string code) => Cancel(_disconnectTimers, code);

    public bool CancelCleanup(string code) => Cancel(_cleanupTimers, code);

    private static bool Cancel(ConcurrentDictionary<string, CancellationTokenSource> map, string code)
    {
        if (!map.TryRemove(code, out var existing))
        {
            return false;
        }

        existing.Cancel();
        return true;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Timer callback of room {RoomCode} failed")]
    private partial void LogTimerFailed(Exception exception, string roomCode);

    /// <summary>Cancel gameplay timers for a room (question/async, auto-advance, disconnect check). Cleanup timer kept unless CancelAll.</summary>
    public void CancelGameplay(string code)
    {
        CancelRoundTimer(code);
        CancelAutoAdvance(code);
        CancelDisconnectCheck(code);
    }

    /// <summary>Cancel all timers for a room (including deferred cleanup).</summary>
    public void CancelAll(string code)
    {
        CancelGameplay(code);
        CancelCleanup(code);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var key in _roundTimers.Keys.ToList())
        {
            CancelRoundTimer(key);
        }

        foreach (var key in _autoAdvanceTimers.Keys.ToList())
        {
            CancelAutoAdvance(key);
        }

        foreach (var key in _disconnectTimers.Keys.ToList())
        {
            CancelDisconnectCheck(key);
        }

        foreach (var key in _cleanupTimers.Keys.ToList())
        {
            CancelCleanup(key);
        }
    }
}
