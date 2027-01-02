// scripts/key-invariants.mjs
//
// Der Tasten-Sweep (design-system-gcpws, Styleguide §7.8 und §7.9): jede Liste mit Panel bei 1024 und 1440 px, für
// jede dieselben Invarianten. Die Regel selbst prüft .NET als Aufzählung (`src/Tests/ListKeysTests.fs`); hier steht nur,
// was der echte DOM zeigt: ob die Taste am Dokument ankommt, ob ein Druck genau einen Schritt macht, ob Fokus,
// Ebenen und Scrollen stimmen.
//
// Invarianten (Bestandsaufnahme 2026-11-15, Abschnitt 5):
//   T1 Ohne Auswahl wählt ↓ die erste und ↑ die letzte Zeile; nach einem Mausklick auf eine Zeile (Fokus auf `body`)
//      wählt ↓ die nächste, ↑ die vorige, und das Panel zeigt sie.
//   T2 Ein Druck, ein Schritt, auch wenn `Tabs` den Fokus hat.
//   T3 Aus der Suche wirken ↑↓ auf die Liste, im Textfeld nicht; mit Alt, Strg oder Cmd nichts.
//   T4 Ein Zeichen ohne Feldfokus landet in der Suche, wo die Liste es so will; im Kassenbuch nicht (F9).
//   T5 Oberste Ebene zuerst: bei offenem Picker (mit der Tastatur geöffnet) ändert ↓ die Liste nicht; Esc schließt nur
//      den Picker, der Fokus steht danach auf dem Auslöser.
//   T6 Esc ohne Ebene: erst das Panel, die Auswahl bleibt; dann die Auswahl (ADR 0096).
//   T7 Die gewählte Zeile steht nach dem Schritt im Bild.
//   T8 Unter 1024 px gibt es keine Seitentasten (§7.8 „Wann nicht“): ↓ wählt nichts und öffnet kein Sheet.
//   T10 Ein Popover im Kopf einer Seite oder das Panel der Reports (`POPOVERS`, Läufer `runPopover`): sein Auslöser ist mit Tab erreichbar, Esc
//      schließt es, mit der Tastatur geöffnet wie nach einem Klick hinein, und der Fokus steht danach auf dem Auslöser.
//      Im Zeitraum-Menü der Reports dazu ↑↓ und Enter (`runPeriodKeys`).
//   T11 Ein Knopf, der beim Drücken gesperrt wird, behält den Fokus (› der Reports, `runStepFocus`).
//   T9 Esc in einem Dialog schließt genau eine Stufe (§7.8 Punkt 6): erst den offenen Picker oder das Feld, der Dialog
//      bleibt (steht der Fokus danach in einem Feld, verlässt das nächste Esc nur das Feld); das Esc danach schließt
//      den Dialog, der Fokus steht dann auf dem Auslöser (`DIALOG_STEPS`, eigener Läufer `runDialogSteps`).
//
// Auswahl-Dialoge (§7.9, eigener [fokus]-Test):
//   P1 Beim Öffnen mit feinem Zeiger steht der Fokus in der Suche (kurze Auswahl ohne Suche: auf der gewählten Option).
//   P2 ↓ markiert eine Option (`aria-activedescendant` zeigt auf sie, bzw. der Fokus wandert).
//   P3 Enter wählt genau einmal.

import { heightFor, settle } from "./layout-invariants.mjs";
import { stateNamed } from "./layout-states.mjs";
import { depotPositionsState } from "./depot-fixture.mjs";

/// Breiten des Sweeps: 1024 (Kompaktliste, Karten) und 1440 (Tabellen).
export const KEY_WIDTHS = [1024, 1440];
/// Unter 1024 px (Rail, ohne Panel) für T8.
export const NO_PANEL_WIDTH = 900;

const frames = (page) => page.evaluate(() => new Promise((done) => requestAnimationFrame(() => requestAnimationFrame(done))));

/// Wartet, bis `read()` etwas anderes als `before` liefert, höchstens kurz; liefert den letzten Wert. Eine Taste ohne
/// Wirkung ändert nichts, dann zählt der Wert nach der Wartezeit.
async function after(page, read, before, { ms = 600 } = {}) {
  const until = Date.now() + ms;
  let value = await read(page);
  while (value === before && Date.now() < until) {
    await frames(page);
    value = await read(page);
  }
  // Noch zwei Bilder: ein zweiter Schritt aus demselben Druck käme jetzt.
  await frames(page);
  return read(page);
}

const textOf = (locator) => locator.evaluateAll((els) => els.map((el) => (el.getAttribute("aria-label") || el.textContent || "").replace(/\s+/g, " ").trim()));
const plainTextOf = (locator) => locator.evaluateAll((els) => els.map((el) => (el.textContent || "").replace(/\s+/g, " ").trim()));
const focusInside = (page, selector) => page.evaluate((s) => !!document.activeElement?.closest(s), selector);
/// Setzt den Fokus auf ein Element der Ebene (`layer.focusInside`) und bricht ab, wenn er dort nicht ankommt: sonst
/// prüfte der Rücksprung nichts.
async function focusInLayer(page, layer) {
  await layer.focusInside(page);
  if (!(await page.evaluate(() => !!document.activeElement?.closest('[data-layer="dialog"]')))) throw new Error(`der Fokus steht nach focusInside nicht in der Ebene ${layer.name}`);
}

// ============================================================
// Die Listen
// ============================================================

