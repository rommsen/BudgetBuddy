// Zustände zum Vergleich Skizze gegen BB (infrastructure-xwkss): npm run skizze:vergleich -- banking-import-nqgt0
//
// Die vier Ansichten der Karte bauen auf den Fixtures der Karten ING und Consors aus scripts/layout-states.mjs
// (`mockSettingsIng`, `consorsView`). Gemessen wird nur unter der Karte Consors: die Einstellungsseite in BB hat weitere
// Karten mit `data-testid`.
//   - zugang: „Bearbeiten“ ohne gesetzte Zugangsdaten, darum mit den Hinweisen der Skizze unter den Feldern.
//   - tan: der Server meldet „TAN nötig“, ohne eine Eingabe des Nutzers.
//   - waehlen: nach „Verbindung testen“ das eine Depot mit Häkchen und vorbelegtem Namen.
//   - lesen: eingerichtet mit gewähltem Depot.
// Die beiden Ansichten des Sheets „Abrufen“ kommen aus `startSync` mit einer beendeten Sitzung über drei Banken. Gemessen
// wird nur das Ergebnis (`fetch-done`): der Rahmen ist am Handy ein Sheet, ab 1024 px ein Dialog, die Skizze zeigt das Sheet.

import { stateNamed, mockSettingsIng, consorsView, consorsCard, syncSession } from "../../../scripts/layout-states.mjs";

const NO_ING = { HasUser: false, HasPin: false, Accounts: [], LoginBlock: null, SidecarConfigured: false, Depots: [] };
const depot = { DepotLabel: "Depot", DepotKey: "4321", DepotAccountName: "Consors-Depot" };

/// Alle drei Banken eingerichtet, damit der Untertitel des Sheets wie in der Skizze dasteht.
const ALL_BANKS = {
  Comdirect: { HasClientId: true, HasClientSecret: true, HasUsername: true, HasPassword: true, AccountId: "kuenstliches-konto" },
  DefaultAccountId: null,
  QuickAddAccountId: null,
  Sync: { DaysToFetch: 30, AutoFetchEnabled: true, AutoFetchIntervalMinutes: 360 },
  Ing: { ...NO_ING, HasUser: true, HasPin: true, SidecarConfigured: true, Depots: [{ ...depot, DepotLabel: "Direkt-Depot" }] },
  Consors: consorsView({ Depot: depot }),
};
const answer = (body) => (r) => r.fulfill({ contentType: "application/json", body: JSON.stringify(body) });

const card = (consors, open) => ({
  route: "/settings",
  mock: mockSettingsIng(NO_ING, consors),
  open: async (page) => {
    await consorsCard(page).getByRole("heading", { name: "Consors-Verbindung" }).waitFor();
    await open(consorsCard(page));
  },
  wurzel: '[data-testid="settings-consors-card"]',
});

const counts = { NewEntries: 3, ByRule: 2, ByOrderId: 0, WithoutCategory: 1, SafeDuplicatesSkipped: 0, Held: 0, FutureDated: 0, VanishedKeys: 0 };
const none = { ...counts, NewEntries: 0, ByRule: 0, WithoutCategory: 0 };
/// Das Ergebnis eines Abrufs: ING mit drei Buchungen, Consors mit `consors`, Comdirect ohne neue.
const fetched = (consors) => {
  const start = stateNamed("abrufen-tan");
  return {
    route: "/",
    mock: async (page) => {
      await start.mock(page);
      const session = {
        ...syncSession("Completed", counts),
        Banks: [
          { Bank: "Ing", Outcome: { BankRan: [counts, null] } },
          { Bank: "Consors", Outcome: consors },
          { Bank: "Comdirect", Outcome: { BankRan: [none, null] } },
        ],
      };
      await page.route("**/api/SyncApi/startSync", answer({ Ok: { Fetched: session } }));
      await page.route("**/api/SettingsApi/getSettings", answer(ALL_BANKS));
    },
    open: async (page) => {
      await page.getByRole("button", { name: "Abrufen" }).locator("visible=true").first().click();
      await page.locator('[data-testid="fetch-done"]').waitFor();
    },
    wurzel: '[data-testid="fetch-done"]',
  };
};

export default {
  zugang: card(consorsView({ HasUser: false, HasPin: false }), async (consors) => {
    await consors.getByRole("button", { name: "Bearbeiten" }).click();
    await consors.getByTestId("settings-consors-form").waitFor();
  }),
  tan: card(consorsView({ TanNeeded: true }), async (consors) => {
    await consors.getByTestId("settings-consors-tan-input").waitFor();
  }),
  waehlen: card(consorsView(), async (consors) => {
    await consors.getByRole("button", { name: "Verbindung testen" }).click();
    await consors.locator("#consors-depot-name-4321").waitFor();
  }),
  lesen: card(consorsView({ Depot: depot }), async (consors) => {
    await consors.getByTestId("settings-consors-depot").waitFor();
  }),
  "abrufen-tan": fetched({ BankSkipped: "TanNeeded" }),
  abrufen: fetched({ BankRan: [none, null] }),
};
