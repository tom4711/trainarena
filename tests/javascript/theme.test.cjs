const assert = require("node:assert/strict");
const { readFileSync } = require("node:fs");
const path = require("node:path");
const { test } = require("node:test");
const vm = require("node:vm");

const webRoot = path.resolve(__dirname, "../../src/TrainArena/wwwroot");

function createEnvironment({ stored, prefersLight = false } = {}) {
  const settings = new Map();
  if (stored !== undefined) settings.set("trainarena.theme", stored);
  const attrs = new Map();
  const toggleAttrs = new Map();
  let clickHandler = null;
  const toggleButton = {
    dataset: {},
    setAttribute: (k, v) => toggleAttrs.set(k, v),
    addEventListener: (type, fn) => {
      if (type === "click") clickHandler = fn;
    },
  };
  const documentElement = {
    setAttribute: (k, v) => attrs.set(k, v),
    removeAttribute: (k) => attrs.delete(k),
  };
  const document = {
    documentElement,
    readyState: "complete",
    querySelector: () => null,
    querySelectorAll: (sel) => (sel === "[data-theme-toggle]" ? [toggleButton] : []),
    addEventListener: () => {},
  };
  const window = {
    matchMedia: (q) => ({
      matches: q.includes("light") ? prefersLight : false,
      addEventListener: () => {},
    }),
  };
  const context = vm.createContext({
    window,
    document,
    localStorage: {
      getItem: (key) => settings.get(key) ?? null,
      setItem: (key, value) => settings.set(key, value),
    },
  });
  vm.runInContext(readFileSync(path.join(webRoot, "js/theme.js"), "utf8"), context, { filename: "theme.js" });
  return { settings, attrs, toggleAttrs, click: () => clickHandler(), theme: window.TrainArenaTheme };
}

test("without a stored choice the OS preference wins and nothing is written", () => {
  const env = createEnvironment({ prefersLight: true });
  assert.equal(env.attrs.has("data-theme"), false);
  assert.equal(env.theme.current(), "light");
  assert.equal(env.settings.size, 0);
  assert.equal(env.toggleAttrs.get("aria-pressed"), "true");
});

test("system dark is the fallback", () => {
  const env = createEnvironment({ prefersLight: false });
  assert.equal(env.theme.current(), "dark");
  assert.equal(env.toggleAttrs.get("aria-label"), "Helles Design einschalten");
});

test("a stored choice is applied before paint", () => {
  const env = createEnvironment({ stored: "light", prefersLight: false });
  assert.equal(env.attrs.get("data-theme"), "light");
  assert.equal(env.theme.current(), "light");
});

test("invalid stored values are ignored", () => {
  const env = createEnvironment({ stored: "neon", prefersLight: true });
  assert.equal(env.attrs.has("data-theme"), false);
  assert.equal(env.theme.current(), "light");
});

test("the toggle flips the theme and remembers it", () => {
  const env = createEnvironment({ prefersLight: false });
  env.click();
  assert.equal(env.attrs.get("data-theme"), "light");
  assert.equal(env.settings.get("trainarena.theme"), "light");
  assert.equal(env.toggleAttrs.get("aria-label"), "Dunkles Design einschalten");
  env.click();
  assert.equal(env.attrs.get("data-theme"), "dark");
  assert.equal(env.settings.get("trainarena.theme"), "dark");
});

test("answer shapes are distinct and named", () => {
  const context = vm.createContext({ window: {} });
  vm.runInContext(readFileSync(path.join(webRoot, "js/shared.js"), "utf8"), context, { filename: "shared.js" });
  const { answerShape } = context.window.TrainArenaShared;
  const shapes = [0, 1, 2, 3, 4, 5].map((i) => answerShape(i));
  assert.equal(new Set(shapes.map((s) => s.name)).size, 6);
  assert.equal(new Set(shapes.map((s) => s.svg)).size, 6);
  for (const s of shapes) assert.match(s.svg, /aria-hidden="true"/);
});
