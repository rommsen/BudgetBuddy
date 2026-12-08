// scripts/category-picker.test.mjs
//
// Wächter für `design-system-gffps`: der Kategorie-Picker mit Einfachauswahl und die Karte
// "Budget nach dem Wechsel", gemessen am echten, von der App gerenderten Element in der
// Galerie `/styleguide` (Sektion 26): hier nur noch der Ladefehler mit „Erneut versuchen“. Inhalt, Auswahl und
// Abschnitte prüft `CategoryPickerTests.fs`, das Sheet am Handy der Layout-Sweep (Zustand budget-picker). Fokus in der
// Suche, ↓ und Enter im Popover prüft der Tasten-Sweep (P1 bis P3, Dialog „Kategorie in der Regel“ in
// key-invariants.test.mjs), den Mausklick auf eine Option `[flow:kategorie-aendern]`, Esc bei offenem Picker
// `ledger-selection.test.mjs` (infrastructure-b2d9t).
//
// Ausführen: node --test scripts/category-picker.test.mjs
// (Teil von `npm run test:scripts`.)

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer } from "./screenshot-route.mjs";

let frontend;
let frontendPort;
let browser;

before(async () => {
  frontendPort = await getFreePort();
  frontend = await startFrontend(frontendPort, undefined);
  browser = await chromium.launch();
});

after(async () => {
  if (browser) await browser.close();
  await stopServer(frontend, frontendPort);
});

async function openGallery(contextOptions) {
  const page = await (await browser.newContext(contextOptions)).newPage();
  await page.goto(`http://127.0.0.1:${frontendPort}/#/styleguide`, { waitUntil: "load" });
  await page.locator('[data-ds-demo="category-picker-popover-trigger"]').waitFor();
  return page;
}

// ledger-dmw83: Befund vom 2026-10-24: ein Ladefehler sah aus wie "es gibt keine Kategorien" und
// es gab keinen Weg, es erneut zu versuchen. Die Zustände selbst liegen in CategoryPickerTests.fs.

test("[flow:kategorien-neu-laden] PC: Zustand fehlgeschlagen zeigt Fehlertext und Erneut versuchen, der Knopf ruft OnRetry", async () => {
  const page = await openGallery({ viewport: { width: 1440, height: 900 } });
  await page.locator('[data-ds-demo="category-picker-failed-trigger"] button').click();
  const box = page.locator('[data-ds-demo="category-picker-failed"]');
  const alert = box.locator('[role="alert"]');
  await alert.waitFor();
  assert.match(await alert.textContent(), /Kategorien konnten nicht geladen werden/);
  assert.equal(await box.locator('[role="option"]').count(), 0, "keine Zeilen");
  assert.equal(await box.getByText("Ohne Kategorie").count(), 0, "kein Ohne Kategorie");
  const count = page.locator('[data-ds-demo="category-picker-retry-count"]');
  assert.equal(await count.textContent(), "0");
  await alert.getByRole("button", { name: "Erneut versuchen" }).click();
  assert.equal(await count.textContent(), "1", "OnRetry genau einmal");
  await page.close();
});

