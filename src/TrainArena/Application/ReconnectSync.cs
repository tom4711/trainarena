using TrainArena.Contracts;
using TrainArena.Game;

namespace TrainArena.Application;

/// <summary>Brings a browser that comes back (reload, lost connection) to the current state of the game.</summary>
public sealed class ReconnectSync
{
    private readonly RoomNotifier _notifier;

    public ReconnectSync(RoomNotifier notifier)
    {
        _notifier = notifier;
    }

    public async Task SyncAsync(GameSession session, string connectionId)
    {
        var caller = _notifier.Client(connectionId);
        switch (session.Phase)
        {
            case GamePhase.QuestionActive when session.GetActiveQuestion() is { } active:
                await caller.QuestionStarted(GameMessageMapper.ToQuestionStarted(active));
                if (session.PausedRemaining is { } left)
                {
                    await caller.QuestionPaused(new QuestionPausedMessage(active.Index, (int)left.TotalMilliseconds));
                }

                break;
            case GamePhase.Leaderboard:
                await caller.Leaderboard(GameMessageMapper.ToLeaderboard(session));
                break;
            case GamePhase.Finished:
                await caller.GameFinished(GameMessageMapper.ToFinished(session));
                if (session.IsHost(connectionId))
                {
                    await caller.HostResults(GameMessageMapper.ToHostResults(session));
                }

                break;
            case GamePhase.Racing:
                await SyncToRaceAsync(session, connectionId);
                break;
        }
    }

    private async Task SyncToRaceAsync(GameSession session, string connectionId)
    {
        var caller = _notifier.Client(connectionId);
        var scoreboard = new AsyncScoreboardMessage(GameMessageMapper.ToRaceScoreboard(session));
        if (session.IsHost(connectionId))
        {
            await caller.AsyncScoreboard(scoreboard);
            return;
        }

        var player = session.FindPlayerByConnection(connectionId);
        var race = player is null ? null : session.GetRaceState(player.Nickname);
        if (race is null)
        {
            return;
        }

        if (race.Finished)
        {
            await caller.AsyncScoreboard(scoreboard);
            if (GameMessageMapper.ToLastQuestionEnded(race) is { } last)
            {
                await caller.QuestionEnded(last);
            }

            return;
        }

        if (race.Current is null || race.QuestionStartedAtUtc is null || race.EndsAtUtc is null)
        {
            return;
        }

        await caller.AsyncScoreboard(scoreboard);
        await caller.QuestionStarted(GameMessageMapper.ToQuestionStarted(race));
    }
}
