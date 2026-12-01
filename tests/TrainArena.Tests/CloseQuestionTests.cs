using TrainArena.Game;
using TrainArena.Game.PowerUps;

namespace TrainArena.Tests;

/// <summary>The end-of-question transition is one atomic domain operation (#62).</summary>
public class CloseQuestionTests
{
    [Fact]
    public void CloseQuestion_RevealsCapturesReviewAndMovesToLeaderboard()
    {
        var t0 = DateTimeOffset.UtcNow;
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), PowerUpRoomConfig.CreateDefault());
        s.TryJoin("Ada", "p1");
        var q = new QuizQuestion
        {
            Text = "Q?",
            Options = ["a", "b", "c"],
            CorrectIndex = 2,
            TimeLimitSeconds = 20,
            Explanation = "Weil.",
        };
        s.SetQuestions([q]);
        Assert.True(s.StartQuestion(q, t0).ok);
        Assert.True(s.SubmitAnswer("p1", 2, t0.AddSeconds(1)).ok);

        var closed = s.CloseQuestion();

        Assert.NotNull(closed);
        Assert.Equal(2, closed!.CorrectIndex);
        Assert.Equal(0, closed.QuestionIndex);
        Assert.Equal(1, closed.QuestionCount);
        Assert.Equal("Weil.", closed.Explanation);
        Assert.Equal(GamePhase.Leaderboard, s.Phase);
        Assert.Single(s.Review);
        Assert.Equal(1, s.GetPowerUpState("Ada")!.Streak);
    }

    [Fact]
    public void CloseQuestion_SecondCall_ReturnsNull()
    {
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), PowerUpRoomConfig.CreateDefault());
        s.TryJoin("Ada", "p1");
        var q = new QuizQuestion { Text = "Q?", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20 };
        s.SetQuestions([q]);
        Assert.True(s.StartQuestion(q, DateTimeOffset.UtcNow).ok);

        Assert.NotNull(s.CloseQuestion());
        Assert.Null(s.CloseQuestion());
        Assert.Single(s.Review);
    }

    [Fact]
    public void CloseQuestion_InExamMode_HidesExplanation()
    {
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), examMode: true);
        s.TryJoin("Ada", "p1");
        var q = new QuizQuestion { Text = "Q?", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20, Explanation = "Geheim" };
        s.SetQuestions([q]);
        Assert.True(s.StartQuestion(q, DateTimeOffset.UtcNow).ok);

        Assert.Null(s.CloseQuestion()!.Explanation);
    }

    [Fact]
    public void CloseQuestion_WithoutActiveQuestion_ReturnsNull()
    {
        var s = new GameSession("ABC123", "host", Guid.NewGuid());
        Assert.Null(s.CloseQuestion());
    }
}
