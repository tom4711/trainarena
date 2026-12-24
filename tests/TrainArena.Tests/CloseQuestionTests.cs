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
        Assert.True(s.StartQuestion(q, t0).IsOk);
        Assert.True(s.SubmitAnswer("p1", 2, t0.AddSeconds(1)).IsOk);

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
        Assert.True(s.StartQuestion(q, DateTimeOffset.UtcNow).IsOk);

        Assert.NotNull(s.CloseQuestion());
        Assert.Null(s.CloseQuestion());
        Assert.Single(s.Review);
    }

    [Fact]
    public void CloseQuestion_InExamMode_HidesExplanation()
    {
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), mode: GameMode.Exam);
        s.TryJoin("Ada", "p1");
        var q = new QuizQuestion { Text = "Q?", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20, Explanation = "Geheim" };
        s.SetQuestions([q]);
        Assert.True(s.StartQuestion(q, DateTimeOffset.UtcNow).IsOk);

        Assert.Null(s.CloseQuestion()!.Explanation);
    }

    [Fact]
    public void CloseQuestion_WithoutActiveQuestion_ReturnsNull()
    {
        var s = new GameSession("ABC123", "host", Guid.NewGuid());
        Assert.Null(s.CloseQuestion());
    }

    private static (GameSession s, QuizQuestion q, DateTimeOffset t0) ActiveRoom(params string[] players)
    {
        var t0 = DateTimeOffset.UtcNow;
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), PowerUpRoomConfig.CreateDefault());
        foreach (var p in players)
        {
            s.TryJoin(p, "c-" + p);
        }

        var q = new QuizQuestion { Text = "Q?", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20 };
        var q2 = new QuizQuestion { Text = "Q2?", Options = ["a", "b"], CorrectIndex = 1, TimeLimitSeconds = 20 };
        s.SetQuestions([q, q2]);
        Assert.True(s.StartQuestion(q, t0).IsOk);
        return (s, q, t0);
    }

    [Fact]
    public void CloseQuestionIfDue_BeforeDeadlineWithOpenAnswers_DoesNothing()
    {
        var (s, _, t0) = ActiveRoom("Ada", "Bob");
        Assert.True(s.SubmitAnswer("c-Ada", 0, t0.AddSeconds(1)).IsOk);

        Assert.Null(s.CloseQuestionIfDue(t0.AddSeconds(2)));
        Assert.Equal(GamePhase.QuestionActive, s.Phase);
    }

    [Fact]
    public void CloseQuestionIfDue_WhenAllAnswered_Closes()
    {
        var (s, _, t0) = ActiveRoom("Ada", "Bob");
        Assert.True(s.SubmitAnswer("c-Ada", 0, t0.AddSeconds(1)).IsOk);
        Assert.True(s.SubmitAnswer("c-Bob", 1, t0.AddSeconds(2)).IsOk);

        Assert.NotNull(s.CloseQuestionIfDue(t0.AddSeconds(2)));
        Assert.Equal(GamePhase.Leaderboard, s.Phase);
    }

    [Fact]
    public void CloseQuestionIfDue_AtDeadline_Closes()
    {
        var (s, _, t0) = ActiveRoom("Ada");
        Assert.NotNull(s.CloseQuestionIfDue(t0.AddSeconds(20)));
    }

    [Fact]
    public void CloseQuestionIfDue_AfterTimePlus_WaitsForNewDeadline()
    {
        var (s, _, t0) = ActiveRoom("Ada");
        Assert.True(s.TryHostArenaEvent("host", PowerUpId.TimePlus).IsOk);

        Assert.Null(s.CloseQuestionIfDue(t0.AddSeconds(20)));
        Assert.NotNull(s.CloseQuestionIfDue(t0.AddSeconds(25)));
    }

    [Fact]
    public void CloseQuestionIfDue_StaleDeadlineOfPreviousQuestion_DoesNotCloseNewQuestion()
    {
        var (s, q, t0) = ActiveRoom("Ada");
        var oldDeadline = s.GetActiveQuestion()!.EndsAtUtc;
        Assert.NotNull(s.CloseQuestion());

        // Next question starts right after the old one closed early.
        var t1 = t0.AddSeconds(5);
        Assert.True(s.StartQuestion(s.PeekNextQuestion()!, t1).IsOk);

        // A leftover timer of question 1 fires at its old deadline: question 2 is not due yet.
        Assert.Null(s.CloseQuestionIfDue(oldDeadline));
        Assert.Equal(GamePhase.QuestionActive, s.Phase);
        Assert.Equal(1, s.GetActiveQuestion()!.Index);
    }

    [Fact]
    public void GetActiveQuestion_ReturnsConsistentSnapshot_OrNull()
    {
        var (s, q, t0) = ActiveRoom("Ada");
        var active = s.GetActiveQuestion();
        Assert.NotNull(active);
        Assert.Equal(0, active!.Index);
        Assert.Equal(2, active.Count);
        Assert.Same(q, active.Question);
        Assert.Equal(t0, active.StartedAtUtc);
        Assert.Equal(t0.AddSeconds(20), active.EndsAtUtc);

        s.CloseQuestion();
        Assert.Null(s.GetActiveQuestion());
        Assert.Equal(new RoundProgress(0, 2, true), s.GetRoundProgress());
    }
}
