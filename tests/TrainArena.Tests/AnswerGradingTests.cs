using TrainArena.Game;

namespace TrainArena.Tests;

public class AnswerGradingTests
{
    private static QuizQuestion Single() => new()
    {
        Text = "Q",
        Options = ["A", "B", "C", "D"],
        CorrectIndex = 1,
    };

    private static QuizQuestion Multi() => new()
    {
        Text = "Q",
        Options = ["A", "B", "C", "D"],
        CorrectIndex = 0,
        Kind = QuestionKind.MultiSelect,
        CorrectIndexes = [0, 2],
    };

    [Fact]
    public void Single_correct_index_is_correct()
    {
        Assert.True(AnswerGrading.Grade(Single(), PlayerAnswer.Choice(1)).Value);
        Assert.False(AnswerGrading.Grade(Single(), PlayerAnswer.Choice(0)).Value);
    }

    [Fact]
    public void Single_defaults_correct_indexes_to_correct_index()
    {
        Assert.Equal([1], Single().CorrectIndexes);
        Assert.Equal(QuestionKind.Single, Single().Kind);
    }

    [Fact]
    public void Single_more_than_one_index_is_invalid()
    {
        Assert.Equal(GameError.InvalidOption, AnswerGrading.Grade(Single(), new PlayerAnswer([1, 2])).Error);
    }

    [Fact]
    public void Multi_exact_set_is_correct()
    {
        Assert.True(AnswerGrading.Grade(Multi(), new PlayerAnswer([2, 0])).Value);
    }

    [Fact]
    public void Multi_subset_is_wrong()
    {
        Assert.False(AnswerGrading.Grade(Multi(), new PlayerAnswer([0])).Value);
    }

    [Fact]
    public void Multi_superset_is_wrong()
    {
        Assert.False(AnswerGrading.Grade(Multi(), new PlayerAnswer([0, 1, 2])).Value);
    }

    [Fact]
    public void Multi_duplicates_are_a_set()
    {
        Assert.True(AnswerGrading.Grade(Multi(), new PlayerAnswer([2, 0, 2])).Value);
    }

    [Fact]
    public void Empty_answer_is_invalid()
    {
        Assert.Equal(GameError.InvalidOption, AnswerGrading.Grade(Multi(), new PlayerAnswer([])).Error);
        Assert.Equal(GameError.InvalidOption, AnswerGrading.Grade(Single(), new PlayerAnswer([])).Error);
    }

    [Fact]
    public void Out_of_range_index_is_invalid()
    {
        Assert.Equal(GameError.InvalidOption, AnswerGrading.Grade(Multi(), new PlayerAnswer([0, 4])).Error);
        Assert.Equal(GameError.InvalidOption, AnswerGrading.Grade(Single(), PlayerAnswer.Choice(-1)).Error);
    }
}
