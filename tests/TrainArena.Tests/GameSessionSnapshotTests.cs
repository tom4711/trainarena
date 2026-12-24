using TrainArena.Game;
using TrainArena.Game.PowerUps;

namespace TrainArena.Tests;

/// <summary>State that leaves the session is an immutable copy taken under the lock (#60).</summary>
public class GameSessionSnapshotTests
{
    private static (GameSession s, QuizQuestion q, DateTimeOffset t0) ActiveRoom()
    {
        var t0 = DateTimeOffset.UtcNow;
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), PowerUpRoomConfig.CreateDefault());
        s.TryJoin("Ada", "p1");
        var q = new QuizQuestion { Text = "Q?", Options = ["a", "b", "c", "d"], CorrectIndex = 0, TimeLimitSeconds = 20 };
        s.SetQuestions([q]);
        Assert.True(s.StartQuestion(q, t0).IsOk);
        return (s, q, t0);
    }

    [Fact]
    public void GetPowerUpState_ReturnsCopy_NotLiveState()
    {
        var (s, _, _) = ActiveRoom();
        var before = s.GetPowerUpState("Ada")!;

        Assert.True(s.TryUsePowerUp("p1", PowerUpId.FiftyFifty).IsOk);

        Assert.Equal(1, before.Inventory[PowerUpId.FiftyFifty]);
        Assert.Null(before.MaskedWrongIndexes);
        Assert.Equal(0, s.GetPowerUpState("Ada")!.Inventory[PowerUpId.FiftyFifty]);
    }

    [Fact]
    public void Players_ReturnsCopies_NotLivePlayers()
    {
        var (s, _, t0) = ActiveRoom();
        var before = s.Players[0];

        var (ok, _, points) = s.SubmitAnswer("p1", 0, t0.AddSeconds(1));
        Assert.True(ok);
        s.MarkDisconnected("p1");

        Assert.Equal(0, before.Score);
        Assert.True(before.IsConnected);
        Assert.Equal(points, s.Players[0].Score);
        Assert.False(s.Players[0].IsConnected);
    }

    [Fact]
    public void FindPlayerByConnection_ReturnsSnapshot()
    {
        var (s, _, _) = ActiveRoom();
        var player = s.FindPlayerByConnection("p1");
        Assert.NotNull(player);
        Assert.Equal("Ada", player!.Nickname);
        Assert.Null(s.FindPlayerByConnection("nobody"));
    }
}

/// <summary>Room configuration is immutable; the session never mutates its inputs (#69).</summary>
public class RoomConfigImmutabilityTests
{
    [Fact]
    public void ExamSession_DisablesPowerUps_WithoutMutatingInput()
    {
        var cfg = PowerUpRoomConfig.CreateDefault();
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), cfg, mode: GameMode.Exam);

        Assert.False(s.PowerUpConfig.Enabled);
        Assert.False(s.PowerUpConfig.HostEventsEnabled);
        Assert.True(cfg.Enabled);
        Assert.True(cfg.HostEventsEnabled);
    }

    [Fact]
    public void RaceSession_DisablesAutoAdvance_WithoutMutatingInput()
    {
        var auto = new AutoAdvanceOptions { Enabled = true, DelaySeconds = 3 };
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), autoAdvance: auto, mode: GameMode.Race);

        Assert.False(s.AutoAdvance.Enabled);
        Assert.True(auto.Enabled);
    }

    [Fact]
    public void WithStarter_ReturnsCopy()
    {
        var cfg = PowerUpRoomConfig.CreateDefault();
        var changed = cfg.WithStarter(PowerUpId.ExtraTime, 2);

        Assert.Equal(0, cfg.Starter[PowerUpId.ExtraTime]);
        Assert.Equal(2, changed.Starter[PowerUpId.ExtraTime]);
    }
}
