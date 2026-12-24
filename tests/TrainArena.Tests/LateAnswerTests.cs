using TrainArena.Game;

namespace TrainArena.Tests;

/// <summary>An answer counts only for the question the player saw (#115).</summary>
public class LateAnswerTests
{
    [Fact]
    public void AnswerToPreviousQuestion_IsRejected_AndCurrentOneStaysOpen()
    {
        var now = DateTimeOffset.UtcNow;
        var s = new GameSession("ABC123", "host", Guid.NewGuid());
        Assert.True(s.TryJoin("Ada", "p1").IsOk);
        QuizQuestion[] questions =
        [
            new() { Text = "1?", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20 },
            new() { Text = "2?", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20 },
        ];
        s.SetQuestions(questions);
        Assert.True(s.StartQuestion(questions[0], now).IsOk);
        Assert.NotNull(s.CloseQuestion());
        Assert.True(s.StartQuestion(questions[1], now.AddSeconds(5)).IsOk);

        var late = s.SubmitAnswer("p1", 0, now.AddSeconds(6), expectedQuestionIndex: 0);
        Assert.Equal(GameError.QuestionAlreadyAdvanced, late.Error);
        Assert.Equal(0, s.FindPlayer("Ada")!.Score);
        Assert.Null(s.CloseQuestionIfDue(now.AddSeconds(6)));

        var current = s.SubmitAnswer("p1", 0, now.AddSeconds(7), expectedQuestionIndex: 1);
        Assert.True(current.IsOk);
        Assert.True(current.Value > 0);
    }
}
