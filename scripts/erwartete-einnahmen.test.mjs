// scripts/erwartete-einnahmen.test.mjs
//
// budgeting-sctz7: erwartete Einnahmen hinterlegen. Hier steht nur, was der Browser allein zeigt: der Happy Path am Handy aus
// einer Buchung, der Wechsel zwischen Name und Betrag ohne Verlust des Fokus (die Tastatur bleibt offen), wohin der Fokus
// in der Karte der Einstellungen geht, wenn sein Element verschwindet, am Handy samt Lage des Formulars im Bild, und dass die
// Karte nach dem Sprung aus „Minus ausgleichen“ im Bild steht (budgeting-wht0m). Vorbelegung, Fehler, Stand und Sperren prüfen die
// .NET-Tests (`src/Tests/ExpectedIncomeTests.fs`, `src/Tests/SettingsExpectedIncomesTests.fs`), das Layout der Sweep
// (Zustände `einstellungen`, `einstellungen-fehler`, `kassenbuch-detail`).
//
// Ausführen: npm run test:scripts -- scripts/erwartete-einnahmen.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer } from "./screenshot-route.mjs";
import { mockLedger, stateNamed } from "./layout-states.mjs";
import { settle } from "./layout-invariants.mjs";
import { buildAccountsFixture, buildEntryFixture, entriesPage } from "./ledger-filter-bar.mjs";
import { EXPECTED_INCOMES, expectedIncome, INCOME_CANDIDATES, mockExpectedIncomes } from "./expected-income-fixture.mjs";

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
const sheet = (page) => page.locator(".bottom-sheet.active");

