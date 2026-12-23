// scripts/durchgehen.test.mjs
//
// ledger-v6s7c: Durchgehen Karte für Karte. Im Browser steht nur, was nur der Browser zeigt:
//   * der eine Happy Path am Handy (412 px, Touch): ein Duplikat verwerfen, ohne Kategorie nach rechts wischen (die
//     Karte bleibt, die Zeile unter dem Knopf sagt es), eine Kategorie wählen, per Wisch bestätigen, bei „Alles geprüft“
//     ankommen. Der Wisch läuft über echte Touch-Ereignisse (CDP), die auch Pointer-Ereignisse erzeugen;
//   * am Handy die Seite ohne Scrollen, langer Inhalt scrollt in der Karte, die Zeile unter dem Knopf mit fester Höhe
//     (ledger-s2cg3);
//   * die Tasten am PC im echten DOM: K öffnet den Picker, Esc schließt erst ihn, Enter passt, L fragt Lena, S geht
//     weiter, Esc führt zurück zur Übersicht;
//   * Taste A öffnet das Detail mit dem Split-Editor, Esc schließt je eine Stufe (ledger-cyd1t);
//   * „Fragen an dich“ (ledger-g6jy5): der Happy Path am Handy, die Höhe der Seite an jeder Breite, der Fokus im Memo;
//   * Datum und Betrag des Treffers auf der Duplikat-Karte im Fable-Kompilat (die Aussage aus dem in d0fey
//     entfernten `scripts/import-pruefen-duplikat-details.test.mjs`).
// Reihenfolge, Sperren, Toasts und die Folge der Karten prüfen die .NET-Tests (`LedgerReviewClientTests.fs`), das
// Layout der Sweep (Zustände `durchgehen-*` in `layout-states.mjs`).
//
// Ausführen: npm run test:scripts -- scripts/durchgehen.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer } from "./screenshot-route.mjs";
import { mockQuestions, mockReview, REVIEW_QUEUE, stateNamed } from "./layout-states.mjs";
import { settle } from "./layout-invariants.mjs";
import { LENA_ID, rememberUser } from "./user-fixture.mjs";

let frontend;
let port;
let browser;

before(async () => {
  port = await getFreePort();
  frontend = await startFrontend(port);
  browser = await chromium.launch();
});
after(async () => {
  if (browser) await browser.close();
  await stopServer(frontend, port);
});

