// scripts/layout-invariants.test.mjs
//
// Der Layout-Sweep (infrastructure-nx14s): jeder Zustand aus `layout-states.mjs` bei jeder seiner Breiten, für
// jeden dieselben Invarianten aus `layout-invariants.mjs`. Ein Layoutbug bekommt hier einen neuen Zustand oder
// eine neue Invariante, keinen eigenen Test je Komponente (Doktrin Punkt 5 und 8). Feste Designwerte (Größen,
// Abstände, Farben, Reihenfolge, Animation) prüft der Sweep nicht.
//
// Je Invariante ein Gegenbeweis: eine absichtlich kaputte Seite (injiziertes CSS) zeigt, dass der Sweep die
// Verletzung mit Zustand, Breite, Selektor und Messwert meldet.
//
// Läuft nicht im Gate (infrastructure-mshaf). Ausführen: npm run test:sweeps (beide Sweeps) oder
// npm run test:scripts -- scripts/layout-invariants.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer } from "./screenshot-route.mjs";
import { errorLine, formatViolation, HANDY_WIDTH, PC_WIDTH, runState, sweep, withoutExceptions } from "./layout-invariants.mjs";
import { STATES, stateNamed } from "./layout-states.mjs";

let frontend;
let frontendPort;
let browser;
let baseUrl;

before(async () => {
  frontendPort = await getFreePort();
  frontend = await startFrontend(frontendPort, undefined);
  browser = await chromium.launch();
  baseUrl = `http://127.0.0.1:${frontendPort}`;
});

after(async () => {
  if (browser) await browser.close();
  await stopServer(frontend, frontendPort);
});

// Der Sweep ist ein Test mit rund 100 Browser-Läufen (infrastructure-s4w7k: 109, vorher 271). Mit rund 300 Läufen
// (design-system-x045q: 294) brauchte er unter der Last paralleler Worktrees knapp über die 120 s, die `run-guards.mjs`
// je Test setzt, und brach ohne Verletzung ab. Er behält deshalb eine eigene Höchstdauer; ein hängender Lauf wird weiter rot.
test("[layout] Sweep: jeder Zustand hält bei jeder Breite alle Layout-Invarianten", { timeout: 360000 }, async () => {
  const { violations, errors, runs } = await sweep(browser, baseUrl, STATES);
  assert.deepEqual(errors, [], "jeder Zustand ließ sich herstellen");
  assert.deepEqual(violations.map(formatViolation), [], `${violations.length} Verletzungen in ${runs} Läufen`);
});

test("[layout] Sweep: eine Ausnahme nennt Breite, Invariante und Selektor und unterdrückt nur genau diese Meldung", async () => {
  // Jede Ausnahme ist einzeln benannt (Doktrin Punkt 5): eine Breite des Zustands, eine Invariante, ein Selektor.
  for (const state of STATES) {
    for (const e of state.exceptions ?? []) {
      const label = `${state.name}: ${JSON.stringify(e)}`;
      assert.ok(state.widths.includes(e.width), `Breite des Zustands (${label})`);
      assert.ok(Number.isInteger(e.inv) && e.inv >= 1 && e.inv <= 16, `Invariante 1 bis 16 (${label})`);
      assert.ok(typeof e.selector === "string" && e.selector.trim() !== "", `Selektor nicht leer (${label})`);
    }
  }
  // Bei HANDY_WIDTH gilt Invariante 2 für die Schritte ohne Ausnahme.
  const hits = await brokenFinds("budget-geld-zuweisen", HANDY_WIDTH, 2, '[data-testid="assign-steps"] { width: 200px; }');
  const steps = hits.filter((v) => v.selector.startsWith('button[data-testid="assign-step"]'));
  assert.ok(steps.length > 0, hits.map(formatViolation).join("\n"));
  // Genau passend unterdrückt sie die Meldung; mit anderer Invariante, anderem Selektor oder anderer Breite nicht.
  const exception = { width: HANDY_WIDTH, inv: 2, selector: 'button[data-testid="assign-step"]' };
  assert.deepEqual(withoutExceptions([exception], HANDY_WIDTH, steps), [], "die passende Ausnahme greift");
  assert.equal(withoutExceptions([{ ...exception, inv: 3 }], HANDY_WIDTH, steps).length, steps.length, "andere Invariante");
  assert.equal(withoutExceptions([{ ...exception, selector: 'button[data-testid="assign-missing"]' }], HANDY_WIDTH, steps).length, steps.length, "anderer Selektor");
  assert.equal(withoutExceptions([{ ...exception, width: PC_WIDTH }], HANDY_WIDTH, steps).length, steps.length, "andere Breite");
});

/// Ein Zustand mit injiziertem CSS (und optional `prepare`), gemessen nur für eine Invariante.
async function brokenRun(stateName, width, inv, css, prepare = null) {
  const found = await runState(browser, baseUrl, stateNamed(stateName), width, { inject: css, prepare, checks: [inv] });
  return found.filter((v) => v.inv === inv);
}

/// Wie `brokenRun`, dazu: die Verletzung trägt Zustand, Breite, Selektor und Messwert, und ohne das CSS ist
/// derselbe Zustand grün.
async function brokenFinds(stateName, width, inv, css) {
  const hits = await brokenRun(stateName, width, inv, css);
  assert.ok(hits.length > 0, `Invariante ${inv} meldet die kaputte Seite (${stateName} @ ${width})`);
  for (const v of hits) {
    assert.equal(v.state, stateName);
    assert.equal(v.width, width);
    assert.ok(v.selector && v.value, `Selektor und Messwert: ${formatViolation(v)}`);
  }
  // Ohne das CSS ist derselbe Zustand grün: gemeldet wird die Verletzung, nicht der Zustand.
  const clean = await runState(browser, baseUrl, stateNamed(stateName), width, { checks: [inv] });
  assert.deepEqual(clean.map(formatViolation), [], "ohne das CSS keine Meldung");
  return hits;
}

