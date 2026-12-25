using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrainArena.Contracts;
using TrainArena.Data;
using TrainArena.Data.Entities;

namespace TrainArena.Tests;

public class FullRoundTests : IClassFixture<TrainArenaWebAppFactory>
{
    private readonly TrainArenaWebAppFactory _factory;

    public FullRoundTests(TrainArenaWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task TwoQuestionQuiz_HostNext_AdvancesThenFinishes()
    {
        var quizId = await SeedTwoQuestionQuizAsync();

        await using var host = await _factory.ConnectAsync();
        await using var player = await _factory.ConnectAsync();

        var roomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync("CreateRoom", quizId, null, null, null, null);
        var room = await roomCreated;

        var joined = host.WaitFor<LobbyStateMessage>("LobbyState");
        await player.InvokeAsync("JoinRoom", room.Code, "Azubi1");
        await joined;

        var q1 = player.WaitFor<QuestionStartedMessage>("QuestionStarted");
        var a1 = player.WaitFor<AnswerAcceptedMessage>("AnswerAccepted");
        var end1 = player.WaitFor<QuestionEndedMessage>("QuestionEnded");
        var board1 = player.WaitFor<LeaderboardMessage>("Leaderboard");

        await host.InvokeAsync("StartGame");
        var first = await q1;
        Assert.Equal(0, first.Index);
        Assert.Equal(2, first.TotalQuestions);

        await player.InvokeAsync("SubmitAnswer", 0, null);
        Assert.True((await a1).Ok);
        await end1;
        var lb1 = await board1;
        Assert.True(lb1.HasMoreQuestions);
        Assert.True(lb1.ShowRanking);

        var q2 = player.WaitFor<QuestionStartedMessage>("QuestionStarted");
        var a2 = player.WaitFor<AnswerAcceptedMessage>("AnswerAccepted");
        var end2 = player.WaitFor<QuestionEndedMessage>("QuestionEnded");
        var board2 = player.WaitFor<LeaderboardMessage>("Leaderboard");
        var finished = player.WaitFor<GameFinishedMessage>("GameFinished");

        await host.InvokeAsync("NextQuestion");
        var second = await q2;
        Assert.Equal(1, second.Index);

        await player.InvokeAsync("SubmitAnswer", 1, null);
        Assert.True((await a2).Ok);
        await end2;
        var lb2 = await board2;
        Assert.False(lb2.HasMoreQuestions);
        Assert.False(lb2.ShowRanking);

        var hostResults = host.WaitFor<HostResultsMessage>("HostResults");
        await host.InvokeAsync("NextQuestion");
        var done = await finished;
        var detail = await hostResults;
        var row = Assert.Single(detail.Players);
        Assert.Equal("Azubi1", row.Nickname);
        Assert.Equal(2, row.Answers.Count);
        Assert.Equal(new bool?[] { true, true }, row.Answers);
        Assert.Contains(done.Entries, e => e.Nickname == "Azubi1");
        Assert.Equal(2, done.Review.Count);
        Assert.Equal(0, done.Review[0].Index);
        Assert.Equal(1, done.Review[1].Index);
        Assert.Equal(done.Review[0].Options.Length, done.Review[0].Counts.Length);
    }

    [Fact]
    public async Task RejoinHost_AfterFinished_RestoresReview()
    {
        var quizId = await SeedTwoQuestionQuizAsync();

        await using var host = await _factory.ConnectAsync();
        await using var player = await _factory.ConnectAsync();

        var roomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync("CreateRoom", quizId, null, null, null, null);
        var room = await roomCreated;

        var joined = host.WaitFor<LobbyStateMessage>("LobbyState");
        await player.InvokeAsync("JoinRoom", room.Code, "Azubi3");
        await joined;

        var q1 = player.WaitFor<QuestionStartedMessage>("QuestionStarted");
        var end1 = player.WaitFor<QuestionEndedMessage>("QuestionEnded");
        await host.InvokeAsync("StartGame");
        await q1;
        await player.InvokeAsync("SubmitAnswer", 0, null);
        await end1;

        var q2 = player.WaitFor<QuestionStartedMessage>("QuestionStarted");
        var end2 = player.WaitFor<QuestionEndedMessage>("QuestionEnded");
        await host.InvokeAsync("NextQuestion");
        await q2;
        await player.InvokeAsync("SubmitAnswer", 1, null);
        await end2;

        var finished = player.WaitFor<GameFinishedMessage>("GameFinished");
        await host.InvokeAsync("NextQuestion");
        await finished;

        await using var rejoinedHost = await _factory.ConnectAsync();
        var restored = rejoinedHost.WaitFor<GameFinishedMessage>("GameFinished");
        await rejoinedHost.InvokeAsync("RejoinHost", room.Code, room.HostToken);
        var done = await restored;

        Assert.Equal(2, done.Review.Count);
        Assert.Equal(0, done.Review[0].Index);
        Assert.Equal(1, done.Review[1].Index);
        Assert.Contains(done.Entries, e => e.Nickname == "Azubi3");
    }

    [Fact]
    public async Task TrueFalseAndTwoOptionMcQuiz_ScoresCorrectAnswersEndToEnd()
    {
        var quizId = await SeedTwoOptionQuizAsync();

        await using var host = await _factory.ConnectAsync();
        await using var player = await _factory.ConnectAsync();

        var roomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync("CreateRoom", quizId, null, null, null, null);
        var room = await roomCreated;

        var joined = host.WaitFor<LobbyStateMessage>("LobbyState");
        await player.InvokeAsync("JoinRoom", room.Code, "Azubi2");
        await joined;

        var q1 = player.WaitFor<QuestionStartedMessage>("QuestionStarted");
        var a1 = player.WaitFor<AnswerAcceptedMessage>("AnswerAccepted");
        var end1 = player.WaitFor<QuestionEndedMessage>("QuestionEnded");
        var board1 = player.WaitFor<LeaderboardMessage>("Leaderboard");

        await host.InvokeAsync("StartGame");
        var first = await q1;
        Assert.Equal(["Wahr", "Falsch"], first.Options);

        await player.InvokeAsync("SubmitAnswer", 1, null);
        var accepted1 = await a1;
        Assert.True(accepted1.Ok);
        Assert.Null(accepted1.Points);
        await end1;
        var lb1 = await board1;
        var round1 = Assert.Single(lb1.Entries);
        Assert.Equal(AnswerOutcomes.Correct, round1.Outcome);
        Assert.True(round1.RoundPoints > 0);
        Assert.True(lb1.HasMoreQuestions);

        var q2 = player.WaitFor<QuestionStartedMessage>("QuestionStarted");
        var a2 = player.WaitFor<AnswerAcceptedMessage>("AnswerAccepted");
        var end2 = player.WaitFor<QuestionEndedMessage>("QuestionEnded");
        var board2 = player.WaitFor<LeaderboardMessage>("Leaderboard");
        var finished = player.WaitFor<GameFinishedMessage>("GameFinished");

        await host.InvokeAsync("NextQuestion");
        var second = await q2;
        Assert.Equal(2, second.Options.Length);

        await player.InvokeAsync("SubmitAnswer", 0, null);
        var accepted2 = await a2;
        Assert.True(accepted2.Ok);
        await end2;
        var lb2 = await board2;
        var round2 = Assert.Single(lb2.Entries);
        Assert.False(lb2.HasMoreQuestions);

        await host.InvokeAsync("NextQuestion");
        var done = await finished;
        var entry = Assert.Single(done.Entries, e => e.Nickname == "Azubi2");
        Assert.Equal(round1.RoundPoints + round2.RoundPoints, entry.Score);
        Assert.Null(entry.Outcome);
    }

    private async Task<Guid> SeedTwoOptionQuizAsync()
    {
        return await _factory.SeedQuizAsync(
            new Question
            {
                Text = "Stimmt das?",
                Option0 = "Wahr",
                Option1 = "Falsch",
                CorrectIndex = 1,
                DisplayKind = QuestionDisplayKind.TrueFalse,
                TimeLimitSeconds = 30,
            },
            new Question
            {
                Text = "Ja oder Nein?",
                Option0 = "Ja",
                Option1 = "Nein",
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
