// scripts/ledger-capture.test.mjs
//
// Wächter für `ledger-at63w`: "Neue Buchung" im Kassenbuch, der eine Happy Path am Handy (412 px, Touch).
// Gemessen am echten, per Vite gestarteten Fable-Client gegen gemockte Antworten (nie die echte
// Entwicklungsdatenbank, nie YNAB): "+ Buchung" öffnet das Sheet, ein Zuletzt-Chip füllt das Formular,
// der Betrag wird ohne Vorzeichen geändert, "Buchung anlegen" schickt die Buchung, die Rückmeldung
// bietet "Rückgängig". Vorbelegung, Sperre und Fehler prüft `src/Tests/LedgerCaptureClientTests.fs`
// unter .NET, das Layout der Sweep (`kassenbuch-erfassen*` in `scripts/layout-states.mjs`).
//
// Ausführen: node --test scripts/ledger-capture.test.mjs
// (Teil von `npm run test:scripts`.)

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, pollUntil, startFrontend, stopServer, waitForPageLoaded } from "./screenshot-route.mjs";
import { mockCapture } from "./ledger-capture-fixture.mjs";

let frontend;
let frontendPort;
let browser;

before(async () => {
  frontendPort = await getFreePort();
  frontend = await startFrontend(frontendPort, undefined);
  browser = await chromium.launch();
});

after(async () => {
  if (browser) await browser.close();
  await stopServer(frontend, frontendPort);
});

test("[flow:buchung-erfassen] Handy: ein Zuletzt-Chip füllt das Formular, Buchung anlegen bucht auf Bar, die Rückmeldung bietet Rückgängig", async () => {
  const context = await browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
  try {
    const page = await context.newPage();
    page.setDefaultTimeout(30000);
    const calls = await mockCapture(page);
    await page.goto(`http://127.0.0.1:${frontendPort}/#/ledger`, { waitUntil: "load" });
    await waitForPageLoaded(page, "/ledger");

    await page.getByTestId("ledger-capture-fab").tap();
    const sheet = page.locator(".bottom-sheet.active", { hasText: "Neue Buchung" });
    await sheet.locator('[data-testid="capture-recent"]').waitFor();

    // ledger-ea70s: ohne Kontofilter ist das Quick-Add-Konto (Bar) vorbelegt; die Regel prüft LedgerCaptureClientTests.
    await sheet.locator('[data-testid="capture-account"]', { hasText: "Bar" }).waitFor();
    // ledger-sre0f: nur die Chips des gewählten Kontos; „Tankstelle“ gehört zu Tagesgeld.
    assert.equal(await sheet.getByRole("button", { name: "Tankstelle · 60,00" }).count(), 0, "kein Chip eines anderen Kontos");
    await sheet.getByRole("button", { name: "Bäckerei Lange · 8,60" }).tap();
    const amount = sheet.locator('[data-testid="capture-amount"] input');
    await amount.fill("9,20");
    await sheet.getByRole("button", { name: "Buchung anlegen" }).tap();

    // Regel R3 (design-system-gkded): am Handy steht die Rückmeldung in der Leiste, Aktion und Detail getrennt, kein
    // Toast. ledger-gwr9j: „✓ Angelegt“, darunter „Payee · Betrag“, „· Konto“, weil die Buchung nicht im gezeigten Konto liegt.
    const bar = page.getByTestId("feedback-bar");
    await bar.getByTestId("feedback-action").filter({ hasText: /^Angelegt$/ }).waitFor();
    await bar.getByTestId("feedback-detail").filter({ hasText: /^Bäckerei Lange · -9,20 € · Bar$/ }).waitFor();
    await bar.locator('[data-feedback-action="true"]', { hasText: "Rückgängig" }).waitFor();
    assert.equal(await page.locator(".toast-layer").filter({ visible: true }).count(), 0, "kein Toast am Handy");
    assert.equal(calls.add.length, 1, "genau ein Aufruf");
    const [request] = calls.add[0];
    // Fable.Remoting schickt `decimal` als Text.
    assert.equal(String(request.Amount), "9.2", "Betrag ohne Vorzeichen");
    assert.equal(request.IsOutflow, true, "Ausgabe");
    assert.equal(request.PayeeName, "Bäckerei Lange", "Payee aus dem Chip");
    assert.deepEqual(request.Target, { BookOnCategory: { YnabCategoryId: calls.categoryId } }, "Kategorie aus dem Chip");
    assert.equal(request.AccountId, calls.barId, "Konto aus dem Chip");
    assert.equal(request.Memo, "Brötchen", "Memo aus dem Chip");
  } finally {
    await context.close();
  }
});

