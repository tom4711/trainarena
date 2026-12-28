import { readFile } from "node:fs/promises";
import { test as base, expect } from "@playwright/test";

/** Right answers of the seeded quiz "Ausbildung Basics" (src/TrainArena/Data/SeedData.cs). */
const RIGHT_ANSWERS = {
  "Wie viele Bundesländer hat Deutschland?": "16",
  "Was bedeutet die Abkürzung „Azubi“?": "Auszubildender",
  "Wer schließt den Ausbildungsvertrag?":
    "Ausbildungsbetrieb und Auszubildende/r (ggf. gesetzliche Vertretung)",
  "Wofür steht „BBiG“?": "Berufsbildungsgesetz",
};
const QUESTION_COUNT = Object.keys(RIGHT_ANSWERS).length;

/**
 * `newPage()` opens a page as a separate person (own storage). Every person is cut off from the
 * internet, and a console error or a request to another host fails the test: in a training room
 * the app has to work without internet.
 */
const test = base.extend({
  newPage: async ({ browser, baseURL }, use, testInfo) => {
    const problems = [];
    const contexts = [];
    await use(async (who) => {
      const context = await browser.newContext({ baseURL, acceptDownloads: true });
      contexts.push(context);
      await context.tracing.start({ screenshots: true, snapshots: true, title: who });
      await context.route(
        (url) => url.host !== new URL(baseURL).host,
        (route) => {
          problems.push(`${who}: external request ${route.request().url()}`);
          return route.abort();
        },
      );
      const page = await context.newPage();
      page.on("console", (m) => m.type() === "error" && problems.push(`${who}: ${m.text()}`));
      page.on("pageerror", (e) => problems.push(`${who}: ${e}`));
      return page;
    });

    const failed = testInfo.status !== testInfo.expectedStatus || problems.length > 0;
    for (const [i, context] of contexts.entries()) {
      await context.tracing.stop(failed ? { path: testInfo.outputPath(`trace-${i}.zip`) } : {});
      await context.close();
    }
    expect(problems).toEqual([]);
  },
});

async function createRoom(host, choose = async () => {}) {
  await host.goto("/");
  await expect(host.locator("#btn-create")).toBeEnabled();
  await choose(host);
  await host.click("#btn-create");
  await expect(host.locator("#room-code")).toHaveText(/^[A-Z0-9]{6}$/);
  return host.locator("#room-code").textContent();
}

async function join(player, code, nickname) {
  await player.goto(`/player/?code=${code}`);
  await player.fill("#nickname", nickname);
  await player.click("#btn-join");
  await expect(player.locator("#me")).toHaveText(nickname);
}

async function onQuestion(player, number) {
  await expect(player.locator("#q-progress")).toHaveText(`Frage ${number} von ${QUESTION_COUNT}`);
}

/** Clicks the right answer, or a wrong one. */
async function answer(player, correctly) {
  const right = RIGHT_ANSWERS[(await player.locator("#q-text").textContent()).trim()];
  expect(right).toBeTruthy();
  const texts = (await player.locator("#answers .ans-text").allTextContents()).map((t) => t.trim());
  const index = texts.findIndex((t) => (t === right) === correctly);
  await player.locator("#answers button").nth(index).click();
}

