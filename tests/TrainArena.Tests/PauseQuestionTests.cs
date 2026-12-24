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
        Assert.True(s.StartQuestion(q, t0).IsOk);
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
        Assert.True(paused.TryPauseQuestion("host", t0.AddSeconds(5)).IsOk);
        var (ok, _, active) = paused.TryResumeQuestion("host", t0.AddSeconds(65));
        Assert.True(ok);
        Assert.Equal(t0.AddSeconds(60), active!.StartedAtUtc);
        Assert.Equal(t0.AddSeconds(80), active.EndsAtUtc);
        var pausedPoints = paused.SubmitAnswer("p1", 0, t0.AddSeconds(67)).Value;

        var (plain, t1) = Running();
        var plainPoints = plain.SubmitAnswer("p1", 0, t1.AddSeconds(7)).Value;
        Assert.Equal(plainPoints, pausedPoints);
    }

    [Fact]
    public void Pause_OnlyHost_AndOnlyWhileRunning()
    {
        var (s, t0) = Running();
        Assert.Equal(GameError.HostOnly, s.TryPauseQuestion("p1", t0).Error);
        Assert.Equal(GameError.PauseNotPossible, s.TryResumeQuestion("host", t0).Error);
        Assert.True(s.TryPauseQuestion("host", t0).IsOk);
        Assert.Equal(GameError.PauseNotPossible, s.TryPauseQuestion("host", t0).Error);
    }
}

public class PauseQuestionHubTests : IClassFixture<FakeClockWebAppFactory>
{
    private readonly FakeClockWebAppFactory _factory;

    public PauseQuestionHubTests(FakeClockWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task PausedQuestion_DoesNotEndUntilResumed()
    {
        var quizId = await SeedQuizAsync();
        await using var host = await _factory.ConnectAsync();
        await using var player = await _factory.ConnectAsync();

        var created = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync("CreateRoom", quizId, null, null, null, null);
        var room = await created;
        await player.InvokeAsync("JoinRoom", room.Code, "Ada");

        var started = player.WaitFor<QuestionStartedMessage>("QuestionStarted");
        await host.InvokeAsync("StartGame");
        await started;

        var paused = player.WaitFor<QuestionPausedMessage>("QuestionPaused");
        await host.InvokeAsync("PauseQuestion");
        Assert.InRange((await paused).RemainingMs, 19_000, 20_000);

        var ended = player.WaitFor<QuestionEndedMessage>("QuestionEnded", timeoutSeconds: 20);
        _factory.Clock.Advance(TimeSpan.FromSeconds(60));
        // No timer is left that could end the question, whatever the clock says.
        Assert.False(_factory.Services.GetRequiredService<RoomScheduler>().CancelRoundTimer(room.Code));
        Assert.False(ended.IsCompleted);

        var resumed = player.WaitFor<QuestionResumedMessage>("QuestionResumed");
        await host.InvokeAsync("ResumeQuestion");
        var window = await resumed;
        Assert.InRange((window.EndsAtUtc - _factory.Clock.GetUtcNow()).TotalSeconds, 19, 21);

        _factory.Clock.Advance(TimeSpan.FromSeconds(21));
        await ended;
    }

    private async Task<Guid> SeedQuizAsync()
    {
        return await _factory.SeedQuizAsync(new Question { Text = "Q?", Option0 = "a", Option1 = "b", CorrectIndex = 0, TimeLimitSeconds = 20 });
    }
}