// ledger-zhcmq: BB-eigene Konten in „Neue Buchung“. Die Haushaltskasse (im Budget) steht als Übertragsziel hinter den
// gespiegelten Konten, das Depot (außerhalb) nur in der Konto-Auswahl; dort bietet der Ziel-Picker keinen Übertrag an.
// Reihenfolge, Ausschlüsse und das Wegfallen eines Ziels prüft `LedgerCaptureClientTests.fs` unter .NET.
// Nach einer Wahl im Sheet schluckt das Formular 350 ms lang den nächsten Klick (ADR 0005, `Viewport.swallowNextClick`).
// Ein Tipp auf den Titel des Sheets, der nichts bewirkt, nimmt die Sperre weg, statt ihre Dauer abzuwarten (wie
// `afterPicker` in move-money.test.mjs).
const afterChoice = (page) => page.locator(".bottom-sheet.active").getByText("Neue Buchung", { exact: true }).tap();
test("[flow:uebertrag-bb-konto] Handy: Übertrag auf ein BB-eigenes Konto anlegen, auf dem Depot ohne Übertrag eine Buchung ohne Ziel", async () => {
  const context = await browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
  try {
    const page = await context.newPage();
    page.setDefaultTimeout(30000);
    const calls = await mockCapture(page);
    await page.goto(`http://127.0.0.1:${frontendPort}/#/ledger`, { waitUntil: "load" });
    await waitForPageLoaded(page, "/ledger");
    const sheet = page.locator(".bottom-sheet.active");

    await page.getByTestId("ledger-capture-fab").tap();
    await sheet.locator('[data-testid="capture-account"]', { hasText: "Bar" }).waitFor();
    await sheet.getByTestId("capture-target").tap();
    const rows = sheet.locator('[data-testid="category-picker-accounts"] [data-testid="category-picker-account-row"]');
    await rows.filter({ hasText: "→ Haushaltskasse" }).waitFor();
    assert.deepEqual(
      await rows.allInnerTexts().then((texts) => texts.map((t) => t.trim().split("\n")[0])),
      ["→ Girokonto", "→ Tagesgeld ING", "→ Haushaltskasse"],
      "das BB-eigene Konto hinter den gespiegelten, das Depot fehlt"
    );
    await rows.filter({ hasText: "→ Haushaltskasse" }).tap();
    await sheet.getByTestId("capture-target").filter({ hasText: "Übertrag → Haushaltskasse" }).waitFor();
    await afterChoice(page);
    await sheet.locator('[data-testid="capture-amount"] input').fill("50");
    await sheet.getByRole("button", { name: "Buchung anlegen" }).tap();
    await page.getByTestId("feedback-bar").getByTestId("feedback-action").filter({ hasText: /^Angelegt$/ }).waitFor();
    assert.equal(calls.add.length, 1, "ein Aufruf");
    const [transfer] = calls.add[0];
    assert.equal(transfer.AccountId, calls.barId, "von Bar");
    assert.deepEqual(transfer.Target, { BookAsTransfer: { LedgerAccountId: calls.haushaltId } }, "Übertrag auf die Haushaltskasse");

    await page.getByTestId("ledger-capture-fab").tap();
    await sheet.getByTestId("capture-account").tap();
    const accounts = sheet.locator('[data-testid="capture-account-list"]');
    await accounts.getByText("Depot").waitFor();
    await accounts.getByText("Depot").tap();
    await sheet.locator('[data-testid="capture-account"]', { hasText: "Depot" }).waitFor();
    await afterChoice(page);
    await sheet.getByTestId("capture-target").tap();
    await sheet.getByText("Ohne Kategorie").waitFor();
    assert.equal(await sheet.locator('[data-testid="category-picker-accounts"]').count(), 0, "kein Abschnitt Übertrag auf Konto");
    await sheet.getByText("Ohne Kategorie").tap();
    await sheet.getByTestId("capture-account").waitFor();
    await afterChoice(page);
    await sheet.getByRole("button", { name: "Einnahme" }).tap();
    await sheet.locator('[data-testid="capture-amount"] input').fill("1000");
    await sheet.getByRole("button", { name: "Buchung anlegen" }).tap();
    // Die Rückmeldung des ersten Aufrufs kann noch stehen: auf den zweiten Aufruf selbst warten.
    await pollUntil(() => calls.add.length >= 2, 10000);
    assert.equal(calls.add.length, 2, "zweiter Aufruf");
    const [opening] = calls.add[1];
    assert.equal(opening.AccountId, calls.depotId, "auf dem Depot");
    assert.equal(opening.Target, null, "ohne Ziel");
    assert.equal(opening.IsOutflow, false, "Einnahme");
  } finally {
    await context.close();
  }
});

// ledger-ea70s: wie vorher Quick Add steht am PC der Fokus beim Öffnen im Betrag, am Handy nicht (die Tastatur verdeckte
// sonst Zuletzt und Konto). Nur der Browser kennt den Fokus (`autoFocus` beim Einhängen).
test("[fokus] Neue Buchung: am PC Fokus im Betrag, am Handy kein Autofokus", async () => {
  const amountFocused = (page) =>
    page.evaluate(() => document.activeElement === document.querySelector('[data-testid="capture-amount"] input'));
  {
    const context = await browser.newContext({ viewport: { width: 1440, height: 900 } });
    try {
      const page = await context.newPage();
      page.setDefaultTimeout(30000);
      await mockCapture(page);
      await page.goto(`http://127.0.0.1:${frontendPort}/#/ledger`, { waitUntil: "load" });
      await waitForPageLoaded(page, "/ledger");
      await page.getByRole("button", { name: "Neue Buchung" }).locator("visible=true").first().click();
      await page.locator('[data-testid="capture-amount"] input').waitFor();
      await page.waitForFunction(
        () => document.activeElement === document.querySelector('[data-testid="capture-amount"] input')
      );
    } finally {
      await context.close();
    }
  }
  {
    const context = await browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
    try {
      const page = await context.newPage();
      page.setDefaultTimeout(30000);
      await mockCapture(page);
      await page.goto(`http://127.0.0.1:${frontendPort}/#/ledger`, { waitUntil: "load" });
      await waitForPageLoaded(page, "/ledger");
      await page.getByTestId("ledger-capture-fab").tap();
      await page.locator('.bottom-sheet.active [data-testid="capture-amount"] input').waitFor();
      assert.equal(await amountFocused(page), false, "am Handy kein Autofokus");
    } finally {
      await context.close();
    }
  }
});
