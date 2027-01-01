// Zustände zum Vergleich Skizze gegen BB (infrastructure-xwkss): npm run skizze:vergleich -- budgeting-wht0m [<ansicht>]
//
// Sechs Ansichten aus budgeting-sctz7 (hinterlegen und erkennen), sieben aus budgeting-wht0m (Übersicht, Budget-Kopf, „Minus
// ausgleichen“, „Targets anwenden“).
//   - einstellungen*: gemessen wird nur unter der Karte „Erwartete Einnahmen“; die Einstellungen haben weitere Karten mit
//     `data-testid`.
//   - buchung*: ein Eingang im Kassenbuch, unter 1024 px im Sheet, darüber im Panel. Die Skizze trägt nur an den Stellen der
//     Task `data-testid`, der Rest ist die heutige Seite und verliert in BB seine Kennungen vor dem Messen.
//   - uebersicht*, budget-kopf, ausgleichen*, targets-anwenden: dieselbe Regel. Zu verteilen -182,90 €, die offene Summe 560 €,
//     in `uebersicht-teil` 150 €, in `ausgleichen-rot` keine.

import { mockLedger, stateNamed } from "../../../scripts/layout-states.mjs";
import { buildAccountsFixture, buildEntryFixture, entriesPage } from "../../../scripts/ledger-filter-bar.mjs";
import { EXPECTED_INCOMES, INCOME_CANDIDATES, mockExpectedIncomes } from "../../../scripts/expected-income-fixture.mjs";

/// Nimmt in BB jede Kennung weg, die die Skizze nicht trägt.
const sketchedOnly = (page, ids) =>
  page.evaluate((ids) => {
    for (const el of document.querySelectorAll("[data-testid]")) {
      if (!ids.includes(el.getAttribute("data-testid"))) el.removeAttribute("data-testid");
    }
  }, ids);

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
    await sketchedOnly(page, sketched);
  },
});

const eur = (Amount) => ({ Amount, Currency: "EUR" });
const json = (route, body) => route.fulfill({ contentType: "application/json", body: JSON.stringify(body) });
const category = (n, name, available, over = {}) => ({
  Id: `00000000-0000-0000-0000-${String(n).padStart(12, "0")}`, Name: name, Assigned: eur(available), Activity: eur(0), Available: eur(available),
  Underfunded: null, Target: null, Pause: null, Deactivated: null, ...over,
});

/// Der laufende Monat der Skizze mit der offenen Summe `open`.
const mockMonth = (page, open) =>
  page.route("**/api/BudgetApi/getBudgetMonth", (r) => {
    const [Month] = JSON.parse(r.request().postData() ?? "[]");
    return json(r, {
      Ok: {
        Month, ToBeBudgeted: eur(-182.9), OpenExpectedIncome: open === null ? null : eur(open),
        CopiedAt: null, MonthOverspent: null, PreviousMonthOverspent: null, MonthOverspentParts: null, PreviousMonthOverspentParts: null,
        Groups: [{ Name: "Alltag", Categories: [category(1, "Essen", 620), category(2, "Auto und Versicherung", 140), category(3, "Kleidung", 750)] }],
      },
    });
  });

const overview = (open, review, todos) => ({
  ...stateNamed("uebersicht"),
  // Abweichung aus dem Review: unter 400 px bricht der Titel der gelben Zeile um, sonst fehlte ihm das letzte Wort.
  ausnahmen: todos.includes("overview-todo-waiting")
    ? Object.fromEntries(["overview-todos", "overview-todo-waiting"].map((id) => [id, { hoehe: "Titel der gelben Zeile bricht unter 400 px um" }]))
    : {},
  mock: async (page) => {
    await stateNamed("uebersicht").mock(page);
    await mockMonth(page, open);
    await page.route("**/api/LedgerApi/getLedgerEntriesPage", (r) =>
      json(r, { Entries: [], TotalCount: 0, TotalAmount: eur(0), DeletedCount: 0, NeedsReviewCount: review, QuestionCounts: [], WithoutCategoryCount: 0 }),
    );
  },
  open: async (page) => {
    await page.getByTestId("overview-todos").waitFor();
    await atRest(page);
    await sketchedOnly(page, ["overview-todos", "overview-month", ...todos]);
  },
});

