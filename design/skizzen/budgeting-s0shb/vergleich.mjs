// Zustände zum Vergleich Skizze gegen BB (infrastructure-xwkss): npm run skizze:vergleich -- budgeting-s0shb
//
// Die Zustände stehen hier, nicht in scripts/layout-states.mjs (diese Datei zählt nicht zu MAX_LAYOUT_STATES). Die Zahlen
// kommen aus scripts/trend-fixture.mjs. Verglichen werden die Seite (`reports-page`) und das offene Sheet, das am body hängt
// (Einzelheiten unter 1280 px, Zeitraum unter 768 px). Navigation, Buddy und das geschlossene Sheet trägt die Skizze ohne
// data-testid, deshalb verlieren sie ihre hier vor dem Messen.

import { stateNamed } from "../../../scripts/layout-states.mjs";
import { mockTrend } from "../../../scripts/trend-fixture.mjs";
import { berlinToday } from "../../../scripts/report-fixture.mjs";

const onlyReport = (page) =>
  page.evaluate(() => {
    for (const el of document.querySelectorAll("[data-testid]")) {
      if (!el.closest('[data-testid="reports-page"], .bottom-sheet.active')) el.removeAttribute("data-testid");
    }
  });

const trendState = (options, ready, then) => ({
  ...stateNamed("reports"),
  route: "/reports/ausgabenentwicklung",
  mock: async (page) => {
    await stateNamed("reports").mock(page);
    await mockTrend(page, options);
  },
  open: async (page) => {
    await page.getByTestId(ready).waitFor();
    if (then) await then(page);
    // Der Zeiger liegt auf keiner Zeile, sonst misst der Vergleich deren Hover-Grund.
    await page.mouse.move(0, 0);
    await onlyReport(page);
  },
});

// Der Januar des laufenden Jahres: der ganze Vergleichszeitraum der letzten zwölf Monate liegt davor.
const january = `${berlinToday().slice(0, 4)}-01-01`;

export default {
  entwicklung: trendState({}, "change-total"),
  "entwicklung-kategorie": trendState({}, "change-total", (page) => page.getByTestId("change-row").first().click()),
  "entwicklung-zeitraum": trendState({}, "change-total", (page) => page.getByTestId("report-period").click()),
  "entwicklung-leer": trendState({ startsIn: january }, "change-empty"),
};
