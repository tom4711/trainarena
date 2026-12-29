namespace TrainArena.Game;

/// <summary>What a player submitted: the chosen option indexes (one for single choice), typed text or a number.</summary>
public sealed record PlayerAnswer(IReadOnlyList<int> Indexes, string? Text = null, double? Number = null)
{
    public const int MaxTextLength = 200;

    public static PlayerAnswer Choice(int index) => new([index]);

    public static PlayerAnswer Typed(string? text) => new([], text);

    public static PlayerAnswer Estimate(double value) => new([], Number: value);
}
