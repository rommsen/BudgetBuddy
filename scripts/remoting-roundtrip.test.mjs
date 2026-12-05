// scripts/remoting-roundtrip.test.mjs
//
// Fable.Remoting im echten Fable-Kompilat gegen den echten Server (infrastructure-v8f6m). Der Umstieg auf
// vite-plugin-fable 0.6.1 brachte Fable 5.21 und Feliz 3. Fable.Remoting serialisiert über Reflection im
// Kompilat; geht dabei ein Typ anders über die Leitung, merken das die Wächter mit gemockten Antworten nicht,
// weil sie das JSON des Servers selbst schreiben. Hier schreibt der Server das JSON.
//
// Der Server läuft mit leerem, eigenem DATA_DIR (keine Zugangsdaten, kein YNAB-Token, keine Live-Dienste).
// Nach dem Start legt der Test ein BB-eigenes Konto und zwei Buchungen direkt in die Lesetabellen des
// Kassenbuchs, dazu einen abgeschlossenen Spiegel-Lauf. Der Client fragt die Seite `getLedgerEntriesPage` an: hin geht ein Record mit Optionen,
// `DateTime option` (Zeitraum) und `decimal option` (Betrag von), zurück kommt ein Record mit `decimal`
// (Betrag, Summe), `DateTime` (Buchungsdatum) und Optionen (Memo leer und gefüllt).
//
//   npm run test:scripts -- scripts/remoting-roundtrip.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { DatabaseSync } from "node:sqlite";
import { chromium } from "playwright";
import {
  getFreePort,
  startBackend,
  startFrontend,
  stopServer,
  waitForPageLoaded,
  pollUntil,
} from "./screenshot-route.mjs";

const ACCOUNT_ID = "6f1e0c2a-5b7d-4e3f-9a10-000000000001";
const IN_RANGE_ID = "6f1e0c2a-5b7d-4e3f-9a10-000000000101";
const OUT_OF_RANGE_ID = "6f1e0c2a-5b7d-4e3f-9a10-000000000102";

let dataDir;
let backend;
let backendPort;
let frontend;
let frontendPort;
let browser;

/// Ein BB-eigenes Barkonto (kein YNAB-Bezug) und zwei Buchungen: eine Ausgabe mit Memo im Oktober,
/// eine Einnahme ohne Memo im September. Spalten wie `Ledger.Persistence` sie schreibt.
function seedLedger(dbFile) {
  const db = new DatabaseSync(dbFile);
  try {
    db.prepare(
      "INSERT INTO ledger_accounts (id, name, kind, link_kind, ynab_account_id, closed) VALUES (?, ?, 'CashAccount', 'BbOwned', NULL, 0)",
    ).run(ACCOUNT_ID, "Barkasse Probe");
    const entry = db.prepare(
      `INSERT INTO ledger_entries (id, account_id, date, amount, currency, payee, memo, splits, cleared, approved)
       VALUES (?, ?, ?, ?, 'EUR', ?, ?, '[]', 'Cleared', 1)`,
    );
    entry.run(IN_RANGE_ID, ACCOUNT_ID, "2026-10-07T00:00:00.0000000", "-12.34", "Bäckerei Probe", "Brötchen");
    entry.run(OUT_OF_RANGE_ID, ACCOUNT_ID, "2026-09-20T00:00:00.0000000", "50.05", "Gehalt Probe", null);
    // Ein frischer, gelungener Spiegel-Lauf: sonst stößt das Kassenbuch einen Lauf an und hält die Liste an
    // („Spiegel läuft“), und ohne YNAB-Token gelingt nie einer.
    const now = new Date().toISOString();
    db.prepare("INSERT INTO settings (key, value, encrypted, updated_at) VALUES (?, ?, 0, ?)").run(
      "ledger_mirror_last_run",
      JSON.stringify({ ranAt: now, outcome: "succeeded", newEntries: 0, changedEntries: 0, deletedEntries: 0, serverKnowledge: 0 }),
      now,
    );
  } finally {
    db.close();
  }
}

before(async () => {
  dataDir = fs.mkdtempSync(path.join(os.tmpdir(), "bb-remoting-roundtrip-"));
  backendPort = await getFreePort();
  backend = await startBackend(dataDir, backendPort);
  seedLedger(path.join(dataDir, "budgetbuddy.db"));
  frontendPort = await getFreePort();
  // Ohne Backend-Port: im Gate (BB_GUARD_DIST gesetzt) liefert ein statischer Server das gebaute Bündel aus, der
  // Test prüft also das Kompilat, das auch ausgeliefert wird. Einzeln ohne BB_GUARD_DIST läuft der Vite-Dev-Server.
  frontend = await startFrontend(frontendPort, undefined);
  browser = await chromium.launch();
});

after(async () => {
  if (browser) await browser.close();
  if (frontend) await stopServer(frontend, frontendPort);
  if (backend) await stopServer(backend, backendPort);
  if (dataDir) fs.rmSync(dataDir, { recursive: true, force: true });
});

