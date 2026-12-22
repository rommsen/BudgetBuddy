// scripts/ledger-outside-budget.test.mjs
//
// ledger-hhgab: eine Buchung auf einem Konto außerhalb des Budgets hat keine Kategorie. Texte, Farben und Sperren prüfen
// die .NET-Tests (`src/Tests/LedgerOutsideBudgetTests.fs`); hier bleibt, was nur das echte DOM sagt: das Feld „Kategorie“
// im Detail nimmt weder Klick noch Tab-Fokus an, und es öffnet sich kein Picker.
//
// Ausführen: npm run test:scripts -- scripts/ledger-outside-budget.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer } from "./screenshot-route.mjs";
import { DIREKT, GELDMARKT, mockDepot, mockDepotEntries, rememberAccount } from "./depot-fixture.mjs";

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

/// Öffnet am PC die Bewertung im Konto und gibt das Feld „Kategorie“ des Details zurück.
async function openValuation(context, accountId) {
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  await page.route("**/api/**", (r) => r.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht gemockt"}' }));
  await mockDepot(page);
  await mockDepotEntries(page);
  await rememberAccount(page, accountId);
  await page.goto(`http://127.0.0.1:${port}/#/ledger`, { waitUntil: "load" });
  await page.getByText("Bewertung Beispiel").filter({ visible: true }).first().click();
  const field = page.getByTestId("detail-category").filter({ visible: true });
  await field.waitFor();
  return { page, field };
}

test("[tastatur] Im Detail ist die Kategorie außerhalb des Budgets nur Text: kein Klick, kein Tab-Stopp, kein Picker", async () => {
  const context = await browser.newContext({ viewport: { width: 1440, height: 900 } });
  try {
    const pickerOpen = (page) => page.getByPlaceholder(/^Kategorie .*suchen…$/).filter({ visible: true }).count();
    const inField = (page) => page.evaluate(() => !!document.activeElement?.closest('[data-testid="detail-category"]'));
    // Tab von dem Knopf davor: landet der Fokus im Feld „Kategorie“?
    const tabFromReview = async (page) => {
      await page.getByTestId("detail-reviewed").getByRole("button").filter({ visible: true }).focus();
      await page.keyboard.press("Tab");
      return inField(page);
    };

    const outside = await openValuation(context, DIREKT);
    await outside.field.getByText("außerhalb des Budgets", { exact: true }).click();
    assert.equal(await pickerOpen(outside.page), 0, "kein Picker nach dem Klick");
    assert.equal(await outside.field.locator("button, a, [tabindex]").count(), 0, "kein Knopf im Feld");
    assert.equal(await tabFromReview(outside.page), false, "Tab überspringt das Feld");

    // Gegenstück: im Budget nimmt dasselbe Feld Fokus und Klick an und öffnet den Picker.
    const inside = await openValuation(context, GELDMARKT);
    assert.equal(await tabFromReview(inside.page), true, "im Budget hält Tab im Feld");
    await inside.field.getByText("ohne Kategorie", { exact: true }).click();
    await inside.page.locator('[data-testid="detail-category-arrow"][aria-expanded="true"]').waitFor();
    assert.ok((await pickerOpen(inside.page)) > 0, "im Budget öffnet der Klick den Picker");
  } finally {
    await context.close();
  }
});