/// Eine Liste mit Panel: `state` aus `layout-states.mjs` (Route und Mocks), `rows(page)` die sichtbaren Zeilen in
/// Reihenfolge, `current(page)` die gewählte Zeile (oder null), `click(page, name)` ein Mausklick auf die Zeile,
/// `panelShows(page)` was das Panel zeigt (null ohne Ding). Optional: `search` (Selektor des Suchfelds),
/// `typesIntoSearch`, `overviewShown` (T6: steht nach dem Esc die Übersicht im Panel), `textField` (öffnet ein Feld, in dem die Pfeile dem Cursor gehören), `tabs` (Tab-Leiste im
/// Panel), `layer` (öffnet einen Picker, liefert den Auslöser), `selection` (Mehrfachauswahl: wählt eine Zeile per
/// Kästchen, zählt die gewählten), `arrows: false` (die Liste belegt die Pfeile nicht, F5).
export const LISTS = [
  {
    name: "kassenbuch",
    state: "kassenbuch",
    // Die Kompaktliste mit Maus hat auch unter 1024 px Tasten (ledger-compact-mouse.test.mjs), T8 gilt hier nicht.
    keysWithoutPanel: true,
    currentRow: '[data-keyboard-focus="true"]',
    rows: (page) => textOf(page.getByRole("checkbox", { name: /auswählen$/ }).locator("visible=true")).then((names) => names.filter((n) => !n.startsWith("Alle")).map((n) => n.replace(/ auswählen$/, ""))),
    current: (page) =>
      page.evaluate(() => {
        const row = [...document.querySelectorAll('[data-keyboard-focus="true"]')].find((el) => el.offsetParent !== null);
        const box = row?.querySelector('[role="checkbox"]');
        return box ? box.getAttribute("aria-label").replace(/ auswählen$/, "") : null;
      }),
    click: async (page, name) => {
      const tableRow = page.locator("table tbody tr", { hasText: name }).locator("visible=true");
      if ((await tableRow.count()) > 0) await tableRow.first().locator("td").nth(2).click();
      else await page.getByText(name, { exact: true }).locator("visible=true").first().click();
    },
    panelShows: (page) =>
      page.evaluate(() => {
        const panel = document.querySelector('[data-testid="ledger-detail-panel"]');
        const label = panel?.getAttribute("aria-label") ?? "";
        return label.startsWith("Detail ") ? label.slice("Detail ".length) : null;
      }),
    // ledger-dxxj7: nach dem Esc, das das Detail schließt, zeigt das Panel die Übersicht (ledger-rd7gb).
    overviewShown: (page) => page.getByTestId("ledger-panel-overview").filter({ visible: true }).count().then((n) => n > 0),
    // Ohne offenes Detail markiert ↓ nur die Zeile, das Panel folgt erst einem geöffneten Detail (ADR 0096).
    panelFollowsArrows: "after-click",
    search: '[data-testid="ledger-search"] input',
    typesIntoSearch: false,
    // Die Leertaste wählt die markierte Zeile, deren Detail offen ist (§7.7); die Leiste steht fest unten.
    selection: {
      choose: (page) => page.keyboard.press(" "),
      count: (page) =>
        page.evaluate(() => {
          const bar = [...document.querySelectorAll(".selection-bar")].find((el) => el.checkVisibility());
          const match = bar?.innerText.match(/(\d+) ausgewählt/);
          return match ? Number(match[1]) : 0;
        }),
    },
  },
  {
    name: "regeln",
    state: "regeln",
    currentRow: '[data-testid="rule-row"][aria-current="true"]',
    rows: (page) => textOf(page.locator('[data-testid="rule-row"]:visible button[aria-label^="Regel bearbeiten: "], [data-testid="rule-row"]:visible[aria-label^="Regel bearbeiten: "]')).then((names) => names.map((n) => n.replace(/^Regel bearbeiten: /, ""))),
    current: (page) =>
      page.evaluate(() => {
        const row = [...document.querySelectorAll('[data-testid="rule-row"][aria-current="true"]')].find((el) => el.offsetParent !== null);
        const label = (row?.querySelector('[aria-label^="Regel bearbeiten: "]') ?? row)?.getAttribute("aria-label");
        return label ? label.replace(/^Regel bearbeiten: /, "") : null;
      }),
    // Über den Namen der Zeile, nicht ihren Text: „vor „…““ nennt auch andere Regeln.
    click: (page, name) => page.getByRole("button", { name: `Regel bearbeiten: ${name}`, exact: true }).click(),
    panelShows: (page) => page.evaluate(() => (document.querySelector('[data-testid="rule-form"]') ? "Regel" : null)),
    panelFollowsArrows: "always",
    // categorization-k57rh: die Suche über der Liste; die Kategorien stehen im Zustand `regeln` offen.
    search: '[data-testid="rules-search"] input',
    typesIntoSearch: true,
    textField: async (page) => {
      const field = page.locator('[data-testid="rule-form"] input[type="text"], [data-testid="rule-form"] input:not([type])').first();
      await field.focus();
      return field;
    },
    layer: {
      open: async (page) => {
        const trigger = page.locator('[data-testid="rule-category"]');
        await trigger.focus();
        await page.keyboard.press("Enter");
        await page.locator('[role="option"]').first().waitFor();
        return trigger;
      },
      isOpen: (page) => page.locator('[role="listbox"]').filter({ visible: true }).count().then((n) => n > 0),
    },
  },
  {
    name: "budget",
    state: "budget",
    currentRow: '[data-testid="budget-category-row"][aria-current="true"]',
    rows: (page) => plainTextOf(page.locator('[data-testid="budget-category-row"]:visible [data-testid="budget-category-name"]')),
    current: (page) =>
      page.evaluate(() => {
        const row = [...document.querySelectorAll('[data-testid="budget-category-row"][aria-current="true"]')].find((el) => el.offsetParent !== null);
        return row?.querySelector('[data-testid="budget-category-name"]')?.textContent.replace(/\s+/g, " ").trim() ?? null;
      }),
    // Der Klick trifft den Namensknopf in der Zeile: schaltete der Name selbst noch einmal um (zweiter
    // `CategoryRowClicked`, budgeting-me13q), wählte der Klick sofort wieder ab, und T1 meldet die fehlende Auswahl.
    click: (page, name) =>
      page
        .locator('[data-testid="budget-category-row"]:visible [data-testid="budget-category-name"]')
        .filter({ hasText: name })
        .first()
        .click(),
    // budgeting-me13q: nach dem Esc, das die Auswahl aufhebt, zeigt das Panel die Übersicht des Monats.
    overviewShown: (page) => page.getByTestId("budget-panel-overview").filter({ visible: true }).count().then((n) => n > 0),
    panelShows: (page) => page.locator('aside[data-testid="budget-inspector"] h2').first().textContent({ timeout: 300 }).catch(() => null).then((t) => t?.trim() ?? null),
    panelFollowsArrows: "always",
    search: '[data-testid="budget-category-search"] input',
    typesIntoSearch: true,
    tabs: {
      tablist: '[data-testid="budget-inspector"] [role="tablist"]',
      selected: (page) => page.locator('[data-testid="budget-inspector"] [role="tab"][aria-selected="true"]').first().textContent().then((t) => t.trim()),
    },
    textField: async (page) => {
      const field = page.locator('[data-testid="assign-field"] input:visible').first();
      await field.focus();
      return field;
    },
    // Ein Klick auf einen Filter lässt den Fokus auf dem Knopf: ↓ wählt trotzdem die erste Zeile.
    pageButton: (page) => page.locator('[data-testid="budget-filter"] button').first(),
    layers: [
      {
        name: "Targets anwenden",
        open: async (page) => {
          const trigger = page.locator('[data-testid="month-start-apply"]:visible');
          await trigger.click();
          await page.locator('[data-testid="targets-total"]:visible').waitFor();
          return trigger;
        },
        isOpen: (page) => page.locator('[data-testid="targets-total"]').filter({ visible: true }).count().then((n) => n > 0),
        // Regressionstest (Test-Doktrin Punkt 8, design-system-m4e7q): per Mausklick geöffnet steht der Fokus nicht im
        // Dialog, und `Modal.fs` wertete `CloseOnEscape` nicht aus. Esc schloss den Dialog nicht, der Sweep meldete
        // „die Ebene Targets anwenden bleibt offen“. Seit dem Fix schließt `Modal` bei Esc am Dokument und gibt den
        // Fokus an den Auslöser zurück.
        // Rücksprung (design-system-m4e7q, Review): `Modal` zieht den Fokus nicht in den Dialog, nach dem Klick bliebe er
        // auf dem Auslöser und der Rücksprung liefe nie. Deshalb steht er vor dem Esc auf „Abbrechen“ im Dialog, das mit
        // ihm verschwindet; erst `Modal` setzt ihn dann von `body` zurück auf den Auslöser.
        focusInside: (page) => page.locator('[data-testid="targets-dialog"]').getByRole("button", { name: "Abbrechen" }).focus(),
        // Schließen per Knopf: kein Rücksprung, der Rücksprung gilt nur nach Esc.
        closeButton: (page) => page.locator('[data-testid="targets-dialog"]').getByRole("button", { name: "Abbrechen" }),
        // Ein Element außerhalb des Dialogs, auf das ein Aufrufer den Fokus beim Schließen setzen könnte: dort bleibt er.
        elsewhere: '[data-testid="budget-filter"] button',
      },
      {
        // budgeting-h2brj: die kurze Auswahl des Wochentags im Tab Target, ein Dialog über dem Panel. Esc schließt nur sie,
        // der Fokus geht zurück aufs Feld.
        name: "Wochentag",
        open: async (page) => {
          const panel = page.locator('aside[data-testid="budget-inspector"]');
          await panel.locator('[data-testid="inspector-tabs"]').getByRole("tab", { name: "Target" }).click();
          await panel.getByRole("button", { name: "Woche", exact: true }).click();
          const trigger = panel.locator('[data-testid="target-weekday-field"]');
          await trigger.focus();
          await page.keyboard.press("Enter");
          await page.locator('[data-testid="target-weekday-options"] button').first().waitFor();
          return trigger;
        },
        isOpen: (page) => page.locator('[data-testid="target-weekday-options"]').filter({ visible: true }).count().then((n) => n > 0),
      },
    ],
    layer: {
      open: async (page) => {
        await page.locator('aside[data-testid="budget-inspector"]').getByRole("button", { name: "Abgeben", exact: true }).click();
        const trigger = page.locator('[data-testid="transfer-to"]:visible');
        await trigger.focus();
        await page.keyboard.press("Enter");
        await page.locator('[role="option"]:visible').first().waitFor();
        return trigger;
      },
      isOpen: (page) => page.locator('[role="listbox"]').filter({ visible: true }).count().then((n) => n > 0),
    },
  },
  {
    name: "kategorien",
    state: "kategorien",
    rows: (page) => textOf(page.locator('[data-testid="categories-row-name"]:visible')).then((names) => names.map((n) => n.replace(/ bearbeiten$/, ""))),
    current: (page) => page.locator('[data-testid="categories-panel"] input[type="text"], [data-testid="categories-panel"] input:not([type])').first().inputValue({ timeout: 300 }).catch(() => null),
    click: (page, name) => page.locator('[data-testid="categories-row-name"]:visible').filter({ hasText: name }).first().click(),
    panelShows: (page) => page.locator('[data-testid="categories-panel"]').count().then((n) => (n > 0 ? "Kategorie" : null)),
    panelFollowsArrows: "always",
    // G13: die Auswahl der Gruppe ist die oberste Ebene über dem Panel; Esc schließt nur sie, der Fokus geht aufs Feld.
    layer: {
      name: "Gruppe",
      open: async (page) => {
        const trigger = page.locator('[data-testid="categories-panel"] [data-testid="categories-group-field"]');
        await trigger.focus();
        await page.keyboard.press("Enter");
        await page.locator('[data-testid="categories-group-choice"] button').first().waitFor();
        return trigger;
      },
      isOpen: (page) => page.locator('[data-testid="categories-group-choice"]').filter({ visible: true }).count().then((n) => n > 0),
    },
    textField: async (page) => {
      const field = page.locator('[data-testid="categories-panel"] input[type="text"], [data-testid="categories-panel"] input:not([type])').first();
      await field.focus();
      return field;
    },
  },
  {
    // ledger-qj7tk: der Tab „Positionen“ eines Wertpapierkontos. ↑↓ markieren die Position, ein offenes Detail folgt;
    // Enter öffnet sie, Esc schließt das Detail (`positionKeyFor`).
    name: "positionen",
    state: depotPositionsState,
    // Der Name steht im ersten Element mit `title` der Zeile (dahinter kann „, alt“ mit eigenem `title` stehen).
    rows: (page) =>
      page.locator('[data-testid="depot-position-row"]:visible').evaluateAll((els) => els.map((el) => el.querySelector("[title]")?.textContent.replace(/\s+/g, " ").trim() ?? "")),
    // Die markierte Zeile, sonst die Position im Panel: die Liste neben dem Panel (unter 1280 px) zeigt eine per Klick
    // geöffnete Position nur im Panel (Skizze), der Cursor steht trotzdem dort (`positionCursor`).
    current: (page) =>
      page.evaluate(() => {
        const visible = (selector) => [...document.querySelectorAll(selector)].find((el) => el.offsetParent !== null);
        const row = visible('[data-testid="depot-position-row"][aria-selected="true"]');
        const name = row?.querySelector("[title]") ?? visible('[data-testid="ledger-panel-position"]')?.querySelector('[data-testid="detail-title"]');
        return name?.textContent.replace(/\s+/g, " ").trim() ?? null;
      }),
    click: (page, name) => page.locator('[data-testid="depot-position-row"]:visible').filter({ hasText: name }).first().click(),
    panelShows: (page) =>
      page.evaluate(() => {
        const panel = [...document.querySelectorAll('[data-testid="ledger-panel-position"]')].find((el) => el.offsetParent !== null);
        return panel?.querySelector('[data-testid="detail-title"]')?.textContent.trim() ?? null;
      }),
    overviewShown: (page) => page.getByTestId("ledger-panel-overview").filter({ visible: true }).count().then((n) => n > 0),
    panelFollowsArrows: "after-click",
  },
  {
    name: "targets-pruefen",
    state: "targets-pruefen",
    // F5: die Seite belegt nur Esc; ein Panel öffnet „Anpassen …“.
    arrows: false,
    rows: (page) => textOf(page.locator('[data-testid="target-check-row"]:visible')),
    current: () => Promise.resolve(null),
    open: async (page) => {
      await page.locator('[data-testid="target-check-row"]').filter({ hasText: "Essen" }).getByRole("button", { name: "Anpassen …" }).click();
      await page.locator('[data-testid="target-check-panel"]').waitFor();
    },
    panelShows: (page) => page.locator('[data-testid="target-check-panel"]').count().then((n) => (n > 0 ? "Anpassen" : null)),
  },
];

