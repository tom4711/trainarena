(() => {
  const STORAGE_ROOM = "trainarena.host.room";
  // Proves host ownership on rejoin; the room code alone is visible to everyone.
  const STORAGE_TOKEN = "trainarena.host.token";
  const STORAGE_START_LABEL = "trainarena.host.startLabel";
  const STORAGE_QUIZ = "trainarena.host.quiz";
  /** Drawn large and scaled down by CSS, so it stays sharp on the beamer. */
  const QR_PIXELS = 720;

  /** Host lobby (#75): status line, room code with join link and QR, player list, start button. */
  function createLobby({ $ }) {
    const setupPanel = $("setup");
    const roomQuizEl = $("room-quiz");
    const roomCodeEl = $("room-code");
    const qrWrap = $("qr-wrap");
    const qrCanvas = $("qr-canvas");
    const joinUrlEl = $("join-url");
    const playerList = $("player-list");
    const btnStart = $("btn-start");

    function setStatus(text, kind) {
      const lobbyStatus = setupPanel.classList.contains("is-lobby") ? $("lobby-status") : $("setup-status");
      lobbyStatus.textContent = text;
      lobbyStatus.classList.remove("is-loading", "is-error", "is-ok");
      if (kind) lobbyStatus.classList.add(kind);
    }

    function storedRoom() {
      return sessionStorage.getItem(STORAGE_ROOM) || "";
    }

    function storedToken() {
      return sessionStorage.getItem(STORAGE_TOKEN) || "";
    }

    function forgetRoom() {
      sessionStorage.removeItem(STORAGE_ROOM);
      sessionStorage.removeItem(STORAGE_TOKEN);
      sessionStorage.removeItem(STORAGE_QUIZ);
      sessionStorage.removeItem(STORAGE_START_LABEL);
    }

    /** The quiz of a new room; after a reload the form no longer knows it. */
    function rememberQuiz(title, startLabel) {
      sessionStorage.setItem(STORAGE_START_LABEL, startLabel);
      sessionStorage.setItem(STORAGE_QUIZ, title);
    }

    /** The room is open: its settings are fixed, so the panel only shows how to join. */
    function showRoom(code, hostToken) {
      setupPanel.classList.add("is-lobby");
      window.scrollTo(0, 0);
      const quiz = sessionStorage.getItem(STORAGE_QUIZ) || "";
      btnStart.textContent = sessionStorage.getItem(STORAGE_START_LABEL) || "Quiz starten";
      roomQuizEl.textContent = quiz;
      roomQuizEl.classList.toggle("hidden", !quiz);
      sessionStorage.setItem(STORAGE_ROOM, code);
      if (hostToken) sessionStorage.setItem(STORAGE_TOKEN, hostToken);
      roomCodeEl.textContent = code;
      roomCodeEl.classList.remove("hidden");
      const url = `${location.origin}/player/?code=${encodeURIComponent(code)}`;
      joinUrlEl.innerHTML = `Beitrittslink: <a href="${url}">${url}</a>`;
      qrWrap.classList.remove("hidden");
      if (!window.QRCode) {
        console.error("QRCode-Bibliothek nicht geladen — QR-Anzeige nicht möglich.");
        return;
      }
      const ctx = qrCanvas.getContext("2d");
      if (ctx) {
        ctx.clearRect(0, 0, qrCanvas.width, qrCanvas.height);
      }
      QRCode.toCanvas(qrCanvas, url, { width: QR_PIXELS, margin: 4 }, (err) => {
        if (err) console.error(err);
        // The library pins the pixel size as inline style; arena.css decides the size on screen.
        qrCanvas.removeAttribute("style");
      });
    }

    function renderPlayers(msg) {
      playerList.innerHTML = "";
      (msg.players || []).forEach((p) => {
        const li = document.createElement("li");
        const name = document.createElement("span");
        name.textContent = p.nickname + (p.isConnected === false ? " (getrennt)" : "");
        li.append(window.TrainArenaShared.avatar(p.nickname), name);
        if (p.isConnected === false) li.classList.add("offline");
        playerList.appendChild(li);
      });
      const count = msg.connectedCount ?? 0;
      setStatus(
        count === 0 ? "0 Spieler verbunden — warte auf Beitritte…" : `${count} Spieler verbunden`,
        count > 0 ? "is-ok" : null,
      );
      btnStart.disabled = count < 1;
    }

    return { btnStart, setStatus, storedRoom, storedToken, forgetRoom, rememberQuiz, showRoom, renderPlayers };
  }

  window.TrainArenaHost = Object.assign(window.TrainArenaHost || {}, { createLobby });
})();