const transitionsOff = "*, *::before, *::after { transition: none !important; animation: none !important; }";

test("[layout] Gegenbeweis Invariante 1: eine zu breite Seite meldet seitliches Scrollen", async () => {
  const hits = await brokenFinds("budget", HANDY_WIDTH, 1, '[data-testid="budget-page"] { min-width: 150vw; }');
  assert.ok(hits.some((v) => v.selector === "html"), hits.map(formatViolation).join("\n"));
});

test("[layout] Gegenbeweis Invariante 1: ein zu breiter Inhalt im Sheet meldet seitliches Scrollen im Sheet", async () => {
  const hits = await brokenFinds("kassenbuch-detail", HANDY_WIDTH, 1, ".bottom-sheet.active > .sheet-body > * { min-width: 150vw; }");
  // Das Sheet liegt fest über der Seite: gemeldet wird es selbst, nicht html oder body.
  assert.ok(!hits.some((v) => v.selector === "html" || v.selector === "body"), hits.map(formatViolation).join("\n"));
});

test("[layout] Gegenbeweis Invariante 2: ein Knopf mit 46 px meldet die Trefferfläche", async () => {
  // 46 px liegt knapp unter der Schwelle 48: eine auf 44 gesenkte Schwelle machte den Test rot.
  const hits = await brokenFinds(
    "regeln",
    HANDY_WIDTH,
    2,
    '[data-testid="rule-new-block"] button { min-width: 0 !important; min-height: 0 !important; width: 46px !important; height: 46px !important; padding: 0 !important; }'
  );
  assert.ok(hits.some((v) => v.selector.includes("rule-new-block") && v.value === "46 × 46 px"), hits.map(formatViolation).join("\n"));
});

test("[layout] Gegenbeweis Invariante 2: ein Schieberegler mit 20 px Höhe meldet die Trefferfläche", async () => {
  // banking-import-kqj13: der Regler „Transaktionszeitraum“ war am Handy 16 bis 20 px hoch, Invariante 2 maß nur
  // Knöpfe, Links, Tabs und Optionen. Ohne `input[type="range"]` in ihrer Auswahl bleibt dieser Test rot.
  const hits = await brokenRun("einstellungen-sync-bearbeiten", HANDY_WIDTH, 2, null, (page) =>
    page.locator("[data-form-pair]").evaluate((pair) => {
      const slider = document.createElement("input");
      slider.type = "range";
      slider.setAttribute("data-testid", "sweep-range");
      slider.style.cssText = "display: block; width: 100%; height: 20px; margin: 0;";
      pair.before(slider);
    })
  );
  assert.ok(hits.some((v) => v.selector.includes("sweep-range") && v.value.endsWith("× 20 px")), hits.map(formatViolation).join("\n"));
});

test("[layout] Gegenbeweis Invariante 3: ein Feld mit 15 px Schrift meldet die Schrift", async () => {
  const hits = await brokenFinds("kassenbuch-filter-kategorie", HANDY_WIDTH, 3, "input { font-size: 15px !important; }");
  assert.ok(hits.some((v) => v.value === "font-size 15px"), hits.map(formatViolation).join("\n"));
});

test("[layout] Gegenbeweis Invariante 4: ein gekürzter Text ohne title meldet das Abschneiden", async () => {
  const hits = await brokenFinds(
    "budget",
    PC_WIDTH,
    4,
    '[data-testid="budget-to-be-budgeted"] { display: inline-block; width: 8px; overflow: hidden; white-space: nowrap; }'
  );
  assert.ok(hits.some((v) => v.selector.includes("budget-to-be-budgeted")), hits.map(formatViolation).join("\n"));
});

test("[layout] Gegenbeweis Invariante 4: gekürzter Text braucht Ellipse und title zugleich", async () => {
  // Drei gekürzte Zeilen auf der Budgetseite: nur Ellipse, Ellipse mit title, nur title.
  const cut = "width: 40px; overflow: hidden; white-space: nowrap;";
  const hits = await brokenRun("budget", PC_WIDTH, 4, "", (page) =>
    page.locator('[data-testid="budget-page"]').evaluate((root, cut) => {
      for (const [id, style, title] of [
        ["sweep-ellipse", `${cut} text-overflow: ellipsis;`, null],
        ["sweep-ellipse-title", `${cut} text-overflow: ellipsis;`, "Ein langer Text"],
        ["sweep-title", cut, "Ein langer Text"],
      ]) {
        const el = document.createElement("div");
        el.setAttribute("data-testid", id);
        el.setAttribute("style", style);
        if (title) el.title = title;
        el.textContent = "Ein langer Text";
        root.append(el);
      }
    }, cut)
  );
  const report = hits.map(formatViolation).join("\n");
  assert.ok(hits.some((v) => v.selector.startsWith('div[data-testid="sweep-ellipse"]')), `nur Ellipse wird gemeldet\n${report}`);
  assert.ok(hits.some((v) => v.selector.startsWith('div[data-testid="sweep-title"]')), `nur title wird gemeldet\n${report}`);
  assert.ok(!hits.some((v) => v.selector.startsWith('div[data-testid="sweep-ellipse-title"]')), `Ellipse mit title bleibt still\n${report}`);
});

