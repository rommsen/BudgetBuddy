// scripts/ledger-memo.test.mjs
//
// Wächter für `ledger-fa1fp` (ADR 0062): Memo bearbeiten im Kassenbuch-Detail. Hier bleibt nur der Fokus im Memo-Feld
// am Handy, solange die Antwort aussteht und nach einer Ablehnung, gemessen am echten, per Vite gestarteten Fable-Client
// gegen gemockte Ledger-Antworten (nie die echte Entwicklungsdatenbank). Was Setzen, Ändern, Leeren und Rückgängig
// senden und zeigen, prüft `src/Tests/LedgerMemoClientTests.fs`; den Happy Path am PC (`[flow:memo-setzen]`) gibt es
// seit infrastructure-b2d9t nicht mehr als eigenen Browser-Test.
//
// Ausführen: node --test scripts/ledger-memo.test.mjs
// (Teil von `npm run test:scripts`.)

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer, waitForPageLoaded } from "./screenshot-route.mjs";
import {
  CATEGORY_IDS,
  buildAccountsFixture,
  buildBalancesFixture,
  buildEntryFixture,
  mockFilterBarApi,
} from "./ledger-filter-bar.mjs";

let frontend;
let frontendPort;
let browser;

const TODAY = new Date().toISOString().slice(0, 10) + "T00:00:00.0000000";

function entries(accountId) {
  const base = (n, extra) =>
    buildEntryFixture(accountId, n, {
      Date: TODAY,
      LinkedToYnab: true,
      CategoryId: CATEGORY_IDS.lebensmittel,
      CategoryName: "Lebensmittel",
      CategoryGroupName: "Alltag",
      Memo: null,
      ...extra,
    });
  return [
    base(1, { Payee: "Rewe Memo" }),
    base(2, { Payee: "Bahn Memo", Memo: "Zugticket" }),
    base(3, { Payee: "Kiosk Memo", Removal: "RemovedInYnab", Memo: "alt" }),
  ];
}

async function open(context) {
  const target = await context.newPage();
  target.setDefaultTimeout(30000);
  const accountsFixture = buildAccountsFixture(2);
  const balancesFixture = buildBalancesFixture(accountsFixture.Accounts);
  await target.route("**/api/**", (route) =>
    route.fulfill({ status: 500, contentType: "application/json", body: '{"error":"not mocked in this test"}' })
  );
  await mockFilterBarApi(target, {
    accountsFixture,
    balancesFixture,
    resolveEntries: () => entries(accountsFixture.DefaultAccountId),
  });
  await target.route("**/api/LedgerApi/getEntryHistory", (route) =>
    route.fulfill({ contentType: "application/json", body: "[]" })
  );
  await target.route("**/api/LedgerApi/getPayeeCategorySuggestions", (route) =>
    route.fulfill({ contentType: "application/json", body: "[]" })
  );
  await target.route("**/api/SettingsApi/getLenaFlagSettings", (route) =>
    route.fulfill({ contentType: "application/json", body: JSON.stringify({ SavedColor: null, SuggestedColor: null }) })
  );
  await target.route("**/api/LedgerApi/mirrorYnabBudget", () => {});
  await target.goto(`http://127.0.0.1:${frontendPort}/#/ledger`, { waitUntil: "load" });
  await waitForPageLoaded(target, "/ledger");
  return target;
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

// design-system-bh4kx: während das Speichern lief, war das Memo-Feld `disabled`. Der Fokus fiel auf `body`, am Handy
// schloss die Tastatur, und nach einer Ablehnung musste man erst wieder ins Feld tippen. Jetzt ist das Feld
// `ReadOnly` und „Speichern“ `IsBusy`: der Fokus bleibt im Feld, während die Antwort aussteht und danach.
test("[fokus] Handy (412): Enter im Memo bei zurückgehaltener Antwort lässt den Fokus im Feld, auch nach der Ablehnung", async () => {
  const context = await browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
  const page = await open(context);
  let release;
  const held = new Promise((resolve) => (release = resolve));
  await page.route("**/api/LedgerApi/setEntryMemo", async (route) => {
    await held;
    await route.fulfill({ contentType: "application/json", body: JSON.stringify({ Error: "YNAB nicht erreichbar" }) });
  });
  await page.getByText("Rewe Memo", { exact: true }).first().tap();
  const sheet = page.locator(".bottom-sheet.active").first();
  await sheet.locator('[data-testid="detail-memo-action"]').tap();
  const field = page.locator('.bottom-sheet.active [data-testid="detail-memo-editor"] textarea');
  await field.waitFor();
  await field.tap();
  await page.keyboard.type("Lampe");
  const request = page.waitForRequest("**/api/LedgerApi/setEntryMemo");
  await page.keyboard.press("Enter");
  await request;
  await page.locator('.bottom-sheet.active [data-testid="detail-memo-editor"] [aria-busy="true"]').waitFor();
  const fieldActive = () =>
    page.evaluate(() => document.activeElement?.matches('[data-testid="detail-memo-editor"] textarea') ?? false);
  assert.ok(await fieldActive(), "der Fokus bleibt im Feld, solange die Antwort aussteht");

  release();
  await page.locator('.bottom-sheet.active [data-testid="detail-memo-problem"]').waitFor();
  assert.ok(await fieldActive(), "der Fokus bleibt im Feld nach der Ablehnung");
  await page.keyboard.type(" neu");
  assert.equal(await field.inputValue(), "Lampe neu", "man tippt ohne neuen Tipp weiter");
  await context.close();
});
