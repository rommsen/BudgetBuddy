// scripts/remoting-roundtrip.test.mjs
//
// Fable.Remoting im echten Fable-Kompilat gegen den echten Server (infrastructure-v8f6m, infrastructure-r3k7w). Der
// Umstieg auf vite-plugin-fable 0.6.1 brachte Fable 5.21 und Feliz 3. Fable.Remoting serialisiert über Reflection im
// Kompilat; geht dabei ein Typ anders über die Leitung, merken das die Wächter mit gemockten Antworten nicht,
// weil sie das JSON des Servers selbst schreiben. Hier schreibt der Server das JSON.
//
// Der Server läuft mit leerem, eigenem DATA_DIR (keine Zugangsdaten, kein YNAB-Token, keine Live-Dienste).
// Nach dem Start legt der Test ein BB-eigenes Konto und zwei Buchungen direkt in die Lesetabellen des
// Kassenbuchs. Der Client fragt die Seite `getLedgerEntriesPage` an: hin geht ein Record mit Optionen,
// `DateTime option` (Zeitraum) und `decimal option` (Betrag von), zurück kommt ein Record mit `decimal`
// (Betrag, Summe), `DateTime` (Buchungsdatum) und Optionen (Memo leer und gefüllt).
//
// Die übrigen Typformen der Verträge in `src/Shared/Api.fs` (infrastructure-r3k7w: Liste und Tupel in der Anfrage,
// gefüllte Liste als Feld eines Anfrage-Records (Kategoriefilter der Kassenbuch-Seite), zwei Argumente, Option ganz außen, Result mit Ok und Error, Unions, Map) ruft der Test über den
// Remoting-Proxy aus dem Bündel auf: `src/Client/RemotingProbe.fs` baut die F#-Werte im Kompilat und ruft die Proxys
// aus `src/Client/Api.fs`, genau die, die die Seiten nutzen. Eingeschaltet wird der Zugang per `addInitScript`
// (`window.__bbRemotingProbe = true`), er liegt dann unter `window.__bbRemoting`. Ein von Hand geschriebenes `fetch`
// gibt es hier nicht, die Serialisierung macht immer der Proxy. Anfragen prüft der Test am Zustand des Servers
// (SQLite-Datei oder eine zweite Abfrage), Antworten am Wert im Browser-Kontext.
//
// Ohne Token gibt es kein YNAB-Ziel, die Befehle schreiben nur in BB und rufen YNAB nicht (`categoryPush`,
// `splitWriteTools` in `src/Server/Api.fs`, ADR 0112); das ist erwartet und nicht Gegenstand des Tests.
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
import { LENA_ID, rememberUser } from "./user-fixture.mjs";

const ACCOUNT_ID = "6f1e0c2a-5b7d-4e3f-9a10-000000000001";
const IN_RANGE_ID = "6f1e0c2a-5b7d-4e3f-9a10-000000000101";
const OUT_OF_RANGE_ID = "6f1e0c2a-5b7d-4e3f-9a10-000000000102";
const CATEGORY_ENTRY_ID = "6f1e0c2a-5b7d-4e3f-9a10-000000000201";
const SPLIT_ENTRY_ID = "6f1e0c2a-5b7d-4e3f-9a10-000000000202";
const CATEGORY_A = "6f1e0c2a-5b7d-4e3f-9a10-000000000301";
const CATEGORY_B = "6f1e0c2a-5b7d-4e3f-9a10-000000000302";
const UNKNOWN_ID = "6f1e0c2a-5b7d-4e3f-9a10-000000000999";
const RULE_IDS = [
  "6f1e0c2a-5b7d-4e3f-9a10-000000000401",
  "6f1e0c2a-5b7d-4e3f-9a10-000000000402",
  "6f1e0c2a-5b7d-4e3f-9a10-000000000403",
];

let dataDir;
let backend;
let backendPort;
let frontend;
let frontendPort;
let browser;
let probeContext;
let probePage;
const probeErrors = [];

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
    // Zwei nach YNAB übertragene Buchungen der Barkasse im August (außerhalb des Zeitraums oben) und zwei
    // Kategorien in verschiedenen Gruppen: Ziel für Kategorie und Split. Erfundene Ids, keine echten Daten. Die
    // Barkasse ist BB-eigen, also fragt der Split-Befehl YNAB nicht nach der Kontoart (`ynabAccountOf`).
    const linked = db.prepare(
      `INSERT INTO ledger_entries (id, account_id, date, amount, currency, payee, memo, splits, cleared, approved, linked_to_ynab)
       VALUES (?, ?, ?, ?, 'EUR', ?, NULL, '[]', 'Uncleared', 1, 1)`,
    );
    const link = db.prepare("INSERT INTO ledger_entry_links (entry_id, system, value) VALUES (?, 'ynab', ?)");
    linked.run(CATEGORY_ENTRY_ID, ACCOUNT_ID, "2026-08-03T00:00:00.0000000", "-5.00", "Kiosk Probe");
    link.run(CATEGORY_ENTRY_ID, "ynab-probe-1");
    linked.run(SPLIT_ENTRY_ID, ACCOUNT_ID, "2026-08-04T00:00:00.0000000", "-0.30", "Markt Probe");
    link.run(SPLIT_ENTRY_ID, "ynab-probe-2");
    const category = db.prepare(
      "INSERT INTO ledger_categories (ynab_category_id, name, group_name, updated_at) VALUES (?, ?, ?, ?)",
    );
    category.run(CATEGORY_A, "Lebensmittel Probe", "Alltag Probe", "2026-08-01T00:00:00.0000000");
    category.run(CATEGORY_B, "Kino Probe", "Freizeit Probe", "2026-08-01T00:00:00.0000000");
  } finally {
    db.close();
  }
}

