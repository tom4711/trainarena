using Microsoft.AspNetCore.SignalR;
using TrainArena.Application;
using TrainArena.Contracts;

namespace TrainArena.Hubs;

/// <summary>One SignalR group per room. Uses the hub context, so timer callbacks never touch a disposed hub.</summary>
public sealed class SignalRGameConnections : IGameConnections
{
    private readonly IHubContext<GameHub, IGameClient> _hub;

    public SignalRGameConnections(IHubContext<GameHub, IGameClient> hub)
    {
        _hub = hub;
    }

    public IGameClient Client(string connectionId) => _hub.Clients.Client(connectionId);

    public IGameClient Room(string roomCode) => _hub.Clients.Group(Group(roomCode));

    public IGameClient RoomExcept(string roomCode, string connectionId) =>
        _hub.Clients.GroupExcept(Group(roomCode), connectionId);

    public Task AddToRoomAsync(string connectionId, string roomCode) =>
        _hub.Groups.AddToGroupAsync(connectionId, Group(roomCode));

    public Task RemoveFromRoomAsync(string connectionId, string roomCode) =>
        _hub.Groups.RemoveFromGroupAsync(connectionId, Group(roomCode));

    private static string Group(string roomCode) => $"room:{roomCode.ToUpperInvariant()}";
}
