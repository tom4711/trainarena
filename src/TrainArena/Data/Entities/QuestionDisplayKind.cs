namespace TrainArena.Data.Entities;

public enum QuestionDisplayKind
{
    Mc = 0,
    TrueFalse = 1,
    MultiSelect = 2,

    /// <summary>Options are stored in the correct order; rooms shuffle them.</summary>
    Ordering = 3
}