/// Schließt einen Kontext, dessen Anfragen an den echten Server gehen. Eine Anfrage, die die Seite im Hintergrund noch
/// offen hat (etwa `getFactsheetOverview`), scheiterte sonst nach dem Ende des Tests und machte die Datei rot.
async function closeRouted(page, context) {
  await page?.unrouteAll({ behavior: "ignoreErrors" });
  await context.close();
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
  if (probeContext) await closeRouted(probePage, probeContext);
  if (browser) await browser.close();
  if (frontend) await stopServer(frontend, frontendPort);
  if (backend) await stopServer(backend, backendPort);
  if (dataDir) fs.rmSync(dataDir, { recursive: true, force: true });
});

test("[fable] Ein Remoting-Aufruf mit Record, Option, decimal und DateTime geht gegen den echten Server hin und zurück", async () => {
  const context = await browser.newContext({ viewport: { width: 1440, height: 900 } });
  await rememberUser(context);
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
    // Ohne Schalter `window.__bbRemotingProbe` entsteht kein Zugang (src/Client/RemotingProbe.fs).
    assert.equal(await page.evaluate(() => typeof window.__bbRemoting), "undefined", "ohne Schalter kein window.__bbRemoting");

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

    // Der Chip „Betrag“ in der Filterleiste. Das offene Detail hat einen eigenen Knopf „Betrag bearbeiten“ (der Server
    // hier hat kein YNAB-Ziel, die Buchung wartet nicht auf YNAB, ledger-w3r9d), daher die Leiste als Behälter.
    await page.locator(".ledger-filter-bar").getByRole("button", { name: "Betrag", exact: true }).click();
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
    await closeRouted(page, context);
  }
});

// ---------------------------------------------------------------------------------------------------------------
// Weitere Typformen über den Remoting-Proxy aus dem Bündel (infrastructure-r3k7w)
// ---------------------------------------------------------------------------------------------------------------

/// Die Seite mit eingeschaltetem Zugang `window.__bbRemoting` (src/Client/RemotingProbe.fs), einmal für alle Fälle.
async function openProbe() {
  if (probePage) return probePage;
  probeContext = await browser.newContext({ viewport: { width: 1440, height: 900 } });
  await rememberUser(probeContext);
  await probeContext.addInitScript(() => {
    window.__bbRemotingProbe = true;
  });
  probePage = await probeContext.newPage();
  probePage.setDefaultTimeout(15000);
  probePage.on("pageerror", (e) => probeErrors.push(String(e)));
  // Jede Anfrage an /api geht unverändert an den echten Server, die Antwort unverändert zurück.
  await probePage.route("**/api/**", async (route) => {
    const url = new URL(route.request().url());
    const response = await route.fetch({ url: `http://127.0.0.1:${backendPort}${url.pathname}` });
    await route.fulfill({ response });
  });
  await probePage.goto(`http://127.0.0.1:${frontendPort}/#/rules`, { waitUntil: "load" });
  await probePage.waitForFunction(() => typeof window.__bbRemoting === "object" && window.__bbRemoting !== null);
  return probePage;
}

/// Ruft `window.__bbRemoting[name](...args)` im Kompilat und gibt die Antwort als einfachen Wert zurück: Union als
/// `{ case, fields }`, Liste, Map und Set als Array (Map-Einträge als `[Schlüssel, Wert]`), decimal als
/// `{ decimal: "…" }`, int64 als `{ int64: "…" }`, DateTime als ISO-Text, `None` als `null`.
async function call(name, ...args) {
  const page = await openProbe();
  return page.evaluate(
    async ({ name, args }) => {
      const plain = (v) => {
        if (v === undefined || v === null) return null;
        if (typeof v === "bigint") return { int64: v.toString() };
        if (v instanceof Date) return v.toISOString();
        if (typeof v !== "object") return v;
        if (Array.isArray(v)) return v.map(plain);
        if (typeof v.tag === "number" && Array.isArray(v.fields) && typeof v.cases === "function") {
          return { case: v.cases()[v.tag], fields: v.fields.map(plain) };
        }
        // fable-library-js Decimal (big.js): Ziffern `c`, Exponent `e`, Vorzeichen `s`.
        if (Array.isArray(v.c) && typeof v.e === "number" && typeof v.s === "number") return { decimal: v.toString() };
        if (typeof v[Symbol.iterator] === "function") return [...v].map(plain);
        return Object.fromEntries(Object.entries(v).map(([k, x]) => [k, plain(x)]));
      };
      return plain(await window.__bbRemoting[name](...args));
    },
    { name, args },
  );
}

function readDb(fn) {
  const db = new DatabaseSync(path.join(dataDir, "budgetbuddy.db"), { readOnly: true });
  try {
    return fn(db);
  } finally {
    db.close();
  }
}

const ok = (value) => ({ case: "Ok", fields: [value] });

