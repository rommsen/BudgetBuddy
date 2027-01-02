// scripts/layout-states.mjs
//
// Die Zustände des Layout-Sweeps (infrastructure-nx14s): je Seite der Grundzustand, je Art von Ebene (Sheet, Dialog,
// Popover, Panel) ein offener je Seite, dazu Zustände mit Bugbezug, dessen Lage kein anderer zeigt. Varianten derselben
// Lage (anderer Inhalt, gleiche Geometrie) hat infrastructure-s4w7k gestrichen, die Obergrenze steht in
// `scripts/gate-scope.mjs` (`MAX_LAYOUT_STATES`). Ein neuer Layoutbug erweitert einen bestehenden Zustand (oder bekommt
// in `layout-invariants.mjs` eine Invariante), keinen eigenen Test je Komponente (Doktrin Punkt 5 und 8).
//
// Ein Zustand: `name`, `route`, `widths`, `mock(page)` (rein synthetische Antworten per `page.route`),
// `open(page, { width, mobile })` stellt den Zustand her und wartet auf ihn. Optional: `primary(page)` (der
// Primärknopf einer Ebene, Invarianten 5 und 7, je Breite auch `null`), `reach(page)` (was ohne Scrollen
// sichtbar bleiben muss), `keyboard: { focus, reach }` (Invariante 7 mit offener Tastatur: `focus` bekommt den
// Fokus, `reach` bleibt im Bild), `deferred: { api, body, loaded }` (eine verzögerte Antwort, Invariante 9),
// `height` (Höhe des Viewports), `checks` (nur diese Invarianten). Die Fixtures tragen lange Namen und große
// Beträge (Invariante 4).

import { HANDY_WIDTH, measure, PC_WIDTH, settle } from "./layout-invariants.mjs";
import { mockCapture } from "./ledger-capture-fixture.mjs";
import { mockReport } from "./report-fixture.mjs";
import { mockWealth } from "./wealth-fixture.mjs";
import { LONG_TREND_CATEGORY, mockTrend } from "./trend-fixture.mjs";
import { cancelByIn, factsheetOn, mockFactsheets } from "./factsheet-fixture.mjs";
import { clickPosition, DIREKT, direktView, geldmarktView, mockDepot, openPositions, rememberAccount } from "./depot-fixture.mjs";
import { buildAccountsFixture, buildBalancesFixture, buildCategoriesFixture, buildEntryFixture, CATEGORY_IDS, entriesPage, fixtureGuid, mockFilterBarApi } from "./ledger-filter-bar.mjs";
import { expectedIncome, mockExpectedIncomes } from "./expected-income-fixture.mjs";
import {
  mockRulesPage, openAllRuleCategories, openRuleForm, ruleCategory, ruleCollision, ruleConflict, ruleFixture, ruleHit, ruleHitSummary, ruleNewAmount, rulePrecedence, rulesUndecided,
} from "./rule-fixture.mjs";
import { LENA_ID, MAX_ID, mockPush, mockUsers, notifications, openQuestion, rememberUser, user, USERS } from "./user-fixture.mjs";

/// Die schmalste Breite, für die der Styleguide verlangt, dass alles im Bild bleibt (§2, Zeile 2 der Handy-Zeile).
const NARROW_WIDTH = 320;
/// Die Breite, bei der `kassenbuch-detail` das Sheet „Neues Papier im Depot“ zeigt (ledger-qj7tk).
const DEPOT_SHEET_WIDTH = 390;
/// Die Breiten, bei denen `kassenbuch-detail` das Sheet „Konto“ zeigt (ledger-t0na2): 320 px und knapp unter 412 px, die
/// dort das Detail zeigen; was bei 411 px passt, passt auch bei 412.
const ACCOUNT_SHEET_WIDTHS = [NARROW_WIDTH, 411];
/// Die Breiten, bei denen `kassenbuch-detail` das Formular „Jeden Monat erwarten“ zeigt (budgeting-sctz7): am Handy im
/// Sheet, am PC im Panel.
const EXPECTED_FORM_WIDTHS = [413, 1439];

const eur = (amount) => ({ Amount: amount, Currency: "EUR" });
const guid = (n) => `00000000-0000-0000-0000-${String(n).padStart(12, "0")}`;
const W = (c, v) => ({ [c]: v });
const json = (route, body) => route.fulfill({ contentType: "application/json", body: JSON.stringify(body) });
const frames = (page) => page.evaluate(() => new Promise((done) => requestAnimationFrame(() => requestAnimationFrame(done))));

// ============================================================
// Was jede Seite lädt
// ============================================================

const NAV_ACCOUNTS = {
  Accounts: [
    { Id: fixtureGuid(8001), Name: "Girokonto", Kind: "LedgerBankAccount", YnabAccountId: null, Closed: false, OnBudget: true },
    { Id: fixtureGuid(8002), Name: "Kreditkarte mit einem sehr langen Namen für die Seitenleiste", Kind: "LedgerBankAccount", YnabAccountId: null, Closed: false, OnBudget: true },
    { Id: fixtureGuid(8003), Name: "Bar", Kind: "LedgerCashAccount", YnabAccountId: null, Closed: false, OnBudget: true },
  ],
  DefaultAccountId: fixtureGuid(8001),
};

/// Die Aufrufe, die die App auf jeder Seite macht (Navigation, Sync-Stand, Einstellungen). Spätere Routen
/// überschreiben sie (Playwright lässt die zuletzt registrierte gewinnen).
async function mockApp(page) {
  // infrastructure-hndrc: ohne gemerkten Nutzer stünde „Wer bist du?“ vor jeder Seite. Roman steht am Eintrag
  // „Einstellungen“ der Seitenleiste.
  await mockUsers(page);
  await page.route("**/api/SettingsApi/getSettings", (r) =>
    json(r, { Comdirect: null, DefaultAccountId: null, QuickAddAccountId: null, Sync: { DaysToFetch: 14, AutoFetchEnabled: true, AutoFetchIntervalMinutes: 360 }, Ing: null, Consors: null })
  );
  await page.route("**/api/SyncApi/getBankConnectionStatus", (r) => json(r, "BankConnected"));
  // design-system-bf7ry: ohne Version vom Server fliegt Buddy nach dem Laden nicht.
  await page.route("**/api/ServerInfoApi/getServerVersion", (r) => json(r, null));
  await page.route("**/api/SyncApi/getCurrentSession", (r) => json(r, null));
  // design-system-de2yr: Buddys Gesicht liest beim Start auf jeder Seite den laufenden Monat, hier ohne Kategorien und grün.
  // Am Kontext statt an der Seite: so gewinnt der Monat eines Zustands auch, wenn dieser `mockApp` ein zweites Mal ruft.
  await page.context().route("**/api/BudgetApi/getBudgetMonth", (r) => {
    const [key] = JSON.parse(r.request().postData() ?? "[]");
    return json(r, { Ok: { ...budgetMonth(key), ToBeBudgeted: eur(0), Groups: [] } });
  });
  // categorization-enp54: das Regel-Formular aus einer Buchung (Kassenbuch, Durchgehen) zeigt, ob die Regel greift.
  await page.route("**/api/RulesApi/testRuleOnEntry", (r) => json(r, { Ok: true }));
  // budgeting-w9yt4: ohne Pins; der Pin-Knopf im Kategorie-Detail steht damit in jedem Zustand des Budgets.
  await page.route("**/api/BudgetApi/getPinnedCategories", (r) => json(r, { Ok: [] }));
  // budgeting-sctz7: Kassenbuch, Durchgehen und Einstellungen lesen die erwarteten Einnahmen. Ohne hinterlegte heißt die
  // Zeile im Detail eines Eingangs „Jeden Monat erwarten“.
  await mockExpectedIncomes(page);
  // factsheets-zpdet: das Budget liest beim Betreten die Steckbriefe für die Zeile im Kategorie-Detail. Ohne Steckbrief
  // und ohne Eingangskorb fehlt die Zeile; `budget-buchungen` zeigt sie.
  await page.route("**/api/FactsheetApi/getFactsheetOverview", (r) =>
    json(r, { Ok: { Factsheets: [], CategoriesWithoutFactsheet: [], NoFactsheetNeeded: [] } })
  );
  await page.route("**/api/BudgetApi/getTargetCheck", (r) => json(r, { Ok: { Month: "2026-11-01", Today: "2026-11-06", Categories: [] } }));
  await page.route("**/api/BookingSettingsApi/getCategories", (r) =>
    json(r, { Ok: [...buildCategoriesFixture(), { Id: { YnabCategoryId: guid(2) }, Name: LONG_CATEGORY, GroupName: "Alltag", Available: eur(12345.67) }] })
  );
  // Die Seitenleiste lädt Konten und Stände beim Start auf jeder Seite (design-system-k6kfw): ein langer Name
  // und ein negativer Stand für Invariante 4.
  await page.route("**/api/LedgerApi/getLedgerAccounts", (r) => json(r, NAV_ACCOUNTS));
  // Die Zahl an der Übersicht in Rail und Seitenleiste lädt beim Start auf jeder Seite (ledger-s1weh): keine offene
  // Buchung, also kein Zähler. Seiten mit eigener Liste überschreiben die Antwort.
  await page.route("**/api/LedgerApi/getLedgerEntriesPage", (r) =>
    json(r, { Entries: [], TotalCount: 0, TotalAmount: eur(0), DeletedCount: 0, NeedsReviewCount: 0, QuestionCounts: [], WithoutCategoryCount: 0 })
  );
  // ledger-g6jy5: keine offene Frage, also kein Eintrag dazu in „Zu tun“.
  await page.route("**/api/LedgerApi/getOpenQuestionEntries", (r) => json(r, []));
  await page.route("**/api/LedgerApi/getLedgerAccountBalances", (r) =>
    json(r, NAV_ACCOUNTS.Accounts.map((a, i) => ({ AccountId: a.Id, Balance: eur(i === 1 ? -31240.4 : 123456.78) })))
  );
  // ledger-t0na2: die Übersicht lädt den Bankvergleich für die Hinweise unter den Konten mit; hier stimmt alles.
  await page.route("**/api/LedgerApi/getBankComparison", (r) => json(r, []));
  // ledger-rd7gb: Monatssummen und Abrufläufe laden mit den Kontoständen, auch im Durchgehen (geteiltes Kassenbuch-Modell).
  await page.route("**/api/LedgerApi/getLedgerMonthFlow", (r) => json(r, { Ok: { Inflow: eur(0), Outflow: eur(0) } }));
  await page.route("**/api/SyncApi/getSyncHistory", (r) => json(r, []));
  // Die Einstellungen laden beim Start der App ihre Konten (`getBudgetAccounts`, Karte „Konten“ und ING). ledger-fb961
  // nahm diese Antwort mit dem Kassenbuch heraus, seitdem brach jeder Zustand außerhalb des Kassenbuchs mit „nicht
  // gemockt“ ab (gefunden in ledger-zhcmq).
  await page.route("**/api/LedgerApi/getBudgetAccounts", (r) =>
    json(r, {
      Ok: [
        { Id: { YnabAccountId: fixtureGuid(7001) }, Name: "Tagesgeld", Balance: eur(0), OnBudget: true, Closed: false },
        { Id: { YnabAccountId: fixtureGuid(7002) }, Name: "Bargeld", Balance: eur(0), OnBudget: true, Closed: false },
      ],
    })
  );
  // ledger-pjqs6, ledger-fb961: das Kassenbuch liest die Sicht „Übertragsziele“ mit der Kassenbuch-Konto-Id.
  await page.route("**/api/LedgerApi/getTransferTargets", (r) =>
    json(r, [
      { AccountId: { LedgerAccountId: fixtureGuid(7101) }, Name: "Tagesgeld", Balance: eur(0), YnabAccountId: { YnabAccountId: fixtureGuid(7001) } },
      { AccountId: { LedgerAccountId: fixtureGuid(7102) }, Name: "Bargeld", Balance: eur(0), YnabAccountId: { YnabAccountId: fixtureGuid(7002) } },
    ])
  );
}

// ============================================================
// Budget
// ============================================================

export const LONG_CATEGORY = "Eine Kategorie mit einem sehr langen Namen, der am Handy abgeschnitten werden muss";
const CURRENT = "2026-11-01";
const MONTHS = ["2026-10-01", CURRENT, "2026-12-01"];
const monthly = (goal) => ({ Goal: eur(goal), Rhythm: { Months: 1 }, Kind: "Need", Date: null, NeedsWholeAmount: true, Day: 15, CreatedIn: null });
const category = (n, name, assigned, activity, available, extra = {}) => ({
  Id: guid(n),
  Name: name,
  Assigned: eur(assigned),
  Activity: eur(activity),
  Available: eur(available),
  Underfunded: null,
  Target: null,
  Pause: null,
  ...extra,
});

const budgetMonth = (key) => ({
  Month: key,
  ToBeBudgeted: eur(-12345.67),
  CopiedAt: null, MonthOverspent: null, PreviousMonthOverspent: null, MonthOverspentParts: null, PreviousMonthOverspentParts: null,
  Groups: [
    {
      Name: "Alltag",
      Categories: [
        category(1, "Essen", 0, -921.1, -12.5, { Target: monthly(1600), Underfunded: eur(1600) }),
        category(2, LONG_CATEGORY, 12345.67, -9876.54, 12345.67, {
          Target: { Goal: eur(12160), Rhythm: { Months: 11 }, Kind: "Need", Date: null, NeedsWholeAmount: true, Day: null, CreatedIn: null },
          Underfunded: eur(12160),
        }),
        category(3, "Kleidung", 1600, 0, 1600, { Target: monthly(1600), Underfunded: eur(0) }),
        category(4, "Reise", 0, 0, 0, { Target: monthly(1600), Underfunded: eur(1600), Pause: "PausedInBb" }),
        category(5, "Urlaub", 0, 0, 0),
      ],
    },
    // budgeting-me13q: die letzten sechs Rücklagen mit Fehlbetrag, damit „Braucht dich“ im Panel ohne Auswahl über fünf
    // Kategorien hinausgeht und die Zeile „Alle 7 mit Fehlbetrag“ steht.
    {
      Name: "Rücklagen mit einem langen Gruppennamen",
      Categories: Array.from({ length: 30 }, (_, i) =>
        category(10 + i, `Kategorie ${i + 1}`, 10, 0, 10, i >= 24 ? { Target: monthly(60), Underfunded: eur(50) } : {})
      ),
    },
  ],
});
const BUDGET_ORDER = budgetMonth(CURRENT).Groups.flatMap((g) => g.Categories.map((c) => c.Id));
/// Derselbe Monat ohne Kategorie im Minus: die Übersicht zeigt dann kein „Überzogen“.
const budgetMonthWithoutOverdrawn = (key) => {
  const month = budgetMonth(key);
  return {
    ...month,
    Groups: month.Groups.map((g) => ({
      ...g,
      Categories: g.Categories.map((c) => (c.Available.Amount < 0 ? { ...c, Available: eur(0) } : c)),
    })),
  };
};

/// budgeting-wht0m: bei diesen Breiten decken erwartete Einnahmen das Minus, derselbe Zustand steht dort gelb. Bei seinen
/// übrigen Breiten bleibt er rot, beide Fälle werden gemessen (kein eigener Zustand, `MAX_LAYOUT_STATES`).
const COVERED_WIDTHS = [413, 1439];
const isCovered = (page, widths = COVERED_WIDTHS) => widths.includes(page.viewportSize().width);
/// Der Kopf mit fünfstelligen Beträgen: 768 px ist am PC am engsten, ab 1440 px steht der Knopf zur Überziehung daneben.
const COVERED_HEAD_WIDTHS = [413, 768, 1441];

/// Derselbe Monat mit Zu verteilen über 0 (budgeting-q8m4z): „Zu tun“ trägt dann keinen Eintrag „Zu verteilen ist im
/// Minus“ und ist so lang wie sein Platzhalter. Für Zustände, die anderes prüfen als diesen Eintrag.
const budgetMonthPositive = (key) => ({ ...budgetMonth(key), ToBeBudgeted: eur(12345.67) });

const categoryEntries = Array.from({ length: 12 }, (_, i) => ({
  EntryId: `00000000-0000-0000-0001-${String(i + 1).padStart(12, "0")}`,
  AccountId: "00000000-0000-0000-0002-000000000001",
  AccountName: "Gemeinsames Girokonto mit langem Namen",
  Date: "2026-11-05T00:00:00.0000000",
  Payee: i === 0 ? "Ein Empfänger mit einem sehr langen Namen, der nicht in eine Zeile passt" : `Empfänger ${i + 1}`,
  Amount: eur(i === 0 ? -12345.67 : -1 - i),
  IsSplitShare: i === 1,
}));

const historyMovement = (n, origin, latest, extra = {}) => ({
  Movement: {
    MovementId: guid(300 + n),
    ApplicationId: guid(400 + n),
    OccurredAt: "2026-11-03T09:30:00.0000000Z",
    UserName: "Lena",
    Origin: { Decision: origin },
    Month: CURRENT,
    CategoryId: guid(1),
    CategoryName: "Essen",
    OldAssigned: eur(1550),
    NewAssigned: eur(12345.67),
    Counterpart: null,
    Latest: latest,
    ReplacedBy: null,
    ...extra,
  },
});
const categoryHistory = {
  Entries: [
    historyMovement(1, "MoneyAssigned", { Failed: "YNAB hat die Zuweisung abgelehnt, weil das Budget gerade von einer anderen Sitzung geändert wird" }),
    historyMovement(2, "MoneyMoved", "Written", { Counterpart: LONG_CATEGORY }),
    historyMovement(3, "TargetsApplied", "Written"),
  ],
  Spending: ["2026-06-01", "2026-07-01", "2026-08-01", "2026-09-01", "2026-10-01", CURRENT].map((month, i) => ({
    Month: month,
    Activity: eur(i === 3 ? 85 : -12345.67 * (i + 1)),
  })),
};

const previewLine = (n, name) => ({
  CategoryId: guid(n),
  CategoryName: name,
  GroupName: "Alltag",
  OldAssigned: eur(12345.67),
  Underfunded: eur(12160),
  NewAssigned: eur(24505.67),
  Target: monthly(12160),
});
const targetsPreview = {
  Month: CURRENT,
  Lines: [previewLine(2, LONG_CATEGORY), ...Array.from({ length: 39 }, (_, i) => previewLine(10 + i, `Kategorie ${i + 1}`))],
  Skipped: [{ CategoryId: guid(4), CategoryName: "Reise, pausiert bis zum nächsten Frühjahr", Underfunded: eur(1600) }],
  Total: eur(474240),
  ToBeBudgeted: eur(5000),
  ToBeBudgetedAfter: eur(-469240),
  CommandId: null,
};

const generalMovement = (n, group, origin, name, latest, counterpart = null) => ({
  Movement: {
    MovementId: guid(500 + n),
    ApplicationId: guid(group),
    OccurredAt: "2026-11-03T09:30:00.0000000Z",
    // Ein Name an der Grenze von 30 Zeichen bricht im Kürzel um (infrastructure-hndrc).
    UserName: group === 11 ? "Annemarie Mustermann-Beispiels" : "Lena",
    Origin: { Decision: origin },
    Month: CURRENT,
    CategoryId: guid(600 + n),
    CategoryName: name,
    OldAssigned: eur(1500),
    NewAssigned: eur(12345.67),
    Counterpart: counterpart,
    Latest: latest,
    ReplacedBy: null,
  },
});
const budgetHistory = [
  generalMovement(1, 11, "MoneyMoved", LONG_CATEGORY, "Written", "Essen/Einkaufen"),
  generalMovement(2, 11, "MoneyMoved", "Essen/Einkaufen", "Written", LONG_CATEGORY),
  generalMovement(3, 12, "TargetsApplied", "Strom", { Failed: "Rate-Limit" }),
  generalMovement(4, 12, "TargetsApplied", "Miete", "Written"),
  ...Array.from({ length: 30 }, (_, i) => generalMovement(10 + i, 20 + i, "MoneyAssigned", `Kategorie ${i + 1}`, "Written")),
];

const emptyReport = (key) => ({ ApplicationId: guid(9), Month: key, Lines: [], ActualToBeBudgeted: null });

// budgeting-xq9zb: BBs Zu verteilen fünfstellig über 0, damit der grüne Block mit „Verteilen“ steht.
const budgetMonthByBb = (key) => {
  const month = budgetMonth(key);
  return {
    ...month,
    ToBeBudgeted: eur(12345.67),
    // budgeting-v7r2k: Überziehung im laufenden Monat und im Vormonat, beide Zeilen unter „Zu verteilen“, je mit
    // fünfstelligem Betrag für den längsten Text. Der Monatsname folgt dem laufenden Monat (CURRENT, November), den
    // teilen alle Zustände; „Dezember“ ist nur ein Zeichen kürzer als „September“.
    MonthOverspent: eur(-12345.67),
    PreviousMonthOverspent: eur(-23456.78),
    // budgeting-hv4t8: die Teile für Knopf und Erklärung: ohne Kategorie und zwei gelöschte, eine mit langem Namen; im
    // Vormonat eine Kategorie der Liste.
    MonthOverspentParts: {
      Uncategorized: eur(-10000),
      UncategorizedCount: 12,
      Categories: [
        { Id: guid(90), Name: LONG_CATEGORY, Amount: eur(-1234.56), Place: "OverspentDeleted" },
        { Id: guid(91), Name: "Alte Kategorie", Amount: eur(-1111.11), Place: "OverspentDeleted" },
      ],
    },
    PreviousMonthOverspentParts: {
      Uncategorized: eur(-20000),
      UncategorizedCount: 1,
      Categories: [{ Id: guid(1), Name: "Essen", Amount: eur(-3456.78), Place: "OverspentListed" }],
    },
  };
};
async function mockBudgetByBb(page) {
  await mockBudget(page);
  await page.route("**/api/BudgetApi/getBudgetMonth", (r) => {
    const [key] = JSON.parse(r.request().postData() ?? "[]");
    return json(r, { Ok: budgetMonthByBb(key) });
  });
}
async function mockBudget(page) {
  await mockApp(page);
  await page.route("**/api/BudgetApi/getBudgetFrame", (r) => json(r, { Ok: { CurrentMonth: CURRENT, Months: MONTHS, CategoryOrder: BUDGET_ORDER, MonthStartHidden: [] } }));
  await page.route("**/api/BudgetApi/getBudgetMonth", (r) => {
    const [key] = JSON.parse(r.request().postData() ?? "[]");
    return json(r, { Ok: budgetMonth(key) });
  });
  await page.route("**/api/BudgetApi/getRecentMoveCategories", (r) => json(r, { Ok: [guid(2), guid(1)] }));
  await page.route("**/api/LedgerApi/getCategoryMonthEntries", (r) => json(r, { Ok: categoryEntries }));
  await page.route("**/api/BudgetApi/getCategoryHistory", (r) => json(r, { Ok: categoryHistory }));
  await page.route("**/api/BudgetApi/previewTargets", (r) => json(r, { Ok: targetsPreview }));
  await page.route("**/api/BudgetApi/getBudgetHistory", (r) => json(r, { Ok: budgetHistory }));
  await page.route("**/api/BudgetApi/assignMoney", (r) => json(r, { Ok: emptyReport(CURRENT) }));
  await page.route("**/api/BudgetApi/moveMoney", (r) => json(r, { Ok: emptyReport(CURRENT) }));
}

// Targets prüfen: je Gruppe eine Kategorie, lange Namen und große Beträge, zwölf volle Monate Ausgaben.
const checkSpending = (amount) =>
  Array.from({ length: 12 }, (_, i) => {
    const d = new Date(Date.UTC(2025, 10 + i, 1));
    return { Month: `${d.getUTCFullYear()}-${String(d.getUTCMonth() + 1).padStart(2, "0")}-01`, Activity: eur(-amount) };
  });
const checkTarget = (goal, rhythm) => ({ Goal: eur(goal), Rhythm: rhythm, Kind: "Need", Date: null, NeedsWholeAmount: true, Day: null, CreatedIn: null });
const checkSource = (n, name, goal, spent, rhythm = { Months: 1 }) => ({
  CategoryId: guid(n),
  Name: name,
  GroupName: "Alltag",
  Target: goal === null ? null : checkTarget(goal, rhythm),
  Spending: checkSpending(spent),
  LastChange: null,
  FirstBooking: null,
});
const targetCheck = {
  Month: CURRENT,
  Today: "2026-11-06",
  Categories: [
    checkSource(1, "Essen", 100, 150),
    checkSource(2, LONG_CATEGORY, 600, 1050, { Years: 1 }),
    checkSource(3, "Kleidung", 100, 100),
    checkSource(4, "Reise", 50, 100, { Weeks: 1 }),
    checkSource(5, "Urlaub", null, 12345.67),
    checkSource(10, "Kategorie 1", 60, 0),
  ],
};

async function mockTargetCheck(page) {
  await mockBudget(page);
  await page.route("**/api/BudgetApi/getTargetCheck", (r) => json(r, { Ok: targetCheck }));
}

// budgeting-pscgb: die Seite Kategorien mit langen Namen von Gruppe und Kategorie.
// budgeting-sn2sn: je Kategorie `Active`, zwei deaktivierte (eine mit langem Namen) für den Abschnitt "Deaktiviert".
// budgeting-nyx75: je Gruppe `Active` (Pflichtfeld in `ManagedCategoryGroup`).
const categoryGroups = [
  {
    Id: guid(901),
    Name: "Alltag",
    Active: true,
    Categories: [
      { Id: guid(1), Name: "Essen", Active: true },
      { Id: guid(2), Name: LONG_CATEGORY, Active: true },
      { Id: guid(4), Name: "Fitnessstudio", Active: false },
    ],
  },
  {
    Id: guid(902),
    Name: "Eine Gruppe mit einem langen Namen bis an die Grenze",
    Active: true,
    Categories: [
      { Id: guid(3), Name: "Kinderkram", Active: true },
      { Id: guid(5), Name: `Alter Kredit ${LONG_CATEGORY}`, Active: false },
    ],
  },
  { Id: guid(903), Name: "Leer", Active: true, Categories: [] },
];

async function mockCategoryAdmin(page) {
  await mockBudget(page);
  await page.route("**/api/CategoryApi/getCategoryGroups", (r) => json(r, { Ok: categoryGroups }));
}

const budgetRow = (page, name) => page.locator('[data-testid="budget-category-row"]:visible').filter({ has: page.getByText(name, { exact: true }) });
const openBudget = async (page) => page.locator('[data-testid="budget-to-be-budgeted"]').waitFor();
const inspector = (page, mobile) => (mobile ? page.locator(".bottom-sheet.fixed-height.active") : page.locator('[data-testid="budget-inspector"]'));
const openInspector = async (page, mobile, name, tab) => {
  await openBudget(page);
  await budgetRow(page, name).click();
  const scope = inspector(page, mobile);
  await scope.waitFor();
  if (tab) await scope.locator('[data-testid="inspector-tabs"]').getByRole("tab", { name: tab }).click();
  return scope;
};
const moneyMode = (page, name) => page.locator('[data-testid="money-mode"]:visible').filter({ hasText: name });

// ============================================================
// Kassenbuch
// ============================================================

const TODAY = new Date().toISOString().slice(0, 10) + "T00:00:00.0000000";
export const LONG_PAYEE = "Ein Zahlungsempfänger mit einem sehr langen Namen, der in keine Spalte passt";

/// Eine Buchung, die als unsicheres Duplikat wartet (banking-import-d0fey, ADR 0093), als Karte `REVIEW_QUEUE.held`.
export const HELD_PAYEE = "Vielleicht doppelt mit einem langen Zahlungsempfänger";
export const POSSIBLE_DUPLICATE = {
  Reason: "In YNAB steht eine Buchung mit gleichem Betrag am 10.11.2026 bei Markt.",
  MatchDate: "2026-11-10T00:00:00.0000000",
  MatchAmount: eur(-12345.67),
  MatchPayee: "Markt",
  MatchCategoryName: "Lebensmittel",
  MatchEntryId: null,
};

