// scripts/ausgabenentwicklung.test.mjs
//
// budgeting-s0shb: der Report „Ausgabenentwicklung“ (Tab der Seite Reports). Der eine Happy Path im Browser und der Fokus
// nach Esc im Sheet und im Menü (das Panel am PC prüft der Tasten-Sweep, `key-invariants.mjs`). Texte, Abschnitte, Zeitraum und Filter prüft .NET (`TrendClientTests.fs`,
// `SpendingTrendReportTests.fs`). Die API ist gemockt (`trend-fixture.mjs`, Zahlen der Skizze).
//
// Ausführen: npm run test:scripts -- scripts/ausgabenentwicklung.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer } from "./screenshot-route.mjs";
import { mockDepot } from "./depot-fixture.mjs";
import { mockReport } from "./report-fixture.mjs";
import { mockTrend } from "./trend-fixture.mjs";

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

async function openPage(hash, width = 1440) {
  const context = await browser.newContext({ viewport: { width, height: 1000 }, hasTouch: width < 768, isMobile: width < 768 });
  // Mitte Dezember 2026: so stehen die Zeiträume der Skizze da, gleich an welchem Tag der Test läuft.
  await context.clock.setFixedTime(new Date("2026-12-15T12:00:00+01:00"));
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  await page.route("**/api/**", (r) => r.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht gemockt"}' }));
  await mockDepot(page);
  await mockReport(page);
  await mockTrend(page);
  await page.goto(`http://127.0.0.1:${port}/#${hash}`, { waitUntil: "load" });
  return { context, page };
}

const row = (page, name) => page.getByTestId("change-row").filter({ hasText: name });

test("[flow:ausgabenentwicklung] Tab Ausgabenentwicklung öffnen, neu laden, eine Kategorie wählen, ihre Buchungen im Kassenbuch zeigen und zurück", async () => {
  const { context, page } = await openPage("/reports");
  try {
    await page.getByTestId("report-table").waitFor();
    await page.getByRole("tab", { name: "Ausgabenentwicklung", exact: true }).click();
    await page.waitForURL(/#\/reports\/ausgabenentwicklung$/);
    await page.getByTestId("change-total").getByText("+2.498,24 €").waitFor();
    await page.reload({ waitUntil: "load" });
    await page.getByTestId("change-total").waitFor();
    assert.equal(await page.getByRole("tab", { name: "Ausgabenentwicklung", exact: true }).getAttribute("aria-selected"), "true", "der Tab bleibt");

    await row(page, "Haushaltsgeräte").click();
    const panel = page.getByTestId("change-panel");
    await panel.getByTestId("change-single").getByText("Elektro Beispiel").waitFor();
    await panel.getByTestId("change-ledger-before").click();
    await page.waitForURL(/#\/ledger$/);
    await page.goBack();
    await page.waitForURL(/#\/reports\/ausgabenentwicklung$/);
    await page.getByTestId("change-total").waitFor();
  } finally {
    await context.close();
  }
});

for (const [width, where] of [
  [1100, "am PC"],
  [412, "am Handy"],
]) {
  test(`[fokus] Esc schließt das Sheet der Einzelheiten und das Zeitraum-Menü und gibt den Fokus an den Auslöser zurück (${where}, ${width} px)`, async () => {
    const { context, page } = await openPage("/reports/ausgabenentwicklung", width);
    try {
      const target = row(page, "Urlaub");
      await target.click();
      const detail = page.locator(".bottom-sheet.active");
      await detail.getByTestId("change-months").waitFor();
      // Der Fokus steht in der Hülle, nicht mehr auf der Zeile.
      await detail.getByTestId("change-ledger-now").focus();
      await page.keyboard.press("Escape");
      await detail.waitFor({ state: "detached" });
      assert.ok(await target.evaluate((el) => el === document.activeElement), "Fokus auf der Zeile");

      const period = page.getByTestId("report-period");
      await period.click();
      await page.getByTestId("report-period-from").locator("visible=true").focus();
      await page.keyboard.press("Escape");
      await page.waitForFunction(() => document.querySelector('[data-testid="report-period"]').getAttribute("aria-expanded") === "false");
      assert.ok(await period.evaluate((el) => el === document.activeElement), "Fokus auf dem Menüknopf");
    } finally {
      await context.close();
    }
  });
}

test("[fokus] „weitere zeigen“ gibt den Fokus an die erste neue Zeile, weil der Knopf verschwindet", async () => {
  const { context, page } = await openPage("/reports/ausgabenentwicklung");
  try {
    const more = page.getByTestId("change-more-more");
    await more.focus();
    await page.keyboard.press("Enter");
    await more.waitFor({ state: "detached" });
    await page.waitForFunction(() => document.activeElement === document.querySelectorAll('[data-testid="change-more"] [data-testid="change-row"]')[10]);
  } finally {
    await context.close();
  }
});
