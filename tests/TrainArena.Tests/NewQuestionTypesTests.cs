using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using TrainArena.Application;
using TrainArena.Contracts;
using TrainArena.Data;
using TrainArena.Data.Entities;
using TrainArena.Game;
using TrainArena.Game.PowerUps;

namespace TrainArena.Tests;

/// <summary>Code output (typed, scored), poll and word cloud (unscored).</summary>
public class NewQuestionTypesTests
{
    private static QuizQuestion CodeQ(bool ignoreCase = false) => new()
    {
        Text = "Was gibt `Console.Write(3 > 2);` aus?",
        Options = ["True"],
        CorrectIndex = 0,
        CorrectIndexes = [0],
        Kind = QuestionKind.Text,
        IgnoreCase = ignoreCase,
        TimeLimitSeconds = 20,
    };

    private static QuizQuestion PollQ() => new()
    {
        Text = "Wie sicher fühlst du dich bei LINQ?",
        Options = ["sehr", "geht so", "gar nicht"],
        CorrectIndex = -1,
        CorrectIndexes = [],
        Kind = QuestionKind.Poll,
    };

    private static QuizQuestion CloudQ() => new()
    {
        Text = "Ein Wort zu Docker?",
        Options = [],
        CorrectIndex = -1,
        CorrectIndexes = [],
        Kind = QuestionKind.WordCloud,
    };

    private static QuizQuestion SingleQ() => new() { Text = "1+1?", Options = ["2", "3"], CorrectIndex = 0, TimeLimitSeconds = 20 };

    // ── Grading ───────────────────────────────────────────────────────────

    [Theory]
    [InlineData("True", false, true)]
    [InlineData("  True \n", false, true)]
    [InlineData("true", false, false)]
    [InlineData("true", true, true)]
    [InlineData("Tru e", false, false)]
    public void Code_output_matches_exactly_unless_case_is_ignored(string typed, bool ignoreCase, bool expected) =>
        Assert.Equal((null, expected), AnswerGrading.Grade(CodeQ(ignoreCase), PlayerAnswer.Typed(typed)));

    [Fact]
    public void Code_output_accepts_any_listed_answer()
    {
        var q = new QuizQuestion
        {
            Text = "Ausgabe?",
            Options = ["True", "true"],
            CorrectIndex = 0,
            CorrectIndexes = [0, 1],
            Kind = QuestionKind.Text,
        };
        Assert.True(AnswerGrading.Grade(q, PlayerAnswer.Typed("true")).Correct);
    }

    [Fact]
    public void Typed_answers_reject_empty_too_long_and_indexes()
    {
        Assert.Equal(GameError.InvalidOption, AnswerGrading.Grade(CodeQ(), PlayerAnswer.Typed("   ")).Error);
        Assert.Equal(GameError.InvalidOption, AnswerGrading.Grade(CodeQ(), PlayerAnswer.Typed(new string('x', 201))).Error);
        Assert.Equal(GameError.InvalidOption, AnswerGrading.Grade(CodeQ(), PlayerAnswer.Choice(0)).Error);
        Assert.Equal(GameError.InvalidOption, AnswerGrading.Grade(SingleQ(), PlayerAnswer.Typed("2")).Error);
    }

    [Fact]
    public void Poll_answers_are_valid_but_never_correct()
    {
        Assert.Equal((null, false), AnswerGrading.Grade(PollQ(), PlayerAnswer.Choice(1)));
        Assert.Equal(GameError.InvalidOption, AnswerGrading.Grade(PollQ(), PlayerAnswer.Choice(5)).Error);
    }

    // ── Rounds ────────────────────────────────────────────────────────────

    [Fact]
    public void Code_output_round_scores_and_reveals_accepted_answers()
    {
        var s = new GameSession("TEXT01", "host", Guid.NewGuid());
        s.TryJoin("Ada", "p1");
        s.TryJoin("Bob", "p2");
        var q = CodeQ();
        s.SetQuestions([q]);
        var now = DateTimeOffset.UtcNow;
        Assert.True(s.StartQuestion(q, now).ok);
        Assert.True(s.SubmitAnswer("p1", PlayerAnswer.Typed("True"), now).points > 0);
        Assert.Equal(0, s.SubmitAnswer("p2", PlayerAnswer.Typed("true"), now).points);

        var closed = s.CloseQuestion()!;
        Assert.Equal(["True"], closed.AcceptedAnswers);
        Assert.Contains(closed.TextAnswers!, t => t is { Text: "true", Count: 1, Correct: false });
        var review = Assert.Single(s.Review);
        Assert.Equal(1, review.CorrectCount);
        Assert.Equal([1], review.Counts);
    }

