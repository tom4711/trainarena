using TrainArena.Application;
using TrainArena.Contracts;
using TrainArena.Game;
using TrainArena.Game.PowerUps;

namespace TrainArena.Tests;

/// <summary>Domain → message mapping without a test server (#104).</summary>
public class GameMessageMapperTests
{
    private static readonly DateTimeOffset Start = new(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);

    private static readonly QuizQuestion Choice = new() { Text = "Q?", Options = ["a", "b"], CorrectIndex = 1, TimeLimitSeconds = 20, Explanation = "weil" };
    private static readonly QuizQuestion Typed = new() { Text = "Ausgabe?", Options = ["42", "zweiundvierzig"], CorrectIndex = 0, Kind = QuestionKind.Text, TimeLimitSeconds = 20 };

    private static GameSession Room(GameMode mode, params QuizQuestion[] questions)
    {
        var session = new GameSession("ABC123", "host", Guid.NewGuid(), mode: mode);
        session.TryJoin("Ada", "p1");
        session.TryJoin("Bob", "p2");
        session.SetQuestions(questions);
        return session;
    }

    [Fact]
    public void QuestionStarted_CarriesPositionAndTimes()
    {
        var session = Room(GameMode.Classic, Choice, Typed);
        session.StartQuestion(session.PeekNextQuestion()!, Start);

        var message = GameMessageMapper.ToQuestionStarted(session.GetActiveQuestion()!);

        Assert.Equal((0, 2, "Q?"), (message.Index, message.TotalQuestions, message.Text));
        Assert.Equal(["a", "b"], message.Options);
        Assert.Equal((Start, Start.AddSeconds(20)), (message.StartedAtUtc, message.EndsAtUtc));
    }

    [Fact]
    public void QuestionStarted_NeverContainsTheAcceptedAnswersOfATypedQuestion()
    {
        var session = Room(GameMode.Race, Typed);
        Assert.True(session.StartRace(Start).ok);

        Assert.Empty(GameMessageMapper.ToQuestionStarted(session.GetRaceState("Ada")!).Options);
    }

    [Fact]
    public void RaceAnswer_RevealsTheQuestion_AndLeadsToTheNextOne()
    {
        var session = Room(GameMode.Race, Choice, Choice);
        session.StartRace(Start);

        var first = session.SubmitRaceAnswer("Ada", 1, Start.AddSeconds(1));
        var ended = GameMessageMapper.ToQuestionEnded(first);
        Assert.Equal((1, 0, 2, "weil"), (ended.CorrectIndex, ended.Index, ended.TotalQuestions, ended.Explanation));
        Assert.Equal(1, GameMessageMapper.ToNextQuestionStarted(first)!.Index);

        var last = session.SubmitRaceAnswer("Ada", 1, Start.AddSeconds(2));
        Assert.Null(GameMessageMapper.ToNextQuestionStarted(last));
        Assert.Equal(1, GameMessageMapper.ToLastQuestionEnded(session.GetRaceState("Ada")!)!.Index);
    }

    [Fact]
    public void HostResults_SortByScore_AndMarkMissingAnswers()
    {
        var session = Room(GameMode.Classic, Choice);
        session.StartQuestion(session.PeekNextQuestion()!, Start);
        session.SubmitAnswer("p2", 1, Start.AddSeconds(1));
        Assert.NotNull(session.CloseQuestion());

        var players = GameMessageMapper.ToHostResults(session).Players;

        Assert.Equal(["Bob", "Ada"], players.Select(p => p.Nickname));
        Assert.Equal(new bool?[] { true }, players[0].Answers);
        Assert.NotEqual(true, players[1].Answers[0]);
    }

    [Theory]
    [InlineData(GameMode.Classic)]
    [InlineData(GameMode.Exam)]
    public void Finished_HasIhkResults_OnlyInExamMode(GameMode mode)
    {
        var message = GameMessageMapper.ToFinished(Room(mode, Choice));

        Assert.Equal(mode == GameMode.Exam, message.ExamMode);
        Assert.Equal(mode == GameMode.Exam, message.IhkResults is not null);
    }

    [Fact]
    public void Inventory_UsesWireNames()
    {
        var state = Room(GameMode.Classic, Choice).GetPowerUpState("Ada")!;

        Assert.Contains(PowerUpIdParser.ToWire(PowerUpId.FiftyFifty), GameMessageMapper.ToInventoryUpdate(state).Counts.Keys);
    }
}