test("[layout] Gegenbeweis Invariante 4: Text in einer Grafik zählt nicht als abgeschnitten", async () => {
  // Kontrolle in derselben Seite: dieselbe Zeile als HTML wird gemeldet.
  const hits = await brokenRun("budget", PC_WIDTH, 4, "", (page) =>
    page.locator('[data-testid="budget-page"]').evaluate((root) => {
      root.insertAdjacentHTML(
        "beforeend",
        '<svg data-testid="sweep-svg" width="20" height="20"><text x="0" y="15">Ein langer Text in der Grafik</text></svg>' +
          '<div data-testid="sweep-html" style="width: 20px; overflow: hidden; white-space: nowrap;">Ein langer Text als HTML</div>'
      );
    })
  );
  const report = hits.map(formatViolation).join("\n");
  assert.ok(hits.some((v) => v.selector.startsWith('div[data-testid="sweep-html"]')), `HTML wird gemeldet\n${report}`);
  assert.ok(!hits.some((v) => v.selector.includes("sweep-svg")), `Grafik bleibt still\n${report}`);
});

test("[layout] Gegenbeweis Invariante 4: ein Platzhalter, der nicht ins Datumsfeld passt, meldet das Abschneiden", async () => {
  // budgeting-g2ty9: der Platzhalter des Datums stand halb im Feld.
  const hits = await brokenFinds("budget-target-anlegen", HANDY_WIDTH, 4, ".bottom-sheet.active input[placeholder] { width: 40px !important; min-width: 0 !important; }");
  assert.ok(hits.some((v) => v.value.startsWith("Platzhalter")), hits.map(formatViolation).join("\n"));
});

test("[layout] Gegenbeweis Invariante 5: ein Sheet, das unten aus dem Bild ragt, meldet die Ebene", async () => {
  const hits = await brokenFinds("kassenbuch-detail", HANDY_WIDTH, 5, `${transitionsOff} .bottom-sheet.active { transform: translateY(-40%) !important; }`);
  assert.ok(hits.some((v) => v.value.includes("nicht ganz im Bild")), hits.map(formatViolation).join("\n"));
});

test("[layout] Gegenbeweis Invariante 5: ein Toast hinter dem offenen Dialog meldet seinen Knopf als verdeckt", async () => {
  // Regression 77a4744: der Toast nach dem Kategoriewechsel lag hinter dem Detail-Sheet. Seit design-system-gkded steht
  // der Toast nur ab 1024 px; am PC liegt er über einem offenen Dialog (Pins speichern scheitert im Dialog „Angepinnt“).
  const hits = await brokenFinds("uebersicht-meldung", PC_WIDTH, 5, ".toast-layer { z-index: 0 !important; }");
  assert.ok(hits.some((v) => v.selector.startsWith("button") && v.value.startsWith("verdeckt")), hits.map(formatViolation).join("\n"));
});

test("[layout] Gegenbeweis Invariante 5: ein Betrag, der über den Payee rückt, meldet die Überdeckung", async () => {
  // budgeting-m1bce (Fix a1c7c60): Payee und Betrag einer Buchung überlappten am Handy.
  const hits = await brokenFinds("budget-buchungen", HANDY_WIDTH, 5, '[data-testid="detail-entry"] .font-mono { margin-left: -60px; }');
  assert.ok(hits.some((v) => v.value.startsWith("Text überdeckt") && v.value.includes("Ein Empfänger")), hits.map(formatViolation).join("\n"));
});

test("[layout] Gegenbeweis Invariante 5: eine Liste, deren Ende unter der Auswahl-Leiste liegt, meldet das Verdecken", async () => {
  // Der Abstandshalter ist so hoch wie die gemessene Leiste (ledger-p2hd0), ohne ihn und den Innenabstand von main fehlt der Platz.
  const hits = await brokenFinds(
    "kassenbuch-auswahl-handy",
    HANDY_WIDTH,
    5,
    ":root { --ledger-mobile-bar-height: 0px !important; } main { padding-bottom: 0 !important; }"
  );
  assert.ok(hits.some((v) => v.value.startsWith("am Ende gescrollt verdeckt") && v.value.includes("selection-bar")), hits.map(formatViolation).join("\n"));
});

test("[layout] Gegenbeweis Invariante 12 (a): ohne den freigehaltenen Platz der Leiste meldet sie die letzte Zeile als verdeckt", async () => {
  // Review ledger-at63w: „+ Buchung“ verdeckte am Handy Betrag und Symbol der letzten Zeile, weil unter der Liste nur
  // der Platz für die Navigation frei war. Seit design-system-gkded steht der Knopf in der Meldungsleiste, deren Höhe
  // die Seitenhülle über `--feedback-bar-height` freihält; ohne sie tritt das wieder auf.
  const hits = await brokenFinds("kassenbuch", HANDY_WIDTH, 12, ":root { --feedback-bar-height: 0px !important; }");
  assert.ok(hits.some((v) => v.value.startsWith("am Ende gescrollt: von der Meldungsleiste verdeckt")), hits.map(formatViolation).join("\n"));
});

test("[layout] Gegenbeweis Invariante 12 (b): ein am Handy sichtbarer Toast meldet „Toast am Handy“", async () => {
  const hits = await brokenFinds("kassenbuch-leiste-geprueft", HANDY_WIDTH, 12, ".toast-layer { display: flex !important; bottom: 200px; }");
  assert.ok(hits.some((v) => v.value.startsWith("Toast am Handy")), hits.map(formatViolation).join("\n"));
});

