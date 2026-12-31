// Zustand zum Vergleich Skizze gegen BB (infrastructure-xwkss): npm run skizze:vergleich -- design-system-jynde
//
// Hinter Navigation und Bühne liegt in der Skizze die Seite Reports aus ledger-xk67j, deshalb deren Zustand, gemessen unter
// `#root`, damit Leiste, Rail und Bühne mitzählen. Verglichen wird die Ruhe vor Halten, Wechsel und Flug (`buddy-*`). Das Feld
// `skizze-*` und die Unterschiede der Seite dahinter gehören nicht zu dieser Task.

import reports from "../ledger-xk67j/vergleich.mjs";

export default { handy: { ...reports["einnahmen-und-ausgaben"], wurzel: "#root" } };
