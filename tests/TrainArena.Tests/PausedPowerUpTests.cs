using TrainArena.Game;
using TrainArena.Game.PowerUps;

namespace TrainArena.Tests;

/// <summary>Power-ups and host arena events are locked while the question is paused (#108).</summary>
public class PausedPowerUpTests
{
    [Fact]
    public void Paused_RejectsPowerUpsAndHostEvents_UntilResumed()
    {
        var t0 = DateTimeOffset.UtcNow;
        var s = new GameSession("ABC123", "host", Guid.NewGuid());
        s.TryJoin("Ada", "ada");
        s.TryJoin("Bob", "bob");
        var q = new QuizQuestion { Text = "Q?", Options = ["a", "b", "c", "d"], CorrectIndex = 0, TimeLimitSeconds = 20 };
        s.SetQuestions([q]);
        Assert.True(s.StartQuestion(q, t0).ok);
        Assert.True(s.TryPauseQuestion("host", t0.AddSeconds(1)).ok);

        Assert.Equal(GameError.QuestionPaused, s.TryUsePowerUp("ada", PowerUpId.Disrupt, "Bob").error);
        Assert.Equal(GameError.QuestionPaused, s.TryUsePowerUp("ada", PowerUpId.Double).error);
        Assert.Equal(GameError.QuestionPaused, s.TryHostArenaEvent("host", PowerUpId.TimePlus).error);
        Assert.Equal(1, s.GetPowerUpState("Ada")!.Inventory[PowerUpId.Disrupt]);

        Assert.True(s.TryResumeQuestion("host", t0.AddSeconds(30)).ok);
        Assert.True(s.TryUsePowerUp("ada", PowerUpId.Disrupt, "Bob").ok);
        Assert.True(s.TryHostArenaEvent("host", PowerUpId.TimePlus).ok);
    }
}
