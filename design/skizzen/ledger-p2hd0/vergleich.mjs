// Zustände zum Vergleich Skizze gegen BB (infrastructure-xwkss): npm run skizze:vergleich -- ledger-p2hd0
//
// Das Kassenbuch mit offenem Detail der Buchung „AMAZON PAYMENTS“ auf Romans Gerät:
//   - kassenbuch-dich: Lena hat Roman gefragt, der Block mit „Erledigt“ steht oben im Detail.
//   - kassenbuch-gefragt: Roman hat Lena gefragt, eine Zeile und „Frage zurücknehmen“.
//   - kassenbuch-drei: drei Nutzer, keine Frage an der Buchung, die Auswahl „Fragen“ ist offen.
// Die Skizze trägt nur an den Stellen der Task `data-testid`, der Rest ist die heutige Seite. Sie liegen nicht unter einer
// gemeinsamen Wurzel ohne die übrige Seite, deshalb verliert die Umgebung in BB ihre Kennungen vor dem Messen.

import { mockLedger } from "../../../scripts/layout-states.mjs";
import { MAX_ID, mockUsers, openQuestion, user, USERS } from "../../../scripts/user-fixture.mjs";

const [ROMAN, LENA] = USERS;
const MAX = user(MAX_ID, "Max");
const PAYEE = "AMAZON PAYMENTS";

const SKETCHED = [
  "nav-user", "detail-question", "detail-question-done", "detail-question-asked", "detail-actions", "detail-split-action",
  "detail-ask", "chip-questions-me", "chip-questions-other", "ask-menu", "ask-menu-user",
];

const visible = (page, testId) => page.getByTestId(testId).filter({ visible: true }).first();

const view = ({ question, users = USERS, ready }) => ({
  route: "/ledger",
  mock: async (page) => {
    await mockLedger(page, { question });
    await mockUsers(page, users);
  },
  open: async (page) => {
    await page.getByText(PAYEE, { exact: true }).filter({ visible: true }).first().click();
    await visible(page, "detail-ask").waitFor();
    await ready(page);
    await page.mouse.move(0, 0);
    await page.evaluate((sketched) => {
      for (const el of document.querySelectorAll("[data-testid]")) {
        if (!sketched.includes(el.getAttribute("data-testid"))) el.removeAttribute("data-testid");
      }
      // `Button.view` trägt immer die Klassen für gesperrt und beschäftigt, die Skizze zeigt nur den Ruhezustand.
      const done = document.querySelector('[data-testid="detail-question-done"]');
      done?.classList.remove(...[...done.classList].filter((c) => /^(aria-)?disabled:/.test(c)));
    }, SKETCHED);
  },
});

export default {
  "kassenbuch-dich": view({
    question: openQuestion("6f1e0c2a-5b7d-4e3f-9a10-0000000000d1", LENA, ROMAN),
    ready: (page) => visible(page, "detail-question").waitFor(),
  }),
  "kassenbuch-gefragt": view({
    question: openQuestion("6f1e0c2a-5b7d-4e3f-9a10-0000000000d2", ROMAN, LENA),
    ready: (page) => visible(page, "detail-question-asked").waitFor(),
  }),
  "kassenbuch-drei": view({
    question: null,
    users: [...USERS, MAX],
    ready: async (page) => {
      await visible(page, "detail-ask").click();
      await visible(page, "ask-menu").waitFor();
    },
  }),
};
