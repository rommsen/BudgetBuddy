// scripts/wer-bist-du.test.mjs
//
// infrastructure-hndrc: „Wer bist du?“ und der Nutzer dieses Geräts. Was nur der Browser zeigt: Gerätespeicher, Neuladen
// nach der Wahl, der Header der Proxys und das Neuladen im zweiten Tab (`storage`). Wann BB fragt, Ablehnungen und
// verlorene Antworten prüft .NET (`SettingsUsersTests.fs`), den Weg gegen den echten Server `remoting-roundtrip.test.mjs`.
//
// Ausführen: npm run test:scripts -- scripts/wer-bist-du.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer } from "./screenshot-route.mjs";
import { stateNamed } from "./layout-states.mjs";
import { DEVICE_USER_KEY, LENA_ID, ROMAN_ID, user } from "./user-fixture.mjs";

const json = (route, body) => route.fulfill({ contentType: "application/json", body: JSON.stringify(body) });

let frontend;
let port;
let browser;

before(async () => {
  port = await getFreePort();
  frontend = await startFrontend(port);
  browser = await chromium.launch();
});
after(async () => {
  if (browser) await browser.close();
  await stopServer(frontend, port);
});

test("[flow:wer-bist-du] Lena wählen, in den Einstellungen auf Roman wechseln, auch im zweiten Tab, und umbenennen", async () => {
  const context = await browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
  let users = [user(ROMAN_ID, "Roman"), user(LENA_ID, "Lena")];
  const headers = [];
  const openTab = async () => {
    const page = await context.newPage();
    page.setDefaultTimeout(20000);
    await stateNamed("einstellungen").mock(page);
    // Der Zustand merkt einen Nutzer nur in einem leeren Speicher. Hier ist er beim ersten Laden belegt, aber unbekannt.
    await page.route("**/api/UsersApi/getUsers", (r) => json(r, { Ok: users }));
    await page.route("**/api/LedgerApi/getBudgetAccounts", (r) => {
      headers.push(r.request().headers()["x-bb-user"]);
      return r.fallback();
    });
    return page;
  };
  try {
    const page = await openTab();
    await page.goto(`http://127.0.0.1:${port}/#/settings`, { waitUntil: "load" });
    // Die gemerkte Id kennt BB nicht: die Frage steht statt der Seite, ohne Navigation.
    await page.getByTestId("who-page").waitFor();
    assert.equal(await page.getByRole("navigation").count(), 0, "keine Navigation");
    await page.getByTestId("who-user").filter({ hasText: "Lena" }).tap();
    const device = page.getByTestId("settings-device-user");
    await device.waitFor();
    assert.equal(await device.inputValue(), LENA_ID);
    assert.equal(headers.at(-1), LENA_ID, "die Proxys schicken Lenas Id");

    await page.reload({ waitUntil: "load" });
    await device.waitFor();
    assert.equal(await page.getByTestId("who-page").count(), 0, "keine zweite Frage");

    const second = await openTab();
    await second.goto(`http://127.0.0.1:${port}/#/settings`, { waitUntil: "load" });
    await second.getByTestId("settings-device-user").waitFor();
    await device.selectOption(ROMAN_ID);
    for (const tab of [page, second]) {
      await tab.waitForFunction(
        ([key, id]) => window.localStorage.getItem(key) === id && document.querySelector('[data-testid="settings-device-user"]')?.value === id,
        [DEVICE_USER_KEY, ROMAN_ID],
      );
    }

    // Umbenennen: der Tipp auf „Speichern“ lässt den Fokus im Feld (die Tastatur am Handy bleibt offen), danach steht der
    // neue Name da und der Fokus auf dem Stift.
    await page.bringToFront();
    let release;
    const answered = new Promise((resolve) => (release = resolve));
    await page.route("**/api/UsersApi/renameUser", async (r) => {
      const [id, name] = r.request().postDataJSON();
      await answered;
      users = users.map((u) => (u.Id.UserId === id.UserId ? user(id.UserId, name) : u));
      return json(r, { Ok: null });
    });
    await page.getByRole("button", { name: "Lena umbenennen" }).tap();
    const field = page.getByRole("textbox", { name: "Lena umbenennen" });
    await field.fill("Helena");
    await page.getByTestId("settings-user-rename-row").getByRole("button", { name: "Speichern" }).tap();
    assert.equal(await field.evaluate((el) => el === document.activeElement), true, "Fokus bleibt im Feld");
    release();
    const pencil = page.getByRole("button", { name: "Helena umbenennen" });
    await pencil.waitFor();
    await page.waitForFunction(() => document.activeElement?.getAttribute("aria-label") === "Helena umbenennen");

    // Wechsel zwischen zwei Feldern: der Fokus geht direkt vom Umbenennen ins Feld „Neuer Nutzer“.
    await pencil.tap();
    await page.getByRole("textbox", { name: "Helena umbenennen" }).waitFor();
    await page.getByTestId("settings-user-new").tap();
    assert.equal(await page.evaluate(() => document.activeElement?.id), "settings-user-new");
  } finally {
    await context.close();
  }
});
