namespace TrainArena.Game.PowerUps;

/// <summary>
/// Power-up rules for one room: inventories, self-effects, Disrupt/Shield, host events,
/// score modifiers and streak rewards. Not thread-safe on its own — <see cref="GameSession"/>
/// only calls it while holding its lock, and the mutable state never leaves this class.
/// </summary>
internal sealed class PowerUpEngine
{
    private readonly Dictionary<string, PlayerPowerUpState> _states =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Random _random;
    private int _hostEventsUsedThisQuestion;
    private bool _boostAllActive;

    public PowerUpEngine(PowerUpRoomConfig config, Random random)
    {
        Config = config;
        _random = random;
    }

    public PowerUpRoomConfig Config { get; }

    public bool HasState(string nickname) => _states.ContainsKey(nickname);

    public PowerUpStateSnapshot? Snapshot(string nickname) =>
        _states.TryGetValue(nickname, out var state) ? PowerUpStateSnapshot.From(state) : null;

    public bool IsDisrupted(string nickname) =>
        _states.TryGetValue(nickname, out var state) && state.DisruptedThisQuestion;

    /// <summary>New player: inventory starts with the room's starter set (empty when power-ups are off).</summary>
    public void GrantStarter(string nickname)
    {
        var state = new PlayerPowerUpState();
        state.EnsurePlayerKeys();
        if (Config.Enabled)
        {
            foreach (var id in PowerUpCatalog.PlayerIds)
            {
                if (Config.Starter.TryGetValue(id, out var count))
                {
                    state.Inventory[id] = count;
                }
            }
        }

        _states[nickname] = state;
    }

    /// <summary>Returning player without state (defensive): create an empty inventory.</summary>
    public void EnsureState(string nickname)
    {
        if (_states.ContainsKey(nickname))
        {
            return;
        }

        var state = new PlayerPowerUpState();
        state.EnsurePlayerKeys();
        _states[nickname] = state;
    }

    /// <summary>Sync round: a new question clears every per-question effect and the host budget.</summary>
    public void ResetForNewQuestion()
    {
        foreach (var state in _states.Values)
        {
            ClearPerQuestionFlags(state);
        }

        _hostEventsUsedThisQuestion = 0;
        _boostAllActive = false;
    }

    /// <summary>Race: one player moved on to their next question.</summary>
    public void ResetPlayerForNextQuestion(string nickname)
    {
        if (_states.TryGetValue(nickname, out var state))
        {
            ClearPerQuestionFlags(state);
        }
    }

    /// <summary>Unused Double expires when the question closes.</summary>
    public void ClearDoubleForAll()
    {
        foreach (var state in _states.Values)
        {
            state.DoubleActive = false;
        }
    }

