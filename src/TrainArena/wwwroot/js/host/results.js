(() => {
  /**
   * Host results (#75): leaderboard between questions with the auto-advance countdown, the live
   * race scoreboard, and the final screen with review and IHK grading.
   */
  function createResultsView({ $, shared, hub }) {
    const board = $("board");
    const boardList = $("board-list");
    const livePanel = $("live");
    const podium = $("podium");
    const boardHint = $("board-hint");
    const btnNext = $("btn-next");
    const finishedEl = $("finished");
    const reviewEl = $("review");
    const reviewList = $("review-list");
    const raceBoard = $("async-scoreboard");
    const raceList = $("async-scoreboard-list");
    const countdown = shared.createAutoAdvanceCountdown($("board-auto-advance"));

    function clearReview() {
      reviewEl.classList.add("hidden");
      reviewList.replaceChildren();
    }

    function renderReview(items) {
      clearReview();
      if (!items?.length) return;
      reviewEl.classList.remove("hidden");
      items.forEach((r) => {
        const unscored = shared.isUnscoredKind(r.kind);
        const block = document.createElement("details");
        block.className = "review-item";
        block.open = items.length === 1;
        block.innerHTML = `
          <summary>
            <span class="review-num"></span>
            <span class="review-question">
              <span class="review-qtext"></span>
              <span class="review-meta muted"></span>
            </span>
            <span class="review-rate"></span>
          </summary>
          <div class="review-body"></div>`;
        block.querySelector(".review-num").textContent = String(r.index + 1);
        shared.renderRichText(block.querySelector(".review-qtext"), r.text);
        const label = {
          multi: "Mehrfachauswahl", order: "Sortieren", text: "Code-Output",
          poll: "Umfrage", wordcloud: "Wortwolke", estimate: "Schätzen",
        }[r.kind];
        const meta = [label, `${r.answeredCount} von ${r.playerCount} geantwortet`];
        if (unscored) meta.push("ohne Punkte");
        if (r.ihkPoints) meta.push(`${r.ihkPoints} IHK-Punkte`);
        block.querySelector(".review-meta").textContent = meta.filter(Boolean).join(" · ");

        const count = unscored ? r.answeredCount : r.correctCount;
        const total = unscored ? r.playerCount : r.answeredCount;
        const rate = block.querySelector(".review-rate");
        if (total > 0) {
          const pct = Math.round(100 * count / total);
          rate.textContent = `${pct} % ${unscored ? "Beteiligung" : "richtig"}`;
          rate.style.setProperty("--rate", `${pct}%`);
          rate.classList.toggle("unscored", unscored);
        } else {
          rate.textContent = "Keine Antworten";
        }

        const body = block.querySelector(".review-body");
        if (r.kind === "estimate") {
          const reveal = document.createElement("p");
          reveal.className = "estimate-review";
          reveal.textContent = shared.estimateRevealText(r);
          body.append(reveal);
        } else if (r.kind === "wordcloud") {
          const cloud = document.createElement("div");
          shared.renderWordCloud(cloud, r.textAnswers);
          body.append(cloud);
        } else {
          body.append(reviewOptions(r));
        }
        if (["text", "estimate"].includes(r.kind) && r.textAnswers?.length) {
          const typed = document.createElement("div");
          shared.renderTypedAnswers(typed, r.textAnswers, r.kind === "estimate" ? r.unit || "" : null);
          body.append(typed);
        }
        if (r.explanation) {
          const explanation = document.createElement("div");
          explanation.className = "explanation";
          shared.renderExplanation(explanation, r.explanation);
          body.append(explanation);
        }
        if (r.tags?.length) {
          const tags = document.createElement("div");
          tags.className = "tag-row";
          r.tags.forEach((tag) => {
            const chip = document.createElement("span");
            chip.className = "tag-chip";
            chip.textContent = tag;
            tags.append(chip);
          });
          body.append(tags);
        }
        reviewList.append(block);
      });
    }

    function reviewOptions(r) {
      const list = document.createElement("ol");
      list.className = "options review-options";
      const correct = shared.correctIndexesOf(r);
      const ordered = r.kind === "order";
      const indexes = ordered ? correct : (r.options || []).map((_, i) => i);
      const total = (r.counts || []).reduce((n, value) => n + value, 0);
      indexes.forEach((i, place) => {
        const count = r.counts?.[i] || 0;
        const li = document.createElement("li");
        if (r.kind === "poll") {
          li.className = "is-poll";
          li.style.setProperty("--poll-pct", `${total ? (100 * count) / total : 0}%`);
        } else if (correct.includes(i)) {
          li.className = "is-correct";
        }
        li.innerHTML = '<span class="opt-index"></span><span class="opt-text"></span><span class="muted"></span>';
        li.querySelector(".opt-index").textContent = String(place + 1);
        li.querySelector(".opt-text").textContent = r.options?.[i] ?? "";
        li.querySelector(".muted").textContent = `× ${count}${ordered ? " an richtiger Stelle" : ""}`;
        list.append(li);
      });
      return list;
    }

    /** A new question starts: hide everything from the previous round. */
    function reset() {
      countdown.clear();
      livePanel.classList.remove("is-finale");
      podium.classList.add("hidden");
      board.classList.add("hidden");
      boardHint.classList.add("hidden");
      btnNext.classList.add("hidden");
      finishedEl.classList.add("hidden");
      shared.renderIhkResults($("ihk-results"), null);
      clearReview();
    }

    /** @param {boolean} animate rows move from the previous order (not after a reload) */
    function showLeaderboard(msg, animate) {
      countdown.clear();
      board.classList.remove("hidden");
      board.classList.toggle("is-ranking-secret", !msg.showRanking);
      shared.renderBoardList(boardList, msg.showRanking ? msg.entries : [], { animate });
      boardHint.classList.remove("hidden");
      btnNext.classList.remove("hidden");
      btnNext.textContent = msg.hasMoreQuestions
        ? "Nächste Frage"
        : msg.showRanking
          ? "Abschluss zeigen"
          : "Zur Siegerehrung";
    }

    function isFinished() {
      return !finishedEl.classList.contains("hidden");
    }

    function showRaceScoreboard(msg) {
      countdown.clear();
      finishedEl.classList.add("hidden");
      clearReview();
      shared.renderIhkResults($("ihk-results"), null);
      raceList.innerHTML = "";
      (msg.entries || []).forEach((e, i) => {
        const li = document.createElement("li");
        li.innerHTML = `<span class="rank">${i + 1}.</span><span class="race-line"></span>`;
        li.querySelector(".race-line").textContent =
          `${e.nickname} — ${e.score} — ${e.answeredCount}/${e.total}`;
        raceList.appendChild(li);
      });
    }

    function showFinished(msg, wasRace) {
      countdown.clear();
      board.classList.remove("is-ranking-secret");
      if (wasRace) raceBoard?.classList.add("hidden");
      shared.renderBoardList(boardList, msg.entries);
      board.classList.remove("hidden");
      boardHint.classList.add("hidden");
      btnNext.classList.add("hidden");
      finishedEl.classList.remove("hidden");
      $("result-mode").textContent = msg.examMode ? "Prüfung beendet" : wasRace ? "Rennen beendet" : "Finale";
      $("result-title").textContent = $("room-quiz").textContent || "Auswertung";
      const stats = [`${msg.entries.length} Spieler`];
      const scored = (msg.review || []).filter((r) => !shared.isUnscoredKind(r.kind));
      const answers = scored.reduce((sum, r) => sum + r.answeredCount, 0);
      if (answers) {
        const correct = scored.reduce((sum, r) => sum + r.correctCount, 0);
        stats.push(`${Math.round(100 * correct / answers)} % richtig (${correct}/${answers})`);
      }
      $("result-stats").textContent = stats.join(" · ");
      shared.renderIhkResults($("ihk-results"), msg.examMode ? msg.ihkResults : null);
      // An exam ends with grades, not with winners.
      if (!msg.examMode) shared.renderPodium(podium, msg.entries);
      livePanel.classList.add("is-finale");
      renderReview(msg.review);
      window.scrollTo(0, 0);
    }

    function onAutoAdvanceScheduled(msg) {
      if (!msg?.advancesAtUtc) return;
      boardHint.classList.add("hidden");
      countdown.start(msg.advancesAtUtc);
    }

    function onAutoAdvanceCancelled() {
      countdown.clear();
      if (!board.classList.contains("hidden")) {
        boardHint.classList.remove("hidden");
      }
    }

    function bind() {
      btnNext.addEventListener("click", () => hub.nextQuestion());
    }

    return {
      bind,
      reset,
      clearReview,
      isFinished,
      showLeaderboard,
      showRaceScoreboard,
      showFinished,
      onAutoAdvanceScheduled,
      onAutoAdvanceCancelled,
    };
  }

  window.TrainArenaHost = Object.assign(window.TrainArenaHost || {}, { createResultsView });
})();
