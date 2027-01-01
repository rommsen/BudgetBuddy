// Zustände zum Vergleich Skizze gegen BB (infrastructure-xwkss): npm run skizze:vergleich -- budgeting-wht0m [<ansicht>]
//
// Die sechs Ansichten aus budgeting-sctz7 (hinterlegen und erkennen). Die übrigen sieben (Übersicht, Budget-Kopf, „Minus
// ausgleichen“, „Targets anwenden“) ergänzt budgeting-wht0m.
//   - einstellungen*: gemessen wird nur unter der Karte „Erwartete Einnahmen“; die Einstellungen haben weitere Karten mit
//     `data-testid`.
//   - buchung*: ein Eingang im Kassenbuch, unter 1024 px im Sheet, darüber im Panel. Die Skizze trägt nur an den Stellen der
//     Task `data-testid`, der Rest ist die heutige Seite und verliert in BB seine Kennungen vor dem Messen.

import { mockLedger, stateNamed } from "../../../scripts/layout-states.mjs";
import { buildAccountsFixture, buildEntryFixture, entriesPage } from "../../../scripts/ledger-filter-bar.mjs";
import { EXPECTED_INCOMES, INCOME_CANDIDATES, mockExpectedIncomes } from "../../../scripts/expected-income-fixture.mjs";

/// Der Ruhezustand der Skizze: ohne Zeiger, und ohne den Fokus, den BB beim Öffnen am PC in „Name“ setzt (Rand im Akzent).
const atRest = async (page) => {
  await page.mouse.move(0, 0);
  await page.evaluate(() => document.activeElement?.blur());
  await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== "running"));
};

const CARD = '[data-testid="settings-expected-card"]';

const card = (stored, open) => ({
  route: "/settings",
  mock: async (page) => {
    await stateNamed("einstellungen").mock(page);
    await mockExpectedIncomes(page, { incomes: stored, candidates: INCOME_CANDIDATES });
  },
  open: async (page) => {
    await open(page.locator(CARD));
    await atRest(page);
  },
  wurzel: CARD,
});

const BOOKING = buildEntryFixture(buildAccountsFixture(3).DefaultAccountId, 1, {
  Date: "2026-12-12T00:00:00", Amount: { Amount: 500, Currency: "EUR" }, Payee: "Familienkasse", CategoryName: "Zu verteilen",
});

const booking = (sketched, open) => ({
  route: "/ledger",
  // Die Skizze trägt die Panelbreite von 1440 px fest, in BB ist das Panel bei 1024 bis 1439 px schmaler: der Satz zu Payee
  // und Gehalt bricht dort auf eine Zeile mehr um.
  ausnahmen: { "settings-expected-form": { hoehe: "Satz bricht im schmaleren Panel einmal mehr um" } },
  mock: async (page) => {
    await mockLedger(page);
    await page.route("**/api/LedgerApi/getLedgerEntriesPage", (r) =>
      r.fulfill({ contentType: "application/json", body: JSON.stringify(entriesPage([BOOKING])) }),
    );
  },
  open: async (page) => {
    await page.getByText("Familienkasse", { exact: true }).filter({ visible: true }).first().click();
    const row = page.getByTestId("detail-expected").filter({ visible: true }).first();
    await row.waitFor();
    // Die Historie lädt nach dem Öffnen nach und brächte ihre Kennung nach dem Entfernen unten mit.
    await page.getByTestId("history-empty").first().waitFor({ state: "attached" });
    await open(page, row);
    await atRest(page);
    await page.evaluate((ids) => {
      for (const el of document.querySelectorAll("[data-testid]")) {
        if (!ids.includes(el.getAttribute("data-testid"))) el.removeAttribute("data-testid");
      }
    }, sketched);
  },
});

const FORM = ["settings-expected-form", "settings-expected-name", "settings-expected-amount", "settings-expected-day", "settings-expected-payee"];

export default {
  buchung: booking(["detail-expected", "detail-expected-arrow"], async () => {}),
  "buchung-formular": booking(FORM, async (page, row) => {
    await row.click();
    await page.getByTestId("settings-expected-form").filter({ visible: true }).first().waitFor();
  }),
  einstellungen: {
    ...card(EXPECTED_INCOMES, (c) => c.getByTestId("settings-expected-row").nth(2).waitFor()),
    // Abweichung aus dem Review: unter 412 px steht die Marke in einer eigenen Zeile, sonst wäre der Tag abgeschnitten.
    ausnahmen: Object.fromEntries(
      ["settings-expected-row", "settings-expected-card"].map((id) => [id, { hoehe: "Marke unter 412 px in eigener Zeile" }]),
    ),
  },
  "einstellungen-leer": card([], (c) => c.getByTestId("settings-expected-empty").waitFor()),
  "einstellungen-auswahl": card([], async (c) => {
    await c.getByRole("button", { name: "Einnahme hinzufügen" }).click();
    await c.getByTestId("settings-expected-pick").nth(2).waitFor();
  }),
  "einstellungen-formular": card(EXPECTED_INCOMES, async (c) => {
    await c.getByRole("button", { name: "Kindergeld bearbeiten" }).click();
    await c.getByTestId("settings-expected-form").waitFor();
  }),
};
