// scripts/trend-fixture.mjs
//
// Antworten für den Report „Ausgabenentwicklung“ (`getSpendingTrendReport`, budgeting-s0shb) im Browser: rein synthetisch, die
// Zahlen der Skizze (`design/skizzen/budgeting-s0shb/`). `trendFor` baut die Monate zum angefragten Zeitraum, der
// Vergleichszeitraum liegt um ganze Jahre davor wie im Server (`Domain.comparisonPeriod`). Bei den letzten zwölf vollen
// Monaten im Dezember stehen genau die Zahlen der Skizze da; ein anderer Zeitraum nimmt dieselben Kalendermonate, Ursachen und
// Anzahlen bleiben. Alle Namen und Beträge sind erfunden.

const eur = (amount) => ({ Amount: amount, Currency: "EUR" });
const guid = (n) => `00000000-0000-0000-0000-${String(n).padStart(12, "0")}`;
const json = (route, body) => route.fulfill({ contentType: "application/json", body: JSON.stringify(body) });
const cents = (x) => Math.round(x * 100) / 100;
const sum = (amounts) => cents(amounts.reduce((a, b) => a + b, 0));
const monthKey = (index) => `${String(Math.floor(index / 12)).padStart(4, "0")}-${String((index % 12) + 1).padStart(2, "0")}-01`;
const indexOf = (key) => Number(key.slice(0, 4)) * 12 + Number(key.slice(5, 7)) - 1;

