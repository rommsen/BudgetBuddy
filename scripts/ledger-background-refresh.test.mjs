// scripts/ledger-background-refresh.test.mjs
//
// Gerenderter Beleg für ledger-ct3cx (Kassenbuch behält seinen Stand): endet ein Abruf, lädt die Liste im Hintergrund
// nach. Vorher baute sie neu auf (Skeleton, Sprung nach oben). Bis ynab-sync-km6rx löste der Spiegel-Lauf das Nachladen
// aus, seitdem der fertige Abruf (derselbe Weg `RefreshEntries`). Der Browser belegt nur, was .NET nicht kann: die
// gescrollte Zeile bleibt an ihrer Stelle im Viewport, und kein Skeleton erscheint. Auswahl und geänderter Betrag sind
// über die Expecto-Tests in `src/Tests/LedgerBackgroundRefreshTests.fs` belegt. Ein echter, per Vite gestarteter Fable-Client gegen
// gemockte Ledger-Antworten (erfundene Werte).
//
// Ausführen: node --test scripts/ledger-background-refresh.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer, waitForPageLoaded } from "./screenshot-route.mjs";
import { buildAccountsFixture, buildBalancesFixture, buildEntryFixture } from "./ledger-status-column.mjs";
import { buildSettingsFixture } from "./ledger-filter-bar.mjs";
import { syncSession } from "./layout-states.mjs";
import { mockExpectedIncomes } from "./expected-income-fixture.mjs";

const TOTAL = 150;
const payeeOf = (n) => `Scrollzeile ${String(n).padStart(3, "0")}`;
const CHANGED = "Scrollzeile 121 geändert";

let frontend;
let frontendPort;
let browser;

/// Öffnet das Kassenbuch. Ein Abruf antwortet erst, wenn `releaseFetch` ihn freigibt; danach meldet der Server
/// Zeile 121 geändert.
async function openLedger(viewport, hasTouch) {
  const context = await browser.newContext({ viewport, hasTouch });
  const page = await context.newPage();
  page.setDefaultTimeout(30000);
  const accounts = buildAccountsFixture(2);
  const balances = buildBalancesFixture(accounts.Accounts);
  let fetched = false;
  let releaseFetch;
  const fetchHeld = new Promise((resolve) => (releaseFetch = resolve));
  const rows = () =>
    Array.from({ length: TOTAL }, (_, i) =>
      buildEntryFixture(accounts.DefaultAccountId, i + 1, {
        Payee: fetched && i + 1 === 121 ? CHANGED : payeeOf(i + 1),
        Date: "2026-03-10T00:00:00.0000000",
        Amount: { Amount: fetched && i + 1 === 121 ? -99 : -10, Currency: "EUR" },
      })
    );

  await page.route("**/api/**", (route) =>
    route.fulfill({ status: 500, contentType: "application/json", body: '{"error":"not mocked in this test"}' })
  );
  await page.route("**/api/SettingsApi/getSettings", (route) =>
    route.fulfill({ contentType: "application/json", body: JSON.stringify(buildSettingsFixture()) })
  );
  await mockExpectedIncomes(page);
  await page.route("**/api/LedgerApi/getLedgerAccounts", (route) =>
    route.fulfill({ contentType: "application/json", body: JSON.stringify(accounts) })
  );
  await page.route("**/api/LedgerApi/getLedgerAccountBalances", (route) =>
    route.fulfill({ contentType: "application/json", body: JSON.stringify(balances) })
  );
  // Der Bankvergleich lädt mit den Kontoständen (ledger-j7ke3): ohne Bankstand keine Anzeige.
  await page.route("**/api/LedgerApi/getBankComparison", (route) =>
    route.fulfill({ contentType: "application/json", body: "[]" })
  );
  // ledger-rd7gb: Monatssummen und Abrufläufe der Übersicht im Panel.
  await page.route("**/api/LedgerApi/getLedgerMonthFlow", (route) =>
    route.fulfill({ contentType: "application/json", body: JSON.stringify({ Ok: { Inflow: { Amount: 0, Currency: "EUR" }, Outflow: { Amount: 0, Currency: "EUR" } } }) })
  );
  await page.route("**/api/SyncApi/getSyncHistory", (route) =>
    route.fulfill({ contentType: "application/json", body: "[]" })
  );
  await page.route("**/api/LedgerApi/getLedgerEntriesPage", (route) => {
    const query = JSON.parse(route.request().postData())[0];
    const offset = Math.max(0, query.Page * query.PageSize - query.LocallyRemoved);
    route.fulfill({
      contentType: "application/json",
      body: JSON.stringify({
        Entries: rows().slice(offset, offset + query.PageSize),
        TotalCount: TOTAL,
        TotalAmount: { Amount: -10 * TOTAL, Currency: "EUR" },
        DeletedCount: 0,
        NeedsReviewCount: 0,
        QuestionCounts: [], WithoutCategoryCount: 0,
      }),
    });
  });
  // Der Abruf ohne TAN: `startSync` antwortet mit der fertigen Sitzung, sobald der Test sie freigibt.
  await page.route("**/api/SyncApi/getCurrentSession", (route) =>
    route.fulfill({ contentType: "application/json", body: "null" })
  );
  await page.route("**/api/SyncApi/startSync", async (route) => {
    await fetchHeld;
    fetched = true;
    await route.fulfill({
      contentType: "application/json",
      body: JSON.stringify({ Ok: { Fetched: syncSession("Completed", { NewEntries: 1, ByRule: 1 }) } }),
    });
  });

  await page.goto(`http://127.0.0.1:${frontendPort}/#/ledger`, { waitUntil: "load" });
  await waitForPageLoaded(page, "/ledger");
  await rowText(page, 1).waitFor();
  return { page, context, releaseFetch };
}

