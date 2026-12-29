namespace TrainArena.Game;

/// <summary>How a <see cref="QuestionKind"/> plays in a room; the rules read from here instead of listing kinds.</summary>
public sealed record QuestionKindTraits(
    int MinOptions,
    int MaxOptions,
    bool IsScored = true,
    bool IsTyped = false,
    bool AllowsFiftyFifty = false)
{
    private const int MaxOptionCount = 6;

    private static readonly QuestionKindTraits Single = new(2, MaxOptionCount, AllowsFiftyFifty: true);
    private static readonly QuestionKindTraits MultiSelect = new(2, MaxOptionCount, AllowsFiftyFifty: true);
    private static readonly QuestionKindTraits Ordering = new(2, MaxOptionCount);
    private static readonly QuestionKindTraits Text = new(1, MaxOptionCount, IsTyped: true); // accepted answers
    private static readonly QuestionKindTraits Poll = new(2, MaxOptionCount, IsScored: false);
    private static readonly QuestionKindTraits WordCloud = new(0, 0, IsScored: false, IsTyped: true);
    private static readonly QuestionKindTraits Estimate = new(0, 0);

    public static QuestionKindTraits For(QuestionKind kind) => kind switch
    {
        QuestionKind.Single => Single,
        QuestionKind.MultiSelect => MultiSelect,
        QuestionKind.Ordering => Ordering,
        QuestionKind.Text => Text,
        QuestionKind.Poll => Poll,
        QuestionKind.WordCloud => WordCloud,
        QuestionKind.Estimate => Estimate,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Fragetyp ohne Regeln."),
    };
}
