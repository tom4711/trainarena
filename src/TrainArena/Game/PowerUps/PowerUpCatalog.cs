namespace TrainArena.Game.PowerUps;

public static class PowerUpCatalog
{
    private static readonly Dictionary<PowerUpId, PowerUpKind> Kinds = new()
    {
        [PowerUpId.FiftyFifty] = PowerUpKind.Player,
        [PowerUpId.Double] = PowerUpKind.Player,
        [PowerUpId.ExtraTime] = PowerUpKind.Player,
        [PowerUpId.Shield] = PowerUpKind.Player,
        [PowerUpId.Disrupt] = PowerUpKind.Player,
        [PowerUpId.BoostAll] = PowerUpKind.Host,
        [PowerUpId.TimePlus] = PowerUpKind.Host,
    };

    public static PowerUpKind KindOf(PowerUpId id) => Kinds[id];

    public static IReadOnlyList<PowerUpId> PlayerIds { get; } =
        Kinds.Where(k => k.Value == PowerUpKind.Player).Select(k => k.Key).ToList();
}