const rowText = (page, n) => page.getByText(payeeOf(n), { exact: true }).filter({ visible: true }).first();

/// Wartet, bis die Position eines Elements 300 ms lang stehen bleibt (Scrollen kann animiert sein).
async function settledTop(locator) {
  let last = null;
  let since = Date.now();
  for (;;) {
    const box = await locator.boundingBox();
    const top = box ? Math.round(box.y) : null;
    if (top !== last) {
      last = top;
      since = Date.now();
    } else if (Date.now() - since >= 300) {
      return top;
    }
    await new Promise((resolve) => setTimeout(resolve, 30));
  }
}

async function scrollToRow120(page) {
  // Bis ans Ende der ersten Seite scrollen, damit der Beobachter die zweite Seite nachlädt.
  await rowText(page, 100).scrollIntoViewIfNeeded();
  await rowText(page, 130).waitFor();
  const row = rowText(page, 120);
  await row.evaluate((el) => el.scrollIntoView({ block: "center" }));
  return row;
}

async function expectStandHeld(page, releaseFetch) {
  const row = await scrollToRow120(page);
  // „Abrufen“ im Kopf: das Sheet (Handy) oder der Dialog (PC) steht, der Abruf wartet noch.
  await page.getByRole("button", { name: "Abrufen" }).locator("visible=true").first().click();
  await page.locator('[data-layer="dialog"]').or(page.locator(".bottom-sheet.active").first()).first().waitFor();
  const topBefore = await settledTop(row);
  const node = await row.elementHandle();
  // Merkt sich, ob nach dem Lauf irgendwo ein Lade-Skeleton erscheint.
  await page.evaluate(() => {
    window.__skeletonSeen = false;
    new MutationObserver(() => {
      if (document.querySelector('[aria-busy="true"], .animate-pulse')) window.__skeletonSeen = true;
    }).observe(document.body, { childList: true, subtree: true });
  });
  releaseFetch();
  await page.getByText(CHANGED, { exact: true }).first().waitFor({ state: "attached" });
  assert.equal(await node.evaluate((el) => el.isConnected), true, "die Zeile wurde nicht neu aufgebaut");
  assert.equal(await page.evaluate(() => window.__skeletonSeen), false, "kein Skeleton erschienen");
  const topAfter = await settledTop(row);
  assert.ok(Math.abs(topAfter - topBefore) <= 1, `Zeile 120 steht an derselben Stelle (${topBefore} → ${topAfter})`);
}

before(async () => {
  frontendPort = await getFreePort();
  frontend = await startFrontend(frontendPort, undefined);
  browser = await chromium.launch();
});

after(async () => {
  if (browser) await browser.close();
  await stopServer(frontend, frontendPort);
});

test("[scroll] Handy 412x915: nach dem Abruf bleibt die gescrollte Zeile an ihrer Stelle, ohne Skeleton", async () => {
  const { page, context, releaseFetch } = await openLedger({ width: 412, height: 915 }, true);
  try {
    await expectStandHeld(page, releaseFetch);
  } finally {
    await context.close();
  }
});

test("[scroll] PC 1440x900: nach dem Abruf bleibt die gescrollte Zeile an ihrer Stelle, ohne Skeleton", async () => {
  const { page, context, releaseFetch } = await openLedger({ width: 1440, height: 900 }, false);
  try {
    await expectStandHeld(page, releaseFetch);
  } finally {
    await context.close();
  }
});
