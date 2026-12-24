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
            Assert.True(s.TryJoin(p, p).IsOk);
        }

        var q = new QuizQuestion { Text = "Q?", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20 };
        s.SetQuestions([q]);
        Assert.True(s.StartQuestion(q, t0).IsOk);
        return (s, t0);
    }

    [Fact]
    public void LastOpenPlayerLeaves_QuestionIsDue()
    {
        var (s, t0) = Running("Ada", "Bob");
        Assert.True(s.SubmitAnswer("Ada", 0, t0).IsOk);
        Assert.Null(s.CloseQuestionIfDue(t0));
        s.MarkDisconnected("Bob");
        Assert.NotNull(s.CloseQuestionIfDue(t0));
    }

    [Fact]
    public void AnswerDuringGrace_WaitsForThePlayerWhoReloads()
    {
        var (s, t0) = Running("Ada", "Bob");
        s.MarkDisconnected("Bob", holdsQuestionUntil: t0.AddSeconds(3));
        Assert.True(s.SubmitAnswer("Ada", 0, t0.AddSeconds(1)).IsOk);
        Assert.Null(s.CloseQuestionIfDue(t0.AddSeconds(1)));

        Assert.True(s.TryRejoin("Bob", "Bob-2").IsOk);
        Assert.Null(s.CloseQuestionIfDue(t0.AddSeconds(4)));
        s.MarkDisconnected("Bob-2", holdsQuestionUntil: t0.AddSeconds(8));
        Assert.NotNull(s.CloseQuestionIfDue(t0.AddSeconds(5), graceIsOver: true));
    }

    [Fact]
    public void AnswerOfPlayerWhoLeft_DoesNotStandInForSomeoneStillThinking()
    {
        var (s, t0) = Running("Ada", "Bob", "Cem");
        Assert.True(s.SubmitAnswer("Ada", 0, t0).IsOk);
        Assert.True(s.SubmitAnswer("Bob", 0, t0).IsOk);
        s.MarkDisconnected("Ada");
        Assert.Null(s.CloseQuestionIfDue(t0)); // Cem is still answering
    }

    [Fact]
    public void NobodyConnected_ClockKeepsRunning()
    {
        var (s, t0) = Running("Ada", "Bob");
        Assert.True(s.SubmitAnswer("Ada", 0, t0).IsOk);
        s.MarkDisconnected("Ada");
        s.MarkDisconnected("Bob");
        Assert.Null(s.CloseQuestionIfDue(t0));
        Assert.NotNull(s.CloseQuestionIfDue(t0.AddSeconds(20)));
    }

    [Fact]
    public void Paused_PlayerLeaving_DoesNotCloseQuestion()
    {
        var (s, t0) = Running("Ada", "Bob");
        Assert.True(s.SubmitAnswer("Ada", 0, t0).IsOk);
        Assert.True(s.TryPauseQuestion("host", t0).IsOk);
        s.MarkDisconnected("Bob");
        Assert.Null(s.CloseQuestionIfDue(t0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Hub_LastOpenPlayerLeaves_ClosesAfterGrace_UnlessTheyComeBack(bool comesBack)
    {
        await using var factory = new FakeClockWebAppFactory();
        await using var host = await factory.ConnectAsync();
        await using var ada = await factory.ConnectAsync();
        var bob = await factory.ConnectAsync();
        var created = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync("CreateRoom", TrainArena.Data.SeedData.AusbildungBasicsQuizId, null, null, null, null);
        var code = (await created).Code;
        await ada.InvokeAsync("JoinRoom", code, "Ada");
        await bob.InvokeAsync("JoinRoom", code, "Bob");
        await host.InvokeAsync("StartGame");
        await ada.InvokeAsync("SubmitAnswer", 0, 0);

        Assert.True(factory.Services.GetRequiredService<GameSessionStore>().TryGet(code, out var session));
        var ended = host.WaitFor<QuestionEndedMessage>("QuestionEnded", timeoutSeconds: 20);
        // The server announces the missing player after it started the grace timer.
        var bobGone = host.WaitFor<LobbyStateMessage>("LobbyState", m => m.ConnectedCount == 1);
        await bob.DisposeAsync();
        await bobGone;
        Assert.Equal(GamePhase.QuestionActive, session.Phase);

        if (!comesBack)
        {
            factory.Clock.Advance(RoomScheduler.DisconnectGrace);
            await ended;
            return;
        }

        await using var bobAgain = await factory.ConnectAsync();
        await bobAgain.InvokeAsync("RejoinRoom", code, "Bob", null);
        factory.Clock.Advance(RoomScheduler.DisconnectGrace);
        var accepted = bobAgain.WaitFor<AnswerAcceptedMessage>("AnswerAccepted");
        await bobAgain.InvokeAsync("SubmitAnswer", 0, 0);
        Assert.True((await accepted).Ok);
        await ended;
    }
}
