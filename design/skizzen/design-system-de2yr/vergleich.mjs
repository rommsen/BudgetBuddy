// Zustand zum Vergleich Skizze gegen BB (infrastructure-xwkss): npm run skizze:vergleich -- design-system-de2yr
//
// Hinter der Bühne liegt in der Skizze die Seite Reports aus ledger-xk67j, deshalb deren Zustand, gemessen unter `#root`,
// damit Kachel und Bühne mitzählen. Verglichen wird die Ruhe vor Wechsel und Flug (`buddy-*`). Das Feld `skizze-*` und die
// Unterschiede der Seite dahinter gehören nicht zu dieser Task.

import reports from "../ledger-xk67j/vergleich.mjs";

export default { gesichter: { ...reports["einnahmen-und-ausgaben"], wurzel: "#root" } };