/// Name, Gruppe, Beträge davor und jetzt (je Dezember bis November), Anzahl, Ø und Erstattungen (je davor, jetzt), Ursache:
/// Name eines Falls ohne Inhalt, die Zerlegung (Anzahl, Betrag je Buchung, Erstattungen) mit ihren Treibern oder die große
/// Buchung. Ohne Anzahl ist es „Ohne Kategorie“.
const ROWS = [
  ["Lebensmittel", "Alltag", [396.29, 402.9, 471.16, 382.7, 360.25, 430.55, 389.35, 426.5, 401.87, 385.98, 280.81, 362.8], [548.29, 511.62, 435.12, 408.07, 435.89, 681.89, 525.86, 529.68, 610.48, 522.3, 402.9, 545.27], [118, 134], [39.76, 45.95], null, [[685.65, 780.56, 0], ["ByAverage", "ByCount"]]],
  ["Urlaub", "Freizeit", [257.89, 290.89, 261.41, 201.31, 191.59, 254.16, 187.37, 245.09, 225.3, 147.59, 140.9, 149.7], [450.21, 364.49, 380.77, 293.9, 290.76, 385.75, 382.67, 409.95, 288.52, 191.43, 289.59, 270.15], [21, 27], [121.58, 148.08], null, [[808.99, 636, 0], ["ByCount", "ByAverage"]]],
  ["Deutschlandticket", "Mobilität", [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], [63, 63, 63, 63, 63, 63, 63, 63, 63, 63, 63, 63], [0, 12], [null, 63], null, "NewCategory"],
  ["Haushaltsgeräte", "Wohnen", [26.2, 0, 29.32, 0, 43.6, 0, 30.79, 38.48, 0, 22.26, 0, 23.67], [31.79, 0, 44.37, 45, 0, 44.48, 681.47, 0, 39.52, 37.9, 0, 37.95], [7, 9], [30.62, 106.94], null, { day: "14.06.", payee: "Elektro Beispiel", amount: 649 }],
  ["Strom", "Wohnen", [92, 92, 92, 92, 92, 92, 92, 92, 92, 92, 92, 92], [118, 118, 118, 118, 118, 118, 118, 118, 118, 118, 118, 118], [12, 12], [92, 118], null, [[0, 312, 0], ["ByAverage"]]],
  ["Kinderkleidung", "Kinder", [71.42, 69.22, 86.81, 47.03, 68.17, 73.02, 72.9, 61.22, 46.47, 53.44, 27.85, 29.78], [93.35, 110.07, 108.09, 109.15, 116.58, 67.83, 101.4, 77.09, 66.56, 59.41, 48.73, 48.38], [22, 31], [32.15, 32.47], null, [[290.81, 8.5, 0], ["ByCount"]]],
  ["Handwerker", "Wohnen", [136.61, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 147.36], [150.39, 0, 0, 0, 0, 0, 162.78, 0, 0, 0, 0, 176.67], [2, 3], [141.98, 163.28], null, "TooFewBookings"],
  ["Bäcker", "Alltag", [31.51, 34.41, 32.29, 27.99, 19.59, 25.86, 23.01, 26.43, 25.9, 30.02, 30.53, 26.2], [42.54, 52.21, 34.42, 41.42, 35.03, 38.13, 42.93, 41.06, 36.14, 41.95, 40.89, 39.42], [52, 74], [6.42, 6.57], null, [[142.86, 9.54, 0], ["ByCount"]]],
  ["Kleidung", "Persönlich", [160.8, 205.09, 134.99, 86, -230.12, 85.71, 129.61, 88.82, 117.46, 123.11, 72.02, 78.33], [104.79, 140.57, 132.27, 80.54, 70.59, 126.66, 117.1, 109.65, -57.29, 126.48, 132.99, 106.06], [26, 24], [52.72, 54.79], [319, 124.5], [[-107.51, 51.6, 194.5], ["ByRefunds", "ByAverage"]]],
  ["Friseur", "Persönlich", [65.44, 72.32, 32.72, 36.18, 32.17, 32.11, 35.77, 32.61, 37.07, 33.97, 31.87, 32.12], [85.38, 78.61, 75.84, 36.76, 42.7, 36.21, 35.5, 35.57, 38.17, 42.11, 41.99, 40.82], [14, 15], [33.88, 39.31], null, [[36.6, 78.71, 0], ["ByAverage"]]],
  ["Kfz-Versicherung", "Versicherungen", [612, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], [688, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], [1, 1], [612, 688], null, "TooFewBookings"],
  ["Internet", "Wohnen", [39.99, 39.99, 39.99, 39.99, 39.99, 39.99, 39.99, 39.99, 39.99, 39.99, 39.99, 39.99], [44.99, 44.99, 44.99, 44.99, 44.99, 44.99, 44.99, 44.99, 44.99, 44.99, 44.99, 44.99], [12, 12], [39.99, 44.99], null, [[0, 60, 0], ["ByAverage"]]],
  ["Sportverein", "Kinder", [45, 0, 0, 0, 45, 0, 0, 45, 0, 0, 0, 45], [54, 0, 0, 0, 54, 0, 0, 54, 0, 0, 0, 54], [4, 4], [45, 54], null, "TooFewBookings"],
  ["Streaming", "Freizeit", [17.99, 17.99, 17.99, 17.99, 17.99, 17.99, 17.99, 17.99, 17.99, 17.99, 17.99, 17.99], [20.99, 20.99, 20.99, 20.99, 20.99, 20.99, 20.99, 20.99, 20.99, 20.99, 20.99, 20.99], [12, 12], [17.99, 20.99], null, [[0, 36, 0], ["ByAverage"]]],
  ["Ohne Kategorie", "Ausgaben", [0, 0, 0, 0, 42.1, 0, 0, 0, 0, 0, 0, 0], [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 76.8], null, null, null, null],
  ["Drogerie", "Alltag", [57.5, 57.85, 38.31, 66.03, 72.62, 52.72, 54.4, 32.21, 28.04, 35.56, 26.49, 40.68], [41.04, 40.61, 49.81, 52.59, 57.61, 52.53, 70.13, 61.8, 61.74, 25.82, 45.77, 26.14], [31, 33], [18.14, 17.75], null, [[35.89, -12.71, 0], ["ByCount"]]],
  ["Parken", "Mobilität", [6.4, 6.28, 9.09, 6.33, 8.64, 10.14, 10.46, 7.16, 7.34, 7.63, 7.65, 7.68], [12.07, 11.79, 12.31, 6.51, 6.04, 8.7, 10.74, 9.77, 11.14, 2.76, 4.2, 6.17], [24, 21], [3.95, 4.87], null, [[-13.22, 20.62, 0], ["ByAverage"]]],
  ["Werkstatt", "Mobilität", [103.33, 0, 0, 1290, 0, 0, 0, 0, 0, 0, 0, 93.06], [103.93, 0, 0, 0, 0, 0, 105.11, 0, 0, 0, 0, 102.83], [3, 3], [495.46, 103.96], null, { day: "18.03.", payee: "Autohaus Muster", amount: 1290 }],
  ["Restaurant", "Alltag", [94.91, 119, 135.83, 145.75, 157.49, 157.93, 120.9, 171.6, 156.47, 123.98, 86.21, 80.93], [119.77, 128.57, 94.25, 90.52, 100.93, 82.59, 118.18, 88.22, 81.05, 63.39, 58.02, 33.29], [34, 22], [45.62, 48.13], null, [[-562.46, 70.24, 0], ["ByCount"]]],
  ["Musikschule", "Kinder", [48, 48, 48, 0, 48, 48, 48, 48, 0, 48, 48, 48], [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], [10, 0], [48, null], null, "EndedCategory"],
  ["Tanken", "Mobilität", [224.89, 223.08, 221.43, 249.4, 240.31, 208.76, 256.85, 176.94, 144.17, 163.7, 187.16, 177.81], [185.78, 174.42, 185.71, 173.15, 183.2, 187.48, 180.65, 168.49, 207.11, 113.25, 130.02, 118.88], [43, 33], [57.55, 60.85], null, [[-592, 125.64, 0], ["ByCount"]]],
  ["Garten", "Wohnen", [31.62, 50.68, 0, 33.6, 52.76, 0, 51.73, 29.13, 39.99, 0, 48.87, 52.52], [32, 0, 0, 0, 28.42, 0, 0, 27.25, 0, 0, 0, 41.82], [9, 4], [43.43, 32.37], null, "TooFewBookings"],
  ["Bücher", "Freizeit", [31.05, 36.15, 24.39, 28.09, 42.28, 38.53, 36.18, 15.13, 23, 16.6, 12.95, 20.57], [10.05, 13.28, 11.06, 11.95, 21.92, 0, 16.96, 21.37, 14.27, 20.56, 15.25, 12.85], [19, 11], [17.1, 15.41], null, [[-130.05, -25.35, 0], ["ByCount"]]],
  ["Geschenke", "Freizeit", [77.26, 76.32, 55.89, 88.7, 70.4, 27.99, 33.88, 25.01, 27.46, 29.44, 42.88, 44.91], [59.92, 51.74, 73.18, 36.47, 19.6, 20.93, 31.16, 36.54, 39.64, 20.57, 23.1, 41.6], [17, 15], [35.3, 30.3], null, [[-65.6, -80.09, 0], ["ByAverage", "ByCount"]]],
  ["Zahnarzt", "Gesundheit", [89.75, 0, 0, 0, 0, 0, 104.15, 0, 0, 0, 0, 75.07], [60.77, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 68.44], [3, 2], [89.66, 64.6], null, "TooFewBookings"],
  ["Apotheke", "Gesundheit", [53.96, 32.81, 45.11, 33.33, 17.32, 25.78, 28.29, 16.33, 13.18, 23.21, 13.3, 9.56], [38.13, 16.91, 11.66, 9.06, 18.51, 20.08, 24.81, 10.37, 19.75, 15.33, 17.68, 11.37], [16, 13], [19.51, 16.44], null, [[-53.92, -44.6, 0], ["ByCount", "ByAverage"]]],
  // Ohne Veränderung: zählt in „Davor“ und „Jetzt“, steht aber in keinem Abschnitt.
  ["Büchereiausweis", "Freizeit", [74.5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], [74.5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], [1, 1], [74.5, 74.5], null, "TooFewBookings"],
];

