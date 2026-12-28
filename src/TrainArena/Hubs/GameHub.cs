using Microsoft.AspNetCore.SignalR;
using TrainArena.Application;
using TrainArena.Contracts;
using TrainArena.Game;
using TrainArena.Hosting;

namespace TrainArena.Hubs;

/// <summary>
/// SignalR endpoint for live quiz rooms. Transport only: every call is forwarded to the
/// <see cref="GameCoordinator"/> with the caller's connection id. Hub instances are transient,
/// so no game state, timers or follow-up work live here.
/// </summary>
public sealed class GameHub : Hub<IGameClient>
{
    private readonly GameCoordinator _game;
    private readonly AdminAccess _admin;

    public GameHub(GameCoordinator game, AdminAccess admin)
    {
        _game = game;
        _admin = admin;
    }

    public Task CreateRoom(
        Guid quizId,
        PowerUpConfigDto? powerUpConfig,
        AutoAdvanceConfigDto? autoAdvance,
        ExamConfigDto? exam,
        AsyncRaceConfigDto? asyncRace = null)
    {
        // A host sees every answer at the reveal, so creating rooms is limited like the editor.
        var http = Context.GetHttpContext();
        if (http is not null && !_admin.IsAdmin(http))
        {
            return Clients.Caller.JoinError(new JoinErrorMessage(GameErrorMessages.For(GameError.AdminOnly)));
        }

        return _game.CreateRoomAsync(Context.ConnectionId, quizId, powerUpConfig, autoAdvance, exam, asyncRace);
    }

    public Task JoinRoom(string code, string nickname) =>
        _game.JoinRoomAsync(Context.ConnectionId, code, nickname);

    /// <summary>Re-attach a player after SignalR reconnect (same room + nickname).</summary>
    /// <remarks>Always pass <paramref name="rejoinToken"/> (null when unknown): SignalR has no optional parameters.</remarks>
    public Task RejoinRoom(string code, string nickname, string? rejoinToken) =>
        _game.RejoinRoomAsync(Context.ConnectionId, code, nickname, rejoinToken);

    /// <summary>Re-attach the host after SignalR reconnect; needs the token from <c>RoomCreated</c>.</summary>
    public Task RejoinHost(string code, string? hostToken) =>
        _game.RejoinHostAsync(Context.ConnectionId, code, hostToken);

    /// <summary>Start selected quiz from the first question.</summary>
    public Task StartGame() => _game.StartGameAsync(Context.ConnectionId);

    public Task NextQuestion() => _game.NextQuestionAsync(Context.ConnectionId);

    /// <summary>Host: stop the clock of the running question (not in races).</summary>
    public Task PauseQuestion() => _game.PauseQuestionAsync(Context.ConnectionId);

    public Task ResumeQuestion() => _game.ResumeQuestionAsync(Context.ConnectionId);

    public Task SubmitAnswer(int optionIndex, int? questionIndex) =>
        _game.SubmitAnswerAsync(Context.ConnectionId, optionIndex, questionIndex);

    /// <summary>Several options at once (multi-select). Null/empty arrays are rejected as invalid.</summary>
    public Task SubmitChoices(int[]? optionIndexes, int? questionIndex) =>
        _game.SubmitAnswerAsync(Context.ConnectionId, new PlayerAnswer(optionIndexes ?? []), questionIndex);

    /// <summary>Typed answer (code output, word cloud).</summary>
    public Task SubmitText(string? text, int? questionIndex) =>
        _game.SubmitAnswerAsync(Context.ConnectionId, PlayerAnswer.Typed(text), questionIndex);

    /// <summary>Numeric estimate. Non-finite values are rejected as invalid.</summary>
    public Task SubmitEstimate(double value, int? questionIndex) =>
        _game.SubmitAnswerAsync(Context.ConnectionId, PlayerAnswer.Estimate(value), questionIndex);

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
