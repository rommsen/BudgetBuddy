// scripts/depot-fixture.mjs
//
// Depot-Fixtures für den Tab „Positionen“ im Kassenbuch (ledger-qj7tk): vier Konten (Girokonto, Extra-Konto und das
// Wertpapierkonto Geldmarkt-ETF im Budget, das Auffangkonto Direkt-Depot außerhalb), je Wertpapierkonto die Antwort von
// `getDepotAccountView` und „Papier einordnen“ (`classifySecurity`). Genutzt vom Vergleich mit der Skizze
// (`design/skizzen/ledger-qj7tk/vergleich.mjs`) und vom Browser-Test `[flow:papier-einordnen]`. Alle Daten sind
// erfunden: ISIN und WKN mit Land XX, nur die letzten vier Ziffern eines erfundenen Depots.

import { stateNamed } from "./layout-states.mjs";
import { buildEntryFixture, entriesPage } from "./ledger-filter-bar.mjs";
import { berlinToday } from "./report-fixture.mjs";

const json = (route, body) => route.fulfill({ contentType: "application/json", body: JSON.stringify(body) });
const eur = (amount) => ({ Amount: amount, Currency: "EUR" });
const guid = (n) => `00000000-0000-0000-0000-${String(n).padStart(12, "0")}`;

export const GIRO = guid(9101);
export const EXTRA = guid(9102);
export const GELDMARKT = guid(9103);
export const DIREKT = guid(9104);
export const NEW_ACCOUNT = guid(9105);
const DEPOT = guid(9190);
export const NEW_PAPER_ISIN = "XX0000F3G011";

const account = (Id, Name, Kind, OnBudget) => ({ Id, Name, Kind, YnabAccountId: null, Closed: false, OnBudget });

// Alle Tage hängen am Berliner Kalendertag (Test-Doktrin Punkt 5), nicht an der Zeitzone des Rechners: ein Kalendertag
// ist hier ein `Date` um 00:00 UTC, gerechnet wird nur mit den UTC-Feldern.

/// Heute als Berliner Kalendertag.
const berlinDay = () => {
  const [y, m, d] = berlinToday().split("-").map(Number);
  return new Date(Date.UTC(y, m - 1, d));
};
const pad = (n) => String(n).padStart(2, "0");
/// „2026-12-18“ eines Kalendertags.
const dayText = (day) => `${day.getUTCFullYear()}-${pad(day.getUTCMonth() + 1)}-${pad(day.getUTCDate())}`;

/// Der letzte Werktag vor `day` (Montag bis Freitag).
const workdayBefore = (day) => {
  const d = new Date(Date.UTC(day.getUTCFullYear(), day.getUTCMonth(), day.getUTCDate() - 1));
  while (d.getUTCDay() === 0 || d.getUTCDay() === 6) d.setUTCDate(d.getUTCDate() - 1);
  return d;
};
/// Ortszeit der Bank ohne Zone („2026-12-18T17:30:00“), wie `DepotTimeView` sie trägt.
const bankTime = (day) => `${dayText(day)}T17:30:00`;

/// Der Zeitpunkt einer Berliner Uhrzeit an einem Kalendertag als ISO-Zeit in UTC (Winter- oder Sommerzeit).
const berlinInstant = (day, time) => {
  const noon = new Date(Date.UTC(day.getUTCFullYear(), day.getUTCMonth(), day.getUTCDate(), 12));
  const zone = new Intl.DateTimeFormat("en-US", { timeZone: "Europe/Berlin", timeZoneName: "longOffset" })
    .formatToParts(noon)
    .find((part) => part.type === "timeZoneName").value;
  return new Date(`${dayText(day)}T${time}${zone.replace("GMT", "") || "+00:00"}`).toISOString();
};

/// Kurszeiten relativ zum Berliner Tag: „frisch“ am letzten Werktag, „alt“ zwei Werktage davor.
const priceTimes = () => {
  const fresh = workdayBefore(berlinDay());
  const stale = workdayBefore(workdayBefore(fresh));
  return { fresh: bankTime(fresh), stale: bankTime(stale), freshAt: berlinInstant(fresh, "17:30:00") };
};

const position = (Isin, Wkn, Name, Quantity, price, time, value, costPrice, cost, IsNew = false) => ({
  Isin,
  Wkn,
  Name,
  Quantity,
  Price: { DepotPricePerUnit: eur(price) },
  PriceTime: { DepotTimeAt: time },
  Value: eur(value),
  CostPrice: eur(costPrice),
  Cost: eur(cost),
  Gain: eur(Math.round((value - cost) * 100) / 100),
  GainPercent: Math.round(((value - cost) / cost) * 1000) / 10,
  IsNew,
});

