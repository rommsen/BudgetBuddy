// scripts/wealth-fixture.mjs
//
// Antworten für den Report „Vermögen“ (`getWealth`, ledger-xk67j) im Browser: rein synthetisch, die Zahlen der Skizze
// (`design/skizzen/ledger-xk67j/`). `wealthFor` baut die Stichtage zum angefragten Zeitraum gegen den Berliner
// Kalendertag wie der Server (`Ledger.Wealth.keyDates`): je Monatsende, über 24 Monate je Jahresende, im laufenden Monat
// heute. Der letzte Stichtag trägt die Zahlen von „Heute“ der Skizze, davor rückwärts. Alle Namen und Beträge sind
// erfunden.

import { DIREKT, EXTRA, GELDMARKT, GIRO } from "./depot-fixture.mjs";
import { berlinToday } from "./report-fixture.mjs";

const eur = (amount) => ({ Amount: amount, Currency: "EUR" });
const json = (route, body) => route.fulfill({ contentType: "application/json", body: JSON.stringify(body) });
const cents = (x) => Math.round(x * 100) / 100;
const pad = (n) => String(n).padStart(2, "0");
const monthKey = (index) => `${String(Math.floor(index / 12)).padStart(4, "0")}-${pad((index % 12) + 1)}-01`;
const indexOf = (key) => Number(key.slice(0, 4)) * 12 + Number(key.slice(5, 7)) - 1;
const lastDay = (index) => new Date(Date.UTC(Math.floor(index / 12), (index % 12) + 1, 0)).getUTCDate();

// Januar bis Dezember der Skizze: Giro, Extra-Konto, Geldmarkt-ETF, Direkt-Depot (null: noch kein Bestand).
const MONTHS = [
  [2104.12, 46120, null, null],
  [1987.4, 46480, null, null],
  [2411.03, 46950, null, null],
  [1890.77, 47310, null, null],
  [2260.18, 47020, null, null],
  [2032.91, 47890, null, null],
  [2377.64, 5210, 43020.11, 15420.3],
  [1702.35, 4380.4, 43098.4, 15988.14],
  [2198.5, 4720.15, 43171.92, 15610.72],
  [2451.09, 5105.6, 43246.05, 16733.05],
  [2076.83, 5480.3, 43318.77, 18150.4],
  [2318.55, 5747.22, 44231.8, 19159.73],
];
// Ohne Depot bis zum laufenden Monat: Juli bis November aus `vermoegen-anfang`.
const BEFORE_DEPOT = [
  [2377.64, 48230.11],
  [1702.35, 47478.8],
  [2198.5, 47892.07],
  [2451.09, 48351.65],
  [2076.83, 48799.07],
];
// Jahresenden 2018 bis 2025 aus `vermoegen-alles`.
const YEARS = [
  [674.43, 10566.07],
  [958.81, 15021.39],
  [1284.65, 20126.1],
  [1626.32, 25478.98],
  [1913.42, 29976.98],
  [2185.21, 34234.94],
  [2462.14, 38573.46],
  [2856.17, 44746.73],
];

// Als Funktion: `layout-states.mjs` und `depot-fixture.mjs` importieren einander, die Ids stehen erst nach dem Laden bereit.
const accountsOf = () => [
  [GIRO, "Girokonto", true],
  [EXTRA, "Extra-Konto", true],
  [GELDMARKT, "Geldmarkt-ETF", true],
  [DIREKT, "Direkt-Depot", false],
];

/// Ein Stichtag mit den Ständen der vier Konten.
function pointOf(index, isToday, stands, today) {
  const rows = accountsOf();
  const pricedAt = isToday ? `${today}T00:00:00` : `${monthKey(index).slice(0, 8)}${lastDay(index)}T00:00:00`;
  const side = (onBudget) => {
    const amounts = stands.filter((s, i) => s !== null && rows[i][2] === onBudget);
    return amounts.length ? eur(cents(amounts.reduce((a, b) => a + b, 0))) : null;
  };
  return {
    Month: monthKey(index),
    IsToday: isToday,
    Total: eur(cents(stands.reduce((a, b) => a + (b ?? 0), 0))),
    InBudget: side(true),
    Outside: side(false),
    Accounts: rows.map(([AccountId, Name, OnBudget], i) => ({
      AccountId,
      Name,
      OnBudget,
      Stand: stands[i] === null ? "NoHoldingsYet" : { StandOf: [eur(stands[i]), i < 2 ? null : isToday ? { DepotTimeAt: `${pricedAt.slice(0, 10)}T17:30:00` } : { DepotTimeOn: pricedAt }] },
    })),
  };
}

/// Die Lesesicht für den Zeitraum. `depotMonths`: so viele Monate vor heute beginnen die Depotbestände (Skizze: 5, in
/// `vermoegen-anfang` 0). `negative`: das Girokonto steht am ersten Stichtag bei -62.000 €, die Summe ist dort negativ.
export function wealthFor(first, last, { today = berlinToday(), depotMonths = 5, negative = false, firstBooking = null, accounts = true } = {}) {
  const current = indexOf(`${today.slice(0, 7)}-01`);
  const from = indexOf(first);
  const to = indexOf(last);
  const all = Array.from({ length: to - from + 1 }, (_, i) => from + i);
  const yearly = all.length > 24;
  const shown = yearly ? all.filter((i) => i % 12 === 11 || i === current) : all;
  const start = current - depotMonths;
  const standsOf = (index) => {
    const back = current - index;
    if (yearly && index !== current) return [...YEARS[Math.max(0, YEARS.length - Math.ceil(back / 12))], null, null];
    if (index >= start) return MONTHS[Math.max(6, 11 - back)];
    if (back >= 1 && back <= 5) return [...BEFORE_DEPOT[5 - back], null, null];
    return MONTHS[Math.max(0, 11 - back)].map((s, i) => (i < 2 ? s : null));
  };
  const points = shown.map((index, i) => {
    const stands = standsOf(index);
    return pointOf(index, index === current, negative && i === 0 ? [-62000, ...stands.slice(1)] : stands, today);
  });
  return {
    Yearly: yearly,
    Points: accounts ? points : points.map((p) => ({ ...p, Total: eur(0), InBudget: null, Outside: null, Accounts: [] })),
    FirstHoldingsDay: accounts ? `${monthKey(start).slice(0, 8)}02T00:00:00` : null,
    FirstBookingMonth: firstBooking ?? `${Math.floor(current / 12) - 8}-01-01`,
    HasAccounts: accounts,
  };
}

/// Beantwortet `getWealth` für jeden angefragten Zeitraum. `delayMs`: Wartezeit vor der Antwort, `error`: Ablehnung.
export async function mockWealth(page, options = {}) {
  await page.route("**/api/LedgerApi/getWealth", async (route) => {
    const [query] = JSON.parse(route.request().postData() ?? "[]");
    if (options.delayMs) await new Promise((done) => setTimeout(done, options.delayMs));
    if (options.error) return json(route, { Error: options.error });
    return json(route, { Ok: wealthFor(query.FirstMonth, query.LastMonth, options) });
  });
}
