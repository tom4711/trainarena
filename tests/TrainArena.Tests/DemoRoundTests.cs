using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using TrainArena.Contracts;
using TrainArena.Data;

namespace TrainArena.Tests;

public class DemoRoundTests : IClassFixture<TrainArenaWebAppFactory>
{
    private readonly TrainArenaWebAppFactory _factory;

    public DemoRoundTests(TrainArenaWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task StartDemo_SubmitAnswer_ShowsLeaderboard_ThenHostNextFinishes()
    {
        await using var host = await _factory.ConnectAsync();
        await using var player = await _factory.ConnectAsync();

        var roomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync("CreateRoom", SeedData.AusbildungBasicsQuizId, null, null, null, null);
        var room = await roomCreated;

        var playerJoined = host.WaitFor<PlayerJoinedMessage>("PlayerJoined");
        await player.InvokeAsync("JoinRoom", room.Code, "Azubi1");
        await playerJoined;

        var questionStarted = player.WaitFor<QuestionStartedMessage>("QuestionStarted");
        var answerAccepted = player.WaitFor<AnswerAcceptedMessage>("AnswerAccepted");
        var questionEnded = player.WaitFor<QuestionEndedMessage>("QuestionEnded");
        var leaderboard = player.WaitFor<LeaderboardMessage>("Leaderboard");
        var finished = player.WaitFor<GameFinishedMessage>("GameFinished");

        await host.InvokeAsync("StartDemo");
        var q = await questionStarted;
        Assert.Equal(4, q.Options.Length);

        // SeedData correct index = 2 ("16")
        await player.InvokeAsync("SubmitAnswer", 2, null);
        var accepted = await answerAccepted;
        Assert.True(accepted.Ok, accepted.Error);
        Assert.True(accepted.Points > 0);

        await questionEnded;
        var board = await leaderboard;
        Assert.Contains(board.Entries, e => e.Nickname == "Azubi1" && e.Score > 0);

        await host.InvokeAsync("NextQuestion");
        var done = await finished;
        Assert.Contains(done.Entries, e => e.Nickname == "Azubi1");
    }
}
