// Zustände zum Vergleich Skizze gegen BB (infrastructure-xwkss): npm run skizze:vergleich -- infrastructure-hndrc
//
//   - wer-bist-du: die Übersicht auf einem Gerät ohne gemerkten Nutzer, die Frage steht statt der Seite.
//   - einstellungen: Roman auf diesem Gerät, die Karte „Nutzer“ und sein Name in der Seitenleiste.
// Die Skizze der Einstellungen trägt nur an diesen beiden Stellen `data-testid`, der Rest ist die heutige Seite. Sie
// liegen nicht unter einer gemeinsamen Wurzel ohne die übrigen Karten, deshalb verliert die Umgebung in BB ihre Kennungen
// vor dem Messen.

import { stateNamed } from "../../../scripts/layout-states.mjs";
import { DEVICE_USER_KEY, mockUsers, rememberUser } from "../../../scripts/user-fixture.mjs";

const settings = stateNamed("einstellungen");

export default {
  "wer-bist-du": {
    route: "/overview",
    // Die Bühne für Buddys Flug (`buddy-*`, unsichtbar) liegt daneben und zählt nicht mit.
    wurzel: '[data-testid="who-page"]',
    mock: async (page) => {
      await mockUsers(page);
      await page.addInitScript((key) => window.localStorage.removeItem(key), DEVICE_USER_KEY);
    },
    open: async (page) => {
      await page.getByTestId("who-page").waitFor();
      await page.mouse.move(0, 0);
    },
  },
  einstellungen: {
    route: settings.route,
    mock: async (page) => {
      await rememberUser(page);
      await settings.mock(page);
      await mockUsers(page);
    },
    open: async (page) => {
      await page.getByTestId("settings-user-here").waitFor();
      await page.locator('[data-testid="auto-fetch-switch"]').waitFor();
      await page.mouse.move(0, 0);
      await page.evaluate(() => {
        for (const el of document.querySelectorAll("[data-testid]")) {
          if (!el.closest('[data-testid="settings-users"], [data-testid="nav-user"]')) el.removeAttribute("data-testid");
        }
        // `Button.view` trägt immer die Klassen für gesperrt und beschäftigt, die Skizze zeigt nur den Ruhezustand. Sie
        // wirken hier nicht (der Knopf ist frei).
        const add = document.querySelector('[data-testid="settings-user-add"]');
        add.classList.remove(...[...add.classList].filter((c) => /^(aria-)?disabled:/.test(c)));
      });
    },
  },
};
