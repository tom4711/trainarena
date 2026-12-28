(() => {
  /**
   * The one place that knows the SignalR wire names (#75). Server→client event names mirror
   * IGameClient; server methods mirror GameHub. Pages subscribe with `client.on(HubEvents.X, fn)`
   * and call the typed methods instead of `connection.invoke("Name", …)`.
   */
  const HubEvents = Object.freeze({
    RoomCreated: "RoomCreated",
    JoinError: "JoinError",
    Joined: "Joined",
    LobbyState: "LobbyState",
    QuestionStarted: "QuestionStarted",
    AnswerAccepted: "AnswerAccepted",
    QuestionPaused: "QuestionPaused",
    QuestionResumed: "QuestionResumed",
    QuestionEnded: "QuestionEnded",
    Leaderboard: "Leaderboard",
    GameFinished: "GameFinished",
    HostResults: "HostResults",
    // Race mode scoreboard; the wire name predates the "race" naming.
    RaceScoreboard: "AsyncScoreboard",
    InventoryUpdate: "InventoryUpdate",
    PowerUpUsed: "PowerUpUsed",
    PowerUpFx: "PowerUpFx",
    PowerUpError: "PowerUpError",
    ArenaEvent: "ArenaEvent",
    AutoAdvanceScheduled: "AutoAdvanceScheduled",
    AutoAdvanceCancelled: "AutoAdvanceCancelled",
  });

  const knownEvents = new Set(Object.values(HubEvents));

  function createHubClient(url = "/hubs/game") {
    const connection = new signalR.HubConnectionBuilder()
      .withUrl(url)
      .withAutomaticReconnect()
      .build();

    return {
      on(event, handler) {
        if (!knownEvents.has(event)) throw new Error(`Unbekanntes Hub-Ereignis: ${event}`);
        connection.on(event, handler);
      },
      onReconnected: (handler) => connection.onreconnected(handler),
      start: () => connection.start(),

      // Host
      createRoom: (quizId, powerUps, autoAdvance, exam, race) =>
        connection.invoke("CreateRoom", quizId, powerUps, autoAdvance, exam, race),
      rejoinHost: (code, hostToken) => connection.invoke("RejoinHost", code, hostToken || null),
      startGame: () => connection.invoke("StartGame"),
      nextQuestion: () => connection.invoke("NextQuestion"),
      pauseQuestion: () => connection.invoke("PauseQuestion"),
      resumeQuestion: () => connection.invoke("ResumeQuestion"),
      hostArenaEvent: (powerUpId) => connection.invoke("HostArenaEvent", powerUpId),

      // Player
      joinRoom: (code, nickname) => connection.invoke("JoinRoom", code, nickname),
      rejoinRoom: (code, nickname, rejoinToken) =>
        connection.invoke("RejoinRoom", code, nickname, rejoinToken || null),
      /** questionIndex: the question on screen, so a late answer never counts for the next one. */
      submitAnswer: (optionIndex, questionIndex) =>
        connection.invoke("SubmitAnswer", optionIndex, questionIndex),
      /** Multi-select: all chosen option indexes at once. */
      submitChoices: (optionIndexes, questionIndex) =>
        connection.invoke("SubmitChoices", optionIndexes, questionIndex),
      /** Code output / word cloud: the typed text. */
      submitText: (text, questionIndex) => connection.invoke("SubmitText", text, questionIndex),
      /** Estimate: the typed number. */
      submitEstimate: (value, questionIndex) => connection.invoke("SubmitEstimate", value, questionIndex),
      usePowerUp: (powerUpId, targetNickname) =>
        connection.invoke("UsePowerUp", powerUpId, targetNickname),
      listRaceDisruptTargets: () => connection.invoke("ListAsyncDisruptTargets"),
    };
  }

  window.TrainArenaHub = { HubEvents, createHubClient };
})();