test("[layout] Gegenbeweis Invariante 12 (c): eine Meldung über dem runden + meldet den Knopf als verdeckt", async () => {
  // Regression design-system-vf94m: der Toast mit Aktion stand am Handy unten über dem schwebenden „+ Buchung“.
  const hits = await brokenFinds(
    "kassenbuch-leiste-geprueft",
    HANDY_WIDTH,
    12,
    '[data-testid="feedback-message"] { margin-right: -80px; position: relative; z-index: 1; }'
  );
  assert.ok(
    hits.some((v) => v.selector.includes("ledger-capture-fab") && v.value.startsWith("Knopf der Leiste verdeckt")),
    hits.map(formatViolation).join("\n")
  );
});

test("[layout] Gegenbeweis Invariante 6: ein Sheet, das als Ganzes scrollt, meldet Kopf und Tabs als mitgerückt", async () => {
  // Früher in budget-page.test.mjs: Kopf und Tabs des Sheets bleiben stehen, wenn der Inhalt scrollt.
  const hits = await brokenFinds(
    "budget-buchungen",
    HANDY_WIDTH,
    6,
    ".bottom-sheet.active { overflow-y: auto !important; } .bottom-sheet.active > .sheet-body { overflow: visible !important; flex: none !important; height: auto !important; max-height: none !important; }"
  );
  const report = hits.map(formatViolation).join("\n");
  assert.ok(hits.some((v) => v.selector.includes("sheet-header") && v.value.startsWith("rückt beim Scrollen")), report);
  assert.ok(hits.some((v) => v.selector.includes('[role="tablist"]')), report);
});

test("[layout] Gegenbeweis Invariante 6: ein Tabellenkopf, der unter die Navigation rutscht, meldet die Überlappung", async () => {
  const hits = await brokenFinds("kassenbuch", PC_WIDTH, 6, "thead, thead th { top: 0 !important; }");
  assert.ok(hits.some((v) => v.value.startsWith("überlappen")), hits.map(formatViolation).join("\n"));
});

// budgeting-rp097: Invariante 6 misst nur den sichtbaren Teil eines Kopfs. Reicht die Karte der Tabelle unter das Panel,
// liegen ihre Spaltenköpfe sichtbar darunter, und der Sweep meldet es weiter.
test("[layout] Gegenbeweis Invariante 6: Spaltenköpfe, die sichtbar unter das Panel der Reports reichen, melden die Überlappung", async () => {
  const hits = await brokenFinds("reports-buchungen", PC_WIDTH, 6, '[data-testid="report-table"] { margin-right: -300px !important; }');
  assert.ok(hits.some((v) => v.selector.includes("report-drill-panel") && v.value.startsWith("überlappen")), hits.map(formatViolation).join("\n"));
});

test("[layout] Gegenbeweis Invariante 7: ein Primärknopf unter dem Rand des Sheets meldet Scrollen", async () => {
  // Seit budgeting-m4r3z steht „Target speichern“ am Handy im festen Fuß des Sheets: der Fuß wird nach unten geschoben.
  const hits = await brokenFinds("budget-target", HANDY_WIDTH, 7, ".bottom-sheet.active .rule-sheet-footer { padding-top: 2000px; }");
  assert.ok(hits.some((v) => v.selector.includes("target-save")), hits.map(formatViolation).join("\n"));
});

test("[layout] Gegenbeweis Invariante 7: ein Feld, das erst bei offener Tastatur aus dem Bild rutscht, meldet die Tastatur", async () => {
  // Nur im halbierten Viewport (422 px hoch) rutscht das Sheet nach unten aus dem Bild, mit ihm das Betragsfeld.
  const hits = await brokenFinds(
    "budget-geld-zuweisen",
    HANDY_WIDTH,
    7,
    "@media (max-height: 500px) { .bottom-sheet.active { transform: translateY(80%) !important; transition: none !important; } }"
  );
  assert.ok(hits.every((v) => v.value.startsWith("bei offener Tastatur: ")), hits.map(formatViolation).join("\n"));
  assert.ok(hits.some((v) => v.selector.includes("assign-field")), hits.map(formatViolation).join("\n"));
});

test("[layout] Gegenbeweis Invariante 8: ein Spaltenkopf mit zu breitem Text meldet die Überlappung", async () => {
  const hits = await brokenFinds("kassenbuch", PC_WIDTH, 8, "thead th { letter-spacing: 40px !important; }");
  assert.ok(hits.some((v) => v.selector.startsWith("th")), hits.map(formatViolation).join("\n"));
});

test("[layout] Gegenbeweis Invariante 9: eine Zeile, die erst nach der Antwort wächst, meldet den Sprung", async () => {
  // Früher am Zustand `sync-start` (die Seite Sync entfiel mit banking-import-d0fey): jetzt wächst die Karte Monat
  // der Übersicht erst nach ihrer Antwort. Gemeldet wird, was darunter rutscht: am PC die neuesten Buchungen.
  const hits = await brokenFinds("uebersicht-ohne-minus", PC_WIDTH, 9, '[data-testid="overview-month"] { padding-bottom: 400px !important; }');
  assert.ok(hits.some((v) => v.selector.includes("overview-recent")), hits.map(formatViolation).join("\n"));
});

