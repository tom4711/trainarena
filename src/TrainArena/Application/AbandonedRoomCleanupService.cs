namespace TrainArena.Application;

/// <summary>Runs the <see cref="AbandonedRoomSweeper"/> once a minute while the server is up.</summary>
public sealed class AbandonedRoomCleanupService : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    private readonly AbandonedRoomSweeper _sweeper;
    private readonly TimeProvider _time;
    private readonly ILogger<AbandonedRoomCleanupService> _logger;

    public AbandonedRoomCleanupService(
        AbandonedRoomSweeper sweeper,
        TimeProvider time,
        ILogger<AbandonedRoomCleanupService> logger)
    {
        _sweeper = sweeper;
        _time = time;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, _time);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                SweepOnce();
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Server is stopping.
        }
    }

    private void SweepOnce()
    {
        try
        {
            var removed = _sweeper.Sweep();
            if (removed > 0)
            {
                _logger.LogInformation("Removed {RoomCount} abandoned rooms", removed);
            }
        }
        catch (Exception ex)
        {
            // An unhandled exception here would stop the whole server; try again next minute.
            _logger.LogError(ex, "Cleaning up abandoned rooms failed");
        }
    }
}
