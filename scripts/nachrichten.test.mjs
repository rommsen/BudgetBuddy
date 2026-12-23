// scripts/nachrichten.test.mjs
//
// ledger-g47hp: die Karte „Nachrichten an <Name>“ in den Einstellungen. Was nur der Browser zeigt: die Zwischenablage, der
// Aufruf der App über `ntfy://` und der Header am eigenen Proxy. Sperren, Ablehnungen und verlorene Antworten prüft .NET
// (`SettingsNotificationsTests.fs`), den Server `NotificationTests.fs`. Nichts hier erreicht ntfy.
//
// Ausführen: npm run test:scripts -- scripts/nachrichten.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer } from "./screenshot-route.mjs";
import { stateNamed } from "./layout-states.mjs";
import { mockUsers, notifications, rememberUser, ROMAN_ID } from "./user-fixture.mjs";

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

test("[flow:nachrichten] Einschalten, Thema kopieren, in ntfy abonnieren und eine Testnachricht senden", async () => {
  const context = await browser.newContext({
    viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true, permissions: ["clipboard-read", "clipboard-write"],
  });
  try {
    const page = await context.newPage();
    page.setDefaultTimeout(20000);
    const users = [];
    const calls = [];
    await rememberUser(page);
    await stateNamed("einstellungen").mock(page);
    await mockUsers(page);
    for (const [method, answer] of [
      ["setNotificationsEnabled", notifications()],
      ["sendTestMessage", notifications()],
    ]) {
      await page.route(`**/api/NotificationsApi/${method}`, (r) => {
        calls.push([method, r.request().postDataJSON()?.[0]]);
        users.push(r.request().headers()["x-bb-user"]);
        return json(r, { Ok: answer });
      });
    }
    // Chromium meldet den Aufruf einer App als Anfrage des Dokuments, auch wenn keine sie öffnet.
    const cdp = await context.newCDPSession(page);
    await cdp.send("Page.enable");
    const opened = [];
    cdp.on("Page.frameRequestedNavigation", (e) => opened.push(e.url));

    await page.goto(`http://127.0.0.1:${port}/#/settings`, { waitUntil: "load" });
    await page.getByRole("heading", { name: "Nachrichten an Roman" }).waitFor();
    const toggle = page.getByTestId("notify-switch");
    assert.equal(await toggle.getAttribute("aria-checked"), "false");
    assert.equal(await page.getByTestId("notify-setup").count(), 0, "ausgeschaltet steht kein Thema da");
    await toggle.tap();
    await page.getByTestId("notify-topic").getByText(notifications().Topic).waitFor();

    await page.getByTestId("notify-copy").tap();
    await page.getByText("Kopiert").waitFor();
    assert.equal(await page.evaluate(() => navigator.clipboard.readText()), notifications().Topic);

    await page.getByTestId("notify-open").tap();
    await page.getByText("Kopiert").waitFor({ state: "detached" });
    await page.getByTestId("notify-test").tap();
    await page.getByText("Testnachricht gesendet").waitFor();
    assert.deepEqual(opened, [`ntfy://ntfy.sh/${notifications().Topic}`], "die App, keine Seite im Netz");
    assert.deepEqual(calls, [["setNotificationsEnabled", true], ["sendTestMessage", undefined]]);
    assert.deepEqual(users, [ROMAN_ID, ROMAN_ID], "beide mit dem Nutzer dieses Geräts");
  } finally {
    await context.close();
  }
});
