// scripts/ledger-day-rows.test.mjs
//
// Gerenderter Beleg für `ledger-t7k2w` (ADR 0049 Punkt 8): im Kassenbuch gibt es keine Tagesköpfe
// und keine Tagessumme mehr. Am PC steht bei Sortierung nach Datum das Datum nur in der ersten
// Zeile eines Tages, über jeder ersten Zeile außer der obersten eine 1-px-Linie in `border`
// (Skizze Variante E). Am Handy (412 px) ist die Liste flach, jede Zeile trägt ihr Datum vorn in
// Zeile 2, ohne Kopf und ohne Linie (Variante F). Welche Zeile Datum und Linie trägt, prüft
// `LedgerViewTests` (tableDayRows); hier steht, dass die Seite es so zeichnet. Ein echter, per
// Vite gestarteter Fable-Client gegen gemockte Ledger-Antworten.
//
// Ausführen: node --test scripts/ledger-day-rows.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer, waitForPageLoaded } from "./screenshot-route.mjs";
import {
  buildAccountsFixture,
  buildBalancesFixture,
  buildEntryFixture,
  mockLedgerApi,
} from "./ledger-status-column.mjs";

// Tag mit fünf Buchungen, danach ein Einzeltag, danach ein Tag mit zwei (absteigend wie vom Server).
const DAYS = [
  { date: "2026-03-17", count: 5 },
  { date: "2026-03-15", count: 1 },
  { date: "2026-03-12", count: 2 },
];
const payee = (n) => `Tageszeile t7k2w ${String(n).padStart(2, "0")}`;

let frontend;
let frontendPort;
let browser;

function entriesFixture(accountId) {
  let n = 0;
  const entries = DAYS.flatMap(({ date, count }) =>
    Array.from({ length: count }, () => {
      n += 1;
      return buildEntryFixture(accountId, n, { Payee: payee(n), Date: `${date}T00:00:00.0000000` });
    })
  );
  return {
    Entries: entries,
    TotalCount: entries.length,
    TotalAmount: { Amount: entries.reduce((sum, e) => sum + e.Amount.Amount, 0), Currency: "EUR" },
    DeletedCount: 0,
    NeedsReviewCount: 0, AskLenaCount: 0, WithoutCategoryCount: 0,
  };
}

async function openLedger(contextOptions) {
  const context = await browser.newContext(contextOptions);
  const page = await context.newPage();
  page.setDefaultTimeout(30000);
  const accountsFixture = buildAccountsFixture(2);
  const balancesFixture = buildBalancesFixture(accountsFixture.Accounts);
  await page.route("**/api/**", (route) =>
    route.fulfill({ status: 500, contentType: "application/json", body: '{"error":"not mocked in this test"}' })
  );
  // Der Spiegel-Lauf beim Seitenstart bleibt offen, damit die Zeilen stabil stehen.
  await page.route("**/api/LedgerApi/mirrorYnabBudget", () => {});
  await mockLedgerApi(page, {
    accountsFixture,
    balancesFixture,
    entriesFixture: entriesFixture(accountsFixture.DefaultAccountId),
  });
  await page.goto(`http://127.0.0.1:${frontendPort}/#/ledger`, { waitUntil: "load" });
  await waitForPageLoaded(page, "/ledger");
  return { context, page };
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

test("[layout] Kassenbuch nach Datum: am PC Datum einmal je Tag mit Linie zwischen den Tagen, am Handy flach mit Datum in jeder Zeile", async () => {
  // PC
  const desk = await openLedger({ viewport: { width: 1440, height: 900 } });
  try {
    await desk.page.locator("table tbody tr", { hasText: payee(8) }).waitFor();
    const rows = await desk.page.evaluate(() =>
      [...document.querySelectorAll("table tbody tr")].map((tr) => {
        const style = getComputedStyle(tr);
        // Die Farbe der Linie (`border`) ist ein fester Designwert und wird hier nicht geprüft (Doktrin Punkt 5).
        return {
          colspan: tr.querySelector("td[colspan]") !== null,
          date: tr.querySelectorAll("td")[1]?.textContent.trim() ?? "",
          line: style.borderTopWidth,
        };
      })
    );
    assert.equal(rows.length, 8, "acht Buchungszeilen, keine Kopfzeile dazwischen");
    assert.ok(rows.every((r) => !r.colspan), "keine Zeile über mehrere Spalten (Tageskopf)");
    assert.deepEqual(
      rows.map((r) => r.date !== ""),
      [true, false, false, false, false, true, true, false],
      `Datum nur in der ersten Zeile je Tag: ${JSON.stringify(rows.map((r) => r.date))}`
    );
    assert.deepEqual(
      rows.map((r) => r.line),
      ["0px", "0px", "0px", "0px", "0px", "1px", "1px", "0px"],
      "Linie über der ersten Zeile jedes Tages außer dem obersten"
    );
  } finally {
    await desk.context.close();
  }

  // Handy, 412 px (Galaxy S25 Ultra), Touch
  const phone = await openLedger({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
  try {
    await phone.page.getByText(payee(8), { exact: true }).filter({ visible: true }).waitFor();
    const result = await phone.page.evaluate((labels) => {
      const visible = (el) => el.getClientRects().length > 0;
      const lines = labels.map((label) => {
        const name = [...document.querySelectorAll("span")].find((s) => s.textContent === label && visible(s));
        const line1 = name?.closest(".justify-between");
        const line2 = line1?.nextElementSibling;
        return line2?.firstElementChild?.textContent.trim() ?? null;
      });
      // Ein Tageskopf trug die Rolle `groupHeader` (Mono 10 px, uppercase) direkt über den Zeilen.
      const heads = [...document.querySelectorAll(".uppercase.tracking-\\[0\\.16em\\]")]
        .filter((el) => visible(el) && /^(Heute|Gestern|\d\d\.\d\d\.)$/i.test(el.textContent.trim()));
      return { lines, heads: heads.length, hasTable: [...document.querySelectorAll("table")].some(visible) };
    }, Array.from({ length: 8 }, (_, i) => payee(i + 1)));
    assert.equal(result.hasTable, false, "am Handy steht keine Tabelle");
    assert.deepEqual(
      result.lines,
      ["17.03.", "17.03.", "17.03.", "17.03.", "17.03.", "15.03.", "12.03.", "12.03."],
      "jede Zeile trägt ihr Datum vorn in Zeile 2"
    );
    assert.equal(result.heads, 0, "kein Tageskopf");
  } finally {
    await phone.context.close();
  }
});
