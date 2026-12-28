using System.Text.Json;
using TrainArena.Application;
using TrainArena.Data;
using TrainArena.Data.Entities;
using TrainArena.Game;
using TrainArena.Import;

namespace TrainArena.Tests;

/// <summary>Every question type has a complete description and survives export and import (#105).</summary>
public class QuestionTypesTests
{
    public static TheoryData<QuestionDisplayKind> Kinds => [.. Enum.GetValues<QuestionDisplayKind>()];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void EveryKind_HasACompleteDescription(QuestionDisplayKind kind)
    {
        var type = QuestionTypes.For(kind);

        Assert.Equal(kind, type.Kind);
        Assert.NotEmpty(type.DisplayName);
        Assert.NotEmpty(type.JsonName);
        Assert.True(type.MinOptions <= type.MaxOptions && type.MaxOptions <= QuizRules.MaxOptions);
        Assert.Equal(type, QuestionTypes.Parse(type.JsonName));
        Assert.All(type.Aliases, alias => Assert.Equal(type, QuestionTypes.Parse(alias)));
        // The editor form posts the enum name.
        Assert.Equal(type, QuestionTypes.Parse(kind.ToString()));
    }

    [Fact]
    public void UnknownNames_AreMultipleChoice()
    {
        Assert.Equal(QuestionDisplayKind.Mc, QuestionTypes.Parse(null).Kind);
        Assert.Equal(QuestionDisplayKind.Mc, QuestionTypes.Parse("gibt es nicht").Kind);
        Assert.Equal(QuestionDisplayKind.Text, QuestionTypes.Parse(" Freitext ").Kind);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void StoredAndLiveRules_Agree(QuestionDisplayKind kind)
    {
        var type = QuestionTypes.For(kind);
        var live = QuizQuestionMapper.FromEntity(Example(kind));

        Assert.Equal(type.Solution != SolutionKind.None, live.IsScored);
        Assert.InRange(live.Options.Length, live.Traits.MinOptions, live.Traits.MaxOptions);
        Assert.Equal(type.MaxOptions == 0, live.Traits.MaxOptions == 0);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void ExportThenImport_GivesTheSameQuestion(QuestionDisplayKind kind)
    {
        var original = Example(kind);
        var json = QuizJsonExport.Export(new Quiz { Title = "T", Questions = [original] }, _ => null);

        var result = QuizJsonImport.Parse(json);

        Assert.Empty(result.Errors);
        var imported = new Question();
        Assert.Single(result.Questions).Draft.ApplyTo(imported);
        Assert.Equal(JsonSerializer.Serialize(original), JsonSerializer.Serialize(imported));
    }

    [Theory]
    [InlineData("Falsch", "Wahr")]
    [InlineData("Ja", "Nein")]
    public void Csv_TrueFalse_RejectsOtherLabels(string first, string second)
    {
        var result = QuizImport.Parse($"Question,OptionA,OptionB,OptionC,OptionD,Correct,Typ\nQ?,{first},{second},,,A,tf\n");

        Assert.Empty(result.Questions);
        Assert.Contains("Wahr und Falsch", Assert.Single(result.Errors), StringComparison.Ordinal);
    }

    private static Question Example(QuestionDisplayKind kind)
    {
        var input = new QuestionInput(
            "Frage?", kind.ToString(), ["a", "b", "c", "d"], 1, 45, "Weil.", "sql, join", 3, [3, 1], IgnoreCase: true,
            EstimateTarget: kind == QuestionDisplayKind.Estimate ? "62" : null,
            EstimateTolerance: kind == QuestionDisplayKind.Estimate ? "2" : null,
            EstimateUnit: kind == QuestionDisplayKind.Estimate ? "Hosts" : null);
        Assert.True(QuestionDraft.TryCreate(input, out var draft, out var error), error);
        var question = new Question();
        draft.ApplyTo(question);
        return question;
    }
}
