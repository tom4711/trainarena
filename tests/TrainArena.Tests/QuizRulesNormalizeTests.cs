using TrainArena.Data;
using TrainArena.Import;

namespace TrainArena.Tests;

/// <summary>One set of question rules for editor, CSV/JSON import and runtime (#65).</summary>
public class QuizRulesNormalizeTests
{
    [Theory]
    [InlineData(null, 20)]
    [InlineData(0, 20)]
    [InlineData(-3, 20)]
    [InlineData(1, 5)]
    [InlineData(5, 5)]
    [InlineData(45, 45)]
    [InlineData(120, 120)]
    [InlineData(9999, 120)]
    public void NormalizeTimeLimit_DefaultsAndClamps(int? input, int expected) =>
        Assert.Equal(expected, QuizRules.NormalizeTimeLimit(input));

    [Fact]
    public void NormalizeExplanation_TrimsEmptiesAndTruncates()
    {
        Assert.Null(QuizRules.NormalizeExplanation(null));
        Assert.Null(QuizRules.NormalizeExplanation("   "));
        Assert.Equal("Weil.", QuizRules.NormalizeExplanation("  Weil. "));
        var longText = new string('x', 2500);
        Assert.Equal(QuizRules.MaxExplanationLength, QuizRules.NormalizeExplanation(longText)!.Length);
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(7, 7)]
    public void NormalizePoints_NeverNegative(int? input, int expected) =>
        Assert.Equal(expected, QuizRules.NormalizePoints(input));

    [Fact]
    public void CsvImport_ClampsTimeLimitLikeEditor()
    {
        var csv = """
            Question,OptionA,OptionB,OptionC,OptionD,Correct,TimeLimitSeconds
            Q?,a,b,c,d,A,300
            Q2?,a,b,c,d,A,2
            """;
        var result = QuizImport.Parse(csv);
        Assert.Equal(2, result.Questions.Count);
        Assert.Equal(120, result.Questions[0].Draft.TimeLimitSeconds);
        Assert.Equal(5, result.Questions[1].Draft.TimeLimitSeconds);
    }

    [Fact]
    public void Draft_TruncatesExplanation()
    {
        var input = new QuestionInput("Q?", "mc", ["a", "b"], 0, 20, Explanation: new string('x', 2500));
        Assert.True(QuestionDraft.TryCreate(input, out var draft, out _));
        Assert.Equal(QuizRules.MaxExplanationLength, draft.Explanation!.Length);
    }
}
