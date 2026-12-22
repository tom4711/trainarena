namespace TrainArena.Game;

/// <summary>What a player submitted: the chosen option indexes (one for single choice) or typed text.</summary>
public sealed record PlayerAnswer(IReadOnlyList<int> Indexes, string? Text = null)
{
    public const int MaxTextLength = 200;

    public static PlayerAnswer Choice(int index) => new([index]);

    public static PlayerAnswer Typed(string? text) => new([], text);
}
