// scripts/ledger-review-state.test.mjs
//
// Gerenderter Beleg für `ledger-v9rq3`: nach dem letzten Prüfen erscheint "Alles geprüft". Dass "Zuletzt verwendet"
// im Kategorie-Filter ein Neuladen übersteht, prüfte bis infrastructure-b2d9t `[flow:zuletzt-verwendet-merken]`; Liste,
// Speicherform und "Übernehmen" erst mit Änderung prüft `src/Tests/LedgerReviewStateTests.fs`, ebenso Summenzeile,
// Klartext, den Text der Karte und die Aktion je leerem Zustand (`emptyListAction`, ledger-rb3xw, infrastructure-t5m2b).
// Echter Fable-Client gegen gemockte Ledger-Antworten mit erfundenen Werten.
//
// Ausführen: node --test scripts/ledger-review-state.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer, waitForPageLoaded } from "./screenshot-route.mjs";
import {
  buildAccountsFixture,
  buildBalancesFixture,
  buildEntryFixture,
  mockFilterBarApi,
} from "./ledger-filter-bar.mjs";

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

async function openLedger(viewport) {
  const context = await browser.newContext({ viewport });
  const page = await context.newPage();
  page.setDefaultTimeout(15000);
  const accounts = buildAccountsFixture(2);
  const balances = buildBalancesFixture(accounts.Accounts);
  const state = { reviewed: false };
  await page.route("**/api/**", (route) =>
    route.fulfill({ status: 500, contentType: "application/json", body: '{"error":"not mocked"}' })
  );
  await mockFilterBarApi(page, {
    accountsFixture: accounts,
    balancesFixture: balances,
    resolveEntries: () =>
      state.reviewed
        ? []
        : [buildEntryFixture(accounts.DefaultAccountId, 1, { Payee: "Prüfzustand v9rq3", NeedsReview: true })],
  });
  await page.route("**/api/LedgerApi/setReviewMark", (route) => {
    state.reviewed = true;
    route.fulfill({
      contentType: "application/json",
      body: JSON.stringify({
        Ok: {
          Previous: { IsApproved: false, ClearedState: "ReviewUncleared" },
          Change: "ReviewMarkChanged",
          WriteBack: "ReviewMarkSent",
        },
      }),
    });
  });
  await page.goto(`http://127.0.0.1:${frontendPort}/#/ledger`, { waitUntil: "load" });
  await waitForPageLoaded(page, "/ledger");
  return { page, context };
}

// Der Flow prüft nur, dass „Alles geprüft“ erscheint: Text der Karte aus `allReviewedText` (.NET, ledger-rb3xw).
// Dass sie keinen Knopf (etwa „Jetzt spiegeln“) hat, ist gedeckt, weil `Card.allDone` keinen Knopf annimmt.
test("[flow:pruefliste-abarbeiten] PC: nach dem letzten Prüfen unter Zu prüfen steht Alles geprüft", async () => {
  const { page, context } = await openLedger({ width: 1440, height: 900 });
  try {
    await page.getByRole("button", { name: /^Zu prüfen/ }).first().click();
    // Am PC hat die Zeile keinen Prüf-Knopf mehr (ledger-cnaz3): ↓ markiert die Zeile, G prüft.
    await page.locator("tr", { hasText: "Prüfzustand v9rq3" }).waitFor();
    await page.keyboard.press("ArrowDown");
    await page.locator('tr[data-keyboard-focus="true"]', { hasText: "Prüfzustand v9rq3" }).waitFor();
    await page.keyboard.press("g");
    // Der Kopf des Kassenbuchs hat eigene Spiegel-Knöpfe; geprüft wird nur die Karte `Card.allDone` (ledger-ef068).
    const emptyCard = page.getByTestId("ledger-all-reviewed");
    await emptyCard.getByText("Alles geprüft", { exact: true }).waitFor();
  } finally {
    await context.close();
  }
});