test("[fable] Record mit Option, Unions, int, bool und DateTime, Liste und Tupel in Anfragen der Regel-API kommen beim echten Server richtig an", async () => {
  // Jeder Fall prüft nur die Seitenfehler, die während seiner eigenen Aufrufe entstehen.
  probeErrors.length = 0;
  const createdAtMs = Date.UTC(2026, 7, 1, 10, 20, 30);
  const base = {
    pattern: "Kiosk",
    targetField: "Payee",
    categoryId: CATEGORY_A,
    categoryName: "Lebensmittel Probe",
    amount: null,
    createdAtMs,
    updatedAtMs: createdAtMs,
  };
  // restoreRule: Record `RuleRestore` mit `Rule` (Option Some und None, auch aus einem Record mit decimal, Union ohne
  // Feld, Einzelfall-Union, bool, DateTime).
  const first = await call("restoreRule", { ...base, id: RULE_IDS[0], name: "Regel A", patternType: "Contains", payeeOverride: "Kiosk am Eck", amount: "8.99", enabled: true });
  assert.equal(first.case, "Ok", JSON.stringify(first));
  await call("restoreRule", { ...base, id: RULE_IDS[1], name: "Regel B", pattern: "^Markt", patternType: "Regex", targetField: "Memo", payeeOverride: null, enabled: false });
  const third = await call("restoreRule", { ...base, id: RULE_IDS[2], name: "Regel C", pattern: "Kino", patternType: "Exact", targetField: "Combined", categoryId: CATEGORY_B, payeeOverride: null, enabled: true });
  assert.equal(third.case, "Ok", JSON.stringify(third));
  // Antwort `Rule list` im Client, in der Reihenfolge des Anlegens.
  assert.deepEqual(third.fields[0].map((r) => r.Name), ["Regel A", "Regel B", "Regel C"]);
  assert.deepEqual(third.fields[0][0].Id, { case: "RuleId", fields: [RULE_IDS[0]] });
  assert.deepEqual(third.fields[0][0].PatternType, { case: "Contains", fields: [] });
  assert.equal(third.fields[0][0].PayeeOverride, "Kiosk am Eck");
  assert.equal(third.fields[0][1].PayeeOverride, null);
  assert.equal(third.fields[0][1].Amount, null);
  assert.equal(third.fields[0][1].Enabled, false);

  const rows = readDb((db) =>
    db.prepare("SELECT id, name, pattern_type, target_field, category_id, payee_override, amount_milliunits, enabled, created_at FROM rules ORDER BY name").all(),
  );
  assert.deepEqual(
    rows.map((r) => [r.id, r.pattern_type, r.target_field, r.category_id, r.payee_override, r.amount_milliunits, r.enabled]),
    [
      [RULE_IDS[0], "Contains", "Payee", CATEGORY_A, "Kiosk am Eck", 8990, 1],
      [RULE_IDS[1], "Regex", "Memo", CATEGORY_A, null, null, 0],
      [RULE_IDS[2], "Exact", "Combined", CATEGORY_B, null, null, 1],
    ],
  );
  assert.equal(new Date(rows[0].created_at).getTime(), createdAtMs, `created_at: ${rows[0].created_at}`);
  // `getAllRules`: unit als Anfrage, Liste als Antwort.
  assert.deepEqual((await call("getAllRules")).map((r) => r.Id.fields[0]), RULE_IDS);

  // Vorrang (categorization-a008q): Tupel aus Einzelfall-Union und Liste, Record mit Listen, Antwort als Liste von Records.
  const precedence = (winner, loser) => ({ Winner: { case: "RuleId", fields: [winner] }, Loser: { case: "RuleId", fields: [loser] } });
  assert.deepEqual(await call("setRulePrecedence", RULE_IDS[0], [RULE_IDS[1], RULE_IDS[2]]), ok([]), "vorher galt nichts");
  assert.deepEqual(await call("setRulePrecedence", RULE_IDS[2], [RULE_IDS[0]]), ok([precedence(RULE_IDS[0], RULE_IDS[2])]), "was davor galt");
  assert.deepEqual(await call("undoRulePrecedence", RULE_IDS[2], RULE_IDS[0], RULE_IDS[0], RULE_IDS[2]), ok(null), "Result<unit, RulesError> mit Ok ()");
  const losers = (await call("getRulePrecedences")).map((p) => [p.Winner.fields[0], p.Loser.fields[0]]).sort();
  assert.deepEqual(losers, [[RULE_IDS[0], RULE_IDS[1]], [RULE_IDS[0], RULE_IDS[2]]]);

  // testRule: ein Tupel aus string, PatternType, TargetField und string ist EIN Parameter.
  assert.deepEqual(await call("testRule", "^Bäck", "Regex", "Payee", "Bäckerei Probe"), ok(true));
  assert.deepEqual(await call("testRule", "^Bäck", "Exact", "Payee", "Bäckerei Probe"), ok(false), "Exact statt Regex kommt an");
  // testRuleOnEntry (categorization-enp54): ein Record mit einem Record darin und `Money option`. „Markt“ steht nur im Memo:
  // bei Payee kein Treffer, bei Memo einer. Der Betrag der Regel zählt ohne Vorzeichen.
  const onEntry = (field, ruleAmount) => call("testRuleOnEntry", "markt", "Contains", field, ruleAmount, "Bäckerei Probe", "Wochenmarkt", "-8.99");
  assert.deepEqual(await onEntry("Payee", null), ok(false), "Memo zählt bei Payee nicht");
  assert.deepEqual(await onEntry("Memo", null), ok(true), "Memo");
  assert.deepEqual(await onEntry("Memo", "8.99"), ok(true), "gleicher Betrag");
  assert.deepEqual(await onEntry("Memo", "8.98"), ok(false), "anderer Betrag");
  // ruleVerdictFor: Tupel aus Record und Einzelfall-Union, Antwort eine Union ohne Feld und mit vier. Regel A (Contains auf
  // Payee, nur 8,99 €) trifft „Kiosk“.
  assert.deepEqual(await call("ruleVerdictFor", "Kiosk Probe", "", "-8.99", CATEGORY_A), { case: "AlreadyFits", fields: [] });
  const adjust = await call("ruleVerdictFor", "Kiosk Probe", "", "-9.99", CATEGORY_A);
  assert.equal(adjust.case, "AdjustAmount", JSON.stringify(adjust));
  assert.deepEqual(adjust.fields.slice(0, 2), [{ case: "RuleId", fields: [RULE_IDS[0]] }, "Regel A"]);
  assert.deepEqual(adjust.fields.slice(2).map((money) => money.Amount.decimal), ["8.99", "9.99"], "alter Betrag, dann neuer");
  assert.deepEqual(await call("ruleVerdictFor", "Tankstelle Probe", "Markt", "-8.99", CATEGORY_A), { case: "OfferNewRule", fields: [] });
  assert.deepEqual(probeErrors, [], "kein Fehler im Kompilat");
});

