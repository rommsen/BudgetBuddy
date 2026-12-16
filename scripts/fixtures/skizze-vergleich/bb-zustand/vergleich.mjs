// BB-Zustand zum Vergleich (infrastructure-xwkss, scripts/skizze-vergleich-invariants.test.mjs): der Zustand
// „kategorien“ aus scripts/layout-states.mjs, gemessen nur unter main. Die Seitenleiste mit ihren
// data-testid="sidebar-account" liegt außerhalb und darf nicht gemeldet werden.
import { stateNamed } from "../../../layout-states.mjs";

export default {
  liste: { ...stateNamed("kategorien"), wurzel: "main" },
};
