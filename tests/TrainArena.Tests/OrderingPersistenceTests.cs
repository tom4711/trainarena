using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrainArena.Contracts;
using TrainArena.Data;
using TrainArena.Data.Entities;
using TrainArena.Game;

namespace TrainArena.Tests;

public class OrderingRulesTests
{
    [Fact]
    public void Ordering_needs_three_to_six_items()
    {
        Assert.Equal(
            "Sortieren braucht 3 bis 6 Begriffe.",
            QuizRules.ValidateQuestion("Q?", ["a", "b"], 0, QuestionDisplayKind.Ordering));
        Assert.Null(QuizRules.ValidateQuestion("Q?", ["a", "b", "c"], 0, QuestionDisplayKind.Ordering));
    }

    [Fact]
    public void Ordering_question_maps_stored_order_as_solution()
    {
        var q = QuizQuestionMapper.FromEntity(new Question
        {
            Text = "Q",
            Option0 = "a",
            Option1 = "b",
            Option2 = "c",
            DisplayKind = QuestionDisplayKind.Ordering,
            CorrectIndex = 2,
        });
        Assert.Equal(QuestionKind.Ordering, q.Kind);
        Assert.Equal([0, 1, 2], q.CorrectIndexes);
        Assert.Equal(0, q.CorrectIndex);
    }

    [Fact]
    public void Json_order_import_takes_options_as_solution()
    {
        var result = QuizJsonImport.Parse("""
            { "questions": [
              { "text": "OSI?", "displayKind": "order", "options": ["Bit", "Sicherung", "Vermittlung"] },
              { "text": "Zu kurz", "displayKind": "sortieren", "options": ["a", "b"] }
            ] }
            """);
        var q = Assert.Single(result.Questions);
        Assert.Equal(QuestionDisplayKind.Ordering, q.DisplayKind);
        Assert.Equal(0, q.CorrectIndex);
        Assert.Single(result.Errors);
    }

    [Fact]
    public void Csv_type_order_ignores_correct_column()
    {
        var result = QuizImport.Parse("""
            Question,OptionA,OptionB,OptionC,OptionD,Correct,Typ
            OSI?,Bit,Sicherung,Vermittlung,Transport,,reihenfolge
            """);
        Assert.Empty(result.Errors);
        var q = Assert.Single(result.Questions);
        Assert.Equal(QuestionDisplayKind.Ordering, q.DisplayKind);
        Assert.Equal(4, q.Options.Count);
    }
}

public class OrderingEditorAndHubTests : IClassFixture<TrainArenaWebAppFactory>
{
    private readonly TrainArenaWebAppFactory _factory;

    public OrderingEditorAndHubTests(TrainArenaWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Editor_saves_ordering_question()
    {
        var client = _factory.CreateClient(new() { AllowAutoRedirect = false });
        var quizId = SeedData.AusbildungBasicsQuizId;
        var pageUrl = $"/Editor/Edit/{quizId}";
        var token = Regex.Match(
            await client.GetStringAsync(pageUrl),
            @"name=""__RequestVerificationToken""\s+type=""hidden""\s+value=""([^""]+)""").Groups[1].Value;

        using var form = new MultipartFormDataContent
        {
            { new StringContent(quizId.ToString()), "id" },
            { new StringContent("Sortiere die Schichten"), "text" },
            { new StringContent("Ordering"), "displayKind" },
            { new StringContent("Bit"), "option0" },
            { new StringContent("Sicherung"), "option1" },
            { new StringContent("Vermittlung"), "option2" },
            { new StringContent("20"), "timeLimitSeconds" },
            { new StringContent(token), "__RequestVerificationToken" },
        };
        var post = await client.PostAsync($"{pageUrl}?handler=AddQuestion", form);
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var q = await db.Questions.AsNoTracking().SingleAsync(x => x.Text == "Sortiere die Schichten");
        Assert.Equal(QuestionDisplayKind.Ordering, q.DisplayKind);
        Assert.Equal("Bit", q.Option0);
        Assert.Null(q.CorrectIndexes);
    }

    [Fact]
    public async Task SubmitChoices_in_order_over_signalr_scores_full_sequence()
    {
        Guid quizId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            quizId = Guid.NewGuid();
            db.Quizzes.Add(new Quiz
            {
                Id = quizId,
                Title = "Order Hub",
                Questions =
                [
                    new Question
                    {
                        Id = Guid.NewGuid(), QuizId = quizId, Text = "Reihenfolge?",
                        Option0 = "eins", Option1 = "zwei", Option2 = "drei", Option3 = "vier",
                        DisplayKind = QuestionDisplayKind.Ordering, TimeLimitSeconds = 30, SortOrder = 0,
                    },
                ],
            });
            await db.SaveChangesAsync();
        }

        await using var host = await ConnectAsync();
        await using var player = await ConnectAsync();
        var created = WaitFor<RoomCreatedMessage>(host, "RoomCreated");
        await host.InvokeAsync("CreateRoom", quizId, null, null, null, null);
        var room = await created;
        var joined = WaitFor<PlayerJoinedMessage>(host, "PlayerJoined");
        await player.InvokeAsync("JoinRoom", room.Code, "Order1");
        await joined;

        var started = WaitFor<QuestionStartedMessage>(player, "QuestionStarted");
        var accepted = WaitFor<AnswerAcceptedMessage>(player, "AnswerAccepted");
        var ended = WaitFor<QuestionEndedMessage>(host, "QuestionEnded");
        await host.InvokeAsync("StartGame");
        var q = await started;
        Assert.Equal("order", q.Kind);
        Assert.NotEqual(new[] { "eins", "zwei", "drei", "vier" }, q.Options);

        var sequence = new[] { "eins", "zwei", "drei", "vier" }.Select(t => Array.IndexOf(q.Options, t)).ToArray();
        await player.InvokeAsync("SubmitChoices", sequence, null);
        var ack = await accepted;
        Assert.True(ack.Ok, ack.Error);
        Assert.True(ack.Points > 0);
        var end = await ended;
        Assert.Equal(sequence, end.CorrectIndexes);
    }

    private async Task<HubConnection> ConnectAsync()
    {
        var conn = new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, "/hubs/game"), o =>
            {
                o.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
            })
            .Build();
        await conn.StartAsync();
        return conn;
    }

    private static Task<T> WaitFor<T>(HubConnection conn, string method)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        conn.On<JsonElement>(method, payload =>
            tcs.TrySetResult(payload.Deserialize<T>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!));
        return tcs.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }
}