/// Heute um 07:19 Berliner Zeit.
const fetchedAt = () => berlinInstant(berlinDay(), "07:19:00");

/// Die Depot-Ansicht des Direkt-Depots (außerhalb, Auffangkonto): vier Positionen, eine „neu“, ein Kurs alt.
export const direktView = (classified = false) => {
  const t = priceTimes();
  const positions = [
    position("XX0000A1B014", "XX0A1B", "Welt-ETF Beispiel (Acc)", 152.318, 98.46, t.fresh, 14997.23, 79.12, 12051.4),
    position("XX0000N7W017", "XX0N7W", "Nordwerk AG", 40, 61.2, t.fresh, 2448, 54.8, 2192),
    position("XX0000S5E012", "XX0S5E", "Solaris Energie SE", 25, 18.42, t.stale, 460.5, 26.1, 652.5),
  ];
  if (!classified) positions.push(position(NEW_PAPER_ISIN, "XX0F3G", "Beispiel Geldmarkt Fonds", 12, 104.5, t.fresh, 1254, 101.2, 1214.4, true));
  return {
    AccountId: DIREKT,
    DepotId: DEPOT,
    OnBudget: false,
    Positions: positions,
    TotalValue: eur(19159.73),
    TotalCost: eur(16110.3),
    TotalGain: eur(3049.43),
    TotalGainPercent: 18.93,
    Balance: eur(18150.4),
    ValuedOn: `${dayText(berlinDay()).slice(0, 8)}01T00:00:00`,
    MarketValue: eur(19159.73),
    MarketValueOverBalance: eur(1009.33),
    NextValuation: eur(1009.33),
    PricedAt: t.freshAt,
    PriceChangeSinceValuation: eur(24.73),
    Fetch: { Bank: "ING", DepotNumberEnd: "4711", FetchedAt: fetchedAt() },
    UnassignedTrade: null,
  };
};

/// Die Depot-Ansicht des Geldmarkt-ETF (im Budget): eine Position, keine offenen Punkte.
export const geldmarktView = () => {
  const t = priceTimes();
  return {
    ...direktView(),
    AccountId: GELDMARKT,
    OnBudget: true,
    Positions: [position("XX0000G1M011", "XX0G1M", "Geldmarkt-ETF Beispiel (Acc)", 312.604, 141.87, t.fresh, 44349.13, 139.52, 43614.51)],
    TotalValue: eur(44349.13),
    TotalCost: eur(43614.51),
    TotalGain: eur(734.62),
    TotalGainPercent: 1.68,
    Balance: eur(44186.3),
    MarketValue: eur(44349.13),
    MarketValueOverBalance: eur(162.83),
    NextValuation: eur(162.83),
  };
};

/// Mockt die App mit den Depot-Konten. `deletedCount`: gelöschte Buchungen des gewählten Kontos (Knopf in der
/// Übersicht). Gibt ein Objekt zurück, das mitschreibt, ob „Papier einordnen“ ein neues Konto angelegt hat.
export async function mockDepot(page, { deletedCount = 0 } = {}) {
  await stateNamed("kassenbuch").mock(page);
  const state = { classified: false, newAccount: false };
  const accounts = () => ({
    Accounts: [
      account(GIRO, "Girokonto", "LedgerBankAccount", true),
      account(EXTRA, "Extra-Konto", "LedgerBankAccount", true),
      account(GELDMARKT, "Geldmarkt-ETF", "LedgerSecuritiesAccount", true),
      ...(state.newAccount ? [account(NEW_ACCOUNT, "Beispiel Geldmarkt Fonds", "LedgerSecuritiesAccount", true)] : []),
      account(DIREKT, "Direkt-Depot", "LedgerSecuritiesAccount", false),
    ],
    DefaultAccountId: GIRO,
  });
  const balances = () => [
    { AccountId: GIRO, Balance: eur(2318.55) },
    { AccountId: EXTRA, Balance: eur(5747.22) },
    { AccountId: GELDMARKT, Balance: eur(44186.3) },
    { AccountId: DIREKT, Balance: eur(18150.4) },
    ...(state.newAccount ? [{ AccountId: NEW_ACCOUNT, Balance: eur(0) }] : []),
  ];
  await page.route("**/api/LedgerApi/getLedgerAccounts", (r) => json(r, accounts()));
  await page.route("**/api/LedgerApi/getLedgerAccountBalances", (r) => json(r, balances()));
  await page.route("**/api/LedgerApi/getBankComparison", (r) => json(r, []));
  await page.route("**/api/LedgerApi/getLedgerMonthFlow", (r) => json(r, { Ok: { Inflow: eur(312.18), Outflow: eur(0) } }));
  await page.route("**/api/LedgerApi/getLedgerEntriesPage", (r) =>
    json(r, { Entries: [], TotalCount: 0, TotalAmount: eur(0), DeletedCount: deletedCount, NeedsReviewCount: 0, QuestionCounts: [], WithoutCategoryCount: 0 })
  );
  await page.route("**/api/LedgerApi/getDepotAccountView", (r) => {
    const [id] = r.request().postDataJSON();
    if (id === DIREKT) return json(r, { Ok: direktView(state.classified) });
    if (id === GELDMARKT) return json(r, { Ok: geldmarktView() });
    if (id === NEW_ACCOUNT) return json(r, { Ok: { ...geldmarktView(), AccountId: NEW_ACCOUNT, Positions: [] } });
    return json(r, { Error: "Kein Depot" });
  });
  await page.route("**/api/LedgerApi/classifySecurity", (r) => {
    const [input] = r.request().postDataJSON();
    state.classified = true;
    if (input.Choice !== "ClassifyAsWealth") state.newAccount = true;
    return json(r, { Ok: { OpenedAccountId: state.newAccount ? NEW_ACCOUNT : null } });
  });
  return state;
}

