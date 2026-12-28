using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TrainArena.Application;
using TrainArena.Contracts;
using TrainArena.Data;
using TrainArena.Data.Entities;
using TrainArena.Game;
using TrainArena.Game.PowerUps;
using TrainArena.Images;
using TrainArena.Import;

namespace TrainArena.Tests;

/// <summary>Schätzen: Zahl mit Toleranz, eigener Typ neben dem exakten Freitext.</summary>
public class EstimateGameTests
{
    private static readonly DateTimeOffset Start = new(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);

    private static QuizQuestion EstimateQ(double target = 62, double tolerance = 2, string? unit = "Hosts") => new()
    {
        Text = "Wie viele nutzbare Hosts hat ein /26-Netz?",
        Options = [],
        CorrectIndex = -1,
        CorrectIndexes = [],
        Kind = QuestionKind.Estimate,
        EstimateTarget = target,
        EstimateTolerance = tolerance,
        EstimateUnit = unit,
        TimeLimitSeconds = 20,
    };

    private static QuizQuestion TextQ() => new()
    {
        Text = "Ausgabe?",
        Options = ["62"],
        CorrectIndex = 0,
        CorrectIndexes = [0],
        Kind = QuestionKind.Text,
        TimeLimitSeconds = 20,
    };

    [Fact]
    public void Estimate_inside_band_is_correct_including_the_edge()
    {
        var q = EstimateQ();
        Assert.True(AnswerGrading.Grade(q, PlayerAnswer.Estimate(62)).Value);
        Assert.True(AnswerGrading.Grade(q, PlayerAnswer.Estimate(60)).Value);
        Assert.True(AnswerGrading.Grade(q, PlayerAnswer.Estimate(64)).Value);
    }

    [Fact]
    public void Estimate_outside_band_is_wrong()
    {
        Assert.False(AnswerGrading.Grade(EstimateQ(), PlayerAnswer.Estimate(59.9)).Value);
        Assert.False(AnswerGrading.Grade(EstimateQ(tolerance: 0), PlayerAnswer.Estimate(62.1)).Value);
    }

    [Fact]
    public void Estimate_rejects_text_choices_and_non_finite_numbers()
    {
        var q = EstimateQ();
        Assert.Equal(GameError.InvalidOption, AnswerGrading.Grade(q, PlayerAnswer.Typed("62")).Error);
        Assert.Equal(GameError.InvalidOption, AnswerGrading.Grade(q, PlayerAnswer.Choice(0)).Error);
        Assert.Equal(GameError.InvalidOption, AnswerGrading.Grade(q, PlayerAnswer.Estimate(double.NaN)).Error);
        Assert.Equal(GameError.InvalidOption, AnswerGrading.Grade(q, new PlayerAnswer([])).Error);
    }

    [Fact]
    public void Free_text_stays_an_exact_string()
    {
        var q = TextQ();
        Assert.True(AnswerGrading.Grade(q, PlayerAnswer.Typed("62")).Value);
        Assert.False(AnswerGrading.Grade(q, PlayerAnswer.Typed("62.0")).Value);
        Assert.Equal(GameError.InvalidOption, AnswerGrading.Grade(q, PlayerAnswer.Estimate(62)).Error);
    }

    [Fact]
    public void Closest_lists_every_player_with_the_smallest_distance()
    {
        var closest = AnswerGrading.Closest(EstimateQ(), new Dictionary<string, PlayerAnswer>
        {
            ["Ada"] = PlayerAnswer.Estimate(61),
            ["Bob"] = PlayerAnswer.Estimate(70),
            ["Cara"] = PlayerAnswer.Estimate(63),
        });

        Assert.Equal(["Ada", "Cara"], closest.Select(c => c.Nickname));
        Assert.All(closest, c => Assert.Equal(1, c.Distance));
    }

    [Fact]
    public void Estimate_round_scores_like_other_types_and_reveals_target_and_closest()
    {
        var s = new GameSession("EST001", "host", Guid.NewGuid());
        s.TryJoin("Ada", "p1");
        s.TryJoin("Bob", "p2");
        s.SetQuestions([EstimateQ()]);
        Assert.True(s.StartQuestion(s.PeekNextQuestion()!, Start).IsOk);

        var ada = s.SubmitAnswer("p1", PlayerAnswer.Estimate(61), Start.AddSeconds(1));
        var bob = s.SubmitAnswer("p2", PlayerAnswer.Estimate(80), Start.AddSeconds(2));
        Assert.True(ada.Value > 0);
        Assert.Equal(0, bob.Value);

        var closed = s.CloseQuestion()!;
        Assert.Equal(QuestionKind.Estimate, closed.Kind);
        Assert.Equal(62, closed.EstimateTarget);
        Assert.Equal(2, closed.EstimateTolerance);
        Assert.Equal("Hosts", closed.EstimateUnit);
        Assert.Equal("Ada", Assert.Single(closed.Closest!).Nickname);

        var review = Assert.Single(s.Review);
        Assert.Equal(1, review.CorrectCount);
        Assert.Equal("Ada", Assert.Single(review.Closest).Nickname);
    }

