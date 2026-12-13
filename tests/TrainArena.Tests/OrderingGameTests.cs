using TrainArena.Game;
using TrainArena.Game.PowerUps;

namespace TrainArena.Tests;

public class OrderingGameTests
{
    // Stored in the right order; the room shuffles it.
    private static QuizQuestion OrderQ() => new()
    {
        Text = "OSI-Schichten von unten nach oben?",
        Options = ["Bitübertragung", "Sicherung", "Vermittlung", "Transport"],
        CorrectIndex = 0,
        Kind = QuestionKind.Ordering,
        CorrectIndexes = [0, 1, 2, 3],
        TimeLimitSeconds = 20,
    };

    private static QuizQuestion Shuffled(QuizQuestion q, int correctFirst = 2) => new()
    {
        Text = q.Text,
        Options = ["Vermittlung", "Transport", "Bitübertragung", "Sicherung"],
        CorrectIndex = correctFirst,
        Kind = QuestionKind.Ordering,
        CorrectIndexes = [2, 3, 0, 1],
    };

    [Fact]
    public void Ordering_exact_sequence_is_correct()
    {
        var q = Shuffled(OrderQ());
        Assert.Equal((null, true), AnswerGrading.Grade(q, new PlayerAnswer([2, 3, 0, 1])));
    }

    [Fact]
    public void Ordering_wrong_sequence_is_wrong()
    {
        var q = Shuffled(OrderQ());
        Assert.Equal((null, false), AnswerGrading.Grade(q, new PlayerAnswer([3, 2, 0, 1])));
    }

    [Fact]
    public void Ordering_incomplete_or_duplicate_is_invalid()
    {
        var q = Shuffled(OrderQ());
        Assert.Equal(GameError.InvalidOption, AnswerGrading.Grade(q, new PlayerAnswer([2, 3, 0])).Error);
        Assert.Equal(GameError.InvalidOption, AnswerGrading.Grade(q, new PlayerAnswer([2, 3, 0, 0])).Error);
        Assert.Equal(GameError.InvalidOption, AnswerGrading.Grade(q, new PlayerAnswer([2, 3, 0, 1, 1])).Error);
    }

    [Fact]
    public void SetQuestions_shuffles_ordering_never_identity()
    {
        for (var seed = 0; seed < 50; seed++)
        {
            var s = new GameSession("ORDER1", "host", Guid.NewGuid(), random: new Random(seed));
            s.SetQuestions([OrderQ()]);
            var q = s.PeekNextQuestion()!;

            Assert.Equal(QuestionKind.Ordering, q.Kind);
            Assert.NotEqual(OrderQ().Options, q.Options);
            Assert.Equal(OrderQ().Options, q.CorrectIndexes.Select(i => q.Options[i]));
        }
    }

    [Fact]
    public void SetQuestions_keeps_other_kinds_untouched()
    {
        var single = new QuizQuestion { Text = "Q", Options = ["a", "b", "c"], CorrectIndex = 1 };
        var s = new GameSession("ORDER2", "host", Guid.NewGuid(), random: new Random(1));
        s.SetQuestions([single]);
        Assert.Same(single, s.PeekNextQuestion());
    }

    [Fact]
    public void Ordering_round_scores_and_reveals_sequence()
    {
        var s = new GameSession("ORDER3", "host", Guid.NewGuid(), random: new Random(7));
        s.TryJoin("Ada", "p1");
        s.TryJoin("Bob", "p2");
        s.SetQuestions([OrderQ()]);
        var q = s.PeekNextQuestion()!;
        var now = DateTimeOffset.UtcNow;
        Assert.True(s.StartQuestion(q, now).ok);

        var right = s.SubmitAnswer("p1", new PlayerAnswer(q.CorrectIndexes.ToArray()), now);
        var wrong = s.SubmitAnswer("p2", new PlayerAnswer(q.CorrectIndexes.Reverse().ToArray()), now);
        Assert.True(right.points > 0);
        Assert.True(wrong.ok);
        Assert.Equal(0, wrong.points);

        var closed = s.CloseQuestion()!;
        Assert.Equal(QuestionKind.Ordering, closed.Kind);
        Assert.Equal(q.CorrectIndexes, closed.CorrectIndexes);
    }

    [Fact]
    public void Ordering_review_counts_correct_positions()
    {
        var q = Shuffled(OrderQ());
        var s = new GameSession("ORDER4", "host", Guid.NewGuid());
        s.TryJoin("Ada", "p1");
        s.TryJoin("Bob", "p2");
        var now = DateTimeOffset.UtcNow;
        s.StartQuestion(q, now);
        s.SubmitAnswer("p1", new PlayerAnswer([2, 3, 0, 1]), now); // all right
        s.SubmitAnswer("p2", new PlayerAnswer([2, 3, 1, 0]), now); // first two right
        s.CloseQuestion();

        var review = Assert.Single(s.Review);
        // Counts per displayed option: how often it sat at its correct place.
        Assert.Equal([1, 1, 2, 2], review.Counts);
        Assert.Equal(1, review.CorrectCount);
    }

    [Fact]
    public void Ordering_race_uses_the_room_shuffle_for_everyone()
    {
        var s = new GameSession("ORDER5", "host", Guid.NewGuid(), mode: GameMode.Race, random: new Random(3));
        s.TryJoin("Ada", "p1");
        s.TryJoin("Bob", "p2");
        s.SetQuestions([OrderQ()]);
        Assert.True(s.StartRace(DateTimeOffset.UtcNow).ok);
        var ada = s.GetRaceState("Ada")!.Current!;
        var bob = s.GetRaceState("Bob")!.Current!;
        Assert.Equal(ada.Options, bob.Options);

        var result = s.SubmitRaceAnswer("Ada", new PlayerAnswer(ada.CorrectIndexes.ToArray()), DateTimeOffset.UtcNow);
        Assert.True(result.Correct);
    }

    [Fact]
    public void FiftyFifty_not_for_ordering()
    {
        var q = Shuffled(OrderQ());
        var s = new GameSession("ORDER6", "host", Guid.NewGuid(), PowerUpRoomConfig.CreateDefault());
        s.TryJoin("Ada", "p1");
        s.StartQuestion(q, DateTimeOffset.UtcNow);
        var (ok, err, _) = s.TryUsePowerUp("p1", PowerUpId.FiftyFifty);
        Assert.False(ok);
        Assert.Equal(GameError.FiftyFiftyNotForKind, err);
    }
}
