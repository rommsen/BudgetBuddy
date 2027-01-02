// Zustände zum Vergleich Skizze gegen BB (infrastructure-xwkss): npm run skizze:vergleich -- categorization-k57rh <ansicht>
//
// Sieben Ansichten der Seite „Regeln“ und des Regel-Formulars (categorization-k57rh) und zwei der Karte im Durchgehen
// (categorization-gkrpn), mit den erfundenen Daten der Skizze.
//
// Die Skizze trägt nur an den Stellen der Task `data-testid`, der Rest ist die heutige Seite. In BB verliert deshalb vor dem
// Messen jede andere Kennung ihr Attribut. `Button.view` trägt immer die Klassen für gesperrt und beschäftigt und bei voller
// Breite `md:w-auto`, die Skizze zeigt nur den Ruhezustand.

import { mockReview, REVIEW_QUEUE, stateNamed } from "../../../scripts/layout-states.mjs";
import {
  mockRulesPage, openRuleCategory, openRuleForm, ruleCategory, ruleCollision, ruleConflict, ruleNewAmount, ruleFixture, ruleGuid, ruleHit, ruleHitSummary, rulePrecedence, rulesUndecided,
} from "../../../scripts/rule-fixture.mjs";

const GROUPS = [
  ["Alltag", ["Essen/Einkaufen", "Drogerie", "Essen auswärts", "Tanken"]],
  ["Wohnen", ["Haus & Garten", "Strom", "Handy", "Internet"]],
  ["Freizeit", ["Bücher", "Kino & Konzerte", "Spiele", "Streaming", "Sport"]],
  ["Einmal im Jahr", ["Versicherungen", "Vereine"]],
];
const NAMES = GROUPS.flatMap(([, names]) => names);
const no = (name) => NAMES.indexOf(name) + 1;
const at = (name) => [no(name), name];
const CATEGORIES = GROUPS.flatMap(([group, names]) => names.map((name) => ruleCategory(no(name), name, group)));

/// Name, Muster, Kategorie, Treffer, letzter Tag, Abweichungen.
const RULES = [
  ["Musterkauf", "musterkauf", "Essen/Einkaufen", 61, "2026-12-30"],
  ["Hofladen Grün", "hofladen gruen", "Essen/Einkaufen", 18, "2026-12-29"],
  ["Markt", "markt", "Essen/Einkaufen", 23, "2026-12-27"],
  ["Bäckerei Korn", "baeckerei korn", "Essen/Einkaufen", 14, "2026-12-24"],
  ["Getränke Quelle", "getraenke quelle", "Essen/Einkaufen", 5, "2026-12-12"],
  ["Musterkauf City", "musterkauf city", "Essen/Einkaufen", 0],
  ["Fischhaus", "fischhaus nord", "Essen/Einkaufen", 0],
  ["Drogerie Sonnig", "sonnig drogerie", "Drogerie", 9, "2026-12-22"],
  ["Pizzeria Forno", "forno", "Essen auswärts", 6, "2026-12-20"],
  ["Kantine", "kantine am park", "Essen auswärts", 21, "2026-12-18", { TargetField: "Payee" }],
  ["Tankhof", "tankhof", "Tanken", 7, "2026-12-15"],
  ["Ladesäule", "stromlade", "Tanken", 2, "2026-11-02"],
  ["Baumarkt", "baumarkt", "Haus & Garten", 4, "2026-12-12"],
  ["Gärtnerei Blatt", "gaertnerei blatt", "Haus & Garten", 2, "2026-11-08"],
  ["Stadtwerke", "stadtwerke musterstadt", "Strom", 2, "2026-12-01"],
  ["Musterfon", "musterfon", "Handy", 2, "2026-12-05"],
  ["Netzwerk Plus", "netzwerk plus", "Internet", 5, "2026-12-03"],
  ["Leseecke", "leseecke", "Bücher", 3, "2026-12-19"],
  ["Kino am Markt", "kino am markt", "Kino & Konzerte", 1, "2026-12-06"],
  ["Konzertkasse", "konzertkasse", "Kino & Konzerte", 0, null, { Enabled: false }],
  ["Appshop", "appshop zahlung", "Spiele", 2, "2026-12-14"],
  ["Videoabo", "appshop zahlung", "Streaming", 1, "2026-11-05", { amount: 8.99 }],
  ["Kletterhalle", "kletterhalle", "Sport", 5, "2026-12-28"],
  ["Musterschutz", "musterschutz", "Versicherungen", 0],
  ["Radschutz", "radschutz", "Versicherungen", 0],
  ["Turnverein", "turnverein musterstadt", "Vereine", 0],
];
const ruleNo = (name) => 100 + RULES.findIndex(([n]) => n === name);