    /// <summary>
    /// Use a player power-up on <paramref name="question"/>. The caller has already checked that
    /// power-ups are on and the actor may act. <paramref name="disruptCandidates"/> is only evaluated
    /// for Disrupt; <paramref name="extendClock"/> only for ExtraTime and returns the new end (or null
    /// when the clock was not extended).
    /// </summary>
    public (bool ok, GameError? error, PowerUpUseResult? result) UsePlayerPowerUp(
        string actorNickname,
        PowerUpId powerUpId,
        string? requestedTarget,
        QuizQuestion question,
        Func<IReadOnlyList<string>> disruptCandidates,
        Func<DateTimeOffset?> extendClock)
    {
        if (!_states.TryGetValue(actorNickname, out var state))
        {
            return (false, GameError.NotInRoom, null);
        }

        if (PowerUpCatalog.Get(powerUpId).Kind != PowerUpKind.Player)
        {
            return (false, GameError.NotPlayerPowerUp, null);
        }

        if (state.Inventory[powerUpId] < 1)
        {
            return (false, GameError.NoPowerUpsLeft, null);
        }

        var isSelfEffect = powerUpId is PowerUpId.FiftyFifty or PowerUpId.Double or PowerUpId.ExtraTime;
        if (isSelfEffect && state.HasSelfEffectActive)
        {
            return (false, GameError.SelfEffectAlreadyUsed, null);
        }

        if (powerUpId == PowerUpId.Disrupt)
        {
            return UseDisrupt(actorNickname, state, requestedTarget, disruptCandidates());
        }

        if (powerUpId == PowerUpId.FiftyFifty
            && question.Kind is QuestionKind.Ordering or QuestionKind.Text or QuestionKind.Poll or QuestionKind.WordCloud)
        {
            return (false, GameError.FiftyFiftyNotForKind, null);
        }

        var wrongCount = question.Options.Length - question.CorrectIndexes.Distinct().Count();
        var neededWrong = question.Kind == QuestionKind.MultiSelect ? 2 : 1;
        if (powerUpId == PowerUpId.FiftyFifty && (question.Options.Length < 3 || wrongCount < neededWrong))
        {
            return (false, GameError.FiftyFiftyNeedsOptions, null);
        }

        DateTimeOffset? newEndsAt = null;
        if (powerUpId == PowerUpId.ExtraTime)
        {
            // Extend first: when the room already used its extra time, the player keeps the power-up.
            newEndsAt = extendClock();
            if (newEndsAt is null)
            {
                return (false, GameError.ExtraTimeAlreadyUsed, null);
            }
        }

        state.Inventory[powerUpId]--;

        int[]? masked = null;

        switch (powerUpId)
        {
            case PowerUpId.FiftyFifty:
            {
                var optionCount = question.Options.Length;
                var maskCount = optionCount >= 4 ? 2 : 1;
                // Multi-select keeps at least one wrong option visible, or 50/50 would give the answer away.
                var maskable = question.Kind == QuestionKind.MultiSelect ? wrongCount - 1 : wrongCount;
                masked = PickWrongIndexes(question.CorrectIndexes, optionCount, Math.Min(maskCount, maskable));
                state.MaskedWrongIndexes = masked;
                break;
            }
            case PowerUpId.Double:
                state.DoubleActive = true;
                break;
            case PowerUpId.ExtraTime:
                state.UsedExtraTimeThisQuestion = true;
                break;
            case PowerUpId.Shield:
                state.HasShield = true;
                break;
        }

        return (
            true,
            null,
            new PowerUpUseResult(powerUpId, masked, newEndsAt, actorNickname, null, false));
    }

    /// <summary>
    /// Host arena event. The caller has checked power-ups/host events are on, the question is active
    /// and the caller is the host. <paramref name="extendClock"/> applies TimePlus.
    /// </summary>
    public (bool ok, GameError? error, DateTimeOffset? newEndsAtUtc) UseHostEvent(
        PowerUpId powerUpId,
        Func<DateTimeOffset?> extendClock)
    {
        if (_hostEventsUsedThisQuestion >= Config.MaxHostEventPerQuestion)
        {
            return (false, GameError.HostBudgetExhausted, null);
        }

        if (PowerUpCatalog.Get(powerUpId).Kind != PowerUpKind.Host)
        {
            return (false, GameError.NotHostEvent, null);
        }

        DateTimeOffset? newEndsAt = null;
        switch (powerUpId)
        {
            case PowerUpId.BoostAll:
                _boostAllActive = true;
                break;
            case PowerUpId.TimePlus:
                newEndsAt = extendClock();
                break;
            default:
                return (false, GameError.UnknownHostEvent, null);
        }

        _hostEventsUsedThisQuestion++;
        return (true, null, newEndsAt);
    }

