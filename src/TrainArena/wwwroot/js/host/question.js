(() => {
  /**
   * Host question view (#75): question text, image and answer tiles, the countdown, the reveal,
   * the host's arena buttons (team boost, +5 s) and the power-up toasts and FX overlay.
   */
  function createQuestionView({ $, shared, hub }) {
    const progressEl = $("progress");
    const questionText = $("question-text");
    const questionImage = $("question-image");
    const optionsEl = $("options");
    const timerEl = $("timer");
    const revealEl = $("reveal");
    const explanationEl = $("question-explanation");
    const arenaActions = $("arena-actions");
    const btnBoost = $("btn-boost");
    const btnTimePlus = $("btn-time-plus");
    const arenaStatus = $("arena-status");
    const btnPause = $("btn-pause");
    // Extra reveal content for the new kinds (typed answers, word cloud); created once.
    const revealExtra = document.createElement("div");
    revealExtra.id = "reveal-extra";
    revealExtra.className = "hidden";
    revealEl.insertAdjacentElement("afterend", revealExtra);
    let paused = false;
    const fx = shared.createFxController({
      overlay: $("fx-overlay"),
      titleEl: $("fx-title"),
      subEl: $("fx-sub"),
    });

    let questionOpen = false;
    let questionKind = "single";
    let arenaUsed = false;
    const timer = shared.createQuestionTimer({ timerEl, isOpen: () => questionOpen });

    function setArenaVisible(visible) {
      arenaActions.classList.toggle("hidden", !visible);
      if (!visible) {
        arenaStatus.classList.add("hidden");
        arenaStatus.textContent = "";
      }
    }

    function setArenaButtonsEnabled(enabled) {
      btnBoost.disabled = !enabled;
      btnTimePlus.disabled = !enabled;
    }

    function showToast(text, kind) {
      arenaStatus.textContent = text;
      arenaStatus.classList.remove("hidden", "is-boost", "is-time", "is-pu-toast");
      void arenaStatus.offsetWidth;
      arenaStatus.classList.add("is-pu-toast");
      if (kind) arenaStatus.classList.add(kind);
    }

    function bumpTimer() {
      shared.flashClass(timerEl, "is-extended", 560);
    }

    function extendDeadline(endsAtUtc) {
      if (endsAtUtc) timer.extend(endsAtUtc);
    }

    function show(msg) {
      revealEl.classList.add("hidden");
      shared.renderExplanation(explanationEl, null);
      questionOpen = true;
      arenaUsed = false;
      btnBoost.classList.remove("is-spent", "is-activating");
      btnTimePlus.classList.remove("is-spent", "is-activating");
      arenaStatus.classList.remove("is-boost", "is-time", "is-pu-toast");
      setArenaVisible(true);
      setArenaButtonsEnabled(true);
      setPaused(false);
      btnPause?.classList.remove("hidden");
      questionKind = msg.kind || "single";
      const kindHint = shared.kindLabel(msg.kind);
      progressEl.textContent =
        `Frage ${(msg.index ?? 0) + 1} von ${msg.totalQuestions ?? "?"}` + (kindHint ? ` · ${kindHint}` : "");
      shared.renderRichText(questionText, msg.text);
      if (msg.imageUrl) {
        questionImage.src = msg.imageUrl;
        questionImage.classList.remove("hidden");
      } else {
        questionImage.removeAttribute("src");
        questionImage.classList.add("hidden");
      }
      optionsEl.innerHTML = "";
      optionsEl.classList.remove("is-revealed");
      revealExtra.classList.add("hidden");
      revealExtra.innerHTML = "";
      if (shared.isTypedKind(questionKind) || questionKind === "estimate") {
        // Accepted answers are secret until the reveal; the beamer only says what to do.
        const li = document.createElement("li");
        li.className = "typed-placeholder muted";
        li.textContent =
          questionKind === "wordcloud"
            ? "Die Teilnehmer tippen ein Wort auf dem Handy — die Wortwolke erscheint bei der Auflösung."
            : questionKind === "estimate"
              ? (msg.unit
                ? `Die Teilnehmer schätzen eine Zahl in ${msg.unit}.`
                : "Die Teilnehmer schätzen eine Zahl auf dem Handy.")
              : "Die Teilnehmer tippen ihre Antwort auf dem Handy ein.";
        optionsEl.appendChild(li);
      }
      (msg.options || []).forEach((opt, i) => {
        const li = document.createElement("li");
        li.dataset.index = String(i);
        li.dataset.slot = String(i);
        li.className = "ans-tile";
        const shape = shared.answerShape(i);
        li.innerHTML = `<span class="ans-badge" aria-hidden="true">${shape.svg}</span><span class="visually-hidden">Option ${i + 1} (${shape.name}): </span><span class="opt-text"></span>`;
        li.querySelector(".opt-text").textContent = opt;
        optionsEl.appendChild(li);
      });
      timer.begin(msg.startedAtUtc, msg.endsAtUtc);
    }

    function setPaused(value) {
      paused = value;
      setArenaButtonsEnabled(!value && !arenaUsed);
      if (!btnPause) return;
      btnPause.textContent = value ? "▶ Fortsetzen" : "⏸ Pause";
      btnPause.setAttribute("aria-pressed", value ? "true" : "false");
    }

    function onPaused(msg) {
      setPaused(true);
      timer.pause(msg.remainingMs);
    }

    function onResumed(msg) {
      setPaused(false);
      timer.resume(msg.startedAtUtc, msg.endsAtUtc);
    }

    function reveal(msg) {
      questionOpen = false;
      setPaused(false);
      btnPause?.classList.add("hidden");
      setArenaVisible(false);
      timer.end();
      optionsEl.classList.add("is-revealed");
      const correct = shared.correctIndexesOf(msg);
      if (questionKind === "order") {
        revealOrder(correct, msg);
        return;
      }
      if (questionKind === "text" || questionKind === "wordcloud" || questionKind === "poll" || questionKind === "estimate") {
        revealNewKinds(msg);
        return;
      }
      const parts = [];
      [...optionsEl.querySelectorAll("li")].forEach((li) => {
        const index = Number(li.dataset.index);
        const isCorrect = correct.includes(index);
        li.classList.toggle("is-correct", isCorrect);
        if (isCorrect) {
          const text = li.querySelector(".opt-text")?.textContent ?? "";
          parts.push(`Option ${index + 1} (${shared.answerShape(index).name})` + (text ? ` — ${text}` : ""));
        }
      });
      revealEl.textContent = (parts.length > 1 ? "Richtige Antworten: " : "Richtige Antwort: ") + parts.join(" · ");
      revealEl.classList.remove("hidden");
      shared.renderExplanation(explanationEl, msg.explanation);
    }

    /** Code output, word cloud and poll: no tile is "correct" in the usual sense. */
    function revealNewKinds(msg) {
      optionsEl.querySelector(".typed-placeholder")?.remove();
      if (questionKind === "text") {
        const accepted = msg.acceptedAnswers || [];
        revealEl.textContent = (accepted.length > 1 ? "Richtige Antworten: " : "Richtige Antwort: ") + accepted.join(" · ");
        revealEl.classList.remove("hidden");
        shared.renderTypedAnswers(revealExtra, msg.textAnswers);
        revealExtra.classList.toggle("hidden", !(msg.textAnswers || []).length);
      } else if (questionKind === "estimate") {
        revealEl.textContent = shared.estimateRevealText(msg);
        revealEl.classList.remove("hidden");
        shared.renderTypedAnswers(revealExtra, msg.textAnswers, msg.unit || "");
        revealExtra.classList.toggle("hidden", !(msg.textAnswers || []).length);
      } else if (questionKind === "wordcloud") {
        optionsEl.innerHTML = "";
        const total = (msg.textAnswers || []).reduce((n, a) => n + (a.count || 0), 0);
        revealEl.textContent = `Wortwolke · ${total} ${total === 1 ? "Antwort" : "Antworten"}`;
        revealEl.classList.remove("hidden");
        shared.renderWordCloud(revealExtra, msg.textAnswers);
        revealExtra.classList.remove("hidden");
      } else {
        // Poll: no tile is wrong, so do not dim any of them.
        optionsEl.classList.remove("is-revealed");
        const counts = msg.counts || [];
        const total = counts.reduce((n, c) => n + c, 0);
        [...optionsEl.querySelectorAll("li")].forEach((li) => {
          const count = counts[Number(li.dataset.index)] || 0;
          const pct = total > 0 ? Math.round((100 * count) / total) : 0;
          li.classList.add("is-poll");
          li.style.setProperty("--poll-pct", `${pct}%`);
          li.querySelector(".poll-count")?.remove();
          const badge = document.createElement("span");
          badge.className = "poll-count";
          badge.textContent = `${count} · ${pct} %`;
          li.appendChild(badge);
        });
        revealEl.textContent = `Umfrage-Ergebnis · ${total} ${total === 1 ? "Stimme" : "Stimmen"}`;
        revealEl.classList.remove("hidden");
      }
      shared.renderExplanation(explanationEl, msg.explanation);
    }

    /** Ordering: number every tile with its correct place and spell out the sequence. */
    function revealOrder(correct, msg) {
      const items = [...optionsEl.querySelectorAll("li")];
      items.forEach((li) => {
        const place = correct.indexOf(Number(li.dataset.index));
        li.classList.add("is-correct");
        li.querySelector(".opt-rank")?.remove();
        if (place >= 0) {
          const rank = document.createElement("span");
          rank.className = "opt-rank";
          rank.textContent = String(place + 1);
          li.appendChild(rank);
        }
      });
      const texts = correct.map(
        (i, place) => `${place + 1}. ${items[i]?.querySelector(".opt-text")?.textContent ?? ""}`,
      );
      revealEl.textContent = `Richtige Reihenfolge: ${texts.join(" → ")}`;
      revealEl.classList.remove("hidden");
      shared.renderExplanation(explanationEl, msg.explanation);
    }

    function onPowerUpFx(msg) {
      const kind = msg?.kind;
      const actor = msg?.actorNickname || "?";
      const target = msg?.targetNickname || "?";
      if (kind === "shield_up") {
        fx.show(kind, "Schild aktiv", `${actor} ist geschützt`);
        showToast(`Schild aktiv: ${actor}`, "is-time");
      } else if (kind === "shield_break") {
        fx.show(kind, "Schild zerstört", `${actor} hält den Angriff von ${target} nicht`);
        showToast(`Schild zerstört: ${actor}`, "is-boost");
      } else if (kind === "attack_launch") {
        fx.show(kind, "Störimpuls!", `${actor} greift ${target} an`);
      } else if (kind === "attack_hit") {
        fx.show(kind, "Treffer!", `${target} ist gestört — nächste Antwort zählt nicht`);
        showToast(`Störimpuls trifft ${target}`, "is-boost");
      } else if (kind === "attack_blocked") {
        fx.show(kind, "Geblockt!", `${target} blockt ${actor} mit dem Schild`);
        showToast(`Schild blockt Angriff auf ${target}`, "is-time");
      }
    }

    function onArenaEvent(msg) {
      extendDeadline(msg.endsAtUtc);
      const btn =
        msg.powerUpId === "boost_all" ? btnBoost : msg.powerUpId === "time_plus" ? btnTimePlus : null;
      shared.flashClass(btn, "is-activating", 400);
      if (msg.powerUpId === "boost_all") {
        showToast("Team-Boost aktiv — alle Punkte ×1,5 diese Frage", "is-boost");
      } else if (msg.powerUpId === "time_plus") {
        showToast("Zeit um 5 Sekunden verlängert", "is-time");
        bumpTimer();
      }
      arenaUsed = true;
      setArenaButtonsEnabled(false);
      btnBoost.classList.add("is-spent");
      btnTimePlus.classList.add("is-spent");
    }

    function onPowerUpUsed(msg) {
      if (msg.endsAtUtc) {
        extendDeadline(msg.endsAtUtc);
        bumpTimer();
        showToast("Spieler: Extra-Zeit (+5s)", "is-time");
      }
    }

    function onPowerUpError(msg) {
      if (questionOpen) {
        showToast(msg.error || "Power-Up fehlgeschlagen");
      }
    }

    function bind() {
      btnPause?.addEventListener("click", () => {
        if (!questionOpen) return;
        if (paused) hub.resumeQuestion();
        else hub.pauseQuestion();
      });
      for (const [btn, powerUpId] of [[btnBoost, "boost_all"], [btnTimePlus, "time_plus"]]) {
        btn.addEventListener("click", () => {
          if (!questionOpen || arenaUsed || paused) return;
          shared.flashClass(btn, "is-activating", 400);
          hub.hostArenaEvent(powerUpId);
        });
      }
    }

    return {
      bind,
      show,
      reveal,
      setArenaVisible,
      setProgress: (text) => {
        progressEl.textContent = text;
      },
      hideReveal: () => revealEl.classList.add("hidden"),
      onPaused,
      onResumed,
      onPowerUpFx,
      onArenaEvent,
      onPowerUpUsed,
      onPowerUpError,
    };
  }

  window.TrainArenaHost = Object.assign(window.TrainArenaHost || {}, { createQuestionView });
})();
