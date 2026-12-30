// scripts/ledger-filter-bar.test.mjs
//
// Die Filterleiste des Kassenbuchs im echten Fable-Client gegen gemockte Antworten
// (`scripts/ledger-filter-bar.mjs`). Hier steht nur, was der Browser allein messen kann: die Datumsrechnung im
// Fable-Kompilat und der native Kalender am PC. Den Weg am Handy (Filter-Sheet, Übernehmen, „n zeigen“, Chip mit „×“,
// ledger-d9z3n) geht der Layout-Sweep (`openFilteredOut` und Zustand kassenbuch-handy-gescrollt in
// `scripts/layout-states.mjs`), Entwurf und Anfrage `LedgerHandyFilterTests.fs`; den eigenen Flow gibt es seit
// infrastructure-b2d9t nicht mehr.
// Sheet am Handy, Feldschrift und die sticky Leiste prüft der Layout-Sweep (`scripts/layout-states.mjs`,
// Zustände kassenbuch, kassenbuch-filter-*, kassenbuch-spiegel-*, kassenbuch-gefiltert). Entwurf,
// Übernehmen, Sperren, Summenzeile, Leerzustand und Chip-Reihenfolge prüft `dotnet test`
// (`LedgerPageTests.fs`, `LedgerViewTests.fs`, `LedgerReviewStateTests.fs`).

import { test, before, after, beforeEach } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer, waitForPageLoaded, pollUntil } from "./screenshot-route.mjs";
import {
  buildAccountsFixture,
  buildBalancesFixture,
  mockFilterBarApi,
} from "./ledger-filter-bar.mjs";

let frontend;
let frontendPort;
let browser;
let page;

/// Öffnet das Kassenbuch in einem frischen Kontext gegen die Filterleisten-Mocks.
async function openLedger(viewport, options = {}) {
  const accountsFixture = buildAccountsFixture(2);
  const balancesFixture = buildBalancesFixture(accountsFixture.Accounts);
  const context = await browser.newContext({ viewport, ...options });
  const target = await context.newPage();
  target.setDefaultTimeout(15000);
  await target.route("**/api/**", (route) =>
    route.fulfill({ status: 500, contentType: "application/json", body: '{"error":"not mocked in this test"}' })
  );
  await mockFilterBarApi(target, {
    accountsFixture,
    balancesFixture,
  });
  await target.goto(`http://127.0.0.1:${frontendPort}/#/ledger`, { waitUntil: "load" });
  await waitForPageLoaded(target, "/ledger");
  return { context, page: target };
}

before(async () => {
  frontendPort = await getFreePort();
  frontend = await startFrontend(frontendPort, undefined);
  browser = await chromium.launch();
  ({ page } = await openLedger({ width: 1440, height: 900 }));
});

after(async () => {
  if (browser) await browser.close();
  await stopServer(frontend, frontendPort);
});

// Wartet, bis ein Textfeld den erwarteten Wert zeigt (React rendert nach dem Klick nach).
async function waitForValue(locator, expected) {
  await locator.page().waitForFunction(
    ([el, value]) => el.value === value,
    [await locator.elementHandle(), expected]
  );
}

const categoryChip = () => page.getByRole("button", { name: /^Kategorie/ }).first();
// `.shadow-2xl`: die einzige Klasse aus `FilterPopover.view`, die auf der Seite sonst nirgends vorkommt.
const popover = () => page.locator(".shadow-2xl");

// Jeder Testfall startet ohne Filter und ohne offene Chrome.
beforeEach(async () => {
  // `.first()`: ohne Treffer steht derselbe Knopf auch im leeren Zustand der Liste.
  const clearAll = page.getByRole("button", { name: "Filter löschen" }).first();
  if (await clearAll.count()) await clearAll.click();
  if (await popover().count()) await page.getByRole("heading", { name: "Kassenbuch" }).click();
  await popover().waitFor({ state: "detached" });
});