    [Fact]
    public void Poll_gives_no_points_and_keeps_streak_and_double()
    {
        var s = new GameSession("POLL01", "host", Guid.NewGuid(), PowerUpRoomConfig.CreateDefault() with { StreakRewardEvery = 3 });
        s.TryJoin("Ada", "p1");
        s.TryJoin("Bob", "p2");
        var q1 = SingleQ();
        var poll = PollQ();
        var q2 = SingleQ();
        s.SetQuestions([q1, poll, q2]);
        var now = DateTimeOffset.UtcNow;

        s.StartQuestion(q1, now);
        s.SubmitAnswer("p1", 0, now);
        s.CloseQuestion();
        Assert.Equal(1, s.GetPowerUpState("Ada")!.Streak);

        s.StartQuestion(poll, now);
        Assert.Equal((true, (GameError?)null, 0), s.SubmitAnswer("p1", PlayerAnswer.Choice(2), now));
        s.SubmitAnswer("p2", PlayerAnswer.Choice(2), now);
        var closed = s.CloseQuestion()!;
        Assert.Equal([0, 0, 2], closed.Counts);
        Assert.Equal(1, s.GetPowerUpState("Ada")!.Streak);

        // Results export: the poll is "not answered" for scoring.
        Assert.False(s.PlayerResults["Ada"].ContainsKey(1));
    }

    [Fact]
    public void Word_cloud_groups_answers_ignoring_case()
    {
        var s = new GameSession("CLOUD1", "host", Guid.NewGuid());
        s.TryJoin("Ada", "p1");
        s.TryJoin("Bob", "p2");
        s.TryJoin("Cem", "p3");
        var q = CloudQ();
        s.SetQuestions([q]);
        var now = DateTimeOffset.UtcNow;
        s.StartQuestion(q, now);
        Assert.Equal(0, s.SubmitAnswer("p1", PlayerAnswer.Typed("Container"), now).points);
        s.SubmitAnswer("p2", PlayerAnswer.Typed("container "), now);
        s.SubmitAnswer("p3", PlayerAnswer.Typed("Images"), now);

        var closed = s.CloseQuestion()!;
        Assert.Equal(2, closed.TextAnswers![0].Count);
        Assert.Equal(1, closed.TextAnswers[1].Count);
    }

    [Fact]
    public void Exam_points_skip_polls()
    {
        var s = new GameSession("EXAM01", "host", Guid.NewGuid(), mode: GameMode.Exam);
        s.TryJoin("Ada", "p1");
        var q1 = SingleQ();
        var poll = PollQ();
        var q2 = SingleQ();
        s.SetQuestions([q1, poll, q2]);
        var now = DateTimeOffset.UtcNow;
        s.StartQuestion(q1, now);
        Assert.Equal(50, s.SubmitAnswer("p1", 0, now).points);
    }

    [Fact]
    public void FiftyFifty_not_for_typed_or_poll()
    {
        foreach (var q in new[] { CodeQ(), PollQ(), CloudQ() })
        {
            var s = new GameSession("FIFTY1", "host", Guid.NewGuid(), PowerUpRoomConfig.CreateDefault());
            s.TryJoin("Ada", "p1");
            s.StartQuestion(q, DateTimeOffset.UtcNow);
            Assert.Equal(GameError.FiftyFiftyNotForKind, s.TryUsePowerUp("p1", PowerUpId.FiftyFifty).error);
        }
    }

    [Fact]
    public void Race_code_output_returns_accepted_answers()
    {
        var s = new GameSession("RACE01", "host", Guid.NewGuid(), mode: GameMode.Race);
        s.TryJoin("Ada", "p1");
        s.SetQuestions([CodeQ()]);
        Assert.True(s.StartRace(DateTimeOffset.UtcNow).ok);
        var result = s.SubmitRaceAnswer("Ada", PlayerAnswer.Typed("True"), DateTimeOffset.UtcNow);
        Assert.True(result.Correct);
        Assert.Equal(["True"], result.AcceptedAnswers);
    }

    // ── Persistence, import, export ───────────────────────────────────────

    [Fact]
    public void Mapper_hides_nothing_but_marks_typed_questions()
    {
        var entity = new Question { Text = "Ausgabe?", Option0 = "True", Option1 = "true", DisplayKind = QuestionDisplayKind.Text, IgnoreCase = true };
        var q = QuizQuestionMapper.FromEntity(entity);
        Assert.Equal(QuestionKind.Text, q.Kind);
        Assert.True(q.IsTyped);
        Assert.True(q.IgnoreCase);
        Assert.Equal(["True", "true"], q.Options);
        Assert.Equal([0, 1], q.CorrectIndexes);

        var cloud = QuizQuestionMapper.FromEntity(new Question { Text = "Wort?", DisplayKind = QuestionDisplayKind.WordCloud });
        Assert.Empty(cloud.Options);
        Assert.False(cloud.IsScored);
    }

    [Fact]
    public void Json_import_reads_new_kinds()
    {
        var result = QuizJsonImport.Parse("""
            [
              { "text": "Ausgabe?", "displayKind": "code", "options": ["True"], "ignoreCase": true },
              { "text": "Stimmung?", "displayKind": "umfrage", "options": ["gut", "schlecht"] },
              { "text": "Ein Wort?", "displayKind": "wortwolke" }
            ]
            """);
        Assert.Empty(result.Errors);
        Assert.Equal(
            [QuestionDisplayKind.Text, QuestionDisplayKind.Poll, QuestionDisplayKind.WordCloud],
            result.Questions.Select(q => q.DisplayKind));
        Assert.True(result.Questions[0].IgnoreCase);
        Assert.Empty(result.Questions[2].Options);
    }

