// scripts/zuruecktaste.test.mjs
//
// design-system-b4k7r: Bug, der diese Tests nötig machte: Androids Zurücktaste schloss kein Sheet, sie ging im Verlauf
// einen Schritt zurück. Aus den Details im Durchgehen landete man auf der Übersicht.
//
// Nur der Browser zeigt, dass eine Schließen-Anforderung bei `CloseWatcher` ankommt und die oberste Ebene schließt.
// Reihenfolgen, Rang und die Zahl der Watcher zählt `src/Tests/CloseRequestsTests.fs` auf.
//
// Androids Zurücktaste lässt sich im Chromium von Playwright nicht drücken. Esc löst denselben Watcher aus, sofern kein
// Handler die Taste nimmt. `back` hält Esc deshalb vor allen Handlern der Seite an (ohne `preventDefault`): es wirkt nur
// noch auf den Watcher. Ohne Watcher geht `back` wie die Taste im Verlauf zurück.
//
// Ausführen: npm run test:scripts -- scripts/zuruecktaste.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer } from "./screenshot-route.mjs";
import { mockReview, REVIEW_QUEUE, stateNamed } from "./layout-states.mjs";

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

const json = (route, body) => route.fulfill({ contentType: "application/json", body: JSON.stringify(body) });

/// Zählt die lebenden Watcher und hält Esc an, solange `window.backKey` steht.
const trackWatchers = () => {
  const Native = window.CloseWatcher;
  const live = new Set();
  window.watchers = { created: 0, most: 0, live: () => live.size };
  window.CloseWatcher = class extends Native {
    constructor() {
      super();
      live.add(this);
      window.watchers.created += 1;
      window.watchers.most = Math.max(window.watchers.most, live.size);
      this.addEventListener("close", () => live.delete(this));
    }
    destroy() {
      live.delete(this);
      super.destroy();
    }
  };
  window.addEventListener("keydown", (e) => { if (e.key === "Escape" && window.backKey) e.stopImmediatePropagation(); }, true);
};

const HANDY = { viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true };

