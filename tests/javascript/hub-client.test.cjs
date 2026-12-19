const assert = require("node:assert/strict");
const { readFileSync } = require("node:fs");
const path = require("node:path");
const { test } = require("node:test");
const vm = require("node:vm");

const repo = path.resolve(__dirname, "../..");

function loadHubClient() {
  const handlers = new Map();
  const calls = [];
  const connection = {
    on: (event, handler) => handlers.set(event, handler),
    onreconnected() {},
    start: () => Promise.resolve(),
    invoke: async (...args) => { calls.push(args); },
  };
  const context = vm.createContext({
    window: {},
    signalR: {
      HubConnectionBuilder: class {
        withUrl() { return this; }
        withAutomaticReconnect() { return this; }
        build() { return connection; }
      },
    },
  });
  const file = path.join(repo, "src/TrainArena/wwwroot/js/hub-client.js");
  vm.runInContext(readFileSync(file, "utf8"), context, { filename: "hub-client.js" });
  return { hub: context.window.TrainArenaHub, handlers, calls };
}

test("hub events cover every IGameClient method the pages listen to", () => {
  const { hub } = loadHubClient();
  const source = readFileSync(path.join(repo, "src/TrainArena/Hubs/IGameClient.cs"), "utf8");
  const serverEvents = [...source.matchAll(/Task (\w+)\(/g)].map((m) => m[1]);
  const clientEvents = Object.values(hub.HubEvents);
  for (const event of clientEvents) {
    assert.ok(serverEvents.includes(event), `${event} is not an IGameClient method`);
  }
  // Sent by the server but not used by any page yet.
  const unused = serverEvents.filter((e) => !clientEvents.includes(e)).sort();
  assert.deepEqual(unused, ["PlayerJoined", "ScoreUpdate"]);
});

test("unknown event names are rejected", () => {
  const { hub } = loadHubClient();
  const client = hub.createHubClient();
  assert.throws(() => client.on("QuestionStart", () => {}), /Unbekanntes Hub-Ereignis/);
  client.on(hub.HubEvents.RaceScoreboard, () => {});
});

test("typed methods invoke the GameHub method names", async () => {
  const { hub, calls } = loadHubClient();
  const client = hub.createHubClient();
  await client.submitAnswer(2, null);
  await client.submitChoices([0, 2], 3);
  await client.usePowerUp("disrupt", "Bob");
  await client.listRaceDisruptTargets();
  await client.createRoom("q", null, { enabled: false }, { enabled: false, tags: [] }, { enabled: true });
  await client.rejoinHost("ABCD", "host-secret");
  await client.rejoinRoom("ABCD", "Ada", undefined);
  await client.pauseQuestion();
  await client.resumeQuestion();
  assert.deepEqual(calls.map((c) => Array.from(c)), [
    ["SubmitAnswer", 2, null],
    ["SubmitChoices", [0, 2], 3],
    ["UsePowerUp", "disrupt", "Bob"],
    ["ListAsyncDisruptTargets"],
    ["CreateRoom", "q", null, { enabled: false }, { enabled: false, tags: [] }, { enabled: true }],
    // Tokens are always sent (null when unknown): SignalR has no optional hub parameters.
    ["RejoinHost", "ABCD", "host-secret"],
    ["RejoinRoom", "ABCD", "Ada", null],
    ["PauseQuestion"],
    ["ResumeQuestion"],
  ]);
});
