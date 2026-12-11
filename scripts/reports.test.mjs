// scripts/reports.test.mjs
//
// budgeting-jjy6p: die Seite Reports mit dem Report „Einnahmen und Ausgaben“. Der eine Happy Path im Browser (PC):
// über die Navigation hin, Zeitraum verschieben und wählen, eine Kategorie abwählen, eine Gruppe auf- und zuklappen.
// Zeitraum-Rechnung, Sätze, Filter-Summen, Klappen je Gerät und Lade-Nummer prüft .NET (`ReportsClientTests.fs`),
// das Layout der Sweep (Zustand `reports`). Die API ist gemockt (`report-fixture.mjs`, Zahlen der Skizze).
//
// Ausführen: npm run test:scripts -- scripts/reports.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer } from "./screenshot-route.mjs";
import { stateNamed } from "./layout-states.mjs";
import { mockReport, reportCategoryId } from "./report-fixture.mjs";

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

test("[flow:report] Reports öffnen, Zeitraum verschieben und wählen, eine Kategorie abwählen, eine Gruppe klappen", async () => {
  const context = await browser.newContext({ viewport: { width: 1440, height: 1000 } });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  try {
    await page.route("**/api/**", (r) => r.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht gemockt"}' }));
    await stateNamed("uebersicht").mock(page);
    await mockReport(page);
    const asked = [];
    page.on("request", (req) => {
      if (req.url().includes("/api/BudgetApi/getIncomeExpenseReport")) asked.push(JSON.parse(req.postData() ?? "[]")[0]);
    });
    await page.goto(`http://127.0.0.1:${port}/#/`, { waitUntil: "load" });
    await page.locator('[data-testid="overview-month"]').waitFor();

    await page.locator('nav[aria-label="Orte"]').filter({ visible: true }).getByRole("button", { name: "Reports" }).click();
    await page.waitForURL(/#\/reports$/);
    const table = page.locator('[data-testid="report-table"]');
    await table.waitFor();
    const period = page.locator('[data-testid="report-period"]');
    assert.match(await period.innerText(), /^Letzte 6 Monate/);
    const later = page.locator('[data-testid="report-later"]');
    assert.equal(await later.getAttribute("aria-disabled"), "true", "› gesperrt mit dem laufenden Monat");

    // ‹ verschiebt um sechs Monate nach vorn: der Zeitraum ist frei, die Tabelle zeigt andere Monate, › geht wieder.
    const firstMonth = () => document.querySelector('[data-testid="report-table"] thead th:nth-child(2)')?.innerText;
    const monthBefore = await page.evaluate(firstMonth);
    await page.getByRole("button", { name: "Früherer Zeitraum" }).click();
    await page.waitForFunction(() => document.querySelector('[data-testid="report-period"]')?.innerText.startsWith("Frei"));
    await page.waitForFunction(
      (before) => {
        const now = document.querySelector('[data-testid="report-table"] thead th:nth-child(2)')?.innerText;
        return now !== undefined && now !== before;
      },
      monthBefore
    );
    assert.equal(await later.getAttribute("aria-disabled"), null, "› geht wieder");

    // Im Menü „Letzte 12 Monate“: das Menü schließt, die Tabelle hat zwölf Monatsspalten.
    await period.click();
    await page.locator('[data-testid="report-period-menu"]').getByRole("radio", { name: /Letzte 12 Monate/ }).click();
    await page.locator('[data-testid="report-period-menu"]').waitFor({ state: "detached" });
    await page.waitForFunction(() => document.querySelectorAll('[data-testid="report-table"] thead th').length === 15);
    assert.equal(asked.length, 3, "drei Zeiträume gelesen");

    // „Urlaub“ abwählen: die Zeile fehlt, der Knopf zählt.
    await page.locator('[data-testid="report-categories"]').click();
    await page.locator('[data-testid="report-filter-category"]', { hasText: "Urlaub" }).click();
    await page.keyboard.press("Escape");
    await page.locator('[data-testid="report-category-filter"]').waitFor({ state: "detached" });
    assert.equal((await page.locator('[data-testid="report-categories"]').innerText()).trim(), "9 Kategorien");
    assert.equal(await table.locator('[data-testid="report-row"]', { hasText: "Urlaub" }).count(), 0);

    // Die Gruppe „Wohnen“ auf und wieder zu (die Gruppen beginnen zu, budgeting-ys1w7).
    const wohnen = table.locator('[data-testid="report-row"][data-row-kind="group"]', { hasText: "Wohnen" }).getByRole("button");
    await wohnen.click();
    await table.locator('[data-testid="report-row"]', { hasText: "Miete" }).waitFor();
    await wohnen.click();
    await table.locator('[data-testid="report-row"]', { hasText: "Miete" }).waitFor({ state: "detached" });
  } finally {
    await context.close();
  }
});

// budgeting-rp097: Buchungen zu einem Betrag am PC, nur der Weg: Klick, Panel, Kassenbuch, zurück. Was Panel und Sheet
// zeigen (Kopf, Betrag, Satz zum Ø, Auswahl, Balken, Payee-Filter, Filter fürs Kassenbuch, Lade-Nummer) prüft .NET
// (`ReportsDrillClientTests.fs`), das Layout der Sweep (Zustand `reports-buchungen`), Esc und Fokus der Tasten-Sweep (T10).
test("[flow:report-buchungen] Einen Betrag anklicken, die Buchungen im Panel sehen, ins gefilterte Kassenbuch und zurück", async () => {
  const context = await browser.newContext({ viewport: { width: 1440, height: 1000 } });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  try {
    await page.route("**/api/**", (r) => r.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht gemockt"}' }));
    await stateNamed("uebersicht").mock(page);
    await mockReport(page);
    await page.goto(`http://127.0.0.1:${port}/#/reports`, { waitUntil: "load" });
    const table = page.locator('[data-testid="report-table"]');
    await table.waitFor();

    // Die Gruppen beginnen zu (budgeting-ys1w7): „Alltag“ aufklappen. Ein Klick auf den Betrag von „Essen auswärts“ im
    // letzten vollen Monat öffnet das Panel mit seinen Buchungen.
    await table.locator('[data-testid="report-row"][data-row-kind="group"]', { hasText: "Alltag" }).getByRole("button").click();
    const november = table.locator('[data-testid="report-row"]', { hasText: "Essen auswärts" }).locator('[data-testid="report-cell"]').nth(4);
    await november.click();
    const panel = page.locator('[data-testid="report-drill-panel"]');
    await panel.locator('[data-testid="report-drill-entry"]').first().waitFor();

    // „Im Kassenbuch zeigen“ öffnet das Kassenbuch und fragt es mit der Kategorie des Betrags, Zurück führt auf die
    // Reports. Welche Filter genau gesetzt sind, prüft .NET (`ledgerFilters`).
    const filtered = page.waitForRequest(
      (req) => req.url().includes("/api/LedgerApi/getLedgerEntriesPage") && (JSON.parse(req.postData() ?? "[]")[0]?.CategoryIds ?? []).length === 1
    );
    await panel.locator('[data-testid="report-drill-ledger"]').click();
    await page.waitForURL(/#\/ledger$/);
    const [query] = JSON.parse((await filtered).postData());
    assert.deepEqual(query.CategoryIds, [reportCategoryId(5005)], "Essen auswärts");
    await page.goBack();
    await page.waitForURL(/#\/reports$/);
    await table.waitFor();
  } finally {
    await context.close();
  }
});

// budgeting-ys1w7: der Schalter für alle Gruppen im Kopf, am Handy (412 px) per Tastatur. Welcher Text zu welchem Stand
// gehört, dass „Aufklappen“ auch „Ausgaben“ öffnet und dass eine Gruppe nach einem Zeitraumwechsel dem Schalter folgt,
// prüft .NET (`ReportsClientTests.fs`); 48 px Trefferfläche und den Kopf ohne Umbruch misst der Sweep (Zustand `reports`).
test("[flow:report-gruppen] Mit dem Schalter im Kopf alle Gruppen aufklappen und wieder zuklappen, per Tastatur", async () => {
  const context = await browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  try {
    await page.route("**/api/**", (r) => r.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht gemockt"}' }));
    await stateNamed("uebersicht").mock(page);
    await mockReport(page);
    await page.goto(`http://127.0.0.1:${port}/#/reports`, { waitUntil: "load" });
    const table = page.locator('[data-testid="report-table"]');
    await table.waitFor();
    const groups = table.locator('[data-testid="report-row"][data-row-kind="group"]');
    const groupCount = await groups.count();
    assert.ok(groupCount > 1, "mehrere Gruppen");
    const openGroups = () => groups.getByRole("button").evaluateAll((buttons) => buttons.filter((b) => b.getAttribute("aria-expanded") === "true").length);
    assert.equal(await openGroups(), 0, "beim Start ist jede Gruppe zu");

    // Der Knopf ist per Tab erreichbar und löst mit Enter aus.
    const toggle = page.locator('[data-testid="report-groups-toggle"]');
    // Den Stand sagt allein der Name (wie `pinToggle`), ohne `aria-expanded`.
    assert.equal((await toggle.innerText()).trim(), "Alle Gruppen aufklappen");
    assert.equal(await toggle.getAttribute("aria-expanded"), null, "kein aria-expanded");
    await page.locator('[data-testid="report-categories"]').focus();
    await page.keyboard.press("Tab");
    assert.equal(await page.evaluate(() => document.activeElement?.getAttribute("data-testid")), "report-groups-toggle", "Tab nach dem Kategorien-Knopf");
    await page.keyboard.press("Enter");
    await page.waitForFunction(() => document.querySelector('[data-testid="report-groups-toggle"]')?.textContent.trim() === "Alle Gruppen zuklappen");
    assert.equal(await openGroups(), groupCount, "jede Gruppe offen");

    await page.keyboard.press("Enter");
    await page.waitForFunction(() => document.querySelector('[data-testid="report-groups-toggle"]')?.textContent.trim() === "Alle Gruppen aufklappen");
    assert.equal(await openGroups(), 0, "jede Gruppe wieder zu");
    assert.equal(
      await table.locator('[data-testid="report-row"][data-row-kind="section"]', { hasText: "Ausgaben" }).getByRole("button").getAttribute("aria-expanded"),
      "true",
      "„Ausgaben“ bleibt offen"
    );
  } finally {
    await context.close();
  }
});
