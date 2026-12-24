using TrainArena.Contracts;

namespace TrainArena.Application;

/// <summary>Reaches the browsers of a room. Implemented with SignalR in <c>Hubs</c>, so the game flow does not know the transport.</summary>
public interface IGameConnections
{
    IGameClient Client(string connectionId);

    IGameClient Room(string roomCode);

    IGameClient RoomExcept(string roomCode, string connectionId);

    Task AddToRoomAsync(string connectionId, string roomCode);

    Task RemoveFromRoomAsync(string connectionId, string roomCode);
}
