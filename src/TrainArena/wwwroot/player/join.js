(() => {
  const STORAGE_CODE = "trainarena.player.code";
  const STORAGE_NICK = "trainarena.player.nickname";
  // Proves this browser owns the nickname, so nobody else can take over a connected player.
  const STORAGE_TOKEN = "trainarena.player.token";

  /**
   * Player join form (#75): room code from the link or the last session, nickname, join with
   * fallback to rejoin, automatic rejoin after a reload or reconnect, and the version badge.
   */
  function createJoin({ $, hub, audio, state }) {
    const codeInput = $("code");
    const nickInput = $("nickname");
    const btnJoin = $("btn-join");
    const joinError = $("join-error");

    const params = new URLSearchParams(location.search);
    const linkedRoom = params.get("code")?.trim().toUpperCase();
    const previousRoom = sessionStorage.getItem(STORAGE_CODE);
    let roomCode = linkedRoom || previousRoom || "";
    state.nickname = sessionStorage.getItem(STORAGE_NICK) || "";
    if (roomCode) codeInput.value = roomCode;
    if (state.nickname) nickInput.value = state.nickname;

    function showError(text) {
      joinError.textContent = text;
    }

    function storedToken() {
      return sessionStorage.getItem(STORAGE_TOKEN) || null;
    }

    /** Server confirmed the join: keep the rejoin token for reloads and reconnects. */
    function onJoined(msg) {
      if (msg?.rejoinToken) sessionStorage.setItem(STORAGE_TOKEN, msg.rejoinToken);
    }

    async function joinOrRejoin(code, nick, preferRejoin) {
      if (code !== sessionStorage.getItem(STORAGE_CODE) || nick !== state.nickname) sessionStorage.removeItem(STORAGE_TOKEN);
      roomCode = code;
      state.nickname = nick;
      sessionStorage.setItem(STORAGE_CODE, code);
      sessionStorage.setItem(STORAGE_NICK, nick);
      $("me").textContent = nick;
      $("wait-avatar").replaceChildren(window.TrainArenaShared.avatar(nick));
      $("wait-code").textContent = code;
      if (preferRejoin) {
        await hub.rejoinRoom(code, nick, storedToken());
      } else {
        try {
          await hub.joinRoom(code, nick);
        } catch {
          await hub.rejoinRoom(code, nick, storedToken());
        }
      }
    }

    async function tryJoin() {
      showError("");
      const code = codeInput.value.trim().toUpperCase();
      const nick = nickInput.value.trim();
      if (!code || code.length < 4) {
        showError("Bitte einen gültigen Raum-Code eingeben.");
        return;
      }
      if (!nick) {
        showError("Bitte einen Nickname eingeben.");
        return;
      }
      audio.unlock();
      btnJoin.classList.add("is-busy");
      btnJoin.disabled = true;
      btnJoin.textContent = "Beitreten…";
      try {
        await joinOrRejoin(code, nick, false);
      } catch {
        try {
          await joinOrRejoin(code, nick, true);
        } catch (err2) {
          showError(String(err2?.message || err2));
        }
      } finally {
        btnJoin.classList.remove("is-busy");
        btnJoin.disabled = false;
        btnJoin.textContent = "Beitreten";
      }
    }

    /** After connecting: rejoin the room of the last session, if any. */
    async function resume() {
      if (!roomCode || roomCode !== previousRoom || !state.nickname) return;
      try {
        await joinOrRejoin(roomCode, state.nickname, true);
      } catch {
        // stay on join form
      }
    }

    async function rejoinAfterReconnect() {
      if (!roomCode || !state.nickname) return;
      try {
        await hub.rejoinRoom(roomCode, state.nickname, storedToken());
      } catch (err) {
        showError(`Reconnect fehlgeschlagen: ${err}`);
      }
    }

    function connectionFailed(err) {
      showError(`Verbindung fehlgeschlagen: ${err}`);
      btnJoin.disabled = true;
    }

    function showVersion() {
      const el = $("app-version");
      if (!el) return;
      fetch("/health")
        .then((r) => (r.ok ? r.json() : null))
        .then((data) => {
          if (data?.version) {
            el.textContent = `v${data.version}`;
            el.hidden = false;
          }
        })
        .catch(() => {});
    }

    function bind() {
      $("another-room").addEventListener("click", () => {
        sessionStorage.removeItem(STORAGE_CODE);
        sessionStorage.removeItem(STORAGE_TOKEN);
        location.assign("/player/");
      });
      btnJoin.addEventListener("click", () => {
        tryJoin();
      });
      nickInput.addEventListener("keydown", (ev) => {
        if (ev.key === "Enter") {
          ev.preventDefault();
          tryJoin();
        }
      });
      codeInput.addEventListener("keydown", (ev) => {
        if (ev.key === "Enter") {
          ev.preventDefault();
          nickInput.focus();
        }
      });
    }

    return {
      bind,
      onJoined,
      showVersion,
      showError,
      resume,
      rejoinAfterReconnect,
      connectionFailed,
      hide: () => $("join").classList.add("hidden"),
    };
  }

  window.TrainArenaPlayer = Object.assign(window.TrainArenaPlayer || {}, { createJoin });
})();