// categorization-k57rh: das Speichern aus dem Regel-Formular mit Betrag und Antworten zum Vorrang, der gemeldete Konflikt und die
// Treffer. Die Seite nutzt genau diese Formen: eine Liste von Records im Fehlerfall, Listen von Records mit Option und Datum.
test("[fable] Anlegen und Ändern einer Regel mit Betrag und Vorrang, der offene Konflikt und die Treffer gehen richtig hin und zurück", async () => {
  probeErrors.length = 0;
  const guidOf = (rule) => rule.Id.fields[0];
  const amountOf = (rule) => rule.Amount?.Amount.decimal ?? null;
  const write = (fn) => {
    const db = new DatabaseSync(path.join(dataDir, "budgetbuddy.db"));
    try {
      fn(db);
    } finally {
      db.close();
    }
  };
  // Eine Regel trägt nur eine Kategorie aus BBs Kategorienliste.
  write((db) => {
    const category = db.prepare(
      `INSERT INTO budget_category_list_categories (category_id, group_id, name, kind, position, hidden_in_ynab, deleted_in_ynab)
       VALUES (?, NULL, ?, 'Normal', ?, 0, 0)`,
    );
    category.run(CATEGORY_A, "Lebensmittel Probe", 1);
    category.run(CATEGORY_B, "Kino Probe", 2);
  });
  const bakery = await call("createRule", "Bäcker", "bäckerei probe", CATEGORY_A, "12.34", []);
  assert.equal(bakery.case, "Ok", JSON.stringify(bakery));
  const first = guidOf(bakery.fields[0]);
  assert.equal(amountOf(bakery.fields[0]), "12.34", "Money option als Some");

  // „brötchen“ steht im Memo derselben Buchung, die Kategorie ist eine andere: offen, wer gewinnt.
  const refused = await call("createRule", "Brötchen", "brötchen", CATEGORY_B, null, []);
  assert.equal(refused.case, "Error", JSON.stringify(refused));
  assert.equal(refused.fields[0].case, "PrecedenceUndecided");
  const [collisions] = refused.fields[0].fields;
  assert.deepEqual(
    collisions.map((c) => [c.RuleId.fields[0], c.RuleName, c.CategoryId.fields[0], c.CategoryName, c.SharedEntries, c.LatestPayee]),
    [[first, "Bäcker", CATEGORY_A, "Lebensmittel Probe", 1, "Bäckerei Probe"]],
  );
  // Der Kalendertag kommt als Datum an, das im Client denselben Tag zeigt.
  const dayOf = (iso) => new Date(iso).toLocaleDateString("sv-SE");
  assert.equal(dayOf(collisions[0].LatestDate), "2026-10-07", collisions[0].LatestDate);

  const roll = await call("createRule", "Brötchen", "brötchen", CATEGORY_B, null, [[first, "Loses"]]);
  assert.equal(roll.case, "Ok", JSON.stringify(roll));
  const second = guidOf(roll.fields[0]);
  assert.equal(amountOf(roll.fields[0]), null, "Money option als None");
  const winnerOfPair = async () =>
    (await call("getRulePrecedences"))
      .map((p) => [p.Winner.fields[0], p.Loser.fields[0]])
      .filter((pair) => pair.includes(first) && pair.includes(second))
      .map(([winner]) => winner);
  assert.deepEqual(await winnerOfPair(), [first], "Loses: die andere gewinnt");

  // categorization-gkrpn: der Konflikt einer Buchung in der Schlange, mit entschiedenem Vorrang der Gewinner zuerst.
  const markForReview = (approved) => write((db) => db.prepare("UPDATE ledger_entries SET approved = ? WHERE id = ?").run(approved, IN_RANGE_ID));
  markForReview(0);
  const conflicts = await call("getRuleConflicts");
  markForReview(1);
  assert.deepEqual(
    conflicts.map((c) => [c.EntryId, c.Winner?.fields[0], c.Rules.map((r) => [r.RuleId.fields[0], r.RuleName, r.CategoryId.fields[0], r.CategoryName])]),
    [[IN_RANGE_ID, first, [[first, "Bäcker", CATEGORY_A, "Lebensmittel Probe"], [second, "Brötchen", CATEGORY_B, "Kino Probe"]]]],
  );

  const set = await call("changeRuleAmount", second, "Set", "12.34", [[first, "Wins"]]);
  assert.equal(amountOf(set.fields[0]), "12.34", JSON.stringify(set));
  assert.deepEqual(await winnerOfPair(), [second], "Wins: umgekehrt");
  assert.equal(amountOf((await call("changeRuleAmount", second, "Keep", null, [])).fields[0]), "12.34", "Keep");
  assert.equal(amountOf((await call("changeRuleAmount", second, "Remove", null, [])).fields[0]), null, "Remove");

  // Ohne ein Ereignis: None und leere Liste. Danach ein Treffer, als Ereignis in der Form des Servers geschrieben.
  assert.deepEqual(await call("getRuleHits"), { CountedSince: null, Rules: [] });
  write((db) =>
    db.prepare(
      `INSERT INTO events (event_id, context, stream_id, stream_version, occurred_at, actor_kind, actor_ref, event_type, schema_version, payload)
       VALUES (?, 'ledger', ?, 1, '2026-10-20T09:00:00.0000000Z', 'Rule', ?, 'EntryCategorizedByRule', 1, ?)`,
    ).run(
      "6f1e0c2a-5b7d-4e3f-9a10-000000000901",
      `ledger:entry:${OUT_OF_RANGE_ID}`,
      first,
      JSON.stringify({ ruleName: "Bäcker", category: { categoryId: CATEGORY_A, categoryName: "Lebensmittel Probe" }, splits: [], payeeOverride: null }),
    )
  );
  const hits = await call("getRuleHits");
  assert.equal(dayOf(hits.CountedSince), "2026-10-20", hits.CountedSince);
  assert.equal(hits.Rules.length, 1);
  const [summary] = hits.Rules;
  assert.deepEqual([summary.RuleId.fields[0], summary.Count, summary.ChangedCount, dayOf(summary.LastDate)], [first, 1, 1, "2026-09-20"]);
  // Die Buchung trägt heute keine Kategorie: geändert, und je Kategorie kommt nichts mit.
  const [hit] = summary.Latest;
  assert.deepEqual(
    [hit.EntryId, hit.Payee, hit.Amount.Amount.decimal, hit.Category, hit.Changed, dayOf(hit.Date)],
    [OUT_OF_RANGE_ID, "Gehalt Probe", "50.05", { case: "NoCategory", fields: [] }, true, "2026-09-20"],
  );
  assert.deepEqual(summary.LatestPerCategory, []);
  // Mit einer Kategorie an der Buchung kommt der Treffer auch je Kategorie an, samt Id und Name.
  const categorize = (id, name) =>
    write((db) => db.prepare("UPDATE ledger_entries SET category_id = ?, category_name = ? WHERE id = ?").run(id, name, OUT_OF_RANGE_ID));
  categorize(CATEGORY_A, "Lebensmittel Probe");
  const perCategory = (await call("getRuleHits")).Rules[0].LatestPerCategory;
  categorize(null, null);
  assert.deepEqual(
    perCategory.map((h) => [h.EntryId, h.Category.case, h.Category.fields[0].fields[0], h.Category.fields[1], h.Changed]),
    [[OUT_OF_RANGE_ID, "Category", CATEGORY_A, "Lebensmittel Probe", false]],
  );
  assert.deepEqual(probeErrors, [], "kein Fehler im Kompilat");
});

