(() => {
  /**
   * Player screens between questions (#75): the waiting panel, the leaderboard with the
   * "waiting for host" hint and auto-advance countdown, and the final screen with IHK grading.
   */
  function createBoardView({ $, shared }) {
    const waitPanel = $("wait");
    const boardPanel = $("board");
    const boardList = $("board-list");
    const waitHost = $("wait-host");
    const doneEl = $("done");
    const countdown = shared.createAutoAdvanceCountdown($("board-auto-advance"));
    const defaultWaitHint =
      waitPanel?.querySelector(".hint")?.textContent || "Warte auf die nächste Frage…";

    let waitingForHost = false;

    function setWaitHint(text) {
      const hint = waitPanel?.querySelector(".hint");
      if (hint) hint.textContent = text;
    }

    function resetWaitHint() {
      setWaitHint(defaultWaitHint);
    }

    /** Lobby: wait for the game to start. A board that a mid-round sync already showed stays. */
    function showLobbyWait() {
      resetWaitHint();
      waitPanel.classList.remove("hidden");
    }

    /** Race: this player is through, the others are still running. */
    function showRaceFinishedWait() {
      setWaitHint("Du bist durch — warte auf die anderen Läufer…");
      waitPanel.classList.remove("hidden");
    }

    /** A new question starts: hide the screens between questions. */
    function hideForQuestion() {
      waitHost.classList.add("hidden");
      waitingForHost = false;
      resetWaitHint();
      countdown.clear();
      waitPanel.classList.add("hidden");
      boardPanel.classList.add("hidden");
    }

    function showBoard(entries, done, hasMore) {
      countdown.clear();
      waitPanel.classList.add("hidden");
      boardPanel.classList.remove("hidden");
      shared.renderBoardList(boardList, entries);
      doneEl.classList.toggle("hidden", !done);
      waitingForHost = !done;
      if (done) {
        waitHost.classList.add("hidden");
      } else {
        waitHost.textContent = hasMore
          ? "Warte auf den Host (nächste Frage)…"
          : "Warte auf den Host (Abschluss)…";
        waitHost.classList.remove("hidden");
      }
    }

    function showFinished(msg, wasRace) {
      resetWaitHint();
      showBoard(msg.entries || [], true, false);
      shared.renderIhkResults($("ihk-results"), msg.examMode ? msg.ihkResults : null);
      doneEl.textContent = msg.examMode
        ? "Prüfung beendet — siehe IHK-Ergebnis."
        : wasRace
          ? "Rennen beendet — danke!"
          : "Runde beendet — danke!";
    }

    function onAutoAdvanceScheduled(msg) {
      if (!msg?.advancesAtUtc) return;
      waitHost.classList.add("hidden");
      countdown.start(msg.advancesAtUtc);
    }

    function onAutoAdvanceCancelled() {
      countdown.clear();
      if (waitingForHost) {
        waitHost.classList.remove("hidden");
      }
    }

    return {
      hideWait: () => waitPanel.classList.add("hidden"),
      showLobbyWait,
      showRaceFinishedWait,
      hideForQuestion,
      showBoard,
      showFinished,
      onAutoAdvanceScheduled,
      onAutoAdvanceCancelled,
    };
  }

  window.TrainArenaPlayer = Object.assign(window.TrainArenaPlayer || {}, { createBoardView });
})();
