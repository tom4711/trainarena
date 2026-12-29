using TrainArena.Game.PowerUps;

namespace TrainArena.Game;

/// <summary>
/// Facts produced by <see cref="GameSession.CloseQuestion"/>: the question is revealed, streak rewards
/// are granted and the room is on the leaderboard — all in one step under the session lock.
/// </summary>
public sealed record QuestionClosed(
    int CorrectIndex,
    int QuestionIndex,
    int QuestionCount,
    string? Explanation,
    IReadOnlyList<StreakGrant> StreakGrants,
    IReadOnlyList<int>? CorrectIndexes = null,
    QuestionKind Kind = QuestionKind.Single,
    IReadOnlyList<string>? AcceptedAnswers = null,
    IReadOnlyList<int>? Counts = null,
    IReadOnlyList<TextAnswerCount>? TextAnswers = null,
    double? EstimateTarget = null,
    double? EstimateTolerance = null,
    string? EstimateUnit = null,
    IReadOnlyList<ClosestGuess>? Closest = null);

/// <summary>How many players typed one (normalized) answer; <see cref="Correct"/> only for code output.</summary>
public sealed record TextAnswerCount(string Text, int Count, bool Correct);

/// <summary>A power-up granted for a correct-answer streak.</summary>
public sealed record StreakGrant(string Nickname, PowerUpId PowerUpId);

/// <summary>The active sync-round question with its timing, captured atomically.</summary>
public sealed record ActiveQuestion(
    int Index,
    int Count,
    QuizQuestion Question,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset EndsAtUtc);

/// <summary>Where the room stands in the quiz, captured atomically.</summary>
public sealed record RoundProgress(int QuestionIndex, int QuestionCount, bool HasMoreQuestions);
