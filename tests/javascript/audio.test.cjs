const assert = require("node:assert/strict");
const { readFileSync } = require("node:fs");
const path = require("node:path");
const { test } = require("node:test");
const vm = require("node:vm");

const webRoot = path.resolve(__dirname, "../../src/TrainArena/wwwroot");

function createEnvironment(savedSettings = {}) {
  const settings = new Map(Object.entries(savedSettings));
  const plays = [];
  class Audio {
    constructor(src) { this.src = src; }
    cloneNode() { return new Audio(this.src); }
    play() {
      plays.push({ src: this.src, volume: this.volume });
      return Promise.resolve();
    }
    pause() {}
  }
  const context = vm.createContext({
    window: {},
    localStorage: {
      getItem: (key) => settings.get(key) ?? null,
      setItem: (key, value) => settings.set(key, value),
    },
    Audio,
  });
  function load(file) {
    vm.runInContext(readFileSync(path.join(webRoot, file), "utf8"), context, { filename: file });
  }
  load("js/audio.js");
  return { context, load, plays, audio: context.window.TrainArenaAudio };
}

for (const [role, defaultVolume] of [["host", 0.22], ["player", 0.55]]) {
  for (const [description, savedVolume, expectedVolume] of [
    ["missing volume uses the audible default", undefined, defaultVolume],
    ["saved zero stays silent", "0", 0],
    ["saved volume is restored", "0.37", 0.37],
  ]) {
    test(`${role}: ${description}`, () => {
      const settings = savedVolume === undefined ? {} : {
        [`trainarena.${role}.audio.volume`]: savedVolume,
      };
      const { audio, plays } = createEnvironment(settings);
      const controller = audio.createAudioController({ role });
      controller.unlock();
      if (role === "player") controller.playAnswerResult(100);

      assert.deepEqual(plays, [{
        src: role === "host" ? "/audio/bgm-host.ogg" : "/audio/sfx-correct.ogg",
        volume: expectedVolume,
      }]);
    });
  }
}

async function loadPlayer({ search = "", stored = {} } = {}) {
  // Keep the volume nonzero so join/unlock regressions are independent of defaults.
  const env = createEnvironment({ "trainarena.player.audio.volume": "0.55" });
  const events = new Map();
  const elements = new Map();
  const messages = new Map();
  const calls = [];
  let reconnectedHandler = async () => {};
  function element(id) {
    if (!elements.has(id)) elements.set(id, {
      value: id === "code" ? "ABCD" : id === "nickname" ? "Tester" : "",
      classList: { add() {}, remove() {}, toggle() {}, contains: () => false },
      dataset: {},
      style: { setProperty() {} },
      querySelector: () => element(`${id} child`),
      querySelectorAll: () => [],
      setAttribute() {},
      removeAttribute() {},
      appendChild() {},
      replaceChildren(...children) { this.children = children; },
      scrollIntoView() {},
      addEventListener: (event, handler) => events.set(`${id}:${event}`, handler),
    });
    return elements.get(id);
  }
  const session = new Map(Object.entries(stored));
  const connection = {
    on: (event, handler) => messages.set(event, handler),
    onreconnected: (handler) => { reconnectedHandler = handler; },
    start: () => Promise.resolve(),
    invoke: async (...args) => { calls.push(args); },
  };
  Object.assign(env.context, {
    document: {
      getElementById: (id) => id === "app-version" ? null : element(id),
      createElement: () => element(`created ${elements.size}`),
    },
    setTimeout,
    clearTimeout,
    setInterval,
    clearInterval,
    location: { search },
    URLSearchParams,
    sessionStorage: {
      getItem: (key) => session.get(key) ?? null,
      setItem: (key, value) => session.set(key, value),
      removeItem: (key) => session.delete(key),
    },
    signalR: {
      HubConnectionBuilder: class {
        withUrl() { return this; }
        withAutomaticReconnect() { return this; }
        build() { return connection; }
      },
    },
  });
  env.context.window.scrollTo = () => {};
  env.context.window.matchMedia = () => ({ matches: false });
  for (const file of [
    "js/shared.js",
    "js/hub-client.js",
    "player/join.js",
    "player/powerups.js",
    "player/question.js",
    "player/board.js",
    "player/player.js",
  ]) {
    env.load(file);
  }
  // Finish initial connection setup before simulating a user gesture.
  await new Promise(setImmediate);
  return { ...env, events, messages, calls, element, reconnected: () => reconnectedHandler() };
}

for (const gesture of ["click", "Enter"]) {
  test(`player: joining with ${gesture} enables answer SFX`, async () => {
    const { events, messages, calls, plays } = await loadPlayer();
    if (gesture === "click") await events.get("btn-join:click")();
    else await events.get("nickname:keydown")({ key: "Enter", preventDefault() {} });

    assert.equal(calls[0]?.[0], "JoinRoom");
    assert.deepEqual(Array.from(calls[0]), ["JoinRoom", "ABCD", "Tester"]);
    // Race: the server sends the points with the answer.
    messages.get("AnswerAccepted")({ ok: true, error: null, points: 100 });
    assert.deepEqual(plays, [{ src: "/audio/sfx-correct.ogg", volume: 0.55 }]);
  });
}

test("player: rejoin after reconnect sends the token from Joined", async () => {
  const { events, messages, calls, reconnected } = await loadPlayer();
  await events.get("btn-join:click")();
  messages.get("Joined")({ nickname: "Tester", rejoinToken: "tok-123" });
  calls.length = 0;
  await reconnected();
  assert.deepEqual(Array.from(calls[0]), ["RejoinRoom", "ABCD", "Tester", "tok-123"]);
});

for (const [outcome, expected] of [["correct", "/audio/sfx-correct.ogg"], ["wrong", "/audio/sfx-wrong.ogg"]]) {
  test(`player: ${outcome} answer in a round is silent until the reveal`, async () => {
    const { events, messages, plays } = await loadPlayer();
    await events.get("btn-join:click")();
    messages.get("QuestionStarted")({ index: 0, totalQuestions: 1, text: "Q?", options: [], kind: "single" });
    messages.get("AnswerAccepted")({ ok: true, error: null, points: null });
    assert.deepEqual(plays, []);

    messages.get("QuestionEnded")({ index: 0, totalQuestions: 1, correctIndex: 0, kind: "single" });
    messages.get("Leaderboard")({
      entries: [{ nickname: "tester", score: 0, roundPoints: 0, outcome }],
      hasMoreQuestions: false,
    });
    assert.deepEqual(plays.map((p) => p.src), [expected]);
    messages.get("GameFinished")({ entries: [], review: [] });
  });
}

test("player: a new room link takes priority over an old session", async () => {
  const { calls, events, element } = await loadPlayer({
    search: "?code=ROOM02",
    stored: {
      "trainarena.player.code": "ROOM01",
      "trainarena.player.nickname": "Mia",
      "trainarena.player.token": "previous-room",
    },
  });
  assert.equal(calls.length, 0);
  assert.equal(element("code").value, "ROOM02");
  await events.get("btn-join:click")();
  assert.deepEqual(Array.from(calls[0]), ["JoinRoom", "ROOM02", "Mia"]);
  assert.equal(element("wait-code").textContent, "ROOM02");
  assert.equal(element("wait-avatar").children[0].textContent, "M");
});
