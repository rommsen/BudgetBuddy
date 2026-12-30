// scripts/ledger-capture.test.mjs
//
// Wächter für `ledger-at63w`: "Neue Buchung" im Kassenbuch, der eine Happy Path am Handy (412 px, Touch).
// Gemessen am echten, per Vite gestarteten Fable-Client gegen gemockte Antworten (nie die echte
// Entwicklungsdatenbank, nie YNAB): "+ Buchung" öffnet das Sheet, ein Zuletzt-Chip füllt das Formular,
// der Betrag wird ohne Vorzeichen geändert, der erste Aufruf wird abgelehnt und der Grund steht im Bild über den
// Knöpfen, der zweite "Buchung anlegen" schickt die Buchung, die Rückmeldung bietet "Rückgängig". Vorbelegung,
// Sperre und Fehler prüft `src/Tests/LedgerCaptureClientTests.fs` unter .NET, das Layout der Sweep
// (`kassenbuch-erfassen*` in `scripts/layout-states.mjs`).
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

    // Bug (Review ledger-h5d5q): der Grund einer Ablehnung stand am Ende des rollenden Inhalts, am Handy unter dem
    // Bildrand, und keine Leiste nannte ihn. Er steht fest über den Knöpfen.
    const refusal = "Diese Buchung steht schon im Kassenbuch. Für eine weitere das Formular schließen und neu öffnen.";
    await page.route("**/api/LedgerApi/addLedgerBooking", (r) => r.fulfill({ json: { Error: refusal } }), { times: 1 });
    const submit = sheet.getByRole("button", { name: "Buchung anlegen" });
    await submit.tap();
    const reason = page.getByText(refusal);
    await reason.waitFor();
    assert.equal(await reason.count(), 1, "der Grund steht genau einmal da");
    // Die Buchung ist da, „Nicht angelegt“ klänge, als fehle sie (Roman, 2026-12-30).
    assert.equal(await page.getByText("Nicht angelegt").count(), 0, "ohne „Nicht angelegt“");
    const [reasonBox, submitBox] = [await reason.boundingBox(), await submit.boundingBox()];
    assert.ok(
      reasonBox.y >= 0 && reasonBox.y + reasonBox.height <= submitBox.y && submitBox.y + submitBox.height <= 915,
      `der Grund steht im Bild über den Knöpfen: ${JSON.stringify({ reasonBox, submitBox })}`
    );
    await submit.tap();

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
    // ledger-h5d5q: die Id aus dem Formular, unter der der Server nur einmal bucht.
    assert.match(String(request.EntryId), /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/, "Id der Buchung");
  } finally {
    await context.close();
  }
});

// ledger-zhcmq: BB-eigene Konten in „Neue Buchung“. Die Haushaltskasse (im Budget) steht als Übertragsziel hinter den
// gespiegelten Konten, das Depot (außerhalb) nur in der Konto-Auswahl; dort steht im Feld „Kategorie“
// der Text „außerhalb des Budgets“ statt der Auswahl (ledger-hhgab).
// Reihenfolge der Ziele und das Wegfallen eines Ziels prüft
// `LedgerCaptureClientTests.fs` unter .NET; hier bleibt der Weg bis zu den gesendeten Anfragen.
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
    // Kein Ziel zur Wahl: ein Tipp auf den Text öffnet nichts, das Formular bleibt stehen.
    await sheet.getByTestId("capture-target").filter({ hasText: "außerhalb des Budgets" }).tap();
    assert.equal(await sheet.locator('button[data-testid="capture-target"]').count(), 0, "das Feld Kategorie ist kein Knopf");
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

// ledger-p2pgd: „Neue Buchung“ ist angefangen, ein Klick auf eine Zeile fragt nach. Wann gefragt wird und was danach
// offen ist, prüft LedgerCaptureClientTests; hier der Fokus, dass ein Screenreader mit ihm die Frage samt Text vorliest
// (Rolle und Bezüge des Dialogs), und dass der Klick neben den Dialog ankommt.
test("[fokus] Neue Buchung angefangen: die Frage startet auf „Weiter eingeben“ und gibt den Fokus ins Formular zurück", async () => {
  const context = await browser.newContext({ viewport: { width: 1440, height: 900 } });
  try {
    const page = await context.newPage();
    page.setDefaultTimeout(30000);
    await mockCapture(page);
    await page.goto(`http://127.0.0.1:${frontendPort}/#/ledger`, { waitUntil: "load" });
    await waitForPageLoaded(page, "/ledger");
    await page.getByRole("button", { name: "Neue Buchung" }).locator("visible=true").first().click();
    const amount = page.locator('[data-testid="capture-amount"] input');
    await amount.fill("12,50");
    const row = page.getByText("Rewe Markt").locator("visible=true").first();
    const question = page.getByTestId("capture-question");
    const keep = question.getByRole("button", { name: "Weiter eingeben" });
    const focused = async (locator) =>
      page.waitForFunction((el) => document.activeElement === el, await locator.elementHandle(), { timeout: 5000 }).then(
        () => true,
        () => false
      );

    for (const [way, close] of [
      ["Knopf", () => keep.click()],
      ["Esc", () => page.keyboard.press("Escape")],
      ["Klick daneben", () => page.mouse.click(20, 20)],
    ]) {
      await row.click();
      await question.waitFor();
      assert.ok(await focused(keep), `${way}: Fokus auf „Weiter eingeben“`);
      const announced = await question.evaluate((el) => {
        const text = (attribute) => document.getElementById(el.getAttribute(attribute))?.textContent;
        return { role: el.getAttribute("role"), modal: el.getAttribute("aria-modal"), title: text("aria-labelledby"), message: text("aria-describedby") };
      });
      assert.deepEqual(
        announced,
        {
          role: "alertdialog",
          modal: "true",
          title: "Angefangene Buchung verwerfen?",
          message: "Deine Eingaben in „Neue Buchung“ gehen verloren.",
        },
        `${way}: der Dialog nennt Frage und Text`
      );
      await close();
      await question.waitFor({ state: "detached" });
      assert.ok(await focused(amount), `${way}: Fokus wieder im Betrag`);
      assert.equal(await amount.inputValue(), "12,50", `${way}: Eingabe steht`);
    }
  } finally {
    await context.close();
  }
});
