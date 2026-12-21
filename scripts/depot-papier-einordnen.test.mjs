// scripts/depot-papier-einordnen.test.mjs
//
// ledger-qj7tk: der Happy Path von „Papier einordnen“ im Tab „Positionen“. Texte, Zahlen, Hinweise und Zustände
// (Detail, Dialog, Ablehnung, Neuladen) prüfen die .NET-Tests (`src/Tests/LedgerDepotViewClientTests.fs`), das Aussehen
// der Vergleich mit der Skizze (`npm run skizze:vergleich -- ledger-qj7tk`). Fixtures in `scripts/depot-fixture.mjs`.
//
// Ausführen: npm run test:scripts -- scripts/depot-papier-einordnen.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer } from "./screenshot-route.mjs";
import { clickPosition, DIREKT, mockDepot, openPositions, rememberAccount } from "./depot-fixture.mjs";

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

test("[flow:papier-einordnen] Eine neue Position wird ein eigenes Konto im Budget", async () => {
  const context = await browser.newContext({ viewport: { width: 1280, height: 900 } });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  try {
    await page.route("**/api/**", (r) => r.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht gemockt"}' }));
    const state = await mockDepot(page);
    await rememberAccount(page, DIREKT);
    await page.goto(`http://127.0.0.1:${port}/#/ledger`, { waitUntil: "load" });
    await openPositions(page);

    await clickPosition(page, "Beispiel Geldmarkt Fonds");
    const dialog = page.getByTestId("depot-move-dialog");
    await dialog.waitFor();
    const classify = page.waitForRequest("**/api/LedgerApi/classifySecurity");
    await dialog.getByTestId("depot-assign-budget").click();
    const [input] = JSON.parse((await classify).postData() ?? "[{}]");
    assert.deepEqual(input.Choice, { ClassifyIntoNewAccount: "Beispiel Geldmarkt Fonds" }, "der Name des Papiers ist der Name des Kontos");
    await dialog.waitFor({ state: "detached" });
    assert.equal(state.newAccount, true);

    // Das neue Konto steht unter „Budget“, also vor dem Kopf der Gruppe „Vermögen“.
    const sidebar = page.locator("aside").filter({ has: page.getByTestId("sidebar-account-group") }).first();
    await sidebar.getByTestId("sidebar-account").filter({ hasText: "Beispiel Geldmarkt Fonds" }).waitFor();
    const order = await sidebar.evaluate((el) =>
      [...el.querySelectorAll('[data-testid="sidebar-account"], [data-testid="sidebar-account-group"]')].map((n) =>
        n.dataset.testid === "sidebar-account-group" ? "|Vermögen|" : n.querySelector("[title]")?.getAttribute("title") ?? n.textContent
      )
    );
    assert.ok(order.indexOf("Beispiel Geldmarkt Fonds") < order.indexOf("|Vermögen|"), `unter Budget: ${order.join(", ")}`);
    // Die Marke „neu“ ist weg.
    await page.getByTestId("depot-position-new").first().waitFor({ state: "detached" });
  } finally {
    await context.close();
  }
});

// Bug aus dem Review von ledger-qj7tk: Dialog (`hidden lg:block`) und Sheet (`lg:hidden`) standen beide im DOM, mit zwei
// Feldern `depot-new-account-name`. Das Label zeigte am Handy auf das versteckte Feld im Dialog, ein Tipp darauf
// fokussierte nichts Sichtbares; der unsichtbare Dialog zählte als offen (Escape, Rücksprung-Fokus).
test("[fokus] Am Handy fokussiert ein Tipp auf „Name des Kontos“ das einzige, sichtbare Feld", async () => {
  const context = await browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  try {
    await page.route("**/api/**", (r) => r.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht gemockt"}' }));
    await mockDepot(page);
    await rememberAccount(page, DIREKT);
    await page.goto(`http://127.0.0.1:${port}/#/ledger`, { waitUntil: "load" });
    await openPositions(page);

    await clickPosition(page, "Beispiel Geldmarkt Fonds");
    const sheet = page.getByTestId("depot-move-sheet");
    await sheet.waitFor();
    assert.equal(await page.locator("#depot-new-account-name").count(), 1, "genau ein Feld mit der Id");
    assert.equal(await page.getByTestId("depot-move-dialog").count(), 0, "kein Dialog neben dem Sheet");
    await sheet.getByText("Name des Kontos", { exact: true }).tap();
    const focused = await page.evaluate(() => {
      const el = document.activeElement;
      return { id: el?.id ?? "", visible: !!el && el.getClientRects().length > 0 && getComputedStyle(el).visibility !== "hidden" };
    });
    assert.deepEqual(focused, { id: "depot-new-account-name", visible: true }, "das sichtbare Feld hat den Fokus");
  } finally {
    await context.close();
  }
});
