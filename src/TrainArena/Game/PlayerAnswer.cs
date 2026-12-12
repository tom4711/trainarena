namespace TrainArena.Game;

/// <summary>What a player submitted: the chosen option indexes (one for single choice).</summary>
public sealed record PlayerAnswer(IReadOnlyList<int> Indexes)
{
    public static PlayerAnswer Choice(int index) => new([index]);
}