/// Die Id der Kategorie an dieser Stelle der Skizze.
export const trendCategoryId = (index) => guid(5200 + index);
/// Die Id ihrer großen Buchung.
export const trendBookingId = (index) => guid(5300 + index);

/// Ein langer Kategoriename und Payee für Invariante 4 (Text nur mit Ellipse und `title` gekürzt).
export const LONG_TREND_CATEGORY = "Zahnarzt, Brille und alles andere rund um die Gesundheit der ganzen Familie";
const LONG_PAYEE = "Elektro Beispiel und Söhne Haushaltsgeräte Fachmarkt GmbH und Co. KG";

function causeOf(index, cause, more, months, payee) {
  if (typeof cause === "string") return cause;
  if (Array.isArray(cause)) {
    const [[count, average, refunds], Drivers] = cause;
    return { BrokenDown: { CountPart: eur(count), AveragePart: eur(average), RefundPart: eur(refunds), Drivers } };
  }
  const [day, month] = cause.day.split(".");
  const inMonth = (more ? months.now : months.before).find((key) => key.slice(5, 7) === month) ?? months.now[0];
  return { MainlyOneBooking: { EntryId: trendBookingId(index), Date: `${inMonth.slice(0, 8)}${day}T00:00:00`, Payee: payee ?? cause.payee, Amount: eur(cause.amount) } };
}

