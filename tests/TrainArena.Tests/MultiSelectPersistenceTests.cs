using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrainArena.Application;
using TrainArena.Contracts;
using TrainArena.Data;
using TrainArena.Data.Entities;
using TrainArena.Game;
using TrainArena.Import;

namespace TrainArena.Tests;

public class MultiSelectRulesTests
{
    [Fact]
    public void Multi_requires_at_least_one_correct()
    {
        Assert.Equal(
            "Mindestens eine richtige Antwort innerhalb der Optionen wählen.",
            QuizRules.ValidateQuestion("Q?", ["a", "b", "c"], 0, QuestionDisplayKind.MultiSelect, []));
        Assert.Equal(
            "Mindestens eine richtige Antwort innerhalb der Optionen wählen.",
            QuizRules.ValidateQuestion("Q?", ["a", "b", "c"], 0, QuestionDisplayKind.MultiSelect, [0, 3]));
        Assert.Null(QuizRules.ValidateQuestion("Q?", ["a", "b", "c"], 0, QuestionDisplayKind.MultiSelect, [0, 2]));
        Assert.Null(QuizRules.ValidateQuestion("Q?", ["a", "b"], 0, QuestionDisplayKind.MultiSelect, [0, 1]));
    }

    [Fact]
    public void Indexes_round_trip_sorted_and_distinct()
    {
        Assert.Equal("0,2", QuizRules.FormatIndexes([2, 0, 2]));
        Assert.Equal([0, 2], QuizRules.ParseIndexes("2, 0"));
        Assert.Empty(QuizRules.ParseIndexes(null));
        Assert.Empty(QuizRules.ParseIndexes("x"));
    }

    [Fact]
    public void Legacy_question_maps_to_single()
    {
        var q = QuizQuestionMapper.FromEntity(new Question
        {
            Text = "Q",
            Option0 = "a",
            Option1 = "b",
            Option2 = "c",
            CorrectIndex = 2,
        });
        Assert.Equal(QuestionKind.Single, q.Kind);
        Assert.Equal([2], q.CorrectIndexes);
    }

    [Fact]
    public void Multi_question_maps_correct_set()
    {
        var q = QuizQuestionMapper.FromEntity(new Question
        {
            Text = "Q",
            Option0 = "a",
            Option1 = "b",
            Option2 = "c",
            DisplayKind = QuestionDisplayKind.MultiSelect,
            CorrectIndex = 0,
            CorrectIndexes = "0,2",
        });
        Assert.Equal(QuestionKind.MultiSelect, q.Kind);
        Assert.Equal([0, 2], q.CorrectIndexes);
    }

    [Fact]
    public void Json_multi_import_reads_correctIndexes()
    {
        var result = QuizJsonImport.Parse("""
            { "questions": [
              { "text": "Werttypen?", "displayKind": "multi", "options": ["int", "string", "bool", "object"], "correctIndexes": [2, 0] },
              { "text": "Leer?", "displayKind": "mehrfachauswahl", "options": ["a", "b"], "correctIndexes": [] }
            ] }
            """);
        var q = Assert.Single(result.Questions).Draft;
        Assert.Equal(QuestionDisplayKind.MultiSelect, q.DisplayKind);
        Assert.Equal([0, 2], q.CorrectIndexes);
        Assert.Single(result.Errors);
        var stored = new Question();
        q.ApplyTo(stored);
        Assert.Equal("0,2", stored.CorrectIndexes);
    }

    [Fact]
    public void Csv_type_multi_reads_all_tokens()
    {
        var result = QuizImport.Parse("""
            Question,OptionA,OptionB,OptionC,OptionD,Correct,Typ
            Werttypen?,int,string,bool,object,A;C,multi
            Eins?,a,b,c,d,B,
            """);
        Assert.Empty(result.Errors);
        Assert.Equal(QuestionDisplayKind.MultiSelect, result.Questions[0].Draft.DisplayKind);
        Assert.Equal([0, 2], result.Questions[0].Draft.CorrectIndexes);
        Assert.Equal(QuestionDisplayKind.Mc, result.Questions[1].Draft.DisplayKind);
        Assert.Equal(1, result.Questions[1].Draft.CorrectIndex);
    }

    [Fact]
    public void Csv_without_type_column_keeps_first_token()
    {
        var result = QuizImport.Parse("""
            Question,Answer 1,Answer 2,Answer 3,Answer 4,Correct answer(s),Time limit
            Kahoot?,a,b,c,d,"2,3",20
            """);
        var q = Assert.Single(result.Questions).Draft;
        Assert.Equal(QuestionDisplayKind.Mc, q.DisplayKind);
        Assert.Equal(1, q.CorrectIndex);
    }
}

