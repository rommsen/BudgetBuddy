// Zustände zum Vergleich Skizze gegen BB (infrastructure-xwkss): npm run skizze:vergleich -- beispiel
//
// Die Beispiel-Skizze hat keine BB-Seite. Ihr Gegenstück ist eine Testseite mit gleichem Markup; der Vergleich
// endet mit Exit 0. Eine UI-Task nennt hier je Ansicht den BB-Zustand im Format von scripts/layout-states.mjs,
// etwa so:
//
//   import { stateNamed } from "../../../scripts/layout-states.mjs";
//   export default {
//     liste: {
//       ...stateNamed("budget"),              // route, mock(page), open(page, { width, mobile })
//       wurzel: '[data-testid="budget-page"]', // gemessen wird in BB nur darunter (ohne Angabe: body)
//       ausnahmen: { "budget-liste": { hoehe: "Zeilenzahl hängt von den Daten ab" } },
//     },
//   };

export default {
  liste: { seite: "../../../scripts/fixtures/skizze-vergleich/beispiel-liste.html" },
};