    [Fact]
    public void Estimate_exam_awards_ihk_points_only_when_inside_the_band()
    {
        var s = new GameSession("ESTEX1", "host", Guid.NewGuid(), mode: GameMode.Exam);
        s.TryJoin("Ada", "p1");
        s.TryJoin("Bob", "p2");
        s.SetQuestions([EstimateQ()]);
        Assert.True(s.StartQuestion(s.PeekNextQuestion()!, Start).IsOk);
        s.SubmitAnswer("p1", PlayerAnswer.Estimate(62), Start.AddSeconds(1));
        s.SubmitAnswer("p2", PlayerAnswer.Estimate(10), Start.AddSeconds(1));
        s.CloseQuestion();
        Assert.True(s.TryFinish().IsOk);

        var results = s.GetIhkResults();
        Assert.Equal(100, results.Single(r => r.Nickname == "Ada").Points);
        Assert.Equal(0, results.Single(r => r.Nickname == "Bob").Points);
    }

    [Fact]
    public void Estimate_race_scores_and_reveals_the_target()
    {
        var s = new GameSession("ESTR01", "host", Guid.NewGuid(), mode: GameMode.Race);
        s.TryJoin("Ada", "p1");
        s.SetQuestions([EstimateQ()]);
        Assert.True(s.StartRace(Start).IsOk);

        var result = s.SubmitRaceAnswer("Ada", PlayerAnswer.Estimate(63), Start.AddSeconds(1)).Value;
        Assert.True(result.Correct);
        var ended = GameMessageMapper.ToQuestionEnded(result);
        Assert.Equal("estimate", ended.Kind);
        Assert.Equal(62, ended.Target);
        Assert.Equal(2, ended.Tolerance);
    }

    [Fact]
    public void FiftyFifty_not_for_estimate()
    {
        var s = new GameSession("ESTFF1", "host", Guid.NewGuid(), PowerUpRoomConfig.CreateDefault());
        s.TryJoin("Ada", "p1");
        s.StartQuestion(EstimateQ(), Start);
        var (_, err, _) = s.TryUsePowerUp("p1", PowerUpId.FiftyFifty);
        Assert.Equal(GameError.FiftyFiftyNotForKind, err);
    }

    [Fact]
    public void QuestionStarted_hides_the_target_and_may_show_the_unit()
    {
        var s = new GameSession("ESTHID", "host", Guid.NewGuid());
        s.TryJoin("Ada", "p1");
        s.SetQuestions([EstimateQ()]);
        s.StartQuestion(s.PeekNextQuestion()!, Start);

        var started = GameMessageMapper.ToQuestionStarted(s.GetActiveQuestion()!);
        Assert.Equal("estimate", started.Kind);
        Assert.Empty(started.Options);
        Assert.Equal("Hosts", started.Unit);
    }

    [Fact]
    public void Validation_requires_target_and_non_negative_tolerance()
    {
        Assert.Null(QuizRules.ValidateQuestion("Q", [], 0, QuestionDisplayKind.Estimate, estimateTarget: 62, estimateTolerance: 0));
        Assert.NotNull(QuizRules.ValidateQuestion("Q", [], 0, QuestionDisplayKind.Estimate, estimateTarget: 62, estimateTolerance: -1));
        Assert.NotNull(QuizRules.ValidateQuestion("Q", [], 0, QuestionDisplayKind.Estimate));
        Assert.True(QuizRules.TryParseNumber("1,5", out var comma));
        Assert.Equal(1.5, comma);
    }

