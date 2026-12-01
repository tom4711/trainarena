namespace TrainArena.Game;

/// <summary>Mutable player state owned by <see cref="GameSession"/>; never leaves the session lock.</summary>
internal sealed class PlayerInfo
{
    public required string Nickname { get; init; }
    public string ConnectionId { get; set; } = "";
    public bool IsConnected { get; set; } = true;
    public int Score { get; set; }

    public PlayerSnapshot ToSnapshot() => new(Nickname, ConnectionId, IsConnected, Score);
}
