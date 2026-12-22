// scripts/vermoegen.test.mjs
//
// ledger-xk67j: der Report „Vermögen“ (Tab der Seite Reports). Der eine Happy Path im Browser und die Pfeiltasten in den
// Balken. Texte, Veränderungen, Skala und Zeitraum prüft .NET (`WealthClientTests.fs`, `LedgerWealthTests.fs`), das Layout
// der Sweep (Zustand `reports-vermoegen`). Die API ist gemockt (`wealth-fixture.mjs`, Zahlen der Skizze).
//
// Ausführen: npm run test:scripts -- scripts/vermoegen.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer } from "./screenshot-route.mjs";
import { DIREKT, mockDepot } from "./depot-fixture.mjs";
import { mockReport } from "./report-fixture.mjs";
import { mockWealth } from "./wealth-fixture.mjs";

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

/// Eine Seite bei 1440 px mit gemockter API; `asked` zählt die Anfragen an `getWealth`.
async function openPage(hash) {
  const context = await browser.newContext({ viewport: { width: 1440, height: 1000 } });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  await page.route("**/api/**", (r) => r.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht gemockt"}' }));
  await mockDepot(page);
  await mockReport(page);
  await mockWealth(page);
  const asked = [];
  page.on("request", (req) => {
    if (req.url().includes("/api/LedgerApi/getWealth")) asked.push(req.url());
  });
  await page.goto(`http://127.0.0.1:${port}/#${hash}`, { waitUntil: "load" });
  return { context, page, asked };
}

test("[flow:vermoegen] Tab Vermögen öffnen, einen früheren Monat und wieder heute wählen, neu laden, ein Konto öffnen und zurück", async () => {
  const { context, page, asked } = await openPage("/reports");
  try {
    await page.getByTestId("report-table").waitFor();
    await page.getByRole("tab", { name: "Vermögen" }).click();
    await page.waitForURL(/#\/reports\/vermoegen$/);
    const total = page.getByTestId("wealth-total");
    await total.getByText("71.457,30 €").waitFor();
    assert.equal(await page.locator('nav[aria-label="Orte"]').filter({ visible: true }).getByRole("button", { name: "Reports" }).getAttribute("aria-current"), "page");

    // Ein früherer Monat: Summe und Konten folgen ohne neue Anfrage.
    const before = asked.length;
    await page.getByTestId("wealth-month").nth(4).click();
    await total.getByText("49.280,18 €").waitFor();
    await page.getByTestId("wealth-group-outside").getByText("noch kein Bestand").waitFor();
    await page.getByRole("button", { name: "Heute zeigen" }).click();
    await total.getByText("71.457,30 €").waitFor();
    assert.equal(asked.length, before, "ohne neue Anfrage");

    await page.reload({ waitUntil: "load" });
    await total.getByText("71.457,30 €").waitFor();
    assert.equal(await page.getByRole("tab", { name: "Vermögen" }).getAttribute("aria-selected"), "true", "der Tab bleibt");

    await page.getByTestId("wealth-account").filter({ hasText: "Direkt-Depot" }).click();
    await page.waitForURL(/#\/ledger$/);
    await page.waitForFunction((id) => localStorage.getItem("ledger.selectedAccountFilter") === `account:${id}`, DIREKT);
    await page.goBack();
    await page.waitForURL(/#\/reports\/vermoegen$/);
    await page.getByTestId("wealth-card").waitFor();
  } finally {
    await context.close();
  }
});

test("[tastatur] In den Balken tragen ← und → den Fokus, Enter wählt, nur der gewählte Balken liegt in der Tab-Folge", async () => {
  const { context, page } = await openPage("/reports/vermoegen");
  try {
    const bars = page.getByTestId("wealth-month");
    await bars.first().waitFor();
    const last = (await bars.count()) - 1;
    const focused = () => page.evaluate(() => [...document.querySelectorAll('[data-testid="wealth-month"]')].indexOf(document.activeElement));
    const inTabOrder = () => bars.evaluateAll((els) => els.flatMap((el, i) => (el.tabIndex === 0 ? [i] : [])));
    assert.deepEqual(await inTabOrder(), [last]);

    // Shift+Tab vom ersten Konto landet auf dem gewählten Balken.
    await page.getByTestId("wealth-account").first().focus();
    await page.keyboard.press("Shift+Tab");
    assert.equal(await focused(), last);
    await page.keyboard.press("ArrowRight");
    assert.equal(await focused(), last, "am Rand bleibt der Fokus");
    await page.keyboard.press("ArrowLeft");
    await page.keyboard.press("ArrowLeft");
    assert.equal(await focused(), last - 2);
    assert.equal(await bars.nth(last).getAttribute("aria-current"), "true", "Pfeile wählen nicht");
    await page.keyboard.press("Enter");
    await page.waitForFunction((i) => document.querySelectorAll('[data-testid="wealth-month"]')[i].getAttribute("aria-current") === "true", last - 2);
    assert.deepEqual(await inTabOrder(), [last - 2]);

    // „Heute zeigen“ verschwindet beim Druck, der Fokus steht dann auf dem letzten Balken.
    await page.getByTestId("wealth-today").focus();
    await page.keyboard.press("Enter");
    await page.waitForFunction((i) => document.querySelectorAll('[data-testid="wealth-month"]')[i].getAttribute("aria-current") === "true", last);
    assert.equal(await focused(), last);
  } finally {
    await context.close();
  }
});
