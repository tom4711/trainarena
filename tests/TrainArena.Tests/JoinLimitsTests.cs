using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using TrainArena.Application;
using TrainArena.Game;

namespace TrainArena.Tests;

/// <summary>The server limits who may join a room, not only the join form (#100).</summary>
public class JoinLimitsTests
{
    private static readonly Guid QuizId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public void TryJoin_LimitsNicknameLength()
    {
        var s = NewSession();
        Assert.Equal(GameError.NicknameTooLong, s.TryJoin(new string('x', GameSession.MaxNicknameLength + 1), "p1").error);
        Assert.True(s.TryJoin($"  {new string('x', GameSession.MaxNicknameLength)}  ", "p1").ok);
    }

    [Theory]
    [InlineData("A\nda")]
    [InlineData("Ada\u0000Bob")]
    [InlineData("A\u001b[31mda")]
    public void TryJoin_RejectsControlCharacters(string nickname) =>
        Assert.Equal(GameError.NicknameInvalid, NewSession().TryJoin(nickname, "p1").error);

    [Fact]
    public void TryJoin_OneConnectionIsOnePlayer()
    {
        var s = NewSession();
        Assert.True(s.TryJoin("Ada", "p1").ok);
        Assert.Equal(GameError.ConnectionInUse, s.TryJoin("Bob", "p1").error);
        Assert.Equal(GameError.ConnectionInUse, s.TryJoin("Bob", "host").error);
        Assert.Single(s.Players);
    }

    [Fact]
    public void TryRejoin_OneConnectionIsOnePlayer()
    {
        var s = NewSession();
        Assert.True(s.TryJoin("Ada", "p1").ok);
        Assert.True(s.TryJoin("Bob", "p2").ok);
        Assert.True(s.MarkDisconnected("p2"));
        Assert.Equal(GameError.ConnectionInUse, s.TryRejoin("Bob", "p1", s.RejoinTokenFor("Bob")).error);

        Assert.True(s.TryRejoin("Bob", "p3", s.RejoinTokenFor("Bob")).ok);
        Assert.True(s.TryRejoin("Bob", "p3", s.RejoinTokenFor("Bob")).ok); // same player again: fine
    }

    [Fact]
    public void TryJoin_AfterLeaving_ConnectionMayUseAnotherName()
    {
        var s = NewSession();
        Assert.True(s.TryJoin("Ada", "p1").ok);
        Assert.True(s.MarkDisconnected("p1"));
        Assert.True(s.TryJoin("Bob", "p1").ok);
        Assert.Equal("Bob", s.FindPlayerByConnection("p1")?.Nickname);
    }

    [Fact]
    public void TryJoin_LimitsRoomSize_ButLetsKnownPlayersBackIn()
    {
        var s = NewSession();
        for (var i = 0; i < GameSession.MaxPlayers; i++)
        {
            Assert.True(s.TryJoin($"P{i}", $"c{i}").ok);
        }

        Assert.Equal(GameError.RoomFull, s.TryJoin("Zu viel", "extra").error);
        Assert.True(s.MarkDisconnected("c0"));
        Assert.True(s.TryJoin("P0", "back").ok);
    }

    [Theory]
    [InlineData(GameError.NicknameTooLong)]
    [InlineData(GameError.NicknameInvalid)]
    [InlineData(GameError.ConnectionInUse)]
    [InlineData(GameError.RoomFull)]
    public void NewErrors_HaveGermanText(GameError error) =>
        Assert.NotEqual(error.ToString(), GameErrorMessages.For(error));

    [Fact]
    public async Task JoinForm_UsesTheServerLimit()
    {
        await using var factory = new TrainArenaWebAppFactory();
        var html = await factory.CreateClient().GetStringAsync("/player/index.html");
        Assert.Contains($"id=\"nickname\" maxlength=\"{GameSession.MaxNicknameLength}\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task JoiningAnotherRoom_LeavesTheOldOne()
    {
        await using var factory = new TrainArenaWebAppFactory();
        var store = factory.Services.GetRequiredService<GameSessionStore>();
        var first = store.Create("host-1", QuizId);
        var second = store.Create("host-2", QuizId);

        var server = factory.Server;
        await using var player = new HubConnectionBuilder()
            .WithUrl(new Uri(server.BaseAddress, "/hubs/game"), o => o.HttpMessageHandlerFactory = _ => server.CreateHandler())
            .Build();
        await player.StartAsync();
        await player.InvokeAsync("JoinRoom", first.Code, "Ada");
        Assert.Equal(1, first.ConnectedPlayerCount);

        await player.InvokeAsync("JoinRoom", second.Code, "Ada");
        Assert.Equal(0, first.ConnectedPlayerCount);
        Assert.Equal(1, second.ConnectedPlayerCount);
    }

    private static GameSession NewSession() => new GameSessionStore(new RoomCodeGenerator()).Create("host", QuizId);
}
