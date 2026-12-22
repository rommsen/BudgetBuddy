// scripts/ledger-split-editor.test.mjs
//
// Wächter für `ledger-pafkp` (ADR 0058, ADR 0006): der Split-Editor im Kassenbuch-Detail. Gemessen
// am echten, per Vite gestarteten Fable-Client gegen gemockte Ledger-Antworten (Muster wie
// `ledger-category-change.test.mjs`, nie die echte Entwicklungsdatenbank): das Feld Split mit dem
// festen Knopf "Aufteilen" bzw. "Ändern", der Editor im Panel (PC; das Sheet am Handy prüft der
// Layout-Sweep, Zustand durchgehen-aufteilen-editor), Rest und Speichern-Sperre, die Auswahl je Zeile, das Übertrag-Ziel, der Toast mit Rückgängig, die
// gesperrten Fälle aus `SplitLockReason` und die Hinweisleiste "Neuanlage offen". Die Fixtures tragen
// `SplitLockReason` nur dort, wo ein Fall gesperrt ist: ihr Fehlen ist der Fall "älterer Server".
//
// Ausführen: node --test scripts/ledger-split-editor.test.mjs
// (Teil von `npm run test:scripts`.)

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer, waitForPageLoaded, pollUntil } from "./screenshot-route.mjs";
import {
  CATEGORY_IDS,
  buildAccountsFixture,
  buildBalancesFixture,
  buildEntryFixture,
  fixtureGuid,
  mockFilterBarApi,
} from "./ledger-filter-bar.mjs";

let frontend;
let frontendPort;
let browser;

const TODAY = new Date().toISOString().slice(0, 10) + "T00:00:00.0000000";

const CAT = {
  lebensmittel: { id: CATEGORY_IDS.lebensmittel, name: "Lebensmittel", group: "Alltag" },
  bahn: { id: CATEGORY_IDS.bahn, name: "Bahn", group: "Mobilität" },
  nebenkosten: { id: CATEGORY_IDS.nebenkosten, name: "Nebenkosten", group: "Wohnen" },
};

/// Veränderlicher Server-Zustand der Mocks.
/// `splits`: die gespeicherten Zeilen, sobald aufgeteilt ist. Nach dem Speichern lädt die Liste nach (ledger-etfe2).
const state = { saveCalls: [], accountCalls: 0, saveResult: null, splits: null };

const eur = (amount) => ({ Amount: amount, Currency: "EUR" });
const toCategory = (cat, amount) => ({
  Target: { ToCategory: [{ YnabCategoryId: cat.id }, cat.name] },
  Amount: eur(amount),
  Memo: null,
});

function entries(accountId) {
  const base = (n, extra) =>
    buildEntryFixture(accountId, n, {
      Date: TODAY,
      NeedsReview: true,
      Amount: eur(-81.9),
      ...extra,
    });
  const plain = { CategoryId: CAT.lebensmittel.id, CategoryName: "Lebensmittel", CategoryGroupName: "Alltag" };
  const uncategorized = { CategoryId: null, CategoryName: null, CategoryGroupName: null };
  return [
    base(1, { Payee: "Bauhaus", ...(state.splits ? { ...uncategorized, Splits: state.splits } : plain) }),
  ];
}


// ledger-pjqs6: der Split-Editor liest die Sicht „Übertragsziele“ (`getTransferTargets`), nur offene Konten im Budget,
// das Ziel einer Zeile ist die Kassenbuch-Konto-Id.
const BARGELD_LEDGER = fixtureGuid(7102);
const transferTargets = () => [
  { AccountId: { LedgerAccountId: fixtureGuid(7101) }, Name: "Tagesgeld", Balance: eur(0), YnabAccountId: { YnabAccountId: fixtureGuid(7001) } },
  { AccountId: { LedgerAccountId: BARGELD_LEDGER }, Name: "Bargeld", Balance: eur(0), YnabAccountId: { YnabAccountId: fixtureGuid(7002) } },
];