    /// <summary>
    /// Apply Double / Team-Boost to <paramref name="basePoints"/> and consume the one-shot effects
    /// (Disrupt, Double). In exam mode only the effects are cleared; points stay unchanged.
    /// </summary>
    public int ApplyScoreModifiers(string nickname, int basePoints, bool examMode)
    {
        _states.TryGetValue(nickname, out var state);
        if (examMode)
        {
            if (state is not null)
            {
                state.DisruptedThisQuestion = false;
                state.DoubleActive = false;
            }

            return basePoints;
        }

        if (state is not null)
        {
            state.DisruptedThisQuestion = false;
        }

        var points = basePoints;
        if (points > 0)
        {
            if (state is { DoubleActive: true })
            {
                points *= 2;
                state.DoubleActive = false;
            }

            if (_boostAllActive)
            {
                points = (int)Math.Floor(points * 1.5);
            }
        }
        else if (state is not null)
        {
            state.DoubleActive = false;
        }

        return points;
    }

    /// <summary>
    /// Advance (or reset) the player's correct-answer streak; every
    /// <see cref="PowerUpRoomConfig.StreakRewardEvery"/> correct answers grant a random power-up from the pool.
    /// </summary>
    public StreakGrant? AdvanceStreak(string nickname, bool answeredCorrectly)
    {
        var every = Config.StreakRewardEvery;
        var pool = Config.StreakRewardPool;
        if (!Config.Enabled || every <= 0 || pool.Count == 0)
        {
            return null;
        }

        if (!_states.TryGetValue(nickname, out var state))
        {
            return null;
        }

        state.Streak = answeredCorrectly ? state.Streak + 1 : 0;
        if (state.Streak == 0 || state.Streak % every != 0)
        {
            return null;
        }

        var pick = pool[_random.Next(pool.Count)];
        if (state.Inventory[pick] >= Config.MaxStackPerType)
        {
            return null;
        }

        state.Inventory[pick]++;
        return new StreakGrant(nickname, pick);
    }

    private (bool ok, GameError? error, PowerUpUseResult? result) UseDisrupt(
        string actorNickname,
        PlayerPowerUpState actorState,
        string? requestedTarget,
        IReadOnlyList<string> candidates)
    {
        var (target, error) = ResolveDisruptTarget(requestedTarget, candidates);
        if (error is not null)
        {
            return (false, error, null);
        }

        if (!_states.TryGetValue(target!, out var targetState))
        {
            return (false, GameError.TargetNotFound, null);
        }

        actorState.Inventory[PowerUpId.Disrupt]--;
        var blocked = targetState.HasShield;
        if (blocked)
        {
            targetState.HasShield = false;
        }
        else
        {
            targetState.DisruptedThisQuestion = true;
        }

        return (
            true,
            null,
            new PowerUpUseResult(
                PowerUpId.Disrupt,
                null,
                null,
                actorNickname,
                target,
                blocked));
    }

    private (string? targetNickname, GameError? error) ResolveDisruptTarget(
        string? requested,
        IReadOnlyList<string> candidates)
    {
        if (candidates.Count == 0)
        {
            return (null, GameError.NoValidTarget);
        }

        if (string.IsNullOrWhiteSpace(requested))
        {
            return (candidates[_random.Next(candidates.Count)], null);
        }

        var match = candidates.FirstOrDefault(n =>
            string.Equals(n, requested.Trim(), StringComparison.OrdinalIgnoreCase));
        return match is null ? (null, GameError.InvalidTarget) : (match, null);
    }

    private int[] PickWrongIndexes(IReadOnlyList<int> correctIndexes, int optionCount, int maskCount)
    {
        var wrong = Enumerable.Range(0, optionCount).Where(i => !correctIndexes.Contains(i)).ToList();
        for (var i = wrong.Count - 1; i > 0; i--)
        {
            var j = _random.Next(i + 1);
            (wrong[i], wrong[j]) = (wrong[j], wrong[i]);
        }

        return wrong.Take(maskCount).ToArray();
    }

    private static void ClearPerQuestionFlags(PlayerPowerUpState state)
    {
        state.DoubleActive = false;
        state.MaskedWrongIndexes = null;
        state.UsedExtraTimeThisQuestion = false;
        state.DisruptedThisQuestion = false;
    }
}
