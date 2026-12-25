using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrainArena.Contracts;
using TrainArena.Data;
using TrainArena.Data.Entities;
using TrainArena.Game;
using TrainArena.Game.PowerUps;

namespace TrainArena.Tests;

public class ExamModeSessionTests
{
    [Fact]
    public void ExamMode_DisablesPowerUps_AndScoresIhkWeights()
    {
        var cfg = PowerUpRoomConfig.CreateDefault();
        cfg = cfg with { Enabled = true };
        var s = new GameSession("EXAM01", "host", Guid.NewGuid(), cfg, mode: GameMode.Exam);
        Assert.False(s.PowerUpConfig.Enabled);
        Assert.True(s.ExamMode);

        s.TryJoin("Ada", "p1");
        var q0 = new QuizQuestion
        {
            Text = "Q0",
            Options = ["a", "b"],
            CorrectIndex = 0,
            TimeLimitSeconds = 20,
            Points = 1,
            Explanation = "hidden mid-exam",
            Tags = ["sql"],
        };
        var q1 = new QuizQuestion
        {
            Text = "Q1",
            Options = ["a", "b"],
            CorrectIndex = 1,
            TimeLimitSeconds = 20,
            Points = 3,
        };
        s.SetQuestions([q0, q1]);

        Assert.True(s.StartQuestion(q0, DateTimeOffset.UtcNow).IsOk);
        var (ok, _, points) = s.SubmitAnswer("p1", 0, DateTimeOffset.UtcNow);
        Assert.True(ok);
        Assert.Equal(25, points);
        Assert.NotNull(s.CloseQuestion());
        Assert.Equal("hidden mid-exam", s.Review[0].Explanation);
        Assert.Equal(["sql"], s.Review[0].Tags);
        Assert.Equal(25, s.Review[0].IhkPoints);

        Assert.True(s.StartQuestion(q1, DateTimeOffset.UtcNow).IsOk);
        s.SubmitAnswer("p1", 0, DateTimeOffset.UtcNow); // wrong
        Assert.NotNull(s.CloseQuestion());

        Assert.Equal(75, s.Review[1].IhkPoints);

        var ihk = s.GetIhkResults();
        Assert.Single(ihk);
        Assert.Equal(25, ihk[0].Points);
        Assert.Equal(6, ihk[0].Grade);
        Assert.False(ihk[0].Passed);
    }

    [Fact]
    public void ExamMode_NoSpeedBonus()
    {
        var s = new GameSession("EXAM02", "host", Guid.NewGuid(), mode: GameMode.Exam);
        s.TryJoin("Bob", "p1");
        var q = new QuizQuestion
        {
            Text = "Q",
            Options = ["a", "b"],
            CorrectIndex = 0,
            TimeLimitSeconds = 20,
            Points = 0,
        };
        s.SetQuestions([q]);
        var start = DateTimeOffset.UtcNow;
        Assert.True(s.StartQuestion(q, start).IsOk);
        var late = start.AddSeconds(18);
        var (_, _, points) = s.SubmitAnswer("p1", 0, late);
        Assert.Equal(100, points);
    }
}

public class ExamModeHubTests : IClassFixture<TrainArenaWebAppFactory>
{
    private readonly TrainArenaWebAppFactory _factory;

    public ExamModeHubTests(TrainArenaWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task ExamMode_GameFinished_IncludesIhkResults_NoMidExplanation()
    {
        var quizId = await SeedExamQuizAsync();

        await using var host = await _factory.ConnectAsync();
        await using var player = await _factory.ConnectAsync();

        var roomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync(
            "CreateRoom",
            quizId,
            null,
            null,
            new ExamConfigDto(true, ["sql"]),
            null);
        var room = await roomCreated;

        var joined = host.WaitFor<LobbyStateMessage>("LobbyState");
        await player.InvokeAsync("JoinRoom", room.Code, "Prüfling");
        await joined;

        var q1 = player.WaitFor<QuestionStartedMessage>("QuestionStarted");
        var a1 = player.WaitFor<AnswerAcceptedMessage>("AnswerAccepted");
        var end1 = player.WaitFor<QuestionEndedMessage>("QuestionEnded");
        var board1 = player.WaitFor<LeaderboardMessage>("Leaderboard");

        await host.InvokeAsync("StartGame");
        var first = await q1;
        Assert.Equal(0, first.Index);
        Assert.Equal(1, first.TotalQuestions); // tag filter kept only sql question

        await player.InvokeAsync("SubmitAnswer", 0, null);
        Assert.True((await a1).Ok);
        var ended = await end1;
        Assert.Null(ended.Explanation); // exam: no mid-round explanation
        Assert.True((await board1).ShowRanking); // no podium in an exam

        var finished = player.WaitFor<GameFinishedMessage>("GameFinished");
        await host.InvokeAsync("NextQuestion");
        var done = await finished;

        Assert.True(done.ExamMode);
        Assert.NotNull(done.IhkResults);
        Assert.Single(done.IhkResults!);
        Assert.Equal(100, done.IhkResults![0].Points);
        Assert.Equal(1, done.IhkResults[0].Grade);
        Assert.True(done.IhkResults[0].Passed);
        Assert.Single(done.Review);
        Assert.Equal("SQL erklärt", done.Review[0].Explanation);
        Assert.Contains("sql", done.Review[0].Tags!);
    }

    [Fact]
    public async Task TagsApi_ReturnsDistinctNormalizedTags()
    {
        var quizId = await SeedExamQuizAsync();
        var client = _factory.CreateClient();
        var res = await client.GetAsync($"/api/quizzes/{quizId}/tags");
        res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        var tags = doc.RootElement.GetProperty("tags").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.Contains("sql", tags);
        Assert.Contains("netzwerk", tags);
    }

    private async Task<Guid> SeedExamQuizAsync()
    {
        return await _factory.SeedQuizAsync(
            new Question
            {
                Text = "SQL?",
                Option0 = "Ja",
                Option1 = "Nein",
                CorrectIndex = 0,
                TimeLimitSeconds = 30,
                Tags = "sql",
                Explanation = "SQL erklärt",
                Points = 2,
            },
            new Question
            {
                Text = "Netz?",
                Option0 = "Ja",
                Option1 = "Nein",
                CorrectIndex = 0,
                TimeLimitSeconds = 30,
                Tags = "netzwerk",
                Explanation = "Netz erklärt",
                Points = 2,
            });
    }
}