export const listNamed = (name) => LISTS.find((l) => l.name === name);

/// Der Zustand einer Liste: ein Name aus `layout-states.mjs` oder eine Funktion, die einen eigenen Zustand im selben
/// Format liefert.
const stateOf = (list) => (typeof list.state === "string" ? stateNamed(list.state) : list.state());

// ============================================================
// Dialog-Stufen (T9)
// ============================================================

/// Ein Dialog mit Stufen darin: `state` aus `layout-states.mjs` öffnet den Dialog, `isOpen(page)` sagt, ob er steht.
/// Jede Stufe öffnet sich in einer frischen Seite mit `open(page)` (Picker offen oder Fokus im Feld), `isOpen(page)`
/// sagt, ob sie noch steht. Ein neuer Dialog mit Picker bekommt hier einen Eintrag (prose-only, kein Test merkt einen
/// fehlenden).
///
/// design-system-m4e7q: Seit `Modal.view` Esc am Dokument selbst auswertet, hängen im Dialog „Neue Buchung“ der
/// Übersicht drei Handler an Esc (Picker, `CaptureDialogEscape`, `Modal`). Jeder, der die Taste nimmt, setzt
/// `preventDefault`, und `Modal` läuft als letzter. Fehlt das oder kippt die Reihenfolge, schließt ein Druck zwei
/// Stufen auf einmal (Picker und Dialog) oder ruft `CloseCapture` doppelt.
export const DIALOG_STEPS = [
  {
    name: "Neue Buchung auf der Übersicht",
    state: "uebersicht-erfassen",
    width: 1440,
    isOpen: (page) => page.locator('[data-layer="dialog"] [data-testid="capture-recent"]').count().then((n) => n > 0),
    // Der Knopf, der den Dialog geöffnet hat (`state.open` klickt ihn). Nach dem schließenden Esc steht der Fokus dort
    // (§7.8 Punkt 6), auch wenn `CaptureDialogEscape` das Esc genommen und den Dialog selbst geschlossen hat.
    trigger: (page) => page.getByRole("button", { name: "Neue Buchung" }).locator("visible=true").first(),
    steps: [
      {
        name: "Kontoliste",
        open: async (page) => {
          await page.locator('[data-layer="dialog"] [data-testid="capture-account"]').click();
          await page.locator('[data-layer="dialog"] [data-testid="capture-account-list"]').waitFor();
        },
        isOpen: (page) => page.locator('[data-testid="capture-account-list"]').count().then((n) => n > 0),
      },
      {
        name: "Kategorie-Picker",
        open: async (page) => {
          await page.locator('[data-layer="dialog"] [data-testid="capture-target"]').click();
          await page.locator('[data-layer="dialog"] [role="option"]').first().waitFor();
        },
        isOpen: (page) => page.locator('[data-layer="dialog"] [role="option"]').count().then((n) => n > 0),
      },
      {
        // Aus einem Feld verlässt Esc erst das Feld (`captureEscapeFor`), der Dialog bleibt.
        name: "Betragsfeld",
        open: (page) => page.locator('[data-layer="dialog"] [data-testid="capture-amount"] input').focus(),
        isOpen: (page) => page.evaluate(() => !!document.activeElement?.closest('[data-testid="capture-amount"]')),
      },
    ],
  },
];

// ============================================================
// Menüs im Kopf einer Seite (T10, budgeting-jjy6p)
// ============================================================

const openTrendTab = async (page) => {
  await page.getByRole("tab", { name: "Ausgabenentwicklung" }).click();
  await page.getByTestId("change-total").waitFor();
};

