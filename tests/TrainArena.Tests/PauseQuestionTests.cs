using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using TrainArena.Contracts;
using TrainArena.Data;
using TrainArena.Data.Entities;
using TrainArena.Game;

namespace TrainArena.Tests;

/// <summary>The host can pause a running question; the clock and the speed bonus ignore the pause.</summary>
public class PauseQuestionTests
{
    private static (GameSession Session, DateTimeOffset T0) Running()
    {
        var t0 = DateTimeOffset.UtcNow;
        var s = new GameSession("ABC123", "host", Guid.NewGuid());
        s.TryJoin("Ada", "p1");
        var q = new QuizQuestion { Text = "Q?", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20 };
        s.SetQuestions([q]);
        Assert.True(s.StartQuestion(q, t0).ok);
        return (s, t0);
    }

    [Fact]
    public void Pause_StopsClock_AndRejectsAnswers()
    {
        var (s, t0) = Running();
        var (ok, _, remaining) = s.TryPauseQuestion("host", t0.AddSeconds(5));
        Assert.True(ok);
        Assert.Equal(TimeSpan.FromSeconds(15), remaining);
        Assert.Equal(TimeSpan.FromSeconds(15), s.PausedRemaining);

        var (answered, error, _) = s.SubmitAnswer("p1", 0, t0.AddSeconds(6));
        Assert.False(answered);
        Assert.Equal(GameError.QuestionPaused, error);

        // Long after the original end the question is still open.
        Assert.Null(s.CloseQuestionIfDue(t0.AddMinutes(5)));
    }

    [Fact]
    public void Resume_ShiftsWindow_SoPauseDoesNotCostTimeOrPoints()
    {
        var (paused, t0) = Running();
        Assert.True(paused.TryPauseQuestion("host", t0.AddSeconds(5)).ok);
        var (ok, _, active) = paused.TryResumeQuestion("host", t0.AddSeconds(65));
        Assert.True(ok);
        Assert.Equal(t0.AddSeconds(60), active!.StartedAtUtc);
        Assert.Equal(t0.AddSeconds(80), active.EndsAtUtc);
        var pausedPoints = paused.SubmitAnswer("p1", 0, t0.AddSeconds(67)).points;

        var (plain, t1) = Running();
        var plainPoints = plain.SubmitAnswer("p1", 0, t1.AddSeconds(7)).points;
        Assert.Equal(plainPoints, pausedPoints);
    }

    [Fact]
    public void Pause_OnlyHost_AndOnlyWhileRunning()
    {
        var (s, t0) = Running();
        Assert.Equal(GameError.HostOnly, s.TryPauseQuestion("p1", t0).error);
        Assert.Equal(GameError.PauseNotPossible, s.TryResumeQuestion("host", t0).error);
        Assert.True(s.TryPauseQuestion("host", t0).ok);
        Assert.Equal(GameError.PauseNotPossible, s.TryPauseQuestion("host", t0).error);
    }
}

public class PauseQuestionHubTests : IClassFixture<FakeClockWebAppFactory>
{
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(300);
    private readonly FakeClockWebAppFactory _factory;

    public PauseQuestionHubTests(FakeClockWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task PausedQuestion_DoesNotEndUntilResumed()
    {
        var quizId = await SeedQuizAsync();
        await using var host = await ConnectAsync();
        await using var player = await ConnectAsync();

        var created = WaitFor<RoomCreatedMessage>(host, "RoomCreated");
        await host.InvokeAsync("CreateRoom", quizId, null, null, null, null);
        var room = await created;
        await player.InvokeAsync("JoinRoom", room.Code, "Ada");

        var started = WaitFor<QuestionStartedMessage>(player, "QuestionStarted");
        await host.InvokeAsync("StartGame");
        await started;

        var paused = WaitFor<QuestionPausedMessage>(player, "QuestionPaused");
        await host.InvokeAsync("PauseQuestion");
        Assert.InRange((await paused).RemainingMs, 19_000, 20_000);

        var ended = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        player.On<JsonElement>("QuestionEnded", _ => ended.TrySetResult(true));
        _factory.Clock.Advance(TimeSpan.FromSeconds(60));
        await Task.Delay(Settle);
        Assert.False(ended.Task.IsCompleted);

        var resumed = WaitFor<QuestionResumedMessage>(player, "QuestionResumed");
        await host.InvokeAsync("ResumeQuestion");
        var window = await resumed;
        Assert.InRange((window.EndsAtUtc - _factory.Clock.GetUtcNow()).TotalSeconds, 19, 21);

        _factory.Clock.Advance(TimeSpan.FromSeconds(21));
        Assert.True(await ended.Task.WaitAsync(TimeSpan.FromSeconds(8)));
    }

    private async Task<Guid> SeedQuizAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = Guid.NewGuid();
        db.Quizzes.Add(new Quiz
        {
            Id = id,
            Title = "Pause",
            Questions =
            [
                new Question { Id = Guid.NewGuid(), QuizId = id, Text = "Q?", Option0 = "a", Option1 = "b", CorrectIndex = 0, TimeLimitSeconds = 20 },
            ],
        });
        await db.SaveChangesAsync();
        return id;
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
        connection.On<JsonElement>(method, payload =>
        {
            var value = payload.Deserialize<T>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (value is not null)
            {
                tcs.TrySetResult(value);
            }
        });
        return tcs.Task.WaitAsync(TimeSpan.FromSeconds(8));
    }
}