/// `question`: die offene Rückfrage an „AMAZON PAYMENTS“ (ledger-p2hd0), im Sweep fragt Lena den Nutzer des Geräts: im
/// Detail der Block mit „Erledigt“, in der Zeile „an dich“.
function ledgerEntries(accountId, question = openQuestion(guid(9500), USERS[1], USERS[0])) {
  const entry = (n, extra) => buildEntryFixture(accountId, n, { Date: TODAY, ...extra });
  const lebensmittel = { CategoryId: CATEGORY_IDS.lebensmittel, CategoryName: "Lebensmittel", CategoryGroupName: "Alltag" };
  return [
    entry(1, { Payee: "Bauhaus", NeedsReview: true, Amount: eur(-81.9), ...lebensmittel }),
    entry(2, {
      Payee: "AMAZON PAYMENTS",
      // design-system-x045q: so lang, dass der Memo-Block im Detail bei 412 px über mindestens drei Zeilen umbricht.
      Memo: "304-1234567-7654321 Lampe, Glühbirnen und Kabel und ein sehr langes Memo, das weit über die Spalte hinausgeht und im Detail über mehrere Zeilen umbricht",
      ExternalLinks: [{ Label: "Bestellung 304-1234567-7654321", Url: "https://www.amazon.de/gp/your-account/order-details?orderID=304-1234567-7654321" }],
      OpenQuestion: question,
      ...lebensmittel,
    }),
    entry(3, { Payee: "PayPal Shop", ExternalLinks: [{ Label: "PayPal Activity", Url: "https://www.paypal.com/activities" }] }),
    entry(4, { Payee: LONG_PAYEE, Amount: eur(-12345.67), CategoryName: LONG_CATEGORY, CategoryGroupName: "Rücklagen mit einem langen Gruppennamen" }),
    entry(5, { Payee: "Rückfrage und Prüfung", NeedsReview: true, OpenQuestion: openQuestion(guid(9501), USERS[0], USERS[1]) }),
    // ledger-gssdy: ein Eingang (grün mit „+“) mit langer Kategorie und langem Bank-Memo, zu prüfen. Am Handy hat die
    // Kategorie in Zeile 2 Vorrang vor dem Memo, „zu prüfen“ bleibt im Bild, nichts ragt ohne Ellipse heraus.
    entry(10, {
      Payee: "Erstattung mit Memo",
      NeedsReview: true,
      Amount: eur(1234.56),
      CategoryName: LONG_CATEGORY,
      CategoryGroupName: "Rücklagen mit einem langen Gruppennamen",
      Memo: "Erstattung Rechnung 2026-4711 und ein sehr langes Bank-Memo, das am Handy nur den Rest der Zeile bekommt",
    }),
    entry(6, { Payee: "Gelöscht und zu prüfen", NeedsReview: true, Removal: "RemovedAsDuplicate" }),
    entry(7, { Payee: "Markiert und zu prüfen", NeedsReview: true, Flag: "Marked" }),
    entry(8, { Payee: "Noch eine zu prüfen", NeedsReview: true }),
    entry(9, {
      Payee: "Kaufland Split",
      CategoryId: null,
      CategoryName: null,
      CategoryGroupName: null,
      Splits: [
        { Target: { ToCategory: [{ YnabCategoryId: CATEGORY_IDS.lebensmittel }, "Lebensmittel"] }, Amount: eur(-10), Memo: null },
        { Target: "Uncategorized", Amount: eur(-5), Memo: null },
      ],
    }),
    ...Array.from({ length: 40 }, (_, i) => entry(20 + i, { Payee: `Füllbuchung ${i + 1}`, ...lebensmittel })),
  ];
}

/// Die Papierzeilen einer Bewertung (ledger-nhaa2), erfunden: ein langer Name und ein langes Wort ohne Trennstelle.
const VALUATION_PAPERS = [
  "Beispiel Welt Aktien Thesaurierend UCITS ETF (XX0000000010): 1234,567891 Stück, Kurs 1234,56789 EUR vom 07.11.2026 17:30",
  "BeispielGeldmarktFondsThesaurierendEuropaInstitutionell (XX0000000028): 17 Stück, Kurs 104,25 EUR vom 07.11.2026 17:30",
];

/// Vier Einträge der Historie (ledger-zfj78), ältester zuerst wie `getEntryHistory`; einer mit langem Satz, einer mit
/// mehreren Zeilen (Bewertung mit zwei Papieren).
const DETAIL_HISTORY = [
  { Sequence: 1, OccurredAt: "2026-11-06T18:39:00.0000000", Origin: "MirroredFromYnab", UserName: null, Description: "In YNAB gesehen: AMAZON PAYMENTS, -12,34 €", Amount: eur(-12.34), Removes: false },
  { Sequence: 2, OccurredAt: "2026-11-06T18:40:00.0000000", Origin: "DecidedByRule", UserName: null, Description: "Regel „Amazon“: Kategorie Lebensmittel gesetzt, ein langer Satz, der in der schmalen Spalte umbrechen muss", Amount: null, Removes: false },
  { Sequence: 3, OccurredAt: "2026-11-07T09:20:00.0000000", Origin: "DecidedInBb", UserName: "Lena", Description: "In BB als geprüft markiert", Amount: null, Removes: false },
  {
    Sequence: 4,
    OccurredAt: "2026-11-07T18:20:00.0000000",
    Origin: "ValuedFromDepot",
    UserName: null,
    Description: ["Bewertung angelegt: Marktwert 1.525.936,84 EUR, Kontostand davor 1.524.500,00 EUR", ...VALUATION_PAPERS].join("\n"),
    Amount: eur(1436.84),
    Removes: false,
  },
];

/// Der Bankvergleich des gewählten Kontos (ledger-j7ke3): `abweichung` zeigt den Block mit großen Beträgen (Breite am PC,
/// volle Breite am Handy), `stimmt` die kleine Zeile „Bank stimmt“. Ein zweites Konto weicht immer ab, damit die
/// Seitenleiste „weicht ab“ auch an einem nicht gewählten Konto zeigt.
function bankComparisons(accounts, bank) {
  const at = new Date().toISOString();
  const row = (account, bankBalance, confirmed, pending) => ({
    AccountId: account.Id,
    ConfirmedBalance: eur(confirmed),
    NotYetAtBank: eur(pending),
    BankBalance: eur(bankBalance),
    BankBalanceObservedAt: at,
    Difference: eur(Math.round((bankBalance - confirmed) * 100) / 100),
  });
  return [
    bank === "stimmt" ? row(accounts[0], 1234.56, 1234.56, -45) : row(accounts[0], -12345.67, -12358.07, -1234.56),
    row(accounts[2], 100, 112.4, 0),
  ];
}

/// Konten mit jedem Hinweis (ledger-t0na2), nach dem Mock der Seite: die Kreditkarte mit langem Namen und großem Betrag
/// „weicht ab“, ein Depot im Budget „nicht zugeordnet“, eines außerhalb „neues Papier“.
export async function mockAccountHints(page) {
  const moneyMarket = { Id: fixtureGuid(8004), Name: "Geldmarkt-ETF mit einem sehr langen Namen für die Zeile", Kind: "LedgerSecuritiesAccount", YnabAccountId: null, Closed: false, OnBudget: true };
  const outside = { ...moneyMarket, Id: fixtureGuid(8005), Name: "Direkt-Depot", OnBudget: false };
  const accounts = [...NAV_ACCOUNTS.Accounts, moneyMarket, outside];
  const trade = { Isin: "XX0000G1M011", SecurityName: "Geldmarkt-ETF Beispiel (Acc)", QuantityDifference: 12, BaseValuationDate: null, Candidate: null };
  await page.route("**/api/LedgerApi/getLedgerAccounts", (r) => json(r, { ...NAV_ACCOUNTS, Accounts: accounts }));
  await page.route("**/api/LedgerApi/getLedgerAccountBalances", (r) =>
    json(r, accounts.map((a, i) => ({ AccountId: a.Id, Balance: eur([2318.55, -31240.4, 84.2, 123456.78, 18150.4][i]) })))
  );
  await page.route("**/api/LedgerApi/getBankComparison", (r) =>
    json(r, [{ AccountId: accounts[1].Id, ConfirmedBalance: eur(-31240.4), NotYetAtBank: eur(0), BankBalance: eur(-31228), BankBalanceObservedAt: new Date().toISOString(), Difference: eur(12.4) }])
  );
  await page.route("**/api/LedgerApi/getDepotAccountView", (r) => {
    const [id] = r.request().postDataJSON();
    return json(r, { Ok: id === outside.Id ? { ...direktView(), AccountId: id } : { ...geldmarktView(), AccountId: id, UnassignedTrade: trade } });
  });
}

/// Wartet, bis unter den Konten in `scope` alle drei Hinweise stehen; sie laden mit eigenen Antworten.
const allHints = async (scope) => {
  for (const hint of ["weicht ab", "nicht zugeordnet", "neues Papier"]) await scope.getByText(hint, { exact: true }).waitFor();
};

/// Zwei Abrufläufe (ledger-rd7gb): ING und Comdirect je mit Erfolg, damit „Abruf“ zwei Bankzeilen hat.
const LEDGER_SYNC_HISTORY = (() => {
  const at = new Date().toISOString();
  const counts = { NewEntries: 0, ByRule: 0, ByOrderId: 0, WithoutCategory: 0, SafeDuplicatesSkipped: 0, Held: 0, FutureDated: 0, VanishedKeys: 0 };
  return [
    {
      Id: { SyncSessionId: "00000000-0000-4000-8000-0000000d7a01" },
      StartedAt: at,
      CompletedAt: at,
      Status: "Completed",
      Trigger: "Manual",
      Counts: counts,
      Banks: [
        { Bank: "Ing", Outcome: { BankRan: [counts, null] } },
        { Bank: "Consors", Outcome: { BankSkipped: "NotSetUp" } },
        { Bank: "Comdirect", Outcome: { BankRan: [counts, null] } },
      ],
    },
  ];
})();

/// Ein Eingang mit langem Payee für das Formular „Jeden Monat erwarten“ (budgeting-sctz7).
const LONG_INCOME_PAYEE = "Kindergeldstelle der Beispielstadt mit einem sehr langen Namen";

/// Speichern ohne Namen und mit unlesbarem Betrag: beide Fehler stehen an ihrem Feld, der Server wird nicht gefragt.
const refuseExpectedIncome = async (form) => {
  await form.getByLabel("Name", { exact: true }).fill("");
  await form.getByLabel("Betrag", { exact: true }).fill("12,345");
  await form.getByRole("button", { name: "Speichern", exact: true }).click();
  await form.getByText("Der Name fehlt.").waitFor();
  await form.getByText("Betrag nicht lesbar, etwa 12,50").waitFor();
};

export async function mockLedger(page, { accounts = 3, bank = "abweichung", question } = {}) {
  await mockApp(page);
  const accountsFixture = buildAccountsFixture(accounts);
  accountsFixture.Accounts[2].Name = "Gemeinschaftskonto mit einem sehr langen Kontonamen";
  await mockFilterBarApi(page, {
    accountsFixture,
    balancesFixture: buildBalancesFixture(accountsFixture.Accounts).map((b, i) => (i === 2 ? { ...b, Balance: eur(-12345.67) } : b)),
    resolveEntries: () => ledgerEntries(accountsFixture.DefaultAccountId, question),
  });
  await page.route("**/api/LedgerApi/getBankComparison", (r) => json(r, bankComparisons(accountsFixture.Accounts, bank)));
  // ledger-rd7gb: die Übersicht im Panel mit großen Monatssummen und je einem Abruf von Comdirect und ING; am Handy
  // daraus „Abgerufen …“ im Kopf.
  await page.route("**/api/LedgerApi/getLedgerMonthFlow", (r) => json(r, { Ok: { Inflow: eur(123456.78), Outflow: eur(-123456.78) } }));
  await page.route("**/api/SyncApi/getSyncHistory", (r) => json(r, LEDGER_SYNC_HISTORY));
  for (const [name, body] of [
    ["getEntryHistory", []],
    ["getLedgerEntry", null],
    ["getPayeeCategorySuggestions", [{ YnabCategoryId: CATEGORY_IDS.bahn }]],
  ]) {
    await page.route(`**/api/LedgerApi/${name}`, (r) => json(r, body));
  }
  // ledger-hg5m5: nach einer Kategorie-Änderung fragt das Detail, ob eine Regel sie schon gibt; keine heißt Angebot.
  await page.route("**/api/RulesApi/ruleVerdictFor", (r) => json(r, "OfferNewRule"));
  await page.route("**/api/LedgerApi/setEntryCategory", (r) =>
    json(r, { Ok: { Previous: { CategoryId: { YnabCategoryId: CATEGORY_IDS.lebensmittel }, CategoryName: "Lebensmittel" }, Change: "CategoryChanged", PreviousTransferAccountId: null, LinkedCounterpartDate: null, ChangedEntries: null } })
  );
}

/// Der Knopf der Rückmeldung (design-system-gkded): unter 1024 px in der Meldungsleiste, ab 1024 px im einen Toast.
const feedbackAction = (page) =>
  page
    .locator(page.viewportSize().width < 1024 ? '[data-testid="feedback-bar"] [data-feedback-action="true"]' : '[data-toast-action="true"]')
    .first();

/// „Rückgängig“ an der Bestätigung unter einem Feld des offenen Details (ledger-p5y9s): im Sheet am Handy und im
/// Panel am PC, nie in Leiste oder Toast.
const fieldUndo = (page) => page.locator('[data-testid="detail-note"] [data-feedback-action="true"]').filter({ visible: true }).first();

/// Kein Toast im DOM (ab 1024 px der Behälter `Toast.single`, darunter `hidden`): die Meldung steht am Feld.
const expectNoToast = async (page, where) => {
  const toasts = await page.locator(".toast-layer > *").count();
  if (toasts !== 0) throw new Error(`${where}: ${toasts} Toast statt der Bestätigung am Feld`);
};

/// Ein Serverfehler mit Kennung: der längste Grund, den BB nach einem abgebrochenen Aufruf zeigt (ledger-y73w7).
const serverError = (r) =>
  r.fulfill({
    status: 500,
    contentType: "application/json",
    body: JSON.stringify({ error: "Interner Fehler im Server (Kennung 3f9a1c2e), Details stehen im Server-Log." }),
  });

/// Der Text dieser Meldung bricht auf mehrere Zeilen um und ragt nicht aus dem Bild.
const expectWrapped = async (locator, where) => {
  const box = await locator.evaluate((el) => {
    const range = document.createRange();
    range.selectNodeContents(el);
    const { left, right, height } = range.getBoundingClientRect();
    return { left, right, height, overflow: el.scrollWidth - el.clientWidth, width: document.documentElement.clientWidth };
  });
  if (box.left < 0 || box.right > box.width + 0.5 || box.overflow > 0) throw new Error(`${where} ragt heraus: ${JSON.stringify(box)}`);
  if (box.height < 30) throw new Error(`${where} steht auf einer Zeile (${box.height} px)`);
};

/// Die gelbe Meldung `line` liegt frei im Bild und auf keinem dieser Knöpfe, jeder Knopf ist an seiner Mitte zu treffen.
const expectClearOf = async (line, buttons, where) => {
  const box = await line.boundingBox();
  const view = line.page().viewportSize();
  if (box.y < 0 || box.y + box.height > view.height) throw new Error(`${where} steht nicht im Bild: ${JSON.stringify(box)}`);
  for (const button of buttons) {
    const b = await button.boundingBox();
    const apart = box.y + box.height <= b.y || b.y + b.height <= box.y;
    const hit = await button.evaluate((el) => {
      const r = el.getBoundingClientRect();
      return el.contains(document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2));
    });
    if (!apart || !hit || b.y + b.height > view.height)
      throw new Error(`${where} verdeckt „${await button.textContent()}“: ${JSON.stringify({ box, b, hit })}`);
  }
};

/// Wischt per Touch nach rechts über die Zeile eines Payees (CDP, wie `scripts/ledger-review-mark.test.mjs`): der
/// Wisch prüft die Buchung.
export const swipeReviewed = async (page, payee) => {
  const row = page.locator("button", { hasText: payee }).filter({ visible: true }).first();
  await row.waitFor();
  // Mitten ins Bild, damit keine feste Leiste unten über der Zeile liegt.
  await row.evaluate((el) => el.scrollIntoView({ block: "center", behavior: "instant" }));
  await frames(page);
  const box = await row.boundingBox();
  const cdp = await page.context().newCDPSession(page);
  const y = box.y + box.height / 2;
  const x0 = box.x + 24;
  const point = (x) => [{ x, y, id: 1 }];
  await cdp.send("Input.dispatchTouchEvent", { type: "touchStart", touchPoints: point(x0) });
  for (let i = 1; i <= 8; i++) await cdp.send("Input.dispatchTouchEvent", { type: "touchMove", touchPoints: point(x0 + (260 * i) / 8) });
  await cdp.send("Input.dispatchTouchEvent", { type: "touchEnd", touchPoints: [] });
  await cdp.detach();
};

/// Der Prüfvermerk antwortet „gesetzt“, vorher war die Buchung ungeprüft.
const mockReviewMark = (page) =>
  page.route("**/api/LedgerApi/setReviewMark", (r) =>
    json(r, { Ok: { Previous: { IsApproved: false, ClearedState: "ReviewUncleared" }, Change: "ReviewMarkChanged" } })
  );

/// Eine Wartebedingung mit Bugbezug meldet ihren Bug (Review-Lauf über infrastructure-s4w7k): `sweep` zeigt je Lauf
/// nur die erste Zeile der Meldung, bei einer Zeitgrenze sonst nur „Timeout … exceeded“. Der ursprüngliche Fehler
/// bleibt als `cause`, `errorLine` hängt seinen Selektor an.
const orFail = (promise, message) =>
  promise.catch((cause) => {
    throw new Error(message, { cause });
  });

const openLedger = async (page) => page.getByText("Bauhaus", { exact: true }).locator("visible=true").first().waitFor();
const ledgerSheet = (page) => page.locator(".bottom-sheet.active").first();

/// Schließt das offene Sheet über „Schließen“. Nach einer Wahl im Picker schluckt `Viewport.swallowNextClick` den
/// nächsten Klick innerhalb von 350 ms (Schutz vor dem Geisterklick, ADR 0005); seit am Handy kein Toast mehr
/// einblendet (design-system-gkded), ist die Seite davor schon ruhig. Deshalb wird erneut geklickt, bis das Sheet zu ist.
export const closeLedgerSheet = async (page) => {
  for (let attempt = 0; attempt < 5; attempt++) {
    await ledgerSheet(page).getByRole("button", { name: "Schließen" }).click();
    const closed = await page
      .waitForFunction(() => document.querySelectorAll(".bottom-sheet.active").length === 0, null, { timeout: 1000 })
      .then(() => true, () => false);
    if (closed) return;
  }
  throw new Error("Das Sheet schließt nicht");
};
const openLedgerDetail = async (page, payee) => {
  await page.getByText(payee, { exact: true }).first().waitFor();
  await page.getByText(payee, { exact: true }).first().tap();
  const sheet = ledgerSheet(page);
  await sheet.waitFor();
  return sheet;
};

/// Invariante 15 für das Kassenbuch unter 1024 px (ledger-zqst5): `items` in der haftenden Zone, die Zone wie die
/// Filterleiste am PC (gemeinsame Regel in `styles.css`), die Kontowahl scrollt weg.
const handyFilterStays = (items) => ({
  items: (page) => page.getByTestId("ledger-handy-filters").locator(items),
  focus: (page) => page.getByTestId("ledger-handy-filters").locator('input[placeholder="Suchen…"]'),
  under: (page) => page.locator("button").filter({ hasText: "Füllbuchung" }),
  away: (page) => page.locator('[data-testid="ledger-account-field"]').locator("visible=true"),
  sameAs: "ledger-filter-bar",
});

/// Unter 1024 px: der Knopf „Filter“ öffnet das Filter-Sheet (ledger-d9z3n).
const openHandyFilterSheet = async (page) => {
  await page.getByRole("button", { name: /^Filter( \(\d+\))?$/ }).locator("visible=true").first().click();
  const sheet = page.locator('.bottom-sheet.active [data-testid="ledger-filter-sheet"]');
  await sheet.waitFor();
  return sheet;
};

/// Unter 1024 px eine Zeile des Filter-Sheets antippen (Kategorie, Zeitraum, Sortieren): die Auswahl ersetzt den Inhalt
/// des Sheets, oben steht „Zurück“ (ledger-npqcb). Ein zweites Sheet darüber bricht den Zustand ab.
const openHandyFilterRow = async (page, testId, waitForText) => {
  await openHandyFilterSheet(page);
  await page.locator(`.bottom-sheet.active [data-testid="${testId}"]`).click();
  await page.locator(".bottom-sheet.active").getByText(waitForText, { exact: true }).first().waitFor();
  await page.locator('.bottom-sheet.active [data-testid="filter-sheet-back"]').waitFor();
  const layers = await page.locator(".bottom-sheet.active").count();
  if (layers !== 1) throw new Error(`Auswahl im Filter-Sheet: ${layers} Sheets offen statt einem`);
  if ((await page.locator('.bottom-sheet.active [data-testid="ledger-filter-sheet"]').count()) !== 0)
    throw new Error("Auswahl im Filter-Sheet: die Filter stehen noch darunter");
};

/// Kategorie-Filter „Lebensmittel“, dann Bauhaus im Detail auf „Nebenkosten“: die Zeile passt nicht mehr zum
/// Filter und bleibt ausgegraut stehen (ledger-dn4vy, Vorlage scripts/ledger-category-change.test.mjs).
const openFilteredOut = async (page, { mobile }) => {
  await openLedger(page);
  if (mobile) {
    await openHandyFilterRow(page, "filter-category", "Lebensmittel");
    const layer = page.locator(".bottom-sheet.active").first();
    await layer.getByText("Lebensmittel", { exact: true }).last().click();
    await layer.getByRole("button", { name: "Übernehmen (1)" }).click();
    await page.locator('.bottom-sheet.active [data-testid="ledger-filter-sheet"]').waitFor();
    await page.locator(".bottom-sheet.active").getByRole("button", { name: /zeigen$/ }).click();
    await page.waitForFunction(() => document.querySelectorAll(".bottom-sheet.active").length === 0);
    await page.getByRole("button", { name: "Kategorie: Lebensmittel entfernen" }).waitFor();
  } else {
    await page.getByRole("button", { name: /^Kategorie/ }).locator("visible=true").first().click();
    const layer = page.locator('[data-layer="popover"]').first();
    await layer.getByText("Lebensmittel", { exact: true }).last().click();
    await layer.getByRole("button", { name: "Übernehmen (1)" }).click();
    // Seit ledger-cnaz3 nennt der Chip am PC die Kategorie beim Namen.
    await page.getByRole("button", { name: "Kategorie: Lebensmittel", exact: true }).locator("visible=true").first().waitFor();
  }
  await openLedger(page);
  const payee = page.getByText("Bauhaus", { exact: true }).locator("visible=true").first();
  if (mobile) await payee.tap();
  else await payee.click();
  const arrow = page.locator('[data-testid="detail-category-arrow"]').filter({ visible: true }).first();
  await arrow.click();
  // Ohne die Optionen des Kategorie-Filters: dessen geschlossenes Sheet steht weiter im DOM (role="option" seit
  // design-system-gcpws).
  await page.locator('[role="option"]:not([id^="category-multi-select-option-"])', { hasText: "Nebenkosten" }).filter({ visible: true }).last().click();
  await fieldUndo(page).waitFor();
  await page.locator('[data-testid="filtered-out-note"]').filter({ visible: true }).first().waitFor();
  if (mobile) {
    // Erst wenn der Picker zu ist und das Detail steht, schließt „Schließen“ es.
    await page.waitForFunction(() => document.querySelectorAll(".bottom-sheet.active").length === 1);
    await settle(page, { where: "ausgegraute Zeile, Detail offen" });
    await closeLedgerSheet(page);
  } else {
    // Ab 1024 px steht das Detail im Panel, das immer da ist (ledger-cnaz3): es schließt zum leeren Panel.
    await settle(page, { where: "ausgegraute Zeile, Detail offen" });
    // Seit ledger-dxxj7 trägt das Detail im Panel das ✕ in der Zeile „‹ Übersicht“.
    await page.getByTestId("detail-back-close").filter({ visible: true }).first().click();
    await page.getByTestId("ledger-panel-overview").filter({ visible: true }).waitFor();
  }
};

/// Die Gesamtsicht aus der Seitenleiste, unter 1024 px aus dem Auswahlfeld „Konto“ (ledger-d9z3n): gewartet wird
/// auf die Liste aller Konten.
const openAllAccounts = async (page) => {
  await openLedger(page);
  const loaded = page.waitForResponse("**/api/LedgerApi/getLedgerEntriesPage");
  if (page.viewportSize().width < 1024) {
    await page.getByTestId("ledger-account-field").click();
    await page.locator('.bottom-sheet.active [data-testid="ledger-account-sheet"]').getByText("Alle im Budget", { exact: true }).click();
  } else {
    await page.locator("aside").getByText("Alle im Budget", { exact: true }).filter({ visible: true }).first().click();
  }
  await loaded;
  await frames(page);
};

/// Die Auswahl am Handy: langes Drücken wie in ledger-selection.test.mjs, gehalten, bis die Leiste erscheint.
const openMobileSelection = async (page) => {
  await openLedger(page);
  const row = page.locator("button", { hasText: "Bauhaus" }).filter({ visible: true }).first();
  const b = await row.boundingBox();
  const init = { pointerType: "touch", pointerId: 7, isPrimary: true, bubbles: true, clientX: b.x + b.width / 2, clientY: b.y + b.height / 2 };
  await row.dispatchEvent("pointerdown", init);
  const bar = page.locator(".selection-bar").filter({ visible: true });
  await bar.waitFor();
  await row.dispatchEvent("pointerup", init);
  await row.dispatchEvent("click", { bubbles: true, clientX: init.clientX, clientY: init.clientY });
  await bar.getByRole("button", { name: /^(Lena fragen|Fragen)/ }).waitFor();
};

// ============================================================
// Regeln
// ============================================================

const LONG_RULE = "Eine Regel mit einem sehr langen Namen für die Zeile";
const ruleCategoryName = (n) => (n === 2 ? LONG_CATEGORY : `Kategorie ${n}`);

/// Drei Regeln in drei Kategorien (categorization-k57rh): Vorrang zwischen den ersten beiden, lange Namen, große Beträge, die dritte
/// mit Betrag, nur im Payee und inaktiv. Beim Anlegen und Ändern meldet der Server einen offenen Konflikt.
async function mockRules(page) {
  await mockApp(page);
  const own = (n) => [n, ruleCategoryName(n)];
  await mockRulesPage(page, {
    categories: Array.from({ length: 12 }, (_, i) => ruleCategory(i + 1, ruleCategoryName(i + 1), i < 2 ? "Alltag" : "Freizeit")),
    rules: [
      ruleFixture(1, "Regel eins", "muster1", 1),
      ruleFixture(2, LONG_RULE, "ein sehr langes muster aus einem zahlungszweck", 2),
      ruleFixture(3, "Regel drei", "muster3", 3, { amount: 123456.78, TargetField: "Payee", Enabled: false }),
    ],
    precedences: [rulePrecedence(1, 2)],
    hits: [
      ruleHitSummary(1, 12116, "2026-12-30", [
        ruleHit(1, "2026-12-30", LONG_PAYEE, -123456.78, own(1)),
        ruleHit(2, "2026-12-29", null, 1234.5, own(1)),
        ruleHit(3, "2026-12-28", LONG_PAYEE, -8.99, own(2), true),
      ]),
    ],
  });
  const undecided = rulesUndecided(
    ruleCollision(2, LONG_RULE, own(2), 12116, LONG_PAYEE, "2026-12-30"),
    ruleCollision(3, "Regel drei", own(3), 1, null, "2026-12-30")
  );
  await page.route("**/api/RulesApi/createRule", (r) => json(r, undecided));
  await page.route("**/api/RulesApi/updateRule", (r) => json(r, undecided));
}
const openRules = async (page) => {
  await openAllRuleCategories(page);
  await page.getByText("Regel eins").locator("visible=true").first().waitFor();
};
const openRule = async (page, name) => {
  await openRules(page);
  await openRuleForm(page, name);
};
/// Das Formular einer Regel mit letzten Treffern, Vorrang und der Frage nach „Speichern“, gemessen mit allen Invarianten außer
/// denen für die übrigen Zustände: eigene Zustände dafür lägen an derselben Stelle (Panel und Sheet).
const measureRuleForm = async (page, { width, where }) => {
  await page.locator('[data-testid="rule-hits"]').waitFor();
  await page.locator('[data-testid="rule-submit"]').click();
  await page.locator('[data-testid="rule-conflict"]').nth(1).waitFor();
  await settle(page, { where });
  const asked = await page.locator('[data-testid="rule-conflict"]').first().evaluate((el) => {
    const box = el.getBoundingClientRect();
    return box.top >= 0 && box.top < innerHeight;
  });
  if (!asked) throw new Error(`${where}: die Frage „passt auch“ steht nicht im Bild`);
  const found = await measure(page, { width, checks: [1, 2, 3, 4, 10, 11, 17] });
  if (found.length > 0) throw new Error(`${where}: ${found.map((v) => `Invariante ${v.inv}, ${v.selector}: ${v.value}`).join("; ")}`);
};
/// Öffnet die Regel mit dem langen Namen und löscht sie; das Formular schließt (categorization-t6j00).
const deleteLongRule = async (page, mobile) => {
  await openRule(page, LONG_RULE);
  const remove = page.locator('[data-testid="rule-form"]').getByRole("button", { name: "Regel löschen", exact: true });
  await (mobile ? remove.tap() : remove.click());
  await page.locator('[data-testid="rule-form"]').waitFor({ state: "detached" });
};

