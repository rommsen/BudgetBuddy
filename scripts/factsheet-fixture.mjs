// scripts/factsheet-fixture.mjs
//
// Antworten der Steckbriefe (factsheets-rxszj) im Browser: rein synthetisch, angelehnt an die Daten der Skizze.
// Anbieter, Nummern, Links und Personen sind erfunden (das Repo ist öffentlich). Die Termine liegen relativ zum
// Berliner Kalendertag, damit „bald“ (Kündigungstag in den nächsten 30 Tagen) stabil bleibt. `mockFactsheets` hält
// einen eigenen Stand: Speichern, Löschen, „Keiner nötig“ und „Zurückholen“ ändern ihn, das nächste Lesen zeigt ihn.

const guid = (n) => `00000000-0000-0000-0000-${String(n).padStart(12, "0")}`;
const json = (route, body) => route.fulfill({ contentType: "application/json", body: JSON.stringify(body) });
const eur = (amount) => ({ Amount: amount, Currency: "EUR" });

/// Ein langer Kategoriename im Eingangskorb (Invariante 4: Text nur mit Ellipse und `title` gekürzt).
export const LONG_FACTSHEET_CATEGORY = "Berufsunfähigkeit und Grundfähigkeit mit einem sehr langen Namen für die Zeile im Korb";

/// Der Berliner Kalendertag plus `days` als "YYYY-MM-DDT00:00:00".
const day = (days, months = 0) => {
  const [y, m, d] = new Date().toLocaleDateString("en-CA", { timeZone: "Europe/Berlin" }).split("-").map(Number);
  const date = new Date(Date.UTC(y, m - 1 + months, d + days));
  return `${date.toISOString().slice(0, 10)}T00:00:00`;
};

export const PERSONS = [
  { Id: guid(9801), Name: "Erika", Position: 1 },
  { Id: guid(9802), Name: "Max", Position: 2 },
];

const sheet = (n, o) => ({
  Factsheet: {
    Id: guid(9900 + n), CategoryId: guid(9950 + (o.cat ?? n)), Kind: o.kind, State: o.state ?? "Running",
    Provider: o.provider ?? null, CustomerNumber: o.nr ?? null, RunsUntil: o.until ?? null, RenewsByMonths: o.renew ?? null,
    NoticePeriod: o.notice ?? null, PortalUrl: o.portal ?? null, CancellationUrl: o.cancel ?? null,
    DocumentsUrl: o.docs ?? null, Note: o.note ?? null,
    PersonId: o.person ?? null, CreatedAt: "2026-12-01T00:00:00", ChangedAt: "2026-12-01T00:00:00",
  },
  CategoryName: o.category, GroupName: o.group, Anchor: "Active",
  Target: o.amount == null ? null : { Goal: eur(o.amount), Rhythm: o.rhythm ?? { Months: 1 }, MonthlyValue: eur(o.amount) },
  PersonName: o.person === PERSONS[0].Id ? "Erika" : o.person === PERSONS[1].Id ? "Max" : null,
  Deadline: o.deadline ?? "NoDeadline", FactsheetsOnCategory: o.onCategory ?? 1,
});

const cancelBy = (lastDays, periodMonths) => ({ CancelBy: [day(lastDays, periodMonths), day(lastDays)] });

/// Ein Steckbrief im Lesemodell an einer beliebigen Kategorie `categoryId` (factsheets-zpdet: Zeile im Kategorie-Detail
/// des Budgets, dessen Kategorien andere Ids haben). `o` wie bei den Steckbriefen der Skizze.
export const factsheetOn = (n, categoryId, o) => {
  const view = sheet(n, o);
  return { ...view, Factsheet: { ...view.Factsheet, CategoryId: categoryId } };
};

/// Kündigen bis in `lastDays` Tagen, Periode `periodMonths` Monate danach.
export const cancelByIn = cancelBy;


