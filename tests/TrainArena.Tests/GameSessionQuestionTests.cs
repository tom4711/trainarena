using TrainArena.Game;

namespace TrainArena.Tests;

public class GameSessionQuestionTests
{
    private static QuizQuestion Demo() => new()
    {
        Text = "2+2?",
        Options = ["1", "2", "3", "4"],
        CorrectIndex = 3,
        TimeLimitSeconds = 20
    };

    [Fact]
    public void StartQuestion_AcceptsTwoToSixOptions()
    {
        var s = new GameSession("ABC123", "host", Guid.NewGuid());
        s.TryJoin("Ada", "p1");
        var q = new QuizQuestion { Text = "Q?", Options = ["a", "b"], CorrectIndex = 1, TimeLimitSeconds = 20 };
        s.SetQuestions([q]);
        Assert.True(s.StartQuestion(q, DateTimeOffset.UtcNow).IsOk);
    }

    [Fact]
    public void SubmitAnswer_RejectsIndexPastOptionCount()
    {
        var s = new GameSession("ABC123", "host", Guid.NewGuid());
        s.TryJoin("Ada", "p1");
        var q = new QuizQuestion { Text = "Q?", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20 };
        s.SetQuestions([q]);
        Assert.True(s.StartQuestion(q, DateTimeOffset.UtcNow).IsOk);
        var (ok, err, _) = s.SubmitAnswer("p1", 2, DateTimeOffset.UtcNow);
        Assert.False(ok);
        Assert.Equal(GameError.InvalidOption, err);
    }

    [Fact]
    public void StartQuestion_RequiresPlayer()
    {
        var session = new GameSessionStore(new RoomCodeGenerator()).Create("host", Guid.Parse("11111111-1111-1111-1111-111111111111"));
        var (ok, error) = session.StartQuestion(Demo(), DateTimeOffset.UtcNow);
        Assert.False(ok);
        Assert.Equal(GameError.NeedPlayer, error);
    }

    [Fact]
    public void SubmitAnswer_AwardsPointsForCorrectFastAnswer()
    {
        var store = new GameSessionStore(new RoomCodeGenerator());
        var session = store.Create("host", Guid.Parse("11111111-1111-1111-1111-111111111111"));
        session.TryJoin("Azubi1", "p1");
        var start = DateTimeOffset.UtcNow;
        Assert.True(session.StartQuestion(Demo(), start).IsOk);

        var (ok, error, points) = session.SubmitAnswer("p1", optionIndex: 3, start.AddSeconds(1));

        Assert.True(ok);
        Assert.Null(error);
        Assert.True(points > Scoring.BasePoints);
        Assert.Equal(points, session.Players[0].Score);
    }

    [Fact]
    public void SubmitAnswer_LateAfterEnd_Rejected()
    {
        var store = new GameSessionStore(new RoomCodeGenerator());
        var session = store.Create("host", Guid.Parse("11111111-1111-1111-1111-111111111111"));
        session.TryJoin("Azubi1", "p1");
        var start = DateTimeOffset.UtcNow;
        session.StartQuestion(Demo(), start);

        var (ok, error, _) = session.SubmitAnswer("p1", 3, start.AddSeconds(25));

        Assert.False(ok);
        Assert.Equal(GameError.QuestionEnded, error);
    }

    [Fact]
    public void CloseQuestionIfDue_WhenAllAnswered_MovesToLeaderboard()
    {
        var store = new GameSessionStore(new RoomCodeGenerator());
        var session = store.Create("host", Guid.Parse("11111111-1111-1111-1111-111111111111"));
        session.TryJoin("Azubi1", "p1");
        var start = DateTimeOffset.UtcNow;
        session.StartQuestion(Demo(), start);
        session.SubmitAnswer("p1", 3, start.AddSeconds(1));

        Assert.NotNull(session.CloseQuestionIfDue(start.AddSeconds(1)));
        Assert.Equal(GamePhase.Leaderboard, session.Phase);
    }
}
