using TrainArena.Contracts;
using TrainArena.Game;
using TrainArena.Game.PowerUps;

namespace TrainArena.Application;

/// <summary>Domain snapshots → messages for the browser. No I/O, no state.</summary>
public static class GameMessageMapper
{
    /// <summary>Client animation for the actor's own PowerUpUsed message (presentation, not domain).</summary>
    public static string? ToFxKind(PowerUpUseResult result) => result.Id switch
    {
        PowerUpId.Shield => PowerUpFxKinds.ShieldUp,
        PowerUpId.Disrupt => result.BlockedByShield ? PowerUpFxKinds.AttackBlocked : PowerUpFxKinds.AttackHit,
        _ => null,
    };

    public static QuestionStartedMessage ToQuestionStarted(ActiveQuestion active) =>
        ToQuestionStarted(active.Index, active.Count, active.Question, active.StartedAtUtc, active.EndsAtUtc);

    public static QuestionStartedMessage ToQuestionStarted(PlayerRaceSnapshot race) =>
        ToQuestionStarted(race.Index, race.Order.Count, race.Current!, race.QuestionStartedAtUtc!.Value, race.EndsAtUtc!.Value);

    private static QuestionStartedMessage ToQuestionStarted(
        int index,
        int total,
        QuizQuestion question,
        DateTimeOffset startedAtUtc,
        DateTimeOffset endsAtUtc) =>
        new(
            index,
            total,
            question.Text,
            // Typed questions: the accepted answers must not reach the phones before the reveal.
            question.IsTyped ? [] : question.Options,
            startedAtUtc,
            endsAtUtc,
            question.ImageUrl,
            ToWire(question.Kind),
            question.Kind == QuestionKind.Estimate ? question.EstimateUnit : null);

    public static QuestionEndedMessage ToQuestionEnded(QuestionClosed closed) =>
        new(
            closed.CorrectIndex,
            closed.QuestionIndex,
            closed.QuestionCount,
            closed.Explanation,
            closed.CorrectIndexes?.ToArray(),
            ToWire(closed.Kind),
            closed.AcceptedAnswers,
            closed.Counts?.ToArray(),
            ToTextAnswers(closed.TextAnswers),
            closed.EstimateTarget,
            closed.EstimateTolerance,
            closed.EstimateUnit,
            ToClosest(closed.Closest));

    /// <summary>Race: the question the player just answered (or ran out of time on).</summary>
    public static QuestionEndedMessage ToQuestionEnded(RaceSubmitResult result) =>
        ToRaceQuestionEnded(result.Question, result.QuestionIndex, result.QuestionCount);

    /// <summary>Race: the last question of a player who already finished, for a page that comes back.</summary>
    public static QuestionEndedMessage? ToLastQuestionEnded(PlayerRaceSnapshot race) =>
        race.Index > 0 ? ToRaceQuestionEnded(race.Order[race.Index - 1], race.Index - 1, race.Order.Count) : null;

    private static QuestionEndedMessage ToRaceQuestionEnded(QuizQuestion question, int index, int total) =>
        new(
            question.CorrectIndex,
            index,
            total,
            question.Explanation,
            question.CorrectIndexes.ToArray(),
            ToWire(question.Kind),
            question.Kind == QuestionKind.Text ? question.Options : null,
            Target: question.Kind == QuestionKind.Estimate ? question.EstimateTarget : null,
            Tolerance: question.Kind == QuestionKind.Estimate ? question.EstimateTolerance : null,
            Unit: question.Kind == QuestionKind.Estimate ? question.EstimateUnit : null);

    public static LobbyStateMessage ToLobbyState(GameSession session)
    {
        var players = session.Players;
        return new LobbyStateMessage(
            players.Select(p => new LobbyPlayerDto(p.Nickname, p.IsConnected)).ToList(),
            players.Count(p => p.IsConnected));
    }

    public static LeaderboardMessage ToLeaderboard(GameSession session)
    {
        var progress = session.GetRoundProgress();
        var entries = ToLeaderboardEntries(session);
        var podiumFollows = !progress.HasMoreQuestions && !session.ExamMode && entries.Any(e => e.Score > 0);
        return new LeaderboardMessage(
            entries,
            progress.QuestionIndex,
            progress.QuestionCount,
            progress.HasMoreQuestions,
            ShowRanking: !podiumFollows);
    }

