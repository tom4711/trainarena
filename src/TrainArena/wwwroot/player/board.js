(() => {
  /**
   * Player screens between questions (#75): the waiting panel, the leaderboard with the
   * "waiting for host" hint and auto-advance countdown, and the final screen with IHK grading.
   */
  function createBoardView({ $, shared, state }) {
    const waitPanel = $("wait");
    const boardPanel = $("board");
    const boardList = $("board-list");
    const podium = $("podium");
    const myPlace = $("my-place");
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
      $("wait-count").textContent = `${state.lobbyPlayers.length} Spieler`;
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

    /** @param {boolean} [animate] rows move from the previous order (not after a reload) */
    function showBoard(entries, done, hasMore, animate = false) {
      countdown.clear();
      waitPanel.classList.add("hidden");
      podium.classList.add("hidden");
      myPlace.classList.add("hidden");
      boardPanel.classList.remove("hidden", "is-ranking-secret");
      window.scrollTo(0, 0);
      shared.renderBoardList(boardList, entries, { animate, me: state.nickname });
      doneEl.classList.toggle("hidden", !done);
      $("another-room").classList.toggle("hidden", !done);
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

    /** After the last question the ranking stays secret until the podium. */
    function showBeforePodium() {
      showBoard([], false, false);
      boardPanel.classList.add("is-ranking-secret");
      waitHost.textContent = "Gleich kommt die Siegerehrung…";
    }

    function showFinished(msg, wasRace) {
      resetWaitHint();
      const entries = msg.entries || [];
      showBoard(entries, true, false);
      // An exam ends with grades, not with winners.
      if (!msg.examMode) {
        shared.renderPodium(podium, entries, { me: state.nickname });
        const place = entries.findIndex((e) => shared.isSameNickname(e.nickname, state.nickname)) + 1;
        myPlace.textContent = `Dein Platz: ${place} von ${entries.length}`;
        myPlace.classList.toggle("hidden", place === 0);
      }
      shared.renderIhkResults($("ihk-results"), msg.examMode ? msg.ihkResults : null, state.nickname);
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
      showBeforePodium,
      showFinished,
      onAutoAdvanceScheduled,
      onAutoAdvanceCancelled,
    };
  }

  window.TrainArenaPlayer = Object.assign(window.TrainArenaPlayer || {}, { createBoardView });
})();
