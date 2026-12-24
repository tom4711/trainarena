namespace TrainArena.Game;

/// <summary>Mutable player state owned by <see cref="GameSession"/>; never leaves the session lock.</summary>
internal sealed class PlayerInfo
{
    public required string Nickname { get; init; }
    public string ConnectionId { get; set; } = "";
    public bool IsConnected { get; set; } = true;

    /// <summary>After a disconnect: until then the running question still waits for this player.</summary>
    public DateTimeOffset? HoldsQuestionUntilUtc { get; set; }
    public int Score { get; set; }

    /// <summary>Secret handed only to this player's browser; proves ownership on rejoin.</summary>
    public string RejoinToken { get; set; } = SessionTokens.New();

    public PlayerSnapshot ToSnapshot() => new(Nickname, ConnectionId, IsConnected, Score);
}