const json = (route, body) => route.fulfill({ contentType: "application/json", body: JSON.stringify(body) });
const unmocked = (page) => page.route("**/api/**", (r) => r.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht gemockt"}' }));

/// Ein Wisch mit dem Finger über die Mitte des Elements, `dx` Pixel weit, in kleinen Schritten. Der Finger bleibt
/// liegen; `release()` hebt ihn.
async function touchHold(page, locator, dx) {
  const box = await locator.boundingBox();
  const cdp = await page.context().newCDPSession(page);
  const y = box.y + box.height / 2;
  const x0 = box.x + box.width / 2 - dx / 2;
  const point = (x) => [{ x, y, id: 1 }];
  await cdp.send("Input.dispatchTouchEvent", { type: "touchStart", touchPoints: point(x0) });
  for (let i = 1; i <= 8; i++) {
    await cdp.send("Input.dispatchTouchEvent", { type: "touchMove", touchPoints: point(x0 + (dx * i) / 8) });
  }
  return async () => {
    await cdp.send("Input.dispatchTouchEvent", { type: "touchEnd", touchPoints: [] });
    await cdp.detach();
  };
}

/// Ein ganzer Wisch: hinlegen, ziehen, loslassen.
async function swipe(page, locator, dx) {
  await (await touchHold(page, locator, dx))();
}

test("[flow:durchgehen] Am Handy ein Duplikat verwerfen, ohne Kategorie nach rechts wischen, eine Kategorie wählen, per Wisch bestätigen und bei Alles geprüft ankommen", async () => {
  const context = await browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  try {
    await unmocked(page);
    await stateNamed("uebersicht").mock(page);
    const state = await mockReview(page, [REVIEW_QUEUE.held, REVIEW_QUEUE.open]);
    await page.route("**/api/LedgerApi/getLedgerEntriesPage", (r) =>
      json(r, { Entries: [], TotalCount: 0, TotalAmount: { Amount: 0, Currency: "EUR" }, DeletedCount: 0, NeedsReviewCount: 2, QuestionCounts: [], WithoutCategoryCount: 0 })
    );

    await page.goto(`http://127.0.0.1:${port}/#/`, { waitUntil: "load" });
    await page.locator('[data-testid="overview-todo-first"]').getByRole("button", { name: "Jetzt durchgehen" }).tap();
    await page.waitForURL(/#\/review$/);

    // 1 von 2: das Duplikat verwerfen.
    await page.locator('[data-testid="review-duplicate-card"]').waitFor();
    await page.getByRole("button", { name: "Ist doppelt, verwerfen" }).tap();

    // 2 von 2: ohne Kategorie ist „Passt“ gesperrt. Ein Wisch nach rechts lässt die Karte stehen, die Zeile unter dem
    // Knopf sagt es, solange der Finger liegt (ledger-s2cg3, kein Toast).
    const card = page.locator('[data-testid="review-card"]');
    const foot = page.locator('[data-testid="review-foot"]');
    await card.getByText("Markt ohne Kategorie").waitFor();
    await page.getByRole("button", { name: "Erst Kategorie wählen" }).waitFor();
    // Der Wisch beginnt auf dem Feld „Kategorie“ und öffnet es nicht.
    const release = await touchHold(page, page.locator('[data-testid="review-category"]'), 200);
    await foot.getByText("Erst Kategorie wählen").waitFor();
    await release();
    // Nach dem Finger steht wieder die letzte Aktion in der Zeile (ledger-pz5wv).
    await foot.getByText("Verworfen", { exact: true }).waitFor();
    await card.getByText("Markt ohne Kategorie").waitFor();
    assert.equal(await page.getByText("Erst eine Kategorie wählen").count(), 0, "kein Toast");
    assert.equal(await page.locator(".bottom-sheet.active").count(), 0, "der Wisch öffnete das Feld nicht");
    // Die Kategorie kommt aus dem Sheet.
    await page.locator('[data-testid="review-category"]').tap();
    const sheet = page.locator(".bottom-sheet.active").first();
    await sheet.getByText("Lebensmittel", { exact: true }).first().tap();
    await page.getByRole("button", { name: "Passt, weiter" }).waitFor();
    // Bestätigt am Feld mit „Rückgängig“, ohne Meldung in der Leiste (ledger-mf2bg).
    const fieldNote = card.locator('[data-testid="review-field-note"]');
    await fieldNote.getByText("Lebensmittel", { exact: false }).waitFor();
    await fieldNote.getByRole("button", { name: "Rückgängig" }).waitFor();
    const barsAfterCategory = await page.locator('[data-testid="feedback-bar"]').filter({ visible: true }).allInnerTexts();
    assert.ok(!barsAfterCategory.some((t) => /Kategorie|Lebensmittel/.test(t)), `keine Meldung zur Kategorie in der Leiste: ${barsAfterCategory.join(" | ")}`);

    // Wisch nach rechts: Prüfvermerk, danach die Endansicht.
    await swipe(page, card, 200);
    const end = page.locator('[data-testid="review-end"]');
    await end.getByText("Alles geprüft").waitFor();

    // Prüfvermerk und Kategorie der Karte melden sich nicht in der Meldungsleiste (ledger-mf2bg).
    const bars = await page.locator('[data-testid="feedback-bar"]').filter({ visible: true }).allInnerTexts();
    assert.ok(!bars.some((t) => /Passt|geprüft|Rückgängig nicht|Kategorie/.test(t)), `keine Meldung zu Passt oder Kategorie in der Leiste: ${bars.join(" | ")}`);
    assert.deepEqual(
      state.calls.map((c) => c.endpoint),
      ["discardDuplicateEntry", "setEntryCategory", "setReviewMark"],
      "verwerfen, Kategorie, Prüfvermerk"
    );
  } finally {
    await context.close();
  }
});

// ledger-s2cg3: Die Seite passt am Handy ohne Scrollen, die Karte nimmt den Rest, langer Inhalt scrollt in ihr. Die Zeile
// unter dem Hauptknopf hat eine feste Höhe: mit Hinweis, mit „Erst Kategorie wählen“ und mit der letzten Aktion unter der
// Duplikat-Karte (ledger-pz5wv)
// stehen Knöpfe und Zeile an derselben Stelle.
test("[layout] Am Handy scrollt das Durchgehen nicht, langer Inhalt scrollt in der Karte, und die Zeile unter dem Knopf lässt die Knöpfe nicht springen", async () => {
  const longMemo = { ...REVIEW_QUEUE.amazon, Memo: "Wocheneinkauf fürs Grillfest am Samstag, dazu Getränke und Kohle. ".repeat(12) };
  for (const width of [412, 320]) {
    const context = await browser.newContext({ viewport: { width, height: 844 }, hasTouch: true, isMobile: true });
    const page = await context.newPage();
    page.setDefaultTimeout(20000);
    try {
      await unmocked(page);
      await mockReview(page, [longMemo]);
      await page.goto(`http://127.0.0.1:${port}/#/review`, { waitUntil: "load" });
      await page.locator('[data-testid="review-suggestions"]').waitFor();
      // Die Einblendung der Seite (`pageEnter`, 8 px tiefer) zählte sonst zur Höhe.
      await settle(page, { where: `durchgehen @ ${width} px` });
      const sizes = await page.evaluate(() => {
        const card = document.querySelector('[data-testid="review-card"]');
        return { page: document.scrollingElement.scrollHeight, view: innerHeight, content: card.scrollHeight, box: card.clientHeight };
      });
      assert.ok(sizes.page <= sizes.view, `${width} px: Seite ${sizes.page} px höher als ${sizes.view} px`);
      assert.ok(sizes.content > sizes.box, `${width} px: Karte scrollt nicht innen (${sizes.content} zu ${sizes.box} px)`);
    } finally {
      await context.close();
    }
  }

  const context = await browser.newContext({ viewport: { width: 412, height: 844 }, hasTouch: true, isMobile: true });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  try {
    await unmocked(page);
    await mockReview(page, [REVIEW_QUEUE.open, REVIEW_QUEUE.held]);
    await page.goto(`http://127.0.0.1:${port}/#/review`, { waitUntil: "load" });
    const card = page.locator('[data-testid="review-card"]');
    const foot = page.locator('[data-testid="review-foot"]');
    await card.getByText("Markt ohne Kategorie").waitFor();
    await settle(page, { where: "durchgehen @ 412 px" });
    const where = () =>
      page.evaluate(() => {
        const top = (el) => Math.round(el.getBoundingClientRect().top);
        const buttons = [...document.querySelectorAll('[data-testid="review-page"] button')];
        const main = buttons.find((b) => /Erst Kategorie wählen|Ist doppelt, verwerfen/.test(b.textContent));
        return { main: top(main), foot: top(document.querySelector('[data-testid="review-foot"]')), height: document.querySelector('[data-testid="review-foot"]').offsetHeight };
      });
    const hint = await where();
    const release = await touchHold(page, card, 200);
    await foot.getByText("Erst Kategorie wählen").waitFor();
    assert.deepEqual(await where(), hint, "„Erst Kategorie wählen“ in der Zeile: nichts springt");
    await release();
    await page.getByRole("button", { name: "Später", exact: true }).tap();
    await page.locator('[data-testid="review-duplicate-card"]').waitFor();
    await settle(page, { where: "Duplikat-Karte @ 412 px" });
    // Unter der Duplikat-Karte steht die letzte Aktion („Später“, ledger-pz5wv); Knopf und Zeile springen nicht.
    const last = await where();
    await foot.getByText("Später", { exact: true }).waitFor();
    assert.equal(last.foot, hint.foot, "die Zeile steht an derselben Stelle");
    assert.equal(last.height, hint.height, "gleiche Höhe");
  } finally {
    await context.close();
  }
});

test("[tastatur] Am PC passen Enter, S, K, L, Z und Esc; Esc schließt erst den Picker, dann die Ansicht, Z holt die letzte Karte zurück", async () => {
  const context = await browser.newContext({ viewport: { width: 1280, height: 900 } });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  try {
    await unmocked(page);
    await stateNamed("uebersicht").mock(page);
    const second = { ...REVIEW_QUEUE.plain, Id: "00000000-0000-0000-0000-000000006201", Payee: "Zweite Karte" };
    const third = { ...REVIEW_QUEUE.plain, Id: "00000000-0000-0000-0000-000000006202", Payee: "Dritte Karte" };
    const state = await mockReview(page, [REVIEW_QUEUE.plain, second, third]);

    await page.goto(`http://127.0.0.1:${port}/#/review`, { waitUntil: "load" });
    const position = page.locator('[data-testid="review-position"]');
    await page.locator('[data-testid="review-card"]').waitFor();
    await page.locator('[data-testid="review-keys"]').waitFor();
    assert.equal(await position.textContent(), "1 von 3");

    await page.keyboard.press("Enter");
    await page.getByText("Zweite Karte").first().waitFor();
    assert.equal(await position.textContent(), "2 von 3");

    await page.keyboard.press("k");
    const search = page.getByPlaceholder(/suchen…$/).first();
    await search.waitFor();
    await page.keyboard.press("Escape");
    await search.waitFor({ state: "detached" });
    assert.equal(await position.textContent(), "2 von 3", "Esc schloss nur den Picker");

    const at = (text) => page.waitForFunction((t) => document.querySelector('[data-testid="review-position"]')?.textContent === t, text);

    // Z nimmt „Später“ zurück (ledger-pz5wv); die Tastenleiste nennt es.
    await page.keyboard.press("s");
    await at("3 von 3");
    assert.match(await page.locator('[data-testid="review-keys"]').innerText(), /Z\s*rückgängig/);
    await page.keyboard.press("z");
    await at("2 von 3");

    const lena = page.waitForRequest("**/api/LedgerApi/askUser");
    await page.keyboard.press("l");
    await at("3 von 3");
    await lena;

    await page.keyboard.press("s");
    const end = page.locator('[data-testid="review-end"]');
    await end.waitFor();

    await page.keyboard.press("Escape");
    await page.waitForURL(/#\/$/);
    assert.deepEqual(
      state.calls.map((c) => c.endpoint),
      ["setReviewMark", "askUser"],
      "Enter prüft, L fragt Lena, S schickt nichts"
    );
  } finally {
    await context.close();
  }
});

// ledger-cyd1t, ledger-k7e3s: A öffnet das Detail-Panel mit offenem Split-Editor. Esc aus einem Feld des Editors schließt
// Editor und Panel in einem Schritt (der Editor kam von der Karte), erst das nächste Esc verlässt die Ansicht. Im echten
// DOM, weil der Editor Felder mit Fokus hat und am Dokument mehrere Tasten-Hörer hängen könnten: ein doppelt gezählter
// Druck verließe hier schon die Ansicht. Die Kette selbst prüft `LedgerReviewSplitClientTests.fs`.
test("[tastatur] Am PC öffnet A das Detail mit dem Split-Editor, Esc aus dem Editor führt zur Karte, das nächste verlässt die Ansicht", async () => {
  const context = await browser.newContext({ viewport: { width: 1280, height: 900 } });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  try {
    await unmocked(page);
    await stateNamed("uebersicht").mock(page);
    await mockReview(page, [REVIEW_QUEUE.open]);

    await page.goto(`http://127.0.0.1:${port}/#/review`, { waitUntil: "load" });
    await page.locator('[data-testid="review-card"]').waitFor();

    const panel = page.locator('[data-testid="ledger-detail-panel"]');
    const editor = page.locator('[data-testid="split-summary"]');
    await page.keyboard.press("a");
    await editor.waitFor();
    assert.equal(await panel.count(), 1, "das Detail-Panel steht");

    // Aus einem Feld des Editors: Esc schließt Editor und Panel, nicht die Ansicht.
    await page.locator('[data-testid="split-amount-1"] input').focus();
    await page.keyboard.press("Escape");
    await panel.waitFor({ state: "detached" });
    await page.locator('[data-testid="review-card"]').waitFor();
    assert.equal(await editor.count(), 0, "der Editor ist zu");
    assert.match(page.url(), /#\/review$/, "Esc schloss nur Editor und Detail");

    await page.keyboard.press("Escape");
    await page.waitForURL(/#\/$/);
  } finally {
    await context.close();
  }
});

test("[fable] Die Duplikat-Karte zeigt Datum und Betrag des Treffers im Fable-Kompilat", async () => {
  const context = await browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  try {
    await unmocked(page);
    await mockReview(page, [REVIEW_QUEUE.held]);
    await page.goto(`http://127.0.0.1:${port}/#/review`, { waitUntil: "load" });
    await page.locator('[data-testid="review-duplicate-card"]').waitFor();
    // Der Treffer aus dem Ereignis: 10.03.2025, -12.345,67 €.
    const meta = await page.locator('[data-testid="review-match-meta"]').textContent();
    assert.match(meta, /^10\.03\. · /, "Datum des Treffers");
    const amount = await page.locator('[data-testid="review-match-amount"]').textContent();
    assert.equal(amount.replace(/\s/g, " "), "-12.345,67 €", "Betrag des Treffers");
  } finally {
    await context.close();
  }
});

// ledger-g6jy5: „Fragen an dich“ auf Lenas Gerät. Reihenfolgen, Sperren und Texte prüft `LedgerQuestionWalkTests.fs`.
const QUESTION_CARDS = ["Buchladen am Markt", "Spielwaren Lehmann", "Apotheke am Ring"].map((payee, i) => ({
  ...REVIEW_QUEUE.open,
  Id: `00000000-0000-0000-0000-00000000640${i}`,
  Payee: payee,
  Memo: null,
}));

test("[flow:fragen-an-dich] Am Handy Fragen an dich öffnen, ein Memo schreiben und erledigen, die nächste per Wisch, die letzte an Roman zurückgeben und beim Ende ankommen", async () => {
  const context = await browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  try {
    await unmocked(page);
    // Lena vor den Fixtures der Übersicht: der erste gemerkte Nutzer gilt.
    await rememberUser(page, LENA_ID);
    await stateNamed("uebersicht").mock(page);
    const state = await mockQuestions(page, QUESTION_CARDS);

    await page.goto(`http://127.0.0.1:${port}/#/`, { waitUntil: "load" });
    const entry = page.locator('[data-testid="overview-questions-first"]');
    await entry.getByText("3 Fragen an dich").waitFor();
    await entry.getByRole("button", { name: "Ansehen" }).tap();
    await page.waitForURL(/#\/fragen$/);

    const card = page.locator('[data-testid="questions-card"]');
    await card.getByText("Buchladen am Markt").waitFor();
    await page.locator('[data-testid="questions-memo"]').tap();
    const sheet = page.locator(".bottom-sheet.active").first();
    await sheet.locator("textarea").fill("Für Oma");
    await sheet.getByRole("button", { name: "Speichern" }).tap();
    await card.getByText("Für Oma").waitFor();
    await page.getByRole("button", { name: "Erledigt, weiter" }).tap();

    await card.getByText("Spielwaren Lehmann").waitFor();
    // Der Wisch wartet auf die Einblendung der neuen Karte.
    await settle(page, { where: "Fragen an dich, Karte 2" });
    await swipe(page, card, 200);

    await card.getByText("Apotheke am Ring").waitFor();
    await page.getByRole("button", { name: "Roman fragen" }).tap();
    await page.locator('[data-testid="questions-end"]').getByText("Keine Frage mehr offen").waitFor();
    assert.deepEqual(
      state.calls.map((c) => [c.endpoint, c.id]),
      [
        ["setEntryMemo", QUESTION_CARDS[0].Id],
        ["resolveQuestion", QUESTION_CARDS[0].Id],
        ["resolveQuestion", QUESTION_CARDS[1].Id],
        ["askUser", QUESTION_CARDS[2].Id],
      ],
      "Memo, zweimal erledigt ohne Prüfvermerk, zurückgegeben",
    );
  } finally {
    await context.close();
  }
});

// Die Karte „Fragen an dich“ füllt an jeder Breite den Platz und scrollt selbst. Am PC steht die Auswahl der Kategorie in
// diesem Scrollbereich: sie darf nicht unter seinem Rand verschwinden.
test("[layout] Fragen an dich scrollt an keiner Breite, der Hauptknopf steht im Bild, und die Auswahl der Kategorie am PC ist zu sehen", async () => {
  for (const [width, height] of [[320, 844], [412, 844], [1024, 768], [1440, 900]]) {
    const mobile = width < 768;
    const context = await browser.newContext({ viewport: { width, height }, hasTouch: mobile, isMobile: mobile });
    const page = await context.newPage();
    page.setDefaultTimeout(20000);
    try {
      await unmocked(page);
      await mockQuestions(page, [{ ...REVIEW_QUEUE.memoLong, Id: QUESTION_CARDS[0].Id }]);
      await page.goto(`http://127.0.0.1:${port}/#/fragen`, { waitUntil: "load" });
      await page.locator('[data-testid="questions-suggestions"]').waitFor();
      await settle(page, { where: `fragen @ ${width} px` });
      const sizes = await page.evaluate(() => {
        const main = document.querySelector('[data-testid="questions-done"]').getBoundingClientRect();
        const root = document.scrollingElement;
        return { page: root.scrollHeight, view: innerHeight, wide: root.scrollWidth, main: main.bottom };
      });
      assert.ok(sizes.page <= sizes.view, `${width} px: Seite ${sizes.page} px höher als ${sizes.view} px`);
      assert.ok(sizes.wide <= width, `${width} px: seitliches Scrollen (${sizes.wide} px)`);
      assert.ok(sizes.main <= sizes.view, `${width} px: Hauptknopf endet bei ${sizes.main} px`);
      if (!mobile) {
        await page.locator('[data-testid="questions-category"]').click();
        const search = page.getByPlaceholder(/suchen…$/).first();
        await search.waitFor();
        await settle(page, { where: `Kategorie @ ${width} px` });
        const [field, area] = [await search.boundingBox(), await page.locator('[data-testid="questions-card"]').boundingBox()];
        assert.ok(field.y >= area.y && field.y + field.height + 150 <= area.y + area.height, `${width} px: Suche und erste Zeilen stehen in der Karte`);
      }
    } finally {
      await context.close();
    }
  }
});

// Bei 412 px schließt die Tastatur, sobald das Feld den Fokus verliert. Das Memo ist ein eigenes Sheet: solange es offen ist,
// hält es den Fokus, auch während „Speichern“ läuft und nach einer Ablehnung.
test("[fokus] Am Handy behält das Memo der Karte beim Speichern und nach einer Ablehnung den Fokus, danach öffnet die Kategorie", async () => {
  const context = await browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  try {
    await unmocked(page);
    await mockQuestions(page, QUESTION_CARDS.slice(0, 1));
    let release;
    const held = new Promise((resolve) => (release = resolve));
    await page.route("**/api/LedgerApi/setEntryMemo", async (r) => {
      await held;
      await json(r, { Error: "Datenbankfehler" });
    });
    await page.goto(`http://127.0.0.1:${port}/#/fragen`, { waitUntil: "load" });
    await page.locator('[data-testid="questions-suggestions"]').waitFor();
    await page.locator('[data-testid="questions-memo"]').tap();
    const sheet = page.locator(".bottom-sheet.active").first();
    const field = sheet.locator("textarea");
    await field.tap();
    await field.fill("Für Oma");
    const focused = () => page.evaluate(() => document.activeElement?.matches(".bottom-sheet.active textarea") ?? false);
    await sheet.getByRole("button", { name: "Speichern" }).tap();
    await sheet.locator('[aria-busy="true"]').waitFor();
    assert.ok(await focused(), "Fokus bleibt, solange das Speichern läuft");
    release();
    await sheet.getByText("Datenbankfehler").waitFor();
    assert.ok(await focused(), "Fokus bleibt nach der Ablehnung");
    assert.equal(await field.inputValue(), "Für Oma", "der Entwurf bleibt");
    await sheet.getByRole("button", { name: "Abbrechen" }).tap();
    await page.locator(".bottom-sheet.active").waitFor({ state: "detached" });
    await page.locator('[data-testid="questions-category"]').tap();
    await page.locator(".bottom-sheet.active").getByText("Lebensmittel", { exact: true }).first().waitFor();
  } finally {
    await context.close();
  }
});
