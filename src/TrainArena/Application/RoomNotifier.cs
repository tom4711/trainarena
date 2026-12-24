using Microsoft.AspNetCore.SignalR;
using TrainArena.Contracts;
using TrainArena.Game;
using TrainArena.Hubs;

namespace TrainArena.Application;

/// <summary>Sends to one connection, to a room, or to everyone else in it.</summary>
public sealed class RoomNotifier
{
    private readonly IHubContext<GameHub, IGameClient> _hub;

    public RoomNotifier(
        IHubContext<GameHub, IGameClient> hub)
    {
        _hub = hub;
    }

    public IGameClient Client(string connectionId) => _hub.Clients.Client(connectionId);

    public IGameClient Room(GameSession session) => _hub.Clients.Group(GameHub.RoomGroup(session.Code));

    public IGameClient Others(GameSession session, string connectionId) =>
        _hub.Clients.GroupExcept(GameHub.RoomGroup(session.Code), connectionId);

    /// <summary>From now on <see cref="Room"/> also reaches this connection.</summary>
    public Task AddAsync(string connectionId, GameSession session) =>
        _hub.Groups.AddToGroupAsync(connectionId, GameHub.RoomGroup(session.Code));

    public Task RemoveAsync(string connectionId, GameSession session) =>
        _hub.Groups.RemoveFromGroupAsync(connectionId, GameHub.RoomGroup(session.Code));

    public Task SendPowerUpErrorAsync(string connectionId, GameError error) =>
        Client(connectionId).PowerUpError(new PowerUpErrorMessage(GameErrorMessages.For(error)));

    /// <summary>Does nothing without a connection: timers have nobody to tell.</summary>
    public Task SendErrorAsync(string? connectionId, GameError error) =>
        connectionId is null
            ? Task.CompletedTask
            : Client(connectionId).JoinError(new JoinErrorMessage(GameErrorMessages.For(error)));

    public async Task SendInventoryAsync(GameSession session, string nickname)
    {
        var state = session.GetPowerUpState(nickname);
        var player = session.FindPlayer(nickname);
        if (state is null || player is null || string.IsNullOrEmpty(player.ConnectionId))
        {
            return;
        }

        await Client(player.ConnectionId).InventoryUpdate(GameMessageMapper.ToInventoryUpdate(state));
    }

    public async Task BroadcastInventoriesAsync(GameSession session)
    {
        foreach (var player in session.Players.Where(p => p.IsConnected && p.ConnectionId.Length > 0))
        {
            var state = session.GetPowerUpState(player.Nickname);
            if (state is not null)
            {
                await Client(player.ConnectionId).InventoryUpdate(GameMessageMapper.ToInventoryUpdate(state));
            }
        }
    }
}
