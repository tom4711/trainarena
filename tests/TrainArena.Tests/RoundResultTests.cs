using TrainArena.Game;
using TrainArena.Game.PowerUps;

namespace TrainArena.Tests;

/// <summary>What the leaderboard says about the question that was just revealed.</summary>
public class RoundResultTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static GameSession RoomWithQuestion(QuestionKind kind = QuestionKind.Single)
    {
        var config = PowerUpRoomConfig.CreateDefault().WithStarter(PowerUpId.Disrupt, 1);
        var session = new GameSession("ABC123", "host", Guid.NewGuid(), config);
        session.TryJoin("Ada", "p1");
        session.TryJoin("Bob", "p2");
        session.TryJoin("Cem", "p3");
        session.TryJoin("Dana", "p4");
        var question = new QuizQuestion
        {
            Text = "Q?",
            Options = ["a", "b", "c", "d"],
            CorrectIndex = 0,
            TimeLimitSeconds = 20,
            Kind = kind,
        };
        session.SetQuestions([question]);
        Assert.True(session.StartQuestion(question, Start).IsOk);
        return session;
    }

    [Fact]
    public void Leaderboard_AfterReveal_HasEveryPlayersOutcome()
    {
        var session = RoomWithQuestion();
        Assert.True(session.TryUsePowerUp("p1", PowerUpId.Disrupt, "Cem").IsOk);
        var points = session.SubmitAnswer("p1", 0, Start.AddSeconds(1)).Value;
        session.SubmitAnswer("p2", 1, Start.AddSeconds(1));
        session.SubmitAnswer("p3", 0, Start.AddSeconds(1));
        session.CloseQuestion();

        var results = session.GetLeaderboard().ToDictionary(e => e.Nickname, e => e.Round);

        Assert.Equal(new RoundResult(AnswerOutcome.Correct, points), results["Ada"]);
        Assert.Equal(new RoundResult(AnswerOutcome.Wrong, 0), results["Bob"]);
        Assert.Equal(new RoundResult(AnswerOutcome.Disrupted, 0), results["Cem"]);
        Assert.Equal(new RoundResult(AnswerOutcome.Missed, 0), results["Dana"]);
    }

    [Fact]
    public void Leaderboard_WhileQuestionIsOpen_KeepsResultsSecret()
    {
        var session = RoomWithQuestion();
        session.SubmitAnswer("p1", 0, Start.AddSeconds(1));

        Assert.All(session.GetLeaderboard(), e => Assert.Null(e.Round));
    }

    [Fact]
    public void Leaderboard_AfterPoll_HasNoOutcome()
    {
        var session = RoomWithQuestion(QuestionKind.Poll);
        session.SubmitAnswer("p1", 0, Start.AddSeconds(1));
        session.CloseQuestion();

        Assert.All(session.GetLeaderboard(), e => Assert.Null(e.Round));
    }
}
