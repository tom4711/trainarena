using TrainArena.Game;
using TrainArena.Game.PowerUps;

namespace TrainArena.Tests;

public class PowerUpUseTests
{
    private static (GameSession s, QuizQuestion q) ActiveRoom(PowerUpRoomConfig? config = null)
    {
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), config ?? PowerUpRoomConfig.CreateDefault());
        s.TryJoin("Ada", "p1");
        var q = new QuizQuestion { Text = "Q?", Options = ["a", "b", "c", "d"], CorrectIndex = 0, TimeLimitSeconds = 20 };
        s.SetQuestions([q]);
        Assert.True(s.StartQuestion(q, DateTimeOffset.UtcNow).IsOk);
        return (s, q);
    }

    [Fact]
    public void FiftyFifty_MasksTwoWrongOptions()
    {
        var (s, _) = ActiveRoom();
        var (ok, err, result) = s.TryUsePowerUp("p1", PowerUpId.FiftyFifty);
        Assert.True(ok, err?.ToString());
        Assert.NotNull(result!.MaskedWrongIndexes);
        Assert.Equal(2, result.MaskedWrongIndexes!.Length);
        Assert.DoesNotContain(0, result.MaskedWrongIndexes);
        Assert.Equal(PowerUpId.FiftyFifty, result.Id);
        Assert.Equal(0, s.GetPowerUpState("Ada")!.Inventory[PowerUpId.FiftyFifty]);
    }

    [Fact]
    public void Use_RejectsWhenAlreadyAnswered()
    {
        var (s, _) = ActiveRoom();
        s.SubmitAnswer("p1", 0, DateTimeOffset.UtcNow);
        var (ok, err, _) = s.TryUsePowerUp("p1", PowerUpId.Double);
        Assert.False(ok);
        Assert.Equal(GameError.AlreadyAnswered, err);
    }

    [Fact]
    public void Use_RejectsSecondSelfEffect()
    {
        var (s, _) = ActiveRoom();
        Assert.True(s.TryUsePowerUp("p1", PowerUpId.Double).IsOk);
        var (ok, _, _) = s.TryUsePowerUp("p1", PowerUpId.FiftyFifty);
        Assert.False(ok);
    }

    [Fact]
    public void Shield_AllowedAlongsideSelfEffect()
    {
        var (s, _) = ActiveRoom();
        Assert.True(s.TryUsePowerUp("p1", PowerUpId.Double).IsOk);
        var (ok, err, _) = s.TryUsePowerUp("p1", PowerUpId.Shield);
        Assert.True(ok, err?.ToString());
        Assert.True(s.GetPowerUpState("Ada")!.HasShield);
    }

    [Fact]
    public void ExtraTime_ExtendsEndsAtOnce()
    {
        var cfg = PowerUpRoomConfig.CreateDefault();
        cfg = cfg.WithStarter(PowerUpId.ExtraTime, 1);
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), cfg);
        s.TryJoin("Ada", "p1");
        s.TryJoin("Bob", "p2");
        var q = new QuizQuestion { Text = "Q?", Options = ["a", "b", "c", "d"], CorrectIndex = 0, TimeLimitSeconds = 20 };
        s.SetQuestions([q]);
        Assert.True(s.StartQuestion(q, DateTimeOffset.UtcNow).IsOk);
        var before = s.QuestionEndsAtUtc!.Value;
        Assert.True(s.TryUsePowerUp("p1", PowerUpId.ExtraTime).IsOk);
        Assert.Equal(before.AddSeconds(5), s.QuestionEndsAtUtc);
        var afterFirst = s.QuestionEndsAtUtc!.Value;
        // The room clock moves once per question; the second player keeps the power-up (#108).
        var second = s.TryUsePowerUp("p2", PowerUpId.ExtraTime);
        Assert.False(second.IsOk);
        Assert.Equal(GameError.ExtraTimeAlreadyUsed, second.Error);
        Assert.Equal(afterFirst, s.QuestionEndsAtUtc);
        Assert.Equal(0, s.GetPowerUpState("Ada")!.Inventory[PowerUpId.ExtraTime]);
        Assert.Equal(1, s.GetPowerUpState("Bob")!.Inventory[PowerUpId.ExtraTime]);
        Assert.True(s.TryUsePowerUp("p2", PowerUpId.Double).IsOk); // no self-effect was spent
    }

    [Fact]
    public void FiftyFifty_OnThreeOptions_MasksOneWrong()
    {
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), PowerUpRoomConfig.CreateDefault());
        s.TryJoin("Ada", "p1");
        var q = new QuizQuestion { Text = "Q?", Options = ["a", "b", "c"], CorrectIndex = 0, TimeLimitSeconds = 20 };
        s.SetQuestions([q]);
        Assert.True(s.StartQuestion(q, DateTimeOffset.UtcNow).IsOk);
        var (ok, err, result) = s.TryUsePowerUp("p1", PowerUpId.FiftyFifty);
        Assert.True(ok, err?.ToString());
        Assert.NotNull(result!.MaskedWrongIndexes);
        Assert.Single(result.MaskedWrongIndexes!);
        Assert.DoesNotContain(0, result.MaskedWrongIndexes);
    }

    [Fact]
    public void FiftyFifty_OnTwoOptions_Rejected()
    {
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), PowerUpRoomConfig.CreateDefault());
        s.TryJoin("Ada", "p1");
        var q = new QuizQuestion { Text = "Q?", Options = ["Wahr", "Falsch"], CorrectIndex = 0, TimeLimitSeconds = 20 };
        s.SetQuestions([q]);
        Assert.True(s.StartQuestion(q, DateTimeOffset.UtcNow).IsOk);
        var (ok, err, _) = s.TryUsePowerUp("p1", PowerUpId.FiftyFifty);
        Assert.False(ok);
        Assert.Equal(GameError.FiftyFiftyNeedsOptions, err);
        Assert.Equal(1, s.GetPowerUpState("Ada")!.Inventory[PowerUpId.FiftyFifty]);
    }

    [Fact]
    public void StartQuestion_ClearsPerQuestionFlags_KeepsShield()
    {
        var (s, q) = ActiveRoom();
        Assert.True(s.TryUsePowerUp("p1", PowerUpId.Shield).IsOk);
        Assert.True(s.TryUsePowerUp("p1", PowerUpId.FiftyFifty).IsOk);
        s.CloseQuestion();
        Assert.True(s.StartQuestion(q, DateTimeOffset.UtcNow.AddMinutes(1)).IsOk);
        var state = s.GetPowerUpState("Ada")!;
        Assert.Null(state.MaskedWrongIndexes);
        Assert.False(state.DoubleActive);
        Assert.False(state.UsedExtraTimeThisQuestion);
        Assert.True(state.HasShield);
    }
}
