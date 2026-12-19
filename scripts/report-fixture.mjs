// scripts/report-fixture.mjs
//
// Antworten für den Report „Einnahmen und Ausgaben“ (budgeting-jjy6p) im Browser: rein synthetisch, die Zahlen der
// Skizze (Board A, Jul bis Dez). Für jeden angefragten Zeitraum baut `reportFor` die Monate samt Art gegen den Berliner
// Kalendertag, wiederholt die sechs Skizzen-Monate rückwärts vom letzten Monat und rechnet Summen, Durchschnitt und
// Ausreißer wie der Server (`Domain.incomeExpenseReport`). Alle Namen und Beträge sind erfunden.

const eur = (amount) => ({ Amount: amount, Currency: "EUR" });
const guid = (n) => `00000000-0000-0000-0000-${String(n).padStart(12, "0")}`;
const json = (route, body) => route.fulfill({ contentType: "application/json", body: JSON.stringify(body) });

/// Der Berliner Kalendertag als "YYYY-MM-DD".
export const berlinToday = () => new Date().toLocaleDateString("en-CA", { timeZone: "Europe/Berlin" });

/// Ein langer Kategoriename für Invariante 4 (Text nur mit Ellipse und `title` gekürzt).
export const LONG_REPORT_CATEGORY = "Zahnarzt, Brille und alles andere rund um die Gesundheit der ganzen Familie";

// Die sechs Monate der Skizze, Juli bis Dezember.
const INCOME = [
  ["Arbeitgeber GmbH", [4850, 4850, 4850, 4850, 4850, 0]],
  ["Familienkasse", [255, 255, 255, 255, 255, 255]],
  ["Finanzamt", [0, 0, 1214, 0, 0, 0]],
  [null, [0, 12.4, 0, 0, 0, 0]],
];
const GROUPS = [
  ["Wohnen", [
    [5001, "Miete", [1150, 1150, 1150, 1150, 1150, 1150]],
    [5002, "Strom", [84, 84, 84, 84, 84, 84]],
    [5003, "Internet", [39.99, 39.99, 39.99, 39.99, 39.99, 39.99]],
  ]],
  ["Alltag", [
    [5004, "Lebensmittel", [612.4, 588.1, 701.25, 640.8, 655.3, 214.6]],
    [5005, "Essen auswärts", [86, 142.5, 64.2, 98, 312.4, 31]],
    [5006, "Drogerie", [48.3, 52.1, 39.9, 61.2, 44.8, 12.5]],
  ]],
  ["Mobilität", [
    [5007, "Tanken", [162.4, 188.1, 141.3, 176.9, 154.2, 58.4]],
    [5008, "Werkstatt", [0, 0, 412.8, 0, 0, 0]],
  ]],
  ["Freizeit", [
    [5009, "Urlaub", [0, 1840, 0, 0, 0, 0]],
    [5010, "Gesundheit", [45, -120, 30, 0, 25, 0]],
  ]],
];

/// Die Id einer Kategorie der Skizze.
export const reportCategoryId = (n) => guid(n);

const cents = (x) => Math.round(x * 100) / 100;
const monthKey = (index) => `${String(Math.floor(index / 12)).padStart(4, "0")}-${String((index % 12) + 1).padStart(2, "0")}-01`;
const indexOf = (key) => Number(key.slice(0, 4)) * 12 + Number(key.slice(5, 7)) - 1;

function figures(months, amounts) {
  const full = amounts.filter((_, i) => months[i].Kind === "PastMonth");
  const total = cents(amounts.reduce((a, b) => a + b, 0));
  const average = full.length ? cents(full.reduce((a, b) => a + b, 0) / full.length) : null;
  return { ByMonth: amounts.map((a) => eur(cents(a))), Total: eur(total), Average: average === null ? null : eur(average) };
}

function outliers(months, f) {
  if (!f.Average || f.Average.Amount <= 0) return [];
  const avg = f.Average.Amount;
  return months.filter((m, i) => m.Kind === "PastMonth" && f.ByMonth[i].Amount >= avg * 1.5 && f.ByMonth[i].Amount >= avg + 50).map((m) => m.Month);
}

const sumColumns = (rows, n) => rows.reduce((acc, r) => acc.map((v, i) => v + r[i]), Array(n).fill(0));

