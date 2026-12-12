using TrainArena.Game;
using TrainArena.Game.PowerUps;

namespace TrainArena.Tests;

public class MultiSelectGameTests
{
    private static QuizQuestion MultiQ(int[]? correct = null, int options = 4, int points = 0) => new()
    {
        Text = "Welche sind Werttypen?",
        Options = Enumerable.Range(0, options).Select(i => $"opt{i}").ToArray(),
        CorrectIndex = (correct ?? [0, 2])[0],
        Kind = QuestionKind.MultiSelect,
        CorrectIndexes = correct ?? [0, 2],
        TimeLimitSeconds = 20,
        Points = points,
    };

    private static GameSession Room(QuizQuestion q, GameMode mode = GameMode.Classic, PowerUpRoomConfig? cfg = null)
    {
        var s = new GameSession("MULTI1", "host", Guid.NewGuid(), cfg, mode: mode);
        s.TryJoin("Ada", "p1");
        s.TryJoin("Bob", "p2");
        s.SetQuestions([q]);
        return s;
    }

    [Fact]
    public void Multi_round_scores_only_exact_set()
    {
        var q = MultiQ();
        var s = Room(q);
        var now = DateTimeOffset.UtcNow;
        Assert.True(s.StartQuestion(q, now).ok);

        var ada = s.SubmitAnswer("p1", new PlayerAnswer([2, 0]), now);
        var bob = s.SubmitAnswer("p2", new PlayerAnswer([0]), now);

        Assert.True(ada.ok);
        Assert.True(ada.points > 0);
        Assert.True(bob.ok);
        Assert.Equal(0, bob.points);

        var closed = s.CloseQuestion()!;
        Assert.Equal([0, 2], closed.CorrectIndexes);
        Assert.Equal(QuestionKind.MultiSelect, closed.Kind);
    }

    [Fact]
    public void Multi_round_rejects_empty_selection_and_allows_retry()
    {
        var q = MultiQ();
        var s = Room(q);
        var now = DateTimeOffset.UtcNow;
        s.StartQuestion(q, now);

        var empty = s.SubmitAnswer("p1", new PlayerAnswer([]), now);
        Assert.False(empty.ok);
        Assert.Equal(GameError.InvalidOption, empty.error);
        Assert.True(s.SubmitAnswer("p1", new PlayerAnswer([0, 2]), now).ok);
    }

    [Fact]
    public void Legacy_int_submit_on_multi_is_single_choice()
    {
        var q = MultiQ(correct: [1]);
        var s = Room(q);
        var now = DateTimeOffset.UtcNow;
        s.StartQuestion(q, now);
        var (ok, _, points) = s.SubmitAnswer("p1", 1, now);
        Assert.True(ok);
        Assert.True(points > 0);
    }

    [Fact]
    public void Multi_race_answer_advances_and_scores()
    {
        var q = MultiQ();
        var s = Room(q, GameMode.Race);
        var now = DateTimeOffset.UtcNow;
        Assert.True(s.StartRace(now).ok);

        var result = s.SubmitRaceAnswer("Ada", new PlayerAnswer([0, 2]), now);
        Assert.True(result.Ok);
        Assert.True(result.Correct);
        Assert.True(result.PointsAwarded > 0);
        Assert.Equal([0, 2], result.CorrectIndexes);
        Assert.True(result.PlayerFinished);

        var wrong = s.SubmitRaceAnswer("Bob", new PlayerAnswer([0, 1, 2]), now);
        Assert.True(wrong.Ok);
        Assert.False(wrong.Correct);
        Assert.True(wrong.RaceFinished);

        var review = Assert.Single(s.Review);
        Assert.Equal([2, 1, 2, 0], review.Counts);
        Assert.Equal(1, review.CorrectCount);
        Assert.Equal(2, review.AnsweredCount);
        Assert.Equal([0, 2], review.CorrectIndexes);
    }

    [Fact]
    public void Review_counts_each_selected_option()
    {
        var q = MultiQ();
        var s = Room(q);
        var now = DateTimeOffset.UtcNow;
        s.StartQuestion(q, now);
        s.SubmitAnswer("p1", new PlayerAnswer([0, 2]), now);
        s.SubmitAnswer("p2", new PlayerAnswer([0, 3]), now);
        s.CloseQuestion();

        var review = Assert.Single(s.Review);
        Assert.Equal([2, 0, 1, 1], review.Counts);
        Assert.Equal(1, review.CorrectCount);
        Assert.Equal(2, review.AnsweredCount);
        Assert.Equal(QuestionKind.MultiSelect, review.Kind);
    }

    [Fact]
    public void FiftyFifty_never_masks_a_correct_option_in_multi()
    {
        var cfg = PowerUpRoomConfig.CreateDefault();
        var q = MultiQ(correct: [0, 2, 4], options: 6);
        var s = Room(q, cfg: cfg);
        s.StartQuestion(q, DateTimeOffset.UtcNow);

        var (ok, err, result) = s.TryUsePowerUp("p1", PowerUpId.FiftyFifty);
        Assert.True(ok, err?.ToString());
        Assert.Equal(2, result!.MaskedWrongIndexes!.Length);
        Assert.All(result.MaskedWrongIndexes, i => Assert.DoesNotContain(i, q.CorrectIndexes));
    }

    [Fact]
    public void FiftyFifty_multi_keeps_one_wrong_option_visible()
    {
        var q = MultiQ(correct: [0, 2], options: 4);
        var s = Room(q, cfg: PowerUpRoomConfig.CreateDefault());
        s.StartQuestion(q, DateTimeOffset.UtcNow);

        var (ok, err, result) = s.TryUsePowerUp("p1", PowerUpId.FiftyFifty);
        Assert.True(ok, err?.ToString());
        var masked = Assert.Single(result!.MaskedWrongIndexes!);
        Assert.Contains(masked, new[] { 1, 3 });
    }

    [Fact]
    public void FiftyFifty_multi_needs_two_wrong_options()
    {
        var cfg = PowerUpRoomConfig.CreateDefault();
        var q = MultiQ(correct: [0, 1, 2], options: 4);
        var s = Room(q, cfg: cfg);
        s.StartQuestion(q, DateTimeOffset.UtcNow);

        var (ok, err, _) = s.TryUsePowerUp("p1", PowerUpId.FiftyFifty);
        Assert.False(ok);
        Assert.Equal(GameError.FiftyFiftyNeedsOptions, err);
    }

    [Fact]
    public void Exam_mode_multi_awards_ihk_points_only_when_exact()
    {
        var q = MultiQ(points: 1);
        var s = Room(q, GameMode.Exam);
        var now = DateTimeOffset.UtcNow;
        s.StartQuestion(q, now);
        Assert.Equal(100, s.SubmitAnswer("p1", new PlayerAnswer([0, 2]), now).points);
        Assert.Equal(0, s.SubmitAnswer("p2", new PlayerAnswer([0]), now).points);
    }

    [Fact]
    public void StartQuestion_rejects_multi_without_correct_options()
    {
        var q = MultiQ(correct: [7]);
        var s = Room(q);
        var (ok, error) = s.StartQuestion(q, DateTimeOffset.UtcNow);
        Assert.False(ok);
        Assert.Equal(GameError.InvalidCorrectIndex, error);
    }
}
