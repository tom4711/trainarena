(() => {
  /**
   * Host page entry (#75): builds the views from js/host/*.js and wires them to the hub events.
   * The views own their DOM; this file owns the page-level flow (setup → lobby → live → finished).
   */
  const $ = (id) => document.getElementById(id);
  const shared = window.TrainArenaShared;
  const { HubEvents, createHubClient } = window.TrainArenaHub;
  const { createLobby, createSetup, createQuestionView, createResultsView, createStage } = window.TrainArenaHost;

  const hub = createHubClient();
  const audio = window.TrainArenaAudio.createAudioController({ role: "host" });
  window.TrainArenaAudio.bindHostControls(audio, {
    muteBtn: $("btn-audio-mute"),
    volumeInput: $("audio-volume"),
  });

  const lobby = createLobby({ $ });
  const setup = createSetup({ $, lobby });
  const question = createQuestionView({ $, shared, hub });
  const results = createResultsView({ $, shared, hub });
  const stage = createStage({ $ });

  const setupPanel = $("setup");
  const livePanel = $("live");
  const btnStart = lobby.btnStart;

  let roomCode = lobby.storedRoom();
  let raceMode = false;
  const beat = shared.createRevealBeat();
  /** A question is on screen whose solution has not been shown yet. */
  let awaitingReveal = false;

  function showLive() {
    setupPanel.classList.add("hidden");
    livePanel.classList.remove("hidden");
  }

  /** In a race every player has their own question, so the shared question view is hidden. */
  function setRaceLayout(active) {
    const hideIds = [
      "question-text",
      "question-image",
      "options",
      "timer",
      "reveal",
      "question-explanation",
      "arena-actions",
      "board",
      "btn-next",
    ];
    hideIds.forEach((id) => {
      $(id)?.classList.toggle("hidden", active);
    });
    $("async-scoreboard")?.classList.toggle("hidden", !active);
  }

  // Set while a reload/reconnect asks the server for the old room; a JoinError then means it is gone.
  let rejoining = false;

  function enterRoom(code, hostToken) {
    roomCode = code;
    lobby.showRoom(code, hostToken);
    setup.lock();
    btnStart.classList.remove("hidden");
  }

  hub.on(HubEvents.RoomCreated, (msg) => {
    rejoining = false;
    lobby.rememberQuiz(setup.selectedQuizTitle(), setup.startButtonLabel());
    lastFinished = null;
    lastHostResults = null;
    updateExportButton();
    results.clearReview();
    enterRoom(msg.code, msg.hostToken);
    lobby.setStatus("0 Spieler verbunden — warte auf Beitritte…");
    // User just clicked „Raum erstellen“ — unlock + start BGM (autoplay policy).
    audio.startBgm();
  });

  hub.on(HubEvents.LobbyState, (msg) => lobby.renderPlayers(msg));

  hub.on(HubEvents.JoinError, (msg) => {
    if (rejoining) {
      rejoining = false;
      lobby.forgetRoom();
      roomCode = "";
      lobby.setStatus(`${msg.error || "Raum nicht mehr verfügbar"} — bitte Seite neu laden.`, "is-error");
      return;
    }
    lobby.setStatus(msg.error || "Fehler", "is-error");
    if (!roomCode && !setup.quizSelect.disabled) {
      setup.btnCreate.disabled = false;
    }
    if (!livePanel.classList.contains("hidden")) {
      btnStart.disabled = false;
    }
  });

  hub.on(HubEvents.QuestionStarted, (msg) => {
    if (raceMode) return;
    beat.cancel();
    awaitingReveal = true;
    // Layout first: leaving race layout unhides the board, which reset() hides again.
    setRaceLayout(false);
    results.reset();
    showLive();
    question.show(msg);
    stage.showQuestion();
  });

  hub.on(HubEvents.QuestionEnded, (msg) => {
    question.reveal(msg);
    stage.fit();
  });

  hub.on(HubEvents.Leaderboard, (msg) => {
    if (raceMode) return;
    question.setArenaVisible(false);
    // Solution first, leaderboard after a beat; at once when a reload lands on the leaderboard.
    const animate = awaitingReveal;
    if (awaitingReveal) beat.begin();
    awaitingReveal = false;
    beat.run(() => {
      stage.showLeaderboard(msg.showRanking);
      results.showLeaderboard(msg, animate);
      stage.fit();
    });
  });

  hub.on(HubEvents.RaceScoreboard, (msg) => {
    if (results.isFinished()) return;
    raceMode = true;
    showLive();
    btnStart.classList.add("hidden");
    stage.leave();
    question.setArenaVisible(false);
    question.hideReveal();
    results.showRaceScoreboard(msg);
    setRaceLayout(true);
    question.setProgress("Async-Rennen läuft");
  });

  hub.on(HubEvents.AutoAdvanceScheduled, (msg) => beat.run(() => results.onAutoAdvanceScheduled(msg)));
  hub.on(HubEvents.AutoAdvanceCancelled, () => beat.run(() => results.onAutoAdvanceCancelled()));

  // Results export: GameFinished (everyone) + HostResults (host only, per-player detail).
  const btnExportResults = $("btn-export-results");
  let lastFinished = null;
  let lastHostResults = null;
  function updateExportButton() {
    btnExportResults?.classList.toggle("hidden", !(lastFinished && lastHostResults));
  }
  btnExportResults?.addEventListener("click", () => {
    const { resultsCsv } = window.TrainArenaHost;
    resultsCsv.download(resultsCsv.buildResultsCsv(lastFinished, lastHostResults), resultsCsv.fileName());
  });
  hub.on(HubEvents.HostResults, (msg) => {
    lastHostResults = msg;
    updateExportButton();
  });

  hub.on(HubEvents.GameFinished, (msg) => {
    beat.cancel();
    awaitingReveal = false;
    lastFinished = msg;
    updateExportButton();
    showLive();
    btnStart.classList.add("hidden");
    stage.leave();
    question.setArenaVisible(false);
    results.showFinished(msg, raceMode);
    question.setProgress(msg.examMode ? "Prüfung beendet" : raceMode ? "Rennen beendet" : "Finale");
  });

  hub.on(HubEvents.QuestionPaused, (msg) => question.onPaused(msg));
  hub.on(HubEvents.QuestionResumed, (msg) => question.onResumed(msg));
  hub.on(HubEvents.PowerUpFx, (msg) => question.onPowerUpFx(msg));
  hub.on(HubEvents.ArenaEvent, (msg) => question.onArenaEvent(msg));
  hub.on(HubEvents.PowerUpUsed, (msg) => question.onPowerUpUsed(msg));
  hub.on(HubEvents.PowerUpError, (msg) => question.onPowerUpError(msg));

  setup.btnCreate.addEventListener("click", () => {
    for (const input of document.querySelectorAll("#powerup-setup input")) {
      if ($("pu-enabled").checked && !input.checkValidity()) {
        if ($("powerup-setup").hidden) $("edit-power").click();
        input.reportValidity();
        return;
      }
    }
    const config = setup.readRoomConfig();
    if (!config.quizId) {
      lobby.setStatus("Bitte zuerst ein Quiz wählen.", "is-error");
      return;
    }
    audio.unlock();
    lobby.setStatus("Raum wird erstellt…", "is-loading");
    setup.btnCreate.disabled = true;
    raceMode = config.race.enabled;
    hub
      .createRoom(config.quizId, config.powerUps, config.autoAdvance, config.exam, config.race)
      .catch((err) => {
        setup.btnCreate.disabled = false;
        lobby.setStatus(`Raum erstellen fehlgeschlagen: ${err}`, "is-error");
      });
  });

  btnStart.addEventListener("click", () => {
    btnStart.disabled = true;
    hub.startGame().catch((err) => {
      btnStart.disabled = false;
      lobby.setStatus(`Start fehlgeschlagen: ${err}`, "is-error");
    });
  });

  setup.bind();
  question.bind();
  results.bind();
  stage.bind();

  hub.onReconnected(async () => {
    if (!roomCode) return;
    try {
      await hub.rejoinHost(roomCode, lobby.storedToken());
      lobby.setStatus("Wieder verbunden.", "is-ok");
    } catch (err) {
      lobby.setStatus(`Reconnect fehlgeschlagen: ${err}`, "is-error");
    }
  });

  $("new-round").addEventListener("click", () => {
    lobby.forgetRoom();
    location.reload();
  });

  const btnShutdown = $("btn-shutdown");
  if (btnShutdown) {
    btnShutdown.addEventListener("click", async () => {
      if (!confirm("TrainArena-Server wirklich beenden?\nOffene Spiele enden sofort.")) return;
      btnShutdown.disabled = true;
      try {
        const res = await fetch("/api/shutdown", { method: "POST" });
        if (!res.ok) throw new Error(`HTTP ${res.status}`);
        lobby.setStatus("Server wird beendet…", "is-ok");
        document.body.classList.add("is-shutting-down");
      } catch (err) {
        btnShutdown.disabled = false;
        lobby.setStatus(`Beenden fehlgeschlagen: ${err}`, "is-error");
      }
    });
  }

  Promise.all([hub.start(), setup.loadQuizzes()])
    .then(async () => {
      if (!roomCode) {
        if (setup.quizSelect.disabled) return;
        lobby.setStatus("Verbunden", "is-ok");
        return;
      }
      try {
        rejoining = true;
        await hub.rejoinHost(roomCode, lobby.storedToken());
        if (!roomCode) return; // JoinError: room gone or token rejected
        enterRoom(roomCode);
        lobby.setStatus("Wieder verbunden — warte auf Spieler…", "is-ok");
      } catch {
        lobby.forgetRoom();
        roomCode = "";
        lobby.setStatus("Verbunden", "is-ok");
      }
    })
    .catch((err) => {
      lobby.setStatus(`Verbindung fehlgeschlagen: ${err}`, "is-error");
      setup.btnCreate.disabled = true;
    });
})();