test("[fable] Record-Liste mit Beträgen und Aufrufe mit zwei Argumenten kommen beim echten Server richtig an, die Map der Gruppen kommt zurück", async () => {
  // Jeder Fall prüft nur die Seitenfehler, die während seiner eigenen Aufrufe entstehen.
  probeErrors.length = 0;
  // setEntryCategory: zwei Argumente (Guid, YnabCategoryId option), einmal Some, einmal None.
  const set = await call("setEntryCategory", CATEGORY_ENTRY_ID, CATEGORY_A);
  assert.equal(set.case, "Ok", JSON.stringify(set));
  assert.deepEqual(set.fields[0].Change, { case: "CategoryChanged", fields: [] });
  const categoryOf = () =>
    readDb((db) => db.prepare("SELECT category_id, category_name FROM ledger_entries WHERE id = ?").get(CATEGORY_ENTRY_ID));
  assert.deepEqual({ ...categoryOf() }, { category_id: CATEGORY_A, category_name: "Lebensmittel Probe" });
  // getLedgerEntriesPage mit `CategoryIds = [CATEGORY_A]`: eine gefüllte Liste als Feld des Anfrage-Records. Nur die
  // eben kategorisierte Buchung trägt die Kategorie; käme die Liste leer an, enthielte die Seite alle Buchungen.
  const filtered = await call("getLedgerEntriesPageByCategory", CATEGORY_A);
  assert.deepEqual(filtered.Entries.map((e) => e.Id), [CATEGORY_ENTRY_ID], "genau die Buchung der Kategorie");
  const other = await call("getLedgerEntriesPageByCategory", CATEGORY_B);
  assert.deepEqual(other.Entries.map((e) => e.Id), [], "keine Buchung trägt die andere Kategorie");
  const cleared = await call("setEntryCategory", CATEGORY_ENTRY_ID, null);
  assert.equal(cleared.case, "Ok", JSON.stringify(cleared));
  assert.deepEqual({ ...categoryOf() }, { category_id: null, category_name: null });

  // setEntrySplits: Liste von Records mit Union-Feld (`ToCategory`) und decimal. 0,10 und 0,20 sind als float nicht
  // exakt; der Server prüft die Summe gegen -0,30 und hält die Zeilen fest.
  const split = await call("setEntrySplits", SPLIT_ENTRY_ID, [
    { categoryId: CATEGORY_A, categoryName: "Lebensmittel Probe", amount: "-0.10", memo: "Obst" },
    { categoryId: CATEGORY_B, categoryName: "Kino Probe", amount: "-0.20", memo: null },
  ]);
  assert.equal(split.case, "Ok", JSON.stringify(split));
  const stored = JSON.parse(
    readDb((db) => db.prepare("SELECT splits FROM ledger_entries WHERE id = ?").get(SPLIT_ENTRY_ID).splits),
  );
  // Die Beträge stehen als Text, so wie der Server sie als decimal gelesen hat: genau -0.10 und -0.20.
  assert.deepEqual(
    stored.map((line) => [line.target.kind, line.target.categoryId, line.amount.amount, line.amount.currency, line.memo ?? null]),
    [
      ["category", CATEGORY_A, "-0.10", "EUR", "Obst"],
      ["category", CATEGORY_B, "-0.20", "EUR", null],
    ],
    JSON.stringify(stored),
  );

  // Zweite Abfrage `getLedgerEntry` (Antwort `LedgerEntryView option`): Splits mit exakten Beträgen und die Map
  // `SplitCategoryGroupNames` mit zwei Einträgen.
  const view = await call("getLedgerEntry", SPLIT_ENTRY_ID);
  assert.ok(view, "Some");
  assert.deepEqual(
    view.Splits.map((line) => [line.Target.case, line.Target.fields[0].fields[0], line.Amount.Amount.decimal, line.Memo]),
    [
      ["ToCategory", CATEGORY_A, "-0.1", "Obst"],
      ["ToCategory", CATEGORY_B, "-0.2", null],
    ],
  );
  assert.deepEqual(
    [...view.SplitCategoryGroupNames].sort((a, b) => a[0].localeCompare(b[0])),
    [
      [CATEGORY_A, "Alltag Probe"],
      [CATEGORY_B, "Freizeit Probe"],
    ],
  );
  // Leere Map: die Buchung ohne Split.
  const plainEntry = await call("getLedgerEntry", CATEGORY_ENTRY_ID);
  assert.deepEqual(plainEntry.SplitCategoryGroupNames, []);
  assert.equal(plainEntry.Amount.Amount.decimal, "-5");
  // Option ganz außen mit None: unbekannte Buchung.
  assert.equal(await call("getLedgerEntry", UNKNOWN_ID), null);
  assert.deepEqual(probeErrors, [], "kein Fehler im Kompilat");
});