/// Der Report für den Zeitraum `first` bis `last` ("YYYY-MM-01"). `long`: Gesundheit mit langem Namen (Layout-Sweep),
/// `firstBooking`: Beginn von „Alles“.
export function reportFor(first, last, { today = berlinToday(), long = false, firstBooking = "2021-01-01" } = {}) {
  const current = indexOf(today.slice(0, 7) + "-01");
  const from = indexOf(first);
  const to = indexOf(last);
  const months = [];
  for (let i = from; i <= to; i++) months.push({ Month: monthKey(i), Kind: i < current ? "PastMonth" : i === current ? "CurrentMonth" : "FutureMonth" });
  const n = months.length;
  // Der letzte Monat des Zeitraums ist der Dezember der Skizze, davor rückwärts.
  const pick = (six) => months.map((_, i) => six[(((5 - (n - 1 - i)) % 6) + 6) % 6]);
  const incomeRows = INCOME.map(([payee, six]) => [payee, pick(six)]).filter(([, a]) => a.some((x) => x !== 0));
  incomeRows.sort((a, b) => b[1].reduce((x, y) => x + y, 0) - a[1].reduce((x, y) => x + y, 0));
  const incomeSum = sumColumns(incomeRows.map(([, a]) => a), n);
  const groups = GROUPS.map(([name, cats]) => {
    const rows = cats
      .map(([id, catName, six]) => [id, id === 5010 && long ? LONG_REPORT_CATEGORY : catName, pick(six)])
      .filter(([, , a]) => a.some((x) => x !== 0));
    const sum = sumColumns(rows.map(([, , a]) => a), n);
    return {
      group: {
        Name: name,
        Categories: rows.map(([id, catName, a]) => {
          const f = figures(months, a);
          return { CategoryId: guid(id), Name: catName, Figures: f, Outliers: outliers(months, f) };
        }),
        Sum: figures(months, sum),
      },
      sum,
    };
  }).filter((g) => g.group.Categories.length > 0);
  const expenseSum = sumColumns(groups.map((g) => g.sum), n);
  return {
    Months: months,
    FullMonths: months.filter((m) => m.Kind === "PastMonth").length,
    FirstBookingMonth: firstBooking,
    Income: incomeRows.map(([payee, a]) => ({ Payee: payee, Figures: figures(months, a) })),
    IncomeSum: figures(months, incomeSum),
    Expenses: groups.map((g) => g.group),
    Uncategorized: null,
    ExpenseSum: figures(months, expenseSum),
    Net: figures(months, incomeSum.map((x, i) => x - expenseSum[i])),
  };
}

/// Die Id von „Inflow: Ready to Assign“ in der gemockten Kategorienliste (budgeting-rp097).
export const REPORT_INCOME_CATEGORY = guid(5100);

// Die Buchungen von „Essen auswärts“ im Monat der Skizze (Board B, Summe 312,40), neueste zuerst wie der Server.
const DINING = [
  [29, "Pizzeria Roma", 78.2],
  [22, "Sushi Bar", 64.3],
  [16, "Café Linde", 12.2],
  [15, "Restaurant am Markt", 96.4],
  [9, "Burgerladen", 18.5],
  [3, "Trattoria Sole", 42.8],
];
const INCOME_ENTRIES = [
  [28, "Arbeitgeber GmbH", 4850],
  [15, "Familienkasse", 255],
  [2, null, 12.4],
];

/// Die Buchungen einer Kategorie in einem Monat (`getCategoryMonthEntries`): „Essen auswärts“ wie in der Skizze, die
/// Einnahmen mit drei Payees, jede andere Kategorie eine Buchung.
export function monthEntriesFor(categoryId, month) {
  const day = (d) => `${month.slice(0, 8)}${String(d).padStart(2, "0")}T00:00:00`;
  const entry = (n, d, payee, amount) => ({
    EntryId: guid(9000 + n),
    AccountId: guid(8001),
    AccountName: "Girokonto",
    Date: day(d),
    Payee: payee,
    Amount: eur(amount),
    IsSplitShare: false,
  });
  if (categoryId === guid(5005)) return DINING.map(([d, payee, amount], n) => entry(n, d, payee, -amount));
  if (categoryId === REPORT_INCOME_CATEGORY) return INCOME_ENTRIES.map(([d, payee, amount], n) => entry(100 + n, d, payee, amount));
  return [entry(200, 10, "Supermarkt am Platz mit einem sehr langen Namen, der gekürzt wird", -84)];
}

/// Beantwortet `getIncomeExpenseReport` für jeden angefragten Zeitraum, dazu die Buchungen eines Betrags und die
/// Kategorienliste mit „Inflow: Ready to Assign“ (budgeting-rp097). `delayMs`: Wartezeit vor der Antwort des Reports.
export async function mockReport(page, options = {}) {
  await page.route("**/api/BudgetApi/getIncomeExpenseReport", async (route) => {
    const [query] = JSON.parse(route.request().postData() ?? "[]");
    if (options.delayMs) await new Promise((done) => setTimeout(done, options.delayMs));
    return json(route, { Ok: reportFor(query.FirstMonth, query.LastMonth, options) });
  });
  await page.route("**/api/LedgerApi/getCategoryMonthEntries", (route) => {
    const [query] = JSON.parse(route.request().postData() ?? "[]");
    return json(route, { Ok: monthEntriesFor(query.CategoryId, query.Month) });
  });
  await page.route("**/api/BookingSettingsApi/getCategories", (route) =>
    json(route, {
      Ok: [
        { Id: { YnabCategoryId: REPORT_INCOME_CATEGORY }, Name: "Inflow: Ready to Assign", GroupName: "Internal Master Category", Available: null, Hidden: false },
        ...GROUPS.flatMap(([group, cats]) => cats.map(([id, name]) => ({ Id: { YnabCategoryId: guid(id) }, Name: name, GroupName: group, Available: null, Hidden: false }))),
      ],
    })
  );
}
