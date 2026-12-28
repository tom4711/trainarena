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
    const verdictEl = $("verdict");
    const submitChoicesBtn = $("btn-submit-choices");
    let multi = false;
    let order = false;
    let kind = "single";
    /** Typed questions: the text field (input or textarea), else null. */
    let typedInput = null;
    let estimateUnit = "";
    /** Ordering: option indexes in the order the player tapped them. */
    let sequence = [];
    const timer = shared.createQuestionTimer({
      timerEl: qTimer,
      trackEl: $("q-timer-track"),
      isOpen: () => state.questionOpen,
    });

    const answerButtons = () => [...answers.querySelectorAll("button")];

    const selectedIndexes = () =>
      order
        ? sequence.slice()
        : answerButtons()
        .filter((b) => b.classList.contains("is-selected") && !b.classList.contains("is-masked"))
        .map((b) => Number(b.dataset.slot));

    function refreshSubmitChoices() {
      const needed = order ? answerButtons().length : 1;
      submitChoicesBtn.disabled = state.answered || !state.questionOpen || selectedIndexes().length < needed;
    }

    /** Ordering: show each tile's place (1, 2, …) and mark tiles that are placed. */
    function renderSequence() {
      answerButtons().forEach((b) => {
        const place = sequence.indexOf(Number(b.dataset.slot));
        const rank = b.querySelector(".ans-rank");
        if (rank) rank.textContent = place >= 0 ? String(place + 1) : "";
        b.classList.toggle("is-selected", place >= 0);
        b.setAttribute("aria-label", `${b.querySelector(".ans-text")?.textContent ?? ""}${place >= 0 ? `, Platz ${place + 1}` : ""}`);
      });
      refreshSubmitChoices();
    }

    /** Ordering: tap places the tile next; tapping a placed tile takes it (and later ones keep their order) out. */
    function place(btn) {
      if (state.answered || !state.questionOpen) return;
      const index = Number(btn.dataset.slot);
      const at = sequence.indexOf(index);
      if (at >= 0) sequence.splice(at, 1);
      else sequence.push(index);
      renderSequence();
    }

    function disableAnswers() {
      answerButtons().forEach((b) => (b.disabled = true));
      if (typedInput) typedInput.disabled = true;
      submitChoicesBtn.disabled = true;
    }

    function reopenAnswers() {
      if (typedInput) typedInput.disabled = false;
      answerButtons().forEach((b) => {
        b.disabled = false;
        // Multi-select and ordering keep the player's input so they can simply send again.
        if (!multi && !order) b.classList.remove("is-selected");
      });
      if (multi || order) refreshSubmitChoices();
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
      if (order && indexes.length !== answerButtons().length) return;
      state.answered = true;
      disableAnswers();
      powerUps.refresh();
      status.set("muted", "Sende…");
      hub.submitChoices(indexes, state.questionIndex).catch((err) => {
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
      hub.submitAnswer(index, state.questionIndex).catch((err) => {
        state.answered = false;
        reopenAnswers();
        powerUps.refresh();
        status.set("error", `Senden fehlgeschlagen: ${err}`);
      });
    }

    function submitTyped() {
      if (state.answered || !state.questionOpen || !typedInput) return;
      if (kind === "estimate") {
        submitEstimate();
        return;
      }
      const text = typedInput.value.trim();
      if (!text) {
        status.set("error", "Bitte eine Antwort eintippen.");
        return;
      }
      state.answered = true;
      disableAnswers();
      powerUps.refresh();
      status.set("muted", "Sende…");
      hub.submitText(text, state.questionIndex).catch((err) => {
        state.answered = false;
        reopenAnswers();
        powerUps.refresh();
        status.set("error", `Senden fehlgeschlagen: ${err}`);
      });
    }

    function submitEstimate() {
      const value = shared.parseEstimate(typedInput.value);
      if (value === null) {
        status.set("error", "Bitte eine Zahl eintippen.");
        return;
      }
      state.answered = true;
      disableAnswers();
      powerUps.refresh();
      status.set("muted", "Sende…");
      hub.submitEstimate(value, state.questionIndex).catch((err) => {
        state.answered = false;
        reopenAnswers();
        powerUps.refresh();
        status.set("error", `Senden fehlgeschlagen: ${err}`);
      });
    }

    /** Code output / word cloud: one text field and a send button instead of tiles. */
    function renderTypedAnswer() {
      const form = document.createElement("form");
      form.className = "typed-answer";
      const field = document.createElement(kind === "text" ? "textarea" : "input");
      field.maxLength = 200;
      field.setAttribute("autocomplete", "off");
      field.setAttribute("autocapitalize", "off");
      field.setAttribute("autocorrect", "off");
      field.spellcheck = false;
      field.setAttribute(
        "aria-label",
        kind === "text" ? "Deine Antwort (Ausgabe)" : kind === "estimate" ? "Deine Schätzung" : "Dein Wort",
      );
      if (kind === "text") {
        field.rows = 2;
        field.placeholder = "Ausgabe genau so eintippen, wie sie erscheint";
      } else if (kind === "estimate") {
        field.type = "text";
        field.inputMode = "decimal";
        field.placeholder = "Deine Schätzung";
        if (estimateUnit) field.setAttribute("aria-label", `Deine Schätzung in ${estimateUnit}`);
        field.setAttribute("enterkeyhint", "send");
      } else {
        field.type = "text";
        field.placeholder = "Ein Wort oder Begriff";
        field.setAttribute("enterkeyhint", "send");
      }
      const send = document.createElement("button");
      send.type = "submit";
      send.textContent = "Abgeben";
      if (kind === "estimate") {
        const row = document.createElement("div");
        row.className = "estimate-input";
        row.appendChild(field);
        if (estimateUnit) {
          const unit = document.createElement("span");
          unit.textContent = estimateUnit;
          row.appendChild(unit);
        }
        form.append(row, send);
      } else {
        form.append(field, send);
      }
      form.addEventListener("submit", (ev) => {
        ev.preventDefault();
        submitTyped();
      });
      answers.appendChild(form);
      typedInput = field;
    }

    /** Render a new question; the caller has already reset the page state for it. */
    function show(msg) {
      panel.classList.remove("hidden");
      window.scrollTo(0, 0);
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
      verdictEl.classList.add("hidden");
      answers.classList.remove("is-revealed");
      shared.renderExplanation(explanationEl, null);
      shared.renderIhkResults($("ihk-results"), null);
      answers.innerHTML = "";
      kind = msg.kind || "single";
      multi = kind === "multi";
      order = kind === "order";
      typedInput = null;
      estimateUnit = msg.unit || "";
      sequence = [];
      answers.classList.toggle("is-multi", multi);
      answers.classList.toggle("is-order", order);
      const hint = shared.kindLabel(msg.kind);
      hintEl.textContent = hint;
      hintEl.classList.toggle("hidden", !hint);
      submitChoicesBtn.classList.toggle("hidden", !multi && !order);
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
        } else if (order) {
          const rank = document.createElement("span");
          rank.className = "ans-rank";
          rank.setAttribute("aria-hidden", "true");
          btn.appendChild(rank);
          btn.addEventListener("click", () => place(btn));
        } else {
          btn.addEventListener("click", () => submit(i, btn));
        }
        answers.appendChild(btn);
      });
      if (shared.isTypedKind(kind) || kind === "estimate") renderTypedAnswer();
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
      // A rejected late answer to the previous question may have reopened this one in between.
      state.answered = true;
      disableAnswers();
      powerUps.refresh();
      // Normal round: right or wrong comes with the reveal, for everybody at the same moment.
      if (typeof msg.points !== "number") {
        status.set("status-ok", "Gesendet — gleich kommt die Auflösung");
        return;
      }
      status.set("status-ok", msg.points > 0 ? `Gesendet (+${msg.points} Punkte)` : "Gesendet");
      // Polls and word clouds have no right answer: no right/wrong sound.
      if (shared.isUnscoredKind(kind)) return;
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
      if (kind === "text" && msg?.acceptedAnswers?.length) {
        hintEl.textContent = `Richtig: ${msg.acceptedAnswers.join(" · ")}`;
        hintEl.classList.remove("hidden");
      }
      if (kind === "estimate" && msg?.target !== undefined && msg?.target !== null) {
        hintEl.textContent = shared.estimateRevealText(msg);
        hintEl.classList.remove("hidden");
      }
      shared.renderExplanation(explanationEl, msg?.explanation);
    }

    /** Single and multiple choice: mark the right tiles and the player's wrong ones. */
    function markSolution(msg) {
      if (kind !== "single" && kind !== "multi") return;
      const correct = shared.correctIndexesOf(msg);
      answers.classList.add("is-revealed");
      answerButtons().forEach((b) => {
        const isCorrect = correct.includes(Number(b.dataset.slot));
        b.classList.toggle("is-correct", isCorrect);
        b.classList.toggle("is-wrong", !isCorrect && b.classList.contains("is-selected"));
      });
    }

    /** The player's own result, sent with the leaderboard. Unscored questions have none. */
    function showVerdict(entry) {
      const verdict = {
        correct: { text: `✓ Richtig! +${entry?.roundPoints} Punkte`, sound: "correct" },
        wrong: { text: "✗ Leider falsch", sound: "wrong" },
        disrupted: { text: "Gestört — diese Antwort zählt nicht", sound: "wrong" },
        missed: { text: "Keine Antwort abgegeben" },
      }[entry?.outcome];
      if (!verdict) return;
      status.set("muted", "");
      verdictEl.textContent = verdict.text;
      verdictEl.className = `verdict is-${entry.outcome}`;
      // Long questions: the player may still be scrolled down to the last tile.
      verdictEl.scrollIntoView({ block: "nearest" });
      if (verdict.sound) audio.playSfx(verdict.sound);
    }

    /** Host paused: lock answers and freeze the clock. */
    function onPaused(msg) {
      if (msg?.index !== undefined && msg.index !== state.questionIndex) return;
      state.questionOpen = false;
      disableAnswers();
      powerUps.refresh();
      powerUps.hideTargetPicker();
      timer.pause(msg.remainingMs);
      status.set("status-warn", "Pausiert — gleich geht's weiter");
    }

    function onResumed(msg) {
      if (msg?.index !== undefined && msg.index !== state.questionIndex) return;
      state.questionOpen = true;
      timer.resume(msg.startedAtUtc, msg.endsAtUtc);
      if (!state.answered) {
        reopenAnswers();
        status.set("muted", "");
      }
      powerUps.refresh();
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
      markSolution,
      showVerdict,
      extendDeadline,
      onPaused,
      onResumed,
      hide: () => panel.classList.add("hidden"),
      explanationVisible: () => !!explanationEl && !explanationEl.classList.contains("hidden"),
    };
  }

  window.TrainArenaPlayer = Object.assign(window.TrainArenaPlayer || {}, { createQuestionView });
})();