/// Die Steckbriefe der Skizze in der Folge von BBs Kategorienliste.
const FACTSHEETS = () => [
  sheet(1, { category: "Haftpflicht", group: "Versicherungen", kind: "Insurance", provider: "Lindwurm Versicherung", amount: 118,
    rhythm: { Years: 1 }, until: day(16, 3), renew: 12, notice: { Count: 3, Unit: "NoticeMonths" }, nr: "HV-204-118-77",
    portal: "https://portal.lindwurm.example", cancel: "https://lindwurm.example/kuendigen",
    docs: "https://paperless.example/documents?correspondent__id__in=16", note: "Familie, Deckung 10 Mio. €",
    person: PERSONS[0].Id, deadline: cancelBy(16, 3) }),
  sheet(2, { category: "Streaming", group: "Medien + Software", kind: "Subscription", provider: "Kinoflux", amount: 12.99,
    notice: { Count: 1, Unit: "NoticeMonths" }, person: PERSONS[0].Id, deadline: { CancelAnytime: day(31) } }),
  sheet(3, { category: "Musik", group: "Medien + Software", kind: "Subscription", provider: "Tonwerk", amount: 10.99, until: day(167, 1),
    renew: 12, notice: { Count: 1, Unit: "NoticeMonths" }, person: PERSONS[1].Id, deadline: cancelBy(167, 1) }),
  sheet(4, { category: "Strom", group: "Wohnen", kind: "OtherContract", provider: "Stadtwerk Nordtal", amount: 127, until: day(33, 1),
    renew: 12, notice: { Count: 6, Unit: "NoticeWeeks" }, nr: "7700 1234 56", person: PERSONS[1].Id, deadline: cancelBy(33, 1) }),
  sheet(5, { category: "Internet", group: "Wohnen", kind: "OtherContract", state: "Cancelled", provider: "Glasnetz Süd", amount: 49.99,
    until: day(47), renew: 12, notice: { Count: 3, Unit: "NoticeMonths" }, deadline: { EndsOn: day(47) } }),
  sheet(6, { cat: 6, category: "Handy", group: "Alltag", kind: "OtherContract", provider: "Wellenfunk Mobil", amount: 49.98, until: day(77, 1),
    renew: 12, notice: { Count: 1, Unit: "NoticeMonths" }, person: PERSONS[0].Id, deadline: cancelBy(77, 1), onCategory: 2 }),
  sheet(7, { cat: 6, category: "Handy", group: "Alltag", kind: "OtherContract", provider: "Funkfeld", amount: 49.98, until: day(247, 1),
    renew: 12, notice: { Count: 1, Unit: "NoticeMonths" }, person: PERSONS[1].Id, deadline: cancelBy(247, 1), onCategory: 2 }),
  sheet(8, { category: "Schulgeld", group: "Ausbildung/Karriere", kind: "Free", amount: 180, note: "Lastschrift zum 1." }),
  sheet(9, { category: "Fitness", group: "Sport", kind: "Subscription", state: "Ended", provider: "Kraftraum 24" }),
];

/// Eine Kategorie ohne Steckbrief; `target` wie im Lesemodell (factsheets-n5b2z), ohne Angabe ohne Target.
const cat = (n, name, group, target = null) => ({ CategoryId: guid(9700 + n), CategoryName: name, GroupName: group, Target: target });

/// Das Target von „Hausrat“ im Eingangskorb: 120 € im Jahr.
export const HAUSRAT_TARGET = { Goal: eur(120), Rhythm: { Years: 1 }, MonthlyValue: eur(10) };

const INBOX = () => [
  cat(1, "Hausrat", "Versicherungen", HAUSRAT_TARGET), cat(2, "Kfz-Versicherung", "Versicherungen"), cat(3, "Rechtsschutz", "Versicherungen"),
  cat(4, LONG_FACTSHEET_CATEGORY, "Versicherungen"), cat(5, "Zahnzusatz", "Versicherungen"),
  cat(6, "Zeitung digital", "Medien + Software"), cat(7, "Cloud-Speicher", "Medien + Software"),
  cat(8, "Rundfunkbeitrag", "Wohnen"), cat(9, "Essen/Einkaufen", "Alltag"), cat(10, "Friseur", "Alltag"),
  cat(11, "Turnverein", "Sport"),
];