// ============================================================
// Einstellungen (banking-import-t4raw)
// ============================================================

/// Erfundene Konten der Karte „Konten“ (ynab-sync-km6rx).
const SETTINGS_GIRO = guid(9101);
const SETTINGS_CASH = guid(9102);

/// Ein Name an der Grenze von 30 Zeichen, für Karte „Nutzer“ und Seitenleiste.
const LONG_USER_ID = "00000000-0000-4000-8000-000000009401";
const LONG_USER = "Annemarie Mustermann-Beispiels";

/// Wie `refusedText` in `src/Server/Notifications.fs`.
const PUSH_REFUSED =
  "Der Push-Dienst des Browsers hat die letzte Nachricht abgelehnt (Status 403). BB sendet wieder nach einer Testnachricht oder wenn du aus- und wieder einschaltest.";

/// Comdirect eingerichtet und verbunden: die Karte zeigt Schalter „Automatisch abrufen“ und das Auswahlfeld „Alle“.
async function mockSettings(page) {
  // infrastructure-hndrc: das Gerät gehört dem Nutzer mit dem langen Namen, er steht gekürzt in der Seitenleiste.
  await rememberUser(page, LONG_USER_ID);
  await mockApp(page);
  await mockUsers(page, [...USERS, user(LONG_USER_ID, LONG_USER)]);
  // ledger-fkbqw: die Karte „Nachrichten“ eingeschaltet, mit der Fehlerzeile nach einer Ablehnung. banking-import-r9tfx: mit
  // beiden Schaltern, wie Roman sie sieht.
  await mockPush(page, { permission: "granted", subscribed: true });
  await page.route("**/api/NotificationsApi/getNotificationSettings", (r) => json(r, { Ok: notifications({ Notices: { Questions: true, BankLoss: true }, BankLossOffered: true, Problem: PUSH_REFUSED }) }));
  await page.route("**/api/SettingsApi/getSettings", (r) =>
    json(r, {
      Comdirect: { HasClientId: true, HasClientSecret: true, HasUsername: true, HasPassword: true, AccountId: "kuenstliches-konto" },
      // ynab-sync-km6rx: die Karte „Konten“ mit beiden gespeicherten Konten (aus `getBudgetAccounts` unten).
      DefaultAccountId: W("YnabAccountId", SETTINGS_GIRO), QuickAddAccountId: W("YnabAccountId", SETTINGS_CASH),
      Sync: { DaysToFetch: 14, AutoFetchEnabled: true, AutoFetchIntervalMinutes: 360 },
      Ing: { HasUser: false, HasPin: false, Accounts: [], LoginBlock: null, SidecarConfigured: false, Depots: [] },
      Consors: { HasUser: false, HasPin: false, Depot: null, LoginBlock: null, TanNeeded: false, SidecarConfigured: false },
    })
  );
  await page.route("**/api/LedgerApi/getBudgetAccounts", (r) =>
    json(r, {
      Ok: [
        { Id: W("YnabAccountId", SETTINGS_GIRO), Name: "Girokonto für den Alltag der ganzen Familie", Balance: eur(1234.5), OnBudget: true, Closed: false },
        { Id: W("YnabAccountId", SETTINGS_CASH), Name: "Barkasse", Balance: eur(84.2), OnBudget: true, Closed: false },
      ],
    })
  );
  // budgeting-sctz7: die Karte „Erwartete Einnahmen“ mit allen drei Marken, einem langen Namen und einem langen Payee.
  await mockExpectedIncomes(page, {
    incomes: [
      expectedIncome(1, "Untermiete", 180, 5, "Max Beispiel", { State: { IncomeArrived: { Day: "2026-11-04T00:00:00", Uncategorized: null } } }),
      expectedIncome(2, "Kindergeld für beide Kinder der ganzen Familie", 12345.67, 6, LONG_INCOME_PAYEE, { State: "IncomeMissed" }),
      expectedIncome(3, "Garagenmiete", 60, 25, "Familie Beispiel"),
    ],
    candidates: [{ Payee: LONG_INCOME_PAYEE, Amount: eur(12345.67), Date: "2026-11-02T00:00:00", AccountName: "Girokonto für den Alltag der ganzen Familie" }],
  });
  // factsheets-pqk6h: die Karte „Personen“ mit einem langen Namen (Invariante 4), einer Person mit Steckbriefen
  // (Löschen gesperrt) und einer ohne. Die Zahl kommt aus dem Lesemodell der Steckbriefe.
  await page.route("**/api/FactsheetApi/getPersons", (r) =>
    json(r, {
      Ok: [
        { Id: guid(9501), Name: "Erika Mustermann mit einem sehr langen Namen für die Zeile in den Einstellungen", Position: 1 },
        { Id: guid(9502), Name: "Max Beispiel", Position: 2 },
      ],
    })
  );
  await page.route("**/api/FactsheetApi/getFactsheetOverview", (r) =>
    json(r, {
      Ok: {
        Factsheets: [1, 2].map((n) => ({
          Factsheet: {
            Id: guid(9600 + n), CategoryId: guid(9700), Kind: "Insurance", State: "Running", Provider: "Ausgedachte Versicherung",
            CustomerNumber: null, RunsUntil: null, RenewsByMonths: null, NoticePeriod: null, PortalUrl: null, CancellationUrl: null,
            DocumentsUrl: null, Note: null, PersonId: guid(9501), CreatedAt: "2026-12-01T00:00:00", ChangedAt: "2026-12-01T00:00:00",
          },
          CategoryName: "Versicherungen", GroupName: "Fixkosten", Anchor: "Active", Target: null, PersonName: null,
          Deadline: "NoDeadline",
        })),
        CategoriesWithoutFactsheet: [],
        // factsheets-aa7y2 (parallel auf main): die Liste „Keiner nötig“; ein Feld zu viel liest der heutige Client nicht.
        NoFactsheetNeeded: [],
      },
    })
  );
}
const openSettings = async (page) => page.locator('[data-testid="auto-fetch-switch"]').waitFor();
/// Die Karte mit dem Titel `title` (Kopf `h2` in der Karte).
const settingsCard = (page, title) => page.getByRole("heading", { name: title, exact: true }).locator("xpath=ancestor::div[2]");

/// banking-import-vwhfm: das Konto für Neue Buchung lehnt der Server ab (ynab-sync-km6rx: in der Karte „Konten“).
async function mockSettingsFeedback(page) {
  await mockSettings(page);
  await page.route("**/api/BookingSettingsApi/setQuickAddAccount", (r) => json(r, { Error: { LocalWriteFailed: "Datenbankfehler, der Grund steht im Server-Log." } }));
}

// ============================================================
// Karte ING (banking-import-n4z2a, Skizze ING)
// ============================================================

/// Erfundene Test-IBANs, keine echten Konten.
const ING_GIRO = "DE00000000000000004711";
const ING_EXTRA = "DE00000000000000000815";
const ING_YNAB_GIRO = guid(9201);
const ING_YNAB_EXTRA = guid(9202);
/// `IngSettingsView`, wie der Server sie liefert. Kennung und PIN gibt es im Client nur als „gesetzt“.
const ingView = (over = {}) => ({ HasUser: true, HasPin: true, Accounts: [], LoginBlock: null, SidecarConfigured: true, Depots: [], ...over });
/// Die Depots der ING im Verbindungstest (banking-import-h6qw5): drei „Direkt-Depot“, nur an den letzten vier Ziffern
/// unterscheidbar, keins mit Konto im Kassenbuch (Skizze Wählen). Erfundene Ziffern.
export const ING_DEPOT_OFFERS = ["1234", "5678", "9012"].map((Key) => ({ Key, Product: "Direkt-Depot", LedgerAccountName: null }));

/// `ConsorsSettingsView`, wie der Server sie liefert (banking-import-nqgt0). Kennung und PIN nur als „gesetzt“.
export const consorsView = (over = {}) => ({ HasUser: true, HasPin: true, Depot: null, LoginBlock: null, TanNeeded: false, SidecarConfigured: true, ...over });
/// Das Depot der Consorsbank: die Bank nennt es nur „Depot“. Erfundene Ziffern.
export const CONSORS_DEPOT_OFFER = { Key: "4321", Product: "Depot", LedgerAccountName: null };
const NO_CONSORS = consorsView({ HasUser: false, HasPin: false, SidecarConfigured: false });

/// Comdirect eingerichtet wie `mockSettings`, dazu die ING mit `ing`, Konten mit langen Namen und großen Salden,
/// der Verbindungstest mit Girokonto, Extra-Konto und drei Depots (getrennt von den Konten, banking-import-h6qw5).
/// `consors`: die Karte Consors, ihre Anmeldung gelingt mit und ohne TAN und liefert ein Depot.
export const mockSettingsIng = (ing, consors = NO_CONSORS) => async (page) => {
  await mockSettings(page);
  await page.route("**/api/SettingsApi/getSettings", (r) =>
    json(r, {
      Comdirect: { HasClientId: true, HasClientSecret: true, HasUsername: true, HasPassword: true, AccountId: "kuenstliches-konto" },
      DefaultAccountId: null, QuickAddAccountId: null,
      Sync: { DaysToFetch: 30, AutoFetchEnabled: true, AutoFetchIntervalMinutes: 360 },
      Ing: ing,
      Consors: consors,
    })
  );
  for (const call of ["testConsorsConnection", "connectConsorsWithTan"]) {
    await page.route(`**/api/SettingsApi/${call}`, (r) => json(r, { Ok: { ConsorsConnected: [[CONSORS_DEPOT_OFFER], "HoldingsNotAsked"] } }));
  }
  await page.route("**/api/SettingsApi/saveConsorsDepot", (r) => json(r, { Ok: null }));
  await page.route("**/api/LedgerApi/getBudgetAccounts", (r) =>
    json(r, {
      Ok: [
        { Id: W("YnabAccountId", ING_YNAB_GIRO), Name: "ING Girokonto für den Alltag der ganzen Familie", Balance: eur(97.84), OnBudget: true, Closed: false },
        { Id: W("YnabAccountId", ING_YNAB_EXTRA), Name: "Tagesgeld ING", Balance: eur(28125.79), OnBudget: false, Closed: false },
      ],
    })
  );
  await page.route("**/api/SettingsApi/testIngConnection", (r) =>
    json(r, {
      Ok: {
        BankAccounts: [
          { Iban: ING_GIRO, ProductName: "Girokonto", StatementsAllowed: true },
          { Iban: ING_EXTRA, ProductName: "Extra-Konto", StatementsAllowed: true },
        ],
        OfferedDepots: ING_DEPOT_OFFERS,
      },
    })
  );
  await page.route("**/api/SettingsApi/saveIngImportAccounts", (r) => json(r, { Ok: null }));
  await page.route("**/api/SettingsApi/saveIngCredentials", (r) =>
    json(r, { Error: { IngSettingsInvalid: ["Das Passwort hat mindestens 5 Zeichen."] } })
  );
};
export const ingCard = (page) => page.locator('[data-testid="settings-ing-card"]');
export const consorsCard = (page) => page.locator('[data-testid="settings-consors-card"]');
export const openIngCard = async (page) => {
  await openSettings(page);
  await ingCard(page).getByRole("heading", { name: "ING-Verbindung" }).waitFor();
};

// ============================================================
// Abrufen (banking-import-d0fey)
// ============================================================

const SYNC_ID = { SyncSessionId: "00000000-0000-4000-8000-0000000a5a01" };
/// Eine Sitzung, wie der Server sie liefert (`SyncSession`).
/// Seit banking-import-t7adz (ADR 0103) mit `Banks`: ING und Consors nicht eingerichtet, Comdirect mit den Zahlen der Sitzung;
/// wartet die Sitzung auf die TAN, steht Comdirect noch nicht darin.
export const syncSession = (Status, Counts = {}) => {
  const counts = { NewEntries: 0, ByRule: 0, ByOrderId: 0, WithoutCategory: 0, SafeDuplicatesSkipped: 0, Held: 0, FutureDated: 0, VanishedKeys: 0, ...Counts };
  const fints = ["Ing", "Consors"].map((Bank) => ({ Bank, Outcome: { BankSkipped: "NotSetUp" } }));
  return {
    Id: SYNC_ID,
    StartedAt: TODAY,
    CompletedAt: null,
    Status,
    Trigger: "Manual",
    Counts: counts,
    Banks: Status === "AwaitingTan" ? fints : [...fints, { Bank: "Comdirect", Outcome: { BankRan: [counts, null] } }],
  };
};
/// Das Ergebnis des Prototyps, mit Bestellnummer und einem Umsatz mit Datum in der Zukunft (Abweichung (b); bis
/// banking-import-h71zn stand hier „nicht in YNAB“), damit der Satz am Handy umbricht.
export const FETCH_RESULT = { NewEntries: 6, ByRule: 2, ByOrderId: 1, WithoutCategory: 3, SafeDuplicatesSkipped: 2, Held: 1, FutureDated: 1, VanishedKeys: 0 };

/// Die Übersicht mit dem Sheet „Abrufen“: `startSync` antwortet mit `start`, `confirmTan` mit dem fertigen Abruf.
const mockFetch = (start) => async (page) => {
  await mockOverview(page);
  await page.route("**/api/SyncApi/startSync", (r) => json(r, { Ok: start }));
  await page.route("**/api/SyncApi/confirmTan", (r) => json(r, { Ok: syncSession("Completed", FETCH_RESULT) }));
};
const fetchLayer = (page) => page.locator('[data-layer="dialog"]').or(page.locator(".bottom-sheet.active").first());
const openFetch = (ready) => async (page) => {
  await openOverview(page);
  await page.getByRole("button", { name: "Abrufen" }).locator("visible=true").first().click();
  await fetchLayer(page).locator(`[data-testid="${ready}"]`).waitFor();
};

// ============================================================
// Übersicht (design-system-k6kfw)
// ============================================================

/// Monat und neueste Buchungen der Übersicht: lange Payees, eine Buchung ohne Kategorie, große Beträge.
async function mockOverview(page) {
  await mockBudget(page);
  // Zu verteilen über 0 (budgeting-q8m4z): „Zu tun“ zeigt den Eintrag „Zu verteilen ist im Minus“ nur in
  // `uebersicht-zu-tun-minus`.
  await page.route("**/api/BudgetApi/getBudgetMonth", (r) => {
    const [key] = JSON.parse(r.request().postData() ?? "[]");
    return json(r, { Ok: budgetMonthPositive(key) });
  });
  const accountId = NAV_ACCOUNTS.DefaultAccountId;
  const entries = Array.from({ length: 6 }, (_, n) =>
    buildEntryFixture(accountId, n, n === 0 ? { Payee: LONG_PAYEE, CategoryName: null, Amount: eur(-123456.78) } : {})
  );
  await page.route("**/api/LedgerApi/getLedgerEntriesPage", (r) =>
    json(r, { Entries: entries, TotalCount: 6, TotalAmount: eur(-1000), DeletedCount: 0, NeedsReviewCount: 0, QuestionCounts: [], WithoutCategoryCount: 0 })
  );
  // „Zu tun“ (ledger-s1weh): kein bekannter Import. Die Einträge kommen aus dem Monat.
  await page.route("**/api/SyncApi/getSyncHistory", (r) => json(r, []));
}
/// Die Übersicht steht, sobald der Monat da ist oder sein Platzhalter (beim verzögerten Monat, Invariante 9).
const openOverview = async (page) =>
  page.locator('[data-testid="overview-month"], [data-testid="overview-month-loading"]').first().waitFor();

// ============================================================
// Durchgehen (ledger-v6s7c)
// ============================================================

/// Ein Memo mit 500 Zeichen (die Grenze von YNAB, ADR 0062) für die Karte im Durchgehen (ledger-wg42w).
const LONG_MEMO = "Sammelbestellung für das Sommerfest im Garten: Getränke, Kohle, Servietten, Pappteller, Grillanzünder, Salate und die Torte für den Geburtstag von Oma. ".repeat(4).slice(0, 500);

/// Die Karten der Schlange: lange Namen und große Beträge (Invariante 4). `REVIEW_QUEUE.<art>` ist je eine Buchung.
export const REVIEW_QUEUE = (() => {
  const accountId = NAV_ACCOUNTS.DefaultAccountId;
  const lebensmittel = { CategoryId: CATEGORY_IDS.lebensmittel, CategoryName: "Lebensmittel", CategoryGroupName: "Alltag" };
  const base = { Date: TODAY, NeedsReview: true, Origin: "ImportedFromComdirect", UserName: null };
  return {
    held: buildEntryFixture(accountId, 61, {
      ...base,
      Payee: HELD_PAYEE,
      Amount: eur(-12345.67),
      CategoryId: null,
      CategoryName: null,
      CategoryGroupName: null,
      PossibleDuplicate: { ...POSSIBLE_DUPLICATE, MatchDate: "2025-03-10T00:00:00.0000000", Reason: "Gleicher Betrag, gleicher Tag, gleicher Payee, aber eine andere Bank-Referenz." },
    }),
    plain: buildEntryFixture(accountId, 62, { ...base, Payee: LONG_PAYEE, Amount: eur(-123456.78), ...lebensmittel }),
    amazon: buildEntryFixture(accountId, 63, {
      ...base,
      Payee: "AMAZON PAYMENTS",
      Origin: "MirroredFromYnab",
      UserName: null,
      Amount: eur(-21.5),
      OpenQuestion: openQuestion(guid(9502), USERS[0], USERS[1]),
      CategoryFromOrderId: true,
      ...lebensmittel,
      ExternalLinks: [
        { Label: "Bestellung 302-7654321-2222222", Url: "https://www.amazon.de/gp/your-account/order-details?orderID=302-7654321-2222222" },
      ],
    }),
    open: buildEntryFixture(accountId, 64, { ...base, Payee: "Markt ohne Kategorie", Amount: eur(-42.8), CategoryId: null, CategoryName: null, CategoryGroupName: null }),
    // ledger-wg42w: das Memo auf der Karte nur zum Lesen, so lang, wie Platz ist: 500 Zeichen mit langem Payee, gekürzt.
    memoLong: buildEntryFixture(accountId, 69, { ...base, Payee: LONG_PAYEE, Amount: eur(-123456.78), Memo: LONG_MEMO, ...lebensmittel }),
  };
})();

/// Die Seite „Durchgehen“ mit dieser Schlange. Das Neulesen einer Karte liefert ihren Stand aus `state`, damit
/// Befehle (Kategorie, Prüfvermerk, Verwerfen) ihn ändern können; `state.calls` sammelt die Befehle. `conflicts` sind die
/// Konflikte der Regeln (`ruleConflict`), `categoryNames` die Namen nach einer Wahl, ohne Eintrag „Lebensmittel“.
export async function mockReview(page, queue, { conflicts = [], categoryNames = {} } = {}) {
  await mockApp(page);
  const state = { byId: new Map(queue.map((e) => [e.Id, { ...e }])), calls: [] };
  const ruleCall = (endpoint, body) =>
    page.route(`**/api/RulesApi/${endpoint}`, (r) => {
      state.calls.push({ endpoint, args: r.request().postDataJSON() });
      return json(r, body);
    });
  await page.route("**/api/RulesApi/getRuleConflicts", (r) => json(r, conflicts));
  await page.route("**/api/RulesApi/getRulePrecedences", (r) => json(r, []));
  await ruleCall("setRulePrecedence", { Ok: [] });
  await ruleCall("undoRulePrecedence", { Ok: null });
  const answer = (r, body) => json(r, body);
  await page.route("**/api/LedgerApi/getReviewQueue", (r) => answer(r, queue.map((e) => state.byId.get(e.Id))));
  await page.route("**/api/LedgerApi/getLedgerEntry", (r) => {
    const [id] = r.request().postDataJSON();
    return answer(r, state.byId.get(id) ?? null);
  });
  await page.route("**/api/LedgerApi/getPayeeCategorySuggestions", (r) =>
    answer(r, [{ YnabCategoryId: CATEGORY_IDS.bahn }, { YnabCategoryId: CATEGORY_IDS.nebenkosten }])
  );
  await page.route("**/api/LedgerApi/getEntryHistory", (r) => answer(r, []));
  await page.route("**/api/LedgerApi/getLedgerPayeeSuggestions", (r) => answer(r, []));
  await page.route("**/api/LedgerApi/setEntryCategory", (r) => {
    const [id, category] = r.request().postDataJSON();
    state.calls.push({ endpoint: "setEntryCategory", id, category });
    const entry = state.byId.get(id);
    const categoryId = category && category.YnabCategoryId;
    const named = categoryId ? { CategoryName: categoryNames[categoryId] ?? "Lebensmittel", CategoryGroupName: "Alltag" } : { CategoryName: null, CategoryGroupName: null };
    state.byId.set(id, { ...entry, CategoryId: categoryId ?? null, ...named });
    return answer(r, { Ok: { Previous: null, Change: "CategoryChanged", PreviousTransferAccountId: null, LinkedCounterpartDate: null, ChangedEntries: null } });
  });
  await page.route("**/api/LedgerApi/setReviewMark", (r) => {
    const [id] = r.request().postDataJSON();
    state.calls.push({ endpoint: "setReviewMark", id });
    state.byId.set(id, { ...state.byId.get(id), NeedsReview: false });
    return answer(r, { Ok: { Previous: { IsApproved: false, ClearedState: "ReviewUncleared" }, Change: "ReviewMarkChanged" } });
  });
  // „Rückgängig“ nach „Passt“ (ledger-pz5wv): der Vorzustand aus der Antwort kommt zurück.
  await page.route("**/api/LedgerApi/restoreReviewMark", (r) => {
    const [id, previous] = r.request().postDataJSON();
    state.calls.push({ endpoint: "restoreReviewMark", id, previous });
    state.byId.set(id, { ...state.byId.get(id), NeedsReview: true });
    return answer(r, { Ok: { Previous: { IsApproved: true, ClearedState: "ReviewUncleared" }, Change: "ReviewMarkChanged" } });
  });
  await page.route("**/api/LedgerApi/askUser", (r) => {
    const [id, asked] = r.request().postDataJSON();
    state.calls.push({ endpoint: "askUser", id, asked });
    const question = openQuestion(guid(9503), USERS[0], USERS[1]);
    state.byId.set(id, { ...state.byId.get(id), OpenQuestion: question });
    return answer(r, { Ok: { Question: question, Undo: { EntryId: id, ExpectedQuestionId: question.QuestionId, PreviousQuestionId: null } } });
  });
  await page.route("**/api/LedgerApi/discardDuplicateEntry", (r) => {
    const [id] = r.request().postDataJSON();
    state.calls.push({ endpoint: "discardDuplicateEntry", id });
    state.byId.set(id, { ...state.byId.get(id), Removal: "RemovedAsDuplicate" });
    return answer(r, { Ok: null });
  });
  return state;
}

/// „Fragen an dich“ (ledger-g6jy5) auf Lenas Gerät: Roman hat zu jeder Buchung aus `queue` gefragt, die Schlange kommt in
/// dieser Folge. Sonst wie `mockReview`; „Roman fragen“ gibt die Frage an Roman zurück. Zu prüfen ist nichts: lädt die Seite
/// die Schlange des Durchgehens statt der Fragen, bleibt sie leer.
export async function mockQuestions(page, queue, askedAt) {
  await rememberUser(page, LENA_ID);
  const [roman, lena] = USERS;
  const asked = queue.map((e, i) => ({ ...e, OpenQuestion: openQuestion(guid(9600 + i), roman, lena, askedAt) }));
  const state = await mockReview(page, asked);
  await page.route("**/api/LedgerApi/getReviewQueue", (r) => json(r, []));
  const change = (id, question) => {
    const before = state.byId.get(id).OpenQuestion;
    state.byId.set(id, { ...state.byId.get(id), OpenQuestion: question });
    const undo = { EntryId: id, ExpectedQuestionId: question?.QuestionId ?? null, PreviousQuestionId: before?.QuestionId ?? null };
    return { Ok: { Question: question, Undo: undo } };
  };
  await page.route("**/api/LedgerApi/getOpenQuestionEntries", (r) => json(r, asked.map((e) => state.byId.get(e.Id)).filter((e) => e.OpenQuestion)));
  await page.route("**/api/LedgerApi/resolveQuestion", (r) => {
    const [id] = r.request().postDataJSON();
    state.calls.push({ endpoint: "resolveQuestion", id });
    return json(r, change(id, null));
  });
  await page.route("**/api/LedgerApi/askUser", (r) => {
    const [id, user] = r.request().postDataJSON();
    state.calls.push({ endpoint: "askUser", id, user });
    return json(r, change(id, openQuestion(guid(9700), lena, roman)));
  });
  await page.route("**/api/LedgerApi/setEntryMemo", (r) => {
    const [id, memo] = r.request().postDataJSON();
    state.calls.push({ endpoint: "setEntryMemo", id, memo });
    const previous = state.byId.get(id).Memo;
    state.byId.set(id, { ...state.byId.get(id), Memo: memo });
    return json(r, { Ok: { PreviousMemo: previous, CurrentMemo: memo, MemoChange: "MemoChanged" } });
  });
  return state;
}

/// „Fragen an dich“ (ledger-g6jy5) füllt an jeder Breite den Platz und scrollt nicht, der Hauptknopf steht im Bild. Am PC
/// öffnet die Kategorie-Auswahl in der Karte, die selbst scrollt: sie steht ganz darin, samt Fußzeile und Rand (Bug aus dem
/// Review: bei 1024 × 768 war sie unten abgeschnitten).
const checkQuestionsPage = async (page, { mobile }) => {
  const full = page.viewportSize();
  const sizes = mobile ? [full, { width: NARROW_WIDTH, height: full.height }] : [full, { width: 1024, height: 768 }];
  await page.locator('[data-testid="questions-suggestions"]').waitFor();
  for (const size of sizes) {
    const where = `Fragen an dich @ ${size.width} × ${size.height}`;
    await page.setViewportSize(size);
    await settle(page, { where });
    const box = await page.evaluate(() => {
      const root = document.scrollingElement;
      return { page: root.scrollHeight, wide: root.scrollWidth, main: document.querySelector('[data-testid="questions-done"]').getBoundingClientRect().bottom };
    });
    if (box.page > size.height) throw new Error(`${where}: Seite ist ${box.page} px hoch`);
    if (box.wide > size.width) throw new Error(`${where}: seitliches Scrollen (${box.wide} px)`);
    if (box.main > size.height) throw new Error(`${where}: Hauptknopf endet bei ${box.main} px`);
    if (mobile) continue;
    await page.locator('[data-testid="questions-category"]').click();
    await page.locator('[data-testid="category-picker-footer-hint"]').waitFor();
    await settle(page, { where: `${where}, Kategorie` });
    const picker = await page.evaluate(() => {
      const rect = (selector) => {
        const { top, bottom } = document.querySelector(selector).getBoundingClientRect();
        return { top, bottom };
      };
      return { card: rect('[data-testid="questions-card"]'), layer: rect('[data-layer="popover"]'), foot: rect('[data-testid="category-picker-footer-hint"]'), list: rect('[data-layer="popover"] [role="listbox"]') };
    });
    const { card, layer, foot, list } = picker;
    if (layer.top < card.top || layer.bottom > card.bottom || foot.bottom > layer.bottom || list.bottom > foot.top)
      throw new Error(`${where}: Auswahl der Kategorie abgeschnitten (${JSON.stringify(picker)})`);
    if (list.bottom - list.top < 100) throw new Error(`${where}: Liste nur ${list.bottom - list.top} px hoch`);
    await page.keyboard.press("Escape");
    await page.locator('[data-layer="popover"]').waitFor({ state: "detached" });
  }
  await page.setViewportSize(full);
};

/// Der Tipp auf eine Nachricht, wie ihn der Service Worker an die offene App meldet (`Pwa.onOpenPage`, ledger-qbt3r).
export const tapNotification = (page, target) =>
  page.evaluate(
    (route) => navigator.serviceWorker.dispatchEvent(new MessageEvent("message", { data: { type: "bb-open-page", target: route } })),
    target,
  );

