using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using TrainArena.Game;

namespace TrainArena.Tests;

/// <summary>Room timers fire once and never fail silently (#101).</summary>
public class RoomSchedulerTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(8);
    private readonly FakeTimeProvider _clock = new();

    [Fact]
    public void FailingCallback_IsLoggedWithRoomCode()
    {
        var logger = new FakeLogger<RoomScheduler>();
        using var scheduler = new RoomScheduler(_clock, logger);
        scheduler.ScheduleRoundTimer("ABC123", TimeSpan.Zero, _ => throw new InvalidOperationException("kaputt"));

        Assert.True(SpinWait.SpinUntil(() => logger.Collector.Count > 0, Timeout));
        var record = logger.LatestRecord;
        Assert.Equal(LogLevel.Error, record.Level);
        Assert.IsType<InvalidOperationException>(record.Exception);
        Assert.Equal("ABC123", record.GetStructuredStateValue("RoomCode"));
    }

    [Fact]
    public async Task ParallelSchedule_LeavesExactlyOneTimer()
    {
        using var scheduler = new RoomScheduler(_clock);
        var fired = 0;
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Parallel.For(0, 200, _ => scheduler.ScheduleAutoAdvance("ABC123", TimeSpan.FromSeconds(5), _ =>
        {
            Interlocked.Increment(ref fired);
            first.TrySetResult();
            return Task.CompletedTask;
        }));

        // The timers start on the thread pool, so keep the clock moving until one fires.
        while (!first.Task.IsCompleted)
        {
            _clock.Advance(TimeSpan.FromSeconds(5));
            await Task.Yield();
        }

        // Marker timer: whatever was still due has fired before it.
        var marker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        scheduler.ScheduleCleanup("ABC123", TimeSpan.Zero, _ =>
        {
            marker.TrySetResult();
            return Task.CompletedTask;
        });
        await marker.Task.WaitAsync(Timeout);
        Assert.Equal(1, fired);
        Assert.False(scheduler.CancelAutoAdvance("ABC123"));
    }
}
