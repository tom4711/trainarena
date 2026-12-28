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

    function ihkBox() {
      let box = $("ihk-results");
      if (!box) {
        box = document.createElement("div");
        box.id = "ihk-results";
        box.className = "ihk-results";
        finishedEl.insertAdjacentElement("afterend", box);
      }
      return box;
    }

    function clearReview() {
      reviewEl.classList.add("hidden");
      reviewList.innerHTML = "";
    }

    function renderReview(items) {
      reviewList.innerHTML = "";
      if (!items || !items.length) {
        reviewEl.classList.add("hidden");
        return;
      }
      items.forEach((r) => {
        if (r.kind === "poll" || r.kind === "wordcloud") {
          reviewList.appendChild(renderUnscoredReview(r));
          return;
        }
        if (r.kind === "estimate") {
          reviewList.appendChild(renderEstimateReview(r));
          return;
        }
        const pct =
          r.answeredCount > 0 ? Math.round((100 * r.correctCount) / r.answeredCount) + " %" : "—";
        const block = document.createElement("article");
        block.className = "review-item";
        const correctSet = shared.correctIndexesOf(r);
        const opts =
          r.kind === "order"
            ? // Ordering: the solution in order; count = how often the item sat at its place.
              correctSet
                .map((i, place) => {
                  const count = (r.counts && r.counts[i]) || 0;
                  return `<li class="is-correct"><span class="opt-index">${place + 1}</span> ${shared.escapeHtml((r.options || [])[i] ?? "")} <span class="muted">× ${count} an richtiger Stelle</span></li>`;
                })
                .join("")
            : (r.options || [])
                .map((opt, i) => {
                  const count = (r.counts && r.counts[i]) || 0;
                  const correct = correctSet.includes(i) ? "is-correct" : "";
                  return `<li class="${correct}"><span class="opt-index">${i + 1}</span> ${shared.escapeHtml(opt)} <span class="muted">× ${count}</span></li>`;
                })
                .join("");
        const tags = (r.tags || [])
          .map((t) => `<span class="tag-chip">${shared.escapeHtml(t)}</span>`)
          .join("");
        const expl = r.explanation
          ? `<div class="explanation"><strong>Erklärung:</strong> <span class="explanation-body"></span></div>`
          : "";
        const ihkPts = r.ihkPoints ? `<span class="muted"> · ${r.ihkPoints} IHK-Pkte</span>` : "";
        block.innerHTML = `
      <h4><span class="review-num">${r.index + 1}.</span> <span class="review-qtext"></span></h4>
      <p class="muted">${pct} richtig · ${r.answeredCount} von ${r.playerCount} geantwortet${r.kind === "multi" ? " · Mehrfachauswahl" : r.kind === "order" ? " · Sortieren" : r.kind === "text" ? " · Code-Output" : ""}${ihkPts}</p>
      <div class="tag-row">${tags}</div>
      <ol class="options review-options">${opts}</ol>
      ${expl}`;
        shared.renderRichText(block.querySelector(".review-qtext"), r.text);
        if (r.kind === "text" && r.textAnswers?.length) {
          const typed = document.createElement("div");
          shared.renderTypedAnswers(typed, r.textAnswers);
          block.querySelector(".review-options").insertAdjacentElement("afterend", typed);
        }
        if (r.explanation) {
          shared.renderRichText(block.querySelector(".explanation-body"), r.explanation);
        }
        reviewList.appendChild(block);
      });
      reviewEl.classList.remove("hidden");
    }

    /** Poll / word cloud review: distribution or cloud, no "richtig". */
    function renderUnscoredReview(r) {
      const block = document.createElement("article");
      block.className = "review-item";
      const label = r.kind === "poll" ? "Umfrage" : "Wortwolke";
      block.innerHTML = `
      <h4><span class="review-num">${r.index + 1}.</span> <span class="review-qtext"></span></h4>
      <p class="muted">${label} · ${r.answeredCount} von ${r.playerCount} geantwortet · ohne Punkte</p>
      <div class="review-body"></div>`;
      shared.renderRichText(block.querySelector(".review-qtext"), r.text);
      const body = block.querySelector(".review-body");
      if (r.kind === "poll") {
        const total = (r.counts || []).reduce((n, c) => n + c, 0);
        const list = document.createElement("ol");
        list.className = "options review-options";
        (r.options || []).forEach((opt, i) => {
          const count = (r.counts && r.counts[i]) || 0;
          const li = document.createElement("li");
          li.className = "is-poll";
          li.style.setProperty("--poll-pct", `${total > 0 ? Math.round((100 * count) / total) : 0}%`);
          li.innerHTML = `<span class="opt-index">${i + 1}</span> <span class="opt-text"></span> <span class="muted">× ${count}</span>`;
          li.querySelector(".opt-text").textContent = opt;
          list.appendChild(li);
        });
        body.appendChild(list);
      } else {
        shared.renderWordCloud(body, r.textAnswers);
      }
      if (r.explanation) {
        const expl = document.createElement("div");
        expl.className = "explanation";
        expl.innerHTML = "<strong>Erklärung:</strong> <span class=\"explanation-body\"></span>";
        shared.renderRichText(expl.querySelector(".explanation-body"), r.explanation);
        block.appendChild(expl);
      }
      return block;
    }

    function renderEstimateReview(r) {
      const pct =
        r.answeredCount > 0 ? Math.round((100 * r.correctCount) / r.answeredCount) + " %" : "—";
      const block = document.createElement("article");
      block.className = "review-item";
      const tags = (r.tags || [])
        .map((t) => `<span class="tag-chip">${shared.escapeHtml(t)}</span>`)
        .join("");
      const expl = r.explanation
        ? `<div class="explanation"><strong>Erklärung:</strong> <span class="explanation-body"></span></div>`
        : "";
      const ihkPts = r.ihkPoints ? `<span class="muted"> · ${r.ihkPoints} IHK-Pkte</span>` : "";
      block.innerHTML = `
      <h4><span class="review-num">${r.index + 1}.</span> <span class="review-qtext"></span></h4>
      <p class="muted">${pct} richtig · ${r.answeredCount} von ${r.playerCount} geantwortet · Schätzen${ihkPts}</p>
      <p class="estimate-review">${shared.escapeHtml(shared.estimateRevealText(r))}</p>
      <div class="tag-row">${tags}</div>
      <div class="review-body"></div>
      ${expl}`;
      shared.renderRichText(block.querySelector(".review-qtext"), r.text);
      shared.renderTypedAnswers(block.querySelector(".review-body"), r.textAnswers, r.unit || "");
      if (r.explanation) {
        shared.renderRichText(block.querySelector(".explanation-body"), r.explanation);
      }
      return block;
    }

    /** A new question starts: hide everything from the previous round. */
    function reset() {
      countdown.clear();
      livePanel.classList.remove("is-finale");
      podium.classList.add("hidden");
      board.classList.add("hidden");
      boardHint.classList.add("hidden");
      btnNext.classList.add("hidden");
      $("new-round").classList.add("hidden");
      finishedEl.classList.add("hidden");
      finishedEl.textContent = "Runde beendet. Danke!";
      shared.renderIhkResults(ihkBox(), null);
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
      $("new-round").classList.add("hidden");
      finishedEl.classList.add("hidden");
      clearReview();
      shared.renderIhkResults(ihkBox(), null);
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
      $("new-round").classList.remove("hidden");
      finishedEl.classList.remove("hidden");
      if (msg.examMode) {
        finishedEl.textContent = "Prüfung beendet — IHK-Bewertung unten.";
      }
      shared.renderIhkResults(ihkBox(), msg.examMode ? msg.ihkResults : null);
      // An exam ends with grades, not with winners.
      if (!msg.examMode) shared.renderPodium(podium, msg.entries);
      livePanel.classList.add("is-finale");
      renderReview(msg.review);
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