const reviewOpen = (testId) => async (page) => page.locator(`[data-testid="${testId}"]`).first().waitFor();
/// Das Durchgehen mit offenen „Details“ (ledger-hme9k): am Handy das Detail-Sheet, am PC das Panel neben der Karte.
const openReviewDetails = async (page) => {
  // Erst wenn die Vorschläge stehen, steht die Karte still.
  await page.locator('[data-testid="review-suggestions"]').first().waitFor();
  await page.locator('[data-testid="review-details"]').first().click();
  await page.locator('[data-testid="detail-payee"]').filter({ visible: true }).first().waitFor();
};
/// Die Zeile unter dem Hauptknopf am Handy (ledger-s2cg3): ohne Scrollen im Bild. Am PC ist sie ohne letzte Aktion leer
/// (ledger-pz5wv) und wird hier nicht geprüft.
const reviewFoot = (page, { mobile }) => (mobile ? page.locator('[data-testid="review-foot"]') : null);
/// Der Memo-Text auf der Karte (ledger-wg42w), nachdem die Vorschläge stehen: gekürzt (`-webkit-line-clamp`), Zahl der
/// sichtbaren Zeilen, `title`, und ob der Scrollbereich der Karte überläuft.
const reviewMemoText = async (page) => {
  await page.locator('[data-testid="review-suggestions"]').first().waitFor();
  await frames(page);
  return page.locator('[data-testid="review-memo-text"]').first().evaluate((el) => {
    const s = getComputedStyle(el);
    const area = el.closest("[data-review-scroll]");
    return {
      clamped: s.webkitLineClamp !== "none" && s.webkitLineClamp !== "",
      lines: Math.round(el.clientHeight / parseFloat(s.lineHeight)),
      title: (el.getAttribute("title") ?? "").length > 0,
      overflow: area.scrollHeight > area.clientHeight + 1,
      // Gekürzt wird nur das Memo: keine andere Zeile der Karte ist gestaucht (eine Zeile mit fester Mindesthöhe,
      // etwa der Payee-Knopf, schrumpfte sonst im Flex-Layout und überlappte den Betrag).
      squeezed: [...area.children]
        .filter((c) => !c.contains(el) && c.scrollHeight > c.clientHeight + 1)
        .map((c) => c.getAttribute("data-testid") ?? c.tagName),
    };
  });
};
/// ledger-v8ejy: „Verwerfen“, „Ist neu“ und „Passt, weiter“ brechen ab. Der gelbe Satz mit dem längsten Grund steht unter dem Hauptknopf, bricht um und
/// verdeckt keinen Knopf der Karte; die Karte bleibt stehen. Endet auf „Fragen an dich“.
const checkUnclearDecisions = async (page) => {
  const button = (name) => page.getByRole("button", { name, exact: true }).locator("visible=true").first();
  for (const [entry, card, tap, others, sentence] of [
    [REVIEW_QUEUE.held, "review-duplicate-card", "Ist doppelt, verwerfen", ["Ist neu"], "Ob die Buchung verworfen ist, ist unklar:"],
    [REVIEW_QUEUE.held, "review-duplicate-card", "Ist neu", ["Ist doppelt, verwerfen"], "Ob die Buchung als neu übernommen ist, ist unklar:"],
    [REVIEW_QUEUE.plain, "review-card", "Passt, weiter", ["Später"], "Ob die Buchung geprüft ist, ist unklar:"],
  ]) {
    await mockReview(page, [entry]);
    // Nach `mockReview`, dessen Antworten sonst vorgehen.
    await page.route("**/api/LedgerApi/discardDuplicateEntry", serverError);
    await page.route("**/api/LedgerApi/confirmEntryIsNew", serverError);
    await page.route("**/api/LedgerApi/setReviewMark", serverError);
    await page.evaluate(() => (location.hash = "#/review"));
    await reviewOpen(card)(page);
    await button(tap).click();
    const line = page.getByTestId("review-foot").getByTestId("feedback-line");
    await line.getByText(sentence).waitFor();
    await frames(page);
    await expectWrapped(line, `gelber Satz nach „${tap}“`);
    const cut = await line.evaluate((el) => [el, ...el.querySelectorAll("*")].some((e) => getComputedStyle(e).overflowY !== "visible" && e.scrollHeight > e.clientHeight + 1));
    if (cut) throw new Error(`gelber Satz nach „${tap}“ ist abgeschnitten`);
    await expectClearOf(line, [tap, ...others].map(button), `Der gelbe Satz nach „${tap}“`);
    await reviewOpen(card)(page);
    await page.evaluate(() => (location.hash = "#/fragen"));
    await page.getByTestId("questions-title").waitFor();
  }
  await page.unroute("**/api/LedgerApi/setReviewMark", serverError);
  await page.unroute("**/api/LedgerApi/confirmEntryIsNew", serverError);
  await page.unroute("**/api/LedgerApi/discardDuplicateEntry", serverError);
};
/// categorization-gkrpn: Karte, auf die drei Regeln passen, mit langen Namen, dazu alles, was eine Karte sonst noch trägt.
const CONFLICT_CARD = {
  ...REVIEW_QUEUE.open,
  Payee: LONG_PAYEE,
  Amount: eur(-123456.78),
  ReplacedCounterpartDate: "2025-03-10T00:00:00.0000000",
  OpenQuestion: openQuestion(guid(9504), USERS[0], USERS[1]),
};
const mockRuleConflict = (page) =>
  mockReview(page, [CONFLICT_CARD], {
    conflicts: [
      ruleConflict(CONFLICT_CARD.Id, [
        [2, LONG_RULE, [guid(2), LONG_CATEGORY]],
        [1, "Regel eins", [CATEGORY_IDS.lebensmittel, "Lebensmittel"]],
        [3, `${LONG_RULE} drei`, [CATEGORY_IDS.bahn, "Bahn"]],
      ], 2),
    ],
  });
/// Was nach einer Wahl auf der Karte steht, mit den längsten Texten und allen Invarianten für Karten: die Zeile „gewinnt ab jetzt
/// gegen“, der unklare Vorrang, das Angebot „ändern?“, sein Konflikt und sein Ergebnis. Eigene Zustände lägen an derselben Stelle.
const checkRuleBlocks = async (page, { width }) => {
  const card = page.locator('[data-testid="review-card"]');
  const check = async (testId, where) => {
    await card.locator(`[data-testid="${testId}"]`).waitFor();
    await settle(page, { where });
    const found = await measure(page, { width, checks: [1, 2, 3, 4, 10, 11, 17] });
    if (found.length > 0) throw new Error(`${where}: ${found.map((v) => `Invariante ${v.inv}, ${v.selector}: ${v.value}`).join("; ")}`);
  };
  const reopen = async () => {
    await page.evaluate(() => (location.hash = "#/"));
    await card.waitFor({ state: "detached" });
    await page.evaluate(() => (location.hash = "#/review"));
    await card.waitFor();
  };
  await mockRuleConflict(page);
  await page.evaluate(() => (location.hash = "#/review"));
  await card.locator('[data-testid="review-conflict-option"]').first().click();
  await card.getByText(`„${LONG_RULE}“ gewinnt ab jetzt gegen „Regel eins“ und „${LONG_RULE} drei“.`).waitFor();
  await check("review-conflict-done", "Wahl der Regel, fertig");
  await mockRuleConflict(page);
  await page.route("**/api/RulesApi/setRulePrecedence", serverError);
  await reopen();
  await card.locator('[data-testid="review-conflict-option"]').first().click();
  await card.getByText("Ob der Vorrang gespeichert ist, ist unklar").waitFor();
  await check("review-conflict-done", "Wahl der Regel, Vorrang unklar");

  await mockReview(page, [{ ...CONFLICT_CARD, ReplacedCounterpartDate: null, OpenQuestion: null }]);
  await page.route("**/api/RulesApi/ruleVerdictFor", (r) => json(r, ruleNewAmount(2, LONG_RULE, 123456.7, 123456.78)));
  await page.route("**/api/RulesApi/updateRule", (r) => json(r, rulesUndecided(ruleCollision(2, LONG_RULE, [2, LONG_CATEGORY], 12116, LONG_PAYEE, "2026-12-30"))));
  await reopen();
  await card.locator('[data-testid="review-suggestions"] button').first().click();
  await check("review-rule-amount", "Neuer Preis, Angebot");
  await card.getByRole("button", { name: "Ändern", exact: true }).click();
  await card.getByText("Noch offen, welche Regel gewinnt").waitFor();
  await check("review-rule-amount", "Neuer Preis, offener Konflikt");
  await page.route("**/api/RulesApi/updateRule", (r) => json(r, { Ok: ruleFixture(2, LONG_RULE, "muster", 2, { amount: 123456.78 }) }));
  await reopen();
  await card.locator('[data-testid="review-suggestions"] button').first().click();
  await card.getByRole("button", { name: "Ändern", exact: true }).click();
  await check("review-rule-amount-done", "Neuer Preis, geändert");
};
const reviewPrimary = (name) => (page) => page.getByRole("button", { name, exact: true }).locator("visible=true").first();

// budgeting-q8m4z: Minus in „Zu verteilen“ ausgleichen. Das Sheet (am PC das Panel) öffnet über den Kopf; „Kleidung“ hat
// 1.600,00 € verfügbar, „Kategorie 1“ 10,00 €. Der Bericht von `assignMany` kommt je Zustand fertig.
const balanceReport = (lines) => ({ ApplicationId: guid(89), Month: CURRENT, Lines: lines, ActualToBeBudgeted: null });
const balanceLine = (n, name, amount) => ({ CategoryId: guid(n), CategoryName: name, OldAssigned: eur(1600), NewAssigned: eur(1600 - amount) });
const mockBudgetBalance = (report) => async (page) => {
  await mockBudget(page);
  await page.route("**/api/BudgetApi/assignMany", (r) => json(r, { Ok: report }));
};
/// Der Monat mit einer offenen Summe bei COVERED_WIDTHS, sonst wie `budgetMonth` (budgeting-wht0m).
const mockCoveredMonth = (page, expected) =>
  page.route("**/api/BudgetApi/getBudgetMonth", (r) => {
    const [key] = JSON.parse(r.request().postData() ?? "[]");
    return json(r, { Ok: { ...budgetMonth(key), OpenExpectedIncome: isCovered(page) ? eur(expected) : null } });
  });
/// Der Monat von `budget-kopf-minus`: rot mit dreistelligem Minus, bei COVERED_HEAD_WIDTHS gelb und alles fünfstellig. Die
/// Überziehung nur ab 1440 px: darunter kommt ihr Knopf in einer eigenen Zeile und schöbe die Liste beim Laden.
const headMonth = (page, key) => {
  if (!isCovered(page, COVERED_HEAD_WIDTHS)) return { ...budgetMonth(key), ToBeBudgeted: eur(-182.9) };
  const covered = { ...budgetMonth(key), OpenExpectedIncome: eur(23456.78) };
  if (page.viewportSize().width < PC_WIDTH) return covered;
  const parts = (amount, UncategorizedCount) => ({ Uncategorized: eur(amount), UncategorizedCount, Categories: [] });
  return {
    ...covered,
    MonthOverspent: eur(-11111.11), MonthOverspentParts: parts(-11111.11, 3),
    PreviousMonthOverspent: eur(0), PreviousMonthOverspentParts: parts(0, 0),
  };
};
/// Die Aufforderung im Block: „Ausgleichen ›“ im roten, „… erwartet ›“ im gelben.
const headPrompt = (page) =>
  page.locator('[data-testid="budget-to-be-budgeted"]:visible').getByText(isCovered(page, COVERED_HEAD_WIDTHS) ? "erwartet ›" : "Ausgleichen ›");
const balanceScope = (page, mobile) => (mobile ? page.locator(".bottom-sheet.fixed-height.active") : page.locator('aside[data-testid="budget-balance"]'));
const openBalance = async (page, mobile) => {
  await openBudget(page);
  await page.locator('[data-testid="budget-to-be-budgeted"]:visible').click();
  await balanceScope(page, mobile).locator('[data-testid="balance-status"]').waitFor();
};
const balanceField = (page, mobile, name) =>
  balanceScope(page, mobile).locator('[data-testid="balance-row"]').filter({ has: page.getByText(name, { exact: true }) }).locator("input");
const balanceSubmit = (page) => page.locator('[data-testid="balance-submit"]:visible button');
/// Der Kopf der Budget-Seite als eine Zeile (Invariante 13, budgeting-q8m4z, budgeting-xq9zb): am Handy die erste
/// Kopfzeile (Monat und die drei Icon-Knöpfe), der Block Zu verteilen steht dort außerhalb des Kopfs als eigene Zeile und
/// scrollt mit; ab 768 px die ganze Kopfzeile mit dem Block direkt neben dem Monat, auch mit fünfstelligem Betrag.
// budgeting-hv4t8, F3: unter 1440 px steht der Knopf zur Überziehung in einer zweiten Zeile unter dem Block; die erste
// Zeile ohne ihn bleibt eine Zeile. Ab 1440 px steht alles in einer.
const budgetHeadRow = (page, { width } = {}) =>
  page.locator(
    width >= PC_WIDTH
      ? '[data-testid="budget-month-switcher"]:visible > *'
      : '[data-testid="budget-month-switcher"]:visible > *:not([data-head-second])'
  );

// ============================================================
// Die Zustände
// ============================================================

/// Je Seite das Tor der Sicht „Übertragsziele“ im Zustand `kassenbuch-erfassen-feldfehler` (ledger-fb961).
const budgetAccountsGate = new WeakMap();

/// Bug ledger-h5d5q: „Neue Buchung“ buchte mit ungültigem Datum am letzten gültigen Tag. Das Absenden mit „31.02.2026“
/// setzt den Fokus ins Datumsfeld, das Feld ist rot und trägt den Hinweis. Danach gilt wieder „Heute“, der Zustand geht
/// mit dem Betragsfehler weiter. `form`: Sheet oder Panel, `press`: Tipp oder Klick.
async function expectCaptureDateError(form, press) {
  const date = form.locator("#capture-date-input");
  await form.locator('[data-testid="capture-amount"] input').fill("12,50");
  await date.fill("31.02.2026");
  await date.evaluate((el) => el.blur());
  await press(form.getByRole("button", { name: "Buchung anlegen", exact: true }));
  await orFail(
    form.locator('#capture-date-input:focus[aria-invalid="true"]').waitFor({ timeout: 5000 }),
    "Datumsfeld in Neue Buchung hat nach „31.02.2026“ und Absenden keinen Fokus oder kein aria-invalid"
  );
  await orFail(
    form.locator('[data-testid="capture-date"]').getByText("Datum als TT.MM.JJJJ").waitFor({ timeout: 5000 }),
    "Unter dem Datumsfeld in Neue Buchung fehlt „Datum als TT.MM.JJJJ“"
  );
  await press(form.getByTestId("capture-date-today"));
  await form.locator('#capture-date-input:not([aria-invalid="true"])').waitFor();
}

