using TrainArena.Game;
using TrainArena.Game.PowerUps;

namespace TrainArena.Tests;

public class AsyncRaceSessionTests
{
    [Fact]
    public void Constructor_SetsAsyncRaceEnabled()
    {
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), mode: GameMode.Race);
        Assert.True(s.RaceEnabled);
        Assert.Equal(GamePhase.Lobby, s.Phase);
    }

    [Fact]
    public void StartRace_ShufflesPerPlayer_AndSetsPhase()
    {
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), mode: GameMode.Race);
        s.SetQuestions(Enumerable.Range(0, 5).Select(i => new QuizQuestion
        {
            Text = $"Q{i}",
            Options = ["a", "b"],
            CorrectIndex = 0,
            TimeLimitSeconds = 20
        }).ToList());
        s.TryJoin("Ada", "c1");
        s.TryJoin("Bob", "c2");

        Assert.True(s.StartRace(DateTimeOffset.UtcNow).IsOk);
        Assert.Equal(GamePhase.Racing, s.Phase);

        var ada = s.GetRaceState("Ada")!;
        var bob = s.GetRaceState("Bob")!;
        Assert.Equal(5, ada.Order.Count);
        Assert.Equal(0, ada.Index);
        Assert.NotNull(ada.Current);
        Assert.Equal(
            ada.Order.Select(q => q.Text).OrderBy(x => x),
            bob.Order.Select(q => q.Text).OrderBy(x => x));
    }

    [Fact]
    public void StartRace_RejectedWhenNotAsyncMode()
    {
        var s = new GameSession("ABC123", "host", Guid.NewGuid());
        s.SetQuestions([new QuizQuestion { Text = "Q", Options = ["a", "b"], CorrectIndex = 0 }]);
        s.TryJoin("Ada", "c1");
        Assert.False(s.StartRace(DateTimeOffset.UtcNow).IsOk);
    }

    [Fact]
    public void GetRaceScoreboard_ShowsZeroProgress()
    {
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), mode: GameMode.Race);
        s.SetQuestions([new QuizQuestion { Text = "Q", Options = ["a", "b"], CorrectIndex = 0 }]);
        s.TryJoin("Ada", "c1");
        Assert.True(s.StartRace(DateTimeOffset.UtcNow).IsOk);
        var board = s.GetRaceScoreboard();
        Assert.Single(board);
        Assert.Equal(0, board[0].AnsweredCount);
        Assert.Equal(1, board[0].Total);
    }

    [Fact]
    public void SubmitRaceAnswer_AdvancesOnlyThatPlayer()
    {
        var s = NewAsyncTwoPlayerTwoQuestions();
        Assert.True(s.StartRace(DateTimeOffset.UtcNow).IsOk);
        var adaQ = s.GetRaceState("Ada")!.Current!;
        var r = s.SubmitRaceAnswer("Ada", adaQ.CorrectIndex, DateTimeOffset.UtcNow);
        Assert.True(r.IsOk);
        Assert.Equal(1, s.GetRaceState("Ada")!.Index);
        Assert.Equal(0, s.GetRaceState("Bob")!.Index);
        Assert.False(r.Value.RaceFinished);
    }

    [Fact]
    public void AllPlayersFinished_SetsPhaseFinished()
    {
        var s = NewAsyncOnePlayerOneQuestion();
        Assert.True(s.StartRace(DateTimeOffset.UtcNow).IsOk);
        var q = s.GetRaceState("Ada")!.Current!;
        var r = s.SubmitRaceAnswer("Ada", q.CorrectIndex, DateTimeOffset.UtcNow);
        Assert.True(r.Value.PlayerFinished);
        Assert.True(r.Value.RaceFinished);
        Assert.Equal(GamePhase.Finished, s.Phase);
    }

    [Fact]
    public void AsyncFinish_ReviewAggregatesInQuizOrder_AndSkipsTimeouts()
    {
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), mode: GameMode.Race);
        s.SetQuestions(
        [
            new QuizQuestion
            {
                Text = "Q1",
                Options = ["a", "b"],
                CorrectIndex = 0,
                TimeLimitSeconds = 20,
                Explanation = "weil a",
            },
            new QuizQuestion
            {
                Text = "Q2",
                Options = ["a", "b", "c"],
                CorrectIndex = 2,
                TimeLimitSeconds = 20,
                Tags = ["csharp"],
            },
        ]);
        s.TryJoin("Ada", "c1");
        s.TryJoin("Bob", "c2");
        var now = DateTimeOffset.UtcNow;
        Assert.True(s.StartRace(now).IsOk);

        AnswerRemaining(s, "Ada", now, correct: true);
        Assert.Empty(s.Review);

        TimeoutRemaining(s, "Bob");

        Assert.Equal(GamePhase.Finished, s.Phase);
        Assert.Equal(2, s.Review.Count);

        var first = s.Review[0];
        Assert.Equal(0, first.QuestionIndex);
        Assert.Equal("Q1", first.Text);
        Assert.Equal("weil a", first.Explanation);
        Assert.Equal([1, 0], first.Counts);
        Assert.Equal(1, first.AnsweredCount);
        Assert.Equal(2, first.PlayerCount);
        Assert.Equal(1, first.CorrectCount);

        var second = s.Review[1];
        Assert.Equal(1, second.QuestionIndex);
        Assert.Equal("Q2", second.Text);
        Assert.Equal(["csharp"], second.Tags);
        Assert.Equal([0, 0, 1], second.Counts);
        Assert.Equal(1, second.AnsweredCount);
        Assert.Equal(2, second.PlayerCount);
        Assert.Equal(1, second.CorrectCount);
    }

    [Fact]
    public void AsyncFinish_WrongPickAndDisruptedCorrectPick_MatchSyncReviewRules()
    {
        var cfg = PowerUpRoomConfig.CreateDefault();
        cfg = cfg.WithStarter(PowerUpId.Disrupt, 1);
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), cfg, mode: GameMode.Race);
        s.SetQuestions(
        [
            new QuizQuestion { Text = "Q", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20 },
        ]);
        s.TryJoin("Ada", "c1");
        s.TryJoin("Bob", "c2");
        var now = DateTimeOffset.UtcNow;
        Assert.True(s.StartRace(now).IsOk);

        Assert.True(s.TryUsePowerUp("c1", PowerUpId.Disrupt, "Bob").IsOk);
        Assert.True(s.SubmitRaceAnswer("Bob", 0, now).IsOk);
        Assert.True(s.SubmitRaceAnswer("Ada", 1, now).IsOk);

        Assert.Equal(GamePhase.Finished, s.Phase);
        Assert.Single(s.Review);
        Assert.Equal([1, 1], s.Review[0].Counts);
        Assert.Equal(2, s.Review[0].AnsweredCount);
        Assert.Equal(2, s.Review[0].PlayerCount);
        Assert.Equal(1, s.Review[0].CorrectCount);
    }

    [Fact]
    public void Disrupt_RejectsFinishedTarget()
    {
        var cfg = PowerUpRoomConfig.CreateDefault();
        cfg = cfg.WithStarter(PowerUpId.Disrupt, 1);
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), cfg, mode: GameMode.Race);
        s.SetQuestions(
        [
            new QuizQuestion { Text = "Q1", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20 },
            new QuizQuestion { Text = "Q2", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20 },
        ]);
        s.TryJoin("Ada", "c1");
        s.TryJoin("Bob", "c2");
        s.TryJoin("Charlie", "c3");
        var now = DateTimeOffset.UtcNow;
        Assert.True(s.StartRace(now).IsOk);

        var adaQ1 = s.GetRaceState("Ada")!.Current!;
        Assert.True(s.SubmitRaceAnswer("Ada", adaQ1.CorrectIndex, now).IsOk);
        var adaQ2 = s.GetRaceState("Ada")!.Current!;
        Assert.True(s.SubmitRaceAnswer("Ada", adaQ2.CorrectIndex, now).IsOk);
        Assert.True(s.GetRaceState("Ada")!.Finished);
        Assert.False(s.GetRaceState("Bob")!.Finished);
        Assert.False(s.GetRaceState("Charlie")!.Finished);

        var (ok, err, _) = s.TryUsePowerUp("c2", PowerUpId.Disrupt, "Ada");
        Assert.False(ok);
        Assert.Equal(GameError.InvalidTarget, err);
    }

    [Fact]
    public void FiftyFifty_AllowedOnNextRaceQuestionAfterSubmitAdvance()
    {
        var cfg = PowerUpRoomConfig.CreateDefault();
        cfg = cfg.WithStarter(PowerUpId.FiftyFifty, 2);
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), cfg, mode: GameMode.Race);
        s.SetQuestions(
        [
            new QuizQuestion
            {
                Text = "Q1",
                Options = ["a", "b", "c", "d"],
                CorrectIndex = 0,
                TimeLimitSeconds = 20,
            },
            new QuizQuestion
            {
                Text = "Q2",
                Options = ["a", "b", "c", "d"],
                CorrectIndex = 1,
                TimeLimitSeconds = 20,
            },
        ]);
        s.TryJoin("Ada", "c1");
        var now = DateTimeOffset.UtcNow;
        Assert.True(s.StartRace(now).IsOk);

        Assert.True(s.TryUsePowerUp("c1", PowerUpId.FiftyFifty).IsOk);
        Assert.NotNull(s.GetPowerUpState("Ada")!.MaskedWrongIndexes);

        var q1 = s.GetRaceState("Ada")!.Current!;
        Assert.True(s.SubmitRaceAnswer("Ada", q1.CorrectIndex, now).IsOk);
        Assert.Null(s.GetPowerUpState("Ada")!.MaskedWrongIndexes);

        var (ok, useErr, result) = s.TryUsePowerUp("c1", PowerUpId.FiftyFifty);
        Assert.True(ok, useErr?.ToString());
        Assert.NotNull(result!.MaskedWrongIndexes);
    }

    [Fact]
    public void ExtraTime_AllowedOnNextRaceQuestionAfterTimeoutAdvance()
    {
        var cfg = PowerUpRoomConfig.CreateDefault();
        cfg = cfg.WithStarter(PowerUpId.ExtraTime, 2);
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), cfg, mode: GameMode.Race);
        s.SetQuestions(
        [
            new QuizQuestion { Text = "Q1", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20 },
            new QuizQuestion { Text = "Q2", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20 },
        ]);
        s.TryJoin("Ada", "c1");
        var start = DateTimeOffset.UtcNow;
        Assert.True(s.StartRace(start).IsOk);
        Assert.True(s.TryUsePowerUp("c1", PowerUpId.ExtraTime).IsOk);
        Assert.True(s.GetPowerUpState("Ada")!.UsedExtraTimeThisQuestion);

        var endsAt = s.GetRaceState("Ada")!.EndsAtUtc!.Value;
        Assert.True(s.TryTimeoutRacePlayer("Ada", endsAt) is not null);
        Assert.False(s.GetPowerUpState("Ada")!.UsedExtraTimeThisQuestion);

        var before = s.GetRaceState("Ada")!.EndsAtUtc!.Value;
        var (ok, err, result) = s.TryUsePowerUp("c1", PowerUpId.ExtraTime);
        Assert.True(ok, err?.ToString());
        Assert.Equal(before.AddSeconds(5), s.GetRaceState("Ada")!.EndsAtUtc);
        Assert.Equal(before.AddSeconds(5), result!.NewEndsAtUtc);
    }

    [Fact]
    public void ExtraTime_ExtendsAsyncEndsAt()
    {
        var cfg = PowerUpRoomConfig.CreateDefault();
        cfg = cfg.WithStarter(PowerUpId.ExtraTime, 1);
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), cfg, mode: GameMode.Race);
        s.SetQuestions(
        [
            new QuizQuestion
            {
                Text = "Q",
                Options = ["a", "b", "c", "d"],
                CorrectIndex = 0,
                TimeLimitSeconds = 20,
            },
        ]);
        s.TryJoin("Ada", "c1");
        var start = DateTimeOffset.UtcNow;
        Assert.True(s.StartRace(start).IsOk);
        var before = s.GetRaceState("Ada")!.EndsAtUtc!.Value;

        var (ok, err, result) = s.TryUsePowerUp("c1", PowerUpId.ExtraTime);
        Assert.True(ok, err?.ToString());
        Assert.Equal(before.AddSeconds(5), s.GetRaceState("Ada")!.EndsAtUtc);
        Assert.Equal(before.AddSeconds(5), result!.NewEndsAtUtc);
    }

    [Fact]
    public void SubmitRaceAnswer_RejectsStaleQuestionIndex()
    {
        var s = NewAsyncTwoPlayerTwoQuestions();
        Assert.True(s.StartRace(DateTimeOffset.UtcNow).IsOk);
        var adaQ = s.GetRaceState("Ada")!.Current!;
        var now = DateTimeOffset.UtcNow;
        Assert.True(s.SubmitRaceAnswer("Ada", adaQ.CorrectIndex, now, expectedQuestionIndex: 0).IsOk);
        var r = s.SubmitRaceAnswer("Ada", 0, now, expectedQuestionIndex: 0);
        Assert.False(r.IsOk);
        Assert.Equal(GameError.QuestionAlreadyAdvanced, r.Error);
    }

    [Fact]
    public void SubmitRaceAnswer_AtEndsAtUtc_Rejected()
    {
        var s = NewAsyncOnePlayerOneQuestion();
        Assert.True(s.StartRace(DateTimeOffset.UtcNow).IsOk);
        var endsAt = s.GetRaceState("Ada")!.EndsAtUtc!.Value;
        var r = s.SubmitRaceAnswer("Ada", 0, endsAt);
        Assert.False(r.IsOk);
        Assert.Equal(GameError.QuestionEnded, r.Error);
    }

    [Fact]
    public void SubmitRaceAnswer_GrantsStreakRewardAfterCorrectStreak()
    {
        var cfg = PowerUpRoomConfig.CreateDefault();
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), cfg, mode: GameMode.Race, random: new Random(0));
        s.SetQuestions(
        [
            new QuizQuestion { Text = "Q1", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20 },
            new QuizQuestion { Text = "Q2", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20 },
        ]);
        s.TryJoin("Ada", "c1");
        Assert.True(s.StartRace(DateTimeOffset.UtcNow).IsOk);
        var now = DateTimeOffset.UtcNow;
        var q1 = s.GetRaceState("Ada")!.Current!;
        var first = s.SubmitRaceAnswer("Ada", q1.CorrectIndex, now).Value;
        Assert.Null(first.StreakGrant);
        Assert.Equal(1, s.GetPowerUpState("Ada")!.Streak);

        var q2 = s.GetRaceState("Ada")!.Current!;
        var second = s.SubmitRaceAnswer("Ada", q2.CorrectIndex, now).Value;
        Assert.NotNull(second.StreakGrant);
        Assert.Equal("Ada", second.StreakGrant!.Nickname);
        Assert.Equal(2, s.GetPowerUpState("Ada")!.Streak);
    }

    [Fact]
    public void TryTimeoutRacePlayer_ResetsStreak()
    {
        var cfg = PowerUpRoomConfig.CreateDefault();
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), cfg, mode: GameMode.Race);
        s.SetQuestions(
        [
            new QuizQuestion { Text = "Q1", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20 },
            new QuizQuestion { Text = "Q2", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20 },
            new QuizQuestion { Text = "Q3", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20 },
        ]);
        s.TryJoin("Ada", "c1");
        Assert.True(s.StartRace(DateTimeOffset.UtcNow).IsOk);
        var q1 = s.GetRaceState("Ada")!.Current!;
        Assert.True(s.SubmitRaceAnswer("Ada", q1.CorrectIndex, DateTimeOffset.UtcNow).IsOk);
        Assert.Equal(1, s.GetPowerUpState("Ada")!.Streak);

        var endsAt = s.GetRaceState("Ada")!.EndsAtUtc!.Value;
        var timedOut = s.TryTimeoutRacePlayer("Ada", endsAt) is not null;
        Assert.True(timedOut);
        Assert.Equal(0, s.GetPowerUpState("Ada")!.Streak);
    }

    [Fact]
    public void TryTimeoutRacePlayer_ClearsDoubleActive()
    {
        var cfg = PowerUpRoomConfig.CreateDefault();
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), cfg, mode: GameMode.Race);
        s.SetQuestions(
        [
            new QuizQuestion { Text = "Q1", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20 },
            new QuizQuestion { Text = "Q2", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20 },
        ]);
        s.TryJoin("Ada", "c1");
        var start = DateTimeOffset.UtcNow;
        Assert.True(s.StartRace(start).IsOk);
        Assert.True(s.TryUsePowerUp("c1", PowerUpId.Double).IsOk);
        Assert.True(s.GetPowerUpState("Ada")!.DoubleActive);

        var endsAt = s.GetRaceState("Ada")!.EndsAtUtc!.Value;
        var timedOut = s.TryTimeoutRacePlayer("Ada", endsAt) is not null;
        Assert.True(timedOut);
        Assert.False(s.GetPowerUpState("Ada")!.DoubleActive);
    }

    private static GameSession NewAsyncTwoPlayerTwoQuestions()
    {
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), mode: GameMode.Race);
        s.SetQuestions(
        [
            new QuizQuestion { Text = "Q1", Options = ["a", "b"], CorrectIndex = 0, TimeLimitSeconds = 20 },
            new QuizQuestion { Text = "Q2", Options = ["a", "b"], CorrectIndex = 1, TimeLimitSeconds = 20 },
        ]);
        s.TryJoin("Ada", "c1");
        s.TryJoin("Bob", "c2");
        return s;
    }

    private static GameSession NewAsyncOnePlayerOneQuestion()
    {
        var s = new GameSession("ABC123", "host", Guid.NewGuid(), mode: GameMode.Race);
        s.SetQuestions([new QuizQuestion { Text = "Q", Options = ["a", "b"], CorrectIndex = 0 }]);
        s.TryJoin("Ada", "c1");
        return s;
    }

    private static void AnswerRemaining(GameSession session, string nickname, DateTimeOffset now, bool correct)
    {
        while (session.GetRaceState(nickname) is { Finished: false } race)
        {
            var question = race.Current!;
            var pick = correct ? question.CorrectIndex : question.CorrectIndex == 0 ? 1 : 0;
            Assert.True(session.SubmitRaceAnswer(nickname, pick, now).IsOk);
        }
    }

    private static void TimeoutRemaining(GameSession session, string nickname)
    {
        while (session.GetRaceState(nickname) is { Finished: false } race)
        {
            var endsAt = race.EndsAtUtc!.Value;
            var timedOut = session.TryTimeoutRacePlayer(nickname, endsAt) is not null;
            Assert.True(timedOut);
        }
    }
}
