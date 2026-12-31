// scripts/navigation.test.mjs
//
// design-system-k6kfw: die Navigation mit drei Orten (seit budgeting-jjy6p vier, mit Reports, seit factsheets-rxszj fünf, mit Steckbrief) (Styleguide §7.4). Der eine Happy Path über alle drei Formen:
// bei 412 px die Leiste unten, bei 900 px die Rail, bei 1280 px die Seitenleiste mit Konten. Welche Seite unter
// welchem Ort hängt, wohin „Zurück“ führt und dass ein Konto aus der Seitenleiste den Filter setzt, prüfen die
// .NET-Tests (`RoutingTests.fs`, `OverviewTests.fs`); Layout und Trefferflächen der Sweep (Zustand `uebersicht`).
//
// Ausführen: npm run test:scripts -- scripts/navigation.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer } from "./screenshot-route.mjs";
import { stateNamed } from "./layout-states.mjs";
import { collectUnmocked } from "./layout-invariants.mjs";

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

/// Eine Seite mit den Antworten von Übersicht und Kassenbuch aus dem Layout-Sweep (rein synthetisch). `unmocked` sammelt
/// die Pfade ohne Mock: der Flow besucht Übersicht, Kassenbuch, Budget, Steckbriefe und Einstellungen, so merkt das
/// Gate eine fehlende Antwort in `mockApp` (ledger-zhcmq: `getBudgetAccounts` fehlte, nur der Sweep schlug an).
async function openAt(width, height, mobile) {
  const context = await browser.newContext({ viewport: { width, height }, hasTouch: mobile, isMobile: mobile });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  const unmocked = await collectUnmocked(page);
  await stateNamed("steckbriefe").mock(page);
  await stateNamed("uebersicht").mock(page);
  await stateNamed("kassenbuch").mock(page);
  await page.goto(`http://127.0.0.1:${port}/#/`, { waitUntil: "load" });
  await page.locator('[data-testid="overview-month"]').waitFor();
  return { context, page, unmocked };
}

/// Nach dem Weg durch die Orte: keine Anfrage lief ohne Mock (mit Rückfall auf 500) aus.
async function expectAllMocked(page, unmocked, where) {
  await page.waitForLoadState("networkidle");
  assert.deepEqual([...unmocked].sort(), [], `${where}: nicht gemockt`);
}

const places = (page) => page.locator('nav[aria-label="Orte"]').filter({ visible: true });
const current = async (nav) => nav.locator('[aria-current="page"]').innerText();

test("[flow:navigation] Leiste, Rail und Seitenleiste führen zu den Orten, ein Konto ins Kassenbuch, das Zahnrad in die Einstellungen", async () => {
  // Handy 412 px: Leiste unten mit fünf Einträgen (Quick Add entfiel mit ledger-ea70s, Reports kam mit budgeting-jjy6p,
  // Steckbrief mit factsheets-rxszj), Übersicht markiert.
  {
    const { context, page, unmocked } = await openAt(412, 915, true);
    try {
      const nav = places(page);
      assert.equal(await nav.count(), 1, "genau eine Navigation sichtbar");
      assert.deepEqual((await nav.getByRole("button").allInnerTexts()).map((t) => t.trim()), ["Übersicht", "Kassenbuch", "Budget", "Reports", "Steckbriefe"]);
      assert.equal((await current(nav)).trim(), "Übersicht");
      await nav.getByRole("button", { name: "Steckbriefe" }).click();
      await page.waitForURL(/#\/steckbriefe$/);
      assert.equal((await current(places(page))).trim(), "Steckbriefe");
      await nav.getByRole("button", { name: "Budget" }).click();
      await page.waitForURL(/#\/budget$/);
      assert.equal((await current(places(page))).trim(), "Budget");
      await nav.getByRole("button", { name: "Übersicht" }).click();
      await page.waitForURL(/#\/$/);
      await page.getByRole("button", { name: "Einstellungen" }).click();
      await page.waitForURL(/#\/settings$/);
      await page.getByRole("button", { name: "Zurück" }).click();
      await page.waitForURL(/#\/$/);
      await expectAllMocked(page, unmocked, "Handy");
    } finally {
      await context.close();
    }
  }
  // Tablet 900 px: Rail links, Kassenbuch markiert nach dem Klick, unten das Zahnrad.
  {
    const { context, page, unmocked } = await openAt(900, 1024, false);
    try {
      const nav = places(page);
      assert.equal(await nav.count(), 1, "nur die Rail");
      await nav.getByRole("button", { name: "Kassenbuch" }).click();
      await page.waitForURL(/#\/ledger$/);
      assert.equal((await current(places(page))).trim(), "Kassenbuch");
      await nav.getByRole("button", { name: "Einstellungen" }).click();
      await page.waitForURL(/#\/settings$/);
      await expectAllMocked(page, unmocked, "Tablet");
    } finally {
      await context.close();
    }
  }
  // PC 1280 px: Seitenleiste mit Konten; ein Konto öffnet das Kassenbuch und ist dort markiert.
  {
    const { context, page, unmocked } = await openAt(1280, 900, false);
    try {
      const side = page.locator("aside").filter({ visible: true });
      const account = side.locator('[data-testid="sidebar-account"]').filter({ hasText: "Testkonto 2" });
      await account.click();
      await page.waitForURL(/#\/ledger$/);
      await page.locator('[data-testid="sidebar-account"][aria-current="true"]').filter({ hasText: "Testkonto 2" }).waitFor();
      assert.equal((await current(places(page))).trim(), "Kassenbuch");
      await side.getByRole("button", { name: "Einstellungen" }).click();
      await page.waitForURL(/#\/settings$/);
      await page.getByRole("button", { name: "Zurück" }).click();
      await page.waitForURL(/#\/ledger$/);
      await expectAllMocked(page, unmocked, "PC");
    } finally {
      await context.close();
    }
  }
});

// Bug (Produktion 2026-11-11, nach design-system-k6kfw): `monthKey` baute den Monat mit `$"{today.Year:D4}-…"`.
// Fable übersetzt die Formatangabe `:D4` nicht, der Client schickte `'%P(D4)-%P(D2)-01'`, und die Karte „Monat“
// zeigte „Ungültiger Monat“. Unter .NET ist der Wert richtig, deshalb prüft das nur das Fable-Kompilat.
test("[fable] Die Übersicht fragt den Monat mit dem Berliner Monatsersten als JJJJ-MM-01 an", async () => {
  const context = await browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  try {
    await page.route("**/api/**", (r) => r.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht gemockt"}' }));
    await stateNamed("uebersicht").mock(page);
    // Zwei Anfragen: die Karte „Monat“ und Buddys Gesicht (design-system-jynde).
    const bodies = [];
    const asked = page.waitForRequest((req) => req.url().includes("/api/BudgetApi/getBudgetMonth") && bodies.push(JSON.parse(req.postData() ?? "null")) === 2);
    await page.goto(`http://127.0.0.1:${port}/#/`, { waitUntil: "load" });
    await asked;
    const today = new Date().toLocaleDateString("en-CA", { timeZone: "Europe/Berlin" });
    assert.deepEqual(bodies, [[`${today.slice(0, 7)}-01`], [`${today.slice(0, 7)}-01`]]);
  } finally {
    await context.close();
  }
});
