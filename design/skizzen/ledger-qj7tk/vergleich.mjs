// Zustände zum Vergleich Skizze gegen BB (infrastructure-xwkss): npm run skizze:vergleich -- ledger-qj7tk
//
// Die vier Zustände stehen hier, nicht in scripts/layout-states.mjs (dort ist MAX_LAYOUT_STATES erreicht; diese Datei
// zählt nicht mit). Vorlage ist stateNamed("kassenbuch") mit den Depot-Fixtures aus scripts/depot-fixture.mjs:
//   - direkt-depot: Konto „Direkt-Depot“ gewählt, Tab „Positionen“, vier Positionen (eine „neu“, eine mit Kurs älter
//     als ein Handelstag), Bewertungslücke außerhalb des Budgets.
//   - geldmarkt-etf: Konto „Geldmarkt-ETF“ (im Budget) gewählt, Tab „Positionen“, eine Position, Bewertungslücke grau.
//   - position-detail: wie direkt-depot, dazu die Position „Welt-ETF Beispiel“ gewählt (ab 1024 px Detail im Panel,
//     darunter Sheet).
//   - neues-papier: wie direkt-depot, dazu „Neues Papier im Depot“ für die neue Position offen (ab 1024 px Dialog,
//     darunter Sheet).
// direkt-depot und geldmarkt-etf messen unter <main>; position-detail und neues-papier messen den ganzen body
// (Dialog und Sheet hängen am body), dort zählt die Seitenleiste mit den Gruppen „Budget“ und „Vermögen“ mit.

import { stateNamed } from "../../../scripts/layout-states.mjs";
import { clickPosition, DIREKT, GELDMARKT, mockDepot, openPositions, rememberAccount } from "../../../scripts/depot-fixture.mjs";

const zeilenzahl = "Höhe hängt von der Zahl der Positionen ab";
const ausnahmen = { "depot-positions": { hoehe: zeilenzahl }, "depot-positions-list": { hoehe: zeilenzahl } };

const depotState = (accountId, { deletedCount = 0, then } = {}) => ({
  ...stateNamed("kassenbuch"),
  mock: async (page) => {
    await mockDepot(page, { deletedCount });
    await rememberAccount(page, accountId);
  },
  open: async (page) => {
    await openPositions(page);
    if (page.viewportSize().width >= 1024) await page.getByTestId("overview-fetch").filter({ visible: true }).waitFor();
    if (deletedCount > 0 && page.viewportSize().width >= 1024)
      await page.getByTestId("overview-deleted-toggle").filter({ visible: true }).waitFor();
    if (then) await then(page);
  },
});

export default {
  "direkt-depot": { ...depotState(DIREKT, { deletedCount: 1 }), wurzel: "main", ausnahmen },
  "geldmarkt-etf": { ...depotState(GELDMARKT), wurzel: "main", ausnahmen },
  "position-detail": {
    ...depotState(DIREKT, {
      deletedCount: 1,
      then: async (page) => {
        await clickPosition(page, "Welt-ETF Beispiel");
        // Der Zeiger verlässt die Zeile, sonst misst der Vergleich ihren Hover-Grund.
        await page.mouse.move(0, 0);
        const target = page.viewportSize().width >= 1024 ? "ledger-panel-position" : "position-sheet";
        await page.getByTestId(target).filter({ visible: true }).waitFor();
      },
    }),
    ausnahmen,
  },
  "neues-papier": {
    ...depotState(DIREKT, {
      deletedCount: 1,
      then: async (page) => {
        await clickPosition(page, "Beispiel Geldmarkt Fonds");
        const target = page.viewportSize().width >= 1024 ? "depot-move-dialog" : "depot-move-sheet";
        await page.getByTestId(target).filter({ visible: true }).waitFor();
      },
    }),
    ausnahmen,
  },
};
