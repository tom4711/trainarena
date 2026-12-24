using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using TrainArena.Contracts;
using TrainArena.Game;

namespace TrainArena.Tests;

/// <summary>A question closes when the last player without an answer leaves (#96).</summary>
public class PlayerLeavesQuestionTests
{
    private static (GameSession Session, DateTimeOffset T0) Running(params string[] players)
    {
        var t0 = DateTimeOffset.UtcNow;
        var s = new GameSession("ABC123", "host", Guid.NewGuid());
        foreach (var p in players)
        {
            Assert.True(s.TryJoin(p, p).ok);
        }

        var q = new QuizQuestion { Text = "Q?", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20 };
        s.SetQuestions([q]);
        Assert.True(s.StartQuestion(q, t0).ok);
        return (s, t0);
    }

    [Fact]
    public void LastOpenPlayerLeaves_QuestionIsDue()
    {
        var (s, t0) = Running("Ada", "Bob");
        Assert.True(s.SubmitAnswer("Ada", 0, t0).ok);
        Assert.Null(s.CloseQuestionIfDue(t0));
        s.MarkDisconnected("Bob");
        Assert.NotNull(s.CloseQuestionIfDue(t0));
    }

    [Fact]
    public void AnswerDuringGrace_WaitsForThePlayerWhoReloads()
    {
        var (s, t0) = Running("Ada", "Bob");
        s.MarkDisconnected("Bob", holdsQuestionUntil: t0.AddSeconds(3));
        Assert.True(s.SubmitAnswer("Ada", 0, t0.AddSeconds(1)).ok);
        Assert.Null(s.CloseQuestionIfDue(t0.AddSeconds(1)));

        Assert.True(s.TryRejoin("Bob", "Bob-2").ok);
        Assert.Null(s.CloseQuestionIfDue(t0.AddSeconds(4)));
        s.MarkDisconnected("Bob-2", holdsQuestionUntil: t0.AddSeconds(8));
        Assert.NotNull(s.CloseQuestionIfDue(t0.AddSeconds(5), graceIsOver: true));
    }

    [Fact]
    public void AnswerOfPlayerWhoLeft_DoesNotStandInForSomeoneStillThinking()
    {
        var (s, t0) = Running("Ada", "Bob", "Cem");
        Assert.True(s.SubmitAnswer("Ada", 0, t0).ok);
        Assert.True(s.SubmitAnswer("Bob", 0, t0).ok);
        s.MarkDisconnected("Ada");
        Assert.Null(s.CloseQuestionIfDue(t0)); // Cem is still answering
    }

    [Fact]
    public void NobodyConnected_ClockKeepsRunning()
    {
        var (s, t0) = Running("Ada", "Bob");
        Assert.True(s.SubmitAnswer("Ada", 0, t0).ok);
        s.MarkDisconnected("Ada");
        s.MarkDisconnected("Bob");
        Assert.Null(s.CloseQuestionIfDue(t0));
        Assert.NotNull(s.CloseQuestionIfDue(t0.AddSeconds(20)));
    }

    [Fact]
    public void Paused_PlayerLeaving_DoesNotCloseQuestion()
    {
        var (s, t0) = Running("Ada", "Bob");
        Assert.True(s.SubmitAnswer("Ada", 0, t0).ok);
        Assert.True(s.TryPauseQuestion("host", t0).ok);
        s.MarkDisconnected("Bob");
        Assert.Null(s.CloseQuestionIfDue(t0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Hub_LastOpenPlayerLeaves_ClosesAfterGrace_UnlessTheyComeBack(bool comesBack)
    {
        await using var factory = new FakeClockWebAppFactory();
        await using var host = await ConnectAsync(factory);
        await using var ada = await ConnectAsync(factory);
        var bob = await ConnectAsync(factory);
        var created = new TaskCompletionSource<RoomCreatedMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.On<RoomCreatedMessage>("RoomCreated", m => created.TrySetResult(m));
        host.On<QuestionEndedMessage>("QuestionEnded", _ => ended.TrySetResult());
        await host.InvokeAsync("CreateRoom", TrainArena.Data.SeedData.AusbildungBasicsQuizId, null, null, null, null);
        var code = (await created.Task.WaitAsync(TimeSpan.FromSeconds(8))).Code;
        await ada.InvokeAsync("JoinRoom", code, "Ada");
        await bob.InvokeAsync("JoinRoom", code, "Bob");
        await host.InvokeAsync("StartGame");
        await ada.InvokeAsync("SubmitAnswer", 0, null);

        Assert.True(factory.Services.GetRequiredService<GameSessionStore>().TryGet(code, out var session));
        await bob.DisposeAsync();
        await WaitUntilAsync(() => session.ConnectedPlayerCount == 1);
        await Task.Delay(200); // the grace timer starts right after the player was marked as gone
        Assert.Equal(GamePhase.QuestionActive, session.Phase);

        await using var bobAgain = await ConnectAsync(factory);
        if (comesBack)
        {
            await bobAgain.InvokeAsync("RejoinRoom", code, "Bob", null);
        }

        factory.Clock.Advance(RoomScheduler.DisconnectGrace);
        if (comesBack)
        {
            await Task.Delay(300);
            Assert.Equal(GamePhase.QuestionActive, session.Phase);
        }
        else
        {
            await ended.Task.WaitAsync(TimeSpan.FromSeconds(8));
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            await Task.Delay(20);
        }

        Assert.True(condition());
    }

    private static async Task<HubConnection> ConnectAsync(TrainArenaWebAppFactory factory)
    {
        var server = factory.Server;
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(server.BaseAddress, "/hubs/game"), o => o.HttpMessageHandlerFactory = _ => server.CreateHandler())
            .Build();
        await connection.StartAsync();
        return connection;
    }
}
