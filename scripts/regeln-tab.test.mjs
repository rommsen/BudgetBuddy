// scripts/regeln-tab.test.mjs
//
// categorization-n3sxw, categorization-eap1c: die Unterseite „Regeln“ des Kassenbuchs. Hier steht nur, was der Browser
// misst: der Fokus beim Tipp auf einen Umschalter und zwischen den Feldern, der Scrollstand der Buchungen nach „Regeln“ und zurück, dass die Frage nach dem
// Speichern und eine gespeicherte Regel ins Bild rollen (categorization-k57rh), die Pfeiltasten in der Auswahl der Frage und
// zwei Bug-Regressionen aus der früheren Regelseite (`rules-page-mobile.test.mjs`), die nur im echten DOM auftreten: Leertaste auf
// der Zeile, Mausdruck auf den Auslöser des Kategorie-Popovers. Liste, Formular, Muster-Test, Vorrang, Löschen mit Rückgängig und
// Tasten im Modell prüfen die .NET-Tests (`src/Tests/RulesListTests.fs`, `RulesByCategoryTests.fs`,
// `RulesPrecedenceClientTests.fs`), Trefferflächen, Picker im Sheet und die Zeile „gelöscht“ am Platz der
// Layout-Sweep (Zustände `regeln`, `regeln-panel`, `regeln-sheet-picker`, `regeln-geloescht`). Eine Regel über das
// Formular anlegen trägt `[flow:regel-aus-buchung]` (regel-aus-buchung.test.mjs); den eigenen Flow „Regel anlegen“ auf
// der Seite gibt es seit infrastructure-b2d9t nicht mehr.
//
// Ausführen: npm run test:scripts -- scripts/regeln-tab.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer } from "./screenshot-route.mjs";
import { stateNamed } from "./layout-states.mjs";
import { settle } from "./layout-invariants.mjs";
import {
  mockRulesPage, openRuleCategory, openRuleForm, ruleCategory, ruleCollision, ruleFixture, rulePrecedence, rulesUndecided,
} from "./rule-fixture.mjs";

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
const RULES = [ruleFixture(1, "Regel eins", "muster1", 1), ruleFixture(2, "Regel zwei", "muster2", 2)];
/// Kategorie 30 steht ganz unten in der Liste.
const CATEGORIES = Array.from({ length: 30 }, (_, i) => ruleCategory(i + 1, `Kategorie ${i + 1}`, "Alltag"));