async function open(context) {
  const target = await context.newPage();
  target.setDefaultTimeout(30000);
  const accountsFixture = buildAccountsFixture(2);
  const balancesFixture = buildBalancesFixture(accountsFixture.Accounts);
  await target.route("**/api/**", (route) =>
    route.fulfill({ status: 500, contentType: "application/json", body: '{"error":"not mocked in this test"}' })
  );
  await mockFilterBarApi(target, {
    accountsFixture,
    balancesFixture,
    resolveEntries: () => entries(accountsFixture.DefaultAccountId),
  });
  await target.route("**/api/LedgerApi/getEntryHistory", (route) =>
    route.fulfill({ contentType: "application/json", body: "[]" })
  );
  await target.route("**/api/LedgerApi/getPayeeCategorySuggestions", (route) =>
    route.fulfill({ contentType: "application/json", body: "[]" })
  );
  await target.route("**/api/LedgerApi/getTransferTargets", (route) => {
    state.accountCalls += 1;
    route.fulfill({ contentType: "application/json", body: JSON.stringify(transferTargets()) });
  });
  await target.route("**/api/LedgerApi/getLedgerEntry", (route) =>
    route.fulfill({ contentType: "application/json", body: "null" })
  );
  await target.route("**/api/LedgerApi/setEntrySplits", (route) => {
    const [entryId, lines] = route.request().postDataJSON();
    // Beträge reisen als exakter Dezimaltext (ADR 0017): fürs Vergleichen in Zahlen wandeln.
    state.saveCalls.push({
      entryId,
      lines: lines.map((l) => ({ ...l, Amount: { ...l.Amount, Amount: Number(l.Amount.Amount) } })),
    });
    // Eine einzelne Zeile hebt die Aufteilung auf.
    state.splits = lines.length > 1 ? lines : null;
    route.fulfill({
      contentType: "application/json",
      body: JSON.stringify(
        state.saveResult ?? { Ok: { Previous: null, Change: "CategoryChanged" } }
      ),
    });
  });
  await target.goto(`http://127.0.0.1:${frontendPort}/#/ledger`, { waitUntil: "load" });
  await waitForPageLoaded(target, "/ledger");
  return target;
}

function resetState() {
  state.saveCalls.length = 0;
  state.accountCalls = 0;
  state.saveResult = null;
  state.splits = null;
}

before(async () => {
  frontendPort = await getFreePort();
  frontend = await startFrontend(frontendPort, undefined);
  browser = await chromium.launch();
});

after(async () => {
  if (browser) await browser.close();
  await stopServer(frontend, frontendPort);
});

const row = (p, text) => p.locator("table tbody tr", { hasText: text }).first();
const panel = (p) => p.locator('[data-testid="ledger-detail-panel"]');
const splitAction = (scope) => scope.locator('[data-testid="detail-split-action"]');
const line = (scope, i) => scope.locator(`[data-testid="split-line-${i}"]`);
const restOf = (scope) => scope.locator('[data-testid="split-rest"]');
const save = (scope) => scope.getByRole("button", { name: "Speichern", exact: true });

async function openDetail(page, payee) {
  await row(page, payee).locator("td").nth(2).click();
  await panel(page).waitFor();
  await page.waitForFunction((p) => document.querySelector('[data-testid="detail-title"]')?.textContent === p, payee);
}

test("[flow:aufteilen] PC: Aufteilen mit Übertrag über den Picker im Panel: Tastatur, Lage des Popovers, Vorzeichen und Rückgängig am Feld", async () => {
  resetState();
  const context = await browser.newContext({ viewport: { width: 1440, height: 900 } });
  const page = await open(context);
  await openDetail(page, "Bauhaus");
  await splitAction(panel(page)).click();
  await panel(page).locator('[data-testid="split-summary"]').waitFor();
  // ledger-ng110: "Zeile entfernen" ist ein removeIcon mit Namen über aria-label, je Zeile einer.
  const remove = panel(page).getByRole("button", { name: "Zeile entfernen" });
  assert.equal(await remove.count(), 2, "je Zeile ein Knopf Zeile entfernen");
  await panel(page).getByRole("button", { name: "Zeile hinzufügen" }).click();
  await panel(page).locator('[data-testid="split-line-2"]').waitFor();
  await remove.nth(2).click();
  await panel(page).locator('[data-testid="split-line-2"]').waitFor({ state: "detached" });
  await panel(page).locator('[data-testid="split-amount-0"] input').fill("30");

  await panel(page).locator('[data-testid="split-target-1"]').click();
  const picker = panel(page).locator('[data-testid="category-picker-accounts"]');
  await picker.waitFor();
  // Das Popover liegt ganz im Panel.
  const at = await page.evaluate(() => {
    const aside = document.querySelector('[data-testid="ledger-detail-panel"]').getBoundingClientRect();
    const popover = document.querySelector('[data-testid="category-picker-accounts"]').closest(".absolute").getBoundingClientRect();
    return { aL: aside.left, aR: aside.right, l: popover.left, r: popover.right };
  });
  assert.ok(at.l >= at.aL - 0.5 && at.r <= at.aR + 0.5, "Popover liegt im Panel");

  // Die Tastatur erreicht die Konto-Zeile.
  await panel(page).getByPlaceholder("Kategorie oder Konto suchen…").fill("Bar");
  await picker.locator('[data-testid="category-picker-account-row"]', { hasText: "→ Bargeld" }).waitFor();
  await page.keyboard.press("Enter");
  await panel(page).locator('[data-testid="split-target-1"]', { hasText: "→ Bargeld" }).waitFor();

  // Der zugängliche Name von „Rest“ nennt das Ziel der Zeile, sichtbar bleibt „Rest“ (Review zu design-system-bh4kx).
  const restButton = line(panel(page), 1).getByRole("button", { name: "Rest für → Bargeld", exact: true });
  await restButton.click();
  assert.equal((await restOf(panel(page)).textContent()).trim(), "0,00 €");
  await save(panel(page)).click();
  // ledger-p5y9s: „✓ Aufgeteilt in 2 Zeilen“ und „Rückgängig“ unter den Split-Zeilen im Panel, kein Toast.
  const note = panel(page).locator('[data-testid="detail-note"][data-note-field="splits"]');
  await note.getByText("Aufgeteilt in 2 Zeilen", { exact: true }).waitFor();
  // Ein Toast ohne Bezug (nicht gemockte Einstellungen) darf stehen, keiner zur Kategorie oder Aufteilung.
  assert.doesNotMatch(await page.locator(".toast-layer").textContent(), /Kategorie|Aufgeteilt|Aufteilung|Rückgängig/, "kein Toast");
  assert.equal(state.saveCalls.length, 1, "setEntrySplits genau einmal");
  // Diese Prüfung gilt der Form am Draht (Fable.Remoting serialisiert `LedgerAccountId` als `{ LedgerAccountId: … }`).
  // Dass die Wahl im Picker zur Kassenbuch-Id wird, deckt `splitPickerMsg` in `src/Tests/LedgerSplitEditorClientTests.fs`.
  assert.ok(state.saveCalls[0].lines[1].Target.ToTransfer, "zweite Zeile ist ein Übertrag");
  assert.deepEqual(
    state.saveCalls[0].lines[1].Target.ToTransfer[0],
    { LedgerAccountId: BARGELD_LEDGER },
    "das Ziel ist die Kassenbuch-Konto-Id"
  );
  assert.equal(state.saveCalls[0].lines[1].Amount.Amount, -51.9, "Vorzeichen der Buchung");
  assert.match(await row(page, "Bauhaus").textContent(), /2 Split-Zeilen/);

  await note.getByRole("button", { name: "Rückgängig" }).click();
  await pollUntil(() => state.saveCalls.length >= 2);
  assert.deepEqual(state.saveCalls[1].lines, [toCategory(CAT.lebensmittel, -81.9)]);
  await note.waitFor({ state: "detached" });
  assert.doesNotMatch(await page.locator(".toast-layer").textContent(), /Kategorie|Aufgeteilt|Aufteilung|Rückgängig|zurück/, "kein Rücknahme-Toast");
  await context.close();
});


