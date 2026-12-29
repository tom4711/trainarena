namespace TrainArena.Contracts;

/// <summary>Sent only to the host. <paramref name="HostToken"/> is required for <c>RejoinHost</c>.</summary>
public sealed record RoomCreatedMessage(string Code, string HostToken);

/// <summary>Sent only to the joining player. <paramref name="RejoinToken"/> is required to reclaim a connected slot.</summary>
public sealed record JoinedMessage(string Nickname, string RejoinToken);

public sealed record LobbyPlayerDto(string Nickname, bool IsConnected);

public sealed record LobbyStateMessage(IReadOnlyList<LobbyPlayerDto> Players, int ConnectedCount);

public sealed record JoinErrorMessage(string Error);

/// <param name="Points">
/// Race only: points of this answer. Null in a normal round, where everybody learns the result with the
/// <see cref="LeaderboardMessage"/> at the same moment.
/// </param>
public sealed record AnswerAcceptedMessage(bool Ok, string? Error, int? Points);

public sealed record QuestionStartedMessage(
    int Index,
    int TotalQuestions,
    string Text,
    string[] Options,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset EndsAtUtc,
    string? ImageUrl,
    string Kind = QuestionKinds.Single,
    string? Unit = null);

/// <summary>The host paused question <paramref name="Index"/>; <paramref name="RemainingMs"/> are left on the clock.</summary>
public sealed record QuestionPausedMessage(int Index, int RemainingMs);

/// <summary>The question continues with a shifted window (pause time does not count).</summary>
public sealed record QuestionResumedMessage(int Index, DateTimeOffset StartedAtUtc, DateTimeOffset EndsAtUtc);

/// <param name="AcceptedAnswers">Code output: the accepted answers (secret until now).</param>
/// <param name="Counts">Poll: votes per option.</param>
/// <param name="TextAnswers">Typed questions: most frequent answers (word cloud, typical mistakes).</param>
public sealed record QuestionEndedMessage(
    int CorrectIndex,
    int Index,
    int TotalQuestions,
    string? Explanation = null,
    int[]? CorrectIndexes = null,
    string Kind = QuestionKinds.Single,
    IReadOnlyList<string>? AcceptedAnswers = null,
    int[]? Counts = null,
    IReadOnlyList<TextAnswerDto>? TextAnswers = null,
    double? Target = null,
    double? Tolerance = null,
    string? Unit = null,
    IReadOnlyList<ClosestGuessDto>? Closest = null);

public sealed record ClosestGuessDto(string Nickname, double Value);

public sealed record TextAnswerDto(string Text, int Count, bool Correct);

/// <param name="RoundPoints">Points from the question that was just revealed (already part of <paramref name="Score"/>).</param>
/// <param name="Outcome">One of <see cref="AnswerOutcomes"/>; null for unscored questions and in the final result.</param>
public sealed record LeaderboardEntryDto(string Nickname, int Score, int RoundPoints = 0, string? Outcome = null);

/// <param name="ShowRanking">False after the last question, when the podium reveals the winner (none in exams or without any points).</param>
public sealed record LeaderboardMessage(
    IReadOnlyList<LeaderboardEntryDto> Entries,
    int QuestionIndex,
    int TotalQuestions,
    bool HasMoreQuestions,
    bool ShowRanking = true);

public sealed record QuestionReviewDto(
    int Index,
    string Text,
    string[] Options,
    int CorrectIndex,
    int[] Counts,
    int AnsweredCount,
    int PlayerCount,
    int CorrectCount,
    string? Explanation = null,
    IReadOnlyList<string>? Tags = null,
    int IhkPoints = 0,
    string Kind = QuestionKinds.Single,
    int[]? CorrectIndexes = null,
    IReadOnlyList<TextAnswerDto>? TextAnswers = null,
    double? Target = null,
    double? Tolerance = null,
    string? Unit = null,
    IReadOnlyList<ClosestGuessDto>? Closest = null);

public sealed record IhkResultDto(string Nickname, int Points, int Grade, bool Passed);

public sealed record GameFinishedMessage(
    IReadOnlyList<LeaderboardEntryDto> Entries,
    IReadOnlyList<QuestionReviewDto> Review,
    bool ExamMode = false,
    IReadOnlyList<IhkResultDto>? IhkResults = null);

/// <summary>One row of the host's results export; <paramref name="Answers"/> follows the review order (null = not answered).</summary>
public sealed record PlayerResultDto(string Nickname, int Score, IReadOnlyList<bool?> Answers);

/// <summary>Sent only to the host after the game: per-player detail for the CSV export.</summary>
public sealed record HostResultsMessage(IReadOnlyList<PlayerResultDto> Players);

public sealed record ExamConfigDto(bool Enabled, IReadOnlyList<string>? Tags = null);

public sealed record AsyncRaceConfigDto(bool Enabled);

public sealed record AsyncScoreboardEntryDto(string Nickname, int Score, int AnsweredCount, int Total);

public sealed record AsyncScoreboardMessage(IReadOnlyList<AsyncScoreboardEntryDto> Entries);

public sealed record PowerUpConfigDto(
    bool Enabled,
    Dictionary<string, int>? Starter,
    int StreakRewardEvery,
    int MaxStackPerType,
    bool HostEventsEnabled,
    int MaxHostEventPerQuestion);

public sealed record InventoryUpdateMessage(
    Dictionary<string, int> Counts,
    int Streak);

public sealed record PowerUpUsedMessage(
    string PowerUpId,
    bool Ok,
    int[]? MaskedWrongIndexes,
    DateTimeOffset? EndsAtUtc,
    string? ActorNickname = null,
    string? TargetNickname = null,
    bool BlockedByShield = false,
    string? FxKind = null);

public sealed record ArenaEventMessage(
    string PowerUpId,
    DateTimeOffset? EndsAtUtc);

/// <summary>
/// Full-screen / arena FX for competitive power-ups.
/// Kind: shield_up | shield_break | attack_launch | attack_hit | attack_blocked
/// </summary>
public sealed record PowerUpFxMessage(
    string Kind,
    string PowerUpId,
    string? ActorNickname,
    string? TargetNickname);

public sealed record PowerUpErrorMessage(string Error);

public sealed record AutoAdvanceConfigDto(bool Enabled, int DelaySeconds);

public sealed record AutoAdvanceScheduledMessage(DateTimeOffset AdvancesAtUtc);

public sealed record AutoAdvanceCancelledMessage();

/// <summary>Animation kinds of <see cref="PowerUpFxMessage"/> and <see cref="PowerUpUsedMessage.FxKind"/> (host.js / player.js / audio.js).</summary>
public static class PowerUpFxKinds
{
    public const string ShieldUp = "shield_up";
    public const string ShieldBreak = "shield_break";
    public const string AttackLaunch = "attack_launch";
    public const string AttackHit = "attack_hit";
    public const string AttackBlocked = "attack_blocked";
}

/// <summary>Wire names of a player's result for one question (player/question.js).</summary>
public static class AnswerOutcomes
{
    public const string Correct = "correct";
    public const string Wrong = "wrong";
    public const string Disrupted = "disrupted";
    public const string Missed = "missed";
}

/// <summary>Wire names of the question kinds (player/question.js, host/question.js).</summary>
public static class QuestionKinds
{
    public const string Single = "single";
    public const string MultiSelect = "multi";
    public const string Ordering = "order";
    public const string Text = "text";
    public const string Poll = "poll";
    public const string WordCloud = "wordcloud";
    public const string Estimate = "estimate";
}