    [Fact]
    public void Validation_rules_for_new_kinds()
    {
        Assert.Null(QuizRules.ValidateQuestion("Q", ["True"], 0, QuestionDisplayKind.Text));
        Assert.NotNull(QuizRules.ValidateQuestion("Q", [], 0, QuestionDisplayKind.Text));
        Assert.Null(QuizRules.ValidateQuestion("Q", ["a", "b"], -1, QuestionDisplayKind.Poll));
        Assert.NotNull(QuizRules.ValidateQuestion("Q", ["a"], 0, QuestionDisplayKind.Poll));
        Assert.Null(QuizRules.ValidateQuestion("Q", [], 0, QuestionDisplayKind.WordCloud));
    }

    [Fact]
    public async Task Editor_saves_code_output_with_ignore_case_and_export_round_trips()
    {
        var root = Path.Combine(Path.GetTempPath(), $"ta-newtypes-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={Path.Combine(root, "t.db")}").Options;
            await using var db = new AppDbContext(options);
            await db.Database.MigrateAsync();
            var service = new QuizEditorService(db, new QuestionImageStore(root), NullLogger<QuizEditorService>.Instance);
            var (quizId, _) = await service.CreateQuizAsync("Neu");
            var add = await service.AddQuestionAsync(quizId!.Value,
                new QuestionInput("Ausgabe?", "Text", ["True", "true", null, null, null, null], 3, 20, null, null, 0, null, IgnoreCase: true), null);
            Assert.Null(add.Error);
            Assert.Null((await service.AddQuestionAsync(quizId.Value,
                new QuestionInput("Wort?", "WordCloud", ["x", null, null, null, null, null], 0, 20, null, null, 0), null)).Error);

            var export = await service.ExportQuizAsync(quizId.Value);
            Assert.Contains("\"ignoreCase\": true", export!.Value.Json, StringComparison.Ordinal);
            var (copyId, _) = await service.CreateQuizAsync("Kopie");
            Assert.Null((await service.ImportAsync(copyId!.Value, "x.json", export.Value.Json)).Error);

            var copy = (await service.LoadQuizAsync(copyId.Value))!.Questions.OrderBy(q => q.SortOrder).ToList();
            Assert.Equal(QuestionDisplayKind.Text, copy[0].DisplayKind);
            Assert.True(copy[0].IgnoreCase);
            Assert.Equal("true", copy[0].Option1);
            Assert.Equal(QuestionDisplayKind.WordCloud, copy[1].DisplayKind);
            Assert.Equal("", copy[1].Option0);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(root, recursive: true);
        }
    }
}

public class NewQuestionTypesHubTests : IClassFixture<TrainArenaWebAppFactory>
{
    private readonly TrainArenaWebAppFactory _factory;

    public NewQuestionTypesHubTests(TrainArenaWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Code_output_keeps_answers_secret_until_reveal()
    {
        Guid quizId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            quizId = Guid.NewGuid();
            db.Quizzes.Add(new Quiz
            {
                Id = quizId,
                Title = "Code",
                Questions =
                [
                    new Question { Id = Guid.NewGuid(), QuizId = quizId, Text = "Ausgabe?", Option0 = "True", DisplayKind = QuestionDisplayKind.Text, TimeLimitSeconds = 20 },
                ],
            });
            await db.SaveChangesAsync();
        }

        await using var host = await ConnectAsync();
        await using var player = await ConnectAsync();
        var created = WaitFor<RoomCreatedMessage>(host, "RoomCreated");
        await host.InvokeAsync("CreateRoom", quizId, null, null, null, null);
        var room = await created;
        await player.InvokeAsync("JoinRoom", room.Code, "Ada");

        var started = WaitFor<QuestionStartedMessage>(player, "QuestionStarted");
        var ended = WaitFor<QuestionEndedMessage>(player, "QuestionEnded");
        var accepted = WaitFor<AnswerAcceptedMessage>(player, "AnswerAccepted");
        await host.InvokeAsync("StartGame");
        var question = await started;
        Assert.Equal("text", question.Kind);
        Assert.Empty(question.Options);

        await player.InvokeAsync("SubmitText", "True", null);
        Assert.True((await accepted).Points > 0);
        var reveal = await ended;
        Assert.Equal("text", reveal.Kind);
        Assert.Equal(["True"], reveal.AcceptedAnswers);
    }

    private async Task<HubConnection> ConnectAsync()
    {
        var server = _factory.Server;
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(server.BaseAddress!, "/hubs/game"), o => o.HttpMessageHandlerFactory = _ => server.CreateHandler())
            .Build();
        await connection.StartAsync();
        return connection;
    }

    private static Task<T> WaitFor<T>(HubConnection connection, string method)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<System.Text.Json.JsonElement>(method, payload =>
        {
            var value = System.Text.Json.JsonSerializer.Deserialize<T>(payload, TestJson.Web);
            if (value is not null)
            {
                tcs.TrySetResult(value);
            }
        });
        return tcs.Task.WaitAsync(TimeSpan.FromSeconds(8));
    }
}