/// Ein Popover, das ein Knopf im Kopf einer Seite öffnet (ohne Liste und ohne Dialog darum): `state` aus
/// `layout-states.mjs` (nur Route und Mocks, `ready` wartet auf die Seite), `trigger` der Knopf, `isOpen` die offene
/// Ebene, `inside` ein Klick in das Popover, der es offen lässt. Mit `openFocus` steht der Fokus nach dem Öffnen mit der
/// Tastatur auf diesem Element (Rückfrage `confirmDanger`: auf „Abbrechen“).
export const POPOVERS = [
  {
    name: "Reports: Zeitraum",
    state: "reports",
    ready: (page) => page.locator('[data-testid="report-table"]').waitFor(),
    trigger: (page) => page.locator('[data-testid="report-period"]').locator("visible=true").first(),
    isOpen: (page) => page.locator('[data-testid="report-period-menu"]').count().then((n) => n > 0),
    inside: (page) => page.locator('[data-testid="report-period-from"]').focus(),
  },
  // ledger-xk67j: dieselbe Auswahl im Report „Vermögen“, mit eigenem Hörer für Esc.
  {
    name: "Vermögen: Zeitraum",
    state: "reports-vermoegen",
    ready: (page) => page.getByTestId("wealth-card").waitFor(),
    trigger: (page) => page.locator('[data-testid="report-period"]').locator("visible=true").first(),
    isOpen: (page) => page.locator('[data-testid="report-period-menu"]').count().then((n) => n > 0),
    inside: (page) => page.locator('[data-testid="report-period-from"]').focus(),
  },
  // budgeting-s0shb: der dritte Tab mit eigenem Hörer für Esc, das Menü und die Einzelheiten einer Kategorie im Panel (ab
  // 1280 px). Der Zustand öffnet „Vermögen“, `ready` wechselt den Tab.
  {
    name: "Ausgabenentwicklung: Zeitraum",
    state: "reports-vermoegen",
    ready: openTrendTab,
    trigger: (page) => page.locator('[data-testid="report-period"]').locator("visible=true").first(),
    isOpen: (page) => page.locator('[data-testid="report-period-menu"]').count().then((n) => n > 0),
    inside: (page) => page.locator('[data-testid="report-period-from"]').focus(),
  },
  {
    name: "Ausgabenentwicklung: Einzelheiten",
    state: "reports-vermoegen",
    widths: [1440],
    ready: openTrendTab,
    trigger: (page) => page.getByTestId("change-row").nth(1),
    isOpen: (page) => page.getByTestId("change-panel").count().then((n) => n > 0),
    inside: (page) => page.locator('[data-testid="change-panel"] h2').click(),
  },
  {
    name: "Reports: Kategorien",
    state: "reports",
    ready: (page) => page.locator('[data-testid="report-table"]').waitFor(),
    trigger: (page) => page.locator('[data-testid="report-categories"]').locator("visible=true").first(),
    isOpen: (page) => page.locator('[data-testid="report-category-filter"]').count().then((n) => n > 0),
    inside: (page) => page.locator('[data-testid="report-filter-category"]').first().click(),
  },
  // budgeting-rp097: das Panel mit den Buchungen zu einem Betrag. Auslöser ist die Zelle, Esc schließt das Panel und gibt
  // ihr den Fokus zurück (§7.8 Punkt 6), auch nach einem Klick in den Kopf des Panels. Nur bei 1440 px: die Reports
  // zeigen das Panel erst ab 1280 px, bei 1024 px öffnet der Klick das Sheet, das Esc selbst nimmt.
  {
    name: "Reports: Buchungen",
    state: "reports",
    widths: [1440],
    // Die Gruppen beginnen zu (budgeting-ys1w7): „Alltag“ aufklappen, damit „Essen auswärts“ steht.
    ready: async (page) => {
      const table = page.locator('[data-testid="report-table"]');
      await table.waitFor();
      await table.locator('[data-testid="report-row"][data-row-kind="group"]', { hasText: "Alltag" }).getByRole("button").click();
      await table.locator('[data-testid="report-row"]', { hasText: "Essen auswärts" }).waitFor();
    },
    trigger: (page) =>
      page.locator('[data-testid="report-row"]', { hasText: "Essen auswärts" }).locator('[data-testid="report-cell"]').nth(4),
    isOpen: (page) => page.locator('[data-testid="report-drill-panel"]').count().then((n) => n > 0),
    inside: (page) => page.locator('[data-testid="report-drill-title"]').click(),
  },
  // budgeting-hv4t8: die Erklärung zur Überziehung im Kopf der Budget-Seite, ab 1024 px ein Popover unter dem Knopf.
  // Esc schließt sie auch nach einem Klick auf ihren Titel (Fokus auf `body`), der Fokus geht zurück auf den Knopf.
  {
    name: "Budget: Erklärung zur Überziehung",
    state: "budget-kopf-bb-rechnet",
    ready: (page) => page.locator('[data-testid="budget-overspent"]').locator("visible=true").first().waitFor(),
    trigger: (page) => page.locator('[data-testid="budget-overspent"]').locator("visible=true").first(),
    isOpen: (page) => page.locator('[data-testid="budget-explanation"]').count().then((n) => n > 0),
    inside: (page) => page.locator('[data-testid="budget-explanation"] h2').click(),
  },
  // Unter 1024 px steht dieselbe Erklärung als Sheet: Esc schließt auch sie, der Fokus geht zurück auf den Knopf
  // (Verifier budgeting-hv4t8, Iteration 2: das Sheet hörte Esc nicht).
  {
    name: "Budget: Erklärung zur Überziehung als Sheet",
    state: "budget-kopf-bb-rechnet",
    widths: [900],
    ready: (page) => page.locator('[data-testid="budget-overspent"]').locator("visible=true").first().waitFor(),
    trigger: (page) => page.locator('[data-testid="budget-overspent"]').locator("visible=true").first(),
    isOpen: (page) => page.locator('[data-testid="budget-explanation"]').count().then((n) => n > 0),
    inside: (page) => page.locator('[data-testid="budget-explanation"] p').first().click(),
  },
  // ynab-sync-km6rx: an der Stelle der Rückfragen des Umschaltens auf „ohne YNAB“ die Rückfrage „Bank trennen?“ der
  // Karte Comdirect (`BottomSheet.confirmDanger` im Fluss der Karte): beim Öffnen hat „Abbrechen“ den Fokus, Esc bricht
  // ab, der Fokus geht auf „Bank trennen“ zurück. „Klick hinein“ setzt den Fokus auf „Abbrechen“: ein Klick auf den Text
  // ließe ihn auf `body` fallen, und Esc erreichte die Rückfrage nicht (sie hört Esc an sich selbst, nicht am Dokument).
  {
    name: "Einstellungen: Bank trennen?",
    state: "einstellungen",
    ready: (page) => page.locator('[data-testid="auto-fetch-switch"]').waitFor(),
    trigger: (page) => page.locator("[data-bank-disconnect] button"),
    isOpen: (page) => page.getByRole("alertdialog", { name: "Bank trennen?" }).count().then((n) => n > 0),
    inside: (page) => page.locator('[role="alertdialog"] [data-confirm-cancel] button').focus(),
    openFocus: (page) => page.locator('[role="alertdialog"] [data-confirm-cancel] button'),
  },
];

/// Die Wege, ein Popover zu öffnen, bevor Esc kommt: mit der Tastatur (Fokus auf dem Auslöser, Enter) und mit der Maus
/// samt einem Klick hinein (der Fokus steht dann im Popover).
const POPOVER_WAYS = ["Tastatur", "Klick hinein"];

/// Höchstdauer eines Laufs je Breite und Weg: ein Schritt, der hängt, wird ein Fehler mit Ort statt eines stillen
/// Wartens (budgeting-jjy6p, Iteration 2).
const POPOVER_RUN_MS = 60000;
/// Höchstdauer eines einzelnen Warte- oder Bedienschritts.
const POPOVER_STEP_MS = 10000;

/// `promise` oder ein Fehler mit `what` nach `ms`.
function bounded(promise, ms, what) {
  let timer;
  const timeout = new Promise((_, reject) => {
    timer = setTimeout(() => reject(new Error(`${what}: nach ${ms} ms keine Antwort`)), ms);
  });
  return Promise.race([promise, timeout]).finally(() => clearTimeout(timer));
}

