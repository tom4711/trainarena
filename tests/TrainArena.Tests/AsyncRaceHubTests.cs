using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrainArena.Contracts;
using TrainArena.Data;
using TrainArena.Data.Entities;

namespace TrainArena.Tests;

public class AsyncRaceHubTests : IClassFixture<TrainArenaWebAppFactory>
{
    private readonly TrainArenaWebAppFactory _factory;

    public AsyncRaceHubTests(TrainArenaWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task StartGame_TwoPlayers_PerPlayerQuestions_AndScoreboardOnSubmit()
    {
        var quizId = await SeedMultiQuestionQuizAsync();

        await using var host = await _factory.ConnectAsync();
        await using var ada = await _factory.ConnectAsync();
        await using var bob = await _factory.ConnectAsync();

        var roomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync(
            "CreateRoom",
            quizId,
            null,
            null,
            null,
            new AsyncRaceConfigDto(true));
        var room = await roomCreated;

        var joinAda = host.WaitFor<PlayerJoinedMessage>("PlayerJoined");
        await ada.InvokeAsync("JoinRoom", room.Code, "Ada");
        await joinAda;
        var joinBob = host.WaitFor<PlayerJoinedMessage>("PlayerJoined");
        await bob.InvokeAsync("JoinRoom", room.Code, "Bob");
        await joinBob;

        var adaQ = ada.WaitFor<QuestionStartedMessage>("QuestionStarted");
        var bobQ = bob.WaitFor<QuestionStartedMessage>("QuestionStarted");
        var hostBoard = host.WaitFor<AsyncScoreboardMessage>("AsyncScoreboard");

        await host.InvokeAsync("StartGame");

        var adaFirst = await adaQ;
        var bobFirst = await bobQ;
        Assert.Equal(0, adaFirst.Index);
        Assert.Equal(0, bobFirst.Index);
        Assert.Equal(3, adaFirst.TotalQuestions);
        Assert.Equal(3, bobFirst.TotalQuestions);
        Assert.NotEmpty(adaFirst.Text);
        Assert.NotEmpty(bobFirst.Text);

        var board0 = await hostBoard;
        Assert.Equal(2, board0.Entries.Count);
        Assert.All(board0.Entries, e => Assert.Equal(0, e.AnsweredCount));

        var adaAccepted = ada.WaitFor<AnswerAcceptedMessage>("AnswerAccepted");
        var adaEnded = ada.WaitFor<QuestionEndedMessage>("QuestionEnded");
        var adaNext = ada.WaitFor<QuestionStartedMessage>("QuestionStarted");
        var boardAfter = host.WaitFor<AsyncScoreboardMessage>("AsyncScoreboard");

        await ada.InvokeAsync("SubmitAnswer", 0, 0);
        var accepted = await adaAccepted;
        Assert.True(accepted.Ok);
        await adaEnded;
        var adaSecond = await adaNext;
        Assert.Equal(1, adaSecond.Index);

        var board1 = await boardAfter;
        var adaEntry = board1.Entries.First(e =>
            string.Equals(e.Nickname, "Ada", StringComparison.OrdinalIgnoreCase));
        var bobEntry = board1.Entries.First(e =>
            string.Equals(e.Nickname, "Bob", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(1, adaEntry.AnsweredCount);
        Assert.Equal(0, bobEntry.AnsweredCount);
    }

    [Fact]
    public async Task CreateRoom_ExamAndAsyncRace_RejectsWithJoinError()
    {
        var quizId = await SeedMultiQuestionQuizAsync();
        await using var host = await _factory.ConnectAsync();
        var err = host.WaitFor<JoinErrorMessage>("JoinError");
        await host.InvokeAsync(
            "CreateRoom",
            quizId,
            null,
            null,
            new ExamConfigDto(true, null),
            new AsyncRaceConfigDto(true));
        var message = await err;
        Assert.Contains("nicht kombinierbar", message.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreateRoom_AutoAdvanceAndAsyncRace_RejectsWithJoinError()
    {
        var quizId = await SeedMultiQuestionQuizAsync();
        await using var host = await _factory.ConnectAsync();
        var err = host.WaitFor<JoinErrorMessage>("JoinError");
        await host.InvokeAsync(
            "CreateRoom",
            quizId,
            null,
            new AutoAdvanceConfigDto(true, 5),
            null,
            new AsyncRaceConfigDto(true));
        var message = await err;
        Assert.Contains("nicht kombinierbar", message.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AsyncTimeout_AdvancesPlayerAndUpdatesScoreboard()
    {
        var quizId = await SeedTwoQuestionShortLimitQuizAsync();

        await using var host = await _factory.ConnectAsync();
        await using var ada = await _factory.ConnectAsync();

        var roomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync(
            "CreateRoom",
            quizId,
            null,
            null,
            null,
            new AsyncRaceConfigDto(true));
        var room = await roomCreated;

        await ada.InvokeAsync("JoinRoom", room.Code, "Ada");

        var adaFirst = ada.WaitFor<QuestionStartedMessage>("QuestionStarted");
        var hostBoard0 = host.WaitFor<AsyncScoreboardMessage>("AsyncScoreboard");
        await host.InvokeAsync("StartGame");
        await adaFirst;
        await hostBoard0;

        var timedOut = ada.WaitFor<QuestionEndedMessage>("QuestionEnded", timeoutSeconds: 15);
        var nextQ = ada.WaitFor<QuestionStartedMessage>("QuestionStarted", timeoutSeconds: 15);
        var boardAfter = host.WaitFor<AsyncScoreboardMessage>("AsyncScoreboard", timeoutSeconds: 15);

        var ended = await timedOut;
        Assert.Equal(0, ended.Index);

        var second = await nextQ.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(1, second.Index);

        var board = await boardAfter.WaitAsync(TimeSpan.FromSeconds(2));
        var adaEntry = board.Entries.First(e =>
            string.Equals(e.Nickname, "Ada", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(1, adaEntry.AnsweredCount);
    }

    [Fact]
    public async Task AsyncTimeout_DisconnectedLastPlayerFinishesRace_BroadcastsGameFinished()
    {
        var quizId = await SeedSingleQuestionQuizAsync(timeLimitSeconds: 1);

        await using var host = await _factory.ConnectAsync();
        await using var ada = await _factory.ConnectAsync();
        await using var bob = await _factory.ConnectAsync();

        var roomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync(
            "CreateRoom",
            quizId,
            null,
            null,
            null,
            new AsyncRaceConfigDto(true));
        var room = await roomCreated;

        await ada.InvokeAsync("JoinRoom", room.Code, "Ada");
        await bob.InvokeAsync("JoinRoom", room.Code, "Bob");

        _ = ada.WaitFor<QuestionStartedMessage>("QuestionStarted");
        _ = bob.WaitFor<QuestionStartedMessage>("QuestionStarted");
        await host.InvokeAsync("StartGame");

        var adaEnded = ada.WaitFor<QuestionEndedMessage>("QuestionEnded");
        await ada.InvokeAsync("SubmitAnswer", 0, 0);
        await adaEnded;

        await bob.DisposeAsync();

        var finished = host.WaitFor<GameFinishedMessage>("GameFinished", timeoutSeconds: 15);
        var gameOver = await finished;
        Assert.Single(gameOver.Review);
        Assert.Equal("Only?", gameOver.Review[0].Text);
        Assert.Equal(1, gameOver.Review[0].AnsweredCount);
        Assert.Equal(2, gameOver.Review[0].PlayerCount);
        Assert.Equal(1, gameOver.Review[0].CorrectCount);
        Assert.Equal([1, 0], gameOver.Review[0].Counts);
        Assert.Equal(2, gameOver.Entries.Count);
    }

    [Fact]
    public async Task AsyncRace_LastPlayerFinishes_BroadcastsGameFinished()
    {
        var quizId = await SeedSingleQuestionQuizAsync();

        await using var host = await _factory.ConnectAsync();
        await using var ada = await _factory.ConnectAsync();
        await using var bob = await _factory.ConnectAsync();

        var roomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync(
            "CreateRoom",
            quizId,
            null,
            null,
            null,
            new AsyncRaceConfigDto(true));
        var room = await roomCreated;

        await ada.InvokeAsync("JoinRoom", room.Code, "Ada");
        await bob.InvokeAsync("JoinRoom", room.Code, "Bob");

        _ = ada.WaitFor<QuestionStartedMessage>("QuestionStarted");
        _ = bob.WaitFor<QuestionStartedMessage>("QuestionStarted");
        await host.InvokeAsync("StartGame");

        var finishCount = 0;
        host.On<JsonElement>("GameFinished", _ => finishCount++);
        var finished = host.WaitFor<GameFinishedMessage>("GameFinished");
        await ada.InvokeAsync("SubmitAnswer", 0, 0);
        await bob.InvokeAsync("SubmitAnswer", 0, 0);

        var gameOver = await finished;
        var rejected = host.WaitFor<JoinErrorMessage>("JoinError"); // later message, see WaitFor
        await host.InvokeAsync("StartGame");
        await rejected;
        Assert.Equal(1, finishCount);
        Assert.Single(gameOver.Review);
        Assert.Equal("Only?", gameOver.Review[0].Text);
        Assert.Equal(0, gameOver.Review[0].CorrectIndex);
        Assert.Equal(2, gameOver.Review[0].AnsweredCount);
        Assert.Equal(2, gameOver.Review[0].PlayerCount);
        Assert.Equal(2, gameOver.Review[0].CorrectCount);
        Assert.Equal([2, 0], gameOver.Review[0].Counts);
        Assert.Equal(2, gameOver.Entries.Count);
    }

    [Fact]
    public async Task StartGame_HostDoesNotReceiveQuestionStartedWithText()
    {
        var quizId = await SeedMultiQuestionQuizAsync();

        await using var host = await _factory.ConnectAsync();
        await using var ada = await _factory.ConnectAsync();

        var roomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync(
            "CreateRoom",
            quizId,
            null,
            null,
            null,
            new AsyncRaceConfigDto(true));
        var room = await roomCreated;

        await ada.InvokeAsync("JoinRoom", room.Code, "Ada");

        var hostQuestionStarted = 0;
        host.On<JsonElement>("QuestionStarted", _ => Interlocked.Increment(ref hostQuestionStarted));

        _ = ada.WaitFor<QuestionStartedMessage>("QuestionStarted");
        // Sent after the questions, so a question for the host would have arrived before it.
        var scoreboard = host.WaitFor<AsyncScoreboardMessage>("AsyncScoreboard");
        await host.InvokeAsync("StartGame");
        await scoreboard;

        Assert.Equal(0, hostQuestionStarted);
    }

    [Fact]
    public async Task RejoinHost_DuringAsyncRace_ReceivesScoreboard()
    {
        var quizId = await SeedMultiQuestionQuizAsync();

        await using var host = await _factory.ConnectAsync();
        await using var ada = await _factory.ConnectAsync();

        var roomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync(
            "CreateRoom",
            quizId,
            null,
            null,
            null,
            new AsyncRaceConfigDto(true));
        var room = await roomCreated;

        await ada.InvokeAsync("JoinRoom", room.Code, "Ada");

        var adaQ = ada.WaitFor<QuestionStartedMessage>("QuestionStarted");
        var hostBoard = host.WaitFor<AsyncScoreboardMessage>("AsyncScoreboard");
        await host.InvokeAsync("StartGame");
        await adaQ;
        await hostBoard;

        await host.DisposeAsync();

        await using var host2 = await _factory.ConnectAsync();
        var board = host2.WaitFor<AsyncScoreboardMessage>("AsyncScoreboard");
        await host2.InvokeAsync("RejoinHost", room.Code, room.HostToken);
        var restored = await board;
        Assert.Single(restored.Entries);
    }

    [Fact]
    public async Task RejoinRoom_AfterPlayerFinishedWhileOthersRace_ScoreboardAndQuestionEnded()
    {
        var quizId = await SeedSingleQuestionQuizAsync();

        await using var host = await _factory.ConnectAsync();
        await using var ada = await _factory.ConnectAsync();
        await using var bob = await _factory.ConnectAsync();

        var roomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync(
            "CreateRoom",
            quizId,
            null,
            null,
            null,
            new AsyncRaceConfigDto(true));
        var room = await roomCreated;

        var adaJoined = ada.WaitFor<JoinedMessage>("Joined");
        await ada.InvokeAsync("JoinRoom", room.Code, "Ada");
        var adaToken = (await adaJoined).RejoinToken;
        await bob.InvokeAsync("JoinRoom", room.Code, "Bob");

        _ = ada.WaitFor<QuestionStartedMessage>("QuestionStarted");
        _ = bob.WaitFor<QuestionStartedMessage>("QuestionStarted");
        await host.InvokeAsync("StartGame");

        var adaEnded = ada.WaitFor<QuestionEndedMessage>("QuestionEnded");
        await ada.InvokeAsync("SubmitAnswer", 0, 0);
        await adaEnded;

        await ada.DisposeAsync();

        await using var ada2 = await _factory.ConnectAsync();
        var board = ada2.WaitFor<AsyncScoreboardMessage>("AsyncScoreboard");
        var endedAgain = ada2.WaitFor<QuestionEndedMessage>("QuestionEnded");
        await ada2.InvokeAsync("RejoinRoom", room.Code, "Ada", adaToken);

        var scoreboard = await board;
        var ended = await endedAgain;
        Assert.Equal(1, scoreboard.Entries.Count(e =>
            string.Equals(e.Nickname, "Ada", StringComparison.OrdinalIgnoreCase) && e.AnsweredCount == 1));
        Assert.Equal(0, ended.Index);
    }

    [Fact]
    public async Task RejoinHost_AfterAsyncRaceFinished_RestoresReviewPayload()
    {
        var quizId = await SeedSingleQuestionQuizAsync();

        await using var host = await _factory.ConnectAsync();
        await using var ada = await _factory.ConnectAsync();

        var roomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync(
            "CreateRoom",
            quizId,
            null,
            null,
            null,
            new AsyncRaceConfigDto(true));
        var room = await roomCreated;

        await ada.InvokeAsync("JoinRoom", room.Code, "Ada");
        _ = ada.WaitFor<QuestionStartedMessage>("QuestionStarted");
        await host.InvokeAsync("StartGame");

        var liveFinish = host.WaitFor<GameFinishedMessage>("GameFinished");
        await ada.InvokeAsync("SubmitAnswer", 0, 0);
        await liveFinish;

        await host.DisposeAsync();

        await using var host2 = await _factory.ConnectAsync();
        var finished = host2.WaitFor<GameFinishedMessage>("GameFinished");
        await host2.InvokeAsync("RejoinHost", room.Code, room.HostToken);
        var payload = await finished;
        Assert.Single(payload.Review);
        Assert.Equal("Only?", payload.Review[0].Text);
        Assert.Equal(1, payload.Review[0].AnsweredCount);
        Assert.Equal(1, payload.Review[0].CorrectCount);
    }

    [Fact]
    public async Task ExtraTime_InAsyncRace_DoesNotBroadcastEndsAtToOthers()
    {
        var quizId = await SeedMultiQuestionQuizAsync();

        await using var host = await _factory.ConnectAsync();
        await using var ada = await _factory.ConnectAsync();
        await using var bob = await _factory.ConnectAsync();

        var roomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync(
            "CreateRoom",
            quizId,
            new PowerUpConfigDto(true, new Dictionary<string, int> { ["extra_time"] = 1 }, 2, 3, true, 1),
            null,
            null,
            new AsyncRaceConfigDto(true));
        var room = await roomCreated;

        await ada.InvokeAsync("JoinRoom", room.Code, "Ada");
        await bob.InvokeAsync("JoinRoom", room.Code, "Bob");

        var adaQ = ada.WaitFor<QuestionStartedMessage>("QuestionStarted");
        _ = bob.WaitFor<QuestionStartedMessage>("QuestionStarted");
        await host.InvokeAsync("StartGame");
        await adaQ;

        var bobEndsAtReceived = 0;
        bob.On<PowerUpUsedMessage>("PowerUpUsed", (msg) =>
        {
            if (msg.EndsAtUtc is not null)
            {
                Interlocked.Increment(ref bobEndsAtReceived);
            }
        });

        var adaUsed = ada.WaitFor<PowerUpUsedMessage>("PowerUpUsed");
        await ada.InvokeAsync("UsePowerUp", "extra_time", null);
        var used = await adaUsed;
        Assert.True(used.Ok);
        Assert.NotNull(used.EndsAtUtc);

        // A later message to everyone: whatever Bob got because of the power-up came before it.
        var scoreboard = bob.WaitFor<AsyncScoreboardMessage>("AsyncScoreboard");
        await ada.InvokeAsync("SubmitAnswer", 0, 0);
        await scoreboard;
        Assert.Equal(0, bobEndsAtReceived);
    }

    [Fact]
    public async Task RejoinRoom_DuringAsyncRace_RestoresCurrentQuestion()
    {
        var quizId = await SeedMultiQuestionQuizAsync();

        await using var host = await _factory.ConnectAsync();
        await using var ada = await _factory.ConnectAsync();

        var roomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync(
            "CreateRoom",
            quizId,
            null,
            null,
            null,
            new AsyncRaceConfigDto(true));
        var room = await roomCreated;

        var adaJoined = ada.WaitFor<JoinedMessage>("Joined");
        await ada.InvokeAsync("JoinRoom", room.Code, "Ada");
        var adaToken = (await adaJoined).RejoinToken;

        var adaQ = ada.WaitFor<QuestionStartedMessage>("QuestionStarted");
        await host.InvokeAsync("StartGame");
        var first = await adaQ;

        await ada.DisposeAsync();

        await using var ada2 = await _factory.ConnectAsync();
        var scoreboardFirst = ada2.WaitFor<AsyncScoreboardMessage>("AsyncScoreboard");
        var restored = ada2.WaitFor<QuestionStartedMessage>("QuestionStarted");
        await ada2.InvokeAsync("RejoinRoom", room.Code, "Ada", adaToken);
        var board = await scoreboardFirst;
        var again = await restored;
        Assert.NotEmpty(board.Entries);
        Assert.Equal(first.Index, again.Index);
        Assert.Equal(first.Text, again.Text);
        Assert.Equal(first.TotalQuestions, again.TotalQuestions);
    }

    [Fact]
    public async Task SubmitAnswer_NextQuestionStarted_ArrivesWithoutHubFeedbackDelay()
    {
        var quizId = await SeedMultiQuestionQuizAsync();

        await using var host = await _factory.ConnectAsync();
        await using var ada = await _factory.ConnectAsync();

        var roomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync(
            "CreateRoom",
            quizId,
            null,
            null,
            null,
            new AsyncRaceConfigDto(true));
        var room = await roomCreated;

        await ada.InvokeAsync("JoinRoom", room.Code, "Ada");

        var firstQ = ada.WaitFor<QuestionStartedMessage>("QuestionStarted");
        await host.InvokeAsync("StartGame");
        await firstQ;

        var endedTask = ada.WaitFor<QuestionEndedMessage>("QuestionEnded");
        var nextTask = ada.WaitFor<QuestionStartedMessage>("QuestionStarted");
        await ada.InvokeAsync("SubmitAnswer", 0, 0);
        await endedTask;
        var endedAt = DateTimeOffset.UtcNow;
        var next = await nextTask;
        var nextStartedAt = DateTimeOffset.UtcNow;

        Assert.Equal(1, next.Index);
        var hubGapMs = (nextStartedAt - endedAt).TotalMilliseconds;
        Assert.True(hubGapMs < 500, $"QuestionStarted took {hubGapMs}ms after QuestionEnded (hub delay must be client-side)");

        var remainingMs = (next.EndsAtUtc - DateTimeOffset.UtcNow).TotalMilliseconds;
        Assert.True(remainingMs > 25_000, $"EndsAtUtc should reflect full timer, not post-delay stamp (remaining {remainingMs}ms)");
    }

    [Fact]
    public async Task AsyncTimeout_TwoPlayers_BothAdvanceWithoutSerializedHubDelay()
    {
        var quizId = await SeedTwoQuestionShortLimitQuizAsync();

        await using var host = await _factory.ConnectAsync();
        await using var ada = await _factory.ConnectAsync();
        await using var bob = await _factory.ConnectAsync();

        var roomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync(
            "CreateRoom",
            quizId,
            null,
            null,
            null,
            new AsyncRaceConfigDto(true));
        var room = await roomCreated;

        await ada.InvokeAsync("JoinRoom", room.Code, "Ada");
        await bob.InvokeAsync("JoinRoom", room.Code, "Bob");

        // Match Index==1 up front so a late Q1 registration cannot steal the waiter
        // (multiple On handlers all receive QuestionStarted).
        var adaQ2 = ada.WaitFor<QuestionStartedMessage>("QuestionStarted", q => q.Index == 1, timeoutSeconds: 15);
        var bobQ2 = bob.WaitFor<QuestionStartedMessage>("QuestionStarted", q => q.Index == 1, timeoutSeconds: 15);
        await host.InvokeAsync("StartGame");

        var adaSecond = await adaQ2;
        var bobSecond = await bobQ2;

        Assert.Equal(1, adaSecond.Index);
        Assert.Equal(1, bobSecond.Index);
    }

    private async Task<Guid> SeedSingleQuestionQuizAsync(int timeLimitSeconds = 30)
    {
        return await _factory.SeedQuizAsync(
            new Question
            {
                Text = "Only?",
                Option0 = "A",
                Option1 = "B",
                CorrectIndex = 0,
                TimeLimitSeconds = timeLimitSeconds,
            });
    }

    private async Task<Guid> SeedTwoQuestionShortLimitQuizAsync()
    {
        return await _factory.SeedQuizAsync(
            new Question
            {
                Text = "Fast?",
                Option0 = "A",
                Option1 = "B",
                CorrectIndex = 0,
                TimeLimitSeconds = 1,
            },
            new Question
            {
                Text = "Slow?",
                Option0 = "A",
                Option1 = "B",
                CorrectIndex = 0,
                TimeLimitSeconds = 1,
            });
    }

    private async Task<Guid> SeedMultiQuestionQuizAsync()
    {
        return await _factory.SeedQuizAsync(
            new Question
            {
                Text = "Alpha?",
                Option0 = "A",
                Option1 = "B",
                CorrectIndex = 0,
                TimeLimitSeconds = 30,
            },
            new Question
            {
                Text = "Beta?",
                Option0 = "A",
                Option1 = "B",
                CorrectIndex = 0,
                TimeLimitSeconds = 30,
            },
            new Question
            {
                Text = "Gamma?",
                Option0 = "A",
                Option1 = "B",
                CorrectIndex = 0,
                TimeLimitSeconds = 30,
            });
    }
}