test("normale Runde: Neuladen, Rangliste und CSV-Export", async ({ newPage }) => {
  const [host, ada, bob] = [await newPage("Host"), await newPage("Ada"), await newPage("Bob")];
  const code = await createRoom(host);
  await join(ada, code, "Ada");
  await join(bob, code, "Bob");
  await expect(host.locator("#player-list li")).toHaveCount(2);
  await host.click("#btn-start");

  for (let number = 1; number <= QUESTION_COUNT; number++) {
    await onQuestion(ada, number);
    await onQuestion(bob, number);
    if (number === 2) {
      await ada.reload();
      await onQuestion(ada, number);
      await host.reload();
      await expect(host.locator("#question-text")).toBeVisible();
    }

    await answer(ada, true);
    await expect(ada.locator("#answer-status")).toContainText("Gesendet");
    await expect(ada.locator("#verdict")).toBeHidden();
    await answer(bob, false);
    await expect(ada.locator("#verdict")).toContainText("Richtig! +");
    await expect(bob.locator("#verdict")).toContainText("Leider falsch");
    await expect(ada.locator("#board")).toBeVisible();
    // After the last question only the podium tells who won.
    const last = number === QUESTION_COUNT;
    await expect(host.locator("#board-list li")).toHaveCount(last ? 0 : 2);
    if (last) await expect(ada.locator("#wait-host")).toHaveText("Gleich kommt die Siegerehrung…");
    await host.click("#btn-next");
  }

  await expect(host.locator("#finished")).toBeVisible();
  await expect(host.locator("#board-list li").first()).toContainText("Ada");
  await expect(host.locator("#podium .podium-name")).toHaveText(["Ada"]);
  await expect(ada.locator("#done")).toBeVisible();
  await expect(bob.locator("#my-place")).toHaveText("Dein Platz: 2 von 2");
  await expect(host.locator("#review-list > *")).toHaveCount(QUESTION_COUNT);
  const firstReview = host.locator("#review-list details").first();
  await expect(firstReview.locator(".review-rate")).toHaveText("50 % richtig");
  await firstReview.locator("summary").click();
  await expect(firstReview.locator(".review-options")).toBeVisible();

  const downloading = host.waitForEvent("download");
  await host.click("#btn-export-results");
  const rows = (await readFile(await (await downloading).path(), "utf8")).split("\r\n");
  expect(rows[0]).toContain("Rang;Nickname;Punkte;Richtig;Beantwortet;F1;F2;F3;F4");
  expect(rows[1]).toMatch(/^1;Ada;\d+;4;4;/);
  expect(rows[2]).toMatch(/^2;Bob;0;0;4;/);
});

test("Async-Rennen: jeder spielt im eigenen Tempo", async ({ newPage }) => {
  const [host, ada, bob] = [await newPage("Host"), await newPage("Ada"), await newPage("Bob")];
  const code = await createRoom(host, (page) => page.check("#async-race-enabled"));
  await join(ada, code, "Ada");
  await join(bob, code, "Bob");
  await host.click("#btn-start");

  for (const [player, correctly] of [[ada, true], [bob, false]]) {
    for (let number = 1; number <= QUESTION_COUNT; number++) {
      await onQuestion(player, number);
      await answer(player, correctly);
    }
    if (player === ada) {
      await expect(host.locator("#async-scoreboard-list")).toContainText("4/4");
      await expect(host.locator("#finished")).toBeHidden();
    }
  }

  await expect(host.locator("#finished")).toBeVisible();
  await expect(host.locator("#board-list li").first()).toContainText("Ada");
  await expect(bob.locator("#done")).toBeVisible();
});

test("Prüfungsmodus: IHK-Ergebnis am Ende", async ({ newPage }) => {
  const [host, ada] = [await newPage("Host"), await newPage("Ada")];
  const code = await createRoom(host, (page) => page.check("#exam-enabled"));
  await join(ada, code, "Ada");
  await host.click("#btn-start");

  for (let number = 1; number <= QUESTION_COUNT; number++) {
    await onQuestion(ada, number);
    await answer(ada, true);
    await expect(host.locator("#btn-next")).toBeVisible();
    await host.click("#btn-next");
  }

  await expect(ada.locator("#ihk-results")).toContainText("100");
  await expect(host.locator("#finished")).toBeVisible();
});

/** Everything a room has to read from the beamer lies inside the window, without scrolling. */
async function expectInView(page, ...selectors) {
  for (const selector of selectors) {
    await expect(page.locator(selector), selector).toBeInViewport({ ratio: 1 });
  }
}

