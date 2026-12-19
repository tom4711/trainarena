using TrainArena.Contracts;

namespace TrainArena.Hubs;

/// <summary>
/// Server → client messages of <see cref="GameHub"/>. Method names are the SignalR event names the
/// browser listens to; the browser side lists them once in <c>wwwroot/js/hub-client.js</c> (HubEvents).
/// </summary>
public interface IGameClient
{
    Task RoomCreated(RoomCreatedMessage message);
    Task JoinError(JoinErrorMessage message);
    Task Joined(JoinedMessage message);
    Task PlayerJoined(PlayerJoinedMessage message);
    Task LobbyState(LobbyStateMessage message);
    Task QuestionStarted(QuestionStartedMessage message);
    Task AnswerAccepted(AnswerAcceptedMessage message);
    Task QuestionPaused(QuestionPausedMessage message);
    Task QuestionResumed(QuestionResumedMessage message);
    Task ScoreUpdate(ScoreUpdateMessage message);
    Task QuestionEnded(QuestionEndedMessage message);
    Task Leaderboard(LeaderboardMessage message);
    Task GameFinished(GameFinishedMessage message);
    Task HostResults(HostResultsMessage message);
    Task AsyncScoreboard(AsyncScoreboardMessage message);
    Task InventoryUpdate(InventoryUpdateMessage message);
    Task PowerUpUsed(PowerUpUsedMessage message);
    Task PowerUpFx(PowerUpFxMessage message);
    Task PowerUpError(PowerUpErrorMessage message);
    Task ArenaEvent(ArenaEventMessage message);
    Task AutoAdvanceScheduled(AutoAdvanceScheduledMessage message);
    Task AutoAdvanceCancelled(AutoAdvanceCancelledMessage message);
}
