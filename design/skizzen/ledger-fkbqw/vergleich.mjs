// Zustände zum Vergleich Skizze gegen BB (infrastructure-xwkss): npm run skizze:vergleich -- ledger-fkbqw
//
//   - einstellungen: Roman auf diesem Gerät, die Karte „Nachrichten an Roman“ eingeschaltet, ohne Rückmeldung.
//     „Aus“, „Im Browser blockiert“ und „Abo verloren“ liegen in der Skizze in <template>, der Vergleich misst nur den
//     Grundzustand.

import { stateNamed } from "../../../scripts/layout-states.mjs";
import { mockPush, mockUsers, notifications, rememberUser } from "../../../scripts/user-fixture.mjs";

const settings = stateNamed("einstellungen");

export default {
  einstellungen: {
    route: settings.route,
    wurzel: '[data-testid="settings-notify"]',
    mock: async (page) => {
      await rememberUser(page);
      await settings.mock(page);
      await mockUsers(page);
      await mockPush(page, { permission: "granted", subscribed: true });
      await page.route("**/api/NotificationsApi/getNotificationSettings", (r) =>
        r.fulfill({ contentType: "application/json", body: JSON.stringify({ Ok: notifications() }) }),
      );
    },
    open: async (page) => {
      await page.getByTestId("notify-setup").waitFor();
      await page.mouse.move(0, 0);
      await page.evaluate(() => {
        // `Button.view` trägt immer die Klassen für gesperrt und beschäftigt, die Skizze zeigt nur den Ruhezustand. Sie
        // wirken hier nicht (der Knopf ist frei). Wie in `infrastructure-hndrc`.
        const button = document.querySelector('[data-testid="notify-test"]');
        button.classList.remove(...[...button.classList].filter((c) => /^(aria-)?disabled:/.test(c)));
      });
    },
  },
};