const NOT_NEEDED = () => [cat(12, "Drogerie", "Alltag")];

/// Mockt `FactsheetApi` mit eigenem Stand. `empty`: noch kein Steckbrief (Tweak „leer“ der Skizze). `firstOn`: die
/// Kategorie-Id des ersten Steckbriefs („Lindwurm Versicherung“), damit ihn die Zeile im Kategorie-Detail einer
/// Budget-Kategorie zeigt (factsheets-zpdet). `documents: false`: der erste Steckbrief ohne Unterlagen-Link
/// (factsheets-kc3gf). Gibt den Stand zurück (`state.saves` zählt die Speicheraufrufe).
export async function mockFactsheets(page, { empty = false, firstOn = null, documents = true } = {}) {
  const all = FACTSHEETS();
  if (firstOn) all[0] = { ...all[0], Factsheet: { ...all[0].Factsheet, CategoryId: firstOn } };
  if (!documents) all[0] = { ...all[0], Factsheet: { ...all[0].Factsheet, DocumentsUrl: null } };
  const state = {
    factsheets: empty ? [] : all,
    inbox: INBOX(),
    notNeeded: NOT_NEEDED(),
    saves: [],
    next: 100,
  };
  const overview = () => ({ Factsheets: state.factsheets, CategoriesWithoutFactsheet: state.inbox, NoFactsheetNeeded: state.notNeeded });
  await page.route("**/api/FactsheetApi/getFactsheetOverview", (r) => json(r, { Ok: overview() }));
  await page.route("**/api/FactsheetApi/getPersons", (r) => json(r, { Ok: PERSONS }));
  await page.route("**/api/FactsheetApi/saveFactsheet", (r) => {
    const [save] = JSON.parse(r.request().postData() ?? "[]");
    state.saves.push(save);
    const known = state.inbox.find((c) => c.CategoryId === save.CategoryId);
    // `Target` ist `{ NewFactsheet: id }` oder `{ ExistingFactsheet: id }`: die Id kommt immer aus dem Client
    // (factsheets-grmc9).
    const { Target: target, ...fields } = save;
    const id = target?.NewFactsheet ?? target?.ExistingFactsheet ?? guid(state.next++);
    const view = {
      Factsheet: { ...fields, Id: id, CreatedAt: "2026-12-15T00:00:00", ChangedAt: "2026-12-15T00:00:00" },
      CategoryName: known?.CategoryName ?? "Kategorie", GroupName: known?.GroupName ?? "Gruppe", Anchor: "Active", Target: known?.Target ?? null,
      PersonName: null, Deadline: "NoDeadline", FactsheetsOnCategory: 1,
    };
    state.factsheets = [...state.factsheets.filter((v) => v.Factsheet.Id !== id), view];
    state.inbox = state.inbox.filter((c) => c.CategoryId !== save.CategoryId);
    return json(r, { Ok: id });
  });
  await page.route("**/api/FactsheetApi/deleteFactsheet", (r) => {
    const [id] = JSON.parse(r.request().postData() ?? "[]");
    state.factsheets = state.factsheets.filter((v) => v.Factsheet.Id !== id);
    return json(r, { Ok: [] });
  });
  await page.route("**/api/FactsheetApi/markNoFactsheetNeeded", (r) => {
    const [id] = JSON.parse(r.request().postData() ?? "[]");
    state.notNeeded = [...state.notNeeded, ...state.inbox.filter((c) => c.CategoryId === id)];
    state.inbox = state.inbox.filter((c) => c.CategoryId !== id);
    return json(r, { Ok: [] });
  });
  await page.route("**/api/FactsheetApi/unmarkNoFactsheetNeeded", (r) => {
    const [id] = JSON.parse(r.request().postData() ?? "[]");
    state.inbox = [...state.inbox, ...state.notNeeded.filter((c) => c.CategoryId === id)];
    state.notNeeded = state.notNeeded.filter((c) => c.CategoryId !== id);
    return json(r, { Ok: [] });
  });
  return state;
}
