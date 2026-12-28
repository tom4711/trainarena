(() => {
  /**
   * Host setup form (#75): quiz list, tag filter and the room options (power-ups, auto-advance,
   * race, exam), including which options exclude each other.
   */
  function createSetup({ $, lobby }) {
    const quizSelect = $("quiz-select");
    const btnCreate = $("btn-create");

    function readAutoAdvanceConfig() {
      const delay = parseInt($("aa-delay").value, 10);
      return {
        enabled: $("aa-enabled").checked,
        delaySeconds: [3, 5, 10].includes(delay) ? delay : 5,
      };
    }

    function readPowerUpConfig() {
      const num = (id) => {
        const v = parseInt($(id).value, 10);
        return Number.isFinite(v) ? Math.max(0, v) : 0;
      };
      return {
        enabled: $("pu-enabled").checked,
        starter: {
          fifty_fifty: num("pu-fifty"),
          double: num("pu-double"),
          extra_time: num("pu-extra"),
          shield: num("pu-shield"),
          disrupt: num("pu-disrupt"),
        },
        streakRewardEvery: num("pu-streak"),
        maxStackPerType: 3,
        hostEventsEnabled: true,
        maxHostEventPerQuestion: 1,
      };
    }

    function readExamConfig() {
      const enabled = !!$("exam-enabled")?.checked;
      const tags = [...document.querySelectorAll("#tag-filter input[data-tag]:checked")].map(
        (el) => el.dataset.tag,
      );
      return { enabled, tags };
    }

    function readRaceConfig() {
      return { enabled: !!$("async-race-enabled")?.checked };
    }

    function selectedQuizTitle() {
      return quizSelect.selectedOptions[0]?.textContent ?? "";
    }

    /** Everything CreateRoom needs. A race excludes exam and auto-advance; an exam excludes power-ups. */
    function readRoomConfig() {
      const race = readRaceConfig();
      const exam = race.enabled ? { enabled: false, tags: [] } : readExamConfig();
      const autoAdvance = race.enabled ? { enabled: false, delaySeconds: 5 } : readAutoAdvanceConfig();
      const powerUps = exam.enabled ? null : readPowerUpConfig();
      return { quizId: quizSelect.value, powerUps, autoAdvance, exam, race };
    }

    function startButtonLabel() {
      return readRaceConfig().enabled ? "Rennen starten"
        : $("exam-enabled").checked ? "Prüfung starten" : "Quiz starten";
    }

    // Only the effective options enter the room. Keep preferences when switching modes.
    const power = $("pu-enabled");
    const auto = $("aa-enabled");
    let preferPower = power.checked;
    let preferAuto = auto.checked;
    let expanded = false;

    function syncRules() {
      const race = readRaceConfig().enabled;
      const exam = $("exam-enabled").checked;
      const selected = quizSelect.selectedOptions[0];
      power.disabled = exam;
      power.checked = !exam && preferPower;
      auto.disabled = race;
      auto.checked = !race && preferAuto;
      $("aa-delay").hidden = !auto.checked;
      $("edit-power").hidden = !power.checked;
      $("powerup-setup").hidden = !power.checked || !expanded;
      $("edit-power").setAttribute("aria-expanded", String(!$("powerup-setup").hidden));
      $("edit-power").textContent = expanded ? "Fertig" : "Anpassen";
      const { starter, streakRewardEvery } = readPowerUpConfig();
      const stock = Object.values(starter).reduce((a, b) => a + b, 0);
      const bonus = streakRewardEvery ? `Bonus nach ${streakRewardEvery} in Folge` : "Kein Serienbonus";
      $("power-note").textContent = exam ? "In der Prüfung ausgeschaltet"
        : power.checked ? `${stock} zum Start · ${bonus}` : "Ohne zusätzliche Spielhilfen";
      $("advance-note").textContent = race ? "Jeder spielt im eigenen Tempo"
        : auto.checked ? "Nach der Rangliste" : "Du startest die nächste Frage";
      $("summary-title").textContent = selected?.dataset.title || "Quiz wählen";
      $("summary-count").textContent = selected?.dataset.count || "–";
      $("summary-mode").textContent = race ? "Rennen" : exam ? "Prüfung" : "Live-Quiz";
      $("summary-power").textContent = power.checked ? "Aktiv" : "Aus";
      $("summary-advance").textContent = race ? "Individuell"
        : auto.checked ? `Nach ${readAutoAdvanceConfig().delaySeconds} s` : "Manuell";
      $("tag-filter-wrap").hidden = race;
    }

    function lock() {
      btnCreate.disabled = true;
      document.querySelectorAll(".room-builder input, .room-builder select, #edit-power").forEach((el) => {
        el.disabled = true;
      });
    }

    async function loadQuizTags(quizId) {
      const wrap = $("tag-filter-wrap");
      const list = $("tag-filter");
      if (!wrap || !list) return;
      list.innerHTML = "";
      wrap.classList.add("hidden");
      if (!quizId) {
        wrap.classList.add("hidden");
        return;
      }
      try {
        const res = await fetch(`/api/quizzes/${quizId}/tags`);
        if (!res.ok) throw new Error("tags");
        const data = await res.json();
        if (quizId !== quizSelect.value) return;
        const tags = data.tags || [];
        if (!tags.length) {
          wrap.classList.add("hidden");
          return;
        }
        wrap.classList.remove("hidden");
        tags.forEach((tag) => {
          const label = document.createElement("label");
          label.className = "inline tag-option";
          label.innerHTML = `<input type="checkbox" data-tag="" /> <span></span>`;
          label.querySelector("input").dataset.tag = tag;
          label.querySelector("span").textContent = tag;
          list.appendChild(label);
        });
      } catch {
        if (quizId === quizSelect.value) wrap.classList.add("hidden");
      }
    }

    async function loadQuizzes() {
      quizSelect.disabled = true;
      quizSelect.innerHTML = `<option value="">Quiz werden geladen…</option>`;
      btnCreate.disabled = true;
      try {
        const res = await fetch("/api/quizzes");
        if (!res.ok) throw new Error(`HTTP ${res.status}`);
        const quizzes = await res.json();
        quizSelect.innerHTML = "";
        quizzes.forEach((q) => {
          const opt = document.createElement("option");
          opt.value = q.id;
          opt.dataset.title = q.title;
          opt.dataset.count = q.questionCount;
          opt.textContent = `${q.title} (${q.questionCount} ${q.questionCount === 1 ? "Frage" : "Fragen"})`;
          quizSelect.appendChild(opt);
        });
        if (quizzes.length === 0) {
          quizSelect.innerHTML = `<option value="">Kein Quiz vorhanden</option>`;
          lobby.setStatus("Kein Quiz vorhanden — zuerst im Editor anlegen.", "is-error");
          btnCreate.disabled = true;
          return;
        }
        const requested = new URLSearchParams(location.search).get("quiz");
        if (requested && quizzes.some((q) => q.id === requested)) quizSelect.value = requested;
        quizSelect.disabled = false;
        btnCreate.disabled = false;
        syncRules();
        await loadQuizTags(quizSelect.value);
      } catch (err) {
        quizSelect.innerHTML = `<option value="">Laden fehlgeschlagen</option>`;
        lobby.setStatus(`Quiz-Liste fehlgeschlagen: ${err}`, "is-error");
        btnCreate.disabled = true;
        throw err;
      }
    }

    function bind() {
      power.addEventListener("change", () => { preferPower = power.checked; });
      auto.addEventListener("change", () => { preferAuto = auto.checked; });
      $("edit-power").addEventListener("click", () => {
        expanded = !expanded;
        syncRules();
      });
      quizSelect.addEventListener("change", () => loadQuizTags(quizSelect.value));
      document.querySelector(".room-builder").addEventListener("change", syncRules);
      $("powerup-setup").addEventListener("input", syncRules);
      syncRules();
    }

    return {
      quizSelect,
      btnCreate,
      bind,
      loadQuizzes,
      readRoomConfig,
      selectedQuizTitle,
      lock,
      startButtonLabel,
    };
  }

  window.TrainArenaHost = Object.assign(window.TrainArenaHost || {}, { createSetup });
})();
