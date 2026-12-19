const assert = require("node:assert/strict");
const { readFileSync } = require("node:fs");
const path = require("node:path");
const { test } = require("node:test");
const vm = require("node:vm");

function loadCsv() {
  const context = vm.createContext({ window: {} });
  const file = path.resolve(__dirname, "../../src/TrainArena/wwwroot/js/host/results-csv.js");
  vm.runInContext(readFileSync(file, "utf8"), context, { filename: "results-csv.js" });
  return context.window.TrainArenaHost.resultsCsv;
}

const review = [
  { index: 0, text: "Port von HTTPS?", answeredCount: 2, correctCount: 1 },
  { index: 1, text: "Was gibt das aus?\n```csharp\nConsole.Write(1);\n```", answeredCount: 1, correctCount: 1 },
];

test("one row per player with right/wrong per question", () => {
  const csv = loadCsv().buildResultsCsv(
    { review, examMode: false },
    {
      players: [
        { nickname: "Ada", score: 1800, answers: [true, true] },
        { nickname: "Bob", score: 0, answers: [false, null] },
      ],
    },
  );
  const lines = csv.replace(/^\uFEFF/, "").split("\r\n");
  assert.equal(lines[0], "Rang;Nickname;Punkte;Richtig;Beantwortet;F1;F2");
  assert.equal(lines[1], "1;Ada;1800;2;2;richtig;richtig");
  assert.equal(lines[2], "2;Bob;0;0;1;falsch;–");
  assert.equal(lines[5], "F1;Port von HTTPS?;50 %");
  assert.equal(lines[6], "F2;Was gibt das aus? [Code];100 %");
});

test("exam mode adds IHK points, grade and pass", () => {
  const csv = loadCsv().buildResultsCsv(
    { review, examMode: true, ihkResults: [{ nickname: "Ada", points: 92, grade: 1, passed: true }] },
    { players: [{ nickname: "Ada", score: 1800, answers: [true, true] }] },
  );
  const lines = csv.replace(/^\uFEFF/, "").split("\r\n");
  assert.equal(lines[0], "Rang;Nickname;Punkte;IHK-Punkte;Note;Bestanden;Richtig;Beantwortet;F1;F2");
  assert.equal(lines[1], "1;Ada;1800;92;1;ja;2;2;richtig;richtig");
});

test("nicknames cannot inject formulas or break columns", () => {
  const csv = loadCsv().buildResultsCsv(
    { review: [], examMode: false },
    { players: [{ nickname: "=HYPERLINK(1)", score: 0, answers: [] }, { nickname: 'a;"b"', score: 0, answers: [] }] },
  );
  const lines = csv.replace(/^\uFEFF/, "").split("\r\n");
  assert.equal(lines[1], "1;'=HYPERLINK(1);0;0;0");
  assert.equal(lines[2], '2;"a;""b""";0;0;0');
});