test("[fable] Result mit Error und Option ganz außen in der Anfrage kommen zwischen echtem Server und Client richtig an", async () => {
  // Jeder Fall prüft nur die Seitenfehler, die während seiner eigenen Aufrufe entstehen.
  probeErrors.length = 0;
  // Result<_, string> mit Error: der Text des Servers kommt im Client an.
  assert.deepEqual(await call("setEntryCategory", UNKNOWN_ID, CATEGORY_A), { case: "Error", fields: ["Buchung nicht gefunden"] });
  // Result<bool, RulesError> mit Error, Union-Fall mit zwei Feldern.
  const invalid = await call("testRule", "(", "Regex", "Payee", "x");
  assert.equal(invalid.case, "Error");
  assert.equal(invalid.fields[0].case, "InvalidPattern");
  assert.equal(invalid.fields[0].fields[0], "(");
  assert.ok(invalid.fields[0].fields[1].length > 0, "Grund");

  // SettingsResult mit Error: Union-Fall mit zwei Feldern, Text vom Server.
  const rejected = await call("saveSyncDays", 0);
  assert.equal(rejected.case, "Error");
  assert.equal(rejected.fields[0].case, "DatabaseError");
  assert.deepEqual(rejected.fields[0].fields, ["validation", "Abzurufende Tage müssen zwischen 1 und 90 liegen"]);

  // ledger-p2hd0: die Rückfrage hin und zurück. Die Nutzer-Id geht als Union, die Antwort trägt Option, Record und
  // Zeitpunkt, der Filter eine `Guid option` und die Seite die Zähler als Map.
  const asked = await call("askUser", CATEGORY_ENTRY_ID, LENA_ID);
  assert.equal(asked.case, "Ok", JSON.stringify(asked));
  const { Question: question, Undo: undo } = asked.fields[0];
  assert.deepEqual([question.AskedUserName, question.AskedByUserName], ["Lena", "Roman"]);
  assert.ok(Math.abs(Date.parse(question.AskedAt) - Date.now()) < 60_000, `Zeitpunkt: ${question.AskedAt}`);
  assert.deepEqual([undo.ExpectedQuestionId, undo.PreviousQuestionId], [question.QuestionId, null]);
  const toLena = await call("getLedgerEntriesPageWithQuestionFor", LENA_ID);
  assert.deepEqual(toLena.Entries.map((e) => [e.Id, e.OpenQuestion.QuestionId]), [[CATEGORY_ENTRY_ID, question.QuestionId]]);
  assert.deepEqual(toLena.QuestionCounts, [[LENA_ID, 1]]);
  const undone = await call("undoQuestion", CATEGORY_ENTRY_ID, question.QuestionId, null);
  assert.deepEqual([undone.case, undone.fields[0].Question], ["Ok", null], JSON.stringify(undone));
  assert.deepEqual(await call("undoQuestion", CATEGORY_ENTRY_ID, question.QuestionId, UNKNOWN_ID), {
    case: "Error",
    fields: ["Inzwischen steht an der Buchung eine andere Frage."],
  });

  // ynab-sync-km6rx: die Konto-Id geht als Union an `BookingSettingsApi.setQuickAddAccount`, kommt in der Datenbank als
  // Text an und über `getSettings` als `YnabAccountId option` zurück, auch ohne YNAB-Token.
  const quickAdd = "6f1e0c2a-5b7d-4e3f-9a10-000000000601";
  assert.deepEqual(await call("setQuickAddAccount", quickAdd), ok(null));
  assert.equal(
    readDb((db) => db.prepare("SELECT value FROM settings WHERE key = 'ynab_quickadd_account_id'").get()?.value ?? null),
    quickAdd
  );
  assert.equal(await call("getSettingsQuickAddAccount"), quickAdd);

  assert.deepEqual(probeErrors, [], "kein Fehler im Kompilat");
});

