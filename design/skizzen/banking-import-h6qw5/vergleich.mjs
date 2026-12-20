// Zustände zum Vergleich Skizze gegen BB (infrastructure-xwkss): npm run skizze:vergleich -- banking-import-h6qw5
//
// Beide Ansichten bauen auf den Fixtures der Karte ING aus scripts/layout-states.mjs (`mockSettingsIng`, `ingView`
// gibt es dort nur intern, darum hier die Sicht von Hand). Gemessen wird nur unter der Karte ING: die Skizze zeigt nur
// sie, die Einstellungsseite in BB hat weitere Karten mit `data-testid`.
//   - waehlen: nach „Verbindung testen“ die Kontenwahl mit drei Depots, das erste mit Häkchen (Feld „Name im
//     Kassenbuch“ vorbelegt mit „Direkt-Depot“), die anderen ohne. Eigener Zustand statt `einstellungen-ing-fehler`:
//     der Sweep-Zustand zeigt den abgelehnten Namen, die Skizze das Feld ohne Fehler.
//   - lesen: die Karte im Lesen mit zwei Importkonten und einem gewählten Depot.
// Die Skizze Wählen trägt seit banking-import-h6qw5 im Feld „Ab (Stichtag)“ das versteckte native Datumsfeld, das
// `DateField` in BB rendert (Träger des Kalenders): ohne es fehlten der Skizze je Konto 4 px (Tailwind 4 setzt bei
// `space-y-1` den Abstand unter jedes Kind außer dem letzten). Die Konten-Blöcke der Skizze sind aus BB übernommen.

import { mockSettingsIng, openIngCard, ingCard } from "../../../scripts/layout-states.mjs";

const GIRO = "DE00000000000000004711";
const EXTRA = "DE00000000000000000815";
const view = (over = {}) => ({ HasUser: true, HasPin: true, Accounts: [], LoginBlock: null, SidecarConfigured: true, Depots: [], ...over });
const ynab = (n) => `00000000-0000-0000-0000-${String(n).padStart(12, "0")}`;

export default {
  waehlen: {
    route: "/settings",
    mock: mockSettingsIng(view()),
    open: async (page) => {
      await openIngCard(page);
      await ingCard(page).getByRole("button", { name: "Verbindung testen" }).click();
      await ingCard(page).locator('[data-testid="settings-ing-depot-draft"]').first().locator('input[type="checkbox"]').check();
      await ingCard(page).locator("#ing-depot-name-1234").waitFor();
    },
    wurzel: '[data-testid="settings-ing-card"]',
  },
  lesen: {
    route: "/settings",
    // Kurze Kontonamen wie in der Skizze: der lange Name aus `mockSettingsIng` bricht am Handy um.
    mock: async (page) => {
      await mockSettingsIng(
        view({
        Accounts: [
          { Iban: GIRO, Label: "Girokonto", Kind: "IngGiro", YnabAccountId: { YnabAccountId: ynab(9201) }, StartDate: "2026-12-01T00:00:00" },
          { Iban: EXTRA, Label: "Extra-Konto", Kind: "IngExtra", YnabAccountId: { YnabAccountId: ynab(9202) }, StartDate: "2026-12-01T00:00:00" },
        ],
        Depots: [{ DepotLabel: "Direkt-Depot", DepotKey: "1234", DepotAccountName: "Direkt-Depot" }],
      })
      )(page);
      await page.route("**/api/LedgerApi/getBudgetAccounts", (r) =>
        r.fulfill({
          contentType: "application/json",
          body: JSON.stringify({
            Ok: [
              { Id: { YnabAccountId: ynab(9201) }, Name: "Girokonto", Balance: { Amount: 97.84, Currency: "EUR" }, OnBudget: true, Closed: false },
              { Id: { YnabAccountId: ynab(9202) }, Name: "Extra-Konto", Balance: { Amount: 2812.79, Currency: "EUR" }, OnBudget: true, Closed: false },
            ],
          }),
        })
      );
    },
    open: async (page) => {
      await openIngCard(page);
      await ingCard(page).locator('[data-testid="settings-ing-depot"]').waitFor();
    },
    wurzel: '[data-testid="settings-ing-card"]',
  },
};
