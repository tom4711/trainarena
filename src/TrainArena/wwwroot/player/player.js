(() => {
  /**
   * Player page entry (#75): builds the views from player/*.js, owns the shared page state and
   * wires the hub events, including the race-mode flow between questions.
   */
  const $ = (id) => document.getElementById(id);
  const shared = window.TrainArenaShared;
  const { HubEvents, createHubClient } = window.TrainArenaHub;
  const { createJoin, createPowerUps, createQuestionView, createBoardView } = window.TrainArenaPlayer;

  const hub = createHubClient();
  const audio = window.TrainArenaAudio.createAudioController({ role: "player" });
  window.TrainArenaAudio.bindPlayerMute(audio, $("btn-audio-mute"));

  /** Page state the views share. */
  const state = {
    nickname: "",
    lobbyPlayers: [],
    answered: false,
    questionOpen: false,
    optionCount: 0,
    questionIndex: 0,
    raceMode: false,
  };

  const answerStatus = $("answer-status");
  const status = {
    set(className, text) {
      answerStatus.className = className;
      answerStatus.textContent = text;
    },
    toast(text) {
      status.set("is-pu-toast", text);
    },
  };

  const join = createJoin({ $, hub, audio, state });
  const powerUps = createPowerUps({ $, shared, hub, audio, state, status });
  const question = createQuestionView({ $, shared, hub, audio, state, status, powerUps });
  const board = createBoardView({ $, shared, state });
  const beat = shared.createRevealBeat();
  /** A question is on screen whose solution has not been shown yet. */
  let awaitingReveal = false;

  // Race mode has no leaderboard between questions. A QuestionEnded that is followed directly by
  // the next QuestionStarted means a race; the player then gets a short beat to read the
  // explanation before the next question replaces it (client-side, no server delay).
  let expectNextQuestionWithoutLeaderboard = false;
  const ASYNC_FEEDBACK_BEAT_MS = 1200;
  let pendingQuestionStarted = null;
  let pendingQuestionStartedTimer = null;

  function applyQuestionStarted(msg) {
    beat.cancel();
    awaitingReveal = true;
    state.questionIndex = msg.index ?? 0;
    if (expectNextQuestionWithoutLeaderboard) {
      state.raceMode = true;
    }
    expectNextQuestionWithoutLeaderboard = false;
    state.answered = false;
    state.questionOpen = true;
    state.optionCount = (msg.options || []).length;
    state.questionKind = msg.kind || "single";
    powerUps.clearActive();
    board.hideForQuestion();
    question.show(msg);
  }

  hub.on(HubEvents.QuestionStarted, (msg) => {
    const holdForFeedback =
      (expectNextQuestionWithoutLeaderboard || state.raceMode) && question.explanationVisible();
    if (holdForFeedback) {
      pendingQuestionStarted = msg;
      if (!pendingQuestionStartedTimer) {
        pendingQuestionStartedTimer = setTimeout(() => {
          pendingQuestionStartedTimer = null;
          const next = pendingQuestionStarted;
          pendingQuestionStarted = null;
          if (next) applyQuestionStarted(next);
        }, ASYNC_FEEDBACK_BEAT_MS);
      }
      return;
    }
    if (pendingQuestionStartedTimer) {
      clearTimeout(pendingQuestionStartedTimer);
      pendingQuestionStartedTimer = null;
    }
    pendingQuestionStarted = null;
    applyQuestionStarted(msg);
  });

  hub.on(HubEvents.Joined, (msg) => join.onJoined(msg));
  hub.on(HubEvents.QuestionPaused, (msg) => question.onPaused(msg));
  hub.on(HubEvents.QuestionResumed, (msg) => question.onResumed(msg));
  hub.on(HubEvents.JoinError, (msg) => join.showError(msg.error || "Beitritt fehlgeschlagen"));

  hub.on(HubEvents.LobbyState, (msg) => {
    state.lobbyPlayers = (msg?.players || [])
      .filter((p) => p && p.isConnected !== false)
      .map((p) => p.nickname)
      .filter(Boolean);
    if (state.raceMode || state.questionOpen || beat.isRunning()) {
      return;
    }
    expectNextQuestionWithoutLeaderboard = false;
    state.optionCount = 0;
    join.hide();
    question.hide();
    powerUps.hide();
    powerUps.hideTargetPicker();
    board.showLobbyWait();
  });

  hub.on(HubEvents.RaceScoreboard, () => {
    state.raceMode = true;
  });

  hub.on(HubEvents.AnswerAccepted, (msg) => question.onAnswerAccepted(msg));

  hub.on(HubEvents.QuestionEnded, (msg) => {
    expectNextQuestionWithoutLeaderboard = true;
    state.questionOpen = false;
    state.optionCount = 0;
    question.end(msg);
    question.markSolution(msg);
    const idx = msg?.index ?? 0;
    const total = msg?.totalQuestions ?? 0;
    if (state.raceMode && total > 0 && idx + 1 >= total) {
      // Through the last race question: wait for the other runners.
      question.hide();
      powerUps.hideTargetPicker();
      board.showRaceFinishedWait();
      expectNextQuestionWithoutLeaderboard = false;
    }
  });

  function leaveQuestionScreens() {
    question.hide();
    powerUps.hide();
  }

  hub.on(HubEvents.Leaderboard, (msg) => {
    state.raceMode = false;
    // A phone that was offline when the question closed gets only this message.
    state.questionOpen = false;
    expectNextQuestionWithoutLeaderboard = false;
    const entries = msg.entries || [];
    // Solution first, leaderboard after a beat; at once when a reload lands on the leaderboard.
    const animate = awaitingReveal;
    if (awaitingReveal) {
      question.showVerdict(entries.find((e) => shared.isSameNickname(e.nickname, state.nickname)));
      powerUps.hideTargetPicker();
      beat.begin();
    }
    awaitingReveal = false;
    beat.run(() => {
      leaveQuestionScreens();
      if (msg.showRanking) board.showBoard(entries, false, msg.hasMoreQuestions, animate);
      else board.showBeforePodium();
    });
  });

  hub.on(HubEvents.GameFinished, (msg) => {
    beat.cancel();
    awaitingReveal = false;
    const wasRace = state.raceMode;
    state.raceMode = false;
    expectNextQuestionWithoutLeaderboard = false;
    leaveQuestionScreens();
    board.showFinished(msg, wasRace);
  });

  hub.on(HubEvents.AutoAdvanceScheduled, (msg) => beat.run(() => board.onAutoAdvanceScheduled(msg)));
  hub.on(HubEvents.AutoAdvanceCancelled, () => beat.run(() => board.onAutoAdvanceCancelled()));

  hub.on(HubEvents.InventoryUpdate, (msg) => powerUps.onInventory(msg));

  hub.on(HubEvents.PowerUpUsed, (msg) => {
    if (!msg.ok) return;
    question.extendDeadline(msg.endsAtUtc);
    powerUps.onUsed(msg);
  });

  hub.on(HubEvents.PowerUpFx, (msg) => powerUps.onFx(msg));
  hub.on(HubEvents.PowerUpError, (msg) => powerUps.onError(msg));

  hub.on(HubEvents.ArenaEvent, (msg) => {
    question.extendDeadline(msg.endsAtUtc);
    if (!state.questionOpen) return;
    if (msg.powerUpId === "boost_all") {
      status.toast("Team-Boost aktiv — Punkte ×1,5");
    } else if (msg.powerUpId === "time_plus") {
      status.toast("Host: Zeit +5 Sekunden");
    }
  });

  join.bind();
  powerUps.bind();
  join.showVersion();

  hub.onReconnected(() => join.rejoinAfterReconnect());

  hub
    .start()
    .then(() => join.resume())
    .catch((err) => join.connectionFailed(err));
})();
