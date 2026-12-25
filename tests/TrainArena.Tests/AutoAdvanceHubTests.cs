using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrainArena.Application;
using TrainArena.Contracts;
using TrainArena.Data;
using TrainArena.Data.Entities;
using TrainArena.Game;

namespace TrainArena.Tests;

public class AutoAdvanceHubTests : IClassFixture<FakeClockWebAppFactory>
{
    /// <summary>Real time to let timer callbacks that the fake clock released deliver their messages.</summary>
    private readonly FakeClockWebAppFactory _factory;

    public AutoAdvanceHubTests(FakeClockWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Leaderboard_WithAutoAdvanceEnabled_BroadcastsScheduled()
    {
        var quizId = await SeedSingleQuestionQuizAsync();

        await using var host = await _factory.ConnectAsync();
        await using var player = await _factory.ConnectAsync();

        var roomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync(
            "CreateRoom",
            quizId,
            null,
            new AutoAdvanceConfigDto(true, 3),
            null,
            null);
        var room = await roomCreated;

        await player.InvokeAsync("JoinRoom", room.Code, "Azubi1");

        var q1 = player.WaitFor<QuestionStartedMessage>("QuestionStarted");
        var scheduled = player.WaitFor<AutoAdvanceScheduledMessage>("AutoAdvanceScheduled");
        var board = player.WaitFor<LeaderboardMessage>("Leaderboard");

        await host.InvokeAsync("StartGame");
        await q1;
        await player.InvokeAsync("SubmitAnswer", 0, null);
        await board;

        var plan = await scheduled;
        Assert.True(plan.AdvancesAtUtc > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Leaderboard_AutoAdvanceEnabled_FiresNextQuestionAfterDelay()
    {
        var quizId = await SeedTwoQuestionQuizAsync();

        await using var host = await _factory.ConnectAsync();
        await using var player = await _factory.ConnectAsync();

        var roomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync(
            "CreateRoom",
            quizId,
            null,
            new AutoAdvanceConfigDto(true, 3),
            null,
            null);
        var room = await roomCreated;

        await player.InvokeAsync("JoinRoom", room.Code, "Azubi1");

        var q1 = player.WaitFor<QuestionStartedMessage>("QuestionStarted");
        var scheduled = player.WaitFor<AutoAdvanceScheduledMessage>("AutoAdvanceScheduled");
        var board1 = player.WaitFor<LeaderboardMessage>("Leaderboard");

        await host.InvokeAsync("StartGame");
        await q1;
        await player.InvokeAsync("SubmitAnswer", 0, null);
        await board1;
        await scheduled;

        var q2 = player.WaitFor<QuestionStartedMessage>("QuestionStarted");
        _factory.Clock.Advance(RoundFlow.RevealBeat + TimeSpan.FromSeconds(3));

        var second = await q2;
        Assert.Equal(1, second.Index);
    }

    [Fact]
    public async Task Leaderboard_WithAutoAdvanceDisabled_DoesNotBroadcastScheduled()
    {
        var quizId = await SeedTwoQuestionQuizAsync();

        await using var host = await _factory.ConnectAsync();
        await using var player = await _factory.ConnectAsync();

        var roomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync("CreateRoom", quizId, null, null, null, null);
        var room = await roomCreated;

        await player.InvokeAsync("JoinRoom", room.Code, "Azubi1");

        var q1 = player.WaitFor<QuestionStartedMessage>("QuestionStarted");
        var board1 = player.WaitFor<LeaderboardMessage>("Leaderboard");

        await host.InvokeAsync("StartGame");
        await q1;
        await player.InvokeAsync("SubmitAnswer", 0, null);
        await board1;

        AssertStaysOn(room.Code, GamePhase.Leaderboard, questionIndex: 0);
    }

    [Fact]
    public async Task HostNextQuestion_BeforeAutoAdvanceFire_CancelsAndDoesNotDoubleAdvance()
    {
        var quizId = await SeedTwoQuestionQuizAsync();

        await using var host = await _factory.ConnectAsync();
        await using var player = await _factory.ConnectAsync();

        var roomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync(
            "CreateRoom",
            quizId,
            null,
            new AutoAdvanceConfigDto(true, 3),
            null,
            null);
        var room = await roomCreated;

        await player.InvokeAsync("JoinRoom", room.Code, "Azubi1");

        var q1 = player.WaitFor<QuestionStartedMessage>("QuestionStarted");
        var scheduled = player.WaitFor<AutoAdvanceScheduledMessage>("AutoAdvanceScheduled");
        var board1 = player.WaitFor<LeaderboardMessage>("Leaderboard");

        await host.InvokeAsync("StartGame");
        await q1;
        await player.InvokeAsync("SubmitAnswer", 0, null);
        await board1;
        await scheduled;

        var cancelled = player.WaitFor<AutoAdvanceCancelledMessage>("AutoAdvanceCancelled");
        var q2 = player.WaitFor<QuestionStartedMessage>("QuestionStarted");

        await host.InvokeAsync("NextQuestion");
        await cancelled;
        var second = await q2;
        Assert.Equal(1, second.Index);

        AssertStaysOn(room.Code, GamePhase.QuestionActive, questionIndex: 1);
    }

    [Fact]
    public async Task HostDisconnect_CancelsPendingAutoAdvance()
    {
        var quizId = await SeedTwoQuestionQuizAsync();

        var host = await _factory.ConnectAsync();
        await using var player = await _factory.ConnectAsync();

        var roomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync(
            "CreateRoom",
            quizId,
            null,
            new AutoAdvanceConfigDto(true, 3),
            null,
            null);
        var room = await roomCreated;

        await player.InvokeAsync("JoinRoom", room.Code, "Azubi1");

        var q1 = player.WaitFor<QuestionStartedMessage>("QuestionStarted");
        var scheduled = player.WaitFor<AutoAdvanceScheduledMessage>("AutoAdvanceScheduled");
        var board1 = player.WaitFor<LeaderboardMessage>("Leaderboard");

        await host.InvokeAsync("StartGame");
        await q1;
        await player.InvokeAsync("SubmitAnswer", 0, null);
        await board1;
        await scheduled;

        var cancelled = player.WaitFor<AutoAdvanceCancelledMessage>("AutoAdvanceCancelled");
        await host.StopAsync();
        await host.DisposeAsync();
        await cancelled;

        AssertStaysOn(room.Code, GamePhase.Leaderboard, questionIndex: 0);
    }

    [Fact]
    public async Task CreateRoom_InvalidAutoAdvanceDelay_EmitsJoinError()
    {
        await using var host = await _factory.ConnectAsync();

        var joinError = host.WaitFor<JoinErrorMessage>("JoinError");
        await host.InvokeAsync(
            "CreateRoom",
            SeedData.AusbildungBasicsQuizId,
            null,
            new AutoAdvanceConfigDto(true, 7),
            null,
            null);

        var err = await joinError;
        Assert.Contains("3", err.Error);
    }

    /// <summary>No auto-advance timer is left, so the clock alone can never move the room on.</summary>
    private void AssertStaysOn(string code, GamePhase phase, int questionIndex)
    {
        Assert.False(_factory.Services.GetRequiredService<RoomScheduler>().CancelAutoAdvance(code));
        Assert.True(_factory.Services.GetRequiredService<GameSessionStore>().TryGet(code, out var session));
        Assert.Equal((phase, questionIndex), (session.Phase, session.QuestionIndex));
    }

    private async Task<Guid> SeedSingleQuestionQuizAsync()
    {
        return await _factory.SeedQuizAsync(
            new Question
            {
                Text = "Only?",
                Option0 = "A",
                Option1 = "B",
                Option2 = "C",
                Option3 = "D",
                CorrectIndex = 0,
                TimeLimitSeconds = 30,
            });
    }

    private async Task<Guid> SeedTwoQuestionQuizAsync()
    {
        return await _factory.SeedQuizAsync(
            new Question
            {
                Text = "First?",
                Option0 = "A",
                Option1 = "B",
                Option2 = "C",
                Option3 = "D",
                CorrectIndex = 0,
                TimeLimitSeconds = 30,
            },
            new Question
            {
                Text = "Second?",
                Option0 = "A",
                Option1 = "B",
                Option2 = "C",
                Option3 = "D",
                CorrectIndex = 1,
                TimeLimitSeconds = 30,
            });
    }
}