/// T10 für ein Popover bei jeder Breite des Sweeps (oder den eigenen `widths` des Eintrags) und jedem Weg: der Auslöser ist mit Tab erreichbar, Esc schließt das
/// Popover, und der Fokus steht danach auf dem Auslöser (§7.8 Punkt 6). Liefert die Verletzungen wie `runList`.
export async function runPopover(browser, baseUrl, popover, { initScript = null, widths = KEY_WIDTHS } = {}) {
  const state = stateNamed(popover.state);
  const found = [];
  for (const width of popover.widths ?? widths) {
    for (const way of POPOVER_WAYS) {
      const where = `${popover.name} @ ${width} px (${way})`;
      const report = (value) => found.push({ list: popover.name, width, inv: "T10", key: "Escape", value: `${way}: ${value}` });
      const context = await browser.newContext({ viewport: { width, height: heightFor(width) } });
      const page = await context.newPage();
      page.setDefaultTimeout(POPOVER_STEP_MS);
      const step = (promise, what) => bounded(promise, POPOVER_STEP_MS, `${where}: ${what}`);
      try {
        await bounded(
          (async () => {
            await page.route("**/api/**", (route) => route.fulfill({ status: 500, contentType: "application/json", body: '{"error":"im Sweep nicht gemockt"}' }));
            await state.mock(page);
            if (initScript) await page.addInitScript(initScript);
            await step(page.goto(`${baseUrl}/#${state.route}`, { waitUntil: "load" }), "Seite laden");
            await step(popover.ready(page), "Seite bereit");
            await step(settle(page, { where }), "Seite ruhig");
            const trigger = popover.trigger(page);
            // Der Auslöser ist ein Ziel der Tab-Folge (nicht `tabindex="-1"`, nicht gesperrt).
            if (!(await step(trigger.evaluate((el) => el.tabIndex >= 0 && !el.disabled), "Auslöser lesen"))) report("der Auslöser ist mit Tab nicht erreichbar");
            if (way === "Tastatur") {
              await step(trigger.focus(), "Auslöser fokussieren");
              await step(page.keyboard.press("Enter"), "Enter");
            } else {
              await step(trigger.click(), "Auslöser klicken");
            }
            await step(frames(page), "Bild abwarten");
            if (!(await step(popover.isOpen(page), "offen?"))) throw new Error(`${where}: das Popover ließ sich nicht öffnen`);
            if (way === "Tastatur" && popover.openFocus && !(await step(popover.openFocus(page).evaluate((el) => el === document.activeElement), "Fokus beim Öffnen lesen")))
              report("beim Öffnen steht der Fokus nicht auf dem vorgesehenen Element");
            if (way === "Klick hinein") {
              await step(popover.inside(page), "Klick hinein");
              await step(frames(page), "Bild abwarten");
              if (!(await step(popover.isOpen(page), "offen?"))) throw new Error(`${where}: der Klick hinein schloss das Popover`);
            }
            await step(page.keyboard.press("Escape"), "Esc");
            await step(frames(page), "Bild abwarten");
            await step(frames(page), "Bild abwarten");
            if (await step(popover.isOpen(page), "offen?")) {
              report("Esc schloss das Popover nicht");
              return;
            }
            if (!(await step(trigger.evaluate((el) => el === document.activeElement), "Fokus lesen")))
              report(`nach Esc steht der Fokus nicht auf dem Auslöser, sondern auf ${await step(page.evaluate(() => document.activeElement?.getAttribute("data-testid") ?? document.activeElement?.tagName), "Fokus lesen")}`);
          })(),
          POPOVER_RUN_MS,
          where
        );
      } finally {
        await bounded(context.close(), POPOVER_STEP_MS, `${where}: Kontext schließen`).catch(() => {});
      }
    }
  }
  return found;
}

/// Eine frische Seite der Reports bei `width`, bereit und ruhig; `body(page, step)` läuft mit Zeitgrenze je Schritt und
/// im Ganzen. Für die Schritte nach T10 im Kopf der Reports.
async function onReportsPage(browser, baseUrl, where, { initScript = null, width = 1440 } = {}, body) {
  const state = stateNamed("reports");
  const context = await browser.newContext({ viewport: { width, height: heightFor(width) } });
  const page = await context.newPage();
  page.setDefaultTimeout(POPOVER_STEP_MS);
  const step = (promise, what) => bounded(promise, POPOVER_STEP_MS, `${where}: ${what}`);
  try {
    await bounded(
      (async () => {
        await page.route("**/api/**", (route) => route.fulfill({ status: 500, contentType: "application/json", body: '{"error":"im Sweep nicht gemockt"}' }));
        await state.mock(page);
        if (initScript) await page.addInitScript(initScript);
        await step(page.goto(`${baseUrl}/#${state.route}`, { waitUntil: "load" }), "Seite laden");
        await step(page.locator('[data-testid="report-table"]').waitFor(), "Seite bereit");
        await step(settle(page, { where }), "Seite ruhig");
        await body(page, step);
      })(),
      POPOVER_RUN_MS,
      where
    );
  } finally {
    await bounded(context.close(), POPOVER_STEP_MS, `${where}: Kontext schließen`).catch(() => {});
  }
}

const periodText = (page) => page.locator('[data-testid="report-period"]').innerText();
const focusedTestId = (page) => page.evaluate(() => document.activeElement?.getAttribute("data-testid") ?? document.activeElement?.tagName);

/// T10, Zeitraum-Menü als kurze Auswahl (§7.9, Review zu budgeting-jjy6p): mit der Maus geöffnet steht der Fokus auf der
/// gewählten Vorgabe, ↓ setzt ihn auf die nächste, Enter wählt sie und schließt das Menü. Liefert die Verletzungen.
export async function runPeriodKeys(browser, baseUrl, options = {}) {
  const width = options.width ?? 1440;
  const where = `Reports: Zeitraum-Menü @ ${width} px (↑↓ Enter)`;
  const found = [];
  const report = (key, value) => found.push({ list: "Reports: Zeitraum", width, inv: "T10", key, value });
  await onReportsPage(browser, baseUrl, where, { ...options, width }, async (page, step) => {
    await step(page.locator('[data-testid="report-period"]').click(), "Menü öffnen");
    await step(page.locator('[data-testid="report-period-menu"]').waitFor(), "Menü offen");
    await step(frames(page), "Bild abwarten");
    const focusedLabel = () => page.evaluate(() => document.activeElement?.closest('[data-testid="report-period-option"]')?.innerText ?? "");
    if (!(await step(focusedLabel(), "Fokus lesen")).startsWith("Letzte 6 Monate"))
      report("Öffnen", `der Fokus steht nicht auf der gewählten Vorgabe, sondern auf ${await step(focusedTestId(page), "Fokus lesen")}`);
    await step(page.keyboard.press("ArrowDown"), "↓");
    await step(frames(page), "Bild abwarten");
    if (!(await step(focusedLabel(), "Fokus lesen")).startsWith("Letzte 12 Monate")) {
      report("ArrowDown", "↓ setzt den Fokus nicht auf „Letzte 12 Monate“");
      return;
    }
    await step(page.keyboard.press("Enter"), "Enter");
    await step(page.locator('[data-testid="report-period-menu"]').waitFor({ state: "detached" }), "Menü zu").catch(() => report("Enter", "Enter schloss das Menü nicht"));
    if (!(await step(periodText(page), "Zeitraum lesen")).startsWith("Letzte 12 Monate")) report("Enter", "Enter wählte nicht „Letzte 12 Monate“");
  });
  return found;
}

