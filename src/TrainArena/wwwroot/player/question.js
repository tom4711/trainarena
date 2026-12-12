(() => {
  /**
   * Player question view (#75): question text, image and answer buttons, the countdown with its
   * progress track, submitting an answer and the end of the question (time up, explanation).
   */
  function createQuestionView({ $, shared, hub, audio, state, status, powerUps }) {
    const panel = $("question");
    const answers = $("answers");
    const qTimer = $("q-timer");
    const qProgress = $("q-progress");
    const explanationEl = $("question-explanation");
    const hintEl = $("q-hint");
    const submitChoicesBtn = $("btn-submit-choices");
    let multi = false;
    const timer = shared.createQuestionTimer({
      timerEl: qTimer,
      trackEl: $("q-timer-track"),
      isOpen: () => state.questionOpen,
    });

    const answerButtons = () => [...answers.querySelectorAll("button")];

    const selectedIndexes = () =>
      answerButtons()
        .filter((b) => b.classList.contains("is-selected") && !b.classList.contains("is-masked"))
        .map((b) => Number(b.dataset.slot));

    function refreshSubmitChoices() {
      submitChoicesBtn.disabled = state.answered || !state.questionOpen || selectedIndexes().length === 0;
    }

    function disableAnswers() {
      answerButtons().forEach((b) => (b.disabled = true));
      submitChoicesBtn.disabled = true;
    }

    function reopenAnswers() {
      answerButtons().forEach((b) => {
        b.disabled = false;
        // Multi-select keeps the player's ticks so they can simply send again.
        if (!multi) b.classList.remove("is-selected");
      });
      if (multi) refreshSubmitChoices();
    }

    function toggle(btn) {
      if (state.answered || !state.questionOpen) return;
      const on = !btn.classList.contains("is-selected");
      btn.classList.toggle("is-selected", on);
      btn.setAttribute("aria-pressed", on ? "true" : "false");
      refreshSubmitChoices();
    }

    function submitChoices() {
      const indexes = selectedIndexes();
      if (state.answered || !state.questionOpen || indexes.length === 0) return;
      state.answered = true;
      disableAnswers();
      powerUps.refresh();
      status.set("muted", "Sende…");
      hub.submitChoices(indexes, state.raceMode ? state.questionIndex : null).catch((err) => {
        state.answered = false;
        reopenAnswers();
        powerUps.refresh();
        status.set("error", `Senden fehlgeschlagen: ${err}`);
      });
    }

    function submit(index, btn) {
      if (state.answered || !state.questionOpen) return;
      state.answered = true;
      disableAnswers();
      powerUps.refresh();
      btn.classList.add("is-selected");
      status.set("muted", "Sende…");
      hub.submitAnswer(index, state.raceMode ? state.questionIndex : null).catch((err) => {
        state.answered = false;
        reopenAnswers();
        powerUps.refresh();
        status.set("error", `Senden fehlgeschlagen: ${err}`);
      });
    }

    /** Render a new question; the caller has already reset the page state for it. */
    function show(msg) {
      panel.classList.remove("hidden");
      qProgress.textContent = `Frage ${(msg.index ?? 0) + 1} von ${msg.totalQuestions ?? "?"}`;
      shared.renderRichText($("q-text"), msg.text);
      const qImage = $("q-image");
      if (msg.imageUrl) {
        qImage.src = msg.imageUrl;
        qImage.classList.remove("hidden");
      } else {
        qImage.removeAttribute("src");
        qImage.classList.add("hidden");
      }
      status.set("muted", "");
      shared.renderExplanation(explanationEl, null);
      shared.renderIhkResults($("ihk-results"), null);
      answers.innerHTML = "";
      multi = msg.kind === "multi";
      answers.classList.toggle("is-multi", multi);
      const hint = shared.kindLabel(msg.kind);
      hintEl.textContent = hint;
      hintEl.classList.toggle("hidden", !hint);
      submitChoicesBtn.classList.toggle("hidden", !multi);
      submitChoicesBtn.disabled = true;
      (msg.options || []).forEach((opt, i) => {
        const btn = document.createElement("button");
        btn.type = "button";
        btn.dataset.slot = String(i);
        btn.className = "ans-tile";
        const shape = shared.answerShape(i);
        const badge = document.createElement("span");
        badge.className = "ans-badge";
        badge.setAttribute("aria-hidden", "true");
        badge.innerHTML = shape.svg;
        btn.appendChild(badge);
        const label = document.createElement("span");
        label.className = "ans-text";
        label.textContent = opt;
        btn.appendChild(label);
        if (multi) {
          btn.setAttribute("aria-pressed", "false");
          const check = document.createElement("span");
          check.className = "ans-check";
          check.setAttribute("aria-hidden", "true");
          check.textContent = "✓";
          btn.appendChild(check);
          btn.addEventListener("click", () => toggle(btn));
        } else {
          btn.addEventListener("click", () => submit(i, btn));
        }
        answers.appendChild(btn);
      });
      timer.begin(msg.startedAtUtc, msg.endsAtUtc);
      powerUps.ensureButtons();
      powerUps.refresh();
    }

    function onAnswerAccepted(msg) {
      if (!msg.ok) {
        state.answered = false;
        status.set("error", msg.error || "Antwort abgelehnt");
        if (state.questionOpen) {
          reopenAnswers();
          powerUps.refresh();
        }
        return;
      }
      disableAnswers();
      powerUps.refresh();
      status.set("status-ok", msg.points > 0 ? `Gesendet (+${msg.points} Punkte)` : "Gesendet");
      // Heuristic without a gameplay change: points > 0 ≈ correct (disrupt can yield 0).
      audio.playAnswerResult(msg.points);
    }

    /** The question closed: lock answers, stop the clock, show the explanation if there is one. */
    function end(msg) {
      timer.end(["is-extended"]);
      disableAnswers();
      powerUps.clearActive();
      powerUps.hide();
      if (!state.answered) {
        status.set("status-warn", "Zeit abgelaufen");
      }
      shared.renderExplanation(explanationEl, msg?.explanation);
    }

    /** Extra time from a power-up or the host. */
    function extendDeadline(endsAtUtc) {
      if (!endsAtUtc) return;
      timer.extend(endsAtUtc);
      if (state.questionOpen) shared.flashClass(qTimer, "is-extended", 560);
    }

    submitChoicesBtn.addEventListener("click", submitChoices);

    return {
      show,
      end,
      onAnswerAccepted,
      extendDeadline,
      hide: () => panel.classList.add("hidden"),
      explanationVisible: () => !!explanationEl && !explanationEl.classList.contains("hidden"),
    };
  }

  window.TrainArenaPlayer = Object.assign(window.TrainArenaPlayer || {}, { createQuestionView });
})();
