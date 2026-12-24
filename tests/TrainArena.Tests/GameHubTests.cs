using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using TrainArena.Contracts;
using TrainArena.Data;

namespace TrainArena.Tests;

public class GameHubTests : IClassFixture<TrainArenaWebAppFactory>
{
    private readonly TrainArenaWebAppFactory _factory;

    public GameHubTests(TrainArenaWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task CreateRoom_ThenJoin_BroadcastsLobbyStateToBothConnections()
    {
        await using var host = await _factory.ConnectAsync();
        await using var player = await _factory.ConnectAsync();

        var hostRoomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        var hostLobby = host.WaitFor<LobbyStateMessage>("LobbyState");

        await host.InvokeAsync("CreateRoom", SeedData.AusbildungBasicsQuizId, null, null, null, null);
        var room = await hostRoomCreated;
        Assert.Matches("^[A-Z0-9]{6}$", room.Code);
        await hostLobby; // initial empty lobby for host

        var hostPlayerJoined = host.WaitFor<PlayerJoinedMessage>("PlayerJoined");
        var hostLobbyAfterJoin = host.WaitFor<LobbyStateMessage>("LobbyState");
        var playerJoined = player.WaitFor<PlayerJoinedMessage>("PlayerJoined");
        var playerLobby = player.WaitFor<LobbyStateMessage>("LobbyState");

        await player.InvokeAsync("JoinRoom", room.Code, "Azubi1");

        var joined = await playerJoined;
        Assert.Equal("Azubi1", joined.Nickname);
        Assert.Equal(1, joined.ConnectedCount);

        var hostJoinedEvent = await hostPlayerJoined;
        Assert.Equal("Azubi1", hostJoinedEvent.Nickname);

        var lobby = await playerLobby;
        Assert.Equal(1, lobby.ConnectedCount);
        Assert.Contains(lobby.Players, p => p.Nickname == "Azubi1");

        var hostSeenLobby = await hostLobbyAfterJoin;
        Assert.Equal(1, hostSeenLobby.ConnectedCount);
        Assert.Contains(hostSeenLobby.Players, p => p.Nickname == "Azubi1");
    }
}