/// Der Report für den Zeitraum. `long`: „Haushaltsgeräte“ und seine große Buchung tragen lange Namen. `startsIn`: Monat der
/// ersten Buchung, wenn das Kassenbuch erst im Vergleichszeitraum oder danach beginnt.
export function trendFor(first, last, { long = false, startsIn = null } = {}) {
  const from = indexOf(first);
  const to = indexOf(last);
  const now = Array.from({ length: to - from + 1 }, (_, i) => from + i);
  const back = Math.ceil(now.length / 12) * 12;
  const months = { now: now.map(monthKey), before: now.map((i) => monthKey(i - back)) };
  // Die Skizze beginnt mit Dezember.
  const spending = (amounts) => {
    const values = now.map((i) => amounts[(i + 1) % 12]);
    return { Monthly: values.map(eur), Sum: eur(sum(values)) };
  };
  const rows = ROWS.map(([name, Group, before, current, counts, averages, refunds, cause], index) => {
    const SpendingBefore = spending(before);
    const SpendingNow = spending(current);
    const difference = cents(SpendingNow.Sum.Amount - SpendingBefore.Sum.Amount);
    const bookings = (side) => ({
      Count: counts[side],
      AverageAmount: averages[side] === null ? null : eur(averages[side]),
      Refunded: eur(refunds?.[side] ?? 0),
    });
    const isLong = long && name === "Haushaltsgeräte";
    return {
      Name: isLong ? LONG_TREND_CATEGORY : name,
      SpendingBefore,
      SpendingNow,
      Difference: eur(difference),
      Category: counts && {
        CategoryId: trendCategoryId(index),
        Group,
        BookingsBefore: bookings(0),
        BookingsNow: bookings(1),
        Cause: causeOf(index, cause, difference > 0, months, isLong ? LONG_PAYEE : null),
      },
    };
  }).sort((a, b) => b.Difference.Amount - a.Difference.Amount);
  const comparisonStart = months.before[0];
  return {
    MonthsBefore: months.before,
    MonthsNow: months.now,
    SumBefore: eur(sum(rows.map((r) => r.SpendingBefore.Sum.Amount))),
    SumNow: eur(sum(rows.map((r) => r.SpendingNow.Sum.Amount))),
    Rows: rows,
    LedgerStartsIn: startsIn && startsIn > comparisonStart ? startsIn : null,
  };
}

/// Beantwortet `getSpendingTrendReport` für jeden angefragten Zeitraum. `error`: Ablehnung, `delayMs`: Wartezeit davor.
export async function mockTrend(page, options = {}) {
  await page.route("**/api/BudgetApi/getSpendingTrendReport", async (route) => {
    const [query] = JSON.parse(route.request().postData() ?? "[]");
    if (options.delayMs) await new Promise((done) => setTimeout(done, options.delayMs));
    if (options.error) return json(route, { Error: options.error });
    return json(route, { Ok: trendFor(query.FirstMonth, query.LastMonth, options) });
  });
}
