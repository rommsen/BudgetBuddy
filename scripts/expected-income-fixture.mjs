// scripts/expected-income-fixture.mjs
//
// Erwartete Einnahmen (budgeting-sctz7, ADR 0127) für die Browser-Tests, den Layout-Sweep und den Skizzen-Vergleich:
// `ExpectedIncomeView` und `IncomeCandidate` aus src/Shared/Budgeting.fs, wie der Server sie liefert. Den Stand rechnet der
// Server, er steht hier fest. Alle Namen und Beträge sind erfunden.

const id = (n) => `00000000-0000-4000-8000-0000000096${String(n).padStart(2, "0")}`;
const eur = (Amount) => ({ Amount, Currency: "EUR" });
const json = (route, body) => route.fulfill({ contentType: "application/json", body: JSON.stringify(body) });

/// Eine hinterlegte Einnahme mit ihrem Stand, ohne `over` offen.
export const expectedIncome = (n, Name, amount, LatestDay, Payee, over = {}) => ({
  Income: { Id: id(n), Name, Amount: eur(amount), LatestDay, Payee },
  State: "IncomeOpen",
  LastArrival: null,
  ...over,
});

/// Die drei Zeilen der Skizze `einstellungen`.
export const EXPECTED_INCOMES = [
  expectedIncome(1, "Untermiete", 180, 5, "Max Beispiel", { State: { IncomeArrived: { Day: "2027-01-04T00:00:00", Uncategorized: null } }, LastArrival: "2027-01-04T00:00:00" }),
  expectedIncome(2, "Kindergeld", 500, 20, "Familienkasse", { LastArrival: "2026-12-12T00:00:00" }),
  expectedIncome(3, "Garagenmiete", 60, 25, "Familie Beispiel"),
];

/// Die drei Eingänge der Skizze `einstellungen-auswahl`.
export const INCOME_CANDIDATES = [
  { Payee: "Beispiel GmbH", Amount: eur(2900), Date: "2026-12-23T00:00:00", AccountName: "Girokonto" },
  { Payee: "Familie Beispiel", Amount: eur(60), Date: "2026-12-21T00:00:00", AccountName: "Girokonto" },
  { Payee: "Familienkasse", Amount: eur(500), Date: "2026-12-12T00:00:00", AccountName: "Girokonto" },
];

/// Mockt das Lesen: ohne Angabe ist nichts hinterlegt, und es gibt keine Eingänge.
export async function mockExpectedIncomes(page, { incomes = [], candidates = [] } = {}) {
  await page.route("**/api/BudgetApi/getExpectedIncomes", (r) => json(r, { Ok: incomes }));
  await page.route("**/api/BudgetApi/getIncomeCandidates", (r) => json(r, { Ok: candidates }));
}