export const STATES = [
  // Bug F3 (budgeting-kjsht), Bug D3, budgeting-c6vn4: Zeilen mit Target am Handy, sticky Kopf, Breiten.
  // budgeting-baw01 (bis infrastructure-s4w7k eigener Zustand `budget-monatserster-minus`), budgeting-xq9zb: Zu verteilen
  // im Minus als roter Block mit fünfstelligem Betrag und „Ausgleichen ›“, darunter die Zeile Monatserster mit offenen
  // Einträgen (Targets anwenden, Überzogene decken) und einem erledigten (Targets geprüft).
  // budgeting-c9z7h: Pillen Verfügbar in drei Tönen (Geld da, 0, Minus), „überzogen“ an Essen, „fehlt“ an der langen
  // Kategorie, Gruppenköpfe mit dem langen Gruppennamen und fünfstelligen Summen (Alltag), zum Einklappen.
  // budgeting-me13q: am PC das Panel ohne Auswahl mit Monat, vier fünfstelligen Summen und „Braucht dich“ (überzogen,
  // fehlt, „Alle 7 mit Fehlbetrag“).
  {
    name: "budget",
    route: "/budget",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: mockBudget,
    open: async (page, { mobile, width }) => {
      await openBudget(page);
      await page.locator('[data-testid="budget-to-be-budgeted"]:visible').getByText("-12.345,67 €").waitFor();
      await page.locator('[data-testid="month-start-bar"]:visible [data-testid="month-start-apply"][data-state="open"]').waitFor();
      await page.locator('[data-testid="budget-overdrawn"]:visible').first().waitFor();
      await page.locator('[data-testid="budget-group-available"]:visible').getByText("13.933,17 €").waitFor();
      // budgeting-me13q: am PC das Panel ohne Auswahl mit fünfstelligen Summen und „Braucht dich“ samt „Alle 7 mit Fehlbetrag“.
      // Das Panel steht erst ab 1024 px (der Tasten-Sweep besucht den Zustand auch bei 900 px).
      if (!mobile && width >= 1024) {
        const overview = page.locator('[data-testid="budget-panel-overview"]');
        await overview.getByText("14.245,67 €").first().waitFor();
        await overview.locator('[data-testid="needs-you-all"]').getByText("Alle 7 mit Fehlbetrag").waitFor();
      }
    },
  },
  // budgeting-q8m4z: Zu verteilen im Minus wird im Kopf zum Knopf „Ausgleichen ›“, der Kopf bleibt eine Zeile. Ein dreistelliges
  // Minus wie in der Skizze; den fünfstelligen Betrag zeigt `budget-kopf-bb-rechnet`, auch bei 1024 px.
  // budgeting-px4n7: im Kopf steht der Knopf „Kategorien verwalten“ (am Handy nur das Symbol, ab 768 px mit „Kategorien“).
  // budgeting-c9z7h: bei 1280 px stehen neben dem Panel die Zeilen wie am Handy, mit Pille und Handy-Gruppenkopf.
  // budgeting-wnkgj: der Monat kommt verzögert, Kopf und Liste stehen danach, wo der Platzhalter stand (Invariante 9); bei
  // 1440 px ist es die Tabelle.
  {
    name: "budget-kopf-minus",
    route: "/budget",
    // budgeting-wht0m: bei COVERED_HEAD_WIDTHS der gelbe Block. Ohne Umbruch nach dem Betrag scrollte die Seite bei 768 px um
    // 4 px, ab 1440 px mit fünfstelliger Überziehung daneben um 34 px seitlich.
    widths: [...COVERED_HEAD_WIDTHS, 390, HANDY_WIDTH, 1024, 1280, PC_WIDTH],
    mock: async (page) => {
      await mockBudget(page);
      await page.route("**/api/SettingsApi/getSettings", (r) =>
        json(r, { Comdirect: null, DefaultAccountId: null, QuickAddAccountId: null, Sync: { DaysToFetch: 14, AutoFetchEnabled: true, AutoFetchIntervalMinutes: 360 }, Ing: null, Consors: null })
      );
      await page.route("**/api/BudgetApi/getBudgetMonth", (r) => {
        const [key] = JSON.parse(r.request().postData() ?? "[]");
        return json(r, { Ok: headMonth(page, key) });
      });
    },
    open: async (page, { deferred }) => {
      if (deferred) {
        await page.locator('[data-testid="budget-list-placeholder"]').waitFor();
        await page.locator('[data-testid="budget-month-name"]:visible').waitFor();
      } else {
        await openBudget(page);
        await headPrompt(page).waitFor();
      }
      await page.locator('[data-testid="budget-categories-button"]:visible').waitFor();
    },
    deferred: {
      api: "**/api/BudgetApi/getBudgetMonth",
      body: (page) => ({ Ok: headMonth(page, CURRENT) }),
      loaded: headPrompt,
      holds: (page) => page.locator('[data-testid="budget-list-area"]'),
    },
    // Bei 390 px bricht die Zeile Monatserster mit „14.060,00 anwenden ›“ in zwei Reihen um, der Platzhalter hält eine: die
    // Beträge kennt er vorher nicht. Bei 412 px steht alles in einer Reihe. Bei 768 px dasselbe, auch mit rotem Block.
    exceptions: [
      { width: 390, inv: 9, selector: '[data-testid="budget-list-area"]' },
      { width: 768, inv: 9, selector: '[data-testid="budget-list-area"]' },
    ],
    oneRow: budgetHeadRow,
  },
  // budgeting-q8m4z: das Sheet „Minus ausgleichen“ in der Eingabe, ein Betrag über Verfügbar (Fehler am Feld), am
  // Handy die Schritt-Knöpfe unter der Zeile. Der Knopf unten bleibt ohne Scrollen im Bild, auch bei offener Tastatur.
  {
    name: "budget-ausgleichen",
    route: "/budget",
    // budgeting-wht0m: bei COVERED_WIDTHS der gelbe Satz und der Link zur Liste, sonst der Link zum Hinterlegen.
    widths: [390, HANDY_WIDTH, 1280, ...COVERED_WIDTHS],
    mock: async (page) => {
      await mockBudgetBalance(balanceReport([]))(page);
      await mockCoveredMonth(page, 12345.67);
    },
    open: async (page, { mobile }) => {
      await openBalance(page, mobile);
      await balanceScope(page, mobile).getByTestId("balance-expected-link").waitFor();
      if (isCovered(page)) await balanceScope(page, mobile).getByTestId("balance-expected").waitFor();
      const field = balanceField(page, mobile, "Kleidung");
      await field.click();
      await field.fill("2000");
      const error = balanceScope(page, mobile).locator('[data-testid="balance-field-error"]');
      await error.waitFor();
      if (mobile) await balanceScope(page, mobile).locator('[data-testid="balance-steps"]').waitFor();
      // Regression Design-Review budgeting-q8m4z: das Feld über Verfügbar hatte nur rote Ziffern, mit Fokus einen Rand im
      // Akzent. Der Zustand gilt erst als hergestellt, wenn das Feld mit Fokus den Rand in der Farbe des Fehlertexts hat.
      const want = await error.evaluate((el) => getComputedStyle(el).color);
      await field.evaluate((el, want) => new Promise((done, fail) => {
        const until = performance.now() + 2000;
        const check = () => {
          const got = getComputedStyle(el).borderTopColor;
          if (got === want && document.activeElement === el) done();
          else if (performance.now() > until) fail(new Error(`Rand des Felds über Verfügbar ${got}, Fehlerfarbe ${want}, Fokus ${document.activeElement === el}`));
          else requestAnimationFrame(check);
        };
        check();
      }), want);
    },
    primary: (page) => balanceSubmit(page),
    keyboard: {
      focus: (page) => page.locator('.bottom-sheet.fixed-height.active [data-testid="balance-row"] input').first(),
      reach: (page) => page.locator('.bottom-sheet.fixed-height.active [data-testid="balance-row"] input').first(),
    },
  },
  // budgeting-q8m4z: die Zeile nach dem Lauf mit „Rückgängig“ bricht um, der Knopf bleibt im Bild.
  {
    name: "budget-ausgleichen-ergebnis",
    route: "/budget",
    widths: [390, HANDY_WIDTH, 1280],
    mock: mockBudgetBalance(
      balanceReport([
        balanceLine(3, "Kleidung", 100),
        balanceLine(2, LONG_CATEGORY, 10),
      ])
    ),
    open: async (page, { mobile }) => {
      await openBalance(page, mobile);
      await balanceField(page, mobile, "Kleidung").fill("100");
      await balanceField(page, mobile, LONG_CATEGORY).fill("10");
      await balanceSubmit(page).click();
      await balanceScope(page, mobile).locator('[data-testid="feedback-sheet-line"]').getByText("zurückgenommen").waitFor();
    },
    primary: (page) => balanceSubmit(page),
  },
  // budgeting-c5w2n: Tab Geld im Sheet, Feld und Knopf ohne Scrollen, auch bei offener Tastatur.
  {
    name: "budget-geld-zuweisen",
    route: "/budget",
    widths: [HANDY_WIDTH],
    mock: mockBudget,
    open: async (page, { mobile }) => {
      await openInspector(page, mobile, "Essen");
      await moneyMode(page, "Zuweisen").click();
      await page.locator('[data-testid="assign-field"] input:visible').waitFor();
    },
    primary: (page) => page.locator('.bottom-sheet.active [data-testid="assign-missing"] button'),
    keyboard: {
      focus: (page) => page.locator('.bottom-sheet.active [data-testid="assign-field"] input'),
      reach: (page) => page.locator('.bottom-sheet.active [data-testid="assign-field"] input, .bottom-sheet.active [data-testid="assign-available-after"]'),
    },
  },
  // Der Kopf bleibt eine Zeile (budgeting-q8m4z, bis infrastructure-s4w7k der Zustand `budget-kopf-minus-gross`).
  // budgeting-xq9zb: ein positives fünfstelliges Zu verteilen, der grüne Block mit „Verteilen“; am Handy als eigene Zeile
  // unter dem Kopf, ab 1024 px mit dem Kopf in einer Zeile. budgeting-v7r2k: darunter die zwei Zeilen zur Überziehung
  // (Vormonat, offene Überziehung). budgeting-hv4t8: statt der
  // Zeilen der Knopf zur Überziehung neben dem Block (unter 1440 px in einer zweiten Zeile, am Handy unter dem Block)
  // mit offener Erklärung: am PC das Popover, am Handy das Sheet, beide Abschnitte (offen und Abzug aus dem Vormonat) mit
  // ohne Kategorie, ausgeblendeter, gelöschter und Kategorie der Liste.
  {
    name: "budget-kopf-bb-rechnet",
    route: "/budget",
    widths: [390, HANDY_WIDTH, 768, 900, 1024, PC_WIDTH],
    // ynab-sync-km6rx: seit statt des Menüs ⋮ „Kategorien“ mit Text im Kopf steht (budgeting-px4n7), ragen bei 1440 px mit
    // fünfstelligem Zu verteilen und beiden fünfstelligen Überziehungen die Werkzeuge 12 px über die Zeile hinaus (seitlich
    // gescrollt wird nicht mehr, die Werkzeuge stehen in der letzten Spalte). Kann-Sammlung budgeting.
    exceptions: [{ width: PC_WIDTH, inv: 13, selector: '[data-testid="budget-month-switcher"] div "HistorieKategorienMonatserster"' }],
    mock: mockBudgetByBb,
    open: async (page) => {
      await openBudget(page);
      await page.locator('[data-testid="budget-distribute"]:visible').waitFor();
      await page.locator('[data-testid="budget-overspent"]:visible').click();
      await page.locator('[data-testid="budget-explanation"]:visible').waitFor();
      await page.locator('[data-testid="explanation-go-to-month"]:visible').waitFor();
    },
    oneRow: budgetHeadRow,
  },
  // budgeting-gffps, budgeting-nfrds: der Kategorie-Picker als Sheet am Handy (16 px Suche) und als Popover
  // im Panel (ganz sichtbar, vom Panel nicht abgeschnitten, Fuß nicht verdeckt).
  {
    name: "budget-picker",
    route: "/budget",
    widths: [HANDY_WIDTH, PC_WIDTH],
    height: 800,
    mock: mockBudget,
    open: async (page, { mobile }) => {
      await openInspector(page, mobile, "Essen");
      await moneyMode(page, "Abgeben").click();
      await page.locator('[data-testid="transfer-amount"] input:visible').waitFor();
      // Fest am Seitenanfang: der Klick auf die Zeile scrollte die Seite sonst je Lauf verschieden weit.
      await page.evaluate(() => window.scrollTo({ top: 0, behavior: "instant" }));
      await page.locator('[data-testid="transfer-to"]:visible').click();
      await page.locator('[role="option"]:visible').first().waitFor();
      // ledger-ea70s: am Handy ersetzt die Auswahl den Inhalt des Inspektor-Sheets (§7.15), kein zweites Sheet.
      if (mobile && (await page.locator(".bottom-sheet.active").count()) !== 1)
        throw new Error("Die Auswahl beim Verschieben liegt als zweites Sheet über dem Inspektor");
    },
    // Am PC hat das Popover einen Fuß, am Handy wählt ein Tipp im Sheet ohne Knopf.
    primary: (page, { mobile }) => (mobile ? null : page.locator('[data-testid="category-picker-footer-hint"]:visible')),
  },
  // budgeting-m1bce: Buchungen im Sheet, ein großer Betrag überlappt bei schmaler Breite nicht. budgeting-me13q: am PC
  // steht der Rückweg „‹ <Monat>“ mit ✕ über dem Kopf des Details.
  {
    name: "budget-buchungen",
    route: "/budget",
    // design-system-gcpws, Abweichung (a) vom Prototyp (G11): das Panel nimmt 30 % des Fensters; neben ihm steht die
    // Budget-Tabelle (rund 640 px Liste, Schwelle `@min-[40rem]`) erst ab rund 1340 px, darunter die Zeilen wie am
    // Handy. Bei PC_WIDTH steht die Tabelle neben dem Panel. Die Regression budgeting-wnkgj (bei 1280 px ragte die
    // Tabelle 40 px unter das Panel) entfällt mit den Breiten unter 1340 px, der Sweep besucht sie nicht mehr.
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: mockBudget,
    open: async (page, { mobile }) => {
      await openInspector(page, mobile, "Essen", "Buchungen");
      await page.locator('[data-testid="detail-entry"]:visible').first().waitFor();
      if (!mobile) {
        // budgeting-me13q: über dem Kopf des Details steht der Rückweg „‹ November 2026“ mit ✕.
        await page.locator('[data-testid="budget-inspector"] [data-testid="detail-back"]').getByText("November 2026").waitFor();
        const table = await page.locator('[data-testid="budget-page"] table').filter({ visible: true }).count();
        if (table === 0) throw new Error(`Budget-Tabelle bei ${width} px nicht sichtbar`);
      }
    },
    // factsheets-zpdet: die Zeile zum Steckbrief zwischen Kopf und Tabs kommt erst mit dem Lesemodell der Steckbriefe.
    // Bis dahin hält ein Platzhalter ihren Platz, Tabs und Inhalt springen beim Eintreffen nicht (Invariante 9).
    deferred: {
      api: "**/api/FactsheetApi/getFactsheetOverview",
      body: {
        Ok: {
          Factsheets: [
            factsheetOn(40, guid(1), { category: "Essen", group: "Alltag", kind: "Insurance", provider: "Lindwurm Versicherung mit einem sehr langen Namen",
              deadline: cancelByIn(16, 3) }),
          ],
          CategoriesWithoutFactsheet: [],
          NoFactsheetNeeded: [],
        },
      },
      loaded: (page) => page.locator('[data-testid="inspector-factsheet"]').filter({ visible: true }),
    },
  },
  // budgeting-x4k7p, budgeting-v6m3z: Tab Historie mit langem Fehlgrund und Ausgaben-Balken. Am Handy ist der erste
  // Balken gewählt: seine Wertzeile bleibt im Sheet (budgeting-v6m3z, bis infrastructure-s4w7k der Zustand
  // `budget-historie-erster-balken`); am PC der letzte.
  {
    name: "budget-historie-tab",
    route: "/budget",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: mockBudget,
    open: async (page, { mobile }) => {
      await openInspector(page, mobile, LONG_CATEGORY, "Historie");
      const bars = page.locator('[data-testid="month-bar"]:visible');
      await bars.first().waitFor();
      await (mobile ? bars.first() : bars.last()).click();
    },
  },
  // budgeting-k8wq3: Tab Target einer Kategorie mit Target, Target speichern ohne Scrollen im 500-px-Sheet. Mit dem
  // Feld „Ansparen“ (budgeting-m4r3z).
  {
    name: "budget-target",
    route: "/budget",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: mockBudget,
    open: async (page, { mobile }) => {
      await openInspector(page, mobile, "Essen", "Target");
      await page.locator('[data-testid="target-amount"] input:visible').waitFor();
      // budgeting-m4r3z: Essen hat ein NEED-Target, das Feld „Ansparen“ steht unter dem Rhythmus.
      await page.locator('[data-testid="target-set-aside-choice"]:visible').waitFor();
    },
    primary: (page) => page.locator('[data-testid="target-save"] button:visible'),
    keyboard: {
      focus: (page) => page.locator('.bottom-sheet.active [data-testid="target-amount"] input'),
      reach: (page) => page.locator('.bottom-sheet.active [data-testid="target-amount"] input'),
    },
  },
  // budgeting-xp46a, budgeting-g2ty9: Target anlegen ohne Scrollen, Platzhalter des Datums ganz im Feld.
  {
    name: "budget-target-anlegen",
    route: "/budget",
    widths: [HANDY_WIDTH, PC_WIDTH],
    // Invariante 10 (ledger-dn4vy): „Verfügbar“ 0,00 € in `text-muted` hat auf seiner Fläche 4,44:1. Kann-Sammlung
    // budgeting. Auf den Text des Treffers verengt, ein anderer Betrag in der Spalte fällt weiter auf.
    exceptions: [
      { width: PC_WIDTH, inv: 10, selector: '[data-testid="budget-available"] span "0,00 €"' },
    ],
    mock: mockBudget,
    open: async (page, { mobile }) => {
      await openInspector(page, mobile, "Urlaub", "Target");
      await page.locator('[data-testid="target-amount"] input:visible').waitFor();
    },
    primary: (page) => page.locator('[data-testid="target-save"] button:visible'),
    keyboard: {
      focus: (page) => page.locator('.bottom-sheet.active [data-testid="target-amount"] input'),
      reach: (page) => page.locator('.bottom-sheet.active [data-testid="target-amount"] input'),
    },
  },
  // budgeting-h2zfn, budgeting-kjsht: Targets anwenden, Summe und Anwenden ohne Scrollen bei langer Liste.
  // budgeting-wnkgj: die Vorschau kommt verzögert, Titel und Knöpfe des Dialogs bleiben stehen (Invariante 9). Die Zahl der
  // Zeilen kennt der Platzhalter aus dem Monat, die Antwort trägt deshalb dieselben acht Kategorien.
  {
    name: "budget-targets-anwenden",
    route: "/budget",
    // budgeting-wht0m: bei COVERED_WIDTHS „Zu verteilen danach“ gelb mit dem Satz darunter.
    widths: [HANDY_WIDTH, PC_WIDTH, ...COVERED_WIDTHS],
    mock: async (page) => {
      await mockBudget(page);
      await mockCoveredMonth(page, 500000);
    },
    open: async (page, { deferred }) => {
      await openBudget(page);
      await page.locator('[data-testid="month-start-apply"]:visible').click();
      await page.locator(deferred ? '[data-testid="targets-placeholder"]' : '[data-testid="targets-total"]:visible').waitFor();
      if (!deferred && isCovered(page)) await page.locator('[data-testid="targets-expected"]:visible').waitFor();
    },
    deferred: {
      api: "**/api/BudgetApi/previewTargets",
      body: { Ok: { ...targetsPreview, Lines: [previewLine(1, "Essen"), previewLine(2, LONG_CATEGORY), ...Array.from({ length: 6 }, (_, i) => previewLine(34 + i, `Kategorie ${i + 25}`))] } },
      loaded: (page) => page.locator('[data-testid="targets-total"]:visible'),
      holds: (page) => page.locator('[data-testid="targets-dialog"]'),
    },
    primary: (page) => page.getByRole("button", { name: "Anwenden", exact: true }).locator("visible=true"),
    reach: (page) => page.locator('[data-testid="targets-total"]:visible, [data-testid="targets-after"]:visible, [data-testid="targets-expected"]:visible'),
  },
  // budgeting-c6vn4, budgeting-a3k7m: die allgemeine Historie, Kopf einer Verschiebung bricht um statt abzuschneiden.
  {
    name: "budget-historie",
    route: "/budget/history",
    widths: [HANDY_WIDTH, PC_WIDTH],
    // Invariante 10 (ledger-dn4vy): der rote Satz „1 von 2 fehlgeschlagen“ hat 4,46:1 auf seiner Fläche. Kann-Sammlung
    // budgeting.
    exceptions: [
      { width: PC_WIDTH, inv: 10, selector: '[data-testid="general-history-partly-failed"] span' },
    ],
    mock: mockBudget,
    open: async (page) => {
      await page.locator('[data-testid="general-history-rows"] [data-testid="history-row"]').first().waitFor();
      await page.locator('[data-testid="general-history-rows"] [data-testid="history-toggle"]:visible').first().click();
    },
  },
  // budgeting-yarty: die offene Auswahl „Historie zeigen“ hinter dem Feld „Zeigen“, am Handy im Sheet, am PC als Dialog.
  {
    name: "budget-historie-zeigen",
    route: "/budget/history",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: mockBudget,
    open: async (page) => {
      await page.locator('[data-testid="general-history-rows"] [data-testid="history-row"]').first().waitFor();
      await page.locator('[data-testid="general-history-filter-field"]').click();
      await page.locator('[data-testid="general-history-filter-options"]:visible button').first().waitFor();
    },
  },
  // budgeting-jjy6p: die Seite Reports mit dem Report „Einnahmen und Ausgaben“ (Zahlen der Skizze, eine Kategorie mit
  // langem Namen). Am PC mit offenem Zeitraum-Menü (Popover über der Tabelle mit festem Kopf und fester erster Spalte),
  // am Handy die Tabelle mit fester Kategoriespalte, aufgeklappter Gruppe und Wischen; das Sheet dort ist das gemeinsame
  // `BottomSheet`, das andere Zustände messen. Neu ohne Wegfall: die Seite zeigte kein Zustand. Beide Breiten messen den
  // Kopf mit dem Schalter „Alle Gruppen aufklappen“ (budgeting-ys1w7, am Handy neben dem Kategorien-Knopf).
  // Bug aus Iteration 3: Der Tipp auf „Freizeit“ rollte den Wischbereich um 8 px, und die feste Ecke lag dann über dem
  // festen Kopf (Invariante 6). Seitdem steht der Kopf nur am PC fest (`Report.headerCell`).
  {
    name: "reports",
    route: "/reports",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: async (page) => {
      await mockApp(page);
      await mockReport(page, { long: true });
    },
    open: async (page, { mobile }) => {
      await page.locator('[data-testid="report-table"]').waitFor();
      if (mobile) {
        await page.locator('[data-testid="report-row"][data-row-kind="group"]', { hasText: "Freizeit" }).getByRole("button").click();
        await page.locator('[data-testid="report-row"]', { hasText: "Urlaub" }).waitFor();
      } else {
        // Die Gruppen beginnen zu (budgeting-ys1w7): der Schalter im Kopf klappt alle auf, damit der Sweep die ganze
        // Tabelle unter dem Popover misst.
        await page.locator('[data-testid="report-groups-toggle"]').click();
        await page.locator('[data-testid="report-row"]', { hasText: "Urlaub" }).waitFor();
        await page.locator('[data-testid="report-period"]').click();
        await page.locator('[data-testid="report-period-menu"]').waitFor();
      }
    },
  },
  // budgeting-rp097: die Buchungen zu einem Betrag. Am PC das Panel neben der Tabelle (Klick auf „Essen auswärts“ im
  // letzten vollen Monat, die Zelle mit Rahmen), am Handy das Sheet der Zeile mit Kacheln, Balken je Monat und den
  // ersten Buchungen (eine mit langem Payee). Neu ohne Wegfall: `reports` misst Popover und Tabelle, keine dieser Ebenen.
  // Review zu budgeting-rp097: die gewählte Zelle lag nach dem Öffnen des Panels rechts außerhalb der schmaleren Karte
  // (bei 1440 px halb). `reach` verlangt sie mit Panel (ab 1280 px) ohne Scrollen im Bild und in der Karte (Invariante 7).
  // Unter 1280 px öffnet ein Klick auf einen Betrag das Sheet (Entscheidung Roman): bei 1024 px misst der Zustand das
  // Sheet über der breiten Tabelle; eine gewählte Zelle gibt es dort nicht, das Sheet liegt über ihr.
  {
    name: "reports-buchungen",
    route: "/reports",
    widths: [HANDY_WIDTH, 1024, 1280, PC_WIDTH],
    reach: (page, { width }) => (width >= 1280 ? page.locator('[data-testid="report-cell"][aria-current="true"]') : null),
    mock: async (page) => {
      await mockApp(page);
      await mockReport(page, { long: true });
    },
    open: async (page, { mobile, width }) => {
      const table = page.locator('[data-testid="report-table"]');
      await table.waitFor();
      if (mobile) {
        await table.locator('[data-testid="report-row"][data-row-kind="group"]', { hasText: "Alltag" }).getByRole("button").click();
        await table.locator('[data-testid="report-row"]', { hasText: "Lebensmittel" }).locator('[data-testid="report-row-open"]').click();
        await page.locator('[data-testid="report-drill-sheet"] [data-testid="report-drill-entry"]').first().waitFor();
      } else {
        // Die Gruppen beginnen zu (budgeting-ys1w7): „Alltag“ aufklappen, damit „Essen auswärts“ steht.
        await table.locator('[data-testid="report-row"][data-row-kind="group"]', { hasText: "Alltag" }).getByRole("button").click();
        await table.locator('[data-testid="report-row"]', { hasText: "Essen auswärts" }).waitFor();
        // Ein Mausklick auf die Mitte der Zelle wie von Hand: Playwrights `click()` rollte die Karte vor dem Klick bis
        // ans Ende (ein Mausklick an derselben Stelle rollt nichts). Dann gleiten die festen Zeilenköpfe unter die feste
        // Ecke (gewollt, Ecke z-20 darüber), was Invariante 6 als Überlappung zählt.
        // Bei 1024 px steht November nur halb in der Karte, Oktober ganz.
        const box = await table.locator('[data-testid="report-row"]', { hasText: "Essen auswärts" }).locator('[data-testid="report-cell"]').nth(width < 1280 ? 3 : 4).boundingBox();
        await page.mouse.click(box.x + box.width / 2, box.y + box.height / 2);
        const shell = width < 1280 ? "report-drill-sheet" : "report-drill-panel";
        await page.locator(`[data-testid="${shell}"] [data-testid="report-drill-entry"]`).first().waitFor();
      }
    },
  },
  // ledger-xk67j: der Report „Vermögen“, zweiter Tab der Seite Reports. Am Handy ein früherer Monat gewählt („Heute
  // zeigen“ neben dem Namen), am PC heute. Neu ohne Wegfall: Karte mit Balken und Kontenliste zeigt kein Zustand.
  // budgeting-s0shb: erweitert statt eines neuen Zustands (`MAX_LAYOUT_STATES`): bei 390, 1024 und 1280 px wechselt er auf den
  // dritten Tab „Ausgabenentwicklung“. 390 px zeigt die ganze Liste, 1024 px das Sheet mit den Einzelheiten einer Kategorie
  // mit langem Namen, 1280 px dieselben im Panel neben der Liste.
  {
    name: "reports-vermoegen",
    route: "/reports/vermoegen",
    widths: [390, HANDY_WIDTH, 1024, 1280, PC_WIDTH],
    // Zwölf Balken teilen sich am Handy die Breite (25 px je Knopf bei 218 px Höhe), „Heute zeigen“ steht 16 px hoch in
    // seiner Zeile und ragt nur mit `::before` darüber hinaus. Beides wie die freigegebene Skizze, Kann-Sammlung ledger.
    exceptions: [
      { width: HANDY_WIDTH, inv: 2, selector: 'button[data-testid="wealth-month"]' },
      { width: HANDY_WIDTH, inv: 2, selector: 'button[data-testid="wealth-today"]' },
    ],
    mock: async (page) => {
      await mockApp(page);
      await mockDepot(page);
      await mockWealth(page);
      await mockTrend(page, { long: true });
    },
    open: async (page, { mobile, width }) => {
      await page.getByTestId("wealth-card").waitFor();
      if ([390, 1024, 1280].includes(width)) {
        await page.getByRole("tab", { name: "Ausgabenentwicklung" }).click();
        await page.getByTestId("change-total").waitFor();
        if (mobile) {
          await page.getByTestId("change-more-more").click();
          await page.getByTestId("change-more-more").waitFor({ state: "detached" });
          return;
        }
        await page.getByTestId("change-row").filter({ hasText: LONG_TREND_CATEGORY }).click();
        await page.locator('.bottom-sheet.active [data-testid="change-single"], [data-testid="change-panel"] [data-testid="change-single"]').waitFor();
      } else if (mobile) {
        await page.getByTestId("wealth-month").nth(4).click();
        await page.getByTestId("wealth-today").waitFor();
      }
    },
  },
  // factsheets-rxszj: die Seite Steckbriefe, neu ohne Wegfall (kein bestehender Zustand zeigt die Seite, ihr Panel oder
  // ihre Sheets). Übersicht: am PC Karten in zwei Spalten mit Sammeltopf, Chips und Umschalter in einer Zeile, rechts das
  // Panel mit „Nächste Termine“ und dem Korb (erste Gruppe „Versicherungen“ mit langem Namen offen, „Ausgeblendet“ auf),
  // unten „Beendet“ auf; am Handy der Korb als Sheet mit derselben Gliederung.
  {
    name: "steckbriefe",
    route: "/steckbriefe",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: async (page) => {
      await mockApp(page);
      await mockFactsheets(page);
    },
    open: async (page, { mobile }) => {
      await page.locator('[data-testid="factsheet-card"]').first().waitFor();
      if (mobile) {
        await page.locator('[data-testid="factsheet-inbox-entry"]').click();
      } else {
        await page.locator('[data-testid="factsheet-ended-toggle"]').click();
      }
      const inbox = page.locator('[data-testid="factsheet-inbox"]').filter({ visible: true });
      // Die erste Gruppe („Versicherungen“) steht beim Betreten offen wie in der Skizze.
      await inbox.locator('[data-testid="factsheet-inbox-row"]').first().waitFor();
      await inbox.locator('[data-testid="factsheet-not-needed-toggle"]').click();
      await inbox.locator('[data-testid="factsheet-unmark"]').first().waitFor();
    },
  },
  // factsheets-rxszj: ein Steckbrief gewählt, am PC im Panel (Termin bald in Gelb, Links), am Handy als Sheet mit
  // Portal, Kündigen und Unterlagen als drei Knöpfen (factsheets-kc3gf: bei 390 px ohne Unterlagen-Link, also mit dem
  // längsten Text „Unterlagen: –“, bei 412 px und am PC mit Link). factsheets-zpdet (Review-Fund): gewählt über die Zeile im Kategorie-Detail des
  // Budgets, so steht „‹ Budget“ über dem Kopf. Die Zeile schob die Seite nach unten, am PC rutschte der Fuß des Panels
  // („Bearbeiten“) unter den Bildrand (Invariante 7).
  {
    name: "steckbriefe-gewaehlt",
    route: "/budget",
    widths: [390, HANDY_WIDTH, PC_WIDTH],
    mock: async (page) => {
      await mockBudget(page);
      await mockFactsheets(page, { firstOn: guid(1), documents: page.viewportSize().width !== 390 });
    },
    open: async (page, { mobile }) => {
      const scope = await openInspector(page, mobile, "Essen");
      await scope.locator('[data-testid="inspector-factsheet"]').click();
      await page.locator('[data-testid="jump-back"]').waitFor();
      await page.locator('[data-testid="factsheet-detail"]').filter({ visible: true }).waitFor();
    },
    primary: (page, { mobile }) =>
      mobile ? null : page.locator('[data-testid="factsheet-panel"] button').filter({ hasText: "Bearbeiten" }),
    // Das ganze Panel samt Fuß im Bild, nicht nur der Knopf an der Kante.
    reach: (page, { mobile }) => (mobile ? null : page.locator('[data-testid="factsheet-panel"]')),
  },
  // factsheets-rxszj: das Formular „Steckbrief bearbeiten“ mit Fehlern am Feld (Anbieter leer, Link ohne http), am PC im
  // Panel mit Fuß, am Handy als Sheet mit „Speichern“ im Kopf (Felder 48 px, Schrift 16 px).
  // factsheets-n5b2z: Der Server lehnt ab, mit Sätzen an Anbieter und Portal-Link und einem Satz ohne Feld. Die Meldungen
  // ohne Feld (`factsheet-general-errors`) stehen außerhalb des rollenden Inhalts; nach dem Rollen ans Ende liegen sie im
  // Bild (`reach`, Invariante 7). Standen sie im rollenden Inhalt, waren sie dort am Ende nicht mehr zu sehen.
  {
    name: "steckbriefe-bearbeiten",
    route: "/steckbriefe",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: async (page) => {
      await mockApp(page);
      await mockFactsheets(page);
      // Nach `mockFactsheets` gesetzt, geht diese Antwort vor (Playwright prüft die Routen von der letzten aus).
      await page.route("**/api/FactsheetApi/saveFactsheet", (r) =>
        r.fulfill({
          contentType: "application/json",
          body: JSON.stringify({
            Error: [
              "Bei Versicherung, Abo und sonstigem Vertrag ist der Anbieter Pflicht.",
              "Der Portal-Link muss eine vollständige Adresse mit http:// oder https:// sein.",
              "Der Steckbrief ließ sich gerade nicht speichern.",
            ],
          }),
        })
      );
    },
    open: async (page, { mobile }) => {
      await page.locator('[data-testid="factsheet-card"]', { hasText: "Lindwurm" }).click();
      await page.getByRole("button", { name: "Bearbeiten", exact: true }).locator("visible=true").click();
      const form = page.locator('[data-testid="factsheet-form"]').filter({ visible: true });
      if (mobile) await page.locator('[data-testid="factsheet-sheet-save"]').click();
      else await page.getByRole("button", { name: "Speichern", exact: true }).locator("visible=true").click();
      await form.locator('[aria-invalid="true"]').first().waitFor();
      await page.locator('[data-testid="factsheet-general-errors"]').filter({ visible: true }).waitFor();
      // Erst nach dem Ansteuern des Felds (`Viewport.focusAndReveal` rollt im nächsten Frame) ans Ende rollen.
      await page.evaluate(() => new Promise((done) => requestAnimationFrame(() => requestAnimationFrame(done))));
      await form.evaluate((el) => {
        for (let p = el.parentElement; p; p = p.parentElement) {
          const overflow = getComputedStyle(p).overflowY;
          if ((overflow === "auto" || overflow === "scroll") && p.scrollHeight > p.clientHeight) {
            p.scrollTop = p.scrollHeight;
            return;
          }
        }
        throw new Error("Das Formular rollt nicht: der Zustand prüfte die Lage der Meldungen nicht.");
      });
    },
    primary: (page) =>
      page.locator('[data-testid="factsheet-sheet-save"]:visible, [data-testid="factsheet-panel"] button:has-text("Speichern")').first(),
    reach: (page) => page.locator('[data-testid="factsheet-general-errors"]:visible'),
  },
  // budgeting-q4v8n, budgeting-c4ve4: die Seite Targets prüfen mit langen Namen, Knöpfen je Zeile und Mini-Balken.
  {
    name: "targets-pruefen",
    route: "/budget/target-check",
    widths: [HANDY_WIDTH, 1024, PC_WIDTH],
    mock: mockTargetCheck,
    open: async (page) => {
      const rows = page.locator('[data-testid="target-check-row"]');
      await rows.first().waitFor();
      // budgeting-wnkgj: Bei 1024 px (Liste 744 px) blieb in vier Spalten vom Namen ein Buchstabe, oder Ø lief unter den Knopf.
      const tight = await rows.evaluateAll((all) =>
        all.flatMap((row) => {
          const name = row.querySelector('[data-testid="target-check-name"]').parentElement.getBoundingClientRect();
          const average = [...row.querySelectorAll('[data-testid="target-check-average"] span')].map((e) => e.getBoundingClientRect());
          const button = row.querySelector("button").getBoundingClientRect();
          const covered = average.some((a) => a.width && a.right > button.left && a.bottom > button.top && a.top < button.bottom);
          return name.width < 96 || covered ? [`Name ${Math.round(name.width)} px, Ø unter dem Knopf: ${covered}`] : [];
        })
      );
      if (tight.length) throw new Error(`Zeile in Targets prüfen zu eng: ${tight.join("; ")}`);
    },
  },
  // budgeting-c4ve4: Anpassen öffnet am PC das Panel rechts, am Handy ein Sheet.
  {
    name: "targets-pruefen-anpassen",
    route: "/budget/target-check",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: mockTargetCheck,
    open: async (page) => {
      const row = page.locator('[data-testid="target-check-row"]').filter({ hasText: "Essen" });
      await row.getByRole("button", { name: "Anpassen …" }).click();
      await page.locator('[data-testid="target-check-form"]:visible').first().waitFor();
      // budgeting-m4r3z: mit dem Feld „Ansparen“ (Essen ist NEED monatlich) steht „Target speichern“ am Handy im festen
      // Fuß neben „Abbrechen“ und bleibt ohne Scrollen erreichbar.
      await page.locator('[data-testid="target-set-aside-choice"]:visible').first().waitFor();
    },
    primary: (page) => page.locator('[data-testid="target-save"] button:visible'),
  },
  // budgeting-pscgb: die Seite Kategorien (Budget, Menü "Kategorien verwalten").
  {
    name: "kategorien",
    route: "/budget/categories",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: mockCategoryAdmin,
    open: async (page) => page.locator('[data-testid="categories-row"]').first().waitFor(),
  },
  // budgeting-pscgb: Tipp auf eine Kategorie öffnet das Formular, am PC als Panel rechts, am Handy im Sheet.
  // budgeting-wnkgj: der Server lehnt den Namen ab, das Feld trägt `aria-invalid` und den roten Rand (Invariante 14).
  {
    name: "kategorien-bearbeiten",
    route: "/budget/categories",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: async (page) => {
      await mockCategoryAdmin(page);
      await page.route("**/api/CategoryApi/saveCategory", (r) => json(r, { Error: "In der Gruppe Alltag gibt es schon eine Kategorie Fitnessstudio." }));
    },
    open: async (page) => {
      await page.locator('[data-testid="categories-row"]').filter({ hasText: "Essen" }).click();
      const form = page.locator('[data-testid="categories-form"]:visible').first();
      await form.getByLabel("Name", { exact: true }).fill("Fitnessstudio");
      await page.getByRole("button", { name: "Speichern", exact: true }).locator("visible=true").click();
      await form.locator('input[aria-label="Name"][aria-invalid="true"]').waitFor();
    },
  },
  // design-system-gcpws (G13): die Auswahl der Gruppe, am PC als Dialog über dem Panel, am Handy im Sheet.
  {
    name: "kategorien-gruppe-auswahl",
    route: "/budget/categories",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: mockCategoryAdmin,
    open: async (page) => {
      await page.locator('[data-testid="categories-row"]').filter({ hasText: "Essen" }).click();
      await page.locator('[data-testid="categories-group-field"]:visible').first().click();
      await page.locator('[data-testid="categories-group-choice"]:visible button').first().waitFor();
    },
  },
  // ledger-qh9qx, ledger-qns4j (AC5), Regression ledger-filter-bar: Spaltenköpfe, Statuszelle mit zwei
  // Kennzeichen, die Filterleiste haftet ohne den Tabellenkopf zu verdecken. Unter 1024 px die Handy-Form ohne
  // Konten-Spalte (ledger-d9z3n). ledger-j7ke3: das gewählte Konto weicht von der Bank ab, der Block mit großen
  // Beträgen steht unter dem Kopf (PC) bzw. unter dem Feld „Konto“ (Handy), in der Seitenleiste „weicht ab“.
  // Review-Lauf über ledger-gssdy: bei 320 px in „Alle Konten“ schnitt Zeile 2 am Handy „zu prüfen“ ab, wenn die Zeile ein
  // Zustandswort oder die Marke einer Rückfrage trug (das Konto schrumpfte dort nicht). Styleguide §2 verlangt bei 320 px alles im
  // Bild; bei dieser Breite öffnet der Zustand deshalb die Gesamtsicht, die Zeilen mit Kennzeichen stehen in `ledgerEntries`.
  // ledger-rd7gb: ab 1024 px steht ohne Auswahl die Übersicht im Panel (Stand, Kacheln mit großen Summen, „Braucht dich“
  // mit „Zu prüfen“ offen und „Ohne Kategorie“ erledigt, „Abruf“ mit zwei Banken, Knopf zu den Gelöschten), am Handy
  // „Abgerufen …“ im Kopf. Dazu 1288 px: in Romans Screenshots bei rund 1288 px Fensterbreite wirkten „+ Buchung“ und
  // „geprüft“ abgeschnitten; bei dieser Breite öffnet der Zustand die Gesamtsicht, damit die Übersicht auch die Zeilen
  // „<Konto> weicht ab“ trägt, die nur dort stehen.
  // ledger-dxxj7: bei 1440 px steht die kurze Tastenleiste samt „Alle Kürzel“ in einer Zeile (`oneRow`); bei 1288 px darf
  // sie umbrechen, „Alle Kürzel“ bleibt am Ende im Bild.
  // categorization-eap1c: bei 1024 px ist der Kopf am engsten („Regeln“, „Abrufen“, „n durchgehen“ und „+ Buchung“ neben
  // der Kontozeile); der Zustand wählt dort das Konto mit dem langen Namen.
  {
    name: "kassenbuch",
    route: "/ledger",
    widths: [NARROW_WIDTH, HANDY_WIDTH, 1024, 1288, PC_WIDTH],
    mock: mockLedger,
    oneRow: (page, { width }) => (width === PC_WIDTH ? page.locator('[data-testid="ledger-keys-short"]:visible > *') : null),
    open: async (page) => {
      const width = page.viewportSize().width;
      if (width === NARROW_WIDTH || width === 1288) await openAllAccounts(page);
      else await openLedger(page);
      if (width === 1024) {
        const loaded = page.waitForResponse("**/api/LedgerApi/getLedgerEntriesPage");
        await page.locator("aside").getByText(/^Gemeinschaftskonto/).filter({ visible: true }).first().click();
        await loaded;
        await page.getByTestId("ledger-header-line").filter({ hasText: "Gemeinschaftskonto" }).waitFor();
        await page.getByTestId("ledger-rules-button").filter({ visible: true }).waitFor();
      }
      if (width >= 1024) await page.getByTestId("overview-fetch").filter({ visible: true }).waitFor();
      else await page.getByTestId("ledger-header-handy").filter({ visible: true }).waitFor();
      // Bei 1288 px misst der Sweep erst, wenn auch der Knopf zu den Gelöschten und eine Zeile „<Konto> weicht ab“ stehen:
      // beide laden mit eigenen Antworten (Liste, Bankvergleich) und fehlten sonst je nach Reihenfolge in der Messung.
      if (width === 1288) {
        await page.getByTestId("overview-deleted-toggle").filter({ visible: true }).waitFor();
        await page
          .getByTestId("overview-needs-you")
          .filter({ visible: true })
          .getByRole("button", { name: /weicht ab/ })
          .first()
          .waitFor();
      }
    },
  },
  // Die Navbar ist `h-16` (4rem): bei 20 px Grundschrift wächst sie, Filterleiste, Tabellenkopf und Konten-Spalte haften
  // trotzdem darunter (`--nav-height` in styles.css). Seit infrastructure-s4w7k trägt der Zustand drei frühere mit:
  // ledger-qh9qx (Fix 1cf8406, bis dahin `kassenbuch-alle-konten`): in der Gesamtsicht mit Konto-Spalte blendet die
  // Tabelle in schmalen Fenstern stufenweise Spalten aus (Memo, dann Konto), statt Payee, Kategorie und Memo
  // zusammenzudrücken; die große Schrift macht das Fenster schmal. ledger-qns4j (AC1, AC2, bis dahin
  // `kassenbuch-viele-konten`): bei vielen Konten haftet die Konten-Spalte und scrollt in sich, späte Konten werden nicht
  // abgeschnitten. Bis dahin `kassenbuch-viele-konten-auswahl`: mit Auswahl steht die Auswahl-Leiste statt des
  // Tastatur-Hinweises, sie bricht um und wächst mit der Schrift; das Ende der Konten-Spalte bleibt über ihr sichtbar
  // (Invariante 5, am Ende gescrollt).
  {
    name: "kassenbuch-grosse-schrift",
    route: "/ledger",
    widths: [PC_WIDTH],
    mock: (page) => mockLedger(page, { accounts: 30 }),
    open: async (page) => {
      await page.addStyleTag({ content: "html { font-size: 20px; }" });
      await openAllAccounts(page);
      await page.getByRole("checkbox", { name: /^Bauhaus.* auswählen$/ }).locator("visible=true").first().click();
      await page.locator(".selection-bar").filter({ visible: true }).waitFor();
    },
  },
  // design-system-btwhg: Datumsfeld und Kategorie-Suche am Handy mit 16 px; seit ledger-d9z3n aus dem Filter-Sheet, seit
  // ledger-npqcb an Stelle der Filter im selben Sheet. Beim Tippen in der Suche bleibt der Fokus im Feld (die Tastatur
  // bleibt offen); mit offener Tastatur steht der erste Treffer im Bild. „Übernehmen“ lag dann bei 320 und
  // 390 px unter der Tastatur (wie vorher im zweiten Sheet), Kann-Sammlung ledger; diese Breiten misst der Sweep nicht mehr.
  {
    name: "kassenbuch-filter-kategorie",
    route: "/ledger",
    widths: [HANDY_WIDTH],
    mock: mockLedger,
    open: async (page) => {
      await openLedger(page);
      await openHandyFilterRow(page, "filter-category", "Lebensmittel");
      const search = page.locator('.bottom-sheet.active input[placeholder="Kategorie suchen…"]');
      await search.focus();
      await search.pressSequentially("leb");
      await page.locator(".bottom-sheet.active").getByText("Lebensmittel", { exact: true }).first().waitFor();
      if (!(await search.evaluate((el) => el === document.activeElement)))
        throw new Error("Kategorie-Suche im Filter-Sheet verlor beim Tippen den Fokus");
      await search.fill("");
      await search.evaluate((el) => el.blur());
    },
    keyboard: {
      focus: (page) => page.locator('.bottom-sheet.active input[placeholder="Kategorie suchen…"]'),
      reach: (page) => page.locator('.bottom-sheet.active [role="option"]').first(),
    },
  },
  // ledger-dn4vy: Betrag Von/Bis im Filter-Sheet. Vorher ohne Namen (der Zustand fand das Feld nicht), ohne
  // Zifferntastatur und 36 px hoch; mit unlesbarem Bis steht der Grund am Feld. Bleibt seit infrastructure-s4w7k ein
  // eigener Zustand: `kassenbuch-filter-kategorie` endet in der Kategorie-Suche, die die Betragsfelder ersetzt, und
  // Invariante 14 misst die Felder nur, wenn sie am Ende stehen.
  {
    name: "kassenbuch-filter-betrag",
    route: "/ledger",
    widths: [HANDY_WIDTH],
    mock: mockLedger,
    open: async (page) => {
      await openLedger(page);
      await openHandyFilterSheet(page);
      const sheet = page.locator(".bottom-sheet.active");
      const from = sheet.getByRole("textbox", { name: "Betrag von" });
      const to = sheet.getByRole("textbox", { name: "Betrag bis" });
      // Beide unlesbar: ein gültiger Wert setzte den Filter, der Chip hinter dem Sheet gehört nicht zu diesem
      // Zustand.
      await from.fill("abc");
      await to.fill("50x");
      for (const field of [from, to]) {
        const mode = await field.getAttribute("inputmode");
        if (mode !== "decimal") throw new Error(`Betragsfeld ohne Zifferntastatur: inputmode ${mode}`);
      }
      await sheet.getByText("Betrag nicht lesbar, etwa 12,50").nth(1).waitFor();
    },
  },
  // ledger-zqst5: am Handy mit langer Liste und dem Chip „Zu prüfen“ ans Ende gescrollt. Suche, Filter-Knopf und Chip
  // haften oben mit Hintergrund, die Kontowahl ist weggescrollt, darunter bleibt die Liste bedienbar, auch mit
  // offener Tastatur in der Suche (Invariante 15, Styleguide §7.3). Vorher scrollte die Zone mit der Liste weg.
  {
    name: "kassenbuch-handy-gescrollt",
    route: "/ledger",
    widths: [HANDY_WIDTH],
    // Das „×“ des Chips ist 24 px breit (ChipBar), Kann-Sammlung ledger (ledger-k4n2s, Punkt 1).
    exceptions: [{ width: HANDY_WIDTH, inv: 2, selector: '[data-testid="ledger-active-filters"] button "Zu prüfen entfernen"' }],
    mock: mockLedger,
    open: async (page) => {
      await openLedger(page);
      await openHandyFilterSheet(page);
      await page.locator('.bottom-sheet.active [data-testid="filter-needs-review"]').click();
      await page.locator('.bottom-sheet.active [data-testid="filter-needs-review"][aria-checked="true"]').waitFor();
      await page.locator(".bottom-sheet.active").getByRole("button", { name: /zeigen$/ }).click();
      await page.waitForFunction(() => document.querySelectorAll(".bottom-sheet.active").length === 0);
      await page.getByTestId("ledger-active-filters").getByRole("button", { name: "Zu prüfen entfernen" }).waitFor();
    },
    stays: handyFilterStays('input[placeholder="Suchen…"], button:has-text("Filter"), [data-testid="ledger-active-filters"]'),
  },
  // ledger-zqst5, Review: der häufigste Fall, ohne gesetzten Filter. Suche und Filter-Knopf haften, die Zone ist ohne
  // Chip-Zeile niedriger (Invariante 15, Unterrand). Die übrigen Invarianten misst `kassenbuch` am selben Stand.
  {
    name: "kassenbuch-handy-gescrollt-ohne-filter",
    route: "/ledger",
    widths: [HANDY_WIDTH],
    checks: [15],
    mock: mockLedger,
    open: openLedger,
    stays: handyFilterStays('input[placeholder="Suchen…"], button:has-text("Filter")'),
  },
  // ledger-zqst5, Review (Kriterium „ab 1024 px unverändert“): am PC haftet die Filterleiste mit der Suche unter der
  // Navigation, darunter der Tabellenkopf und die Zeilen. Invariante 6 sah nur Elemente, die schon `sticky` sind; ohne
  // `.ledger-filter-bar` in der gemeinsamen Regel in `styles.css` scrollte die Leiste weg. Die übrigen Invarianten
  // misst `kassenbuch` bei derselben Breite.
  {
    name: "kassenbuch-pc-gescrollt",
    route: "/ledger",
    widths: [PC_WIDTH],
    checks: [15],
    mock: mockLedger,
    open: openLedger,
    stays: {
      items: (page) => page.locator('.ledger-filter-bar [data-testid="ledger-search"] input'),
      // Direkt unter der Leiste haftet der Tabellenkopf, darunter die Zeilen.
      under: (page) => page.locator("table thead, table tbody tr"),
    },
  },
  // ledger-dn4vy: die ausgegraute Zeile („passt nicht mehr zum Filter“) am PC mit leerem Panel und am Handy (bis
  // infrastructure-s4w7k am Handy der Zustand `kassenbuch-ausgegraut-handy`). Vorher `opacity-50`: alle Texte der Zeile
  // fielen unter 4,5:1 (Invariante 10).
  {
    name: "kassenbuch-ausgegraut",
    route: "/ledger",
    widths: [HANDY_WIDTH, PC_WIDTH],
    // Am Handy mit aktivem Filter: das Chip-„×“ (24 px) ist zu klein. Kann-Sammlung ledger (ledger-k4n2s, Punkt 1).
    exceptions: [{ width: HANDY_WIDTH, inv: 2, selector: '[data-testid="ledger-active-filters"] button "Kategorie: Lebensmittel entfernen"' }],
    // ledger-j7ke3: hier passt das gewählte Konto zur Bank („Bank stimmt“), in `kassenbuch` weicht es ab.
    mock: (page) => mockLedger(page, { bank: "stimmt" }),
    open: (page, { mobile }) => openFilteredOut(page, { mobile }),
  },
  // ledger-rjhwp: das Detail-Sheet mit Bestell-Link (seit infrastructure-b2d9t der einzige Browser-Beleg dafür). ledger-zfj78: das Detail nach Prototyp Version 17 mit
  // aufgeklappter Historie (§7.11), am Handy als Sheet, bei 1440 px im Panel.
  // ledger-rd7gb: dazu 1288 px mit der geprüften Buchung im Panel, ob „geprüft“ rechts im Bild bleibt (Romans Screenshots
  // bei rund 1288 px Fensterbreite).
  // ledger-dxxj7: im Panel oben die Zeile „‹ Übersicht“ mit ✕ (1288 und 1440 px); bei 1288 px ist dazu die Tastenleiste mit
  // „Alle Kürzel“ aufgeklappt (zweite Zeile, die Höhe misst `MeasuredBottomBar`).
  // ledger-qj7tk (Review): bei 390 px statt einer Buchung das Sheet „Neues Papier im Depot“ im Tab „Positionen“ des
  // Direkt-Depots, mit dem Feld „Name des Kontos“ und den zwei Knöpfen im Fuß. Bis zum Fix stand daneben unsichtbar
  // derselbe Dialog im DOM (zwei Felder mit derselben Id); kein eigener Zustand, die Lage (Sheet über dem Kassenbuch am
  // Handy) ist dieselbe wie beim Detail.
  // ledger-t0na2: bei 320 und 411 px das Sheet „Konto“ mit Hinweisen unter den Namen und der Summe am Kopf „Vermögen“,
  // aus demselben Grund kein eigener Zustand: Betrag und Hinweis bleiben im Bild, der lange Name kürzt.
  // budgeting-sctz7: bei 413 und 1439 px das Formular „Jeden Monat erwarten“ an einem Eingang, mit langem Payee und den
  // Fehlern an Name und Betrag, aus demselben Grund kein eigener Zustand (Sheet und Panel wie beim Detail).
  {
    name: "kassenbuch-detail",
    route: "/ledger",
    widths: [...ACCOUNT_SHEET_WIDTHS, DEPOT_SHEET_WIDTH, HANDY_WIDTH, EXPECTED_FORM_WIDTHS[0], 1288, EXPECTED_FORM_WIDTHS[1], PC_WIDTH],
    mock: async (page) => {
      if (EXPECTED_FORM_WIDTHS.includes(page.viewportSize().width)) {
        await mockLedger(page);
        await mockExpectedIncomes(page, { incomes: [expectedIncome(1, "Kindergeld", 500, 20, LONG_INCOME_PAYEE)] });
        const entry = buildEntryFixture(buildAccountsFixture(3).DefaultAccountId, 1, { Amount: eur(500), Payee: LONG_INCOME_PAYEE });
        await page.route("**/api/LedgerApi/getLedgerEntriesPage", (r) => json(r, entriesPage([entry])));
        return;
      }
      if (ACCOUNT_SHEET_WIDTHS.includes(page.viewportSize().width)) {
        await mockLedger(page);
        await mockAccountHints(page);
        return;
      }
      if (page.viewportSize().width === DEPOT_SHEET_WIDTH) {
        await mockDepot(page);
        await rememberAccount(page, DIREKT);
        return;
      }
      await mockLedger(page);
      await page.route("**/api/LedgerApi/getEntryHistory", (r) => json(r, DETAIL_HISTORY));
    },
    open: async (page, { mobile }) => {
      if (EXPECTED_FORM_WIDTHS.includes(page.viewportSize().width)) {
        await page.getByText(LONG_INCOME_PAYEE, { exact: true }).filter({ visible: true }).first().click();
        await page.getByText("Wird jeden Monat erwartet", { exact: true }).filter({ visible: true }).click();
        await refuseExpectedIncome(page.getByTestId("settings-expected-form").filter({ visible: true }));
        return;
      }
      if (ACCOUNT_SHEET_WIDTHS.includes(page.viewportSize().width)) {
        await openLedger(page);
        await page.getByTestId("ledger-account-field").click();
        await allHints(page.locator('.bottom-sheet.active [data-testid="ledger-account-sheet"]'));
        // Die Summe am Kopf „Vermögen“ prüft kein anderer Test (Review zu ledger-t0na2).
        await page.getByTestId("ledger-account-wealth-total").filter({ hasText: "18.150,40" }).waitFor();
        return;
      }
      if (page.viewportSize().width === DEPOT_SHEET_WIDTH) {
        await openPositions(page);
        await clickPosition(page, "Beispiel Geldmarkt Fonds");
        await page.getByTestId("depot-move-sheet").waitFor();
        await page.locator("#depot-new-account-name").waitFor();
        return;
      }
      let scope;
      if (mobile) {
        scope = await openLedgerDetail(page, "AMAZON PAYMENTS");
      } else {
        // Bei PC_WIDTH steht neben dem Panel die Tabelle (design-system-gcpws).
        await openLedger(page);
        await page.locator("table tbody tr", { hasText: "AMAZON PAYMENTS" }).locator("visible=true").first().locator("td").nth(2).click();
        scope = page.locator('[data-testid="ledger-detail-panel"]');
        await scope.waitFor();
        await scope.getByTestId("detail-back").waitFor();
        if (page.viewportSize().width === 1288) {
          await page.getByTestId("ledger-keys-toggle").filter({ visible: true }).click();
          await page.getByTestId("ledger-keys-more").filter({ visible: true }).waitFor();
        }
      }
      await scope.locator('[data-testid="detail-external-link"]').waitFor();
      await scope.getByRole("button", { name: "Historie (4)" }).click();
      await scope.locator('[data-testid="history-row"]').first().waitFor();
      // ledger-nhaa2: jedes Papier beginnt eine eigene Zeile (`innerText` trennt Blöcke) und bricht in seiner Spalte um;
      // ein seitliches Ausbrechen neben den Betrag meldet sonst keine Invariante sicher.
      const valuation = await scope.locator('[data-testid="history-text"]').first().evaluate((el) => {
        const text = document.createRange();
        text.selectNodeContents(el);
        const right = Math.max(...[...text.getClientRects()].map((r) => r.right));
        return { lines: el.innerText.split("\n"), overflow: right - el.parentElement.getBoundingClientRect().right };
      });
      if (VALUATION_PAPERS.some((paper, i) => valuation.lines[i + 1] !== paper)) throw new Error(`Papiere ohne eigene Zeile: ${JSON.stringify(valuation.lines)}`);
      if (valuation.overflow > 0.5) throw new Error(`Papierzeile ragt ${valuation.overflow} px aus ihrer Spalte`);
    },
  },
  // ledger-q42pg: beim Herstellen zeigt Speichern mit leerem Betrag den Feldfehler unter dem Feld. Das Feld verliert
  // beim Speichern den Fokus nicht, auch nicht bei "Einnahme" und "Ausgabe" (design-system-ak97z); hat es ihn verloren,
  // bekommt es ihn beim Speichern zurück, und es verweist per `aria-describedby` auf die Meldung. Am Ende steht der
  // Feldfehler nicht mehr (der Betrag ist danach gefüllt): dass die Meldung bei offener Tastatur ins Bild rollt, trägt
  // seit infrastructure-s4w7k nur noch `kassenbuch-erfassen-feldfehler` (Erfassen-Sheet), hier nicht mehr.
  // ledger-enjex (R3 Platz 2): lehnt der Server das Speichern ab, steht der Grund rot im Sheet über dem Fuß, das Sheet
  // bleibt mit dem Entwurf offen, kein Toast, nichts in der Leiste.
  // ledger-y73w7: bricht der Aufruf ab, steht der längste gelbe Satz da, im Memo-Editor davor und am Ende im Sheet
  // „Betrag“. Er bricht um und bleibt im Bild, der Entwurf bleibt.
  {
    name: "kassenbuch-betrag-feldfehler",
    route: "/ledger",
    widths: [HANDY_WIDTH],
    mock: async (page) => {
      await mockLedger(page);
      await page.route("**/api/LedgerApi/setEntryAmount", (r) => json(r, { Error: "Datenbankfehler" }));
      await page.route("**/api/LedgerApi/setEntryMemo", serverError);
    },
    open: async (page) => {
      const sheet = await openLedgerDetail(page, "Bauhaus");
      await sheet.locator('[data-testid="detail-memo-action"]').tap();
      const memo = page.locator('.bottom-sheet.active [data-testid="detail-memo-editor"]');
      await memo.locator("textarea").fill("Regal");
      await memo.getByRole("button", { name: "Speichern", exact: true }).tap();
      const problem = memo.getByTestId("detail-memo-problem");
      await problem.getByText("Ob das Memo geändert ist, ist unklar:").waitFor();
      await expectWrapped(problem, "gelber Satz im Memo");
      if ((await memo.locator("textarea").inputValue()) !== "Regal") throw new Error("der Entwurf des Memos ging verloren");
      await memo.getByRole("button", { name: "Abbrechen", exact: true }).tap();
      await memo.waitFor({ state: "detached" });
      await sheet.locator('[data-testid="detail-amount-edit"]').tap();
      const field = page.locator('.bottom-sheet.active [data-testid="amount-input"] input');
      const save = page.locator(".bottom-sheet.active").first().getByRole("button", { name: "Speichern", exact: true });
      // Bis infrastructure-s4w7k der Zustand `kassenbuch-betrag-eingabefehler`: erst Speichern mit leerem Betrag.
      await field.fill("");
      await field.evaluate((el) => {
        window.__amountBlurs = 0;
        el.addEventListener("blur", () => window.__amountBlurs++);
      });
      await save.tap();
      await page.locator('.bottom-sheet.active [data-testid="amount-input-error"]').waitFor();
      if ((await page.evaluate(() => window.__amountBlurs)) > 0) throw new Error("Betragsfeld verlor beim Speichern den Fokus");
      // design-system-ak97z: ein Tipp auf "Einnahme" oder "Ausgabe" nimmt dem Feld den Fokus nicht (`Segment.KeepsFocus`).
      if (!(await field.evaluate((el) => document.activeElement === el)))
        throw new Error("Betragsfeld hat vor dem Tipp auf Einnahme keinen Fokus");
      for (const direction of ["Einnahme", "Ausgabe"]) {
        await page.locator('.bottom-sheet.active [data-testid="amount-direction"]', { hasText: direction }).tap();
        if ((await page.evaluate(() => window.__amountBlurs)) > 0) throw new Error(`Betragsfeld verlor bei ${direction} den Fokus`);
      }
      // Hat das Feld den Fokus doch verloren (etwa ein Tipp daneben), holt Speichern ihn zurück (ledger-q42pg).
      await field.evaluate((el) => el.blur());
      await save.tap();
      await frames(page);
      const invalid = await field.evaluate((el) => ({
        focused: document.activeElement === el,
        describedBy: el.getAttribute("aria-describedby"),
        invalid: el.getAttribute("aria-invalid"),
      }));
      if (!invalid.focused) throw new Error("Betragsfeld hat nach Blur und Speichern keinen Fokus");
      if (invalid.describedBy !== "amount-input-error" || invalid.invalid !== "true")
        throw new Error(`Feldfehler nicht am Feld: ${JSON.stringify(invalid)}`);
      // Dann der Server, der das Speichern ablehnt (ledger-enjex).
      await field.fill("45");
      await save.tap();
      const line = page.locator('.bottom-sheet.active [data-testid="feedback-sheet-line"][data-tone="error"]');
      await line.getByText("Datenbankfehler").waitFor();
      if ((await field.inputValue()) !== "45") throw new Error("der Entwurf ging verloren");
      const lineBox = await line.boundingBox();
      const saveBox = await save.boundingBox();
      if (lineBox.y + lineBox.height > saveBox.y) throw new Error("der Fehler steht nicht über dem Fuß");
      await expectNoToast(page, "Betrag nicht geändert");
      const inBar = await page.locator('[data-testid="feedback-bar"] [data-testid="feedback-action"]').filter({ visible: true }).count();
      if (inBar !== 0) throw new Error("Fehler im Sheet steht zusätzlich in der Leiste");
      // Zuletzt bricht das Speichern ab (ledger-y73w7).
      await page.route("**/api/LedgerApi/setEntryAmount", serverError);
      await save.tap();
      const unclear = page.locator('.bottom-sheet.active [data-testid="feedback-sheet-line"][data-tone="warning"]');
      await unclear.getByText("Ob der Betrag geändert ist, ist unklar:").waitFor();
      await expectWrapped(unclear, "gelber Satz im Sheet „Betrag“");
      if ((await field.inputValue()) !== "45") throw new Error("der Entwurf ging verloren");
      await page.waitForFunction((el) => !el.matches(":active"), await save.elementHandle());
    },
    primary: (page) => page.locator(".bottom-sheet.active").first().getByRole("button", { name: "Speichern", exact: true }),
    reach: (page) => page.locator('.bottom-sheet.active [data-testid="feedback-sheet-line"]'),
    keyboard: {
      focus: (page) => page.locator('.bottom-sheet.active [data-testid="amount-input"] input'),
      reach: (page) =>
        page
          .locator('.bottom-sheet.active [data-testid="feedback-sheet-line"]')
          .or(page.locator(".bottom-sheet.active").first().getByRole("button", { name: "Speichern", exact: true })),
    },
  },
  // ledger-fxt09: am PC die Payee-Auswahl als Dialog über der Liste, das Detail-Panel bleibt rechts.
  {
    name: "kassenbuch-payee-auswahl-pc",
    route: "/ledger",
    widths: [PC_WIDTH],
    mock: async (page) => {
      await mockLedger(page);
      await page.route("**/api/LedgerApi/getLedgerPayeeSuggestions", (r) =>
        json(r, [{ Payee: "Bauhaus", Count: 9 }, { Payee: LONG_PAYEE, Count: 4 }, { Payee: "Baumarkt", Count: 2 }])
      );
    },
    open: async (page) => {
      const row = page.locator("table tbody tr", { hasText: "Bauhaus" }).first();
      await row.waitFor();
      await row.locator("td").nth(2).click();
      await page.locator('[data-testid="detail-payee-arrow"]').filter({ visible: true }).first().click();
      await page.locator('[data-testid="payee-picker-option"]').filter({ visible: true }).first().waitFor();
    },
  },
  // Bug ledger-vf6z5: "Buchung anlegen" mit leerem Betrag sammelte den Fehler am Formularende, das Betragsfeld bekam
  // weder Fokus noch `aria-invalid`. Jetzt steht die Meldung unter dem Feld, das Feld hat den Fokus und verweist per
  // `aria-describedby` darauf; geht die Tastatur danach auf, rollt die Meldung ins Bild (ledger-q42pg; seit
  // infrastructure-s4w7k nur noch hier, `kassenbuch-betrag-feldfehler` endet ohne Feldfehler). Seit infrastructure-s4w7k trägt der Zustand auch die Prüfungen der früheren Zustände
  // `kassenbuch-erfassen` (design-system-ak97z, Fokus bleibt bei Einnahme und Ausgabe) und
  // `kassenbuch-erfassen-memo-unter-datum` (Bug ledger-yhemh, Memo unter dem Datum) und
  // `kassenbuch-erfassen-konten-laden` (Bug ledger-vf6z5, Ladetext der Konto-Auswahl), dazu die Frage zur
  // angefangenen Buchung über dem Sheet (ledger-p2pgd).
  {
    name: "kassenbuch-erfassen-feldfehler",
    route: "/ledger",
    widths: [HANDY_WIDTH],
    mock: async (page) => {
      await mockApp(page);
      await mockCapture(page, { catchAll: false });
      // Die Sicht „Übertragsziele“ (ledger-fb961) antwortet erst, wenn `open` den Ladetext gesehen hat (je Seite ein
      // Tor: der Sweep misst die Breiten parallel).
      const answered = new Promise((resolve) => budgetAccountsGate.set(page, resolve));
      await page.route("**/api/LedgerApi/getTransferTargets", async (route) => {
        await answered;
        await route.fallback();
      });
      await page.route("**/api/LedgerApi/getLedgerEntry", (r) => json(r, buildEntryFixture(fixtureGuid(8003), 1, { Payee: "Rewe Markt" })));
    },
    open: async (page) => {
      await page.getByTestId("ledger-capture-fab").waitFor();
      await page.getByTestId("ledger-capture-fab").tap();
      // Bug ledger-vf6z5 (Review): die Konto-Auswahl in "Neue Buchung" verwarf ihre Zustände ohne Konto. Das `->` in
      // `for account in accounts -> …` schaltete die impliziten Yields der Liste ab, der Spinner mit "Konten werden
      // geladen", der Ladefehler und "Kein Konto zum Buchen" kamen nie ins DOM (FS0020). Solange die Übertragsziele
      // laden (`State.captureAccountChoice` wartet auf sie), zeigt die Auswahl den Ladetext; danach die Konten, und Esc
      // schließt nur die Auswahl.
      await page.locator('.bottom-sheet.active [data-testid="capture-account"]').tap();
      await orFail(
        page
          .locator('.bottom-sheet.active [data-testid="capture-account-list"] [role="status"]', { hasText: "Konten werden geladen" })
          .waitFor(),
        "Bug ledger-vf6z5: Konto-Auswahl in „Neue Buchung“ zeigt beim Laden der Konten keinen Ladetext"
      );
      budgetAccountsGate.get(page)();
      await page.locator('.bottom-sheet.active [data-testid="capture-account-list"]').getByText("Tagesgeld ING").waitFor();
      await page.keyboard.press("Escape");
      await page.locator('.bottom-sheet.active [data-testid="capture-recent"]').waitFor();
      // ledger-p2pgd: mit angefangener Eingabe fragt der Sprung über die Route „Angefangene Buchung verwerfen?“. Ein
      // `Modal` liegt sonst mit `z-50` unter dem Sheet (`z-index` 60), die Frage wäre verdeckt (`AboveSheet`). Danach
      // „Weiter eingeben“, der Zustand geht mit dem Formular weiter.
      await page.locator('.bottom-sheet.active [data-testid="capture-amount"] input').fill("12,50");
      await page.evaluate((id) => {
        window.location.hash = `#/ledger/entry/${id}`;
      }, fixtureGuid(1001));
      const question = page.getByTestId("capture-question");
      await question.waitFor();
      await frames(page);
      const covered = await question.evaluate((el) => {
        const topAt = (x, y) => document.elementFromPoint(x, y);
        const hidden = [...el.querySelectorAll("h2, p, button")].filter((part) => {
          const box = part.getBoundingClientRect();
          return !el.contains(topAt(box.left + box.width / 2, box.top + box.height / 2));
        });
        const sheet = document.querySelector(".bottom-sheet.active");
        const box = sheet.getBoundingClientRect();
        return { hidden: hidden.map((part) => part.textContent), sheetOnTop: sheet.contains(topAt(box.left + 4, box.top + box.height / 2)) };
      });
      if (covered.hidden.length > 0 || covered.sheetOnTop)
        throw new Error(`Die Frage „Angefangene Buchung verwerfen?“ liegt nicht über dem Sheet: ${JSON.stringify(covered)}`);
      await question.getByRole("button", { name: "Weiter eingeben" }).tap();
      await question.waitFor({ state: "detached" });
      await page.waitForURL(/#\/ledger$/);
      // Bug ledger-yhemh (in ledger-ea70s): am Handy standen Datum (mit „Heute“, „Gestern“ und Kalender) und Memo
      // nebeneinander im festen Zwei-Spalten-Raster, das Memo war zu schmal. Der Zustand bricht ab, wenn das Memo-Feld
      // wieder neben dem Datum beginnt. Beide Rechtecke im selben Frame: das Sheet fährt noch ein, getrennte Messungen
      // lägen verschoben.
      const pos = await page.evaluate(() => {
        const sheet = document.querySelector(".bottom-sheet.active");
        const date = sheet?.querySelector('[data-testid="capture-date"]')?.getBoundingClientRect();
        // Das Memo über seine Beschriftung: seit ledger-zf6zg sagt auch das Payee-Feld „optional“.
        const memoLabel = [...(sheet?.querySelectorAll("label") ?? [])].find((l) => l.textContent.trim().startsWith("Memo"));
        const memo = memoLabel?.querySelector("input")?.getBoundingClientRect();
        return date && memo ? { dateBottom: date.bottom, memoTop: memo.top } : null;
      });
      if (!pos) throw new Error("Datum oder Memo in Neue Buchung nicht gefunden");
      if (pos.memoTop < pos.dateBottom)
        throw new Error(`Memo steht am Handy neben dem Datum statt darunter (Memo oben ${pos.memoTop}, Datum unten ${pos.dateBottom})`);
      const field = page.locator('.bottom-sheet.active [data-testid="capture-amount"] input');
      const submit = page.locator(".bottom-sheet.active").first().getByRole("button", { name: "Buchung anlegen", exact: true });
      // design-system-ak97z: Fokus im Betragsfeld, ein Tipp auf "Einnahme" oder "Ausgabe" nimmt ihn nicht
      // (`Segment.KeepsFocus`).
      await field.tap();
      await field.evaluate((el) => {
        window.__captureAmountBlurs = 0;
        el.addEventListener("blur", () => window.__captureAmountBlurs++);
      });
      if (!(await field.evaluate((el) => document.activeElement === el)))
        throw new Error("Betragsfeld in Neue Buchung hat vor dem Tipp auf Einnahme keinen Fokus");
      for (const direction of ["Einnahme", "Ausgabe"]) {
        await page.locator('.bottom-sheet.active [data-testid="capture-direction"]', { hasText: direction }).tap();
        await frames(page);
        if ((await page.evaluate(() => window.__captureAmountBlurs)) > 0)
          throw new Error(`Betragsfeld in Neue Buchung verlor bei ${direction} den Fokus`);
      }
      await expectCaptureDateError(page.locator(".bottom-sheet.active").first(), (el) => el.tap());
      // ledger-v8ejy: „Buchung anlegen“ bricht ab, der längste gelbe Satz steht über den Knöpfen und verdeckt keinen. Der
      // nächste Versuch mit leerem Betrag nimmt ihn weg.
      await page.route("**/api/LedgerApi/addLedgerBooking", serverError);
      await field.fill("12,50");
      await submit.tap();
      const unclear = page.locator('.bottom-sheet.active [data-testid="feedback-sheet-line"][data-tone="warning"]');
      await unclear.getByText("Ob die Buchung angelegt ist, ist unklar:").waitFor();
      await expectWrapped(unclear, "gelber Satz in „Neue Buchung“");
      const cancel = page.locator(".bottom-sheet.active").first().getByRole("button", { name: "Abbrechen", exact: true });
      await expectClearOf(unclear, [cancel, submit], "Der gelbe Satz in „Neue Buchung“");
      if ((await field.inputValue()) !== "12,50") throw new Error("die Eingabe in „Neue Buchung“ ging verloren");
      await field.fill("");
      await field.evaluate((el) => el.blur());
      await submit.tap();
      await page.locator('.bottom-sheet.active [data-testid="capture-amount-error"]').waitFor();
      await frames(page);
      const state = await field.evaluate((el) => ({
        focused: document.activeElement === el,
        describedBy: el.getAttribute("aria-describedby"),
        invalid: el.getAttribute("aria-invalid"),
      }));
      if (!state.focused) throw new Error("Betragsfeld in Neue Buchung hat nach abgelehntem Absenden keinen Fokus");
      if (state.describedBy !== "capture-amount-error" || state.invalid !== "true")
        throw new Error(`Feldfehler nicht am Betragsfeld: ${JSON.stringify(state)}`);
      if ((await page.locator('.bottom-sheet.active [data-testid="capture-errors"]').count()) > 0)
        throw new Error("Betragsfehler steht noch gesammelt am Formularende");
      // Chromium hält `:active` nach einem Tipp noch einen Moment fest (siehe `kassenbuch-betrag-feldfehler`).
      await page.waitForFunction((el) => !el.matches(":active"), await submit.elementHandle());
    },
    primary: (page) => page.locator(".bottom-sheet.active").first().getByRole("button", { name: "Buchung anlegen", exact: true }),
    keyboard: {
      focus: (page) => page.locator('.bottom-sheet.active [data-testid="capture-amount"] input'),
      reach: (page) =>
        page
          .locator('.bottom-sheet.active [data-testid="capture-amount-error"]')
          .or(page.locator(".bottom-sheet.active").first().getByRole("button", { name: "Buchung anlegen", exact: true })),
    },
  },
  // ledger-at63w: "Neue Buchung" am PC im Panel rechts neben der Liste, "Buchung anlegen" ohne Scrollen im Bild.
  {
    name: "kassenbuch-erfassen-panel",
    route: "/ledger",
    widths: [PC_WIDTH],
    mock: async (page) => {
      await mockApp(page);
      await mockCapture(page, { catchAll: false });
    },
    open: async (page) => {
      await page.getByRole("button", { name: "Neue Buchung" }).locator("visible=true").first().click();
      const panel = page.locator('[data-testid="ledger-detail-panel"]');
      await panel.locator('[data-testid="capture-recent"]').waitFor();
    },
    primary: (page) => page.locator('[data-testid="ledger-detail-panel"]').getByRole("button", { name: "Buchung anlegen", exact: true }),
  },
  // Bug design-system-r7kfe (Prüfliste f30-input-error): „Buchung anlegen“ mit leerem Betrag zeigte am Betragsfeld nur
  // rote Ziffern, keinen roten Rand. Wie `kassenbuch-erfassen-feldfehler`, hier am PC im Panel; Invariante 14 prüft den
  // Rand des Felds mit `aria-invalid`.
  {
    name: "kassenbuch-erfassen-panel-feldfehler",
    route: "/ledger",
    widths: [PC_WIDTH],
    mock: async (page) => {
      await mockApp(page);
      await mockCapture(page, { catchAll: false });
    },
    open: async (page) => {
      await page.getByRole("button", { name: "Neue Buchung" }).locator("visible=true").first().click();
      const panel = page.locator('[data-testid="ledger-detail-panel"]');
      await panel.locator('[data-testid="capture-recent"]').waitFor();
      const field = panel.locator('[data-testid="capture-amount"] input');
      await expectCaptureDateError(panel, (el) => el.click());
      await field.fill("");
      await panel.getByRole("button", { name: "Buchung anlegen", exact: true }).click();
      await panel.locator('[data-testid="capture-amount-error"]').waitFor();
      if ((await field.getAttribute("aria-invalid")) !== "true") throw new Error("Betragsfeld im Panel ohne aria-invalid");
    },
    primary: (page) => page.locator('[data-testid="ledger-detail-panel"]').getByRole("button", { name: "Buchung anlegen", exact: true }),
  },
  // ledger-p5y9s (R3 Platz 1, Entscheidung Roman 2026-11-19): nach dem Kategoriewechsel steht „✓ Geändert“ mit
  // „Rückgängig“ unter „Kategorie“, im Sheet am Handy wie im Panel am PC, ohne Toast. Vorher
  // `kassenbuch-kategorie-toast`: am PC stand der Toast 5 s über „Historie“ (Ausnahme der Invariante 5, entfällt).
  // Regression 77a4744 (Toast über dem Panel) prüft seit design-system-gkded `uebersicht-meldung` am PC.
  {
    name: "kassenbuch-kategorie-rueckgaengig",
    route: "/ledger",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: mockLedger,
    open: async (page, { mobile }) => {
      if (mobile) {
        const sheet = await openLedgerDetail(page, "Bauhaus");
        await sheet.locator('[data-testid="detail-category-arrow"]').tap();
        // ledger-qvjvs: der Picker im Detail bietet auch die Konten an und heißt dann "Ziel wählen".
        const picker = page.locator(".bottom-sheet.active", { hasText: "Ziel wählen" });
        await picker.waitFor();
        await picker.locator('[role="option"]', { hasText: "Nebenkosten" }).last().tap();
        await page.waitForFunction(() => document.querySelectorAll(".bottom-sheet.active").length === 1);
      } else {
        await openLedger(page);
        await page.getByText("Bauhaus", { exact: true }).locator("visible=true").first().click();
        await page.locator('[data-testid="detail-category-arrow"]').filter({ visible: true }).first().click();
        await page.locator('[role="option"]', { hasText: "Nebenkosten" }).filter({ visible: true }).last().click();
      }
      await fieldUndo(page).waitFor();
      const note = page.locator('[data-testid="detail-note"][data-note-field="category"]').filter({ visible: true });
      if (!/Geändert/.test(await note.textContent())) throw new Error("Unter „Kategorie“ fehlt „Geändert“");
      await expectNoToast(page, "Kategorie geändert");
    },
    reach: (page) => fieldUndo(page),
  },
  // design-system-gkded (Regel R3, ADR 0098): nach einem Wisch steht die Meldung in der Leiste über der Navigation,
  // „+ Buchung“ wird rund daneben. Regression design-system-vf94m: der Toast mit Aktion stand unten über dem
  // schwebenden Knopf und verdeckte ihn (Invariante 12 und Gegenbeweis (c) in layout-invariants.test.mjs).
  // ledger-gwr9j: am Handy „✓ Geprüft“, darunter der Payee, rechts „Rückgängig“ (Skizze 22).
  {
    name: "kassenbuch-leiste-geprueft",
    route: "/ledger",
    widths: [HANDY_WIDTH],
    mock: async (page) => {
      await mockLedger(page);
      await mockReviewMark(page);
    },
    open: async (page) => {
      await openLedger(page);
      await swipeReviewed(page, "Bauhaus");
      await feedbackAction(page).waitFor();
      await page.locator('[data-testid="ledger-capture-fab"][data-shape="round"]').waitFor();
      const bar = page.getByTestId("feedback-bar");
      await bar.getByTestId("feedback-action").filter({ hasText: /^Geprüft$/ }).waitFor();
      await bar.getByTestId("feedback-detail").filter({ hasText: "Bauhaus" }).waitFor();
    },
  },
  // ledger-w29y6: Kategorie setzen für eine Auswahl öffnet das Popover ganz im Bild.
  {
    name: "kassenbuch-auswahl-popover",
    route: "/ledger",
    widths: [PC_WIDTH],
    mock: mockLedger,
    open: async (page) => {
      await openLedger(page);
      for (const payee of ["Bauhaus", "PayPal Shop"]) {
        await page.locator("table tbody tr", { hasText: payee }).first().getByRole("checkbox").click();
      }
      await page.getByRole("button", { name: "Kategorie setzen" }).click();
      await page.locator('[data-layer] [role="option"]').first().waitFor();
    },
  },
  // Regression ledger-filter-bar (feste Höhenschätzung): die Leiste bricht um, der Tabellenkopf haftet trotzdem
  // darunter. Bei PC_WIDTH ist die Leiste neben der Konten-Spalte und dem Panel rund 730 px breit und zweizeilig
  // (gemessen 88 px): mit zwei Kategorien stehen „Filter löschen“ und die Suche in der zweiten Zeile.
  {
    name: "kassenbuch-gefiltert",
    route: "/ledger",
    widths: [PC_WIDTH],
    mock: mockLedger,
    open: async (page) => {
      await openLedger(page);
      await page.getByRole("button", { name: /^Kategorie/ }).first().click();
      const popover = page.locator('[data-layer="popover"]');
      await popover.getByText("Lebensmittel", { exact: true }).click();
      await popover.getByText("Bahn", { exact: true }).click();
      await page.getByRole("button", { name: "Übernehmen (2)" }).click();
      await popover.waitFor({ state: "detached" });
    },
  },
  // ledger-y54gr: die Auswahl-Leiste am Handy mit beiden Aktionen zur Rückfrage. ledger-p2hd0: mit drei Nutzern und
  // offener Auswahl „Fragen“ ist sie am höchsten. Am Ende der Liste liegt die letzte Buchung über ihr (Invariante 5, am
  // Ende gescrollt).
  {
    name: "kassenbuch-auswahl-handy",
    route: "/ledger",
    widths: [HANDY_WIDTH],
    mock: async (page) => {
      await mockLedger(page);
      await mockUsers(page, [...USERS, user(MAX_ID, "Maximiliane Mustermann-Beispiel")]);
    },
    open: async (page) => {
      await openMobileSelection(page);
      const bar = page.locator(".selection-bar").filter({ visible: true });
      await bar.getByRole("button", { name: /^Fragen/ }).click();
      await bar.getByTestId("ask-menu-user").nth(1).waitFor();
      await frames(page);
    },
  },
  // banking-import-t4raw: die Karte Comdirect mit Schalter „Automatisch abrufen“ und Auswahlfeld „Alle“. Oben die Karte
  // „Konten“ mit beiden gespeicherten Konten (ynab-sync-km6rx).
  {
    name: "einstellungen",
    route: "/settings",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: mockSettings,
    open: async (page, { mobile }) => {
      // factsheets-pqk6h: erweitert statt eines neuen Zustands (`MAX_LAYOUT_STATES`): in der Karte „Personen“ steht der
      // gelbe Hinweis zum gesperrten Löschen, und eine Zeile ist im Umbenennen (Feld mit abgelehntem Namen, „Speichern“,
      // „Abbrechen“).
      await openSettings(page);
      // Der Name des Nutzers steht ab `lg` am Eintrag „Einstellungen“.
      if (!mobile) await page.getByTestId("nav-user").filter({ hasText: LONG_USER }).waitFor();
      // infrastructure-hndrc: ebenso in der Karte „Nutzer“, dazu der Fehler am Feld „Neuer Nutzer“.
      const users = page.getByTestId("settings-users");
      await page.route("**/api/UsersApi/renameUser", (r) => json(r, { Error: ["Diesen Namen hat schon ein anderer Nutzer."] }));
      await page.route("**/api/UsersApi/addUser", (r) => json(r, { Error: ["Der Name fehlt."] }));
      await users.getByRole("button", { name: "Lena umbenennen" }).click();
      await users.getByRole("button", { name: "Speichern" }).click();
      await users.getByText("Diesen Namen hat schon ein anderer Nutzer.").waitFor();
      await users.getByTestId("settings-user-add").click();
      await users.getByText("Der Name fehlt.").waitFor();
      // ledger-fkbqw: die Karte „Nachrichten“ mit Knopf und Fehlerzeile.
      await page.getByTestId("notify-setup").getByRole("alert").waitFor();
      const persons = page.getByTestId("settings-persons");
      await persons.getByRole("button", { name: "Max Beispiel umbenennen" }).click();
      await persons.getByRole("textbox", { name: "Max Beispiel umbenennen" }).waitFor();
      // Review zu factsheets-pqk6h: am Handy steht der Fehler beim Umbenennen direkt unter dem Feld, „Speichern“ und
      // „Abbrechen“ danach. Der Server lehnt den Namen ab, damit der Fehler im Sweep steht.
      await page.route("**/api/FactsheetApi/renamePerson", (r) =>
        json(r, { Error: ["Diesen Namen hat schon eine andere Person."] })
      );
      await persons.getByRole("button", { name: "Speichern" }).click();
      await persons.getByText("Diesen Namen hat schon eine andere Person.").waitFor();
      // Der gesperrte Knopf trägt `aria-disabled`, Playwright klickt ihn deshalb nur mit `force` (ein Tipp zeigt den Grund).
      await persons.getByRole("button", { name: "Erika Mustermann mit einem sehr langen Namen für die Zeile in den Einstellungen löschen" }).click({ force: true });
      await persons.getByText("an 2 Steckbriefen. Erst dort eine andere Person wählen, dann löschen.").waitFor();
      await page.locator('[data-testid="settings-accounts-card"] select').first().waitFor();
      await frames(page);
    },
  },
  // banking-import-vwhfm: das Konto für Neue Buchung lehnt der Server ab, rot unter dem Feld „Nicht gespeichert: …“, das
  // Feld zeigt den gespeicherten Wert (ynab-sync-km6rx: in der Karte „Konten“).
  {
    name: "einstellungen-fehler",
    route: "/settings",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: mockSettingsFeedback,
    open: async (page) => {
      await openSettings(page);
      // budgeting-sctz7: in der Karte „Erwartete Einnahmen“ das Formular mit Fehlern an Name und Betrag. Vor dem Konto unten:
      // eine Aktion in der Karte nimmt die Rückmeldung der Einstellungen weg.
      const expected = page.getByTestId("settings-expected-card");
      await expected.getByRole("button", { name: "Garagenmiete bearbeiten" }).click();
      await refuseExpectedIncome(expected.getByTestId("settings-expected-form"));
      const quickAdd = page.getByText("Konto für Neue Buchung", { exact: true }).locator("xpath=..").locator("select");
      await quickAdd.selectOption(SETTINGS_GIRO);
      const fault = page.getByText("Nicht gespeichert: Datenbankfehler, der Grund steht im Server-Log.");
      await fault.waitFor();
      await frames(page);
      // Regression banking-import-vwhfm (Verifier, Iteration 1): `.select-field` ohne Layer schlug `border-error`, das
      // abgelehnte Feld blieb grau umrandet. Der Zustand gilt erst als hergestellt, wenn der Rand die Farbe des
      // Fehlertexts hat (nach dem Übergang der Randfarbe).
      const error = await fault.evaluate((el) => getComputedStyle(el).color);
      await quickAdd
        .evaluate((el, want) => new Promise((done, fail) => {
          const until = performance.now() + 2000;
          const check = () => {
            const got = getComputedStyle(el).borderTopColor;
            if (got === want) done();
            else if (performance.now() > until) fail(new Error(`Rand des abgelehnten Felds ${got}, Fehlerfarbe ${want}`));
            else requestAnimationFrame(check);
          };
          check();
        }), error);
    },
  },
  // banking-import-n4z2a (Board 1, Bearbeiten): Benutzername und Passwort leer, darunter „Gesetzt. Leer lassen, um den
  // Wert zu behalten“ (banking-import-gc66m). Der Zustand fand einen Bug: bei 1280 × 900 lag „Zugangsdaten speichern“
  // nach „Bearbeiten“ 22 px unter dem sichtbaren Bereich, behoben mit `RevealIngCard`, das die Karte ins Bild rollt.
  {
    name: "einstellungen-ing-bearbeiten",
    route: "/settings",
    widths: [HANDY_WIDTH, 1280],
    // banking-import-nqgt0, erweitert statt eines neuen Zustands (`MAX_LAYOUT_STATES`): darunter die Karte Consors mit
    // offener Depotwahl (Häkchen, Feld „Name im Kassenbuch“, „Depot speichern“).
    mock: mockSettingsIng(ingView(), consorsView()),
    open: async (page) => {
      await openIngCard(page);
      await ingCard(page).getByRole("button", { name: "Bearbeiten" }).click();
      await ingCard(page).locator('[data-testid="settings-ing-form"]').waitFor();
      await consorsCard(page).getByRole("button", { name: "Verbindung testen" }).click();
      await consorsCard(page).locator("#consors-depot-name-4321").waitFor();
      await ingCard(page).evaluate((el) => el.scrollIntoView({ block: "start" }));
    },
    primary: (page) => ingCard(page).getByRole("button", { name: "Zugangsdaten speichern" }),
    oneRow: (page) => ingCard(page).locator("[data-form-pair] > *"),
    keyboard: {
      focus: (page) => ingCard(page).locator("#ing-pin"),
      reach: (page) => ingCard(page).locator("#ing-pin"),
    },
  },
  // banking-import-kqj13 (Bug): der Schieberegler „Transaktionszeitraum“ war am Handy nur 16 bis 20 px hoch, unter der
  // Trefferfläche von 48 px (Invariante 2, misst auch `input[type="range"]`). Gewartet wird auf das Knopfpaar statt auf
  // das Feld, damit der Zustand auch mit dem alten Regler entsteht: mit ihm meldet er „input: 314 × 16 px“ bei 412 px.
  // Dazu das Knopfpaar in einer Zeile.
  {
    name: "einstellungen-sync-bearbeiten",
    route: "/settings",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: mockSettings,
    open: async (page) => {
      await openSettings(page);
      const card = settingsCard(page, "Sync-Einstellungen");
      await card.getByRole("button", { name: "Bearbeiten" }).click();
      await card.locator("[data-form-pair]").waitFor();
    },
    oneRow: (page) => page.locator("[data-form-pair] > *"),
  },
  // banking-import-n4z2a (Board 2, Fehler am Feld), seit banking-import-h6qw5 erweitert statt eines neuen Zustands
  // (`MAX_LAYOUT_STATES` 66 von 66): nach „Verbindung testen“ die Kontenwahl mit dem Block „Depots“ (drei Depots, das
  // erste mit Häkchen), der Server lehnt den leeren Namen ab, rot am Feld „Name im Kassenbuch“, kein Toast. Das
  // Formular der Zugangsdaten zeigt weiter `einstellungen-ing-bearbeiten`; der Fehler am Feld Passwort ist unter .NET
  // geprüft (`SettingsIngCardTests`). Die Regression bleibt: dasselbe `Input.text` mit `State = Error`, jetzt am Feld
  // `#ing-depot-name-1234` statt `#ing-pin` (belegt im Review-Lauf zu banking-import-h6qw5: ohne `input-invalid-edge`
  // bricht der Zustand mit „Rand des abgelehnten Felds …“ ab).
  // Bug, gefunden mit diesem Zustand (Fix in banking-import-h6qw5): der Platzhalter von `SearchableSelect` stand in
  // `text-muted/70` und hatte auf der Karte nur 3,16:1 (Invariante 10); seitdem `text-muted` wie
  // `.input-field::placeholder`.
  // banking-import-nqgt0: darunter die Karte Consors mit „TAN nötig“, Hinweis und getippter TAN; „Bearbeiten“ und „Mit TAN
  // anmelden“ stehen in einer Zeile.
  {
    name: "einstellungen-ing-fehler",
    route: "/settings",
    widths: [HANDY_WIDTH, 1280],
    mock: async (page) => {
      await mockSettingsIng(ingView(), consorsView({ TanNeeded: true }))(page);
      await page.route("**/api/SettingsApi/saveIngImportAccounts", (r) =>
        json(r, { Error: { IngSettingsInvalid: ["Depot …1234: Kein Name für das Depot angegeben."] } })
      );
    },
    oneRow: (page) => consorsCard(page).locator("[data-form-pair] > *"),
    open: async (page) => {
      await openIngCard(page);
      await consorsCard(page).getByTestId("settings-consors-tan-input").fill("123456789");
      await ingCard(page).getByRole("button", { name: "Verbindung testen" }).click();
      const firstDepot = ingCard(page).locator('[data-testid="settings-ing-depot-draft"]').first();
      await firstDepot.locator('input[type="checkbox"]').check();
      await ingCard(page).locator("#ing-depot-name-1234").fill("");
      await ingCard(page).getByRole("button", { name: "Konten speichern" }).click();
      const fault = ingCard(page).getByText("Kein Name für das Depot angegeben.");
      await fault.waitFor();
      await frames(page);
      // Regression banking-import-n4z2a: `.input-field` ohne Layer schlug `border-error`, das abgelehnte Feld blieb grau
      // umrandet. Der Zustand gilt erst als hergestellt, wenn der Rand die Farbe des Fehlertexts hat.
      const error = await fault.evaluate((el) => getComputedStyle(el).color);
      await ingCard(page)
        .locator("#ing-depot-name-1234")
        .evaluate((el, want) => new Promise((done, fail) => {
          const until = performance.now() + 2000;
          const check = () => {
            const got = getComputedStyle(el).borderTopColor;
            if (got === want) done();
            else if (performance.now() > until) fail(new Error(`Rand des abgelehnten Felds ${got}, Fehlerfarbe ${want}`));
            else requestAnimationFrame(check);
          };
          check();
        }), error);
      // Bug (Review zu banking-import-h6qw5): im offenen Popover von `SearchableSelect` standen die Zeile zum Leeren und
      // „Keine Treffer“ in `text-muted/70` (3,16:1, Invariante 10). Zuletzt öffnet der Zustand darum das Ziel des ersten
      // Kontos und sucht ohne Treffer. Nur am PC: am Handy sind die Zeilen des Popovers 42,5 px hoch (Invariante 2), ein
      // eigener Fund, der hier nicht behoben ist.
      if (page.viewportSize().width > HANDY_WIDTH) {
        await ingCard(page).locator('[data-testid^="settings-ing-ynab-"]').first().click();
        await ingCard(page).getByPlaceholder("Suchen…").fill("kein Konto heißt so");
        await ingCard(page).getByText("Keine Treffer").waitFor();
        await frames(page);
      }
    },
  },
  // categorization-cgq35, categorization-k57rh: die Regeln nach Kategorie am Handy und am PC, alle Kategorien offen, mit letzten
  // Buchungen, langen Namen und Mustern.
  // Bug design-system-ytgnc (Fix bb13fb41): die Liste schneidet ihren Inhalt ab (`overflow-hidden`), das Leuchten
  // einer Zeile lag als Ring außen und war abgeschnitten. Seit dem Fix trägt die Liste `Feedback.flashInside`, die Zeile
  // leuchtet innen (`feedbackFlashInset`). Bis infrastructure-b2d9t prüfte das `[flow:regel-anlegen]`.
  {
    name: "regeln",
    route: "/ledger/rules",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: mockRules,
    open: async (page) => {
      await openRules(page);
      const flash = await page.locator('[data-testid="rule-row"]:visible').last().evaluate((el) => {
        el.classList.add("feedback-flash");
        const name = getComputedStyle(el).animationName;
        el.classList.remove("feedback-flash");
        return name;
      });
      if (flash !== "feedbackFlashInset")
        throw new Error(`Bug design-system-ytgnc: das Leuchten einer Regelzeile liegt nicht innen (Animation ${flash}), die Liste schnitte den Ring ab`);
    },
  },
  // categorization-n3sxw: am PC steht eine Regel rechts im Panel, der Picker hängt als Popover ganz im Bild. Davor das Formular mit
  // Treffern, Vorrang und der Frage (categorization-k57rh).
  {
    name: "regeln-panel",
    route: "/ledger/rules",
    widths: [PC_WIDTH],
    mock: mockRules,
    open: async (page, { width }) => {
      await openRule(page, "Regel eins");
      await measureRuleForm(page, { width, where: "regeln-panel, Formular mit Frage" });
      await page.locator('[data-testid="rule-category"]').click();
      await page.locator('[role="option"]').first().waitFor();
      await frames(page);
    },
    primary: (page) => page.locator('[data-testid="category-picker-footer-hint"]:visible'),
  },
  // categorization-n3sxw: am Handy ersetzt die Auswahl der Kategorie den Inhalt des Sheets (§7.15), jede Zeile antippbar.
  {
    name: "regeln-sheet-picker",
    route: "/ledger/rules",
    widths: [HANDY_WIDTH],
    mock: mockRules,
    open: async (page, { width }) => {
      await openRule(page, "Regel eins");
      await settle(page, { where: "regeln-sheet-picker, Sheet offen" });
      await measureRuleForm(page, { width, where: "regeln-sheet-picker, Formular mit Frage" });
      await page.locator('[data-testid="rule-category"]').click();
      await page.locator('.bottom-sheet.active [role="option"]').first().waitFor();
    },
  },
  // categorization-t6j00 (R3, ADR 0098): nach „Regel löschen“ steht an ihrem Platz die Zeile „„Name“ gelöscht“ mit
  // „Rückgängig“, kein Toast. Gelöscht wird die Regel mit dem langen Namen: der Name wird gekürzt,
  // „gelöscht“ und „Rückgängig“ bleiben ganz.
  {
    name: "regeln-geloescht",
    route: "/ledger/rules",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: async (page) => {
      await mockRules(page);
      await page.route("**/api/RulesApi/deleteRule", (r) => json(r, { Ok: null }));
    },
    open: async (page, { mobile }) => {
      await deleteLongRule(page, mobile);
      await page.locator('[data-testid="rule-deleted-row"]:visible [data-phase="removed"]').waitFor();
    },
  },
  // design-system-k6kfw: die Übersicht als Einstieg, mit Leiste unten, Rail und Seitenleiste je nach Breite.
  // ledger-t0na2: die Konten in „Budget“ und „Vermögen“ mit allen drei Hinweisen, auch bei 320 px; am PC stehen dieselben
  // in der Seitenleiste. Ohne Kassenbuch davor: bis zum Fix luden die Hinweise erst dort.
  {
    name: "uebersicht",
    route: "/",
    widths: [NARROW_WIDTH, HANDY_WIDTH, PC_WIDTH],
    mock: async (page) => {
      await mockOverview(page);
      await mockAccountHints(page);
    },
    open: async (page, { mobile }) => {
      await openOverview(page);
      await allHints(mobile ? page.getByTestId("overview-page") : page.locator("aside").filter({ visible: true }));
    },
    // design-system-k6kfw, Verifier iteration 1: die Karte „Monat“ hat eine feste Höhe, beim Laden rutschen Konten
    // (Handy) und Neueste Buchungen (PC) nicht nach unten. Der Monat kommt mit „Überzogen“.
    // Zu verteilen über 0 (budgeting-q8m4z): mit „Zu verteilen ist im Minus“ stünde ein Eintrag mehr als im Platzhalter,
    // den Eintrag zeigt `uebersicht-zu-tun-minus`.
    deferred: {
      api: "**/api/BudgetApi/getBudgetMonth",
      body: { Ok: budgetMonthPositive(CURRENT) },
      loaded: (page) => page.locator('[data-testid="overview-month"]'),
    },
    // „Zu tun“ steht unter 1024 px über dem Monat und wächst mit seinem Inhalt (§7.4). Bei 412 px bricht der Satz des
    // ersten Eintrags nicht um, die Konten bleiben stehen; die Ausnahmen für 320 und 390 px fielen mit diesen Breiten.
    // Seit ledger-t0na2 ist 320 px wieder dabei: dort bricht der Satz um, alles darunter rutscht 20 px.
    exceptions: [
      { width: NARROW_WIDTH, inv: 9, selector: '[data-testid="overview-account"]' },
      { width: NARROW_WIDTH, inv: 9, selector: '[data-testid="overview-pins-empty"]' },
    ],
  },
  // budgeting-q8m4z: Zu verteilen im Minus steht als erster Eintrag in „Zu tun“ mit dem Knopf „Ausgleichen“.
  // banking-import-nqgt0: dazu „Consors braucht eine TAN“ als Zeile, deren Text umbricht statt zu kürzen.
  {
    name: "uebersicht-zu-tun-minus",
    route: "/",
    // budgeting-wht0m: bei COVERED_WIDTHS decken erwartete Einnahmen das Minus, die gelbe Zeile steht am Ende. Bei 390 px reichen
    // sie nicht, der rote Eintrag nennt Summe und Rest.
    widths: [390, HANDY_WIDTH, 1280, ...COVERED_WIDTHS],
    mock: async (page) => {
      await mockOverview(page);
      await page.route("**/api/BudgetApi/getBudgetMonth", (r) => {
        const [key] = JSON.parse(r.request().postData() ?? "[]");
        const expected = isCovered(page) ? 23456.78 : page.viewportSize().width === 390 ? 11111.11 : null;
        return json(r, { Ok: { ...budgetMonth(key), OpenExpectedIncome: expected === null ? null : eur(expected) } });
      });
      await page.route("**/api/SettingsApi/getSettings", (r) =>
        json(r, {
          Comdirect: null, DefaultAccountId: null, QuickAddAccountId: null,
          Sync: { DaysToFetch: 14, AutoFetchEnabled: true, AutoFetchIntervalMinutes: 360 },
          Ing: null, Consors: consorsView({ TanNeeded: true }),
        })
      );
    },
    open: async (page) => {
      if (isCovered(page)) {
        await page.getByTestId("overview-todo-first").filter({ hasText: "Consors braucht eine TAN" }).waitFor();
        await page.getByTestId("overview-todo-waiting").waitFor();
        return;
      }
      await page.locator('[data-testid="overview-todo-first"]').filter({ hasText: "Zu verteilen ist im Minus" }).waitFor();
      if (page.viewportSize().width === 390) await page.getByTestId("overview-todo-first").filter({ hasText: "1.234,56 € fehlen" }).waitFor();
      await page.getByTestId("overview-todo").filter({ hasText: "Consors braucht eine TAN" }).waitFor();
    },
  },
  // ledger-v6s7c: das Durchgehen. Karte mit langem Payee und großem Betrag, Karte mit Bestell-Link, Vorschlägen und
  // Hinweis zur offenen Rückfrage, Duplikat-Karte und Endansicht; „Passt, weiter“ (bzw. der Hauptknopf der Karte) ohne Scrollen.
  {
    name: "durchgehen-karte",
    // Zuerst dieselbe Karte als „Fragen an dich“ auf Lenas Gerät (`checkQuestionsPage`), kein eigener Zustand
    // (`MAX_LAYOUT_STATES`). Gemessen wird danach das Durchgehen.
    route: "/fragen",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: (page) => mockQuestions(page, [REVIEW_QUEUE.memoLong]),
    open: async (page, { width, mobile }) => {
      await checkQuestionsPage(page, { mobile });
      await checkUnclearDecisions(page);
      await checkRuleBlocks(page, { width });
      // ledger-xbgv2: die Karte trägt dazu den Zustand „Ersetzt die Gegenbuchung vom … · Rückgängig“ unter dem Feld.
      // ledger-xh9mz: und den Kasten „Roman fragt dich“ mit dem Link „Erledigt“.
      // categorization-gkrpn: auf die Buchung passen drei Regeln, die Karte fragt, welche gewinnt.
      await page.evaluate(() => (location.hash = "#/"));
      await page.locator('[data-testid="review-card"]').waitFor({ state: "detached" });
      await mockRuleConflict(page);
      await page.evaluate(() => (location.hash = "#/review"));
      await reviewOpen("review-card")(page);
      await page.locator('[data-testid="review-conflict-option"]').nth(2).waitFor();
      await page.locator('[data-testid="review-takeover"]').filter({ visible: true }).first().waitFor();
      await page.locator('[data-testid="review-question-note-act"]').filter({ visible: true }).first().waitFor();
    },
    primary: reviewPrimary("Erst Kategorie wählen"),
    reach: reviewFoot,
  },
  {
    name: "durchgehen-memo-lang",
    route: "/review",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: (page) => mockReview(page, [REVIEW_QUEUE.memoLong]),
    open: async (page, { mobile }) => {
      const memo = await reviewMemoText(page);
      if (memo.squeezed.length > 0) throw new Error(`Zeilen der Karte gestaucht: ${memo.squeezed.join(", ")}`);
      if (!mobile) {
        if (memo.clamped) throw new Error("langes Memo ist am PC gekürzt");
        return;
      }
      // Reicht auch eine Zeile nicht, scrollt der Rest der Karte in sich (Regel aus ledger-s2cg3): Überlauf ist nur
      // bei einer Zeile erlaubt. Bei 844 px darf die Karte nicht überlaufen; bei drei Vierteln davon reicht mit dem
      // langen Payee auch eine Zeile nicht.
      const expectFitted = (m, where, { scrollAllowed = false } = {}) => {
        if (!m.clamped) throw new Error(`langes Memo ist nicht gekürzt (${where})`);
        if (!m.title) throw new Error(`gekürztes Memo trägt keinen title (${where})`);
        if (m.overflow && !(scrollAllowed && m.lines === 1)) throw new Error(`Karte läuft trotz Kürzung über (${where}, ${m.lines} Zeilen)`);
      };
      expectFitted(memo, "volle Höhe");
      const size = page.viewportSize();
      await page.setViewportSize({ width: size.width, height: Math.round(size.height * 0.75) });
      await frames(page);
      const low = await reviewMemoText(page);
      expectFitted(low, "Höhe −25 %", { scrollAllowed: true });
      if (low.lines >= memo.lines) throw new Error(`niedriger Viewport kürzt nicht weiter (${low.lines} statt weniger als ${memo.lines} Zeilen)`);
      await page.setViewportSize(size);
      await frames(page);
      expectFitted(await reviewMemoText(page), "Höhe zurück");
    },
    primary: reviewPrimary("Passt, weiter"),
    reach: reviewFoot,
  },
  // Nach dem Tipp auf „Aufteilen“: am Handy das Detail-Sheet mit dem Editor als Inhalt, am PC das Panel daneben. Die
  // Buchung hat eine Kategorie, damit die erste Zeile ein Ziel trägt und Speichern ohne Picker möglich ist.
  {
    name: "durchgehen-aufteilen-editor",
    route: "/review",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: async (page) => {
      await mockReview(page, [REVIEW_QUEUE.plain]);
      await page.route("**/api/LedgerApi/setEntrySplits", (r) => json(r, { Error: "Datenbankfehler" }));
    },
    open: async (page, { mobile }) => {
      await page.locator('[data-testid="review-split"]').first().click();
      await page.locator('[data-testid="split-summary"]').filter({ visible: true }).first().waitFor();
      const editor = (testId) => page.locator(`[data-testid="${testId}"]`).filter({ visible: true }).first();
      // ledger-ng110, Speicherfehler (Review-Lauf über infrastructure-s4w7k, bis dahin `kassenbuch-aufteilen-speicherfehler`
      // im Kassenbuch): ein abgelehntes Speichern bei offenem Editor steht über „Speichern“ im Fuß (`split-save-error`),
      // genau einmal auf der Seite, ohne Toast und ohne Leiste dazu. Vor dem Fix kam es nur als Toast. Der Entwurf:
      // „Zeile entfernen“ an der leeren Zeile, „Rest“ an der Kategorie-Zeile, das hebt die Aufteilung auf und lässt
      // Speichern zu. Danach leert die nächste Eingabe die Meldung, und „Zeile hinzufügen“ stellt den Start wieder her.
      await editor("split-remove-1").click();
      await page.locator('[data-testid="split-line-1"]').filter({ visible: true }).waitFor({ state: "detached" });
      await editor("split-rest-button-0").click();
      await page.getByRole("button", { name: "Speichern", exact: true }).locator("visible=true").first().click();
      await orFail(editor("split-save-error").waitFor(), "Bug ledger-ng110: abgelehntes Speichern steht nicht im Split-Editor");
      const shown = await page.evaluate(() => document.body.innerText.split("Datenbankfehler").length - 1);
      if (shown !== 1) throw new Error(`Bug ledger-ng110: Speicherfehler ${shown}-mal statt einmal im Editor (Toast oder Leiste dazu?)`);
      await editor("split-amount-0").locator("input").fill("");
      await editor("split-save-error").waitFor({ state: "detached" });
      // ledger-y73w7: bricht das Speichern ab, steht dort der längste gelbe Satz und bricht um.
      await page.route("**/api/LedgerApi/setEntrySplits", serverError);
      await editor("split-rest-button-0").click();
      await page.getByRole("button", { name: "Speichern", exact: true }).locator("visible=true").first().click();
      const unclear = editor("split-save-error").filter({ hasText: "ist unklar" });
      await unclear.waitFor();
      if (mobile) await expectWrapped(unclear, "gelber Satz im Fuß der Aufteilung");
      // Tippen nimmt nur eine Ablehnung weg: noch einmal abgelehnt speichern stellt den Zustand wieder her.
      await page.unroute("**/api/LedgerApi/setEntrySplits", serverError);
      await page.getByRole("button", { name: "Speichern", exact: true }).locator("visible=true").first().click();
      await editor("split-save-error").filter({ hasText: "Datenbankfehler" }).waitFor();
      await editor("split-amount-0").locator("input").fill("");
      await editor("split-save-error").waitFor({ state: "detached" });
      await page.getByRole("button", { name: "Zeile hinzufügen" }).locator("visible=true").first().click();
      await editor("split-line-1").waitFor();
      // ledger-ng110 (bis infrastructure-s4w7k im Zustand `kassenbuch-aufteilen-ungueltig`, derselbe Editor im Kassenbuch):
      // ein unlesbarer Zeilenbetrag zeigt rote Ziffern (`input-invalid`) und trägt `aria-invalid`, Invariante 14 misst
      // seinen Rand. Review-Fund: die Zeile hatte nur rote Ziffern, keinen Satz; jetzt steht „Betrag nicht lesbar, etwa
      // 12,50“ unter der Zeile, das Feld verweist per `aria-describedby` darauf.
      const field = editor("split-amount-1").locator("input");
      await field.fill("abc");
      await orFail(
        page.waitForFunction((el) => el.getAttribute("aria-invalid") === "true", await field.elementHandle(), { timeout: 5000 }),
        "Bug ledger-ng110: unlesbarer Zeilenbetrag ohne aria-invalid"
      );
      if (!(await field.evaluate((el) => el.classList.contains("input-invalid"))))
        throw new Error("Bug ledger-ng110: unlesbarer Zeilenbetrag ohne input-invalid");
      const describedBy = await field.getAttribute("aria-describedby");
      if (!describedBy) throw new Error("Bug ledger-ng110: unlesbarer Zeilenbetrag ohne aria-describedby");
      await orFail(
        page.locator(`[id="${describedBy}"]`).getByText("Betrag nicht lesbar, etwa 12,50").waitFor(),
        "Bug ledger-ng110: unter dem unlesbaren Zeilenbetrag fehlt „Betrag nicht lesbar, etwa 12,50“"
      );
      if ((await editor("split-amount-0").locator("input").getAttribute("aria-invalid")) !== null)
        throw new Error("Leerer Zeilenbetrag gilt als ungültig");
      await field.blur();
      // ledger-qbt3r: am Handy steht „Seite nicht gewechselt“ mit „Ansehen“ im Fuß des Sheets über „Speichern“ (die Leiste liegt
      // verdeckt darunter). Am PC ist es der Toast, der nach 5 s geht und hier nicht gemessen wird.
      if (mobile) {
        await tapNotification(page, "#/fragen");
        await page.locator('.bottom-sheet.active [data-testid="entry-sheet-notice"]').getByRole("button", { name: "Ansehen" }).waitFor();
      }
    },
    primary: (page) => page.getByRole("button", { name: "Speichern", exact: true }).locator("visible=true").first(),
    // ledger-split-editor, design-system-j6dnj (bis infrastructure-s4w7k im Zustand `kassenbuch-aufteilen`, derselbe
    // Editor im Detail-Sheet des Kassenbuchs): der Fuß mit Speichern steht außerhalb des Scrollbereichs und fährt mit
    // dem Sheet über die Tastatur.
    keyboard: {
      focus: (page) => page.locator('.bottom-sheet.active [data-testid="split-amount-0"] input'),
      reach: (page) => page.locator('.bottom-sheet.active [data-testid="split-amount-0"] input').or(page.locator(".bottom-sheet.active").first().getByRole("button", { name: "Speichern", exact: true })),
    },
  },
  // ledger-hg5m5: „Regel anlegen“ auf der Karte öffnet das Formular am PC als Dialog, am Handy als Sheet.
  {
    name: "durchgehen-regel",
    route: "/review",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: (page) => mockReview(page, [REVIEW_QUEUE.plain]),
    open: async (page) => {
      // Erst wenn die Vorschläge stehen, steht die Zeile still; sonst rutscht sie unter dem Klick weg.
      await page.locator('[data-testid="review-suggestions"]').first().waitFor();
      await page.locator('[data-testid="review-rule"]').first().click();
      await page.locator('[data-testid="rule-form"]').waitFor();
      // categorization-enp54: gemessen wird mit der Zeile „Greift auf diese Buchung“ unter dem Feld „Muster“.
      await page.locator('[data-testid="rule-entry-check"]').getByText("Greift auf diese Buchung", { exact: true }).waitFor();
    },
    primary: (page) => page.getByRole("button", { name: "Regel anlegen", exact: true }).locator("visible=true").last(),
  },
  // ledger-hme9k Befund 1: im Durchgehen mit offenen „Details“ legte ein Tipp auf den Payee eine zweite Ebene über das
  // Detail (am Handy ein zweites Sheet, am PC einen zweiten Dialog). Invariante 11 meldet sie. Soll: am Handy ersetzt
  // die Payee-Auswahl den Inhalt des Detail-Sheets, am PC öffnet Payee genau einen Dialog. Das Memo öffnet seit
  // ledger-wg42w nur in „Details“, auf der Karte steht es nur zum Lesen. Seit infrastructure-s4w7k misst der Zustand beim
  // Herstellen zwei weitere Wege derselben Lage mit Invariante 11 (bis dahin eigene Zustände): am Handy „Regel anlegen“
  // aus „Details“ (ledger-hme9k Befund 2, `durchgehen-details-regel`), am PC der Payee der Karte neben dem offenen Panel
  // (`durchgehen-details-payee-karte`). Diese beiden Wege messen nur Invariante 11 (eine Ebene); die gestrichenen
  // Zustände maßen dort alle Invarianten, die übrigen misst der Sweep nur am Endstand (Payee aus „Details“).
  {
    name: "durchgehen-details-payee",
    route: "/review",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: (page) => mockReview(page, [REVIEW_QUEUE.plain]),
    open: async (page, { width, mobile }) => {
      const oneLayer = async (where) => {
        await settle(page, { where });
        const found = await measure(page, { width, checks: [11] });
        if (found.length > 0) throw new Error(`${where}: ${found.map((v) => `${v.selector}: ${v.value}`).join("; ")}`);
      };
      await openReviewDetails(page);
      if (mobile) {
        await page.locator('.bottom-sheet.active [data-testid="detail-rule"]').click();
        await page.locator('.bottom-sheet.active [data-testid="rule-form"]').waitFor();
        await oneLayer("Regel anlegen aus Details");
        await page.locator(".bottom-sheet.active").getByRole("button", { name: "Schließen" }).first().click();
      } else {
        await page.locator('[data-testid="review-payee"]').first().click();
        await page.locator('[data-testid="payee-picker"]').filter({ visible: true }).first().waitFor();
        await oneLayer("Payee der Karte neben den Details");
        await page.keyboard.press("Escape");
        await page.locator('[data-layer="dialog"]').waitFor({ state: "detached" });
      }
      await page.locator('[data-testid="detail-payee-arrow"]').filter({ visible: true }).first().click();
      await page.locator('[data-testid="payee-picker"]').filter({ visible: true }).first().waitFor();
    },
  },
  // ledger-s1weh: „Neue Buchung“ auf der Übersicht, am Handy als Sheet über „+ Buchung“, ab 1024 px als Dialog in der
  // Mitte über „Buchung“ im Kopf. „Buchung anlegen“ ist ohne Scrollen erreichbar, am Handy auch bei offener Tastatur.
  {
    name: "uebersicht-erfassen",
    route: "/",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: async (page) => {
      await mockOverview(page);
      await mockCapture(page, { catchAll: false });
    },
    open: async (page, { width }) => {
      await openOverview(page);
      if (width < 1024) {
        await page.locator('[data-testid="overview-capture-fab"]').tap();
        await page.locator('.bottom-sheet.active [data-testid="capture-recent"]').waitFor();
      } else {
        await page.getByRole("button", { name: "Neue Buchung" }).locator("visible=true").first().click();
        await page.locator('[data-layer="dialog"] [data-testid="capture-recent"]').waitFor();
      }
    },
    primary: (page) =>
      page
        .locator('[data-layer="dialog"]')
        .or(page.locator(".bottom-sheet.active").first())
        .getByRole("button", { name: "Buchung anlegen", exact: true }),
    keyboard: {
      focus: (page) => page.locator('.bottom-sheet.active [data-testid="capture-amount"] input'),
      reach: (page) => page.locator(".bottom-sheet.active").first().getByRole("button", { name: "Buchung anlegen", exact: true }),
    },
  },
  // Gegenstück zu `uebersicht`: der Monat ohne Kategorie im Minus. Die Karte ist gleich hoch mit oder ohne „Überzogen“.
  {
    name: "uebersicht-ohne-minus",
    route: "/",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: mockOverview,
    open: openOverview,
    deferred: {
      api: "**/api/BudgetApi/getBudgetMonth",
      body: { Ok: budgetMonthWithoutOverdrawn(CURRENT) },
      loaded: (page) => page.locator('[data-testid="overview-month"]'),
    },
    // Ohne „Überzogen“ steht in „Zu tun“ nur ein Eintrag, die Liste ist eine Zeile kürzer als der Platzhalter (§7.4,
    // „Zu tun“ wächst mit seinem Inhalt). Unter 1024 px rutschen Konten und neueste Buchungen nach oben. Kann-Sammlung ledger.
    exceptions: [
      { width: HANDY_WIDTH, inv: 9, selector: '[data-testid="overview-account"]' },
      // Die Leer-Karte „Angepinnt“ (budgeting-w9yt4) steht über beiden und rutscht aus demselben Grund mit.
      { width: HANDY_WIDTH, inv: 9, selector: '[data-testid="overview-pins-empty"]' },
    ],
  },
  // design-system-gkded: auf der Übersicht steht eine Meldung ohne Ort in der Leiste, „+ Buchung“ rund und ruhig daneben
  // (§7.14, „Zu tun“ hat Einträge). Am PC ist der Dialog „Angepinnt“ offen und der Toast liegt über ihm (Regression
  // 77a4744 am PC: der Toast lag hinter der offenen Ebene, Gegenbeweis in layout-invariants.test.mjs). Seit budgeting-p3sk0
  // steht ein Speicherfehler der Pins am Ort; die Meldung kommt deshalb vom Abbrechen eines Abrufs, das scheitert
  // (`cancelSync` ohne Mock, am PC mit Verzögerung, damit der Dialog vorher offen ist).
  {
    name: "uebersicht-meldung",
    route: "/",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: async (page) => {
      await mockFetch({ TanRequired: syncSession("AwaitingTan") })(page);
      await page.route("**/api/BudgetApi/getPinnedCategories", (r) => json(r, { Ok: [guid(1), guid(2), guid(3)] }));
      await page.route("**/api/SyncApi/cancelSync", async (r) => {
        await new Promise((resolve) => setTimeout(resolve, 1500));
        await r.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht erreichbar"}' });
      });
    },
    open: async (page, { mobile }) => {
      await openFetch("fetch-tan")(page);
      await page.locator('[data-testid="overview-pins-edit"]').waitFor();
      if (!mobile) {
        await fetchLayer(page).getByRole("button", { name: "Abbrechen" }).click();
        await page.locator('[data-layer="dialog"]').waitFor({ state: "detached" });
        await page.locator('[data-testid="overview-pins-edit"]').click();
        await page.locator('[data-testid="pin-sheet-row"]').first().waitFor();
        await page.locator(".toast-layer").getByRole("button", { name: "Schließen" }).waitFor();
        return;
      }
      await fetchLayer(page).getByRole("button", { name: "Abbrechen" }).tap();
      await page.waitForFunction(() => document.querySelectorAll(".bottom-sheet.active").length === 0);
      await page.locator('[data-testid="feedback-bar"] [data-testid="feedback-message"]').waitFor();
      await page.locator('[data-testid="overview-capture-fab"][data-shape="round"]').waitFor();
    },
  },
  // design-system-k6kfw, Review-Fund: ein Ladefehler des Monats stand als große Fehlerkarte da, Konten (Handy) und
  // Neueste Buchungen (PC) rutschten nach unten. Der Fehler steht jetzt in der festen Höhe der Karte.
  {
    name: "uebersicht-monat-fehler",
    route: "/",
    widths: [HANDY_WIDTH, PC_WIDTH],
    mock: mockOverview,
    open: openOverview,
    deferred: {
      api: "**/api/BudgetApi/getBudgetMonth",
      body: { Error: "Server antwortet nicht" },
      loaded: (page) => page.locator('[data-testid="overview-month-error"]'),
    },
    // Ohne Monat zeigt „Zu tun“ die kleine Fehlerkarte statt der Liste, kürzer als der Platzhalter (§7.4, „Zu tun“
    // wächst mit seinem Inhalt). Unter 1024 px rutschen Konten und neueste Buchungen nach oben. Kann-Sammlung ledger.
    exceptions: [
      { width: HANDY_WIDTH, inv: 9, selector: '[data-testid="overview-account"]' },
      // Die Leer-Karte „Angepinnt“ (budgeting-w9yt4) steht über beiden und rutscht aus demselben Grund mit.
      { width: HANDY_WIDTH, inv: 9, selector: '[data-testid="overview-pins-empty"]' },
    ],
  },
  // banking-import-d0fey: das Sheet „Abrufen“ (Prototyp Version 17, Sheet `import`) am Handy als Sheet, am PC als
  // Dialog über der Übersicht. „Ich habe bestätigt“ und „Jetzt durchgehen“ sind ohne Scrollen erreichbar.
  // banking-import-nqgt0, erweitert statt eines neuen Zustands (`MAX_LAYOUT_STATES`): bei 390 px geht er nach „Ich habe
  // bestätigt“ weiter zum Ergebnis mit drei Banken, langem Satz und der gelben Zeile „TAN nötig“ samt Knopf „TAN eingeben“.
  {
    name: "abrufen-tan",
    route: "/",
    widths: [390, HANDY_WIDTH, PC_WIDTH],
    mock: async (page) => {
      await mockFetch({ TanRequired: syncSession("AwaitingTan") })(page);
      const done = syncSession("Completed", FETCH_RESULT);
      const Banks = done.Banks.map((bank) => (bank.Bank === "Consors" ? { ...bank, Outcome: { BankSkipped: "TanNeeded" } } : bank));
      await page.route("**/api/SyncApi/confirmTan", (r) => json(r, { Ok: { ...done, Banks } }));
    },
    open: async (page, { width }) => {
      await openFetch("fetch-tan")(page);
      if (width !== 390) return;
      await fetchLayer(page).getByRole("button", { name: "Ich habe bestätigt" }).click();
      await fetchLayer(page).getByRole("button", { name: "TAN eingeben" }).waitFor();
    },
    primary: (page) => fetchLayer(page).getByRole("button", { name: /^(Ich habe bestätigt|Jetzt durchgehen)$/ }),
  },
  // design-system-ytgnc (ADR 0098): der Abschnitt „Rückmeldung“ auf /styleguide mit den echten Bausteinen aus
  // `Feedback`. Die Aktion einer Meldung bricht um (lange Aktion), der Name steht auf einer Zeile mit „…“ und
  // `title`, bei Fehler und Warnung bricht der Grund um; Knöpfe 48 px, nichts überdeckt sich. Die übrigen Abschnitte
  // der Galerie werden ausgeblendet, gemessen wird nur dieser.
  {
    name: "styleguide-rueckmeldung",
    route: "/styleguide",
    widths: [HANDY_WIDTH],
    mock: mockApp,
    open: async (page) => {
      await page.getByTestId("styleguide-feedback").waitFor();
      await page.evaluate(() => {
        let node = document.querySelector('[data-testid="styleguide-feedback"]').closest("section");
        for (let i = 0; i < 2; i++) {
          for (const sibling of node.parentElement.children) if (sibling !== node) sibling.style.display = "none";
          node = node.parentElement;
        }
      });
    },
    // Der Hinweistext der Galerie (`note` in Components/Styleguide/View.fs, `text-text-muted/80`) hat 3,99:1, in
    // jedem Abschnitt der Galerie, nicht nur in diesem. Kann-Sammlung design-system.
    exceptions: [HANDY_WIDTH].map((width) => ({ width, inv: 10, selector: 'p "Am Handy (unter 1024 px) kein Toast.' })),
  },
];

export const stateNamed = (name) => {
  const found = STATES.find((s) => s.name === name);
  if (!found) throw new Error(`kein Zustand ${name}`);
  return found;
};
