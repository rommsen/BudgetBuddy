// scripts/steckbrief-verzahnt.test.mjs
//
// factsheets-zpdet: Steckbriefe verzahnt mit Budget und Kassenbuch. Der eine Happy Path am Handy (412 px, Touch): im
// Budget das Kategorie-Detail öffnen, über die Zeile zum Steckbrief, von dort zu den Buchungen der Kategorie, dann einmal
// über den Knopf „‹ Steckbriefe“ und einmal über die Zurück-Geste (Browser-Zurück) bis ins Budget mit offenem Detail.
// Dazu das Rollen zum Sammeltopf, das nur der Browser sieht. Welche Zeile, welcher Termintext, welches Ziel und der
// Stapel des Rückwegs prüft .NET (`FactsheetsLinkingTests.fs`), den Sprung beim Nachladen der Sweep (`budget-buchungen`).
// Die API ist gemockt, Anbieter erfunden.
//
// Ausführen: npm run test:scripts -- scripts/steckbrief-verzahnt.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer } from "./screenshot-route.mjs";
import { stateNamed } from "./layout-states.mjs";
import { cancelByIn, factsheetOn, PERSONS } from "./factsheet-fixture.mjs";

const json = (route, body) => route.fulfill({ contentType: "application/json", body: JSON.stringify(body) });
const guid = (n) => `00000000-0000-0000-0000-${String(n).padStart(12, "0")}`;
/// „Essen“ im Budget der Layout-Zustände.
const ESSEN = guid(1);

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

/// Budget und Kassenbuch wie im Sweep, dazu die Steckbriefe `factsheets`.
async function mockAll(page, factsheets) {
  await page.route("**/api/**", (r) => r.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht gemockt"}' }));
  await stateNamed("kassenbuch").mock(page);
  await stateNamed("budget").mock(page);
  await page.route("**/api/FactsheetApi/getFactsheetOverview", (r) =>
    json(r, { Ok: { Factsheets: factsheets, CategoriesWithoutFactsheet: [], NoFactsheetNeeded: [] } })
  );
  await page.route("**/api/FactsheetApi/getPersons", (r) => json(r, { Ok: PERSONS }));
}

const mobileContext = () => browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
const essenRow = (page) =>
  page.locator('[data-testid="budget-category-row"]:visible').filter({ has: page.getByText("Essen", { exact: true }) });

test("[flow:steckbrief-verzahnt] Vom Budget zum Steckbrief, zu den Buchungen und zweimal zurück ins Budget", async () => {
  const context = await mobileContext();
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  try {
    await mockAll(page, [
      factsheetOn(1, ESSEN, { category: "Essen", group: "Alltag", kind: "Insurance", provider: "Lindwurm Versicherung", deadline: cancelByIn(16, 3) }),
    ]);
    await page.goto(`http://127.0.0.1:${port}/#/budget`, { waitUntil: "load" });
    await essenRow(page).first().tap();
    const sheet = page.locator(".bottom-sheet.fixed-height.active");
    const row = sheet.locator('[data-testid="inspector-factsheet"]');
    await row.waitFor();
    assert.match(await row.innerText(), /Lindwurm Versicherung/);
    await row.tap();

    await page.waitForURL(/#\/steckbriefe$/);
    const detail = page.locator('[data-testid="factsheet-detail"]').filter({ visible: true });
    await detail.waitFor();
    await detail.locator('[data-testid="factsheet-jump-entries"]').tap();

    await page.waitForURL(/#\/ledger$/);
    const back = page.locator('[data-testid="jump-back"] [data-testid="page-back"]');
    await back.waitFor();
    assert.equal((await back.innerText()).trim(), "Steckbriefe", "‹ Steckbriefe im Kassenbuch");
    assert.equal(await back.getAttribute("aria-label"), "Zurück zu den Steckbriefen");
    await back.tap();

    // Zurück steht der Steckbrief wieder gewählt; das Sheet deckt den Knopf, zurück geht es mit der Geste.
    await page.waitForURL(/#\/steckbriefe$/);
    await detail.waitFor();
    assert.equal((await back.innerText()).trim(), "Budget", "‹ Budget auf der Seite Steckbriefe");
    await page.goBack();

    await page.waitForURL(/#\/budget$/);
    await sheet.locator('[data-testid="inspector-factsheet"]').waitFor();
    assert.equal(await page.locator('[data-testid="jump-back"]').count(), 0, "am Ausgangspunkt kein Knopf");
  } finally {
    await context.close();
  }
});

test("[scroll] Mehrere Steckbriefe: die Übersicht rollt zum Sammeltopf der Kategorie", async () => {
  const context = await mobileContext();
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  try {
    // Zwölf einzelne Steckbriefe in Gruppen vor „Essen“, damit der Sammeltopf unter dem Bild liegt.
    const singles = Array.from({ length: 12 }, (_, i) =>
      factsheetOn(10 + i, guid(500 + i), { category: `Vertrag ${i + 1}`, group: `Gruppe ${String.fromCharCode(65 + i)}`, kind: "Subscription", provider: `Anbieter ${i + 1}` })
    );
    const pot = ["Wellenfunk Mobil", "Funkfeld"].map((provider, i) =>
      factsheetOn(30 + i, ESSEN, { category: "Essen", group: "Zuletzt", kind: "OtherContract", provider, onCategory: 2 })
    );
    await mockAll(page, [...singles, ...pot]);
    await page.goto(`http://127.0.0.1:${port}/#/budget`, { waitUntil: "load" });
    await essenRow(page).first().tap();
    const row = page.locator('.bottom-sheet.fixed-height.active [data-testid="inspector-factsheets"]');
    await row.waitFor();
    assert.match(await row.innerText(), /2 Steckbriefe: Wellenfunk Mobil, Funkfeld/);
    await row.tap();

    await page.waitForURL(/#\/steckbriefe$/);
    // Gezielt der Topf von „Essen“; die Hervorhebung selbst prüft `FactsheetsLinkingTests.fs` (`HighlightPot`).
    const potSelector = `[data-testid="factsheet-pot-target"][data-category="${ESSEN}"]`;
    await page.locator(potSelector).waitFor();
    await page.waitForFunction((selector) => {
      const el = document.querySelector(selector);
      if (!el) return false;
      const r = el.getBoundingClientRect();
      return r.top >= 0 && r.bottom <= window.innerHeight;
    }, potSelector);
    assert.ok((await page.evaluate(() => window.scrollY)) > 0, "die Seite ist gerollt");
  } finally {
    await context.close();
  }
});
