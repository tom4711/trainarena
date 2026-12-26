(() => {
  /**
   * Host setup form (#75): quiz list, tag filter and the room options (power-ups, auto-advance,
   * race, exam), including which options exclude each other.
   */
  function createSetup({ $, lobby }) {
    const quizSelect = $("quiz-select");
    const btnCreate = $("btn-create");
    const btnStart = $("btn-start");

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

    function updateStartButtonLabel() {
      if (!btnStart || btnStart.classList.contains("hidden")) return;
      btnStart.textContent = readRaceConfig().enabled ? "Rennen starten" : "Quiz starten";
    }

    function syncExamUi() {
      const on = !!$("exam-enabled")?.checked;
      const pu = $("powerup-setup");
      if (pu) {
        pu.classList.toggle("is-disabled", on);
        pu.querySelectorAll("input").forEach((el) => {
          el.disabled = on;
        });
      }
    }

    function syncRaceUi() {
      const raceCb = $("async-race-enabled");
      const raceOn = !!raceCb?.checked;
      const examOn = !!$("exam-enabled")?.checked;
      const aaOn = !!$("aa-enabled")?.checked;

      if (raceCb) raceCb.disabled = examOn || aaOn;
      $("exam-setup")?.querySelectorAll("input").forEach((el) => {
        el.disabled = raceOn;
      });
      $("auto-advance-setup")?.querySelectorAll("input, select").forEach((el) => {
        el.disabled = raceOn;
      });

      if (raceOn) {
        const pu = $("powerup-setup");
        if (pu) {
          pu.classList.remove("is-disabled");
          pu.querySelectorAll("input").forEach((el) => {
            el.disabled = false;
          });
        }
      } else {
        syncExamUi();
      }
      updateStartButtonLabel();
    }

    /** Once the room exists its options are fixed. */
    function lock() {
      btnCreate.disabled = true;
      quizSelect.disabled = true;
      for (const id of ["powerup-setup", "auto-advance-setup", "exam-setup", "async-race-setup"]) {
        $(id)?.querySelectorAll("input, select").forEach((el) => {
          el.disabled = true;
        });
      }
    }

    async function loadQuizTags(quizId) {
      const wrap = $("tag-filter-wrap");
      const list = $("tag-filter");
      if (!wrap || !list) return;
      list.innerHTML = "";
      if (!quizId) {
        wrap.classList.add("hidden");
        return;
      }
      try {
        const res = await fetch(`/api/quizzes/${quizId}/tags`);
        if (!res.ok) throw new Error("tags");
        const data = await res.json();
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
        wrap.classList.add("hidden");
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
          opt.textContent = `${q.title} (${q.questionCount} Fragen)`;
          quizSelect.appendChild(opt);
        });
        if (quizzes.length === 0) {
          quizSelect.innerHTML = `<option value="">Kein Quiz vorhanden</option>`;
          lobby.setStatus("Kein Quiz vorhanden — zuerst im Editor anlegen.", "is-error");
          btnCreate.disabled = true;
          return;
        }
        quizSelect.disabled = false;
        btnCreate.disabled = false;
        await loadQuizTags(quizSelect.value);
        syncRaceUi();
      } catch (err) {
        quizSelect.innerHTML = `<option value="">Laden fehlgeschlagen</option>`;
        lobby.setStatus(`Quiz-Liste fehlgeschlagen: ${err}`, "is-error");
        btnCreate.disabled = true;
        throw err;
      }
    }

    function bind() {
      quizSelect.addEventListener("change", () => {
        loadQuizTags(quizSelect.value);
      });
      $("async-race-enabled")?.addEventListener("change", () => {
        if ($("async-race-enabled")?.checked) {
          if ($("exam-enabled")) $("exam-enabled").checked = false;
          if ($("aa-enabled")) $("aa-enabled").checked = false;
        }
        syncRaceUi();
      });
      $("exam-enabled")?.addEventListener("change", () => {
        if ($("exam-enabled")?.checked && $("async-race-enabled")) {
          $("async-race-enabled").checked = false;
        }
        syncExamUi();
        syncRaceUi();
      });
      $("aa-enabled")?.addEventListener("change", () => {
        if ($("aa-enabled")?.checked && $("async-race-enabled")) {
          $("async-race-enabled").checked = false;
        }
        syncRaceUi();
      });
    }

    return {
      quizSelect,
      btnCreate,
      bind,
      loadQuizzes,
      readRoomConfig,
      selectedQuizTitle,
      lock,
      updateStartButtonLabel,
    };
  }

  window.TrainArenaHost = Object.assign(window.TrainArenaHost || {}, { createSetup });
})();
