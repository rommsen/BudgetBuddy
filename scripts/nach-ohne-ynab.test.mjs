// scripts/nach-ohne-ynab.test.mjs
//
// ynab-sync-hvgyk: nach dem Umschalten auf „ohne YNAB“ (`WithoutYnabSince` gesetzt) steht auf keiner Seite mehr
// „YNAB“, außer „Ohne YNAB seit …“ in der Karte „Konten“. Welcher Text an welcher Stelle steht, prüfen die reinen
// Funktionen in `src/Tests/WithoutYnabSurfaceTests.fs` je Schalterstand; hier bleibt der eine Gang durch die Seiten im
// echten Fable-Kompilat: Übersicht, Kassenbuch (Liste, Detail, Sheet „Betrag“), Budget (Monat, Menü, Historie,
// Kategorien-Sheet), Abruf-Karte und Einstellungen. Die Fixtures tragen keine Historie und nichts, was nur vor dem
// Umschalten entstehen kann (wartet auf YNAB, Fehlschläge, Herkunft aus YNAB): diese Texte bleiben bewusst stehen
// (Gruppe 1 und 2 der Task).
//
// Ausführen: node --test scripts/nach-ohne-ynab.test.mjs
// (Teil von `npm run test:scripts`.)

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer } from "./screenshot-route.mjs";
import { buildAccountsFixture, buildBalancesFixture, buildCategoriesFixture, buildEntryFixture, fixtureGuid } from "./ledger-filter-bar.mjs";
import { berlinToday } from "./ledger-capture-fixture.mjs";

const eur = (amount) => ({ Amount: amount, Currency: "EUR" });
const guid = (n) => `00000000-0000-0000-0000-${String(n).padStart(12, "0")}`;
const json = (body) => ({ contentType: "application/json", body: JSON.stringify(body) });

const IMPORT_ACCOUNT = fixtureGuid(7001);
const CASH_ACCOUNT = fixtureGuid(7002);
const settings = {
  Comdirect: { HasClientId: true, HasClientSecret: true, HasUsername: true, HasPassword: true, AccountId: "kuenstliches-konto" },
  Ynab: { HasToken: true, DefaultBudgetId: { YnabBudgetId: "fake-budget-id" }, DefaultAccountId: { YnabAccountId: IMPORT_ACCOUNT }, QuickAddAccountId: { YnabAccountId: CASH_ACCOUNT } },
  Sync: { DaysToFetch: 14, AutoFetchEnabled: true, AutoFetchIntervalMinutes: 360 },
  WithoutYnabSince: "2027-02-02T08:00:00.0000000Z",
  Ing: { HasUser: false, HasPin: false, Accounts: [], LoginBlock: null, SidecarConfigured: false },
};

const accounts = buildAccountsFixture(2);
const today = berlinToday();
// Buchungen, wie der Server sie nach dem Umschalten liefert: in BB entschieden oder importiert, nichts wartet auf YNAB.
const entries = Array.from({ length: 6 }, (_, n) =>
  buildEntryFixture(accounts.DefaultAccountId, n, {
    Date: today,
    Payee: n === 0 ? "Bauhaus" : `Markt ${n}`,
    Origin: n % 2 === 0 ? "ImportedFromComdirect" : "AddedViaQuickAdd",
    LinkedToYnab: false,
    AwaitsYnab: false,
    CategoryId: buildCategoriesFixture()[0].Id.YnabCategoryId,
    CategoryName: "Lebensmittel",
  })
);
const entriesPage = { Entries: entries, TotalCount: entries.length, TotalAmount: eur(-75), DeletedCount: 0, NeedsReviewCount: 0, AskLenaCount: 0, WithoutCategoryCount: 0 };

const CURRENT = "2026-12-01";
const category = (n, name) => ({
  Id: guid(n), Name: name, Assigned: eur(100), Activity: eur(-40), Available: eur(60),
  Underfunded: null, Target: null, Pause: null, OpenWriteBack: null, CarryoverInYnab: null, ActivityInYnab: null,
});
const budgetMonth = (key) => ({
  Month: key, ToBeBudgeted: eur(250), CopiedAt: null, ToBeBudgetedInYnab: null, MonthOverspent: null, PreviousMonthOverspent: null, MonthOverspentParts: null, PreviousMonthOverspentParts: null,
  Groups: [{ Name: "Alltag", Categories: [category(1, "Essen"), category(2, "Kleidung")] }],
});
const categoryGroups = [
  { Id: guid(901), Name: "Alltag", Active: true, Categories: [{ Id: guid(1), Name: "Essen", Active: true }, { Id: guid(2), Name: "Kleidung", Active: true }] },
];
const syncSession = {
  Id: { SyncSessionId: "00000000-0000-4000-8000-0000000a5a01" },
  StartedAt: today,
  CompletedAt: today,
  Status: "Completed",
  Trigger: "Manual",
  Counts: { NewEntries: 3, ByRule: 1, ByOrderId: 0, WithoutCategory: 1, SafeDuplicatesSkipped: 0, Held: 1, NotInYnab: 0, FutureDated: 0, VanishedKeys: 0 },
  Banks: [{ Bank: "Ing", Outcome: { BankSkipped: "NotSetUp" } }],
};

