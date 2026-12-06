// scripts/budget-categories.test.mjs
//
// Wächter für die Seite Kategorien (Budget, Menü "Kategorien verwalten"): was nur der Browser messen kann. Layout prüft
// der Sweep (Zustände kategorien-*), die Regeln des Formulars liegen unter .NET.
//
// Ausführen: node --test scripts/budget-categories.test.mjs
// (Teil von `npm run test:scripts`.)

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer, waitForPageLoaded } from "./screenshot-route.mjs";

let frontend;
let frontendPort;
let browser;

const guid = (n) => `00000000-0000-0000-0000-${String(n).padStart(12, "0")}`;

const categoryGroups = [
  {
    Id: guid(901),
    Name: "Alltag kyxjj",
    Active: true,
    Categories: [
      { Id: guid(1), Name: "Essen kyxjj", Active: true },
      { Id: guid(2), Name: "Kino kyxjj", Active: true },
    ],
  },
];

before(async () => {
  frontendPort = await getFreePort();
  frontend = await startFrontend(frontendPort, undefined);
  browser = await chromium.launch();
});

after(async () => {
  if (browser) await browser.close();
  await stopServer(frontend, frontendPort);
});

// budgeting-kyxjj: Das Feld Name war während des Speicherns `disabled`, der Fokus fiel auf `body`, am Handy schloss die
// Tastatur. Jetzt ist es nur lesbar (Styleguide §5), der Fokus bleibt bis zur Antwort im Feld.
test("[fokus] Handy: Enter im Feld Name lässt den Fokus im Feld, solange die Antwort aussteht", async () => {
  const context = await browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true });
  const page = await context.newPage();
  page.setDefaultTimeout(30000);
  const json = (route, body) => route.fulfill({ contentType: "application/json", body: JSON.stringify(body) });
  const held = [];
  try {
    await page.route("**/api/**", (route) =>
      route.fulfill({ status: 500, contentType: "application/json", body: '{"error":"not mocked in this test"}' })
    );
    await page.route("**/api/CategoryApi/getCategoryGroups", (route) => json(route, { Ok: categoryGroups }));
    // Die Antwort bleibt aus, bis der Test sie freigibt.
    await page.route("**/api/CategoryApi/saveCategory", (route) => {
      held.push(route);
    });
    await page.goto(`http://127.0.0.1:${frontendPort}/#/budget/categories`, { waitUntil: "load" });
    await waitForPageLoaded(page, "/budget/categories");
    await page.locator('[data-testid="categories-row"]').filter({ hasText: "Essen kyxjj" }).click();
    const name = page.locator('[data-testid="categories-form"]:visible input[aria-label="Name"]').first();
    await name.focus();
    await page.keyboard.type(" neu");
    const saving = page.waitForRequest("**/api/CategoryApi/saveCategory");
    await page.keyboard.press("Enter");
    await saving;
    // Der Mock hält den Aufruf fest, sobald er ankommt; zwei Frames später steht das Feld im Zustand "speichert".
    for (let i = 0; i < 600 && held.length === 0; i++) await page.evaluate(() => new Promise(requestAnimationFrame));
    assert.equal(held.length, 1, "der Aufruf ist unterwegs");
    await page.evaluate(() => new Promise((done) => requestAnimationFrame(() => requestAnimationFrame(done))));
    assert.ok(
      await name.evaluate((input) => document.activeElement === input),
      "der Fokus bleibt im Feld, solange gespeichert wird"
    );
    await held[0].fulfill({ contentType: "application/json", body: JSON.stringify({ Error: "Name schon in der Gruppe." }) });
    await page.locator('[data-testid="categories-form"]:visible').getByText("Name schon in der Gruppe.").first().waitFor();
    assert.ok(await name.evaluate((input) => document.activeElement === input), "nach der Ablehnung tippt man weiter");
  } finally {
    await context.close();
  }
});