/// Öffnet eine Seite mit gemockter API; was `mock` nicht beantwortet, scheitert.
const withPage = async (options, mock, run) => {
  const context = await browser.newContext(options);
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  try {
    await page.route("**/api/**", (r) => r.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht gemockt"}' }));
    await mock(page);
    await run(page);
  } finally {
    await context.close();
  }
};
const HANDY = { viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true };

const BOOKING = buildEntryFixture(buildAccountsFixture(3).DefaultAccountId, 1, {
  Date: "2026-12-12T00:00:00", Amount: { Amount: 487.5, Currency: "EUR" }, Payee: "Familienkasse", CategoryName: "Zu verteilen",
});
const mockBooking = async (page) => {
  await mockLedger(page);
  await page.route("**/api/LedgerApi/getLedgerEntriesPage", (r) => json(r, entriesPage([BOOKING])));
};
/// Öffnet am Handy das Formular an der Buchung und gibt es zurück.
const openFromBooking = async (page) => {
  await page.goto(`http://127.0.0.1:${port}/#/ledger`, { waitUntil: "load" });
  const row = page.getByText("Familienkasse", { exact: true }).locator("visible=true").first();
  await row.waitFor();
  await settle(page);
  await row.tap();
  await sheet(page).getByText("Jeden Monat erwarten", { exact: true }).tap();
  const form = sheet(page).getByTestId("settings-expected-form");
  await form.waitFor();
  return form;
};

test("[flow:erwartete-einnahme] Am Handy an einem Eingang „Jeden Monat erwarten“ wählen, die Vorbelegung anpassen und speichern, danach heißt die Zeile „Wird jeden Monat erwartet“", async () => {
  await withPage(HANDY, mockBooking, async (page) => {
    const saved = [];
    await page.route("**/api/BudgetApi/saveExpectedIncome", async (r) => {
      saved.push(JSON.parse(r.request().postData())[0]);
      await mockExpectedIncomes(page, { incomes: [expectedIncome(1, "Kindergeld", 487.5, 20, "Familienkasse")] });
      await json(r, { Ok: null });
    });
    const form = await openFromBooking(page);
    assert.equal(await page.locator(".bottom-sheet.active").count(), 1, "das Formular ersetzt den Inhalt des Sheets");
    await sheet(page).getByText("Familienkasse, 12. Dezember", { exact: true }).waitFor();
    assert.equal(await form.getByLabel("Name", { exact: true }).inputValue(), "Familienkasse", "Name");
    assert.equal(await form.getByLabel("Betrag", { exact: true }).inputValue(), "487,50", "Betrag");
    assert.equal(await form.getByLabel("Betrag", { exact: true }).getAttribute("inputmode"), "decimal", "Zifferntastatur");
    assert.equal(await form.getByLabel("Kommt bis zum", { exact: true }).inputValue(), "17", "fünf Tage später");
    await form.getByText("Zuletzt am 12.", { exact: true }).waitFor();

    await form.getByLabel("Name", { exact: true }).fill("Kindergeld");
    await form.getByLabel("Kommt bis zum", { exact: true }).selectOption("20");
    await form.getByRole("button", { name: "Speichern", exact: true }).tap();
    // Zurück im Detail derselben Buchung.
    await sheet(page).getByText("Wird jeden Monat erwartet", { exact: true }).waitFor();
    await sheet(page).locator(".sheet-header h3").getByText("Familienkasse", { exact: true }).waitFor();
    assert.equal(saved.length, 1, "ein Aufruf");
    const [{ Target, Name, Amount, LatestDay }] = saved;
    assert.equal(Target.NewExpectedIncome[1], "Familienkasse", "Payee");
    assert.match(Target.NewExpectedIncome[0], /^[0-9a-f-]{36}$/, "Id aus dem Client");
    assert.deepEqual([Name, Number(Amount.Amount), LatestDay], ["Kindergeld", 487.5, 20], "die angepassten Werte");
  });
});

// Verliert der Fokus zwischendurch jedes Feld, klappt die Tastatur am Handy zu: `relatedTarget` ist dann leer.
test("[fokus] Am Handy geht der Fokus zwischen Name und Betrag direkt von Feld zu Feld, per Tipp und mit „Weiter“, und Tippen baut die Felder nicht neu", async () => {
  await withPage(HANDY, mockBooking, async (page) => {
    const form = await openFromBooking(page);
    const name = form.getByLabel("Name", { exact: true });
    const amount = form.getByLabel("Betrag", { exact: true });
    await page.evaluate(() => {
      window.left = [];
      window.fields = ["erwartet-name", "erwartet-betrag"].map((id) => document.getElementById(id));
      document.addEventListener("focusout", (e) => window.left.push([e.target.id, e.relatedTarget?.id ?? null]));
    });
    await name.tap();
    await name.pressSequentially("X");
    await amount.tap();
    await amount.pressSequentially("1");
    await name.tap();
    await page.keyboard.press("Enter");
    assert.equal(await amount.evaluate((el) => el === document.activeElement), true, "„Weiter“ geht zum Betrag");
    assert.deepEqual(
      await page.evaluate(() => window.left),
      [["erwartet-name", "erwartet-betrag"], ["erwartet-betrag", "erwartet-name"], ["erwartet-name", "erwartet-betrag"]],
      "nie ohne Feld",
    );
    assert.equal(await page.evaluate(() => window.fields.every((el) => el.isConnected)), true, "dieselben Felder");
  });
});

test("[fokus] In der Karte „Erwartete Einnahmen“ geht der Fokus nach Auswahl, Formular und Entfernen an die passende Stelle", async () => {
  const mock = async (page) => {
    await stateNamed("einstellungen").mock(page);
    await mockExpectedIncomes(page, { incomes: EXPECTED_INCOMES.slice(0, 2), candidates: INCOME_CANDIDATES });
    await page.route("**/api/BudgetApi/removeExpectedIncome", (r) => json(r, { Ok: null }));
  };
  await withPage({ viewport: { width: 1280, height: 900 }, reducedMotion: "reduce" }, mock, async (page) => {
    await page.goto(`http://127.0.0.1:${port}/#/settings`, { waitUntil: "load" });
    const card = page.getByTestId("settings-expected-card");
    const button = (name) => card.getByRole("button", { name, exact: true });
    // `:focus` im Locator: er sucht bei jedem Versuch neu, ein Element kann beim Neuzeichnen ein anderes werden.
    const focused = (locator, where) =>
      locator.and(page.locator(":focus")).waitFor({ timeout: 5000 }).catch(async () => {
        assert.fail(`${where}: Fokus auf ${await page.evaluate(() => document.activeElement?.outerHTML.slice(0, 160))}`);
      });

    // Nach jedem Schritt kommt das erste Bild vor dem Zeichnen, wie auf einem langsamen Gerät. Dort stand der Fokus sonst auf
    // „Abbrechen“, weil die Eingänge noch fehlten, oder nach dem Entfernen nirgends (Review budgeting-wht0m).
    await page.evaluate(() => {
      const nextFrame = window.requestAnimationFrame.bind(window);
      let searching = false;
      const search = (run) => (now) => {
        searching = true;
        try { run(now); } finally { searching = false; }
      };
      // Nur der erste Versuch kommt zu früh, das Weitersuchen läuft über echte Bilder.
      window.requestAnimationFrame = (run) => {
        if (!String(run).includes("activeElement")) return nextFrame(run);
        if (searching) return nextFrame(search(run));
        queueMicrotask(() => search(run)(performance.now()));
        return 0;
      };
    });
    await button("Einnahme hinzufügen").click();
    await focused(card.getByTestId("settings-expected-pick").first(), "erster Eingang");
    await card.getByText("Beispiel GmbH", { exact: true }).click();
    await focused(card.getByLabel("Name", { exact: true }), "Name am PC");
    await button("Abbrechen").click();
    await focused(button("Einnahme hinzufügen"), "nach dem Abbrechen");
    await button("Kindergeld bearbeiten").click();
    await button("Abbrechen").click();
    await focused(button("Kindergeld bearbeiten"), "nach dem Bearbeiten");
    await button("Untermiete entfernen").click();
    await focused(button("Kindergeld entfernen"), "nächste Zeile");
    await button("Kindergeld entfernen").click();
    await focused(button("Einnahme hinzufügen"), "ohne Zeilen");
  });

  // Am Handy ersetzt das kurze Formular eine lange Auswahl: ohne Fokus auf der Überschrift stand es über dem Bild.
  const many = Array.from({ length: 14 }, (_, i) => ({ ...INCOME_CANDIDATES[0], Payee: `Beispiel ${i + 1}` }));
  const longChoice = async (page) => {
    await stateNamed("einstellungen").mock(page);
    await mockExpectedIncomes(page, { candidates: many });
  };
  await withPage({ ...HANDY, viewport: { width: 412, height: 780 }, reducedMotion: "reduce" }, longChoice, async (page) => {
    await page.goto(`http://127.0.0.1:${port}/#/settings`, { waitUntil: "load" });
    const card = page.getByTestId("settings-expected-card");
    await card.getByRole("button", { name: "Einnahme hinzufügen", exact: true }).tap();
    await card.getByText("Beispiel 14", { exact: true }).tap();
    const title = card.getByRole("heading", { name: "Jeden Monat erwarten" });
    await title.and(page.locator(":focus")).waitFor({ timeout: 5000 });
    // Die Seite rollt weich, das sieht `settle` nicht: warten, bis die Überschrift im Bild steht.
    const inView = (el) => { const { top, bottom } = el.getBoundingClientRect(); return top >= 0 && bottom <= innerHeight; };
    const heading = await title.elementHandle();
    await page.waitForFunction(inView, heading, { timeout: 5000 }).catch(async () => {
      assert.fail(`Überschrift des Formulars bei ${Math.round(await title.evaluate((el) => el.getBoundingClientRect().top))} px statt im Bild`);
    });
  });
});

// budgeting-wht0m: die Karte steht weit unten auf der Seite und lädt nach dem Sprung noch.
test("[scroll] Aus „Minus ausgleichen“ steht die Karte „Erwartete Einnahmen“ im Bild, mit den letzten Eingängen", async () => {
  const mock = async (page) => {
    await stateNamed("budget-ausgleichen").mock(page);
    await stateNamed("einstellungen").mock(page);
    await mockExpectedIncomes(page, { incomes: EXPECTED_INCOMES, candidates: INCOME_CANDIDATES });
  };
  for (const options of [HANDY, { viewport: { width: 1280, height: 900 } }]) {
    await withPage(options, mock, async (page) => {
      const where = `${options.viewport.width} px`;
      await page.goto(`http://127.0.0.1:${port}/#/budget`, { waitUntil: "load" });
      await page.locator('[data-testid="budget-to-be-budgeted"]:visible').click();
      await page.locator('[data-testid="balance-expected-link"]:visible').click();
      const card = page.getByTestId("settings-expected-card");
      await card.getByTestId("settings-expected-pick").first().waitFor();
      const handle = await card.elementHandle();
      // Die Seite rollt weich, das sieht `settle` nicht: warten, bis die Karte oben im Bild steht.
      const atTop = (el) => { const { top } = el.getBoundingClientRect(); return top >= 0 && top <= innerHeight / 2; };
      await page.waitForFunction(atTop, handle, { timeout: 5000 }).catch(async () => {
        assert.fail(`${where}: Karte bei ${Math.round(await handle.evaluate((el) => el.getBoundingClientRect().top))} px statt oben im Bild`);
      });
    });
  }
});