test("[fable] Ein Remoting-Aufruf mit Record, Option, decimal und DateTime geht gegen den echten Server hin und zurück", async () => {
  const context = await browser.newContext({ viewport: { width: 1440, height: 900 } });
  const page = await context.newPage();
  page.setDefaultTimeout(15000);
  const errors = [];
  page.on("pageerror", (e) => errors.push(String(e)));
  page.on("console", (m) => {
    if (m.type() === "error" && !/Failed to load resource|bad HTTP response code \(404\)/.test(m.text())) errors.push(m.text());
  });
  const exchanges = [];
  // Jede Anfrage an /api geht unverändert an den echten Server, die Antwort unverändert zurück.
  await page.route("**/api/**", async (route) => {
    const url = new URL(route.request().url());
    const response = await route.fetch({ url: `http://127.0.0.1:${backendPort}${url.pathname}` });
    if (url.pathname === "/api/LedgerApi/getLedgerEntriesPage") {
      exchanges.push({ query: route.request().postDataJSON()[0], status: response.status(), page: await response.json() });
    }
    await route.fulfill({ response });
  });
  try {
    await page.goto(`http://127.0.0.1:${frontendPort}/#/ledger`, { waitUntil: "load" });
    await waitForPageLoaded(page, "/ledger");
    // Wartet, bis keine sichtbare Tabellenzeile den Text mehr trägt (das Detail darf ihn behalten).
    const waitForNoRow = (text) =>
      page.waitForFunction(
        (t) => ![...document.querySelectorAll("tr")].some((row) => row.checkVisibility() && row.innerText.includes(t)),
        text,
      );
    const visibleText = (text) => page.getByText(text, { exact: true }).filter({ visible: true });
    await visibleText("Bäckerei Probe").first().waitFor();
    await visibleText("Gehalt Probe").first().waitFor();

    // Zurück: decimal, DateTime und Option aus dem JSON des Servers, im Kompilat deutsch formatiert.
    const rowText = await visibleText("Bäckerei Probe").first().evaluate((el) => el.closest("tr")?.innerText ?? "");
    assert.match(rowText, /12,34/, `Betrag in der Zeile: ${rowText}`);
    assert.match(rowText, /07\.10\./, `Datum in der Zeile: ${rowText}`);
    assert.match(rowText, /ohne Kategorie/, `leere Kategorie (None) in der Zeile: ${rowText}`);
    // Das Memo (Some) steht im Detail der Buchung.
    await visibleText("Bäckerei Probe").first().click();
    await visibleText("Brötchen").first().waitFor();

    // Hin: Zeitraum (DateTime option) und Betrag von (decimal option) gehen an den Server.
    await page.getByRole("button", { name: /^Zeitraum/ }).first().click();
    const popover = page.locator(".shadow-2xl");
    const dateInputs = popover.getByPlaceholder("TT.MM.JJJJ");
    await dateInputs.nth(0).fill("01.10.2026");
    await dateInputs.nth(1).fill("15.10.2026");
    await popover.getByRole("button", { name: "Übernehmen" }).click();
    await popover.waitFor({ state: "detached" });
    await waitForNoRow("Gehalt Probe");

    await page.getByRole("button", { name: /^Betrag/ }).first().click();
    await page.getByRole("textbox", { name: "Betrag von" }).fill("12,34");
    await pollUntil(() => exchanges.some((x) => x.query.AmountMin !== null && x.query.AmountMin !== undefined), 10000);
    const exact = exchanges.find((x) => x.query.AmountMin !== null && x.query.AmountMin !== undefined);
    assert.ok(exact, "die Liste wird mit Betrag nachgeladen");
    assert.equal(exact.status, 200, "der Server versteht die Anfrage");
    assert.match(String(exact.query.DateFrom), /^2026-10-01/, `Von: ${exact.query.DateFrom}`);
    assert.match(String(exact.query.DateTo), /^2026-10-15/, `Bis: ${exact.query.DateTo}`);
    assert.equal(Number(exact.query.AmountMin), 12.34, `Betrag von: ${exact.query.AmountMin}`);
    assert.deepEqual(exact.page.Entries.map((e) => e.Id), [IN_RANGE_ID], "genau die Oktober-Buchung");
    await visibleText("Bäckerei Probe").first().waitFor();

    // Ein Cent mehr: der Server hat den Betrag genau gelesen, die Buchung fällt heraus.
    const before = exchanges.length;
    await page.getByRole("textbox", { name: "Betrag von" }).fill("12,35");
    await pollUntil(() => exchanges.slice(before).some((x) => Number(x.query.AmountMin) === 12.35), 10000);
    const above = exchanges.slice(before).find((x) => Number(x.query.AmountMin) === 12.35);
    assert.ok(above, "die Liste wird mit 12,35 nachgeladen");
    assert.equal(above.status, 200);
    assert.equal(above.page.Entries.length, 0, "12,35 schließt 12,34 aus");
    await waitForNoRow("Bäckerei Probe");

    assert.deepEqual(errors, [], "kein Fehler im Kompilat");
  } finally {
    await context.close();
  }
});