test("[layout] Gegenbeweis Invariante 9: ein Dialog, dessen Platzhalter höher ist als der Inhalt danach, meldet den Sprung", async () => {
  // budgeting-wnkgj: der Dialog „Targets anwenden“ hatte beim Laden eine andere Höhe. Er selbst hängt an `deferred.holds`.
  const hits = await brokenFinds("budget-targets-anwenden", PC_WIDTH, 9, '[data-testid="targets-placeholder"] { padding-bottom: 200px !important; }');
  assert.ok(hits.some((v) => v.selector.startsWith('[data-testid="targets-dialog"] div')), hits.map(formatViolation).join("\n"));
});

test("[layout] Gegenbeweis Invariante 10: Text mit halber Deckkraft meldet den Kontrast", async () => {
  // Wie die ausgegraute Zeile vor ledger-dn4vy (`opacity-50`): `text-muted` fiel auf 2,23:1.
  const hits = await brokenFinds("kassenbuch-ausgegraut", PC_WIDTH, 10, ".filtered-out-text { opacity: .5 !important; }");
  assert.ok(hits.some((v) => v.selector.includes('"Bauhaus"')), hits.map(formatViolation).join("\n"));
  assert.ok(hits.every((v) => /^Kontrast \d/.test(v.value)), hits.map(formatViolation).join("\n"));
});

test("[layout] Gegenbeweis Invariante 10: ein gesperrtes Element zählt nicht, ein freies mit derselben Farbe schon", async () => {
  // WCAG 1.4.3 nimmt gesperrte Bedienelemente aus. Gleiches CSS, einmal mit, einmal ohne `aria-disabled`.
  const css = '[data-testid="filtered-out-note"] { opacity: .5 !important; }';
  const note = (v) => v.selector.includes("passt nicht mehr zum Filter");
  const free = await brokenRun("kassenbuch-ausgegraut", PC_WIDTH, 10, css);
  assert.ok(free.some(note), free.map(formatViolation).join("\n"));
  const locked = await brokenRun("kassenbuch-ausgegraut", PC_WIDTH, 10, css, (page) =>
    page.locator('[data-testid="filtered-out-note"]').evaluateAll((els) => els.forEach((el) => el.setAttribute("aria-disabled", "true")))
  );
  assert.deepEqual(locked.filter(note).map(formatViolation), []);
});

test("[layout] Gegenbeweis Invariante 11: ein zweites Sheet über dem Detail meldet die Ebene", async () => {
  // ledger-hme9k: ein Abbild des offenen Detail-Sheets liegt als zweites Sheet darüber, wie es Payee und Memo im
  // Durchgehen mit offenen „Details“ taten.
  const hits = await brokenRun("kassenbuch-detail", HANDY_WIDTH, 11, transitionsOff, (page) =>
    page.evaluate(() => {
      const sheet = document.querySelector(".bottom-sheet.active");
      const copy = sheet.cloneNode(true);
      copy.querySelector(".sheet-header h3").textContent = "Payee";
      sheet.parentElement.appendChild(copy);
    })
  );
  assert.equal(hits.length, 1, hits.map(formatViolation).join("\n"));
  assert.equal(hits[0].state, "kassenbuch-detail");
  assert.equal(hits[0].width, HANDY_WIDTH);
  assert.match(hits[0].selector, /^\.bottom-sheet ".+" und \.bottom-sheet "Payee"$/);
  assert.equal(hits[0].value, "2 Ebenen offen");
  // Ein Popover in einer Ebene zählt nicht: ein Dialog-Popover (`data-layer="popover"`) über dem Sheet bleibt grün.
  const popover = await brokenRun("kassenbuch-detail", HANDY_WIDTH, 11, transitionsOff, (page) =>
    page.evaluate(() => {
      const el = document.createElement("div");
      el.setAttribute("data-layer", "popover");
      el.textContent = "Popover";
      document.querySelector(".bottom-sheet.active .sheet-body").appendChild(el);
    })
  );
  assert.deepEqual(popover.map(formatViolation), [], "ein Popover in der Ebene zählt nicht");
  const clean = await runState(browser, baseUrl, stateNamed("kassenbuch-detail"), HANDY_WIDTH, { checks: [11] });
  assert.deepEqual(clean.map(formatViolation), [], "ohne zweites Sheet keine Meldung");
});

test("[layout] Gegenbeweis Invariante 13: ein Kopf, der umbricht oder aus dem Rahmen ragt, meldet die Zeile", async () => {
  // budgeting-q8m4z: der Kopf der Budget-Seite steht bei 1024 px mit „Ausgleichen ›“ in einer Zeile. Seit budgeting-xq9zb
  // ist der Block Zu verteilen direkt neben dem Monat ein Kind der Zeile. Gebrochen wird genau dieses Kind (über
  // `budget-to-be-budgeted` gefunden), und die Meldung muss den Block nennen („Zu verteilen“ im Text des Kinds), nicht
  // irgendein anderes Kind der Zeile (Review budgeting-xq9zb).
  const blockChild = '[data-testid="budget-month-switcher"] > :has([data-testid="budget-to-be-budgeted"])';
  // budgeting-hv4t8: ab 1024 px ist der Kopf ein Raster; der Block rückt deshalb über `grid-row` in eine zweite Zeile.
  const wrapped = await brokenFinds("budget-kopf-minus", 1024, 13, `${blockChild} { grid-row-start: 2; flex-basis: 100%; order: 99; }`);
  assert.ok(
    wrapped.some((v) => v.selector.includes("Zu verteilen") && v.value.startsWith("bricht um")),
    wrapped.map(formatViolation).join("\n")
  );
  const outside = await brokenRun("budget-kopf-minus", 1024, 13, `${blockChild} { position: relative; left: 2000px; }`);
  assert.ok(
    outside.some((v) => v.selector.includes("Zu verteilen") && v.value.startsWith("ragt aus der Zeile")),
    outside.map(formatViolation).join("\n")
  );
  // Ohne `oneRow` greift sie nicht: dieselbe umbrechende Zeile im Zustand `budget` bleibt still.
  assert.deepEqual(
    (await brokenRun("budget", PC_WIDTH, 13, '[data-testid="budget-month-switcher"] > :nth-child(2) { flex-basis: 100%; }')).map(formatViolation),
    []
  );
});