const HITS = {
  Musterkauf: [ruleHit(1, "2026-12-30", "Musterkauf Filiale 12", -48.15, at("Essen/Einkaufen"))],
  "Hofladen Grün": [ruleHit(2, "2026-12-29", "Hofladen Grün", -22.8, at("Essen/Einkaufen"))],
  Markt: [ruleHit(3, "2026-12-27", "Wochenmarkt Musterstadt", -16.4, at("Essen/Einkaufen"))],
  Baumarkt: [
    ruleHit(4, "2026-12-12", "Baumarkt Nord", -37.9, at("Haus & Garten")),
    ruleHit(5, "2026-11-29", "Baumarkt Nord", -12.49, at("Haus & Garten")),
    ruleHit(6, "2026-11-21", "Baumarkt Café", -8.2, at("Essen auswärts"), true),
    ruleHit(7, "2026-11-03", "Baumarkt Süd", -64, at("Haus & Garten")),
  ],
  Videoabo: [ruleHit(8, "2026-11-05", "Appshop Zahlung", -8.99, at("Streaming"))],
};

/// `recent`: mit „Letzte Buchungen“ in der offenen Kategorie. Die Ansichten `regel` und `regel-betrag` der Skizze lassen den Block
/// unter der offenen Kategorie weg; mit echten Daten steht er dort wie in `uebersicht-offen` (Kriterium der Task).
const mockPage = (recent) => async (page) => {
  await stateNamed("regeln").mock(page);
  await mockRulesPage(page, {
    categories: CATEGORIES,
    rules: RULES.map(([name, pattern, category, , , over]) => ruleFixture(ruleNo(name), name, pattern, no(category), { CategoryName: category, ...over })),
    precedences: [rulePrecedence(ruleNo("Baumarkt"), ruleNo("Markt")), rulePrecedence(ruleNo("Kino am Markt"), ruleNo("Markt"))],
    hits: RULES.filter(([, , , count]) => count > 0).map(([name, , , count, day]) => ({
      ...ruleHitSummary(ruleNo(name), count, day, HITS[name] ?? []),
      ...(recent ? {} : { LatestPerCategory: [] }),
    })),
  });
};

const SKETCHED = [
  "page-top", "page-back", "rules-page", "ledger-detail-panel", "rule-panel-empty", "rules-search", "rules-hint", "rules-table", "rules-head", "rules-group",
  "rules-category", "rules-category-toggle", "rule-row", "rules-recent", "rules-recent-all", "rule-new-block", "rules-keys",
  "rule-form", "rule-summary", "rule-pattern-type", "rule-target-field", "rule-condition", "rule-amount", "rule-amount-hint", "rule-amount-take",
  "rule-category", "rule-precedence", "rule-precedence-swap", "rule-enabled", "rule-hits", "rule-test-result", "rule-submit", "rule-conflict",
  "rule-conflict-option", "rule-entry-check", "rule-form-hint",
  "review-category", "review-split", "review-conflict", "review-conflict-option", "review-rule-amount",
];

/// Nimmt BB, was die Skizze nicht trägt: fremde Kennungen und die Klassen von `Button.view` außerhalb des Ruhezustands.
const likeSketch = async (page, { drop = [] } = {}) => {
  await page.mouse.move(0, 0);
  await page.evaluate(
    ({ sketched }) => {
      for (const el of document.querySelectorAll("[data-testid]")) {
        if (!sketched.includes(el.getAttribute("data-testid"))) el.removeAttribute("data-testid");
      }
      for (const el of document.querySelectorAll('[data-testid="rule-submit"], [data-testid="rule-new-block"]')) {
        el.classList.remove(...[...el.classList].filter((c) => c.startsWith("aria-disabled:") || c === "md:w-auto"));
      }
    },
    { sketched: SKETCHED.filter((id) => !drop.includes(id)) }
  );
};

const rulesView = (open, { recent = true } = {}) => ({
  route: "/ledger/rules",
  mock: mockPage(recent),
  open: async (page, size) => {
    await page.locator('[data-testid="rules-category-toggle"]').first().waitFor();
    await page.getByText("Treffer zählen ab dem 20.10.2026.", { exact: true }).waitFor();
    await open(page, size);
    await likeSketch(page);
  },
});

const editing = (category, name) => async (page) => {
  await openRuleCategory(page, category);
  await openRuleForm(page, name);
};

const APPSHOP = { ...REVIEW_QUEUE.plain, Payee: "Appshop Zahlung", Memo: "Monatsabo", Amount: { Amount: -8.99, Currency: "EUR" } };

/// Eine Karte ohne Kategorie und ohne Vorschläge, wie die Skizze sie zeigt.
const OPEN_CARD = { CategoryId: null, CategoryName: null, CategoryGroupName: null };

