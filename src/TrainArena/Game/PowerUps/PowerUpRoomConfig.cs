namespace TrainArena.Game.PowerUps;

/// <summary>
/// Power-up settings of one room. Immutable: derive variants with <c>with</c> or
/// <see cref="WithStarter"/>; <see cref="Validate"/> checks host input before a room is created.
/// </summary>
public sealed record PowerUpRoomConfig
{
    public bool Enabled { get; init; } = true;
    public IReadOnlyDictionary<PowerUpId, int> Starter { get; init; } = new Dictionary<PowerUpId, int>();
    public int StreakRewardEvery { get; init; } = 2;
    public IReadOnlyList<PowerUpId> StreakRewardPool { get; init; } = [];
    public int MaxStackPerType { get; init; } = 3;
    public bool HostEventsEnabled { get; init; } = true;
    public int MaxHostEventPerQuestion { get; init; } = 1;

    /// <summary>Copy with the starter count of <paramref name="id"/> set to <paramref name="count"/>.</summary>
    public PowerUpRoomConfig WithStarter(PowerUpId id, int count) =>
        this with { Starter = new Dictionary<PowerUpId, int>(Starter) { [id] = count } };

    public static PowerUpRoomConfig CreateDefault() => new()
    {
        Enabled = true,
        Starter = new Dictionary<PowerUpId, int>
        {
            [PowerUpId.FiftyFifty] = 1,
            [PowerUpId.Double] = 1,
            [PowerUpId.ExtraTime] = 0,
            [PowerUpId.Shield] = 1,
            [PowerUpId.Disrupt] = 1,
        },
        StreakRewardEvery = 2,
        StreakRewardPool = PowerUpCatalog.PlayerIds.ToList(),
        MaxStackPerType = 3,
        HostEventsEnabled = true,
        MaxHostEventPerQuestion = 1,
    };

    public GameError? Validate()
    {
        if (StreakRewardEvery < 0) return GameError.InvalidStreakReward;
        if (MaxStackPerType < 1) return GameError.InvalidMaxStack;
        if (MaxHostEventPerQuestion < 0) return GameError.InvalidHostEventLimit;
        foreach (var (id, n) in Starter)
        {
            if (PowerUpCatalog.KindOf(id) != PowerUpKind.Player) return GameError.NotPlayerPowerUp;
            if (n < 0) return GameError.InvalidStarterCount;
        }
        return null;
    }
}
