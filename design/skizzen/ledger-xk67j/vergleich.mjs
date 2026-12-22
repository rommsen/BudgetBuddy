// Zustände zum Vergleich Skizze gegen BB (infrastructure-xwkss): npm run skizze:vergleich -- ledger-xk67j
//
// Die Zustände stehen hier, nicht in scripts/layout-states.mjs (diese Datei zählt nicht zu MAX_LAYOUT_STATES). Vorlage
// ist stateNamed("reports") mit den Zahlen der Skizze aus scripts/wealth-fixture.mjs:
//   - vermoegen: „Letzte 12 Monate“, heute gewählt, Depotbestände seit fünf Monaten.
//   - vermoegen-monat: dazu der Balken sieben Monate vor heute gewählt, vor dem ersten Depotbestand.
//   - vermoegen-anfang: der erste Depotbestand liegt im laufenden Monat.
//   - vermoegen-alles: „Alles“ ab der ersten Buchung, ein Balken je Jahresende.
//   - einnahmen-und-ausgaben: der bestehende Report. Verglichen wird nur der Kopf (`reports-head`), der Tabellenbereich
//     der Skizze trägt absichtlich keine data-testid.
// Die Vermögen-Ansichten messen die App unter #root, mit den Konten der Skizze in der Seitenleiste. Das geschlossene
// Sheet „Zeitraum“ am Handy hängt am body und zählt nicht mit.

import { stateNamed } from "../../../scripts/layout-states.mjs";
import { mockDepot } from "../../../scripts/depot-fixture.mjs";
import { mockWealth } from "../../../scripts/wealth-fixture.mjs";

const wealthState = (options, then) => ({
  ...stateNamed("reports"),
  route: "/reports/vermoegen",
  wurzel: "#root",
  mock: async (page) => {
    await stateNamed("reports").mock(page);
    await mockDepot(page);
    await mockWealth(page, options);
  },
  open: async (page) => {
    await page.getByTestId("wealth-card").waitFor();
    if (then) await then(page);
    // Der Zeiger liegt auf keinem Balken, sonst misst der Vergleich dessen Hover-Grund.
    await page.mouse.move(0, 0);
  },
});

export default {
  vermoegen: wealthState({}),
  "vermoegen-monat": wealthState({}, (page) => page.getByTestId("wealth-month").nth(4).click()),
  "vermoegen-anfang": wealthState({ depotMonths: 0 }),
  "vermoegen-alles": wealthState({}, async (page) => {
    await page.getByTestId("report-period").click();
    await page.getByTestId("report-period-menu").getByRole("radio", { name: /^Alles/ }).click();
    // Am Handy bleibt das Sheet beim Schließen im DOM stehen und fährt aus.
    await page.waitForFunction(() => document.querySelector('[data-testid="report-note"]')?.textContent.startsWith("Stand je Jahresende"));
    await page.getByTestId("wealth-card").waitFor();
  }),
  "einnahmen-und-ausgaben": {
    ...stateNamed("reports"),
    wurzel: '[data-testid="reports-head"]',
    open: async (page) => page.getByTestId("report-table").waitFor(),
  },
};