    private static List<LeaderboardEntryDto> ToLeaderboardEntries(GameSession session) =>
        session.GetLeaderboard()
            .Select(e => new LeaderboardEntryDto(e.Nickname, e.Score, e.Round?.Points ?? 0, ToWire(e.Round?.Outcome)))
            .ToList();

    public static IReadOnlyList<AsyncScoreboardEntryDto> ToRaceScoreboard(GameSession session) =>
        session.GetRaceScoreboard()
            .Select(e => new AsyncScoreboardEntryDto(e.Nickname, e.Score, e.AnsweredCount, e.Total))
            .ToList();

    private static IReadOnlyList<QuestionReviewDto> ToReview(GameSession session) =>
        session.Review.Select(r => new QuestionReviewDto(
            r.QuestionIndex,
            r.Text,
            r.Options,
            r.CorrectIndex,
            r.Counts,
            r.AnsweredCount,
            r.PlayerCount,
            r.CorrectCount,
            r.Explanation,
            r.Tags.ToList(),
            r.IhkPoints,
            ToWire(r.Kind),
            r.CorrectIndexes.ToArray(),
            ToTextAnswers(r.TextAnswers),
            r.EstimateTarget,
            r.EstimateTolerance,
            r.EstimateUnit,
            ToClosest(r.Closest))).ToList();

    private static IReadOnlyList<ClosestGuessDto>? ToClosest(IReadOnlyList<ClosestGuess>? closest) =>
        closest is null || closest.Count == 0
            ? null
            : closest.Select(c => new ClosestGuessDto(c.Nickname, c.Value)).ToList();

    private static IReadOnlyList<TextAnswerDto>? ToTextAnswers(IReadOnlyList<TextAnswerCount>? answers) =>
        answers is null || answers.Count == 0
            ? null
            : answers.Select(a => new TextAnswerDto(a.Text, a.Count, a.Correct)).ToList();

    public static GameFinishedMessage ToFinished(GameSession session)
    {
        IReadOnlyList<IhkResultDto>? ihk = null;
        if (session.ExamMode)
        {
            ihk = session.GetIhkResults()
                .Select(r => new IhkResultDto(r.Nickname, r.Points, r.Grade, r.Passed))
                .ToList();
        }

        return new GameFinishedMessage(ToLeaderboardEntries(session), ToReview(session), session.ExamMode, ihk);
    }

    public static HostResultsMessage ToHostResults(GameSession session)
    {
        var questionCount = session.Review.Count;
        var results = session.PlayerResults;
        var players = session.Players
            .OrderByDescending(p => p.Score)
            .ThenBy(p => p.Nickname, StringComparer.OrdinalIgnoreCase)
            .Select(p =>
            {
                results.TryGetValue(p.Nickname, out var byQuestion);
                var answers = Enumerable.Range(0, questionCount)
                    .Select(i => byQuestion is not null && byQuestion.TryGetValue(i, out var ok) ? ok : (bool?)null)
                    .ToList();
                return new PlayerResultDto(p.Nickname, p.Score, answers);
            })
            .ToList();
        return new HostResultsMessage(players);
    }

    public static InventoryUpdateMessage ToInventoryUpdate(PowerUpStateSnapshot state) =>
        new(
            state.Inventory.ToDictionary(
                kv => PowerUpIdParser.ToWire(kv.Key),
                kv => kv.Value),
            state.Streak);

    private static string? ToWire(AnswerOutcome? outcome) => outcome switch
    {
        null => null,
        AnswerOutcome.Correct => AnswerOutcomes.Correct,
        AnswerOutcome.Wrong => AnswerOutcomes.Wrong,
        AnswerOutcome.Disrupted => AnswerOutcomes.Disrupted,
        AnswerOutcome.Missed => AnswerOutcomes.Missed,
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Ergebnis ohne Namen im Protokoll."),
    };

    private static string ToWire(QuestionKind kind) => kind switch
    {
        QuestionKind.Single => QuestionKinds.Single,
        QuestionKind.MultiSelect => QuestionKinds.MultiSelect,
        QuestionKind.Ordering => QuestionKinds.Ordering,
        QuestionKind.Text => QuestionKinds.Text,
        QuestionKind.Poll => QuestionKinds.Poll,
        QuestionKind.WordCloud => QuestionKinds.WordCloud,
        QuestionKind.Estimate => QuestionKinds.Estimate,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Fragetyp ohne Namen im Protokoll."),
    };
}
