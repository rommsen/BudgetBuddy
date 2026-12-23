// Zustände zum Vergleich Skizze gegen BB (infrastructure-xwkss): npm run skizze:vergleich -- ledger-g6jy5
//
// Lenas Gerät, Roman hat zu drei Buchungen gefragt:
//   - uebersicht: „3 Fragen an dich“ zuerst in „Zu tun“, am Ende „1 Frage an Roman offen“.
//   - fragen: die erste Karte, ohne Kategorie und ohne Memo.
// Die Skizze trägt nur an den Stellen der Task `data-testid`, der Rest ist die heutige Seite. Sie liegen nicht unter einer
// gemeinsamen Wurzel ohne die übrige Seite, deshalb verliert die Umgebung in BB ihre Kennungen vor dem Messen.

import { mockQuestions, REVIEW_QUEUE, stateNamed } from "../../../scripts/layout-states.mjs";
import { LENA_ID, openQuestion, rememberUser, USERS } from "../../../scripts/user-fixture.mjs";

const [ROMAN, LENA] = USERS;
const OVERVIEW = stateNamed("uebersicht");

const id = (n) => `00000000-0000-0000-0000-0000000093${String(n).padStart(2, "0")}`;
/// Ohne Kategorie und Memo, der Payee so kurz wie in der Skizze: die Zeilen sind so hoch wie dort.
const QUEUE = [1, 2, 3].map((n) => ({ ...REVIEW_QUEUE.open, Id: id(n), Payee: "Buchladen am Markt", Memo: null, ExternalLinks: [] }));

const visible = (page, testId) => page.getByTestId(testId).filter({ visible: true }).first();

/// Nimmt der Umgebung die Kennungen. `Button.view` trägt immer die Klassen für gesperrt und beschäftigt, die Skizze zeigt nur
/// den Ruhezustand.
const settle = async (page, sketched) => {
  await page.mouse.move(0, 0);
  await page.evaluate((ids) => {
    for (const el of document.querySelectorAll("[data-testid]")) {
      if (!ids.includes(el.getAttribute("data-testid"))) el.removeAttribute("data-testid");
      else if (el.tagName === "BUTTON") el.classList.remove(...[...el.classList].filter((c) => /^(aria-)?disabled:/.test(c)));
    }
  }, sketched);
};

export default {
  uebersicht: {
    route: "/",
    mock: async (page) => {
      await rememberUser(page, LENA_ID);
      await OVERVIEW.mock(page);
      const entries = [
        ...QUEUE.map((e, i) => ({ ...e, OpenQuestion: openQuestion(id(10 + i), ROMAN, LENA) })),
        { ...QUEUE[0], Id: id(4), OpenQuestion: openQuestion(id(20), LENA, ROMAN) },
      ];
      await page.route("**/api/LedgerApi/getOpenQuestionEntries", (r) =>
        r.fulfill({ contentType: "application/json", body: JSON.stringify(entries) }),
      );
    },
    open: async (page) => {
      await visible(page, "overview-questions-first").waitFor();
      await visible(page, "overview-questions-asked").waitFor();
      await settle(page, ["nav-user", "overview-questions-first", "overview-questions-open", "overview-questions-asked"]);
    },
  },
  fragen: {
    route: "/fragen",
    // Am PC steht unter der Zeile die Tastenleiste, die BB beim Durchgehen heute hat und die Skizze nicht zeigt. Die Karte
    // nimmt den Rest der Höhe und ist deshalb niedriger.
    ausnahmen: { "questions-card": { hoehe: "Karte füllt den Rest über der Tastenleiste am PC" } },
    mock: (page) => mockQuestions(page, QUEUE),
    open: async (page) => {
      await visible(page, "questions-suggestions").waitFor();
      await settle(page, [
        "nav-user", "questions-page", "questions-title", "questions-position", "questions-progress", "questions-card",
        "questions-from", "questions-meta", "questions-payee", "questions-amount", "questions-category", "questions-split",
        "questions-suggestions", "questions-memo", "questions-rule", "questions-details", "questions-ask-back",
        "questions-later", "questions-done", "questions-foot",
      ]);
    },
  },
};
