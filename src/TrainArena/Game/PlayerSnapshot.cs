namespace TrainArena.Game;

/// <summary>Immutable view of a player, created under the session lock (safe to read anywhere).</summary>
public sealed record PlayerSnapshot(string Nickname, string ConnectionId, bool IsConnected, int Score);
