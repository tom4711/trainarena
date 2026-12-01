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
    const timer = shared.createQuestionTimer({
      timerEl: qTimer,
      trackEl: $("q-timer-track"),
      isOpen: () => state.questionOpen,
    });

    const answerButtons = () => [...answers.querySelectorAll("button")];

    function disableAnswers() {
      answerButtons().forEach((b) => (b.disabled = true));
    }

    function reopenAnswers() {
      answerButtons().forEach((b) => {
        b.disabled = false;
        b.classList.remove("is-selected");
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
        btn.addEventListener("click", () => submit(i, btn));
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