test("[layout] Gegenbeweis Invariante 14: ein Feld mit aria-invalid ohne roten Rand meldet den Rand", async () => {
  // design-system-r7kfe (Prüfliste f30-input-error): der leere Betrag in „Neue Buchung“ hatte nur rote Ziffern. Hier
  // bekommt das gültige Betragsfeld im Panel `aria-invalid`, ohne die Klasse des roten Rands.
  const hits = await brokenRun("kassenbuch-erfassen-panel", PC_WIDTH, 14, null, (page) =>
    page.locator('[data-testid="capture-amount"] input').evaluate((el) => el.setAttribute("aria-invalid", "true"))
  );
  const report = hits.map(formatViolation).join("\n");
  assert.ok(hits.some((v) => v.selector.includes("capture-amount") && v.value.startsWith("ohne Fokus: Randfarbe")), report);
  assert.ok(hits.some((v) => v.selector.includes("capture-amount") && v.value.startsWith("mit Fokus: Randfarbe")), report);
  const clean = await runState(browser, baseUrl, stateNamed("kassenbuch-erfassen-panel"), PC_WIDTH, { checks: [14] });
  assert.deepEqual(clean.map(formatViolation), [], "ohne aria-invalid keine Meldung");
});

test("[layout] Gegenbeweis Invariante 14: verliert der Rand nur mit Fokus die Fehlerfarbe, meldet sie den Fokus", async () => {
  // Der Fokusrand im Akzent schlug früher den Fehler (budgeting-q8m4z). Nur mit Fokus kaputt: gemeldet wird nur „mit Fokus“.
  const hits = await brokenFinds(
    "kassenbuch-erfassen-panel-feldfehler",
    PC_WIDTH,
    14,
    ".input-field.input-invalid-edge:focus { border-color: var(--color-accent) !important; }"
  );
  const report = hits.map(formatViolation).join("\n");
  assert.ok(hits.some((v) => v.selector.includes("capture-amount") && v.value.startsWith("mit Fokus: Randfarbe")), report);
  assert.ok(!hits.some((v) => v.value.startsWith("ohne Fokus")), report);
});

test("[layout] Gegenbeweis Invariante 14: ein Feld mit Randbreite 0 meldet „kein Rand“, obwohl die Randfarbe stimmt", async () => {
  // `.input-field.input-invalid` färbt die Schrift in der Fehlerfarbe; ohne Rand ist die berechnete Randfarbe dann
  // `currentColor`, also ebenfalls die Fehlerfarbe. Nur die Prüfung auf Breite und Stil meldet das fehlende Rot.
  const hits = await brokenFinds(
    "kassenbuch-erfassen-panel-feldfehler",
    PC_WIDTH,
    14,
    ".input-field.input-invalid-edge { border-width: 0 !important; }"
  );
  const report = hits.map(formatViolation).join("\n");
  assert.ok(hits.some((v) => v.selector.includes("capture-amount") && v.value.startsWith("ohne Fokus: kein Rand")), report);
});

test("[layout] Gegenbeweis Invariante 14: ein Feld mit Fehlerklasse ohne aria-invalid wird gemeldet", async () => {
  // Verliert ein Aufrufer `AriaInvalid`, fände die Auswahl über `aria-invalid` das Feld nicht mehr und die Invariante
  // bliebe still grün. Hier verliert das abgelehnte Betragsfeld im Panel das Attribut, die Klassen bleiben.
  const hits = await brokenRun("kassenbuch-erfassen-panel-feldfehler", PC_WIDTH, 14, null, (page) =>
    page.locator('[data-testid="capture-amount"] input').evaluate((el) => el.removeAttribute("aria-invalid"))
  );
  const report = hits.map(formatViolation).join("\n");
  assert.ok(
    hits.some((v) => v.selector.includes("capture-amount") && v.value === 'Fehlerklasse input-invalid input-invalid-edge ohne aria-invalid="true"'),
    report
  );
  const clean = await runState(browser, baseUrl, stateNamed("kassenbuch-erfassen-panel-feldfehler"), PC_WIDTH, { checks: [14] });
  assert.deepEqual(clean.map(formatViolation), [], "mit aria-invalid keine Meldung");
});