    [Fact]
    public void Json_and_csv_import_read_estimate_questions()
    {
        var json = QuizJsonImport.Parse("""
            [{ "text": "Hosts?", "displayKind": "schaetzen", "target": 62, "tolerance": 2, "unit": "Hosts" }]
            """);
        Assert.Empty(json.Errors);
        Assert.Equal(QuestionDisplayKind.Estimate, Assert.Single(json.Questions).Draft.DisplayKind);
        Assert.Equal(62, json.Questions[0].Draft.EstimateTarget);
        Assert.Equal(2, json.Questions[0].Draft.EstimateTolerance);

        var csv = QuizImport.Parse("""
            Question,OptionA,OptionB,OptionC,OptionD,Correct,Typ
            Hosts?,62,2,Hosts,,,estimate
            """);
        Assert.Empty(csv.Errors);
        Assert.Equal(62, Assert.Single(csv.Questions).Draft.EstimateTarget);

        var named = QuizImport.Parse("""
            Question,OptionA,OptionB,OptionC,OptionD,Correct,Typ,Zielwert,Toleranz,Einheit
            Hosts?,,,,,,"estimate","1,5","0,5",kB
            """);
        Assert.Empty(named.Errors);
        Assert.Equal(1.5, named.Questions[0].Draft.EstimateTarget);
        Assert.Equal(0.5, named.Questions[0].Draft.EstimateTolerance);
        Assert.Equal("kB", named.Questions[0].Draft.EstimateUnit);
    }

    [Fact]
    public async Task Editor_saves_estimate_and_export_round_trips()
    {
        var root = Path.Combine(Path.GetTempPath(), $"ta-estimate-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={Path.Combine(root, "t.db")}").Options;
            await using var db = new AppDbContext(options);
            await db.Database.MigrateAsync();
            var service = new QuizEditorService(db, new QuestionImageStore(root), NullLogger<QuizEditorService>.Instance);
            var (quizId, _) = await service.CreateQuizAsync("Schätzen");
            var add = await service.AddQuestionAsync(quizId!.Value,
                new QuestionInput("Hosts?", "Estimate", [null, null, null, null, null, null], 0, 20,
                    EstimateTarget: "62", EstimateTolerance: "2", EstimateUnit: "Hosts"), null);
            Assert.Null(add.Error);

            var stored = Assert.Single((await service.LoadQuizAsync(quizId.Value))!.Questions);
            Assert.Equal(QuestionDisplayKind.Estimate, stored.DisplayKind);
            Assert.Equal(62, stored.EstimateTarget);
            Assert.Equal("Hosts", stored.EstimateUnit);

            var live = QuizQuestionMapper.FromEntity(stored);
            Assert.Equal(QuestionKind.Estimate, live.Kind);
            Assert.Empty(live.Options);

            var export = await service.ExportQuizAsync(quizId.Value);
            Assert.Contains("\"target\": 62", export!.Value.Json, StringComparison.Ordinal);
            var (copyId, _) = await service.CreateQuizAsync("Kopie");
            Assert.Null((await service.ImportAsync(copyId!.Value, "x.json", export.Value.Json)).Error);
            var copy = Assert.Single((await service.LoadQuizAsync(copyId.Value))!.Questions);
            Assert.Equal(2, copy.EstimateTolerance);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(root, recursive: true);
        }
    }
}

public class EstimateHubTests : IClassFixture<TrainArenaWebAppFactory>
{
    private readonly TrainArenaWebAppFactory _factory;

    public EstimateHubTests(TrainArenaWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task SubmitEstimate_over_signalr_is_accepted_and_reveal_shows_the_target()
    {
        var quizId = await _factory.SeedQuizAsync(new Question
        {
            Text = "Hosts?",
            DisplayKind = QuestionDisplayKind.Estimate,
            EstimateTarget = 62,
            EstimateTolerance = 2,
            EstimateUnit = "Hosts",
            TimeLimitSeconds = 20,
        });

        await using var host = await _factory.ConnectAsync();
        await using var player = await _factory.ConnectAsync();
        var created = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync("CreateRoom", quizId, null, null, null, null);
        var room = await created;
        await player.InvokeAsync("JoinRoom", room.Code, "Ada");

        var started = player.WaitFor<QuestionStartedMessage>("QuestionStarted");
        var ended = player.WaitFor<QuestionEndedMessage>("QuestionEnded");
        var board = player.WaitFor<LeaderboardMessage>("Leaderboard");
        await host.InvokeAsync("StartGame");
        var question = await started;
        Assert.Equal("estimate", question.Kind);
        Assert.Empty(question.Options);
        Assert.Equal("Hosts", question.Unit);

        await player.InvokeAsync("SubmitEstimate", 61d, null);
        Assert.Equal(AnswerOutcomes.Correct, Assert.Single((await board).Entries).Outcome);
        var reveal = await ended;
        Assert.Equal(62, reveal.Target);
        Assert.Equal("Ada", Assert.Single(reveal.Closest!).Nickname);
    }
}
