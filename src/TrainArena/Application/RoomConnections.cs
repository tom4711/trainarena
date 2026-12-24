using TrainArena.Contracts;
using TrainArena.Game;

namespace TrainArena.Application;

/// <summary>Who is connected to which room: join, come back, leave.</summary>
public sealed class RoomConnections
{
    private readonly GameSessionStore _sessions;
    private readonly RoomNotifier _notifier;
    private readonly RoundFlow _round;
    private readonly ReconnectSync _sync;
    private readonly TimeProvider _time;

    public RoomConnections(
        GameSessionStore sessions,
        RoomNotifier notifier,
        RoundFlow round,
        ReconnectSync sync,
        TimeProvider time)
    {
        _sessions = sessions;
        _notifier = notifier;
        _round = round;
        _sync = sync;
        _time = time;
    }

    public async Task JoinAsync(string connectionId, string code, string nickname)
    {
        var caller = _notifier.Client(connectionId);
        if (!_sessions.TryGet(code, out var session))
        {
            await _notifier.SendErrorAsync(connectionId, GameError.RoomNotFound);
            return;
        }

        var (ok, error) = session.TryJoin(nickname, connectionId);
        if (!ok)
        {
            await _notifier.SendErrorAsync(connectionId, error ?? GameError.JoinFailed);
            return;
        }

        await LeaveOtherRoomAsync(connectionId, session);
        await AttachAsync(connectionId, session);
        await SendJoinedAsync(caller, session, nickname);
        await _notifier.Room(session).LobbyState(GameMessageMapper.ToLobbyState(session));
        await _notifier.SendInventoryAsync(session, nickname.Trim());
    }

    /// <summary>Re-attach a player after SignalR reconnect (same room + nickname).</summary>
    public async Task RejoinAsync(string connectionId, string code, string nickname, string? rejoinToken = null)
    {
        var caller = _notifier.Client(connectionId);
        if (!_sessions.TryGet(code, out var session))
        {
            await _notifier.SendErrorAsync(connectionId, GameError.RoomNotFound);
            return;
        }

        var (ok, error) = session.TryRejoin(nickname, connectionId, rejoinToken);
        if (!ok)
        {
            await _notifier.SendErrorAsync(connectionId, error ?? GameError.ReconnectFailed);
            return;
        }

        await LeaveOtherRoomAsync(connectionId, session);
        await AttachAsync(connectionId, session);
        await SendJoinedAsync(caller, session, nickname);
        await _notifier.Room(session).LobbyState(GameMessageMapper.ToLobbyState(session));
        await _notifier.SendInventoryAsync(session, nickname.Trim());
        await _sync.SyncAsync(session, connectionId);
    }

    /// <summary>Re-attach the host after SignalR reconnect.</summary>
    public async Task RejoinHostAsync(string connectionId, string code, string? hostToken)
    {
        var caller = _notifier.Client(connectionId);
        if (!_sessions.TryGet(code, out var session))
        {
            await _notifier.SendErrorAsync(connectionId, GameError.RoomNotFound);
            return;
        }

        if (!session.TryRebindHost(connectionId, hostToken))
        {
            await _notifier.SendErrorAsync(connectionId, GameError.HostTokenInvalid);
            return;
        }

        await LeaveOtherRoomAsync(connectionId, session);
        await AttachAsync(connectionId, session);
        await caller.RoomCreated(new RoomCreatedMessage(session.Code, session.HostToken));
        await _notifier.Room(session).LobbyState(GameMessageMapper.ToLobbyState(session));
        await _sync.SyncAsync(session, connectionId);
    }

    private static async Task SendJoinedAsync(IGameClient caller, GameSession session, string nickname)
    {
        var token = session.RejoinTokenFor(nickname);
        if (token is not null)
        {
            await caller.Joined(new JoinedMessage(nickname.Trim(), token));
        }
    }

    /// <summary>A connection that opens a new room gives up its old one, so that room can be cleaned up.</summary>
    public async Task LeaveCurrentRoomAsync(string connectionId)
    {
        if (!_sessions.TryGetByConnection(connectionId, out var previous))
        {
            return;
        }

        await _notifier.RemoveAsync(connectionId, previous);
        await HandleDisconnectAsync(connectionId);
    }

    /// <summary>A connection is in one room at a time; without this the old room would count it as connected forever.</summary>
    private async Task LeaveOtherRoomAsync(string connectionId, GameSession joined)
    {
        if (_sessions.TryGetByConnection(connectionId, out var current) && !ReferenceEquals(current, joined))
        {
            await LeaveCurrentRoomAsync(connectionId);
        }
    }

    public async Task HandleDisconnectAsync(string connectionId)
    {
        if (!_sessions.TryGetByConnection(connectionId, out var session))
        {
            return;
        }

        var isHost = session.IsHost(connectionId);
        var wasPlayer = session.MarkDisconnected(connectionId, _time.GetUtcNow() + RoomScheduler.DisconnectGrace);
        _sessions.UnbindConnection(connectionId);

        if (isHost)
        {
            await _round.CancelAutoAdvanceAsync(session, announce: true);
        }

        if (wasPlayer)
        {
            _round.ScheduleDisconnectCheck(session.Code);
            await _notifier.Room(session).LobbyState(GameMessageMapper.ToLobbyState(session));
        }
    }

    private async Task AttachAsync(string connectionId, GameSession session)
    {
        _sessions.BindConnection(connectionId, session.Code);
        await _notifier.AddAsync(connectionId, session);
    }
}