// factsheets-rxszj (Hinweis aus dem Review von factsheets-bzan0): `RunsUntil` hat im Server keinen festen `Kind`. Ein im
// Client gewählter Tag (31.01., gelesen wie im Datumsfeld der Seite) muss unverändert in der Spalte `runs_until`
// ankommen, auch wenn der Browser in einer Zeitzone weit weg von der des Servers läuft. Ginge der Tag mit Uhrzeit und
// Versatz über die Leitung und rechnete der Server in seine Zeitzone um, stünde dort der 30.01.
test("[fable] Ein im Client gewählter Tag kommt im Rundlauf unverändert in runs_until an", async () => {
  const categoryId = "6f1e0c2a-5b7d-4e3f-9a10-000000000501";
  const groupId = "6f1e0c2a-5b7d-4e3f-9a10-000000000502";
  const db = new DatabaseSync(path.join(dataDir, "budgetbuddy.db"));
  try {
    db.prepare(
      "INSERT INTO budget_category_list_groups (group_id, name, position, hidden_in_ynab, deleted_in_ynab) VALUES (?, ?, 0, 0, 0)",
    ).run(groupId, "Verträge Probe");
    db.prepare(
      `INSERT INTO budget_category_list_categories (category_id, group_id, name, kind, position, hidden_in_ynab, deleted_in_ynab)
       VALUES (?, ?, ?, 'Normal', 0, 0, 0)`,
    ).run(categoryId, groupId, "Haftpflicht Probe");
  } finally {
    db.close();
  }
  for (const timezoneId of ["Pacific/Auckland", "America/Los_Angeles", "Europe/Berlin"]) {
    const context = await browser.newContext({ viewport: { width: 412, height: 915 }, timezoneId });
    await rememberUser(context);
    await context.addInitScript(() => {
      window.__bbRemotingProbe = true;
    });
    const page = await context.newPage();
    page.setDefaultTimeout(15000);
    const errors = [];
    page.on("pageerror", (e) => errors.push(String(e)));
    try {
      await page.route("**/api/**", async (route) => {
        const url = new URL(route.request().url());
        const response = await route.fetch({ url: `http://127.0.0.1:${backendPort}${url.pathname}` });
        await route.fulfill({ response });
      });
      await page.goto(`http://127.0.0.1:${frontendPort}/#/settings`, { waitUntil: "load" });
      await page.waitForFunction(() => window.__bbRemoting !== undefined);
      const saved = await page.evaluate(
        ([id]) => window.__bbRemoting.saveFactsheetRunsUntil(id, "31.01.2027").then((v) => JSON.parse(JSON.stringify(v))),
        [categoryId],
      );
      // Result als [Fall, Wert] aus dem Kompilat.
      assert.equal(saved[0], "Ok", `${timezoneId}: ${JSON.stringify(saved)}`);
      const stored = (() => {
        const read = new DatabaseSync(path.join(dataDir, "budgetbuddy.db"));
        try {
          return read.prepare("SELECT runs_until FROM factsheets WHERE factsheet_id = ?").get(saved[1])?.runs_until;
        } finally {
          read.close();
        }
      })();
      assert.equal(stored, "2027-01-31", `${timezoneId}: runs_until`);
      assert.deepEqual(errors, [], "kein Fehler im Kompilat");
    } finally {
      await closeRouted(page, context);
    }
  }
});

