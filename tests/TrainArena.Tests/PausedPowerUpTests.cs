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
        Assert.True(s.StartQuestion(q, t0).IsOk);
        Assert.True(s.TryPauseQuestion("host", t0.AddSeconds(1)).IsOk);

        Assert.Equal(GameError.QuestionPaused, s.TryUsePowerUp("ada", PowerUpId.Disrupt, "Bob").Error);
        Assert.Equal(GameError.QuestionPaused, s.TryUsePowerUp("ada", PowerUpId.Double).Error);
        Assert.Equal(GameError.QuestionPaused, s.TryHostArenaEvent("host", PowerUpId.TimePlus).Error);
        Assert.Equal(1, s.GetPowerUpState("Ada")!.Inventory[PowerUpId.Disrupt]);

        Assert.True(s.TryResumeQuestion("host", t0.AddSeconds(30)).IsOk);
        Assert.True(s.TryUsePowerUp("ada", PowerUpId.Disrupt, "Bob").IsOk);
        Assert.True(s.TryHostArenaEvent("host", PowerUpId.TimePlus).IsOk);
    }
}
