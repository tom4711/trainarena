namespace TrainArena.Game;

/// <summary>Auto-advance settings of one room (immutable).</summary>
public sealed record AutoAdvanceOptions
{
    public static readonly int[] AllowedDelays = [3, 5, 10];
    public bool Enabled { get; init; }
    public int DelaySeconds { get; init; } = 5;
    public static AutoAdvanceOptions CreateDefault() => new() { Enabled = false, DelaySeconds = 5 };
    public string? Validate() =>
        AllowedDelays.Contains(DelaySeconds) ? null : "AutoAdvanceDelaySeconds muss 3, 5 oder 10 sein.";
}
