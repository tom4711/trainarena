namespace TrainArena.Game.PowerUps;

/// <summary>Immutable copy of a player's power-up state, created under the session lock.</summary>
public sealed record PowerUpStateSnapshot(
    IReadOnlyDictionary<PowerUpId, int> Inventory,
    int Streak,
    bool HasShield,
    bool DoubleActive,
    int[]? MaskedWrongIndexes,
    bool UsedExtraTimeThisQuestion,
    bool DisruptedThisQuestion)
{
    internal static PowerUpStateSnapshot From(PlayerPowerUpState state) =>
        new(
            new Dictionary<PowerUpId, int>(state.Inventory),
            state.Streak,
            state.HasShield,
            state.DoubleActive,
            state.MaskedWrongIndexes?.ToArray(),
            state.UsedExtraTimeThisQuestion,
            state.DisruptedThisQuestion);
}
