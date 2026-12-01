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
        Assert.True(s.StartQuestion(q, t0).ok);
        return (s, q, t0);
    }

    [Fact]
    public void GetPowerUpState_ReturnsCopy_NotLiveState()
    {
        var (s, _, _) = ActiveRoom();
        var before = s.GetPowerUpState("Ada")!;

        Assert.True(s.TryUsePowerUp("p1", PowerUpId.FiftyFifty).ok);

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
