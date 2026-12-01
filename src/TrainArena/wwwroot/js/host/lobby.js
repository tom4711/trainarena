(() => {
  const STORAGE_ROOM = "trainarena.host.room";

  /** Host lobby (#75): status line, room code with join link and QR, player list, start button. */
  function createLobby({ $ }) {
    const lobbyStatus = $("lobby-status");
    const roomCodeEl = $("room-code");
    const qrWrap = $("qr-wrap");
    const qrCanvas = $("qr-canvas");
    const joinUrlEl = $("join-url");
    const playerList = $("player-list");
    const btnStart = $("btn-start");

    function setStatus(text, kind) {
      lobbyStatus.textContent = text;
      lobbyStatus.classList.remove("is-loading", "is-error", "is-ok");
      if (kind) lobbyStatus.classList.add(kind);
    }

    function storedRoom() {
      return sessionStorage.getItem(STORAGE_ROOM) || "";
    }

    function forgetRoom() {
      sessionStorage.removeItem(STORAGE_ROOM);
    }

    function showRoom(code) {
      sessionStorage.setItem(STORAGE_ROOM, code);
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
      QRCode.toCanvas(qrCanvas, url, { width: 180, margin: 1 }, (err) => {
        if (err) console.error(err);
      });
    }

    function renderPlayers(msg) {
      playerList.innerHTML = "";
      (msg.players || []).forEach((p) => {
        const li = document.createElement("li");
        li.textContent = p.nickname + (p.isConnected === false ? " (getrennt)" : "");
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

    return { btnStart, setStatus, storedRoom, forgetRoom, showRoom, renderPlayers };
  }

  window.TrainArenaHost = Object.assign(window.TrainArenaHost || {}, { createLobby });
})();