/// T11 (Review zu budgeting-jjy6p): › behält den Fokus, wenn es beim Drücken gesperrt wird. Nach ‹ führt Enter auf ›
/// zurück in den laufenden Monat; › ist dann gesperrt (`aria-disabled`), der Fokus bleibt auf ihm. Mit `disabled` fiel
/// er auf `body`. Liefert die Verletzungen.
export async function runStepFocus(browser, baseUrl, options = {}) {
  const width = options.width ?? 1440;
  const where = `Reports: › @ ${width} px`;
  const found = [];
  await onReportsPage(browser, baseUrl, where, { ...options, width }, async (page, step) => {
    await step(page.locator('[data-testid="report-earlier"]').click(), "‹");
    await step(page.waitForFunction(() => document.querySelector('[data-testid="report-period"]')?.innerText.startsWith("Frei")), "Zeitraum frei");
    const later = page.locator('[data-testid="report-later"]');
    await step(later.focus(), "› fokussieren");
    const before = await step(periodText(page), "Zeitraum lesen");
    await step(page.keyboard.press("Enter"), "Enter");
    await step(page.waitForFunction((b) => document.querySelector('[data-testid="report-period"]')?.innerText !== b, before), "Zeitraum gewechselt");
    await step(frames(page), "Bild abwarten");
    const locked = await step(later.evaluate((el) => el.getAttribute("aria-disabled") === "true" || el.disabled), "Sperre lesen");
    if (!locked) found.push({ list: "Reports: ›", width, inv: "T11", key: "Enter", value: "› ist nach dem Schritt in den laufenden Monat nicht gesperrt" });
    if (!(await step(later.evaluate((el) => el === document.activeElement), "Fokus lesen")))
      found.push({ list: "Reports: ›", width, inv: "T11", key: "Enter", value: `der Fokus steht nicht mehr auf ›, sondern auf ${await step(focusedTestId(page), "Fokus lesen")}` });
  });
  return found;
}

/// T9 für einen Dialog: je Stufe eine frische Seite; Esc schließt die Stufe und lässt den Dialog stehen, steht der
/// Fokus danach in einem Feld, verlässt das nächste Esc nur das Feld, und das Esc danach schließt den Dialog. Liefert die Verletzungen wie `runList` (`list` ist der Name des Dialogs).
export async function runDialogSteps(browser, baseUrl, dialog, { initScript = null } = {}) {
  const state = stateNamed(dialog.state);
  const width = dialog.width;
  const found = [];
  const report = (value) => found.push({ list: dialog.name, width, inv: "T9", key: "Escape", value });
  for (const step of dialog.steps) {
    const context = await browser.newContext({ viewport: { width, height: heightFor(width) } });
    const page = await context.newPage();
    page.setDefaultTimeout(15000);
    try {
      await page.route("**/api/**", (route) => route.fulfill({ status: 500, contentType: "application/json", body: '{"error":"im Sweep nicht gemockt"}' }));
      await state.mock(page);
      if (initScript) await page.addInitScript(initScript);
      await page.goto(`${baseUrl}/#${state.route}`, { waitUntil: "load" });
      await state.open(page, { width, mobile: false });
      await settle(page, { where: `${dialog.name} @ ${width} px` });
      await step.open(page);
      if (!(await step.isOpen(page))) throw new Error(`${dialog.name}: die Stufe ${step.name} ließ sich nicht öffnen`);
      await page.keyboard.press("Escape");
      await frames(page);
      await frames(page);
      if (await step.isOpen(page)) report(`Esc schloss die Stufe ${step.name} nicht`);
      if (!(await dialog.isOpen(page))) {
        report(`Esc schloss mit der Stufe ${step.name} auch den Dialog`);
        continue;
      }
      // Geht der Fokus mit der Stufe zurück in ein Feld (etwa das Feld Kategorie), verlässt das nächste Esc erst das
      // Feld (`captureEscapeFor`), der Dialog bleibt.
      if (await page.evaluate(() => !!document.activeElement?.closest("input, textarea"))) {
        await page.keyboard.press("Escape");
        await frames(page);
        await frames(page);
        if (!(await dialog.isOpen(page))) {
          report(`nach der Stufe ${step.name} schloss Esc aus dem Feld den Dialog`);
          continue;
        }
        if (await page.evaluate(() => !!document.activeElement?.closest("input, textarea"))) report(`nach der Stufe ${step.name} verließ Esc das Feld nicht`);
      }
      await page.keyboard.press("Escape");
      await frames(page);
      await frames(page);
      if (await dialog.isOpen(page)) {
        report(`nach der Stufe ${step.name} schloss das nächste Esc den Dialog nicht`);
        continue;
      }
      // Regressionstest (design-system-m4e7q, Review): `CaptureDialogEscape` nahm das Esc, `Modal` sah nur
      // `defaultPrevented` und gab den Fokus nicht zurück, er fiel auf `body`.
      if (!(await dialog.trigger(page).evaluate((el) => el === document.activeElement)))
        report(`nach dem schließenden Esc (Stufe ${step.name}) steht der Fokus nicht auf dem Auslöser, sondern auf ${await page.evaluate(() => document.activeElement?.getAttribute("data-testid") ?? document.activeElement?.tagName)}`);
    } finally {
      await context.close();
    }
  }
  return found;
}

// ============================================================
// Läufer
// ============================================================

