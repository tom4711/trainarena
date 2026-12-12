using Microsoft.AspNetCore.SignalR;
using TrainArena.Application;
using TrainArena.Contracts;
using TrainArena.Game;

namespace TrainArena.Hubs;

/// <summary>
/// SignalR endpoint for live quiz rooms. Transport only: every call is forwarded to the
/// <see cref="GameCoordinator"/> with the caller's connection id. Hub instances are transient,
/// so no game state, timers or follow-up work live here.
/// </summary>
public sealed class GameHub : Hub<IGameClient>
{
    private readonly GameCoordinator _game;

    public GameHub(GameCoordinator game)
    {
        _game = game;
    }

    public static string RoomGroup(string code) => $"room:{code.ToUpperInvariant()}";

    public Task CreateRoom(
        Guid quizId,
        PowerUpConfigDto? powerUpConfig,
        AutoAdvanceConfigDto? autoAdvance,
        ExamConfigDto? exam,
        AsyncRaceConfigDto? asyncRace = null) =>
        _game.CreateRoomAsync(Context.ConnectionId, quizId, powerUpConfig, autoAdvance, exam, asyncRace);

    public Task JoinRoom(string code, string nickname) =>
        _game.JoinRoomAsync(Context.ConnectionId, code, nickname);

    /// <summary>Re-attach a player after SignalR reconnect (same room + nickname).</summary>
    public Task RejoinRoom(string code, string nickname) =>
        _game.RejoinRoomAsync(Context.ConnectionId, code, nickname);

    /// <summary>Re-attach the host after SignalR reconnect.</summary>
    public Task RejoinHost(string code) =>
        _game.RejoinHostAsync(Context.ConnectionId, code);

    /// <summary>Phase 0 single-question demo (ignores full quiz list).</summary>
    public Task StartDemo() => _game.StartDemoAsync(Context.ConnectionId);

    /// <summary>Start selected quiz from the first question.</summary>
    public Task StartGame() => _game.StartGameAsync(Context.ConnectionId);

    public Task NextQuestion() => _game.NextQuestionAsync(Context.ConnectionId);

    public Task SubmitAnswer(int optionIndex, int? questionIndex) =>
        _game.SubmitAnswerAsync(Context.ConnectionId, optionIndex, questionIndex);

    /// <summary>Several options at once (multi-select). Null/empty arrays are rejected as invalid.</summary>
    public Task SubmitChoices(int[]? optionIndexes, int? questionIndex) =>
        _game.SubmitAnswerAsync(Context.ConnectionId, new PlayerAnswer(optionIndexes ?? []), questionIndex);

    /// <summary>Eligible Störimpuls targets during race (open question, not self).</summary>
    public Task<string[]> ListAsyncDisruptTargets() =>
        Task.FromResult(_game.ListRaceDisruptTargets(Context.ConnectionId));

    /// <summary>
    /// Use a player power-up. Always pass <paramref name="targetNickname"/> (null when unused):
    /// SignalR does not support optional parameters or hub overloads.
    /// </summary>
    public Task UsePowerUp(string powerUpId, string? targetNickname) =>
        _game.UsePowerUpAsync(Context.ConnectionId, powerUpId, targetNickname);

    public Task HostArenaEvent(string powerUpId) =>
        _game.HostArenaEventAsync(Context.ConnectionId, powerUpId);

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        await _game.HandleDisconnectAsync(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }
}
