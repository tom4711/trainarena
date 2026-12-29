import { test, expect } from "@playwright/test";

/** Adds and edits a question in a quiz of its own, so the other tests keep their seeded quiz. */
test("the question form shows the fields of the chosen type", async ({ page }) => {
  await page.goto("/Editor");
  await page.fill('input[name="title"]', "Browser-Test");
  await page.click('button:has-text("Anlegen")');
  const form = page.locator("#add-question-form");
  const type = form.locator('select[name="displayKind"]');
  const options = form.locator(".js-mc-options");

  await type.selectOption("WordCloud");
  await expect(options).toBeHidden();
  await expect(form.locator(".js-wordcloud-hint")).toBeVisible();

  await type.selectOption("TrueFalse");
  await expect(options).toBeHidden();
  await expect(form.locator(".js-tf-options")).toBeVisible();

  await type.selectOption("Text");
  await expect(options).toBeVisible();
  await expect(form.locator(".js-ignore-case")).toBeVisible();
  await expect(form.locator(".js-correct-select")).toBeHidden();

  await type.selectOption("Estimate");
  await expect(options).toBeHidden();
  await expect(form.locator(".js-estimate-fields")).toBeVisible();
  await expect(form.locator('input[name="estimateTarget"]')).toBeVisible();

  await type.selectOption("MultiSelect");
  await form.locator('textarea[name="text"]').fill("Welche sind Werttypen?");
  await form.locator('input[name="option0"]').fill("int");
  await form.locator('input[name="option1"]').fill("string");
  await expect(form.locator(".js-multi-correct label:visible")).toHaveCount(2);
  await form.locator('input[name="option2"]').fill("bool");
  await expect(form.locator(".js-multi-correct label:visible")).toHaveCount(3);

  // No right answer chosen: the page comes back with the error and everything that was typed.
  await form.locator('button[type="submit"]').click();
  await expect(page.locator(".flash-error")).toContainText("Mindestens eine richtige Antwort");
  await expect(form.locator('textarea[name="text"]')).toHaveValue("Welche sind Werttypen?");
  await expect(form.locator('input[name="option2"]')).toHaveValue("bool");

  await form.locator('input[name="correctIndexes"][value="0"]').check();
  await form.locator('input[name="correctIndexes"][value="2"]').check();
  await form.locator('button[type="submit"]').click();
  await expect(page.locator(".q-card li.reveal")).toHaveText(["int", "bool"]);

  await page.click('a:has-text("Bearbeiten")');
  const edit = page.locator(".q-card.is-editing form");
  await expect(edit.locator('input[name="correctIndexes"]:checked')).toHaveCount(2);
  await edit.locator('textarea[name="text"]').fill("Welche Typen sind Werttypen?");
  await edit.locator('button[type="submit"]').click();
  await expect(page.locator(".q-card-preview")).toHaveText("Welche Typen sind Werttypen?");
});

test("deleting a quiz asks first", async ({ page }) => {
  await page.goto("/Editor");
  await page.fill('input[name="title"]', "Wird gelöscht");
  await page.click('button:has-text("Anlegen")');
  await page.goto("/Editor");
  const row = page.locator(".quiz-row", { hasText: "Wird gelöscht" });

  page.once("dialog", (dialog) => dialog.dismiss());
  await row.locator('button:has-text("Löschen")').click();
  await expect(row).toHaveCount(1);

  page.once("dialog", (dialog) => dialog.accept());
  await row.locator('button:has-text("Löschen")').click();
  await expect(row).toHaveCount(0);
});

test("Quizsammlung: Suchen und Runde vorbereiten", async ({ page }) => {
  await page.goto("/Editor");
  const search = page.locator("#quiz-search");
  await search.fill("gibt-es-nicht-458645");
  await expect(page.locator("#no-quizzes")).toBeVisible();
  await search.fill("AUSBILDUNG");
  await expect(page.locator("#no-quizzes")).toBeHidden();
  const row = page.locator(".quiz-row", { hasText: "Ausbildung Basics" });
  await row.locator(".prepare-quiz").click();
  await expect(page.locator("#summary-title")).toHaveText("Ausbildung Basics");
  await expect(page.locator("#btn-create")).toBeEnabled();
});
