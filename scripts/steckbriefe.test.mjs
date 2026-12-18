// scripts/steckbriefe.test.mjs
//
// factsheets-rxszj: die Seite Steckbriefe. Der eine Happy Path im Browser am Handy (412 px, Touch): über die Leiste
// unten hin, den Eingangskorb als Sheet öffnen, an einer Kategorie „+ Steckbrief“, Anbieter und Frist tippen, speichern,
// die neue Karte steht in der Übersicht. Reihenfolge, Filter, Sammeltopf, Termin, Formular und Fehler am Feld prüft .NET
// (`FactsheetsPageTests.fs`), das Layout der Sweep (Zustände `steckbriefe*`). Die API ist gemockt
// (`factsheet-fixture.mjs`, erfundene Daten).
//
// Ausführen: npm run test:scripts -- scripts/steckbriefe.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer } from "./screenshot-route.mjs";
import { stateNamed } from "./layout-states.mjs";
import { mockFactsheets } from "./factsheet-fixture.mjs";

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

test("[flow:steckbrief] Aus dem Eingangskorb einen Steckbrief anlegen, die neue Karte steht in der Übersicht", async () => {
  const context = await browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  try {
    await page.route("**/api/**", (r) => r.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht gemockt"}' }));
    await stateNamed("uebersicht").mock(page);
    const state = await mockFactsheets(page);
    await page.goto(`http://127.0.0.1:${port}/#/`, { waitUntil: "load" });
    await page.locator('nav[aria-label="Orte"]').filter({ visible: true }).getByRole("button", { name: "Steckbrief" }).tap();
    await page.waitForURL(/#\/steckbriefe$/);
    await page.locator('[data-testid="factsheet-card"]').first().waitFor();

    await page.locator('[data-testid="factsheet-inbox-entry"]').tap();
    const inbox = page.locator('[data-testid="factsheet-inbox"]').filter({ visible: true });
    // Die erste Gruppe („Versicherungen“) steht beim Betreten offen.
    await inbox.getByRole("button", { name: "Hausrat: Steckbrief anlegen" }).tap();

    const form = page.locator('[data-testid="factsheet-form"]').filter({ visible: true });
    await form.waitFor();
    const category = state.inbox[0];
    assert.equal(
      (await form.locator("#factsheet-field-category").innerText()).trim(),
      `${category.GroupName} · ${category.CategoryName}`,
      "Kategorie vorbelegt",
    );
    await form.getByLabel("Anbieter").fill("Beispiel Hausrat AG");
    const notice = form.locator("#factsheet-field-notice");
    assert.equal(await notice.getAttribute("inputmode"), "numeric", "Zahlenfeld ohne Vorzeichen");
    await notice.tap();
    await notice.fill("3");
    // Die Einheit der Frist nimmt dem Feld den Fokus nicht: die Tastatur bleibt offen.
    await form.locator('[data-testid="factsheet-notice-unit"]', { hasText: "Wochen" }).tap();
    assert.equal(await page.evaluate(() => document.activeElement?.id), "factsheet-field-notice", "Fokus bleibt im Feld");

    await page.locator('[data-testid="factsheet-sheet-save"]').tap();
    await page.locator('[data-testid="factsheet-detail"]').filter({ visible: true }).waitFor();
    assert.equal(state.saves.length, 1, "einmal gespeichert");
    assert.deepEqual(state.saves[0].NoticePeriod, { Count: 3, Unit: "NoticeWeeks" });
    await page.locator('[data-testid="factsheet-sheet-back"]').tap();
    await page.locator('[data-testid="factsheet-card"]', { hasText: "Beispiel Hausrat AG" }).waitFor();
  } finally {
    await context.close();
  }
});

// factsheets-grmc9: Die Rückfrage „Eingaben verwerfen?“ steht am Ende des scrollenden Inhalts im Sheet, wie
// „Steckbrief löschen?“. Ob das Formular oben steht oder ans Ende gerollt ist: nach dem Öffnen muss sie im Bild stehen,
// das Fokussieren von „Abbrechen“ rollt sie hinein.
test("[scroll] Die Rückfrage Eingaben verwerfen steht am Handy im Bild, oben im Formular wie nach dem Rollen ans Ende", async () => {
  const context = await browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  // Wie weit der scrollende Inhalt des Sheets um das Formular gerollt ist.
  const sheetScrollTop = () =>
    page.evaluate(() => {
      const forms = [...document.querySelectorAll('[data-testid="factsheet-form"]')];
      const form = forms.find((f) => f.getClientRects().length > 0);
      let el = form?.parentElement;
      while (el && !(el.scrollHeight > el.clientHeight && ["auto", "scroll"].includes(getComputedStyle(el).overflowY))) {
        el = el.parentElement;
      }
      return el ? el.scrollTop : -1;
    });
  const expectConfirmInView = async (what) => {
    const confirm = page.getByRole("alertdialog", { name: "Eingaben verwerfen?" });
    await confirm.waitFor();
    await page.waitForFunction(() => {
      const dialog = document.querySelector('[role="alertdialog"]');
      if (!dialog) return false;
      const box = dialog.getBoundingClientRect();
      return box.top >= 0 && box.bottom <= window.innerHeight;
    });
    const box = await confirm.boundingBox();
    assert.ok(box && box.y >= 0 && box.y + box.height <= 915, `${what}: im Bild: ${JSON.stringify(box)}`);
    return confirm;
  };
  try {
    await page.route("**/api/**", (r) => r.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht gemockt"}' }));
    await stateNamed("uebersicht").mock(page);
    await mockFactsheets(page);
    await page.goto(`http://127.0.0.1:${port}/#/steckbriefe`, { waitUntil: "load" });
    await page.locator('[data-testid="factsheet-card"]', { hasText: "Lindwurm" }).tap();
    await page.locator('[data-testid="factsheet-sheet-edit"]').tap();
    const form = page.locator('[data-testid="factsheet-form"]').filter({ visible: true });

    // Oben im Formular geändert: die Rückfrage steht am Ende und muss trotzdem ins Bild rollen.
    await form.getByLabel("Anbieter").fill("Geändert AG");
    assert.equal(await sheetScrollTop(), 0, "das Formular steht oben");
    await page.locator('[data-testid="factsheet-sheet-cancel"]').tap();
    const confirm = await expectConfirmInView("oben");
    await confirm.getByRole("button", { name: "Abbrechen" }).tap();
    await confirm.waitFor({ state: "detached" });

    // Ans Ende gerollt (Notiz) geändert.
    const note = form.getByLabel("Notiz");
    await note.scrollIntoViewIfNeeded();
    await note.fill("geändert");
    const scrolled = await sheetScrollTop();
    assert.ok(scrolled > 0, `der Inhalt des Sheets ist gerollt: scrollTop ${scrolled}`);
    await page.locator('[data-testid="factsheet-sheet-cancel"]').tap();
    await expectConfirmInView("am Ende");
  } finally {
    await context.close();
  }
});

// Review zu factsheets-grmc9: Nach „Abbrechen“ in der Rückfrage „Eingaben verwerfen?“ fiel der Fokus auf `body`. Er
// gehört zurück auf „Abbrechen“ im Kopf des Sheets, das die Rückfrage geöffnet hat (`ReturnFocus`).
test("[fokus] Nach Abbrechen in der Rückfrage Eingaben verwerfen steht der Fokus wieder auf Abbrechen im Kopf", async () => {
  const context = await browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  try {
    await page.route("**/api/**", (r) => r.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht gemockt"}' }));
    await stateNamed("uebersicht").mock(page);
    await mockFactsheets(page);
    await page.goto(`http://127.0.0.1:${port}/#/steckbriefe`, { waitUntil: "load" });
    await page.locator('[data-testid="factsheet-card"]', { hasText: "Lindwurm" }).tap();
    await page.locator('[data-testid="factsheet-sheet-edit"]').tap();
    const form = page.locator('[data-testid="factsheet-form"]').filter({ visible: true });
    await form.getByLabel("Anbieter").fill("Geändert AG");
    await page.locator('[data-testid="factsheet-sheet-cancel"]').tap();
    const confirm = page.getByRole("alertdialog", { name: "Eingaben verwerfen?" });
    await confirm.getByRole("button", { name: "Abbrechen" }).tap();
    await confirm.waitFor({ state: "detached" });
    await page.waitForFunction(() => document.activeElement?.getAttribute("data-testid") === "factsheet-sheet-cancel");
  } finally {
    await context.close();
  }
});

// factsheets-n5b2z: Am Handy steht „Speichern“ fest im Kopf. Lag das Feld mit Fehler außerhalb des Bilds, passierte nach
// dem Tippen sichtbar nichts. Jetzt bekommt das erste Feld mit Fehler den Fokus, seine Meldung steht im Bild.
test("[fokus] Speichern ohne Anbieter holt das Feld Anbieter mit seiner Meldung ins Bild", async () => {
  const context = await browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  try {
    await page.route("**/api/**", (r) => r.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht gemockt"}' }));
    await stateNamed("uebersicht").mock(page);
    const state = await mockFactsheets(page);
    await page.goto(`http://127.0.0.1:${port}/#/steckbriefe`, { waitUntil: "load" });
    await page.locator('[data-testid="factsheet-inbox-entry"]').tap();
    const inbox = page.locator('[data-testid="factsheet-inbox"]').filter({ visible: true });
    await inbox.getByRole("button", { name: "Hausrat: Steckbrief anlegen" }).tap();
    const form = page.locator('[data-testid="factsheet-form"]').filter({ visible: true });
    await form.waitFor();
    // Das Target kommt auch für eine Kategorie ohne Steckbrief aus dem Lesemodell.
    assert.match(await form.locator('[data-testid="factsheet-target-line"]').innerText(), /120,00\s€ im Jahr/);

    const provider = form.locator("#factsheet-field-provider");
    // Im Bild heißt: im Fenster und im sichtbaren Teil des scrollenden Inhalts des Sheets.
    const inViewInPage = (elementId) => {
      const el = document.getElementById(elementId);
      if (!el || el.getClientRects().length === 0) return false;
      const box = el.getBoundingClientRect();
      let top = 0;
      let bottom = window.innerHeight;
      for (let p = el.parentElement; p; p = p.parentElement) {
        if (p.scrollHeight > p.clientHeight && ["auto", "scroll"].includes(getComputedStyle(p).overflowY)) {
          const r = p.getBoundingClientRect();
          top = Math.max(top, r.top);
          bottom = Math.min(bottom, r.bottom);
        }
      }
      return box.top >= top && box.bottom <= bottom;
    };
    const note = form.getByLabel("Notiz");
    await note.scrollIntoViewIfNeeded();
    assert.equal(await page.evaluate(inViewInPage, "factsheet-field-provider"), false, "Vorbedingung: Anbieter liegt außerhalb des Bilds");

    await page.locator('[data-testid="factsheet-sheet-save"]').tap();
    await page.waitForFunction(() => document.activeElement?.id === "factsheet-field-provider");
    // Die Meldung rollt im nächsten Frame ins Bild (`Viewport.focusAndReveal`).
    await page.waitForFunction(inViewInPage, "factsheet-field-provider-error");
    assert.equal(await provider.getAttribute("aria-invalid"), "true", "Anbieter als fehlerhaft markiert");
    assert.equal(state.saves.length, 0, "nichts gesendet");
  } finally {
    await context.close();
  }
});
