// Zustände zum Vergleich Skizze gegen BB (infrastructure-xwkss): npm run skizze:vergleich -- ledger-g47hp
//
//   - einstellungen: Roman auf diesem Gerät, die Karte „Nachrichten an Roman“ eingeschaltet, ohne Rückmeldung.

import { stateNamed } from "../../../scripts/layout-states.mjs";
import { mockUsers, notifications, rememberUser } from "../../../scripts/user-fixture.mjs";

const settings = stateNamed("einstellungen");

export default {
  einstellungen: {
    route: settings.route,
    wurzel: '[data-testid="settings-notify"]',
    mock: async (page) => {
      await rememberUser(page);
      await settings.mock(page);
      await mockUsers(page);
      await page.route("**/api/NotificationsApi/getNotificationSettings", (r) =>
        r.fulfill({ contentType: "application/json", body: JSON.stringify({ Ok: notifications() }) }),
      );
    },
    open: async (page) => {
      await page.getByTestId("notify-setup").waitFor();
      await page.mouse.move(0, 0);
      await page.evaluate(() => {
        // `Button.view` trägt immer die Klassen für gesperrt und beschäftigt, die Skizze zeigt nur den Ruhezustand. Sie
        // wirken hier nicht (beide Knöpfe sind frei). Wie in `infrastructure-hndrc`.
        for (const id of ["notify-open", "notify-test"]) {
          const button = document.querySelector(`[data-testid="${id}"]`);
          button.classList.remove(...[...button.classList].filter((c) => /^(aria-)?disabled:/.test(c)));
        }
      });
    },
  },
};
