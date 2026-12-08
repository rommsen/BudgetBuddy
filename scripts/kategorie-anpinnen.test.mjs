// scripts/kategorie-anpinnen.test.mjs
//
// budgeting-w9yt4: angepinnte Kategorien. Hier bleibt die Tastatur im Sheet „Angepinnt“ am PC: Fokus in der Suche,
// ↓ markiert, Enter pinnt an und speichert, Esc schließt, danach steht die Kategorie auf der Übersicht. Den Happy Path
// am Handy über den Pin-Knopf im Kategorie-Detail gibt es seit infrastructure-b2d9t nicht mehr als eigenen
// Browser-Test (Anpinnen ist kein täglicher Ablauf). Welche Zeilen in welcher Folge erscheinen, die Rechnung von
// Anteil, ausgegeben und von, Ordnen, Suche, Markierung und der Rücksprung bei einem Speicherfehler prüfen die
// .NET-Tests (`OverviewPinsTests.fs`, `PinnedCategoriesTests.fs`); das Layout der Sweep (Zustand `uebersicht` mit der
// Leer-Karte, `uebersicht-meldung` am PC mit dem offenen Dialog „Angepinnt“).
//
// Ausführen: npm run test:scripts -- scripts/kategorie-anpinnen.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer } from "./screenshot-route.mjs";
import { stateNamed } from "./layout-states.mjs";

let frontend;
let port;
let browser;

before(async () => {
  port = await getFreePort();
  frontend = await startFrontend(port);
  browser = await chromium.launch();
});
after(async () => {
  if (browser) await browser.close();
  await stopServer(frontend, port);
});

const json = (route, body) => route.fulfill({ contentType: "application/json", body: JSON.stringify(body) });

test("[tastatur] Am PC steht der Fokus in der Suche des Sheets, Pfeile markieren, Enter schaltet um, Esc schließt", async () => {
  const context = await browser.newContext({ viewport: { width: 1280, height: 900 } });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  try {
    await page.route("**/api/**", (r) => r.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht gemockt"}' }));
    await stateNamed("uebersicht").mock(page);
    let pins = [];
    await page.route("**/api/BudgetApi/getPinnedCategories", (r) => json(r, { Ok: pins }));
    await page.route("**/api/BudgetApi/setPinnedCategories", (r) => {
      [pins] = JSON.parse(r.request().postData() ?? "[[]]");
      return json(r, { Ok: null });
    });

    await page.goto(`http://127.0.0.1:${port}/#/`, { waitUntil: "load" });
    await page.locator('[data-testid="overview-pins-empty"]').click();
    const dialog = page.locator('[data-layer="dialog"]');
    const rows = dialog.locator('[data-testid="pin-sheet-row"]');
    await rows.first().waitFor();
    const search = dialog.getByRole("combobox", { name: "Kategorie suchen" });
    await page.waitForFunction(() => document.activeElement?.getAttribute("aria-label") === "Kategorie suchen");

    await search.press("ArrowDown");
    await rows.nth(1).and(page.locator('[data-marked="true"]')).waitFor();
    assert.equal(await search.getAttribute("aria-activedescendant"), await rows.nth(1).getAttribute("id"), "die Suche zeigt auf die Markierung");
    const save = page.waitForRequest("**/api/BudgetApi/setPinnedCategories");
    await search.press("Enter");
    await rows.nth(1).and(page.locator('[aria-checked="true"]')).waitFor();
    const [sent] = JSON.parse((await save).postData() ?? "[[]]");
    assert.equal(sent.length, 1, "die markierte Zeile ist angepinnt und gespeichert");
    assert.equal(await search.evaluate((el) => el === document.activeElement), true, "der Fokus bleibt in der Suche");

    await page.keyboard.press("Escape");
    await dialog.waitFor({ state: "detached" });
    await page.locator('[data-testid="overview-pinned"]').first().waitFor();
  } finally {
    await context.close();
  }
});