/// Eine Liste bei einer Breite: je Prüfung eine frische Seite. `initScript` nur für Gegenbeweise (bricht etwas, bevor
/// die App lädt). Liefert die Verletzungen `{ list, width, inv, key, value }`.
export async function runList(browser, baseUrl, list, width, { initScript = null, checks = null } = {}) {
  const state = stateOf(list);
  const found = [];
  const want = (inv) => (checks ?? ["T1", "T2", "T3", "T4", "T5", "T6", "T7"]).includes(inv);
  const report = (inv, key, value) => found.push({ list: list.name, width, inv, key, value });

  const fresh = async (fn) => {
    const context = await browser.newContext({ viewport: { width, height: heightFor(width) } });
    const page = await context.newPage();
    page.setDefaultTimeout(15000);
    try {
      await page.route("**/api/**", (route) => route.fulfill({ status: 500, contentType: "application/json", body: '{"error":"im Sweep nicht gemockt"}' }));
      await state.mock(page);
      if (initScript) await page.addInitScript(initScript);
      await page.goto(`${baseUrl}/#${state.route}`, { waitUntil: "load" });
      await state.open(page, { width, mobile: false });
      await settle(page, { where: `${list.name} @ ${width} px` });
      await fn(page);
    } finally {
      await context.close();
    }
  };
  const press = async (page, key, read = list.current) => {
    const before = await read(page);
    await page.keyboard.press(key);
    return after(page, read, before);
  };

  if (list.arrows === false) {
    // Nur Esc (F5): ↓ wählt nichts, Esc schließt das Panel.
    if (want("T6"))
      await fresh(async (page) => {
        await list.open(page);
        await page.keyboard.press("ArrowDown");
        await frames(page);
        if ((await list.panelShows(page)) === null) report("T6", "ArrowDown", "↓ schloss das Panel, die Seite belegt die Pfeile nicht");
        const shown = await press(page, "Escape", list.panelShows);
        if (shown !== null) report("T6", "Escape", `das Panel bleibt offen (${shown})`);
      });
    return found;
  }

  // T1 und T2: ohne Auswahl ↓ die erste, ↑ die letzte; nach Klick ↓ die nächste, ↑ die vorige, je genau ein Schritt.
  if (want("T1") || want("T2"))
    await fresh(async (page) => {
      const rows = await list.rows(page);
      if (rows.length < 3) throw new Error(`${list.name}: zu wenig Zeilen (${rows.length})`);
      const first = await press(page, "ArrowDown");
      if (first !== rows[0]) report("T1", "ArrowDown", `ohne Auswahl ${JSON.stringify(first)} statt der ersten Zeile ${JSON.stringify(rows[0])}`);
      // Ein Klick auf die schon gewählte Zeile wählt im Budget ab (budgeting-me13q). Steht sie schon (etwa nach einem
      // Doppelschritt im Gegenbeweis T2), bleibt der Klick weg, damit der folgende Schritt dasselbe misst.
      if (first !== rows[1]) await list.click(page, rows[1]);
      await after(page, list.current, first);
      await page.evaluate(() => document.activeElement?.blur());
      const next = await press(page, "ArrowDown");
      if (next !== rows[2]) report(next === rows[3] ? "T2" : "T1", "ArrowDown", `nach Klick auf ${JSON.stringify(rows[1])} steht ${JSON.stringify(next)} statt ${JSON.stringify(rows[2])}`);
      const shown = await list.panelShows(page);
      if (shown === null) report("T1", "ArrowDown", "das Panel zeigt nach dem Schritt nichts");
      const back = await press(page, "ArrowUp");
      if (back !== rows[1]) report(back === rows[0] ? "T2" : "T1", "ArrowUp", `zurück steht ${JSON.stringify(back)} statt ${JSON.stringify(rows[1])}`);
    });
  if (want("T1"))
    await fresh(async (page) => {
      const rows = await list.rows(page);
      const last = await press(page, "ArrowUp");
      if (last !== rows[rows.length - 1]) report("T1", "ArrowUp", `ohne Auswahl ${JSON.stringify(last)} statt der letzten Zeile ${JSON.stringify(rows[rows.length - 1])}`);
    });

  if (want("T1") && list.pageButton)
    await fresh(async (page) => {
      await list.pageButton(page).click();
      await frames(page);
      const rows = await list.rows(page);
      const first = await press(page, "ArrowDown");
      if (first !== rows[0]) report("T1", "ArrowDown", `mit Fokus auf einem Knopf der Seite ${JSON.stringify(first)} statt ${JSON.stringify(rows[0])}`);
    });

  // T2 mit Fokus auf den Tabs: ein Druck auf → wechselt genau einen Tab, die Zeile bleibt.
  if (want("T2") && list.tabs)
    await fresh(async (page) => {
      const rows = await list.rows(page);
      await list.click(page, rows[0]);
      const tabs = page.locator(list.tabs.tablist).first();
      await tabs.waitFor();
      const tabNames = await textOf(tabs.locator('[role="tab"]'));
      await tabs.locator('[role="tab"]').first().focus();
      const read = list.tabs.selected;
      const before = await read(page);
      const now = await press(page, "ArrowRight", read);
      const expected = tabNames[tabNames.indexOf(before) + 1];
      if (now !== expected) report("T2", "ArrowRight", `mit Fokus auf den Tabs steht ${JSON.stringify(now)} statt ${JSON.stringify(expected)}`);
      if ((await list.current(page)) !== rows[0]) report("T2", "ArrowRight", "→ auf den Tabs wechselte die Zeile");
    });

  // T3: aus der Suche wirken ↑↓, im Textfeld nicht, mit Alt, Strg oder Cmd nichts.
  if (want("T3"))
    await fresh(async (page) => {
      const rows = await list.rows(page);
      if (list.search) {
        await page.locator(list.search).locator("visible=true").first().focus();
        const fromSearch = await press(page, "ArrowDown");
        if (fromSearch !== rows[0]) report("T3", "ArrowDown", `aus der Suche ${JSON.stringify(fromSearch)} statt ${JSON.stringify(rows[0])}`);
        if (!(await focusInside(page, list.search.replace(/ input$/, "")))) report("T3", "ArrowDown", "der Fokus verließ die Suche");
        if (list.tabs) {
          // Aus der Suche wechselt → den Tab, der Cursor steht still (Bug Roman 2026-11-03).
          const field = page.locator(list.search).locator("visible=true").first();
          await field.type("e");
          const caret = await field.evaluate((el) => el.selectionStart);
          const tabNames = await textOf(page.locator(list.tabs.tablist).first().locator('[role="tab"]'));
          const before = await list.tabs.selected(page);
          const now = await press(page, "ArrowRight", list.tabs.selected);
          if (now !== tabNames[tabNames.indexOf(before) + 1]) report("T3", "ArrowRight", `aus der Suche steht der Tab ${JSON.stringify(now)}`);
          if ((await field.evaluate((el) => el.selectionStart)) !== caret) report("T3", "ArrowRight", "der Cursor in der Suche wanderte");
          await press(page, "ArrowLeft", list.tabs.selected);
          await field.fill("");
        }
        if (list.selection) {
          await page.keyboard.press("Shift+ArrowDown");
          await frames(page);
          if ((await list.selection.count(page)) !== 2) report("T3", "Shift+ArrowDown", `aus der Suche sind ${await list.selection.count(page)} statt 2 gewählt`);
        }
        await page.evaluate(() => document.activeElement?.blur());
        if (list.selection) {
          await page.keyboard.press("Escape");
          await page.keyboard.press("Escape");
          await frames(page);
        }
      }
      await list.click(page, rows[1]);
      await after(page, list.current, null);
      await page.evaluate(() => document.activeElement?.blur());
      for (const key of ["Alt+ArrowDown", "Control+ArrowDown", "Meta+ArrowDown"]) {
        const now = await press(page, key);
        if (now !== rows[1]) report("T3", key, `mit Zusatztaste wechselte die Zeile auf ${JSON.stringify(now)}`);
      }
      if (list.tabs) {
        // Alt+← gehört dem Browser (zurück), der Tab bleibt.
        await page.keyboard.press("ArrowRight");
        await frames(page);
        const tab = await list.tabs.selected(page);
        const now = await press(page, "Alt+ArrowLeft", list.tabs.selected);
        if (now !== tab) report("T3", "Alt+ArrowLeft", `mit Alt wechselte der Tab auf ${JSON.stringify(now)}`);
        await press(page, "ArrowLeft", list.tabs.selected);
      }
      if (list.textField) {
        await list.textField(page);
        const now = await press(page, "ArrowDown");
        if (now !== rows[1]) report("T3", "ArrowDown", `im Textfeld wechselte die Zeile auf ${JSON.stringify(now)}`);
      }
    });

  // T4: ein Zeichen ohne Feldfokus geht in die Suche, wo die Liste es so will (im Kassenbuch nicht, F9).
  if (want("T4") && list.search)
    await fresh(async (page) => {
      await page.evaluate(() => document.activeElement?.blur());
      await page.keyboard.press("e");
      await frames(page);
      const field = page.locator(list.search).locator("visible=true").first();
      const value = await field.inputValue();
      const focused = await focusInside(page, list.search.replace(/ input$/, ""));
      if (list.typesIntoSearch && (!focused || value !== "e")) report("T4", "e", `die Suche hat ${focused ? "" : "keinen Fokus und "}den Wert ${JSON.stringify(value)}`);
      if (!list.typesIntoSearch && (focused || value !== "")) report("T4", "e", `das Zeichen landete in der Suche (${JSON.stringify(value)}), F9`);
      if (!list.typesIntoSearch) {
        // „/“ setzt den Fokus in die Suche, das Zeichen steht nicht darin.
        await page.keyboard.press("/");
        await frames(page);
        if (!(await focusInside(page, list.search.replace(/ input$/, ""))) || (await field.inputValue()) !== "") report("T4", "/", "„/“ setzt den Fokus nicht in eine leere Suche");
      }
    });

  // T5: oberste Ebene zuerst, für jede Ebene der Liste.
  // Regressionstest (Test-Doktrin Punkt 8): Esc im CategoryPicker schloss die Auswahl, der Fokus fiel aber auf `body`
  // statt auf den Auslöser zurück (§7.8 Punkt 6). Fix in 6a2e3b9b (`returnTo` in `DesignSystem/CategoryPicker.fs`);
  // ohne den Rücksprung meldet die letzte Prüfung unten „der Fokus steht nicht auf dem Auslöser“.
  for (const layer of [list.layer, ...(list.layers ?? [])].filter(Boolean)) {
    if (!want("T5")) break;
    await fresh(async (page) => {
      const rows = await list.rows(page);
      await list.click(page, rows[0]);
      await after(page, list.current, null);
      const trigger = await layer.open(page);
      const now = await press(page, "ArrowDown");
      if (now !== rows[0]) report("T5", "ArrowDown", `bei offener Ebene ${layer.name ?? ""} wechselte die Zeile auf ${JSON.stringify(now)}`);
      if (layer.escape === false) return;
      if (layer.focusInside) await focusInLayer(page, layer);
      await page.keyboard.press("Escape");
      await frames(page);
      await frames(page);
      if (await layer.isOpen(page)) report("T5", "Escape", `die Ebene ${layer.name ?? ""} bleibt offen`);
      if ((await list.panelShows(page)) === null) report("T5", "Escape", "Esc schloss mit der Ebene auch das Panel");
      {
        const onTrigger = await trigger.evaluate((el) => el === document.activeElement || el.contains(document.activeElement));
        if (!onTrigger) report("T5", "Escape", `der Fokus steht nicht auf dem Auslöser, sondern auf ${await page.evaluate(() => document.activeElement?.tagName)}`);
      }
    });
    if (!layer.focusInside) continue;
    // Intakt-Fälle zum Rücksprung (design-system-m4e7q, Review): nach Schließen per Knopf bleibt der Fokus, wo der Klick
    // ihn ließ, und hat ein Aufrufer ihn beim Esc schon woanders hingesetzt, bleibt er dort.
    await fresh(async (page) => {
      const rows = await list.rows(page);
      await list.click(page, rows[0]);
      await after(page, list.current, null);
      const trigger = await layer.open(page);
      await focusInLayer(page, layer);
      await layer.closeButton(page).click();
      await frames(page);
      await frames(page);
      if (await layer.isOpen(page)) throw new Error(`${list.name}: der Knopf schloss die Ebene ${layer.name} nicht`);
      if (await trigger.evaluate((el) => el === document.activeElement)) report("T5", "Klick", `nach Schließen der Ebene ${layer.name} per Knopf sprang der Fokus auf den Auslöser`);
    });
    await fresh(async (page) => {
      const rows = await list.rows(page);
      await list.click(page, rows[0]);
      await after(page, list.current, null);
      await layer.open(page);
      await focusInLayer(page, layer);
      await page.evaluate((selector) => {
        window.addEventListener("keydown", (e) => { if (e.key === "Escape") document.querySelector(selector).focus(); }, { capture: true, once: true });
      }, layer.elsewhere);
      await page.keyboard.press("Escape");
      await frames(page);
      await frames(page);
      if (await layer.isOpen(page)) throw new Error(`${list.name}: Esc schloss die Ebene ${layer.name} nicht`);
      const onElsewhere = await page.evaluate((selector) => document.activeElement === document.querySelector(selector), layer.elsewhere);
      if (!onElsewhere) report("T5", "Escape", `der Fokus, den der Aufrufer beim Schließen der Ebene ${layer.name} gesetzt hatte, steht nicht mehr dort, sondern auf ${await page.evaluate(() => document.activeElement?.getAttribute("data-testid") ?? document.activeElement?.tagName)}`);
    });
  }

  // T6: Esc ohne Ebene schließt erst das Panel (die Auswahl bleibt), dann die Auswahl.
  if (want("T6"))
    await fresh(async (page) => {
      const rows = await list.rows(page);
      await list.click(page, rows[0]);
      await after(page, list.panelShows, null);
      if (list.selection) {
        await page.evaluate(() => document.activeElement?.blur());
        await list.selection.choose(page);
        await frames(page);
        if ((await list.selection.count(page)) !== 1) {
          report("T6", " ", "die Leertaste wählte die Zeile mit offenem Detail nicht");
          return;
        }
      }
      if ((await list.panelShows(page)) === null) throw new Error(`${list.name}: das Panel zeigt nach dem Klick nichts`);
      const shown = await press(page, "Escape", list.panelShows);
      if (shown !== null) report("T6", "Escape", `das Panel zeigt weiter ${JSON.stringify(shown)}`);
      else if (list.overviewShown && !(await list.overviewShown(page))) report("T6", "Escape", "das Panel zeigt danach nicht die Übersicht");
      if (list.selection) {
        if ((await list.selection.count(page)) !== 1) report("T6", "Escape", "das erste Esc hob die Auswahl auf, das Panel kommt zuerst (ADR 0096)");
        await page.keyboard.press("Escape");
        await frames(page);
        if ((await list.selection.count(page)) !== 0) report("T6", "Escape", "das zweite Esc hob die Auswahl nicht auf");
      }
    });

  // T7: nach vielen Schritten steht die gewählte Zeile im Bild.
  if (want("T7"))
    await fresh(async (page) => {
      const rows = await list.rows(page);
      let now = null;
      for (let i = 0; i < Math.min(rows.length, 14); i++) now = await press(page, "ArrowDown");
      if (!list.currentRow) return;
      // Das Scrollen darf weich sein: gemessen wird, wenn die Seite fünf Bilder lang steht.
      await page.evaluate(
        () =>
          new Promise((done) => {
            let last = -1;
            let still = 0;
            let left = 120;
            const tick = () => {
              const y = window.scrollY;
              still = y === last ? still + 1 : 0;
              last = y;
              if (still >= 5 || --left <= 0) done();
              else requestAnimationFrame(tick);
            };
            requestAnimationFrame(tick);
          })
      );
      const visible = await page.evaluate((selector) => {
        const row = [...document.querySelectorAll(selector)].find((el) => el.offsetParent !== null);
        if (!row) return null;
        const r = row.getBoundingClientRect();
        return r.top >= 0 && r.bottom <= window.innerHeight;
      }, list.currentRow);
      if (visible === false) report("T7", "ArrowDown", `die Zeile ${JSON.stringify(now)} steht nicht im Bild`);
    });

  return found;
}

