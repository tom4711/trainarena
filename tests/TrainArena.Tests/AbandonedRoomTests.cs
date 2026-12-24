using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using TrainArena.Application;
using TrainArena.Contracts;
using TrainArena.Data;
using TrainArena.Game;

namespace TrainArena.Tests;

/// <summary>Rooms without any connection are removed after a while (#97).</summary>
public sealed class AbandonedRoomTests : IDisposable
{
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);
    private readonly GameSessionStore _store = new(new RoomCodeGenerator());
    private readonly RoomScheduler _scheduler;
    private readonly AbandonedRoomSweeper _sweeper;

    public AbandonedRoomTests()
    {
        _scheduler = new RoomScheduler(_clock);
        _sweeper = new AbandonedRoomSweeper(_store, _scheduler, _clock, NullLogger<AbandonedRoomSweeper>.Instance);
    }

    public void Dispose() => _scheduler.Dispose();

    [Fact]
    public void EmptyRoom_IsRemovedAfterRetention()
    {
        var room = _store.Create("host", Guid.NewGuid());
        room.MarkDisconnected("host");
        Assert.Equal(0, _sweeper.Sweep());
        _clock.Advance(AbandonedRoomSweeper.Retention - TimeSpan.FromSeconds(1));
        Assert.Equal(0, _sweeper.Sweep());
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, _sweeper.Sweep());
        Assert.False(_store.TryGet(room.Code, out _));
    }

    [Fact]
    public void RoomWithHostOrPlayer_Stays()
    {
        var withHost = _store.Create("host-1", Guid.NewGuid());
        var withPlayer = _store.Create("host-2", Guid.NewGuid());
        Assert.True(withPlayer.TryJoin("Ada", "ada").ok);
        withPlayer.MarkDisconnected("host-2");

        _sweeper.Sweep();
        _clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(0, _sweeper.Sweep());
        Assert.True(_store.TryGet(withHost.Code, out _));
        Assert.True(_store.TryGet(withPlayer.Code, out _));
    }

    [Fact]
    public void HostComesBack_RestartsTheRetention()
    {
        var room = _store.Create("host", Guid.NewGuid());
        room.MarkDisconnected("host");
        _sweeper.Sweep();
        _clock.Advance(TimeSpan.FromMinutes(29));
        Assert.True(room.TryRebindHost("host-2", room.HostToken));
        _sweeper.Sweep();
        room.MarkDisconnected("host-2");
        _sweeper.Sweep();
        _clock.Advance(TimeSpan.FromMinutes(29));
        Assert.Equal(0, _sweeper.Sweep());
    }

    [Fact]
    public async Task Server_RemovesOldRoom_WhenHostOpensANewOneOnTheSameConnection()
    {
        await using var factory = new FakeClockWebAppFactory();
        var server = factory.Server;
        await using var host = new HubConnectionBuilder()
            .WithUrl(new Uri(server.BaseAddress, "/hubs/game"), o => o.HttpMessageHandlerFactory = _ => server.CreateHandler())
            .Build();
        await host.StartAsync();
        var codes = new System.Collections.Concurrent.ConcurrentQueue<string>();
        host.On<RoomCreatedMessage>("RoomCreated", m => codes.Enqueue(m.Code));
        await host.InvokeAsync("CreateRoom", SeedData.AusbildungBasicsQuizId, null, null, null, null);
        await host.InvokeAsync("CreateRoom", SeedData.AusbildungBasicsQuizId, null, null, null, null);
        var store = factory.Services.GetRequiredService<GameSessionStore>();
        Assert.Equal(2, store.ActiveSessionCount);

        // The background service sweeps on its own; advance minute by minute until the old room is gone.
        for (var i = 0; i < 100 && store.ActiveSessionCount > 1; i++)
        {
            factory.Clock.Advance(AbandonedRoomCleanupService.Interval);
            await Task.Delay(20);
        }

        Assert.Equal(1, store.ActiveSessionCount);
        Assert.True(store.TryGet(codes.Last(), out _));
    }
}