async function withPage(options, init, run) {
  const context = await browser.newContext(options);
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  const errors = [];
  page.on("pageerror", (e) => errors.push(String(e)));
  await page.addInitScript(init);
  await page.route("**/api/**", (r) => r.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht gemockt"}' }));
  try {
    await run(page, errors);
  } finally {
    await context.close();
  }
}

const go = (page, route) => page.goto(`http://127.0.0.1:${port}/#${route}`, { waitUntil: "load" });
const live = (page) => page.evaluate(() => window.watchers.live());
/// Ein verbrauchter Watcher wird sofort ersetzt, solange eine Ebene gemeldet ist: Ob das Sheet den Druck abbekam, zeigt
/// deshalb die Zahl der angelegten Watcher, nicht die der lebenden.
const created = (page) => page.evaluate(() => window.watchers.created);
const sheet = (page) => page.locator(".bottom-sheet.active");
const closed = (page) => page.waitForFunction(() => !document.querySelector(".bottom-sheet.active") && window.watchers.live() === 0);
const onlyOneWatcher = async (page) => assert.equal(await page.evaluate(() => window.watchers.most), 1, "nie mehr als ein Watcher zugleich");

async function back(page) {
  if ((await live(page)) === 0) {
    await page.goBack();
    return;
  }
  await page.evaluate(() => (window.backKey = true));
  await page.keyboard.press("Escape");
  await page.evaluate(() => (window.backKey = false));
}

/// Von der Übersicht ins Durchgehen, damit im Verlauf eine Seite davor liegt.
async function openReview(page) {
  await stateNamed("uebersicht").mock(page);
  await mockReview(page, [REVIEW_QUEUE.open]);
  await go(page, "/");
  await page.locator('[data-testid="overview-todo-first"]').waitFor();
  await page.evaluate(() => (location.hash = "#/review"));
  await page.locator('[data-testid="review-card"]').waitFor();
}

async function openDetails(page) {
  await page.getByRole("button", { name: "Details" }).locator("visible=true").first().tap();
  await sheet(page).locator('[data-testid="detail-memo-action"]').waitFor();
}

test("[tastatur] Zurück am Handy schließt im Durchgehen erst die Auswahl der Kategorie, dann die Details, auch noch einmal; nach × geht es im Verlauf zurück", async () => {
  await withPage(HANDY, trackWatchers, async (page) => {
    await openReview(page);
    const stillThere = async (when) => {
      await page.locator('[data-testid="review-card"]').getByText("Markt ohne Kategorie").waitFor();
      assert.match(page.url(), /#\/review$/, `${when}: die Route bleibt`);
    };

    await openDetails(page);
    await back(page);
    await closed(page);
    await stillThere("nach dem ersten Schließen");

    await openDetails(page);
    await sheet(page).locator('[data-testid="detail-category"]').tap();
    await sheet(page).getByText("Lebensmittel", { exact: true }).first().waitFor();
    await back(page);
    await sheet(page).locator('[data-testid="detail-memo-action"]').waitFor();
    assert.equal(await sheet(page).getByText("Lebensmittel", { exact: true }).count(), 0, "die Auswahl ist weg, das Detail steht");
    await back(page);
    await closed(page);
    await stillThere("nach Auswahl und Details");

    await openDetails(page);
    await sheet(page).getByRole("button", { name: "Schließen" }).tap();
    await closed(page);
    await back(page);
    await page.waitForURL(/#\/$/);
    await onlyOneWatcher(page);
  });
});

test("[tastatur] Zurück am Handy lässt ein Sheet beim Speichern stehen und trifft es danach wieder", async () => {
  await withPage(HANDY, trackWatchers, async (page) => {
    await openReview(page);
    let release;
    const held = new Promise((resolve) => (release = resolve));
    await page.route("**/api/LedgerApi/setEntryMemo", async (r) => {
      await held;
      await json(r, { Error: "Datenbankfehler" });
    });
    await openDetails(page);
    await sheet(page).locator('[data-testid="detail-memo-action"]').tap();
    const editor = sheet(page).locator('[data-testid="detail-memo-editor"]');
    await editor.locator("textarea").fill("Lampe");
    await page.keyboard.press("Enter");
    await editor.locator('[aria-busy="true"]').waitFor();
    await back(page);
    await back(page);
    assert.equal(await editor.count(), 1, "beim Speichern bleibt das Feld offen");
    assert.equal(await live(page), 1, "der nächste Druck trifft wieder das Sheet");

    release();
    await sheet(page).locator('[data-testid="detail-memo-problem"]').waitFor();
    await back(page);
    await sheet(page).locator('[data-testid="detail-memo-action"]').waitFor();
    await back(page);
    await closed(page);
    assert.match(page.url(), /#\/review$/);
    await onlyOneWatcher(page);
  });
});

test("[tastatur] Zurück am Handy schließt zuerst die Rückfrage über „Neue Buchung“, dann das Sheet; ein Detail aus seiner Route führt mit einem Druck zur Liste", async () => {
  await withPage(HANDY, trackWatchers, async (page) => {
    await stateNamed("kassenbuch-erfassen-panel").mock(page);
    await go(page, "/ledger");
    await page.getByText("Rewe Markt").locator("visible=true").first().waitFor();
    const entry = await page.evaluate(async () => {
      const answer = await fetch("/api/LedgerApi/getLedgerEntriesPage", { method: "POST", body: "[]" });
      return (await answer.json()).Entries[0];
    });
    await page.route("**/api/LedgerApi/getLedgerEntry", (r) => json(r, entry));
    await page.getByTestId("ledger-capture-fab").tap();
    await sheet(page).locator('[data-testid="capture-amount"] input').fill("12,50");
    const jump = () => page.evaluate((id) => (location.hash = `#/ledger/entry/${id}`), entry.Id);
    await jump();
    const question = page.getByTestId("capture-question");
    await question.waitFor();
    await back(page);
    await question.waitFor({ state: "detached" });
    await page.waitForURL(/#\/ledger$/);
    assert.equal(await sheet(page).locator('[data-testid="capture-amount"] input').inputValue(), "12,50", "das Sheet mit der Eingabe bleibt");
    await back(page);
    await closed(page);

    await jump();
    await sheet(page).locator('[data-testid="detail-memo-action"]').waitFor();
    await back(page);
    await page.waitForURL(/#\/ledger$/);
    await closed(page);
    await back(page);
    await page.waitForURL(/#\/ledger$/);
    await page.getByText("Rewe Markt").locator("visible=true").first().waitFor();
    assert.equal(await sheet(page).count(), 0, "kein weiterer Druck öffnet das Detail wieder");
    await onlyOneWatcher(page);
  });
});

test("[tastatur] Zurück am Handy bricht die Rückfrage im Sheet ab und führt im Filter des Kassenbuchs aus der Auswahl erst zu den Filtern", async () => {
  await withPage(HANDY, trackWatchers, async (page) => {
    const target = stateNamed("budget-target");
    await target.mock(page);
    await go(page, "/budget");
    await target.open(page, { width: 412, mobile: true });
    await sheet(page).locator('[data-testid="target-remove"] button').tap();
    const question = sheet(page).getByRole("alertdialog", { name: "Target entfernen?" });
    await question.waitFor();
    await back(page);
    await question.waitFor({ state: "detached" });
    assert.equal(await sheet(page).locator('[data-testid="target-remove"]').count(), 1, "das Sheet steht noch");
    await back(page);
    await closed(page);
    await onlyOneWatcher(page);
  });
  await withPage(HANDY, trackWatchers, async (page) => {
    const filter = stateNamed("kassenbuch-filter-kategorie");
    await filter.mock(page);
    await go(page, "/ledger");
    await filter.open(page, { width: 412, mobile: true });
    await back(page);
    await sheet(page).locator('[data-testid="ledger-filter-sheet"]').waitFor();
    await back(page);
    await closed(page);
  });
});

test("[tastatur] Zurück am Handy schließt auch das Sheet „Minus ausgleichen“, das nach dem Laden ohne Tipp aufgeht", async () => {
  await withPage(HANDY, trackWatchers, async (page) => {
    await stateNamed("uebersicht-zu-tun-minus").mock(page);
    // Vom Skript gedrückt, nicht getippt: ohne Nutzeraktion fasst der Browser Watcher zusammen.
    await go(page, "/");
    await page.locator('[data-testid="overview-todo-first"]').getByRole("button", { name: "Ausgleichen" }).evaluate((el) => el.click());
    await sheet(page).locator('[data-testid="budget-balance"]').waitFor();
    await back(page);
    await closed(page);
    assert.match(page.url(), /#\/budget$/);
    await onlyOneWatcher(page);
  });
});

test("[tastatur] Esc an einer Tastatur schließt unter 1024 px genau eine Ebene, ab 1024 px entsteht kein Watcher", async () => {
  await withPage(HANDY, trackWatchers, async (page) => {
    await openReview(page);
    await openDetails(page);
    // Jede Auswahl nimmt Esc selbst und führt ins Detail zurück; der Browser darf das Sheet nicht zusätzlich schließen.
    for (const [open, inside] of [
      ["detail-memo-action", '[data-testid="detail-memo-editor"] textarea'],
      ["detail-category", 'input[role="combobox"]'],
      ["detail-payee-arrow", '[data-testid="payee-picker-search"] input'],
    ]) {
      await sheet(page).locator(`[data-testid="${open}"]`).tap();
      await sheet(page).locator(inside).focus();
      const before = await created(page);
      await page.keyboard.press("Escape");
      await sheet(page).locator(inside).waitFor({ state: "detached" });
      await sheet(page).locator('[data-testid="detail-memo-action"]').waitFor();
      assert.equal(await created(page), before, `${open}: der Druck kam nicht zugleich beim Sheet an`);
    }
    await page.keyboard.press("Escape");
    await closed(page);
    assert.match(page.url(), /#\/review$/);
  });
  await withPage(HANDY, trackWatchers, async (page) => {
    const money = stateNamed("budget-geld-zuweisen");
    await money.mock(page);
    await go(page, "/budget");
    await money.open(page, { width: 412, mobile: true });
    const field = sheet(page).locator('[data-testid="assign-field"] input');
    await field.fill("7");
    const before = await created(page);
    await page.keyboard.press("Escape");
    await page.waitForFunction(() => !document.activeElement?.closest('[data-testid="assign-field"]'));
    assert.equal(await created(page), before, "Esc verwirft die Eingabe, das Sheet bleibt");
    assert.equal(await sheet(page).count(), 1);
  });
  await withPage({ viewport: { width: 1024, height: 900 } }, trackWatchers, async (page) => {
    await openReview(page);
    await page.locator('[data-testid="review-payee"]').first().click();
    await page.locator('[data-layer="dialog"]').waitFor();
    assert.equal(await page.evaluate(() => window.watchers.created), 0, "kein Watcher");
    // Wird das Fenster schmaler oder das Tablet gedreht, gilt die Regel für die schon offene Ebene.
    await page.setViewportSize({ width: 800, height: 900 });
    await page.waitForFunction(() => window.watchers.live() === 1);
    await page.setViewportSize({ width: 1024, height: 900 });
    await page.waitForFunction(() => window.watchers.live() === 0);
  });
});

// Verifier-Fund zu design-system-b4k7r: Das Kassenbuch hört Esc am Dokument und nahm jede Taste, auch über Sheets, die
// seine Kette nicht kennt. Sie blieben offen.
test("[tastatur] Esc an einer Tastatur schließt im Kassenbuch unter 1024 px „Konto“ und „Abrufen“", async () => {
  await withPage(HANDY, trackWatchers, async (page) => {
    await stateNamed("kassenbuch-erfassen-panel").mock(page);
    await go(page, "/ledger");
    await page.getByText("Rewe Markt").locator("visible=true").first().waitFor();
    for (const [title, trigger] of [
      ["Konto", page.getByTestId("ledger-account-field")],
      ["Abrufen", page.getByRole("button", { name: "Abrufen" })],
    ]) {
      await trigger.locator("visible=true").first().tap();
      await sheet(page).getByRole("heading", { name: title, exact: true }).waitFor();
      await page.keyboard.press("Escape");
      await closed(page).catch(() => assert.fail(`${title}: ein Esc schließt das Sheet`));
      assert.match(page.url(), /#\/ledger$/);
    }
  });
});

test("[fable] Ohne CloseWatcher im Browser schließt × das Sheet, und Zurück geht wie bisher im Verlauf zurück, ohne Fehler in der Konsole", async () => {
  await withPage(HANDY, () => { delete window.CloseWatcher; }, async (page, errors) => {
    // Meldungen des Browsers zur Testumgebung zählen nicht: 500er der nicht gemockten Aufrufe und der Service Worker, den es
    // nur im Build gibt.
    const fromSetup = (text) => text.startsWith("Failed to load resource") || text.includes("(404) was received when fetching the script");
    page.on("console", (m) => { if (m.type() === "error" && !fromSetup(m.text())) errors.push(m.text()); });
    await openReview(page);
    await openDetails(page);
    await sheet(page).getByRole("button", { name: "Schließen" }).tap();
    await page.waitForFunction(() => !document.querySelector(".bottom-sheet.active"));
    await openDetails(page);
    await page.goBack();
    await page.waitForURL(/#\/$/);
    assert.deepEqual(errors, []);
  });
});