// design-system-bh4kx: beim Speichern waren Betrag und Memo der Split-Zeilen `disabled` und „Speichern“ nahm den Fokus.
// Der Fokus fiel auf `body`, am Handy schloss die Tastatur, nach einer Ablehnung musste man erst wieder ins Feld tippen.
// Jetzt sind die Felder `ReadOnly`, „Speichern“ hält den Fokus (`KeepsFocus`) und dreht (`IsBusy`).
test("[fokus] Handy (412): Tipp auf Speichern bei zurückgehaltener Antwort lässt den Fokus im Betragsfeld, auch nach der Ablehnung", async () => {
  resetState();
  const context = await browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
  const page = await open(context);
  let release;
  const held = new Promise((resolve) => (release = resolve));
  await page.route("**/api/LedgerApi/setEntrySplits", async (route) => {
    await held;
    await route.fulfill({ contentType: "application/json", body: JSON.stringify({ Error: "Datenbankfehler" }) });
  });
  await page.getByText("Bauhaus", { exact: true }).first().tap();
  const sheet = page.locator(".bottom-sheet.active").first();
  await splitAction(sheet).tap();
  await sheet.locator('[data-testid="split-summary"]').waitFor();
  await sheet.getByRole("button", { name: "Zeile entfernen" }).nth(1).tap();
  await line(sheet, 1).waitFor({ state: "detached" });
  const amount = sheet.locator('[data-testid="split-amount-0"] input');
  await amount.tap();
  await sheet.locator('[data-testid="split-rest-button-0"]').tap();
  const amountActive = () =>
    page.evaluate(() => document.activeElement?.matches('[data-testid="split-amount-0"] input') ?? false);
  assert.ok(await amountActive(), "Vorbedingung: „Rest“ lässt den Fokus im Betragsfeld");

  const request = page.waitForRequest("**/api/LedgerApi/setEntrySplits");
  await save(sheet).tap();
  await request;
  await sheet.getByRole("button", { name: "Speichern", exact: true }).and(page.locator('[aria-busy="true"]')).waitFor();
  assert.ok(await amountActive(), "der Fokus bleibt im Betragsfeld, solange die Antwort aussteht");

  release();
  await page.locator('.bottom-sheet.active [data-testid="split-save-error"]').waitFor();
  assert.ok(await amountActive(), "der Fokus bleibt im Betragsfeld nach der Ablehnung");
  await page.keyboard.type("1");
  assert.match(await amount.inputValue(), /1$/, "man tippt ohne neuen Tipp weiter");
  await context.close();
});
