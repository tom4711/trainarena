namespace TrainArena.Game;

/// <summary>
/// A player finished one race question (answered it or ran out of time).
/// <paramref name="Next"/> is their next question, or null when they are done.
/// </summary>
public sealed record RaceSubmitResult(
    QuizQuestion Question,
    int QuestionIndex,
    int QuestionCount,
    int PointsAwarded,
    bool Correct,
    bool CountsAsCorrect,
    ActiveQuestion? Next,
    bool RaceFinished,
    StreakGrant? StreakGrant)
{
    public bool PlayerFinished => Next is null;
}