for (const viewport of [{ width: 1920, height: 1080 }, { width: 1280, height: 720 }]) {
  test(`Beamer ${viewport.width}×${viewport.height}: Lobby und Frage passen ohne Scrollen`, async ({ newPage }) => {
    const [host, ada] = [await newPage("Host"), await newPage("Ada")];
    await host.setViewportSize(viewport);
    const code = await createRoom(host);
    await join(ada, code, "Ada");
    await expect(host.locator("#player-list li")).toHaveCount(1);
    await expectInView(host, "#qr-canvas", "#join-url", "#room-code", "#btn-start");
    await expect(host.locator("#room-quiz")).toContainText("Ausbildung Basics");
    await host.reload();
    await expect(host.locator("#player-list li")).toHaveCount(1);
    await expectInView(host, "#qr-canvas", "#btn-start");
    await expect(host.locator("#room-quiz")).toContainText("Ausbildung Basics");
    const qr = await host.locator("#qr-canvas").boundingBox();
    expect(qr.height).toBeGreaterThan(viewport.height * 0.4);

    await host.click("#btn-start");
    for (let number = 1; number <= QUESTION_COUNT; number++) {
      await onQuestion(ada, number);
      await expect(host.locator("#progress")).toContainText(`Frage ${number} von`);
      await expectInView(host, "#question-text", "#options", "#btn-pause", "#btn-audio-mute");
      const { fontSize, height } = await host.locator("#options").evaluate((el) => ({
        fontSize: parseFloat(getComputedStyle(el.querySelector("li")).fontSize),
        height: el.closest("#live").offsetHeight,
      }));
      expect(fontSize).toBeGreaterThan(viewport.height * 0.035);
      expect(height).toBeGreaterThan(viewport.height * 0.7);
      await answer(ada, true);
      await expect(host.locator("#btn-next")).toBeVisible();
      await expectInView(host, "#options", "#reveal", "#btn-next");
      await host.click("#btn-next");
    }
    await expect(host.locator("#finished")).toBeVisible();
  });
}

test("Schätzen: Vorschau, mobile Eingabe, Auflösung und Review", async ({ newPage }) => {
  const host = await newPage("Host");
  const player = await newPage("Mia");
  const title = `Zahlenrunde ${Date.now()}`;
  await host.goto("/Editor");
  await host.fill('input[name="title"]', title);
  await host.click('button:has-text("Anlegen")');
  const form = host.locator("#add-question-form");
  await form.locator('[name="displayKind"]').selectOption("Estimate");
  await form.locator('[name="text"]').fill("Wie lang ist ein Marathon?");
  await form.locator('[name="estimateTarget"]').fill("42,195");
  await form.locator('[name="estimateTolerance"]').fill("0,5");
  await form.locator('[name="estimateUnit"]').fill("km");
  const preview = form.locator(".question-preview-panel");
  await expect(preview).toContainText("km");
  await expect(preview).not.toContainText(/42[.,]195|0[.,]5/);
  await form.locator('button[type="submit"]').click();
  await expect(host.locator(".q-estimate-card")).toContainText("42,195");

  const code = await createRoom(host, async (page) => {
    await page.selectOption("#quiz-select", { label: `${title} (1 Frage)` });
    await page.check("#aa-enabled");
    await page.check("#async-race-enabled");
    await expect(page.locator("#aa-enabled")).toBeDisabled();
    await page.check("#exam-enabled");
    await expect(page.locator("#aa-enabled")).toBeChecked();
    await expect(page.locator("#pu-enabled")).toBeDisabled();
    await page.check('input[name="mode"][value="live"]');
    await expect(page.locator("#pu-enabled")).toBeChecked();
    await page.uncheck("#aa-enabled");
  });
  await player.setViewportSize({ width: 390, height: 844 });
  await join(player, code, "Mia");
  await host.click("#btn-start");
  await expect(player.locator('[data-powerup="fifty_fifty"]')).toBeHidden();
  await player.fill(".estimate-input input", "42,4");
  await expect(player.locator(".estimate-input span")).toHaveText("km");
  await expect(host.locator("#live")).not.toContainText(/42[.,]195/);
  await player.click(".typed-answer button");
  await expect(player.locator("#verdict")).toContainText("Richtig!");
  await expect(host.locator("#reveal")).toContainText("42,195 km (± 0,5 km)");
  await expect(host.locator("#reveal-extra")).toContainText("42,4 km");
  await host.click("#btn-next");
  await expect(host.locator("#review-list")).toContainText("100 % richtig");
  await expect(host.locator("#review-list")).toContainText("42,4 km");
  await expect(host.locator(".estimate-review")).toBeVisible();
  await expect(player.locator("#my-place")).toContainText("1 von 1");
  await player.click("#another-room");
  await expect(player.locator("#code")).toHaveValue("");
  await expect(player.locator("#nickname")).toHaveValue("Mia");
  await host.click("#new-round");
  await expect(host.locator("#btn-create")).toBeEnabled();
});