// infrastructure-hndrc, ADR 0121 Punkt 5: Der frische Server hat Roman und Lena gesät (Aufruf in `Program.fs`), ohne Wahl
// lehnt er Schreiben ab, nach der Wahl trägt das Ereignis die Id aus dem Header des Proxys.
test("[fable] Ein frischer Server kennt Roman und Lena, ein Schreibbefehl gilt erst nach „Wer bist du?“ und trägt die gewählte Id", async () => {
  const context = await browser.newContext({ viewport: { width: 412, height: 915 } });
  await context.addInitScript(() => {
    window.__bbRemotingProbe = true;
  });
  const page = await context.newPage();
  page.setDefaultTimeout(15000);
  await page.route("**/api/**", async (route) => {
    const url = new URL(route.request().url());
    const response = await route.fetch({ url: `http://127.0.0.1:${backendPort}${url.pathname}` });
    await route.fulfill({ response });
  });
  const setCategory = (categoryId) =>
    page.evaluate(
      ([entryId, category]) => window.__bbRemoting.setEntryCategory(entryId, category).then((v) => JSON.parse(JSON.stringify(v))),
      [IN_RANGE_ID, categoryId],
    );
  // Der Header hängt an jedem Proxy einzeln: ohne ihn lehnte der Server jedes Zuweisen und jede Kategorie ab.
  const otherWrites = () =>
    page.evaluate(async () => {
      const plain = (v) => JSON.parse(JSON.stringify(v));
      return [
        plain(await window.__bbRemoting.setPinnedCategories([])),
        plain(await window.__bbRemoting.addCategoryGroup("Probe Nutzer")),
      ].map((answer) => answer[0]);
    });
  const decisions = () =>
    readDb((db) =>
      db.prepare("SELECT actor_kind, actor_ref FROM events WHERE stream_id = ? ORDER BY stream_version").all(`ledger:entry:${IN_RANGE_ID}`),
    ).map((row) => [row.actor_kind, row.actor_ref]);
  try {
    await page.goto(`http://127.0.0.1:${frontendPort}/#/settings`, { waitUntil: "load" });
    await page.getByTestId("who-user").first().waitFor();
    assert.deepEqual(await page.getByTestId("who-user").allInnerTexts(), ["Roman", "Lena"]);
    const refused = await setCategory(CATEGORY_A);
    assert.deepEqual(refused, ["Error", "Nicht gespeichert: BudgetBuddy weiß nicht, wer du bist. Bitte die Seite neu laden."]);
    assert.deepEqual(decisions(), [], "kein Ereignis");
    assert.deepEqual(await otherWrites(), ["Error", "Error"], "Budget und Kategorien ohne Wahl");

    await page.getByTestId("who-user").filter({ hasText: "Lena" }).click();
    await page.getByTestId("settings-user-here").waitFor();
    await page.waitForFunction(() => window.__bbRemoting !== undefined);
    assert.equal((await setCategory(CATEGORY_A))[0], "Ok");
    assert.deepEqual(decisions(), [["UserInBb", LENA_ID]]);
    assert.deepEqual(await otherWrites(), ["Ok", "Ok"], "Budget und Kategorien nach der Wahl");
  } finally {
    await closeRouted(page, context);
  }
});

// infrastructure-wk8wp. Bug: Statt des Satzes mit Kennung aus dem Rumpf eines 500 stand „Internal server error (500) while
// making request to …“ auf der Seite. Der Server scheitert hier echt (Tabelle weg), sein Fehlerhandler schreibt den Rumpf.
// Die übrigen Fälle laufen einmal mit, weil der Client den Rumpf im Kompilat anders liest als unter .NET (`Retry.fs`).
test("[fable] Scheitert ein Aufruf im Server, steht der deutsche Satz mit Kennung auf der Seite, nie der Text von Fable.Remoting", async () => {
  const renameRules = (from, to) => {
    const db = new DatabaseSync(path.join(dataDir, "budgetbuddy.db"));
    try {
      db.exec(`ALTER TABLE ${from} RENAME TO ${to}`);
    } finally {
      db.close();
    }
  };
  const context = await browser.newContext({ viewport: { width: 1440, height: 900 } });
  await rememberUser(context);
  const page = await context.newPage();
  page.setDefaultTimeout(15000);
  const logged = [];
  page.on("console", (m) => logged.push(m.text()));
  let instead = null;
  await page.route("**/api/**", async (route) => {
    const url = new URL(route.request().url());
    if (instead && url.pathname === "/api/RulesApi/getAllRules") return route.fulfill(instead);
    const response = await route.fetch({ url: `http://127.0.0.1:${backendPort}${url.pathname}` });
    await route.fulfill({ response });
  });
  const card = page.getByRole("alert").filter({ hasText: "Regeln konnten nicht geladen werden" }).filter({ visible: true }).first();
  renameRules("rules", "rules_away");
  try {
    await page.goto(`http://127.0.0.1:${frontendPort}/#/ledger/rules`, { waitUntil: "load" });
    await card.getByText(/^Interner Fehler im Server \(Kennung [0-9a-f]{8}\), Details stehen im Server-Log\.$/).waitFor();
    assert.ok(logged.some((line) => /Internal server error \(500\)/.test(line)), "der rohe Text steht in der Konsole");

    instead = { status: 502, contentType: "text/html", body: "<html>Bad Gateway</html>" };
    await card.getByRole("button", { name: "Erneut versuchen" }).click();
    await card.getByText("Der Server antwortet mit Fehler 502", { exact: true }).waitFor();

    instead = { status: 200, contentType: "text/html", body: "<html>BB</html>" };
    await card.getByRole("button", { name: "Erneut versuchen" }).click();
    await card.getByText("Die Antwort des Servers ließ sich nicht lesen. BB neu laden.", { exact: true }).waitFor();
  } finally {
    renameRules("rules_away", "rules");
    await closeRouted(page, context);
  }
});