/// Eine ungeprüfte Bewertung ohne Kategorie auf jedem Konto (ledger-hhgab), nach `mockDepot`.
export async function mockDepotEntries(page) {
  const day = `${dayText(workdayBefore(berlinDay()))}T00:00:00.0000000`;
  const entriesOf = (accountId) => [
    buildEntryFixture(accountId, 1, {
      Date: day, Amount: eur(1009.33), Payee: "Bewertung Beispiel", CategoryName: null, CategoryGroupName: null,
      CategoryId: null, Origin: "ValuedFromDepot", UserName: null, NeedsReview: true,
    }),
  ];
  // „Alle im Budget“ fragt ohne Konto mit dem Umfang „nur Konten im Budget“ (ledger-k4d2r): nie das Direkt-Depot.
  const requested = (r) => {
    const [query] = r.request().postDataJSON();
    return query.AccountId ?? (query.Scope === "OnlyBudgetAccounts" ? GELDMARKT : DIREKT);
  };
  await page.route("**/api/LedgerApi/getLedgerEntriesPage", (r) => json(r, entriesPage(entriesOf(requested(r)))));
  await page.route("**/api/LedgerApi/getLedgerEntry", (r) => json(r, null));
  await page.route("**/api/LedgerApi/getEntryHistory", (r) => json(r, []));
  await page.route("**/api/LedgerApi/getPayeeCategorySuggestions", (r) => json(r, []));
}

/// Merkt `accountId` als gewähltes Konto des Geräts (`ledger.selectedAccountFilter`), bevor die Seite lädt.
export const rememberAccount = (page, accountId) =>
  page.addInitScript((value) => window.localStorage.setItem("ledger.selectedAccountFilter", value), `account:${accountId}`);

/// Wartet, bis das Kassenbuch steht, und öffnet den Tab „Positionen“.
export async function openPositions(page) {
  const tab = page.getByTestId("ledger-tabs").getByRole("tab", { name: "Positionen" });
  await tab.waitFor();
  await tab.click();
  await page.locator('[data-testid="depot-position-row"]').filter({ visible: true }).first().waitFor();
}

/// Klickt die sichtbare Zeile einer Position.
export const clickPosition = (page, name) =>
  page.locator('[data-testid="depot-position-row"]').filter({ visible: true }).filter({ hasText: name }).first().click();

/// Der Tab „Positionen“ des Direkt-Depots als Zustand im Format von `scripts/layout-states.mjs` (`route`, `mock`,
/// `open`), für den Tasten-Sweep (`LISTS` in `scripts/key-invariants.mjs`, §7.8). Vier Positionen, die letzte „neu“.
/// Als Funktion: `layout-states.mjs` importiert diese Datei, `stateNamed` steht erst nach dem Laden beider bereit.
export const depotPositionsState = () => ({
  ...stateNamed("kassenbuch"),
  name: "kassenbuch-positionen",
  mock: async (page) => {
    await mockDepot(page);
    await rememberAccount(page, DIREKT);
  },
  open: async (page) => {
    await openPositions(page);
    if (page.viewportSize().width >= 1024) await page.getByTestId("overview-fetch").filter({ visible: true }).waitFor();
  },
});

