(() => {
  function escapeHtml(text) {
    return String(text ?? "")
      .replace(/&/g, "&amp;")
      .replace(/</g, "&lt;")
      .replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;");
  }

  /**
   * Apply urgency classes to timer element(s).
   * @param {HTMLElement|null} timerEl
   * @param {number} msLeft
   * @param {boolean} questionOpen
   * @param {HTMLElement[]|null|undefined} extraEls optional siblings (e.g. progress track)
   */
  function setTimerUrgency(timerEl, msLeft, questionOpen, extraEls) {
    const els = [timerEl, ...(extraEls || [])].filter(Boolean);
    for (const el of els) {
      el.classList.remove("is-urgent", "is-critical");
    }
    if (!questionOpen || msLeft <= 0 || els.length === 0) return;
    const sec = Math.ceil(msLeft / 1000);
    const cls = sec <= 5 ? "is-critical" : sec <= 10 ? "is-urgent" : null;
    if (!cls) return;
    for (const el of els) {
      el.classList.add(cls);
    }
  }

  function renderBoardList(boardListEl, entries) {
    if (!boardListEl) return;
    boardListEl.innerHTML = "";
    (entries || []).forEach((e, i) => {
      const li = document.createElement("li");
      li.innerHTML =
        `<span class="rank">${i + 1}.</span>` +
        `<span class="nick"></span>` +
        `<span class="score"></span>`;
      li.querySelector(".nick").textContent = e.nickname;
      li.querySelector(".score").textContent = String(e.score);
      boardListEl.appendChild(li);
    });
  }

  function createFxController({ overlay, titleEl, subEl }) {
    const queue = [];
    let showing = false;
    let timer = null;

    function show(kind, title, sub) {
      queue.push({ kind, title, sub });
      if (!showing) drain();
    }

    function drain() {
      if (!overlay || queue.length === 0) {
        showing = false;
        return;
      }
      showing = true;
      const { kind, title, sub } = queue.shift();
      if (timer) clearTimeout(timer);
      overlay.className = `fx-overlay is-${kind}`;
      if (titleEl) titleEl.textContent = title;
      if (subEl) subEl.textContent = sub || "";
      overlay.classList.remove("hidden");
      const ms = window.matchMedia("(prefers-reduced-motion: reduce)").matches ? 1600 : 1100;
      timer = window.setTimeout(() => {
        overlay.classList.add("hidden");
        overlay.className = "fx-overlay hidden";
        drain();
      }, ms);
    }

    return { show };
  }

  /** Shapes so answers stay distinguishable without colour (slot 0–5). */
  const ANSWER_SHAPES = [
    { name: "Dreieck", path: '<path d="M12 3 L22 20 H2 Z"></path>' },
    { name: "Raute", path: '<path d="M12 2 L22 12 L12 22 L2 12 Z"></path>' },
    { name: "Kreis", path: '<circle cx="12" cy="12" r="10"></circle>' },
    { name: "Quadrat", path: '<rect x="3" y="3" width="18" height="18" rx="2"></rect>' },
    { name: "Sechseck", path: '<path d="M12 2 L21 7 V17 L12 22 L3 17 V7 Z"></path>' },
    { name: "Stern", path: '<path d="M12 2 L14.9 8.6 L22 9.3 L16.6 14 L18.2 21 L12 17.3 L5.8 21 L7.4 14 L2 9.3 L9.1 8.6 Z"></path>' },
  ];

  function answerShape(index) {
    const shape = ANSWER_SHAPES[((index % ANSWER_SHAPES.length) + ANSWER_SHAPES.length) % ANSWER_SHAPES.length];
    return {
      name: shape.name,
      svg: `<svg viewBox="0 0 24 24" fill="currentColor" aria-hidden="true" focusable="false">${shape.path}</svg>`,
    };
  }

  /** Re-trigger a one-shot CSS animation class. */
  function flashClass(el, className, ms = 420) {
    if (!el) return;
    el.classList.remove(className);
    void el.offsetWidth; // force reflow so the animation restarts
    el.classList.add(className);
    window.setTimeout(() => el.classList.remove(className), ms);
  }

  /** Quiz text with optional code fences; plain text if the formatter is missing. */
  function renderRichText(el, text) {
    if (!el) return;
    if (window.TrainArenaQuestionFormat) {
      window.TrainArenaQuestionFormat.renderQuestionText(el, text);
    } else {
      el.textContent = text || "";
    }
  }

  /** Show the explanation after a question, or hide the box when there is none. */
  function renderExplanation(explEl, text) {
    if (!explEl) return;
    if (!text) {
      explEl.classList.add("hidden");
      explEl.textContent = "";
      return;
    }
    explEl.classList.remove("hidden");
    explEl.innerHTML = `<strong>Erklärung:</strong> <span class="explanation-body"></span>`;
    renderRichText(explEl.querySelector(".explanation-body"), text);
  }

  /** IHK grading table at the end of an exam; hides the box without results. */
  function renderIhkResults(box, results) {
    if (!box) return;
    if (!results || !results.length) {
      box.classList.add("hidden");
      box.innerHTML = "";
      return;
    }
    box.classList.remove("hidden");
    box.innerHTML =
      "<h3>IHK-Ergebnis</h3><ol>" +
      results
        .map(
          (r) =>
            `<li><strong></strong> — ${r.points}/100 · Note ${r.grade} · ${
              r.passed ? "bestanden" : "nicht bestanden"
            }</li>`,
        )
        .join("") +
      "</ol>";
    [...box.querySelectorAll("li strong")].forEach((el, i) => {
      el.textContent = results[i].nickname;
    });
  }

  /** "Automatisch in Ns" countdown until the next question. */
  function createAutoAdvanceCountdown(el) {
    let handle = null;

    function clear() {
      if (handle) clearInterval(handle);
      handle = null;
      el.classList.add("hidden");
      el.textContent = "";
    }

    function start(advancesAtUtc) {
      clear();
      el.classList.remove("hidden");
      const target = new Date(advancesAtUtc);
      const tick = () => {
        const sec = Math.max(0, Math.ceil((target - Date.now()) / 1000));
        el.textContent = sec > 0 ? `Automatisch in ${sec}s` : "Automatisch gleich…";
      };
      tick();
      handle = setInterval(tick, 200);
    }

    return { start, clear };
  }

  /**
   * Seconds left in the open question, with urgency classes and an optional progress track.
   * @param {{ timerEl: HTMLElement, trackEl?: HTMLElement|null, isOpen: () => boolean }} opts
   */
  function createQuestionTimer({ timerEl, trackEl, isOpen }) {
    let startedAt = null;
    let endsAt = null;
    let handle = null;

    function setTrack(pct, cls) {
      if (!trackEl) return;
      trackEl.classList.remove("is-urgent", "is-critical");
      if (cls) trackEl.classList.add(cls);
      trackEl.style.setProperty("--timer-pct", pct);
    }

    function tick() {
      if (!endsAt || !startedAt) return;
      const ms = endsAt - Date.now();
      if (!isOpen()) {
        timerEl.textContent = "0s";
        timerEl.classList.remove("is-urgent", "is-critical");
        setTrack("0%", null);
        return;
      }
      if (ms <= 0) {
        timerEl.textContent = "0s · warte auf Server…";
        timerEl.classList.add("is-critical");
        setTrack("0%", "is-critical");
        return;
      }
      timerEl.textContent = `${Math.ceil(ms / 1000)}s`;
      setTimerUrgency(timerEl, ms, true, trackEl ? [trackEl] : null);
      if (trackEl) {
        const total = endsAt - startedAt;
        const pct = total <= 0 ? 0 : Math.max(0, Math.min(100, (ms / total) * 100));
        trackEl.style.setProperty("--timer-pct", `${pct}%`);
      }
    }

    function stop() {
      if (handle) clearInterval(handle);
      handle = null;
    }

    function start() {
      stop();
      tick();
      handle = setInterval(tick, 200);
    }

    return {
      start,
      stop,
      /** New question: remember its window and start ticking. */
      begin(startedAtUtc, endsAtUtc) {
        timerEl.classList.remove("is-paused");
        startedAt = new Date(startedAtUtc);
        endsAt = new Date(endsAtUtc);
        start();
      },
      /** The server moved the deadline (extra time); restart if the question is still open. */
      extend(endsAtUtc) {
        endsAt = new Date(endsAtUtc);
        if (isOpen()) start();
      },
      /** Question over: stop and show 0s. */
      end(extraClasses = []) {
        stop();
        timerEl.textContent = "0s";
        timerEl.classList.remove("is-urgent", "is-critical", "is-paused", ...extraClasses);
      },
      /** Host paused the question: freeze and show the time that is left. */
      pause(remainingMs) {
        stop();
        timerEl.textContent = `Pausiert · ${Math.ceil(Math.max(0, remainingMs) / 1000)}s`;
        timerEl.classList.remove("is-urgent", "is-critical");
        timerEl.classList.add("is-paused");
      },
      /** Paused question continues with the shifted window from the server. */
      resume(startedAtUtc, endsAtUtc) {
        timerEl.classList.remove("is-paused");
        startedAt = new Date(startedAtUtc);
        endsAt = new Date(endsAtUtc);
        start();
      },
    };
  }

  /** All correct option indexes of a reveal/review message (multi-select sends correctIndexes). */
  function correctIndexesOf(msg) {
    const list = msg && Array.isArray(msg.correctIndexes) ? msg.correctIndexes : [];
    return list.length ? list : [msg?.correctIndex ?? -1];
  }

  /** Short label for a question kind, or "" for single choice. */
  function kindLabel(kind) {
    if (kind === "multi") return "Mehrfachauswahl · mehrere Antworten möglich";
    if (kind === "order") return "Sortieren · in der richtigen Reihenfolge antippen";
    if (kind === "text") return "Code-Output · Antwort eintippen";
    if (kind === "poll") return "Umfrage · keine richtige Antwort, keine Punkte";
    if (kind === "wordcloud") return "Wortwolke · ein Wort oder Begriff, keine Punkte";
    return "";
  }

  /** Polls and word clouds have no right answer and give no points. */
  function isUnscoredKind(kind) {
    return kind === "poll" || kind === "wordcloud";
  }

  /** Players type the answer instead of tapping an option. */
  function isTypedKind(kind) {
    return kind === "text" || kind === "wordcloud";
  }

  /** Word cloud: answers sized by how often they were typed (largest first, max. 30). */
  function renderWordCloud(container, textAnswers) {
    container.innerHTML = "";
    container.className = "word-cloud";
    const items = (textAnswers || []).filter((a) => a && a.text);
    if (!items.length) {
      container.innerHTML = '<p class="muted">Keine Antworten.</p>';
      return;
    }
    const max = Math.max(...items.map((a) => a.count || 1));
    items.forEach((a, i) => {
      const word = document.createElement("span");
      word.className = "word-cloud-word";
      const weight = max <= 1 ? 0.5 : ((a.count || 1) - 1) / (max - 1);
      word.style.fontSize = `${(1 + weight * 1.8).toFixed(2)}rem`;
      word.style.setProperty("--word-hue", String((i * 47) % 360));
      word.textContent = a.text;
      word.title = `${a.count}×`;
      container.appendChild(word);
    });
  }

  /** Typed answers as a ranked list (code output: right ones marked). */
  function renderTypedAnswers(container, textAnswers) {
    container.innerHTML = "";
    container.className = "typed-answers";
    const items = textAnswers || [];
    if (!items.length) return;
    const title = document.createElement("p");
    title.className = "muted";
    title.textContent = "Häufigste Eingaben:";
    const list = document.createElement("ul");
    items.slice(0, 8).forEach((a) => {
      const li = document.createElement("li");
      li.className = a.correct ? "is-correct" : "is-wrong";
      const code = document.createElement("code");
      code.textContent = a.text;
      li.append(a.correct ? "✓ " : "✗ ", code, ` × ${a.count}`);
      list.appendChild(li);
    });
    container.append(title, list);
  }

  window.TrainArenaShared = {
    correctIndexesOf,
    kindLabel,
    isUnscoredKind,
    isTypedKind,
    renderWordCloud,
    renderTypedAnswers,
    escapeHtml,
    setTimerUrgency,
    renderBoardList,
    createFxController,
    answerShape,
    flashClass,
    renderRichText,
    renderExplanation,
    renderIhkResults,
    createAutoAdvanceCountdown,
    createQuestionTimer,
  };
})();
