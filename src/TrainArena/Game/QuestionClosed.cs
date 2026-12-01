using TrainArena.Game.PowerUps;

namespace TrainArena.Game;

/// <summary>
/// Facts produced by <see cref="GameSession.CloseQuestion"/>: the question is revealed, streak rewards
/// are granted and the room is on the leaderboard — all in one step under the session lock.
/// </summary>
public sealed record QuestionClosed(
    int CorrectIndex,
    int QuestionIndex,
    int QuestionCount,
    string? Explanation,
    IReadOnlyList<StreakGrant> StreakGrants);

/// <summary>A power-up granted for a correct-answer streak.</summary>
public sealed record StreakGrant(string Nickname, PowerUpId PowerUpId);