async function mockAll(page, calls) {
  await page.route("**/api/**", (route) => {
    calls.unmocked.push(new URL(route.request().url()).pathname);
    route.fulfill({ status: 500, contentType: "application/json", body: '{"error":"not mocked"}' });
  });
  const routes = {
    "SettingsApi/getSettings": settings,
    "SettingsApi/getLenaFlagSettings": { SavedColor: "Purple", SuggestedColor: null },
    "SyncApi/getBankConnectionStatus": "BankConnected",
    "SyncApi/getCurrentSession": null,
    "SyncApi/getSyncHistory": [],
    "SyncApi/startSync": { Ok: { Fetched: syncSession } },
    "BudgetApi/getPinnedCategories": { Ok: [] },
    "BudgetApi/syncBudgetMonth": { Ok: "MonthUnchanged" },
    "BudgetApi/getTargetCheck": { Ok: { Month: CURRENT, Today: "2026-12-12", Categories: [] } },
    "BudgetApi/getBudgetFrame": { Ok: { CurrentMonth: CURRENT, Months: ["2026-11-01", CURRENT], CategoryOrder: [guid(1), guid(2)], MonthStartHidden: [] } },
    "BudgetApi/getRecentMoveCategories": { Ok: [] },
    "BudgetApi/getBudgetHistory": { Ok: [] },
    "CategoryApi/getCategoryGroups": { Ok: categoryGroups },
    // factsheets-pqk6h: die Karte „Personen“ der Einstellungen liest Personen und Lesemodell der Steckbriefe.
    "FactsheetApi/getPersons": { Ok: [{ Id: guid(951), Name: "Erika Beispiel", Position: 1 }] },
    "FactsheetApi/getFactsheetOverview": { Ok: { Factsheets: [], CategoriesWithoutFactsheet: [], NoFactsheetNeeded: [] } },
    "YnabApi/getCategories": { Ok: buildCategoriesFixture() },
    "LedgerApi/getLedgerAccounts": accounts,
    "LedgerApi/getLedgerAccountBalances": buildBalancesFixture(accounts.Accounts),
    "LedgerApi/getBankComparison": [],
    "LedgerApi/getLedgerMonthFlow": { Ok: { Inflow: eur(0), Outflow: eur(0) } },
    // Ein alter Stand: ohne YNAB stößt er keinen Spiegel-Lauf an (`mirrorYnabBudget` zählt unten mit).
    "LedgerApi/getLastMirrorRun": { RanAt: "2027-02-01T08:00:00.0000000Z", Outcome: { MirrorRunSucceeded: { NewEntries: 0, ChangedEntries: 0, DeletedEntries: 0, ServerKnowledge: 1 } } },
    "LedgerApi/getLedgerEntriesPage": entriesPage,
    "LedgerApi/getLedgerPayeeSuggestions": [],
    "LedgerApi/getEntriesNotInYnab": [],
    "LedgerApi/getEntryHistory": [],
    "LedgerApi/getLedgerEntry": null,
    "LedgerApi/getPayeeCategorySuggestions": [],
    "LedgerApi/getBudgetAccounts": {
      Ok: [
        { Id: { YnabAccountId: IMPORT_ACCOUNT }, Name: "Girokonto", Balance: eur(1200), OnBudget: true, Closed: false },
        { Id: { YnabAccountId: CASH_ACCOUNT }, Name: "Bargeld", Balance: eur(80), OnBudget: true, Closed: false },
      ],
    },
    "RulesApi/ruleCategoryFor": null,
  };
  for (const [path, body] of Object.entries(routes)) await page.route(`**/api/${path}`, (r) => r.fulfill(json(body)));
  await page.route("**/api/BudgetApi/getBudgetMonth", (r) => {
    const [key] = JSON.parse(r.request().postData() ?? "[]");
    return r.fulfill(json({ Ok: budgetMonth(key) }));
  });
  await page.route("**/api/LedgerApi/mirrorYnabBudget", (r) => {
    calls.mirror += 1;
    r.fulfill(json({ Error: "BB läuft ohne YNAB." }));
  });
  await page.route("**/api/YnabApi/setQuickAddAccount", (r) => {
    calls.quickAdd.push(r.request().postDataJSON());
    r.fulfill(json({ Ok: null }));
  });
}

/// Der sichtbare Text der Seite enthält kein „YNAB“, außer „Ohne YNAB seit“.
async function expectNoYnab(page, where) {
  const text = await page.evaluate(() => document.body.innerText);
  const rest = text.replaceAll("Ohne YNAB seit", "");
  const at = rest.indexOf("YNAB");
  assert.equal(at, -1, `${where}: „YNAB“ in „${rest.slice(Math.max(0, at - 60), at + 60)}“`);
}

let frontend, port, browser;
before(async () => {
  port = await getFreePort();
  frontend = await startFrontend(port, undefined);
  browser = await chromium.launch();
});
after(async () => {
  await browser?.close();
  await stopServer(frontend);
});

