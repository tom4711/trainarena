using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrainArena.Data;

namespace TrainArena.Tests;

/// <summary>The question form in the editor shows what was typed when saving fails (#113).</summary>
public class QuestionFormTests : IClassFixture<TrainArenaWebAppFactory>
{
    private static readonly string PageUrl = $"/Editor/Edit/{SeedData.AusbildungBasicsQuizId}";
    private readonly TrainArenaWebAppFactory _factory;

    public QuestionFormTests(TrainArenaWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task AddQuestion_KeepsInputAfterError()
    {
        var html = await PostInvalidAsync("AddQuestion");

        var form = Regex.Match(html, """<form[^>]*id="add-question-form".*?</form>""", RegexOptions.Singleline).Value;
        AssertShowsInput(form);
    }

    [Fact]
    public async Task UpdateQuestion_KeepsInputAfterError_AndLeavesTheNewFormEmpty()
    {
        using var scope = _factory.Services.CreateScope();
        var question = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Questions
            .FirstAsync(q => q.QuizId == SeedData.AusbildungBasicsQuizId);

        var html = await PostInvalidAsync("UpdateQuestion", (question.Id.ToString(), "questionId"));

        var forms = Regex.Matches(html, "<form[^>]*data-question-form.*?</form>", RegexOptions.Singleline);
        Assert.Equal(2, forms.Count);
        Assert.Contains($"name=\"questionId\" value=\"{question.Id}\"", forms[0].Value, StringComparison.Ordinal);
        AssertShowsInput(forms[0].Value);
        Assert.DoesNotContain("Unfertige Frage", forms[1].Value, StringComparison.Ordinal);
    }

    private static void AssertShowsInput(string form)
    {
        Assert.Contains(">Unfertige Frage</textarea>", form, StringComparison.Ordinal);
        Assert.Matches("""<option value="MultiSelect" selected""", form);
        Assert.Matches(@"name=""option1""[^>]*value=""zwei""", form);
        Assert.Matches(@"name=""timeLimitSeconds""[^>]*value=""45""", form);
        Assert.Matches(@"name=""points""[^>]*value=""7""", form);
        Assert.Contains(">Weil es so ist.</textarea>", form, StringComparison.Ordinal);
        Assert.Matches(@"name=""tags""[^>]*value=""sql, join""", form);
    }

    /// <summary>Multi-select without a right answer.</summary>
    private async Task<string> PostInvalidAsync(string handler, params (string Value, string Name)[] more)
    {
        var client = _factory.CreateClient();
        var token = Regex.Match(
            await client.GetStringAsync(PageUrl),
            @"name=""__RequestVerificationToken"" type=""hidden"" value=""([^""]+)""").Groups[1].Value;
        using var form = new MultipartFormDataContent();
        foreach (var (value, name) in new[]
        {
            ("Unfertige Frage", "text"), ("MultiSelect", "displayKind"), ("eins", "option0"), ("zwei", "option1"),
            ("45", "timeLimitSeconds"), ("7", "points"), ("Weil es so ist.", "explanation"), ("sql, join", "tags"),
            (token, "__RequestVerificationToken"),
        }.Concat(more))
        {
            form.Add(new StringContent(value), name);
        }

        var response = await client.PostAsync($"{PageUrl}?handler={handler}", form);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Mindestens eine richtige Antwort innerhalb", WebUtility.HtmlDecode(html), StringComparison.Ordinal);
        return html;
    }
}