/// Das Kassenbuch aus dem Layout-Sweep, dazu Regeln.
async function openLedger(width, height, touch, { rules = RULES, precedences = [] } = {}) {
  const context = await browser.newContext({ viewport: { width, height }, hasTouch: touch, isMobile: touch });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  await page.route("**/api/**", (r) => r.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht gemockt"}' }));
  await stateNamed("kassenbuch").mock(page);
  await mockRulesPage(page, { categories: CATEGORIES, rules, precedences });
  await page.goto(`http://127.0.0.1:${port}/#/ledger`, { waitUntil: "load" });
  await page.getByText("Bauhaus", { exact: true }).locator("visible=true").first().waitFor();
  await settle(page);
  return { context, page };
}

const rulesButton = (page) => page.getByRole("button", { name: "Regeln", exact: true });
const sheet = (page) => page.locator(".bottom-sheet.active");

// ADR 0005 Punkt 2: am Handy schließt ein Tipp auf einen Umschalter die Tastatur nicht (`Segment.KeepsFocus`), der
// Wechsel zwischen den Textfeldern lässt den Fokus in einem Feld.
// Das Betragsfeld öffnet die Zifferntastatur (`inputmode`), ohne Minus, das sie je nach App nicht hat.
test("[fokus] Am Handy bleibt der Fokus im Feld beim Tipp auf Wenn und Suchen in und beim Wechsel zwischen Name, Muster, Betrag und Muster testen", async () => {
  const { context, page } = await openLedger(412, 915, true);
  try {
    await rulesButton(page).tap();
    await page.locator('[data-testid="rule-new-block"]').tap();
    const form = sheet(page).locator('[data-testid="rule-form"]');
    await form.waitFor();
    const focused = () => page.evaluate(() => document.activeElement?.getAttribute("aria-label") ?? document.activeElement?.tagName);
    await form.getByLabel("Name", { exact: true }).tap();
    assert.equal(await focused(), "Name");
    await form.getByRole("button", { name: "Regex", exact: true }).tap();
    await form.getByRole("button", { name: "Memo", exact: true }).tap();
    assert.equal(await focused(), "Name", "Umschalter nimmt den Fokus nicht");
    await form.getByLabel("Muster", { exact: true }).tap();
    assert.equal(await focused(), "Muster");
    const amount = form.getByLabel("Betrag in €", { exact: true });
    await amount.tap();
    assert.equal(await focused(), "Betrag in €");
    assert.equal(await amount.getAttribute("inputmode"), "decimal", "Zifferntastatur");
    await form.getByLabel("Muster testen", { exact: true }).tap();
    assert.equal(await focused(), "Muster testen");
  } finally {
    await context.close();
  }
});

// Bug (Review zu categorization-k57rh): Kamen die Treffer erst bei offenem Formular an, baute React die Felder neu. Am Handy schloss
// sich die Tastatur, am PC gingen die nächsten Zeichen in die Suche.
test("[fokus] Kommen die Treffer beim Tippen an, bleibt der Fokus im Feld", async () => {
  const { context, page } = await openLedger(1440, 900, false);
  try {
    let answer;
    const held = new Promise((resolve) => (answer = resolve));
    await page.route("**/api/RulesApi/getRuleHits", async (r) => {
      await held;
      await json(r, { CountedSince: "2026-10-20T00:00:00", Rules: [] });
    });
    await rulesButton(page).click();
    await openRuleCategory(page, "Kategorie 1");
    await openRuleForm(page, "Regel eins");
    const form = page.locator('[data-testid="rule-form"]');
    for (const label of ["Muster", "Muster testen"]) await form.getByLabel(label, { exact: true }).evaluate((el) => (el.dataset.before = "ja"));
    await form.getByLabel("Muster", { exact: true }).focus();
    answer();
    await page.locator('[data-testid="rule-summary"]').waitFor();
    assert.equal(await page.evaluate(() => document.activeElement?.getAttribute("aria-label")), "Muster");
    for (const label of ["Muster", "Muster testen"]) {
      assert.equal(await form.getByLabel(label, { exact: true }).getAttribute("data-before"), "ja", `${label}: dasselbe Feld`);
    }
  } finally {
    await context.close();
  }
});

// GIVEN gescrollte Buchungen WHEN Roman „Regeln“ und dann „Zurück“ (oder Browser-Zurück) wählt THEN steht der Scrollstand
// wie vorher. Der Klick läuft per Skript, sonst rollte Playwright den Knopf erst ins Bild.
test("[scroll] Nach Regeln und zurück stehen die Buchungen am selben Scrollstand", async () => {
  const { context, page } = await openLedger(1440, 900, false);
  try {
    await page.evaluate(() => window.scrollTo({ top: 700, behavior: "instant" }));
    await page.waitForFunction(() => window.scrollY === 700);
    const before = await page.evaluate(() => window.scrollY);
    const ways = {
      Zurück: () => page.getByRole("button", { name: "Zurück zum Kassenbuch", exact: true }).click(),
      "Browser-Zurück": () => page.goBack(),
    };
    for (const [way, goBack] of Object.entries(ways)) {
      await page.getByTestId("ledger-rules-button").filter({ visible: true }).evaluate((button) => button.click());
      await page.locator('[data-testid="rules-table"]').waitFor();
      await goBack();
      await page.getByText("Bauhaus", { exact: true }).locator("visible=true").first().waitFor();
      await settle(page);
      const after = await page.evaluate(() => window.scrollY);
      assert.ok(Math.abs(after - before) <= 1, `${way}: vorher ${before}, nachher ${after}`);
    }
  } finally {
    await context.close();
  }
});

/// Wartet auf das Ende des nächsten `type`-Ereignisses und zwei Bilder danach: was der Klick auslöst, ist dann gerendert.
const afterNext = (page, type) =>
  page.evaluate((t) => new Promise((done) => window.addEventListener(t, () => requestAnimationFrame(() => requestAnimationFrame(done)), { once: true, capture: true })), type);

// Bug categorization-f955d: die Zeile reagierte nur auf Enter, nicht auf die Leertaste. Heute trägt jede Zeile einen
// echten Knopf „Regel bearbeiten: …“, in ihrer aufgeklappten Kategorie.
test("[tastatur] Enter und Leertaste auf einer Regelzeile öffnen die Regel, am PC und am Handy", async () => {
  for (const [width, height, touch] of [[1440, 900, false], [412, 915, true]]) {
    for (const key of ["Enter", "Space"]) {
      const { context, page } = await openLedger(width, height, touch);
      try {
        await rulesButton(page).click();
        await openRuleCategory(page, "Kategorie 1");
        const trigger = page.getByRole("button", { name: "Regel bearbeiten: Regel eins" }).locator("visible=true");
        await trigger.waitFor();
        await trigger.focus();
        await page.keyboard.press(key);
        const name = page.locator('[data-testid="rule-form"]:visible').getByLabel("Name", { exact: true });
        await name.waitFor();
        assert.equal(await name.inputValue(), "Regel eins", `${width} px, ${key}`);
      } finally {
        await context.close();
      }
    }
  }
});

// Bug budgeting-nfrds, dieselbe Konstruktion im Regel-Panel: der Mausdruck zählte als Klick außerhalb und schloss das
// Popover, der Klick öffnete es gleich wieder. Abwehr: `onMouseDown` mit `stopPropagation` um den Auslöser. Der Filter
// kürzt das Popover, damit der Auslöser liegen bleibt und der Klick ihn trifft.
test("[tastatur] Am PC schließt ein Mausklick auf den Auslöser das offene Kategorie-Popover der Regel", async () => {
  const { context, page } = await openLedger(1440, 900, false);
  try {
    await rulesButton(page).click();
    await openRuleCategory(page, "Kategorie 1");
    await openRuleForm(page, "Regel eins");
    const trigger = page.locator('[data-testid="rule-category"]:visible');
    await trigger.waitFor();
    await trigger.click();
    const hint = page.locator('[data-testid="category-picker-footer-hint"]');
    await hint.waitFor();
    await page.keyboard.type("zzzz");
    await page.locator('[role="option"]').first().waitFor({ state: "detached" });
    const clicked = afterNext(page, "click");
    await trigger.click();
    await clicked;
    assert.equal(await hint.count(), 0, "bleibt zu");
  } finally {
    await context.close();
  }
});

const fullyVisible = (locator) =>
  locator.evaluate((el) => {
    const box = el.getBoundingClientRect();
    const top = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
    return box.top >= 0 && box.bottom <= innerHeight && el.contains(top);
  });

// categorization-k57rh: GIVEN der Server meldet einen offenen Konflikt WHEN „Regel anlegen“ oder „Speichern“ getippt wird THEN rollt die
// Frage ins Bild, am Handy im Sheet, am PC im Panel; der Knopf lag am Ende des Formulars, die Frage darunter bliebe sonst ungesehen.
test("[scroll] Die Frage nach dem Vorrang rollt ins Bild, am Handy und am PC", async () => {
  for (const [width, height, touch] of [[412, 700, true], [1440, 700, false]]) {
    const { context, page } = await openLedger(width, height, touch);
    try {
      await page.route("**/api/RulesApi/updateRule", (r) =>
        json(r, rulesUndecided(ruleCollision(2, "Regel zwei", [2, "Kategorie 2"], 4, "Händler", "2026-12-12")))
      );
      await rulesButton(page).click();
      await openRuleCategory(page, "Kategorie 1");
      await openRuleForm(page, "Regel eins");
      await settle(page);
      await page.locator('[data-testid="rule-submit"]').click();
      const question = page.locator('[data-testid="rule-conflict"]');
      await question.waitFor();
      assert.ok(await page.locator('[data-testid="rule-submit"]').isDisabled(), "gesperrt bis zur Antwort");
      await settle(page);
      assert.ok(await fullyVisible(question), `${width} px: Frage im Bild`);
    } finally {
      await context.close();
    }
  }
});

// In der Auswahl wählt die Pfeiltaste die andere Antwort. Am PC ging sie sonst an die Liste: eine andere Regel öffnete sich, der
// Entwurf war weg (wie ledger-hg5m5 an den Umschaltern des Formulars aus einer Buchung).
test("[tastatur] Die Pfeiltasten wählen in der Frage die Antwort und wechseln nicht die Regel", async () => {
  const { context, page } = await openLedger(1440, 900, false);
  try {
    await page.route("**/api/RulesApi/updateRule", (r) =>
      json(r, rulesUndecided(ruleCollision(2, "Regel zwei", [2, "Kategorie 2"], 4, "Händler", "2026-12-12")))
    );
    await rulesButton(page).click();
    await openRuleCategory(page, "Kategorie 1");
    await openRuleCategory(page, "Kategorie 2");
    await openRuleForm(page, "Regel eins");
    await page.locator('[data-testid="rule-submit"]').click();
    // Der gesperrte Knopf verliert den Fokus. Lag er danach auf der Seite, öffnete die Pfeiltaste eine andere Regel.
    const options = page.locator('[data-testid="rule-conflict-option"]');
    await options.first().waitFor();
    await page.waitForFunction(() => document.activeElement?.getAttribute("data-testid") === "rule-conflict-option");
    const chosen = () => options.evaluateAll((els) => els.map((el) => el.getAttribute("aria-checked")));
    assert.deepEqual(await chosen(), ["false", "false"], "nichts vorgewählt");
    await page.keyboard.press("ArrowDown");
    assert.deepEqual(await chosen(), ["false", "true"], "nach unten");
    await page.keyboard.press("ArrowDown");
    assert.deepEqual(await chosen(), ["true", "false"], "am Ende von vorn");
    assert.equal(await page.locator('[data-testid="rule-form"]').getByLabel("Name", { exact: true }).inputValue(), "Regel eins", "dieselbe Regel");
  } finally {
    await context.close();
  }
});

// Bug (Review zu categorization-k57rh): `html` rollt weich. Nach jedem Sheet sprang die Seite am Handy nach oben und fuhr von dort
// an ihren alten Stand zurück (`Viewport.unlockBodyScroll`).
test("[scroll] Schließt am Handy ein Sheet, steht die Seite sofort wieder da, wo sie war", async () => {
  const rules = CATEGORIES.map((_, i) => ruleFixture(i + 1, `Regel ${i + 1}`, `muster${i + 1}`, i + 1));
  const { context, page } = await openLedger(412, 915, true, { rules });
  try {
    await rulesButton(page).tap();
    await page.locator('[data-testid="rule-new-block"]').scrollIntoViewIfNeeded();
    await settle(page);
    const before = await page.evaluate(() => window.scrollY);
    assert.ok(before > 500, `die Seite ist gerollt: ${before}`);
    await page.locator('[data-testid="rule-new-block"]').tap();
    await settle(page);
    await page.evaluate(() => {
      window.__seen = [];
      const watch = () => {
        if (!document.body.style.position) window.__seen.push(Math.round(window.scrollY));
        if (window.__seen.length < 20) requestAnimationFrame(watch);
      };
      watch();
    });
    await sheet(page).getByRole("button", { name: "Abbrechen" }).tap();
    await page.waitForFunction(() => window.__seen.length >= 20);
    assert.deepEqual(await page.evaluate(() => [...new Set(window.__seen)]), [Math.round(before)], "kein anderer Stand dazwischen");
  } finally {
    await context.close();
  }
});

// GIVEN die Seite steht unten am Knopf „Neue Regel“ WHEN eine Regel in der obersten Kategorie angelegt wird THEN geht sie auf und die
// neue Zeile steht im Bild. Bug (Review zu categorization-k57rh): Das Rollen lief, solange das Sheet die Seite festhielt, ins Leere.
test("[scroll] Eine angelegte Regel steht in ihrer aufgeklappten Kategorie im Bild", async () => {
  const rules = CATEGORIES.map((_, i) => ruleFixture(i + 1, `Regel ${i + 1}`, `muster${i + 1}`, i + 1));
  const { context, page } = await openLedger(412, 915, true, { rules, precedences: [rulePrecedence(1, 2)] });
  try {
    let created = 0;
    await page.route("**/api/RulesApi/createRule", (r) => {
      created += 1;
      return json(r, { Ok: ruleFixture(99, "Ganz oben", "oben", 1) });
    });
    await rulesButton(page).tap();
    await page.locator('[data-testid="rules-category-toggle"]').first().waitFor();
    await page.locator('[data-testid="rule-new-block"]').tap();
    const form = sheet(page).locator('[data-testid="rule-form"]');
    await form.getByLabel("Muster", { exact: true }).fill("oben");
    await form.locator('[data-testid="rule-category"]').tap();
    await sheet(page).getByRole("option", { name: "Kategorie 1", exact: true }).tap();
    await settle(page);
    // Nach der Wahl schluckt das Sheet kurz den nachlaufenden Klick (`Viewport.swallowNextClick`), deshalb tippen, bis es speichert.
    for (let attempt = 0; attempt < 5 && created === 0; attempt += 1) {
      await sheet(page).locator('[data-testid="rule-submit"]').tap();
      await settle(page);
    }
    const row = page.getByRole("button", { name: "Regel bearbeiten: Ganz oben", exact: true });
    await row.waitFor();
    await page.locator(".bottom-sheet.active").waitFor({ state: "detached" });
    await settle(page);
    assert.ok(await fullyVisible(row), "im Bild");
  } finally {
    await context.close();
  }
});
