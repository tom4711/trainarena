using TrainArena.Game;
using TrainArena.Game.PowerUps;

namespace TrainArena.Tests;

public class PowerUpScoringTests
{
    private static int TotalInventory(PowerUpStateSnapshot state) =>
        PowerUpCatalog.PlayerIds.Sum(id => state.Inventory[id]);

    private static (GameSession s, QuizQuestion q, DateTimeOffset t0) ActiveRoom(
        PowerUpRoomConfig? config = null,
        int timeLimitSeconds = 20)
    {
        var t0 = DateTimeOffset.UtcNow;
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), config ?? PowerUpRoomConfig.CreateDefault());
        s.TryJoin("Ada", "p1");
        var q = new QuizQuestion
        {
            Text = "Q?",
            Options = ["a", "b", "c", "d"],
            CorrectIndex = 0,
            TimeLimitSeconds = timeLimitSeconds,
        };
        s.SetQuestions([q]);
        Assert.True(s.StartQuestion(q, t0).IsOk);
        return (s, q, t0);
    }

    [Fact]
    public void Double_ThenBoostAll_MultipliesInOrder()
    {
        var (s, _, t0) = ActiveRoom();
        Assert.True(s.TryUsePowerUp("p1", PowerUpId.Double).IsOk);
        Assert.True(s.TryHostArenaEvent("host", PowerUpId.BoostAll).IsOk);

        var (_, _, points) = s.SubmitAnswer("p1", 0, t0);
        Assert.Equal(3000, points);
        Assert.Equal(3000, s.Players[0].Score);
        Assert.False(s.GetPowerUpState("Ada")!.DoubleActive);
    }

    [Fact]
    public void CloseQuestion_ClearsDoubleWhenUnanswered()
    {
        var (s, _, _) = ActiveRoom();
        Assert.True(s.TryUsePowerUp("p1", PowerUpId.Double).IsOk);
        Assert.True(s.GetPowerUpState("Ada")!.DoubleActive);

        s.CloseQuestion();

        Assert.False(s.GetPowerUpState("Ada")!.DoubleActive);
    }

    [Fact]
    public void WrongAnswer_ClearsDoubleWithoutPoints()
    {
        var (s, _, t0) = ActiveRoom();
        Assert.True(s.TryUsePowerUp("p1", PowerUpId.Double).IsOk);

        var (_, _, points) = s.SubmitAnswer("p1", 1, t0.AddSeconds(1));
        Assert.Equal(0, points);
        Assert.Equal(0, s.Players[0].Score);
        Assert.False(s.GetPowerUpState("Ada")!.DoubleActive);
    }

    [Fact]
    public void StreakEvery2_GrantsFromPool()
    {
        var cfg = PowerUpRoomConfig.CreateDefault();
        cfg = cfg with { StreakRewardEvery = 2 };
        cfg = cfg with { StreakRewardPool = [PowerUpId.Double] };
        var q1 = new QuizQuestion
        {
            Text = "Q?",
            Options = ["a", "b", "c", "d"],
            CorrectIndex = 0,
            TimeLimitSeconds = 20,
        };
        var q2 = new QuizQuestion
        {
            Text = "Q2?",
            Options = ["a", "b", "c", "d"],
            CorrectIndex = 0,
            TimeLimitSeconds = 20,
        };
        var t0 = DateTimeOffset.UtcNow;
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), cfg, random: new Random(0));
        s.TryJoin("Ada", "p1");
        s.SetQuestions([q1, q2]);

        Assert.True(s.StartQuestion(q1, t0).IsOk);
        s.SubmitAnswer("p1", 0, t0.AddSeconds(1));
        var closed1 = s.CloseQuestion();
        Assert.NotNull(closed1);
        Assert.Empty(closed1!.StreakGrants);
        Assert.Equal(1, s.GetPowerUpState("Ada")!.Streak);
        Assert.Equal(GamePhase.Leaderboard, s.Phase);

        var t1 = t0.AddMinutes(1);
        Assert.True(s.StartQuestion(q2, t1).IsOk);
        var before = TotalInventory(s.GetPowerUpState("Ada")!);
        s.SubmitAnswer("p1", 0, t1.AddSeconds(1));
        var grants2 = s.CloseQuestion()!.StreakGrants;

        Assert.Single(grants2);
        Assert.Equal("Ada", grants2[0].Nickname);
        Assert.Equal(PowerUpId.Double, grants2[0].PowerUpId);
        Assert.Equal(before + 1, TotalInventory(s.GetPowerUpState("Ada")!));
        Assert.Equal(2, s.GetPowerUpState("Ada")!.Streak);
    }

    [Fact]
    public void HostTimePlus_ExtendsEnds()
    {
        var (s, _, _) = ActiveRoom();
        var before = s.QuestionEndsAtUtc!.Value;
        var (ok1, err1, newEnds) = s.TryHostArenaEvent("host", PowerUpId.TimePlus);
        Assert.True(ok1, err1?.ToString());
        Assert.Equal(before.AddSeconds(5), newEnds);
        Assert.Equal(before.AddSeconds(5), s.QuestionEndsAtUtc);

        var (ok2, err2, _) = s.TryHostArenaEvent("host", PowerUpId.TimePlus);
        Assert.False(ok2);
        Assert.NotNull(err2);
    }

    [Fact]
    public void HostBoostAll_RejectedWhenDisabled()
    {
        var cfg = PowerUpRoomConfig.CreateDefault();
        cfg = cfg with { HostEventsEnabled = false };
        var (s, _, _) = ActiveRoom(cfg);
        var (ok, err, _) = s.TryHostArenaEvent("host", PowerUpId.BoostAll);
        Assert.False(ok);
        Assert.NotNull(err);
    }
}
