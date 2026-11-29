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

  window.TrainArenaShared = {
    escapeHtml,
    setTimerUrgency,
    renderBoardList,
    createFxController,
    answerShape,
  };
})();