// Datum und ISO-Text laufen hier durch das Fable-Kompilat, unter .NET rechnet eine andere Laufzeit.
test("[fable] PC: Zeitraum mit Schnellwahl, ungültigem Datum und Eingabe geht als ISO-Datum an den Server und kommt deutsch zurück", async () => {
  const queries = [];
  const spy = (route) => {
    queries.push(route.request().postDataJSON()[0]);
    route.fallback();
  };
  await page.route("**/api/LedgerApi/getLedgerEntriesPage", spy);
  try {
    await page.getByRole("button", { name: /^Zeitraum/ }).first().click();
    const dateInputs = popover().getByPlaceholder("TT.MM.JJJJ");
    await popover().getByRole("button", { name: "Dieser Monat" }).click();
    await page.waitForFunction(() => /^01\.\d\d\.\d{4}$/.test(document.querySelector('.shadow-2xl input[placeholder="TT.MM.JJJJ"]')?.value ?? ""));

    await dateInputs.nth(0).fill("31.02.2026");
    assert.ok(await popover().getByText("Datum als TT.MM.JJJJ").isVisible(), "der Hinweis steht da");
    assert.ok(await popover().getByRole("button", { name: "Übernehmen" }).isDisabled(), "Übernehmen ist gesperrt");
    assert.equal(await dateInputs.nth(0).inputValue(), "31.02.2026", "der Text bleibt beim Tippen stehen");

    await popover().getByRole("button", { name: "Zurücksetzen" }).click();
    await waitForValue(dateInputs.nth(0), "");
    await dateInputs.nth(0).fill("01.10.2026");
    await dateInputs.nth(1).fill("15.10.2026");
    await popover().getByRole("button", { name: "Übernehmen" }).click();
    await popover().waitFor({ state: "detached" });

    await pollUntil(() => queries.some((q) => q.DateFrom));
    const filtered = queries.find((q) => q.DateFrom);
    assert.ok(filtered, "die Liste wird mit Zeitraum nachgeladen");
    assert.match(filtered.DateFrom, /^2026-10-01/, `Von: ${filtered.DateFrom}`);
    assert.match(filtered.DateTo, /^2026-10-15/, `Bis: ${filtered.DateTo}`);

    await page.getByRole("button", { name: /^Zeitraum/ }).first().click();
    await waitForValue(popover().getByPlaceholder("TT.MM.JJJJ").nth(0), "01.10.2026");
    await waitForValue(popover().getByPlaceholder("TT.MM.JJJJ").nth(1), "15.10.2026");
    await page.keyboard.press("Escape");
  } finally {
    await page.unroute("**/api/LedgerApi/getLedgerEntriesPage", spy);
  }
});

// design-system-wvcej: die ganze Zeile hebt sich unter der Maus, vorher schaltete nur ein Klick auf Kästchen oder Name.
test("[layout] PC: in der Mehrfachauswahl der Kategorien ist die ganze Zeile Trefferfläche, jeder Klick schaltet genau einmal", async () => {
  await categoryChip().click();
  const row = popover().locator('[role="option"]', { hasText: "Lebensmittel" }).first();
  const expectChecked = (value) => popover().locator(`[role="option"][aria-selected="${value}"]`, { hasText: "Lebensmittel" }).waitFor({ timeout: 5000 });
  await expectChecked("false");
  await row.getByText("120,50").click();
  await expectChecked("true");
  await row.getByText("Lebensmittel").click();
  await expectChecked("false");
  await row.locator(".toggle-track").click();
  await expectChecked("true");
  await popover().getByRole("button", { name: "Zurücksetzen" }).click();
  await page.keyboard.press("Escape");
});

test("[fokus] Der Kalender-Knopf wirft keinen Konsolenfehler und lässt das Textfeld bedienbar (m7z9q)", async () => {
  const errors = [];
  const onConsole = (m) => { if (m.type() === "error") errors.push(m.text()); };
  const onPageError = (e) => errors.push(String(e));
  page.on("console", onConsole);
  page.on("pageerror", onPageError);

  await page.getByRole("button", { name: /^Zeitraum/ }).first().click();
  await popover().getByRole("button", { name: "Von: Kalender öffnen" }).click();
  await page.keyboard.press("Escape");
  const von = popover().getByPlaceholder("TT.MM.JJJJ").nth(0);
  await von.fill("03.04.2026");
  assert.equal(await von.inputValue(), "03.04.2026", "Das Textfeld bleibt bedienbar");

  page.off("console", onConsole);
  page.off("pageerror", onPageError);
  const relevant = errors.filter((e) => !/not mocked in this test|Failed to load resource/.test(e));
  assert.deepEqual(relevant, [], "Kein Konsolenfehler");
  await page.keyboard.press("Escape");
});