// Invariante 15 (ledger-zqst5): je ein Bruch der haftenden Zone im Kassenbuch, gemessen nur für Invariante 15.
test("[layout] Gegenbeweis Invariante 15: eine Suche, die mitscrollt, ohne Hintergrund oder anders als die Filterleiste haftet, leere Fläche trägt, mit Tastatur das Bild füllt oder die Kontowahl mitnimmt, wird gemeldet", { timeout: 240000 }, async () => {
  const withChip = "kassenbuch-handy-gescrollt";
  const withoutFilter = "kassenbuch-handy-gescrollt-ohne-filter";
  const cases = [
    // Ohne `position: sticky` scrollt die Zone mit der Liste weg (der Zustand vor ledger-zqst5).
    [withChip, ".ledger-handy-filters { position: static !important; }", (v) => v.value.includes("nicht ganz im Bild")],
    [withChip, ".ledger-handy-filters { background: transparent !important; }", (v) => v.value.includes("kein Hintergrund")],
    // Durchscheinend ohne Unschärfe lässt die Zeilen lesbar durch (Styleguide §7.3 verlangt Backdrop-Blur).
    [withChip, ".ledger-handy-filters { backdrop-filter: none !important; -webkit-backdrop-filter: none !important; }", (v) => v.value.includes("ohne Unschärfe")],
    // Die eigene deckende Regel aus der ersten Fassung von ledger-zqst5: anders als die Schwesterleisten (Entscheidung
    // Roman, Blur wie die anderen).
    [withChip, ".ledger-handy-filters { background: var(--bg-app) !important; backdrop-filter: none !important; -webkit-backdrop-filter: none !important; }", (v) => v.value.includes("anders als .ledger-filter-bar")],
    // Ein Format, das die Messung nicht liest, gilt nicht stillschweigend als deckend.
    [withChip, ".ledger-handy-filters { background: oklch(0.98 0 0 / 0.85) !important; }", (v) => v.value.includes("unbekanntem Format")],
    // Leere Fläche unten in der Zone (etwa eine leere Chip-Zeile mit fester Höhe), ohne Filter wie mit Chip.
    [withoutFilter, '.ledger-handy-filters::after { content: ""; display: block; height: 40px; }', (v) => v.value.includes("leere Fläche in der Zone")],
    [withChip, '.ledger-handy-filters::after { content: ""; display: block; height: 40px; }', (v) => v.value.includes("leere Fläche in der Zone")],
    // Etwas Unsichtbares hängt unter der Zone und fängt die Treffer ab: 8 px darunter liegt keine Zeile.
    [withChip, '.ledger-handy-filters::after { content: ""; position: absolute; top: 100%; left: 0; right: 0; height: 40px; }', (v) => v.value.includes("keine Zeile der Liste")],
    // Nur im halbierten Viewport der offenen Tastatur (422 px hoch) wächst die Zone über das ganze Bild.
    [withChip, "@media (max-height: 500px) { .ledger-handy-filters { padding-bottom: 400px !important; } }", (v) => v.value.startsWith("bei offener Tastatur: ") && v.value.includes("füllt das Bild")],
    // Die Kontowahl haftet weiter unten, ohne die Zone zu verdecken: gemeldet nur, weil sie wegscrollen soll. (Die Tabs
    // taugen dafür nicht: ihr Behälter ist nur so hoch wie sie, `sticky` griffe nicht.)
    [withChip, '[data-testid="ledger-account-field"] { position: sticky !important; top: 200px; z-index: 0; }', (v) => v.value.replace("bei offener Tastatur: ", "").startsWith("haftet, soll wegscrollen"), { only: true }],
    // Scrollt die Seite nicht, bliebe die Invariante sonst still grün.
    [withChip, "body { overflow: hidden !important; } html { overflow: hidden !important; }", (v) => v.value.includes("die Seite scrollt nicht")],
    // Am PC: ohne `position: sticky` scrollt die Filterleiste samt Suche weg.
    ["kassenbuch-pc-gescrollt", ".ledger-filter-bar { position: static !important; }", (v) => v.value.includes("nicht ganz im Bild")],
  ];
  for (const [state, css, expected, { only = false } = {}] of cases) {
    const width = state === "kassenbuch-pc-gescrollt" ? PC_WIDTH : HANDY_WIDTH;
    const hits = await brokenRun(state, width, 15, css);
    const report = hits.map(formatViolation).join("\n");
    assert.ok(hits.some(expected), `${state}: ${css}\n${report}`);
    // `only`: keine andere Meldung trägt den Fall (die Kontowahl verdeckt nichts).
    if (only) assert.ok(hits.every(expected), `nur diese Meldung: ${css}\n${report}`);
    for (const v of hits) assert.ok(v.state === state && v.width === width && v.selector && v.value, formatViolation(v));
  }
  for (const [state, width] of [[withChip, HANDY_WIDTH], [withoutFilter, HANDY_WIDTH], ["kassenbuch-pc-gescrollt", PC_WIDTH]]) {
    const clean = await runState(browser, baseUrl, stateNamed(state), width, { checks: [15] });
    assert.deepEqual(clean.map(formatViolation), [], `${state}: ohne das CSS keine Meldung`);
  }
});

test("[layout] Gegenbeweis Invariante 16: ein Fokusring außen an einer Leiste mit overflow-hidden meldet den Schnitt", async () => {
  // Review-Lauf über factsheets-rxszj: `Segmented.viewCompact` schneidet über `overflow-hidden` ab, der Ring des globalen
  // `*:focus-visible` (2 px Abstand) war oben, unten und an den Enden weg. Das CSS hier stellt den Stand vor dem Fix her.
  const hits = await brokenFinds("steckbriefe", PC_WIDTH, 16, ".segmented-compact button:focus-visible { outline-offset: 2px !important; }");
  const report = hits.map(formatViolation).join("\n");
  assert.ok(
    hits.some((v) => v.selector.includes("factsheet-sort") && v.selector.includes("nach Kategorie") && /links, oben, unten abgeschnitten/.test(v.value)),
    report
  );
});