test("[flow:nach-ohne-ynab] Nach dem Umschalten steht auf keiner Seite YNAB, die Konten bleiben änderbar", async () => {
  const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
  page.setDefaultTimeout(30000);
  const calls = { unmocked: [], mirror: 0, quickAdd: [] };
  await mockAll(page, calls);

  // Übersicht und Abruf-Karte: ein unsicheres Duplikat „wartet auf dich“.
  await page.goto(`http://localhost:${port}/#/`);
  await page.locator('[data-testid="overview-month"]').waitFor();
  await page.getByText("Bauhaus", { exact: true }).first().waitFor();
  await expectNoYnab(page, "Übersicht");
  await page.getByRole("button", { name: "Abrufen" }).locator("visible=true").first().click();
  await page.locator('[data-testid="fetch-done"]').getByText("1 vielleicht doppelt, wartet auf dich.", { exact: false }).waitFor();
  await expectNoYnab(page, "Abruf-Karte");
  await page.getByRole("button", { name: "Später" }).click();

  // Kassenbuch: Liste, Detail, Sheet „Betrag“.
  await page.goto(`http://localhost:${port}/#/ledger`);
  const row = page.locator("table tbody tr", { hasText: "Bauhaus" }).locator("visible=true").first();
  await row.waitFor();
  await expectNoYnab(page, "Kassenbuch");
  await row.locator("td").nth(2).click();
  const panel = page.locator('[data-testid="ledger-detail-panel"]');
  await panel.waitFor();
  await expectNoYnab(page, "Kassenbuch-Detail");
  await panel.locator('[data-testid="detail-amount-edit"]').click();
  await page.locator('[data-testid="amount-form"]').getByText("Bei einer importierten Buchung bleibt die Bank-Referenz erhalten.").waitFor();
  await expectNoYnab(page, "Sheet Betrag");
  await page.keyboard.press("Escape");
  await page.locator('[data-testid="amount-form"]').waitFor({ state: "detached" });

  // Budget: Monat und Knopf Kategorien, Historie, Kategorien mit offenem Formular.
  await page.goto(`http://localhost:${port}/#/budget`);
  await page.locator('[data-testid="budget-to-be-budgeted"]').waitFor();
  await expectNoYnab(page, "Budget");
  // budgeting-px4n7: ohne YNAB steht statt des Menüs ⋮ der Knopf „Kategorien verwalten“ im Kopf.
  const manageCategories = page.getByRole("button", { name: "Kategorien verwalten" });
  await manageCategories.waitFor();
  assert.equal(await page.getByRole("button", { name: "Weitere Aktionen" }).count(), 0, "Budget: ohne YNAB kein Menü ⋮");
  await manageCategories.click();
  await page.locator('[data-testid="categories-row"]').filter({ hasText: "Essen" }).first().waitFor();
  await expectNoYnab(page, "Kategorien über den Knopf");
  await page.goto(`http://localhost:${port}/#/budget/history`);
  await page.locator('[data-testid="general-history-empty"]').waitFor();
  await expectNoYnab(page, "Budget-Historie");
  await page.locator('[data-testid="general-history-filter-field"]').click();
  await page.locator('[data-testid="general-history-filter-options"]:visible button').first().waitFor();
  await expectNoYnab(page, "Auswahl Historie zeigen");
  await page.keyboard.press("Escape");
  await page.goto(`http://localhost:${port}/#/budget/categories`);
  await page.locator('[data-testid="categories-row"]').filter({ hasText: "Essen" }).click();
  await page.locator('[data-testid="categories-form"]:visible').first().waitFor();
  await expectNoYnab(page, "Kategorien-Formular");

  // Einstellungen: Karte „Konten“, das Konto für Neue Buchung lässt sich ändern.
  await page.goto(`http://localhost:${port}/#/settings`);
  const card = page.locator('[data-testid="settings-accounts-card"]');
  await card.getByText("Ohne YNAB seit 02.02.2027", { exact: true }).waitFor();
  // Die Felder stehen in der Folge Import-Konto, Konto für Neue Buchung.
  await card.getByText("Konto für Neue Buchung", { exact: true }).waitFor();
  const quickAddSelect = card.locator("select").nth(1);
  await expectNoYnab(page, "Einstellungen");
  assert.equal(await quickAddSelect.inputValue(), CASH_ACCOUNT, "gespeichertes Konto vorgewählt");
  await quickAddSelect.selectOption(IMPORT_ACCOUNT);
  await page.waitForFunction(() => document.body.innerText.includes("Gespeichert"));
  assert.deepEqual(calls.quickAdd, [[{ YnabAccountId: IMPORT_ACCOUNT }]], "Fable.Remoting schickt die gewählte Konto-Id");

  assert.equal(calls.mirror, 0, "kein Spiegel-Lauf ohne YNAB");
  assert.deepEqual([...new Set(calls.unmocked)], [], "jeder Aufruf ist gemockt");
  await page.close();
});