/// Eine Karte im Durchgehen mit den Kategorien der Skizze. `rulesApi`: die Antworten der Regeln je Endpunkt.
const reviewView = (entry, rulesApi, open) => ({
  route: "/review",
  mock: async (page) => {
    await mockReview(page, [entry], { categoryNames: Object.fromEntries(NAMES.map((name) => [ruleGuid(no(name)), name])) });
    await mockRulesPage(page, { categories: CATEGORIES, rules: [] });
    await page.route("**/api/LedgerApi/getPayeeCategorySuggestions", (r) => r.fulfill({ contentType: "application/json", body: "[]" }));
    for (const [endpoint, answer] of Object.entries(rulesApi)) {
      await page.route(`**/api/RulesApi/${endpoint}`, (r) => r.fulfill({ contentType: "application/json", body: JSON.stringify(answer) }));
    }
  },
  open: async (page, size) => {
    await page.locator('[data-testid="review-card"]').first().waitFor();
    await open(page, size);
    await likeSketch(page, { drop: ["page-top", "page-back"] });
  },
});

const BAUMARKT = { ...REVIEW_QUEUE.open, Payee: "Baumarkt Nord", Amount: { Amount: -37.9, Currency: "EUR" } };
const VIDEOABO = { ...APPSHOP, ...OPEN_CARD, Amount: { Amount: -9.99, Currency: "EUR" } };

export default {
  "durchgehen-konflikt": reviewView(
    BAUMARKT,
    { getRuleConflicts: [ruleConflict(BAUMARKT.Id, [[ruleNo("Baumarkt"), "Baumarkt", at("Haus & Garten")], [ruleNo("Markt"), "Markt", at("Essen/Einkaufen")]])] },
    (page) => page.locator('[data-testid="review-conflict"]').waitFor()
  ),
  "durchgehen-preis": reviewView(
    VIDEOABO,
    { ruleVerdictFor: ruleNewAmount(ruleNo("Videoabo"), "Videoabo", 8.99, 9.99) },
    async (page) => {
      await page.locator('[data-testid="review-category"]').click();
      await page.getByRole("option", { name: /Streaming/ }).first().click();
      await page.locator('[data-testid="review-rule-amount"]').waitFor();
      // Das Feld leuchtet nach der Wahl noch kurz.
      await page.locator('[data-testid="review-category"].feedback-flash').waitFor({ state: "detached" });
      await page.evaluate(() => document.activeElement?.blur());
    }
  ),
  uebersicht: rulesView(async () => {}),
  "uebersicht-offen": rulesView((page) => openRuleCategory(page, "Essen/Einkaufen")),
  "uebersicht-suche": rulesView(async (page) => {
    await page.getByLabel("Regeln durchsuchen").fill("markt");
    await page.getByText("3 Regeln in 3 Kategorien", { exact: true }).waitFor();
    await page.getByLabel("Regeln durchsuchen").blur();
  }),
  regel: rulesView(editing("Haus & Garten", "Baumarkt"), { recent: false }),
  "regel-betrag": rulesView(editing("Streaming", "Videoabo"), { recent: false }),
  vorrang: {
    ...rulesView(async (page) => {
      await page.getByRole("button", { name: "Neue Regel", exact: true }).filter({ visible: true }).first().click();
      const form = page.locator('[data-testid="rule-form"]');
      await form.waitFor();
      await form.getByLabel("Name", { exact: true }).fill("Baumarkt");
      await form.getByLabel("Muster", { exact: true }).fill("baumarkt");
      await form.locator('[data-testid="rule-category"]').click();
      await page.getByRole("option", { name: /Haus & Garten/ }).first().click();
      await form.waitFor();
      // Nach der Wahl im Sheet schluckt BB am Handy 350 ms lang den nachlaufenden Klick (`Viewport.swallowNextClick`).
      await page.evaluate(() => new Promise((done) => setTimeout(done, 400)));
      await page.locator('[data-testid="rule-submit"]').click();
      await page.locator('[data-testid="rule-conflict"]').waitFor();
    }),
    mock: async (page) => {
      await mockPage(true)(page);
      await page.route("**/api/RulesApi/createRule", (r) =>
        r.fulfill({
          contentType: "application/json",
          body: JSON.stringify(rulesUndecided(ruleCollision(ruleNo("Markt"), "Markt", at("Essen/Einkaufen"), 4, "Baumarkt Nord", "2026-12-12"))),
        })
      );
    },
  },
  "regel-aus-buchung": {
    route: "/review",
    mock: (page) => mockReview(page, [APPSHOP]),
    open: async (page) => {
      await page.locator('[data-testid="review-suggestions"]').first().waitFor();
      await page.locator('[data-testid="review-rule"]').first().click();
      await page.locator('[data-testid="rule-entry-check"]').getByText("Greift auf diese Buchung", { exact: true }).waitFor();
      // Hier trägt die Skizze an den Knöpfen und an der Seite dahinter keine Kennung.
      await likeSketch(page, { drop: ["rule-submit", "page-top", "page-back", "review-category", "review-split"] });
    },
  },
};
