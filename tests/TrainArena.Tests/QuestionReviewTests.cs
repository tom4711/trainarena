using TrainArena.Game;
using TrainArena.Game.PowerUps;

namespace TrainArena.Tests;

public class QuestionReviewTests
{
    private static (GameSession s, QuizQuestion q0, QuizQuestion q1) TwoQuestionRoom()
    {
        var s = new GameSession("ABC123", "host", Guid.NewGuid());
        s.TryJoin("Ada", "p1");
        s.TryJoin("Bob", "p2");
        var q0 = new QuizQuestion { Text = "Q0?", Options = ["a", "b", "c"], CorrectIndex = 0, TimeLimitSeconds = 20 };
        var q1 = new QuizQuestion { Text = "Q1?", Options = ["Wahr", "Falsch"], CorrectIndex = 1, TimeLimitSeconds = 20 };
        s.SetQuestions([q0, q1]);
        return (s, q0, q1);
    }

    [Fact]
    public void Reveal_AppendsReviewStat_WithCountsAndCorrect()
    {
        var (s, q0, _) = TwoQuestionRoom();
        Assert.True(s.StartQuestion(q0, DateTimeOffset.UtcNow).IsOk);
        s.SubmitAnswer("p1", 0, DateTimeOffset.UtcNow); // correct
        s.SubmitAnswer("p2", 2, DateTimeOffset.UtcNow); // wrong
        Assert.NotNull(s.CloseQuestion());

        Assert.Single(s.Review);
        var r = s.Review[0];
        Assert.Equal(0, r.QuestionIndex);
        Assert.Equal("Q0?", r.Text);
        Assert.Equal(["a", "b", "c"], r.Options);
        Assert.Equal(0, r.CorrectIndex);
        Assert.Equal([1, 0, 1], r.Counts);
        Assert.Equal(2, r.AnsweredCount);
        Assert.Equal(2, r.PlayerCount);
        Assert.Equal(1, r.CorrectCount);
    }

    [Fact]
    public void Reveal_ZeroAnswers_StillListed()
    {
        var (s, q0, _) = TwoQuestionRoom();
        Assert.True(s.StartQuestion(q0, DateTimeOffset.UtcNow).IsOk);
        Assert.NotNull(s.CloseQuestion());

        Assert.Single(s.Review);
        Assert.Equal([0, 0, 0], s.Review[0].Counts);
        Assert.Equal(0, s.Review[0].AnsweredCount);
        Assert.Equal(2, s.Review[0].PlayerCount);
        Assert.Equal(0, s.Review[0].CorrectCount);
    }

    [Fact]
    public void Reveal_AnsweredThenDisconnected_PlayerCountNotBelowAnswered()
    {
        var (s, q0, _) = TwoQuestionRoom();
        Assert.True(s.StartQuestion(q0, DateTimeOffset.UtcNow).IsOk);
        s.SubmitAnswer("p1", 0, DateTimeOffset.UtcNow);
        s.SubmitAnswer("p2", 1, DateTimeOffset.UtcNow);
        s.MarkDisconnected("p2");
        Assert.NotNull(s.CloseQuestion());

        Assert.Equal(2, s.Review[0].AnsweredCount);
        Assert.Equal(2, s.Review[0].PlayerCount);
    }

    [Fact]
    public void SetQuestions_IsRejected_OnceTheGameRuns()
    {
        var (s, q0, _) = TwoQuestionRoom();
        Assert.True(s.StartQuestion(q0, DateTimeOffset.UtcNow).IsOk);

        Assert.Throws<InvalidOperationException>(() => s.SetQuestions([q0]));

        Assert.Equal(2, s.QuestionCount);
        Assert.Equal(0, s.QuestionIndex);
    }

    [Fact]
    public void Reveal_DisruptedCorrectPick_CountsAsCorrect()
    {
        var cfg = PowerUpRoomConfig.CreateDefault();
        cfg = cfg.WithStarter(PowerUpId.Disrupt, 1);
        cfg = cfg.WithStarter(PowerUpId.Shield, 0);
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), cfg);
        s.TryJoin("Ada", "p1");
        s.TryJoin("Bob", "p2");
        var q = new QuizQuestion { Text = "Q?", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20 };
        s.SetQuestions([q]);
        Assert.True(s.StartQuestion(q, DateTimeOffset.UtcNow).IsOk);
        Assert.True(s.TryUsePowerUp("p1", PowerUpId.Disrupt, "Bob").IsOk);
        s.SubmitAnswer("p2", 0, DateTimeOffset.UtcNow); // correct option, disrupted
        s.SubmitAnswer("p1", 1, DateTimeOffset.UtcNow);
        Assert.NotNull(s.CloseQuestion());

        Assert.Equal(1, s.Review[0].CorrectCount);
        Assert.Equal([1, 1], s.Review[0].Counts);
    }

    [Fact]
    public void TwoReveals_AppendTwoStats()
    {
        var (s, q0, q1) = TwoQuestionRoom();
        Assert.True(s.StartQuestion(q0, DateTimeOffset.UtcNow).IsOk);
        s.SubmitAnswer("p1", 0, DateTimeOffset.UtcNow);
        Assert.NotNull(s.CloseQuestion());
        Assert.True(s.StartQuestion(q1, DateTimeOffset.UtcNow.AddMinutes(1)).IsOk);
        s.SubmitAnswer("p1", 1, DateTimeOffset.UtcNow.AddMinutes(1));
        Assert.NotNull(s.CloseQuestion());

        Assert.Equal(2, s.Review.Count);
        Assert.Equal(1, s.Review[1].QuestionIndex);
        Assert.Equal(2, s.Review[1].Options.Length);
    }
}