test("[layout] Gegenbeweis Invariante 17: eine Sprung-Zeile mit Pfeil-Cursor meldet den Cursor, gesperrt mit Hand-Cursor auch", async () => {
  // design-system-mwbje: Tailwind 4 setzt für `button` keinen Hand-Cursor mehr, die Sprung-Zeilen im Steckbrief
  // („Kategorie „X“ im Budget ›“) zeigten am PC den Pfeil. Das CSS hier stellt den Stand vor der globalen Regel her.
  const css = '[data-testid="factsheet-jump-budget"] { cursor: default !important; }';
  const jump = (v) => v.selector.includes("factsheet-jump-budget");
  const lock = (page) =>
    page.locator('[data-testid="factsheet-jump-budget"]').evaluateAll((els) => els.forEach((el) => el.setAttribute("aria-disabled", "true")));
  const hits = await brokenFinds("steckbriefe-gewaehlt", PC_WIDTH, 17, css);
  assert.ok(hits.some((v) => jump(v) && v.value === "cursor default"), hits.map(formatViolation).join("\n"));
  // Gesperrt behält ein Knopf seinen Cursor (Styleguide §4): dasselbe CSS mit `aria-disabled` meldet nichts.
  const locked = await brokenRun("steckbriefe-gewaehlt", PC_WIDTH, 17, css, lock);
  assert.deepEqual(locked.filter(jump).map(formatViolation), []);
  // Die Gegenrichtung (Review-Lauf über design-system-mwbje): ein gesperrter Knopf mit Hand-Cursor wird gemeldet, so
  // fällt auf, wenn die Ausschlüsse der Regel in `styles.css` fehlen.
  const pointer = '[data-testid="factsheet-jump-budget"] { cursor: pointer !important; }';
  const lockedPointer = await brokenRun("steckbriefe-gewaehlt", PC_WIDTH, 17, pointer, lock);
  assert.ok(lockedPointer.some((v) => jump(v) && v.value === "gesperrt mit cursor pointer"), lockedPointer.map(formatViolation).join("\n"));
  // „Gesperrt mit Grund“ (`data-blocked-reason`, `Button.rowIconAction` Blocked) zeigt den Grund beim Klick und behält die
  // Hand (Roman, 2026-12-17): derselbe gesperrte Knopf mit dem Attribut meldet nichts.
  const reason = await brokenRun("steckbriefe-gewaehlt", PC_WIDTH, 17, pointer, (page) =>
    page.locator('[data-testid="factsheet-jump-budget"]').evaluateAll((els) =>
      els.forEach((el) => { el.setAttribute("aria-disabled", "true"); el.setAttribute("data-blocked-reason", ""); })
    )
  );
  assert.deepEqual(reason.filter(jump).map(formatViolation), []);
  // Am Handy gibt es keinen Cursor: dieselbe kaputte Seite meldet dort nichts. Die Zeile muss dabei sichtbar sein,
  // sonst prüfte der Teil nichts.
  const handy = await brokenRun("steckbriefe-gewaehlt", HANDY_WIDTH, 17, css, (page) =>
    page.locator('[data-testid="factsheet-jump-budget"]').filter({ visible: true }).first().waitFor()
  );
  assert.deepEqual(handy.map(formatViolation), []);
});

test("[layout] settle wartet nicht auf eine pausierte Animation", { timeout: 30000 }, async () => {
  const css = '[data-testid="budget-page"] { animation: sweep-paused 1s paused; } @keyframes sweep-paused { to { opacity: 0.5; } }';
  assert.deepEqual(await brokenRun("budget", HANDY_WIDTH, 1, css), []);
});

test("[layout] settle wirft, wenn die Lage nicht zur Ruhe kommt", { timeout: 30000 }, async () => {
  const css = "body { animation: sweep-grow 0.2s linear infinite alternate; } @keyframes sweep-grow { from { padding-bottom: 0; } to { padding-bottom: 2000px; } }";
  await assert.rejects(brokenRun("budget", HANDY_WIDTH, 1, css), (error) => {
    assert.match(error.message, new RegExp(`budget @ ${HANDY_WIDTH} px`));
    assert.match(error.message, /Lage steht nach 300 Frames nicht/);
    assert.match(error.message, /sweep-grow/);
    return true;
  });
});

// Review-Lauf über infrastructure-s4w7k: eine Zeitgrenze meldet `sweep` mit dem Selektor aus dem Call-Log, eine
// Wartebedingung mit Bugbezug mit ihrem eigenen Satz und dem Selektor aus `cause`.
test("[layout] Sweep-Meldung nennt bei einer Zeitgrenze den Selektor und behält den Satz eines Bugs", () => {
  // So steht es in Playwright: das Call-Log ist mit ANSI-Codes gedimmt.
  const timeout = new Error(
    "locator.waitFor: Timeout 20000ms exceeded.\nCall log:\n\u001b[2m  - waiting for locator('[data-testid=\"x\"]') to be visible\u001b[22m\n\u001b[2m  - waiting for more\u001b[22m\n"
  );
  assert.equal(errorLine(timeout), `locator.waitFor: Timeout 20000ms exceeded. (waiting for locator('[data-testid="x"]') to be visible)`);
  const wrapped = new Error("Bug ledger-vf6z5: kein Ladetext", { cause: timeout });
  assert.equal(errorLine(wrapped), `Bug ledger-vf6z5: kein Ladetext (waiting for locator('[data-testid="x"]') to be visible)`);
  assert.equal(errorLine(new Error("Lage steht nach 300 Frames nicht\nmehr")), "Lage steht nach 300 Frames nicht");
});
