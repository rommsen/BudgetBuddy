// scripts/rule-fixture.mjs
//
// Erfundene Regeln für Browser-Läufe (categorization-k57rh): Regeln, Vorrang und Treffer, wie `RulesApi` sie antwortet. Nutzer sind
// der Layout-Sweep (`layout-states.mjs`), `regeln-tab.test.mjs`, `durchgehen.test.mjs` und der Vergleich mit der Skizze
// (`design/skizzen/categorization-k57rh/vergleich.mjs`).

const W = (c, v) => ({ [c]: v });
const TIME = "2026-01-01T00:00:00.0000000Z";
const json = (route, body) => route.fulfill({ contentType: "application/json", body: JSON.stringify(body) });

export const ruleGuid = (n) => `00000000-0000-0000-0000-${String(n).padStart(12, "0")}`;
export const ruleId = (n) => W("RuleId", ruleGuid(n));
export const ruleCategoryId = (n) => W("YnabCategoryId", ruleGuid(n));
const eur = (amount) => ({ Amount: amount, Currency: "EUR" });

/// Eine Regel: „Enthält“ in Payee & Memo, jeder Betrag, aktiv. `over` überschreibt Felder, `amount` ist der Betrag in Euro.
export const ruleFixture = (n, name, pattern, category, { amount = null, ...over } = {}) => ({
  Id: ruleId(n),
  Name: name,
  Pattern: pattern,
  PatternType: "Contains",
  TargetField: "Combined",
  CategoryId: ruleCategoryId(category),
  CategoryName: `Kategorie ${category}`,
  PayeeOverride: null,
  Amount: amount === null ? null : eur(amount),
  Enabled: true,
  CreatedAt: TIME,
  UpdatedAt: TIME,
  ...over,
});

export const ruleCategory = (n, name, group) => ({ Id: ruleCategoryId(n), Name: name, GroupName: group, Available: null });

/// Ein Treffer: `day` als „2026-12-30“, `category` die heutige als [Nummer, Name].
export const ruleHit = (n, day, payee, amount, [category, categoryName], changed = false) => ({
  EntryId: ruleGuid(700000 + n),
  Date: `${day}T00:00:00`,
  Payee: payee,
  Amount: eur(amount),
  Category: { Category: [ruleCategoryId(category), categoryName] },
  Changed: changed,
});

/// Die Treffer einer Regel. `hits` sind die letzten, die jüngste zuerst; daraus kommen die letzten je heutiger Kategorie.
export const ruleHitSummary = (n, count, lastDay, hits = []) => ({
  RuleId: ruleId(n),
  Count: count,
  ChangedCount: hits.filter((hit) => hit.Changed).length,
  LastDate: `${lastDay}T00:00:00`,
  Latest: hits.slice(0, 5),
  LatestPerCategory: hits,
});

export const rulePrecedence = (winner, loser) => ({ Winner: ruleId(winner), Loser: ruleId(loser) });

/// Ein offener Konflikt, wie `createRule` und `updateRule` ihn melden.
export const rulesUndecided = (...collisions) => ({ Error: { PrecedenceUndecided: collisions } });
export const ruleCollision = (n, name, [category, categoryName], sharedEntries, latestPayee, latestDay) => ({
  RuleId: ruleId(n),
  RuleName: name,
  CategoryId: ruleCategoryId(category),
  CategoryName: categoryName,
  SharedEntries: sharedEntries,
  LatestPayee: latestPayee,
  LatestDate: `${latestDay}T00:00:00`,
});

/// Ein Konflikt der Schlange, wie `getRuleConflicts` ihn meldet: je Regel [Nummer, Name, [Kategorie, Name]], der Gewinner zuerst.
export const ruleConflict = (entryId, rules, winner = null) => ({
  EntryId: entryId,
  Rules: rules.map(([n, name, [category, categoryName]]) => ({
    RuleId: ruleId(n),
    RuleName: name,
    CategoryId: typeof category === "string" ? W("YnabCategoryId", category) : ruleCategoryId(category),
    CategoryName: categoryName,
  })),
  Winner: winner === null ? null : ruleId(winner),
});

/// Das Urteil von `ruleVerdictFor`, wenn nur der Betrag der Regel abweicht.
export const ruleNewAmount = (n, name, oldAmount, newAmount) => ({ AdjustAmount: [ruleId(n), name, eur(oldAmount), eur(newAmount)] });

/// Die lesenden Aufrufe der Seite „Regeln“ samt Kategorienliste.
export async function mockRulesPage(page, { categories, rules, precedences = [], hits = [], countedSince = "2026-10-20" }) {
  await page.route("**/api/BookingSettingsApi/getCategories", (r) => json(r, { Ok: categories }));
  await page.route("**/api/RulesApi/getAllRules", (r) => json(r, rules));
  await page.route("**/api/RulesApi/getRulePrecedences", (r) => json(r, precedences));
  await page.route("**/api/RulesApi/getRuleHits", (r) => json(r, { CountedSince: countedSince && `${countedSince}T00:00:00`, Rules: hits }));
  await page.route("**/api/RulesApi/testRule", (r) => json(r, { Ok: true }));
}

const toggles = (page) => page.locator('[data-testid="rules-category-toggle"]');

/// Klappt alle Kategorien auf.
export async function openAllRuleCategories(page) {
  await toggles(page).first().waitFor();
  for (const toggle of await toggles(page).all()) {
    if ((await toggle.getAttribute("aria-expanded")) === "false") await toggle.click();
  }
}

/// Klappt die Kategorie `name` auf.
export async function openRuleCategory(page, name) {
  const toggle = toggles(page).filter({ has: page.getByTitle(name, { exact: true }) }).first();
  await toggle.waitFor();
  if ((await toggle.getAttribute("aria-expanded")) === "false") await toggle.click();
}

/// Öffnet die Regel `name` im Formular; ihre Kategorie steht offen.
export async function openRuleForm(page, name) {
  await page.getByRole("button", { name: `Regel bearbeiten: ${name}`, exact: true }).click();
  await page.locator('[data-testid="rule-form"]').waitFor();
}
