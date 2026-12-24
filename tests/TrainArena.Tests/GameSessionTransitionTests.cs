using TrainArena.Game;

namespace TrainArena.Tests;

public class GameSessionTransitionTests
{
    private static readonly Guid QuizId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static QuizQuestion Q(string text = "Q?", int correct = 0, int seconds = 20) => new()
    {
        Text = text,
        Options = ["A", "B", "C", "D"],
        CorrectIndex = correct,
        TimeLimitSeconds = seconds
    };

    private static GameSession ReadyLobby(params string[] players)
    {
        var session = new GameSessionStore(new RoomCodeGenerator()).Create("host", QuizId);
        session.SetQuestions([Q("One"), Q("Two")]);
        foreach (var (name, i) in players.Select((n, i) => (n, i)))
        {
            Assert.True(session.TryJoin(name, $"p{i}").IsOk);
        }

        return session;
    }

    [Fact]
    public void SubmitAnswer_InLobby_Rejected()
    {
        var session = ReadyLobby("Azubi1");
        var (ok, error, _) = session.SubmitAnswer("p0", 0, DateTimeOffset.UtcNow);
        Assert.False(ok);
        Assert.Equal(GameError.NoActiveQuestion, error);
        Assert.Equal(GamePhase.Lobby, session.Phase);
    }

    [Fact]
    public void StartQuestion_DuringQuestionActive_Rejected()
    {
        var session = ReadyLobby("Azubi1");
        var now = DateTimeOffset.UtcNow;
        Assert.True(session.StartQuestion(Q(), now).IsOk);

        var (ok, error) = session.StartQuestion(Q("Two"), now);
        Assert.False(ok);
        Assert.Equal(GameError.CannotStartQuestion, error);
        Assert.Equal(GamePhase.QuestionActive, session.Phase);
    }

    [Fact]
    public void FullFlow_Reveal_Board_HostNext_AdvancesThenFinishes()
    {
        var session = ReadyLobby("Azubi1");
        session.SetQuestions([Q("One", seconds: 30), Q("Two", seconds: 30)]);
        var t0 = DateTimeOffset.UtcNow;

        Assert.True(session.StartQuestion(session.PeekNextQuestion()!, t0).IsOk);
        Assert.Equal(0, session.QuestionIndex);
        Assert.True(session.SubmitAnswer("p0", 0, t0.AddSeconds(1)).IsOk);
        Assert.NotNull(session.CloseQuestionIfDue(t0.AddSeconds(1)));
        Assert.Equal(GamePhase.Leaderboard, session.Phase);

        Assert.Equal(GamePhase.Leaderboard, session.Phase);
        Assert.True(session.HasMoreQuestions);

        var t1 = t0.AddSeconds(5);
        Assert.True(session.StartQuestion(session.PeekNextQuestion()!, t1).IsOk);
        Assert.Equal(1, session.QuestionIndex);
        Assert.True(session.SubmitAnswer("p0", 0, t1.AddSeconds(1)).IsOk);
        Assert.NotNull(session.CloseQuestionIfDue(t1.AddSeconds(1)));
        Assert.False(session.HasMoreQuestions);

        Assert.True(session.TryFinish().IsOk);
        Assert.Equal(GamePhase.Finished, session.Phase);
    }

    [Fact]
    public void TryFinish_WhileMoreQuestions_Rejected()
    {
        var session = ReadyLobby("Azubi1");
        var t0 = DateTimeOffset.UtcNow;
        session.StartQuestion(session.PeekNextQuestion()!, t0);
        session.CloseQuestion();

        var (ok, error) = session.TryFinish();
        Assert.False(ok);
        Assert.Equal(GameError.MoreQuestions, error);
    }

    [Fact]
    public void SubmitAnswer_AfterForceEnd_Rejected()
    {
        var session = ReadyLobby("Azubi1");
        var t0 = DateTimeOffset.UtcNow;
        session.StartQuestion(Q(seconds: 60), t0);
        session.CloseQuestion();

        var (ok, error, _) = session.SubmitAnswer("p0", 0, t0.AddSeconds(1));
        Assert.False(ok);
        Assert.Equal(GameError.NoActiveQuestion, error);
    }

    [Fact]
    public void CloseQuestion_SecondCall_ReturnsNull_AndStaysOnLeaderboard()
    {
        var session = ReadyLobby("Azubi1");
        var t0 = DateTimeOffset.UtcNow;
        session.StartQuestion(Q(seconds: 60), t0);

        Assert.NotNull(session.CloseQuestion());
        Assert.Equal(GamePhase.Leaderboard, session.Phase);

        Assert.Null(session.CloseQuestion());
        Assert.Equal(GamePhase.Leaderboard, session.Phase);
    }
}
