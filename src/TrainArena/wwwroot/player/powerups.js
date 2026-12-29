(() => {
  const PLAYER_POWERUPS = [
    { id: "fifty_fifty", label: "50/50" },
    { id: "double", label: "Doppelt" },
    { id: "extra_time", label: "Extra-Zeit" },
    { id: "shield", label: "Schild" },
    { id: "disrupt", label: "Störimpuls" },
  ];

  /** Question kinds the server accepts 50/50 for (PowerUpEngine). */
  const FIFTY_FIFTY_KINDS = ["single", "multi"];

  /**
   * Player power-ups (#75): inventory buttons, the disrupt target picker, 50/50 masking and the
   * FX overlay for shield and disrupt events.
   * @param ctx.state shared page state (answered, questionOpen, optionCount, nickname, lobbyPlayers, raceMode)
   * @param ctx.status answer status line ({ set(className, text), toast(text) })
   */
  function createPowerUps({ $, shared, hub, audio, state, status }) {
    const powerupsEl = $("powerups");
    const answers = $("answers");
    const targetPicker = $("target-picker");
    const targetList = $("target-list");
    const fx = shared.createFxController({
      overlay: $("fx-overlay"),
      titleEl: $("fx-title"),
      subEl: $("fx-sub"),
    });
    const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;

    let inventory = {};
    let prevInventory = {};
    const active = new Set();

    const countFor = (id) => inventory[id] ?? 0;
    const fiftyFiftyAllowed = () => state.optionCount >= 3 && FIFTY_FIFTY_KINDS.includes(state.questionKind);
    const button = (id) => powerupsEl.querySelector(`button[data-powerup="${id}"]`);

    function refresh() {
      const lock = state.answered || !state.questionOpen;
      powerupsEl.querySelectorAll("button[data-powerup]").forEach((btn) => {
        const id = btn.dataset.powerup;
        const n = countFor(id);
        const countSpan = btn.querySelector(".count");
        if (countSpan) countSpan.textContent = String(n);
        const keepActive = active.has(id);
        const fiftyBlocked = id === "fifty_fifty" && !fiftyFiftyAllowed();
        btn.classList.toggle("is-active", keepActive);
        btn.hidden = fiftyBlocked || (!keepActive && n <= 0);
        btn.disabled = keepActive || lock || n <= 0 || fiftyBlocked;
      });
      const anyStock = powerupsEl.querySelector("button:not([hidden])");
      powerupsEl.classList.toggle("hidden", !state.questionOpen || (!anyStock && active.size === 0));
    }

    function ensureButtons() {
      if (powerupsEl.dataset.built === "1") return;
      powerupsEl.dataset.built = "1";
      powerupsEl.innerHTML = "";
      PLAYER_POWERUPS.forEach((p) => {
        const btn = document.createElement("button");
        btn.type = "button";
        btn.dataset.powerup = p.id;
        btn.innerHTML = `<span class="pu-label">${p.label}</span><span class="count">0</span>`;
        btn.addEventListener("click", () => use(p.id));
        powerupsEl.appendChild(btn);
      });
    }

    function hide() {
      powerupsEl.classList.add("hidden");
    }

    function hideTargetPicker() {
      targetPicker?.classList.add("hidden");
      if (targetList) targetList.innerHTML = "";
    }

    function invokeDisrupt(targetNickname) {
      shared.flashClass(button("disrupt"), "is-activating", 400);
      hub.usePowerUp("disrupt", targetNickname || null);
    }

    function renderTargetPicker(opponents) {
      if (!targetList || !targetPicker) {
        invokeDisrupt(null);
        return;
      }
      if (!opponents.length) {
        status.set("error", "Kein gültiges Ziel");
        return;
      }
      targetList.innerHTML = "";
      opponents.forEach((name) => {
        const btn = document.createElement("button");
        btn.type = "button";
        btn.textContent = name;
        btn.addEventListener("click", () => {
          hideTargetPicker();
          invokeDisrupt(name);
        });
        targetList.appendChild(btn);
      });
      targetPicker.classList.remove("hidden");
    }

    function openTargetPicker() {
      if (state.raceMode) {
        hub
          .listRaceDisruptTargets()
          .then((names) => renderTargetPicker((names || []).filter(Boolean)))
          .catch(() => renderTargetPicker([]));
        return;
      }
      const me = state.nickname.toLowerCase();
      renderTargetPicker(state.lobbyPlayers.filter((p) => p && p.toLowerCase() !== me));
    }

    function use(id) {
      if (state.answered || !state.questionOpen || countFor(id) <= 0) return;
      if (id === "fifty_fifty" && !fiftyFiftyAllowed()) return;
      if (id === "disrupt") {
        openTargetPicker();
        return;
      }
      shared.flashClass(button(id), "is-activating", 400);
      hub.usePowerUp(id, null);
    }

    function applyMaskedOptions(indexes) {
      if (!indexes || !indexes.length) return;
      const buttons = [...answers.querySelectorAll("button")];
      indexes.forEach((i) => {
        const btn = buttons[i];
        if (!btn || btn.classList.contains("is-masked")) return;
        if (reducedMotion) {
          btn.classList.add("is-masked", "hidden");
          return;
        }
        btn.classList.add("is-masking");
        window.setTimeout(() => {
          btn.classList.remove("is-masking");
          btn.classList.add("is-masked", "hidden");
        }, 420);
      });
    }

    function markActive(id) {
      if (id === "double" || id === "shield") {
        active.add(id);
      }
      refresh();
    }

    function clearActive() {
      active.clear();
      powerupsEl.querySelectorAll("button.is-active").forEach((b) => b.classList.remove("is-active"));
    }

    function onInventory(msg) {
      const next = msg.counts || {};
      ensureButtons();
      if (Object.keys(prevInventory).length) {
        PLAYER_POWERUPS.forEach((p) => {
          if ((next[p.id] ?? 0) < (prevInventory[p.id] ?? 0)) {
            shared.flashClass(button(p.id)?.querySelector(".count"), "is-consumed", 450);
          }
        });
      }
      prevInventory = { ...next };
      inventory = next;
      refresh();
    }

    function onUsed(msg) {
      const id = msg.powerUpId;
      const btn = button(id);
      if (btn) shared.flashClass(btn, "is-activating", 400);
      // Self-activate SFX (FX events cover shield/disrupt separately).
      if (id === "fifty_fifty" || id === "double" || id === "extra_time") {
        audio.playSfx("powerup");
      }
      if (msg.maskedWrongIndexes && msg.maskedWrongIndexes.length) {
        applyMaskedOptions(msg.maskedWrongIndexes);
        const n = msg.maskedWrongIndexes.length;
        status.toast(n === 1 ? "50/50 — eine Option entfernt" : "50/50 — zwei Optionen entfernt");
      } else if (id === "extra_time") {
        status.toast("Extra-Zeit — +5 Sekunden");
      } else if (id === "double") {
        status.toast("Double aktiv — nächste richtige Antwort ×2");
        markActive("double");
      } else if (id === "shield") {
        status.toast("Shield aktiv");
        markActive("shield");
      } else if (id === "disrupt") {
        const target = msg.targetNickname || "Ziel";
        status.toast(msg.blockedByShield ? `Schild blockt — ${target} geschützt` : `Störimpuls trifft ${target}`);
      }
    }

    function onFx(msg) {
      const kind = msg?.kind;
      const actor = msg?.actorNickname || "?";
      const target = msg?.targetNickname || "?";
      const me = state.nickname;
      audio.playPowerUpFx(kind);
      if (kind === "shield_up") {
        fx.show(kind, "Schild aktiv", actor === me ? "Du bist geschützt" : `${actor} ist geschützt`);
        if (actor === me) markActive("shield");
      } else if (kind === "shield_break") {
        fx.show(kind, "Schild zerstört", actor === me ? "Dein Schild ist gebrochen" : `Schild von ${actor} zerstört`);
        if (actor === me) {
          active.delete("shield");
          refresh();
        }
      } else if (kind === "attack_launch") {
        fx.show(kind, "Störimpuls!", actor === me ? `Du greifst ${target} an` : `${actor} greift ${target} an`);
      } else if (kind === "attack_hit") {
        fx.show(
          kind,
          target === me ? "Du wurdest gestört!" : "Treffer!",
          target === me ? "Deine nächste Antwort zählt nicht" : `${target} ist gestört`,
        );
        if (target === me) {
          status.toast("Gestört — nächste Antwort zählt nicht");
        }
      } else if (kind === "attack_blocked") {
        fx.show(kind, "Geblockt!", target === me ? "Dein Schild hat gehalten" : `${target} blockt den Angriff`);
      }
    }

    function onError(msg) {
      if (state.questionOpen) {
        status.set("error", msg.error || "Power-Up fehlgeschlagen");
      }
    }

    function bind() {
      $("btn-target-cancel")?.addEventListener("click", () => hideTargetPicker());
    }

    return {
      bind,
      ensureButtons,
      refresh,
      hide,
      hideTargetPicker,
      clearActive,
      onInventory,
      onUsed,
      onFx,
      onError,
    };
  }

  window.TrainArenaPlayer = Object.assign(window.TrainArenaPlayer || {}, { createPowerUps });
})();
