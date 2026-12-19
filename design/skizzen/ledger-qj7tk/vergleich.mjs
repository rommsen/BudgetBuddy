// Zustände zum Vergleich Skizze gegen BB (infrastructure-xwkss): npm run skizze:vergleich -- ledger-qj7tk
//
// Der Worker von ledger-qj7tk baut die vier Zustände hier in dieser Datei, nicht in scripts/layout-states.mjs: dort ist
// die Obergrenze erreicht (66 von MAX_LAYOUT_STATES 66), und diese Datei zählt nicht mit. Vorlage ist
// stateNamed("kassenbuch") mit eigenen Feldern darüber (Depot-Fixtures in mock, Konto und Tab in open). Heute gibt es
// weder Depot-Fixtures noch die Depot-Ansicht; bis dahin endet der Vergleich mit Exit 2.
//   - direkt-depot: Konto „Direkt-Depot“ gewählt, Tab „Positionen“, vier Positionen (eine „neu“, eine mit Kurs älter
//     als ein Handelstag), Hinweis „Kauf oder Verkauf nicht zugeordnet“, Bankvergleich mit Abweichung.
//   - geldmarkt-etf: Konto „Geldmarkt-ETF“ (im Budget) gewählt, Tab „Positionen“, eine Position, Bewertungslücke grau.
//   - position-detail: wie direkt-depot, dazu die Position „Welt-ETF Beispiel“ gewählt (ab 1024 px Detail im Panel,
//     darunter Sheet).
//   - position-umhaengen: wie direkt-depot, dazu „Neues Papier im Depot“ für die neue Position offen (ab 1024 px Dialog,
//     darunter Sheet).
// direkt-depot und geldmarkt-etf messen unter <main>; position-detail und position-umhaengen messen den ganzen body
// (Dialog und Sheet hängen am body), dort zählt die Seitenleiste mit den Gruppen „Budget“ und „Vermögen“ mit.

import { stateNamed } from "../../../scripts/layout-states.mjs";

// Platzhalter, bis der Worker die Zustände baut: stateNamed wirft bei einem unbekannten Namen, der Vergleich endet
// dann mit Exit 2.
const zeilenzahl = "Höhe hängt von der Zahl der Positionen ab";

export default {
  "direkt-depot": {
    ...stateNamed("kassenbuch-depot"),
    wurzel: "main",
    ausnahmen: { "depot-positions": { hoehe: zeilenzahl }, "depot-positions-list": { hoehe: zeilenzahl } },
  },
  "geldmarkt-etf": {
    ...stateNamed("kassenbuch-depot-geldmarkt"),
    wurzel: "main",
    ausnahmen: { "depot-positions": { hoehe: zeilenzahl }, "depot-positions-list": { hoehe: zeilenzahl } },
  },
  "position-detail": {
    ...stateNamed("kassenbuch-depot-position"),
    ausnahmen: { "depot-positions": { hoehe: zeilenzahl }, "depot-positions-list": { hoehe: zeilenzahl } },
  },
  "position-umhaengen": {
    ...stateNamed("kassenbuch-depot-umhaengen"),
    ausnahmen: { "depot-positions": { hoehe: zeilenzahl }, "depot-positions-list": { hoehe: zeilenzahl } },
  },
};
