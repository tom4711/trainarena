namespace TrainArena.Data.Entities;

public enum QuestionDisplayKind
{
    Mc = 0,
    TrueFalse = 1,
    MultiSelect = 2,

    /// <summary>Options are stored in the correct order; rooms shuffle them.</summary>
    Ordering = 3,

    /// <summary>Typed answer (e.g. code output); options hold the accepted answers.</summary>
    Text = 4,

    /// <summary>Opinion poll: options, no right answer, no points.</summary>
    Poll = 5,

    /// <summary>Word cloud: typed words, no right answer, no points.</summary>
    WordCloud = 6,

    /// <summary>Numeric estimate: right when the guess stays within the tolerance of the target.</summary>
    Estimate = 7
}