public class MultiSelectEditorTests
{
    [Fact]
    public async Task Editor_saves_multi_question()
    {
        using var factory = new TrainArenaWebAppFactory();
        var client = factory.CreateClient(new() { AllowAutoRedirect = false });
        var quizId = SeedData.AusbildungBasicsQuizId;
        var pageUrl = $"/Editor/Edit/{quizId}";
        var token = Regex.Match(
            await client.GetStringAsync(pageUrl),
            @"name=""__RequestVerificationToken""\s+type=""hidden""\s+value=""([^""]+)""").Groups[1].Value;

        using var form = new MultipartFormDataContent
        {
            { new StringContent(quizId.ToString()), "id" },
            { new StringContent("Welche sind Werttypen?"), "text" },
            { new StringContent("MultiSelect"), "displayKind" },
            { new StringContent("int"), "option0" },
            { new StringContent("string"), "option1" },
            { new StringContent("bool"), "option2" },
            { new StringContent("0"), "correctIndex" },
            { new StringContent("0"), "correctIndexes" },
            { new StringContent("2"), "correctIndexes" },
            { new StringContent("20"), "timeLimitSeconds" },
            { new StringContent(token), "__RequestVerificationToken" },
        };
        var post = await client.PostAsync($"{pageUrl}?handler=AddQuestion", form);
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var q = await db.Questions.AsNoTracking().SingleAsync(x => x.Text == "Welche sind Werttypen?");
            Assert.Equal(QuestionDisplayKind.MultiSelect, q.DisplayKind);
            Assert.Equal("0,2", q.CorrectIndexes);
            Assert.Equal(0, q.CorrectIndex);
        }

        var page = await client.GetStringAsync(pageUrl);
        Assert.Contains("Mehrfachauswahl", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Editor_rejects_multi_without_correct_option()
    {
        using var factory = new TrainArenaWebAppFactory();
        var client = factory.CreateClient(new() { AllowAutoRedirect = false });
        var quizId = SeedData.AusbildungBasicsQuizId;
        var pageUrl = $"/Editor/Edit/{quizId}";
        var token = Regex.Match(
            await client.GetStringAsync(pageUrl),
            @"name=""__RequestVerificationToken""\s+type=""hidden""\s+value=""([^""]+)""").Groups[1].Value;

        using var form = new MultipartFormDataContent
        {
            { new StringContent(quizId.ToString()), "id" },
            { new StringContent("Ohne Haken"), "text" },
            { new StringContent("MultiSelect"), "displayKind" },
            { new StringContent("a"), "option0" },
            { new StringContent("b"), "option1" },
            { new StringContent("0"), "correctIndex" },
            { new StringContent(token), "__RequestVerificationToken" },
        };
        var post = await client.PostAsync($"{pageUrl}?handler=AddQuestion", form);
        var body = await post.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
        Assert.Contains("Mindestens eine richtige Antwort", body, StringComparison.Ordinal);
    }
}

public class MultiSelectHubTests : IClassFixture<TrainArenaWebAppFactory>
{
    private readonly TrainArenaWebAppFactory _factory;

    public MultiSelectHubTests(TrainArenaWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task SubmitChoices_over_signalr_scores_exact_set_and_reveals_all()
    {
        var quizId = await _factory.SeedQuizAsync(
            new Question
            {
                Text = "Werttypen?",
                Option0 = "int",
                Option1 = "string",
                Option2 = "bool",
                DisplayKind = QuestionDisplayKind.MultiSelect,
                CorrectIndex = 0,
                CorrectIndexes = "0,2",
                TimeLimitSeconds = 30,
            });

        await using var host = await _factory.ConnectAsync();
        await using var player = await _factory.ConnectAsync();
        var created = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync("CreateRoom", quizId, null, null, null, null);
        var room = await created;
        var joined = host.WaitFor<LobbyStateMessage>("LobbyState");
        await player.InvokeAsync("JoinRoom", room.Code, "Multi1");
        await joined;

        var started = player.WaitFor<QuestionStartedMessage>("QuestionStarted");
        var accepted = player.WaitFor<AnswerAcceptedMessage>("AnswerAccepted");
        var ended = host.WaitFor<QuestionEndedMessage>("QuestionEnded");
        var board = player.WaitFor<LeaderboardMessage>("Leaderboard");
        await host.InvokeAsync("StartGame");
        Assert.Equal("multi", (await started).Kind);

        await player.InvokeAsync("SubmitChoices", new[] { 2, 0 }, null);
        var ack = await accepted;
        Assert.True(ack.Ok, ack.Error);
        Assert.Equal(AnswerOutcomes.Correct, Assert.Single((await board).Entries).Outcome);
        var end = await ended;
        Assert.Equal(new[] { 0, 2 }, end.CorrectIndexes);
    }
}