/// T8: unter 1024 px wirken die Seitentasten nicht (§7.8 „Wann nicht“), ↓ wählt nichts und öffnet kein Sheet.
export async function runWithoutPanel(browser, baseUrl, list, { initScript = null } = {}) {
  const state = stateOf(list);
  const width = NO_PANEL_WIDTH;
  const context = await browser.newContext({ viewport: { width, height: heightFor(width) } });
  const page = await context.newPage();
  page.setDefaultTimeout(15000);
  const found = [];
  try {
    await page.route("**/api/**", (route) => route.fulfill({ status: 500, contentType: "application/json", body: '{"error":"im Sweep nicht gemockt"}' }));
    await state.mock(page);
    if (initScript) await page.addInitScript(initScript);
    await page.goto(`${baseUrl}/#${state.route}`, { waitUntil: "load" });
    await state.open(page, { width, mobile: false });
    await settle(page, { where: `${list.name} @ ${width} px` });
    await page.keyboard.press("ArrowDown");
    await frames(page);
    await frames(page);
    const sheets = await page.locator(".bottom-sheet.active").count();
    const current = await list.current(page);
    if (sheets > 0 || current !== null)
      found.push({ list: list.name, width, inv: "T8", key: "ArrowDown", value: sheets > 0 ? "ein Sheet öffnete sich" : `die Zeile ${JSON.stringify(current)} ist gewählt` });
  } finally {
    await context.close();
  }
  return found;
}

/// Alle Listen bei allen Breiten.
export async function keySweep(browser, baseUrl, lists = LISTS, { concurrency = 4, initScript = null, checks = null } = {}) {
  const jobs = lists.flatMap((list) => [...KEY_WIDTHS, ...(list.arrows === false || list.keysWithoutPanel ? [] : [NO_PANEL_WIDTH])].map((width) => ({ list, width })));
  const violations = [];
  const errors = [];
  let next = 0;
  const worker = async () => {
    while (next < jobs.length) {
      const { list, width } = jobs[next++];
      try {
        if (width === NO_PANEL_WIDTH) {
          if (!checks || checks.includes("T8")) violations.push(...(await runWithoutPanel(browser, baseUrl, list, { initScript })));
        } else violations.push(...(await runList(browser, baseUrl, list, width, { initScript, checks })));
      } catch (error) {
        errors.push(`${list.name} @ ${width}: ${error.message.split("\n")[0]}`);
      }
    }
  };
  await Promise.all(Array.from({ length: concurrency }, worker));
  return { violations, errors, runs: jobs.length };
}

export const formatKeyViolation = (v) => `${v.list} @ ${v.width} px, ${v.inv}, Taste ${v.key}: ${v.value}`;