const HEAD = "budget-to-be-budgeted";
const budget = (open, sketched, then = async () => {}, over = {}) => ({
  ...stateNamed("budget-kopf-minus"),
  mock: async (page) => {
    await stateNamed("budget-kopf-minus").mock(page);
    await mockMonth(page, open);
  },
  open: async (page) => {
    await page.getByTestId(HEAD).filter({ visible: true }).waitFor();
    await then(page);
    await atRest(page);
    await sketchedOnly(page, sketched);
  },
  ...over,
});
const openBalance = async (page) => {
  await page.getByTestId(HEAD).filter({ visible: true }).click();
  await page.getByTestId("balance-expected-link").filter({ visible: true }).waitFor();
  // „Zuletzt verwendet“ lädt nach dem Öffnen nach und brächte die Kennungen seiner Zeilen nach dem Entfernen wieder mit.
  await page.getByText("Zuletzt verwendet", { exact: true }).filter({ visible: true }).first().waitFor();
};

const FORM = ["settings-expected-form", "settings-expected-name", "settings-expected-amount", "settings-expected-day", "settings-expected-payee"];

export default {
  uebersicht: overview(560, 3, ["overview-todo-first", "overview-todo-waiting"]),
  "uebersicht-allein": overview(560, 0, ["overview-todo-waiting"]),
  "uebersicht-teil": overview(150, 0, ["overview-todo-first"]),
  "budget-kopf": budget(560, [HEAD]),
  ausgleichen: budget(560, [HEAD, "balance-status", "balance-expected", "balance-expected-link"], openBalance, {
    // Wie bei `buchung*`: das Panel der Skizze ist so breit wie bei 1440 px, in BB ist es darunter schmaler.
    ausnahmen: { "balance-expected": { hoehe: "Satz bricht im schmaleren Panel einmal mehr um" } },
  }),
  "ausgleichen-rot": budget(null, ["balance-status", "balance-expected-link"], openBalance),
  "targets-anwenden": budget(
    560,
    ["targets-dialog", "targets-summary", "targets-after", "targets-expected"],
    async (page) => {
      await page.getByTestId("month-start-apply").filter({ visible: true }).click();
      await page.getByTestId("targets-expected").filter({ visible: true }).waitFor();
      // Die Skizze zeigt den Dialog ohne seine Hülle `Modal` auf dem Grund der Seite. Er deckt die Hülle ganz.
      await page.getByTestId("targets-dialog").evaluate((el) => {
        el.parentElement.style.backgroundColor = getComputedStyle(document.body).backgroundColor;
      });
    },
    {
      mock: async (page) => {
        await stateNamed("budget-targets-anwenden").mock(page);
        await page.route("**/api/BudgetApi/getBudgetMonth", (r) => {
          const [Month] = JSON.parse(r.request().postData() ?? "[]");
          const gap = (n, name, missing) => category(n, name, 0, {
            Underfunded: eur(missing),
            Target: { Goal: eur(missing), Rhythm: { Months: 1 }, Kind: "Need", Date: null, NeedsWholeAmount: true, Day: null, CreatedIn: null },
          });
          return json(r, {
            Ok: {
              Month, ToBeBudgeted: eur(982.1), OpenExpectedIncome: eur(560),
              CopiedAt: null, MonthOverspent: null, PreviousMonthOverspent: null, MonthOverspentParts: null, PreviousMonthOverspentParts: null,
              Groups: [{ Name: "Alltag", Categories: [gap(1, "Essen", 620), gap(2, "Auto und Versicherung", 140), gap(3, "Kita", 310), gap(4, "Strom", 95)] }],
            },
          });
        });
        await page.route("**/api/BudgetApi/previewTargets", (r) => {
          const [Month] = JSON.parse(r.request().postData() ?? "[]");
          const line = (n, CategoryName, missing) => ({
            CategoryId: category(n, CategoryName, 0).Id, CategoryName, GroupName: "Alltag", OldAssigned: eur(0), NewAssigned: eur(missing),
            Underfunded: eur(missing), Target: null,
          });
          return json(r, {
            Ok: {
              Month, Lines: [line(1, "Essen", 620), line(2, "Auto und Versicherung", 140), line(3, "Kita", 310), line(4, "Strom", 95)], Skipped: [],
              Total: eur(1165), ToBeBudgeted: eur(982.1), ToBeBudgetedAfter: eur(-182.9), CommandId: null,
            },
          });
        });
      },
      // Die Skizze lässt den festen Platz der Zeile „✓ … pausiert“ über den Knöpfen weg (budgeting-z3we7), in BB steht er.
      ausnahmen: { "targets-dialog": { hoehe: "Platz der Zeile zur Pause über den Knöpfen" } },
    },
  ),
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
