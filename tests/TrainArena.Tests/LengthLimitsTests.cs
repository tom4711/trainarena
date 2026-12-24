using Microsoft.Extensions.DependencyInjection;
using TrainArena.Application;
using TrainArena.Data;
using TrainArena.Data.Entities;
using TrainArena.Import;

namespace TrainArena.Tests;

/// <summary>Editor and import enforce the length limits that SQLite ignores (#103).</summary>
public class LengthLimitsTests
{
    private static string Chars(int n) => new('x', n);

    [Fact]
    public void ValidateQuestion_LimitsTextAndOptions()
    {
        Assert.Null(QuizRules.ValidateQuestion(Chars(QuizRules.MaxQuestionTextLength), [Chars(QuizRules.MaxOptionLength), "b"], 0));
        Assert.Contains("Fragetext", QuizRules.ValidateQuestion(Chars(QuizRules.MaxQuestionTextLength + 1), ["a", "b"], 0), StringComparison.Ordinal);
        Assert.Contains("Antwortoption", QuizRules.ValidateQuestion("Frage?", ["a", Chars(QuizRules.MaxOptionLength + 1)], 0), StringComparison.Ordinal);
        Assert.Contains("Fragetext", QuizRules.ValidateQuestion(Chars(QuizRules.MaxQuestionTextLength + 1), [], 0, QuestionDisplayKind.WordCloud), StringComparison.Ordinal);
    }

    [Fact]
    public void ValidateQuestion_CountsLineBreaksLikeTheBrowser()
    {
        // Forms submit CRLF, but maxlength counts one character per line break.
        var text = "a" + string.Concat(Enumerable.Repeat("\r\n", QuizRules.MaxQuestionTextLength - 2)) + "b";
        Assert.Null(QuizRules.ValidateQuestion(text, ["a", "b"], 0));
    }

    [Fact]
    public void CsvImport_SkipsTooLongEntriesWithReason()
    {
        var csv = $"Question,OptionA,OptionB,OptionC,OptionD,Correct\n{Chars(1001)},1,2,,,A\nKurz?,1,2,,,A\nLang?,{Chars(401)},2,,,A";
        var result = QuizImport.Parse(csv);
        Assert.Equal("Kurz?", Assert.Single(result.Questions).Text);
        Assert.Collection(result.Errors,
            e => Assert.StartsWith("Zeile 2: Fragetext darf höchstens 1000", e, StringComparison.Ordinal),
            e => Assert.StartsWith("Zeile 4: Eine Antwortoption darf höchstens 400", e, StringComparison.Ordinal));
    }

    [Fact]
    public void JsonImport_SkipsTooManyTags()
    {
        var tags = string.Join(",", Enumerable.Range(0, 20).Select(i => $"\"{i:00}{Chars(30)}\""));
        var result = QuizJsonImport.Parse($$"""[{ "text": "F?", "options": ["a", "b"], "correctIndex": 0, "tags": [{{tags}}] }]""");
        Assert.Empty(result.Questions);
        Assert.Contains("Tags dürfen", Assert.Single(result.Errors), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Editor_LimitsTitle_AndTellsWhyImportsAreSkipped()
    {
        await using var factory = new TrainArenaWebAppFactory();
        _ = factory.Server;
        using var scope = factory.Services.CreateScope();
        var editor = scope.ServiceProvider.GetRequiredService<QuizEditorService>();

        Assert.Contains("höchstens 200", (await editor.CreateQuizAsync(Chars(201))).Error, StringComparison.Ordinal);
        var id = (await editor.CreateQuizAsync(Chars(200))).Id!.Value;
        Assert.Contains("höchstens 200", (await editor.RenameQuizAsync(id, Chars(201))).Error, StringComparison.Ordinal);

        var import = await editor.ImportAsync(id, "q.csv",
            $"Question,OptionA,OptionB,OptionC,OptionD,Correct\nKurz?,1,2,,,A\n{Chars(1001)},1,2,,,A");
        Assert.StartsWith("1 Fragen importiert. (1 Einträge übersprungen.) Zeile 3: Fragetext", import.Info, StringComparison.Ordinal);

        var copyId = (await editor.DuplicateQuizAsync(id))!.Value;
        var copy = await editor.LoadQuizAsync(copyId);
        Assert.Equal(200, copy!.Title.Length);
        Assert.EndsWith(" (Kopie)", copy.Title, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExistingTooLongQuestion_StaysPlayable()
    {
        await using var factory = new TrainArenaWebAppFactory();
        _ = factory.Server;
        var quizId = Guid.NewGuid();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Quizzes.Add(new Quiz { Id = quizId, Title = "Alt" });
            db.Questions.Add(new Question
            {
                Id = Guid.NewGuid(),
                QuizId = quizId,
                Text = Chars(3000),
                Option0 = Chars(900),
                Option1 = "b",
                TimeLimitSeconds = 20,
            });
            await db.SaveChangesAsync();
        }

        var (questions, error) = await factory.Services.GetRequiredService<IQuizQuestionSource>().LoadForRoomAsync(quizId, []);
        Assert.Null(error);
        Assert.Equal(3000, Assert.Single(questions).Text.Length);
    }
}
