// scripts/nachrichten.test.mjs
//
// ledger-fkbqw: Nachrichten auf diesem Gerät. Was nur der Browser zeigt: die Karte über einem Ersatz für Web-Push
// (`mockPush`) mit dem Header am eigenen Proxy, und der gebaute Service Worker, der eine Nachricht zeigt und beim Tipp die Seite
// öffnet. Zustände, Ablehnungen und verlorene Antworten prüft .NET (`PushDeviceTests.fs`, `SettingsNotificationsTests.fs`),
// den Server `NotificationTests.fs`. Nichts hier erreicht einen Push-Dienst.
//
// Den Tipp auf eine Nachricht des Betriebssystems kann Playwright nicht auslösen. Der Test stellt dem echten Worker dieselben
// Ereignisse zu (`push`, `notificationclick`), mit der Nachricht, die er selbst gezeigt hat.
//
// Ausführen: npm run test:scripts -- scripts/nachrichten.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import http from "node:http";
import path from "node:path";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer } from "./screenshot-route.mjs";
import { stateNamed } from "./layout-states.mjs";
import { LENA_ID, mockPush, mockUsers, NOTICES_OFF, notifications, PUSH_ENDPOINT, rememberUser, ROMAN_ID } from "./user-fixture.mjs";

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

test("[flow:nachrichten] Am Handy die Nachrichten einschalten, eine Testnachricht senden und wieder ausschalten", async () => {
  const context = await browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
  try {
    const page = await context.newPage();
    page.setDefaultTimeout(20000);
    const users = [];
    const calls = [];
    // banking-import-r9tfx: Das Gerät gehört Roman, die Bankmeldung steht zur Wahl und bleibt aus.
    const settings = (over) => notifications({ BankLossOffered: true, ...over });
    await rememberUser(page);
    await stateNamed("einstellungen").mock(page);
    await mockUsers(page);
    for (const [method, answer] of [
      ["subscribeDevice", settings()],
      ["sendTestMessage", settings()],
      ["unsubscribeDevice", settings({ Notices: NOTICES_OFF })],
    ]) {
      await page.route(`**/api/NotificationsApi/${method}`, (r) => {
        calls.push([method, ...r.request().postDataJSON()]);
        users.push(r.request().headers()["x-bb-user"]);
        return json(r, { Ok: answer });
      });
    }
    await page.goto(`http://127.0.0.1:${port}/#/settings`, { waitUntil: "load" });
    await page.getByRole("heading", { name: "Nachrichten an Roman" }).waitFor();
    const toggle = page.getByTestId("notify-switch");
    assert.equal(await toggle.getAttribute("aria-checked"), "false");
    await toggle.tap();
    await page.getByText("Ein Tipp auf die Nachricht öffnet deine Fragen.").waitFor();
    assert.equal(await toggle.getAttribute("aria-checked"), "true");
    assert.equal(await page.getByTestId("notify-bank-switch").getAttribute("aria-checked"), "false", "der andere Schalter bleibt aus");
    assert.deepEqual(
      await page.evaluate(() => window.pushOptions),
      { userVisibleOnly: true, applicationServerKey: notifications().PublicKey },
      "das Abo gilt BBs Schlüssel",
    );
    await page.getByTestId("notify-test").tap();
    await page.getByText("Testnachricht gesendet").waitFor();
    await toggle.tap();
    await page.getByTestId("notify-setup").waitFor({ state: "detached" });
    assert.equal(await toggle.getAttribute("aria-checked"), "false");
    assert.deepEqual(calls, [
      [
        "subscribeDevice",
        { Endpoint: PUSH_ENDPOINT, P256dh: "p256dh-erfunden", Auth: "auth-erfunden" },
        { Questions: true, BankLoss: false },
      ],
      ["sendTestMessage", PUSH_ENDPOINT],
      ["unsubscribeDevice", PUSH_ENDPOINT],
    ]);
    assert.deepEqual(users, [ROMAN_ID, ROMAN_ID, ROMAN_ID], "alle mit dem Nutzer dieses Geräts");
  } finally {
    await context.close();
  }
});

// Nur im Fable-Kompilat kommen Browser, Gerätespeicher und Remoting zusammen (Review zu ledger-fkbqw).
test("[fable] Gehört das Gerät jetzt Roman, meldet schon der Start der App Lenas Abo auf ihn um", async () => {
  const context = await browser.newContext();
  try {
    const page = await context.newPage();
    page.setDefaultTimeout(20000);
    await rememberUser(page);
    await stateNamed("einstellungen").mock(page);
    await mockUsers(page);
    await mockPush(page, { permission: "granted", subscribed: true, user: LENA_ID });
    const registered = page.waitForRequest("**/api/NotificationsApi/subscribeDevice");
    await page.route("**/api/NotificationsApi/subscribeDevice", (r) => json(r, { Ok: notifications() }));
    await page.goto(`http://127.0.0.1:${port}/#/styleguide`, { waitUntil: "load" });
    const request = await registered;
    assert.equal(request.headers()["x-bb-user"], ROMAN_ID);
    assert.equal(request.postDataJSON()[0].Endpoint, PUSH_ENDPOINT);
    await page.waitForFunction((known) => window.localStorage.getItem("bb-push") === known, `${ROMAN_ID} ${PUSH_ENDPOINT} fragen`);
  } finally {
    await context.close();
  }
});

// Der gebaute Worker, ausgeliefert von einem eigenen Server: `static-serve.mjs` hält ihn zurück, weil Playwright seine Anfragen
// nicht abfängt. Die App bekommt auf jeden API-Aufruf einen Fehler, sie zeigt trotzdem die Seite.
test("[worker] Der Tipp auf eine Nachricht führt die offene App zu „Fragen an dich“, ohne Bestätigung ihr Fenster, ohne App ein neues", async (t) => {
  const dist = process.env.BB_GUARD_DIST;
  assert.ok(dist, "BB_GUARD_DIST setzt scripts/run-guards.mjs");
  const types = { ".html": "text/html", ".js": "text/javascript", ".css": "text/css" };
  const server = http.createServer((req, res) => {
    const pathname = new URL(req.url, "http://localhost").pathname;
    const file = path.join(dist, pathname === "/" ? "index.html" : pathname);
    if (!file.startsWith(dist) || !fs.existsSync(file) || !fs.statSync(file).isFile()) return res.writeHead(404).end();
    res.writeHead(200, { "Content-Type": types[path.extname(file)] ?? "application/octet-stream" });
    fs.createReadStream(file).pipe(res);
  });
  await new Promise((resolve) => server.listen(0, "127.0.0.1", resolve));
  const origin = `http://127.0.0.1:${server.address().port}`;
  // Die abgespeckte Headless-Shell verweigert Benachrichtigungen immer, das ganze Chromium zeigt sie auch ohne Fenster.
  const fullBrowser = await chromium.launch({ channel: "chromium" });
  const context = await fullBrowser.newContext({ permissions: ["notifications"] });
  try {
    await rememberUser(context);
    const page = await context.newPage();
    page.setDefaultTimeout(20000);
    await page.goto(`${origin}/#/settings`);
    const worker = context.serviceWorkers()[0] ?? (await context.waitForEvent("serviceworker"));
    await page.evaluate(() => navigator.serviceWorker.ready);

    /// Stellt dem Worker eine Nachricht zu und liefert, was danach zu sehen ist.
    const push = (content) =>
      worker.evaluate(async (content) => {
        const waits = [];
        const event = new PushEvent("push", content === null ? {} : { data: typeof content === "string" ? content : JSON.stringify(content) });
        event.waitUntil = (work) => waits.push(work);
        self.dispatchEvent(event);
        await Promise.all(waits);
        const shown = await self.registration.getNotifications();
        return shown.map((n) => ({ title: n.title, body: n.body, icon: new URL(n.icon).pathname, target: n.data.target, tag: n.tag }));
      }, content);

    /// Der Tipp auf die gezeigte Nachricht. `openWindow` verlangt einen echten Tipp, hier wird nur die Adresse festgehalten.
    const tap = (tag = "bb-fragen") =>
      worker.evaluate(async (tag) => {
        const opened = [];
        self.clients.openWindow = async (url) => void opened.push(new URL(url, self.location.origin).href);
        const [notification] = await self.registration.getNotifications({ tag });
        const waits = [];
        const event = new NotificationEvent("notificationclick", { notification });
        event.waitUntil = (work) => waits.push(work);
        self.dispatchEvent(event);
        await Promise.all(waits);
        return { opened, left: (await self.registration.getNotifications()).length };
      }, tag);

    const icon = "/icons/icon-192.png";
    const first = { sentence: "Roman hat dir eine Frage gestellt", target: "#/fragen" };
    const second = { sentence: "Roman hat dir 2 Fragen gestellt", target: "#/fragen" };

    await t.test("[worker] eine neuere Nachricht ersetzt die ältere, der Satz ist der Titel", async () => {
      assert.deepEqual(await push(first), [{ title: first.sentence, body: "", icon, target: "#/fragen", tag: "bb-fragen" }]);
      assert.deepEqual(await push(second), [{ title: second.sentence, body: "", icon, target: "#/fragen", tag: "bb-fragen" }]);
    });

    // Ohne sichtbare Nachricht entzieht der Browser irgendwann die Erlaubnis.
    await t.test("[worker] ohne oder mit unlesbarem Inhalt steht trotzdem ein Satz da", async () => {
      for (const content of [null, "kein json"]) {
        const [shown] = await push(content);
        assert.equal(shown.title, "Neue Nachricht von BudgetBuddy", String(content));
      }
      await push(second);
    });

    // banking-import-r9tfx: `second` steht noch da. Ohne eigene Kennung ersetzte die Bankmeldung die ungelesene Frage.
    await t.test("[worker] Bankmeldung und Frage stehen nebeneinander, jede öffnet beim Tipp ihre Seite", async () => {
      const bank = { sentence: "Bankverbindung verloren. Beim nächsten Abrufen ist eine TAN nötig.", target: "#/", tag: "bb-bank" };
      const byTag = (shown) => Object.fromEntries(shown.map((n) => [n.tag, [n.title, n.target]]));
      const expected = { "bb-fragen": [second.sentence, "#/fragen"], "bb-bank": [bank.sentence, "#/"] };
      assert.deepEqual(byTag(await push(bank)), expected);
      assert.deepEqual(byTag(await push({ ...second, tag: "bb-fragen" })), expected, "auch andersherum, jede einmal");
      assert.deepEqual(await tap("bb-bank"), { opened: [], left: 1 }, "die Frage bleibt stehen");
      await page.waitForURL((url) => url.origin === origin && ["", "#/"].includes(url.hash));
      assert.deepEqual(await tap("bb-fragen"), { opened: [], left: 0 });
      await page.waitForURL(`${origin}/#/fragen`);
      await page.goto(`${origin}/#/settings`);
      await push(second);
    });

    await t.test("[worker] die offene App geht ohne Neuladen zu „Fragen an dich“", async () => {
      await page.evaluate(() => (window.stillTheSame = true));
      assert.deepEqual(await tap(), { opened: [], left: 0 });
      await page.waitForURL(`${origin}/#/fragen`);
      assert.equal(await page.evaluate(() => window.stillTheSame), true, "nicht neu geladen");
    });

    await t.test("[worker] ohne Bestätigung schickt der Worker das Fenster selbst dorthin", async () => {
      // offline.html ist eine Seite von BB ohne App, sie bestätigt nichts.
      await page.goto(`${origin}/offline.html`);
      await push(first);
      assert.deepEqual(await tap(), { opened: [], left: 0 });
      await page.waitForURL(`${origin}/#/fragen`);
    });

    await t.test("[worker] ohne offene App öffnet der Tipp ein Fenster bei „Fragen an dich“, nie eine fremde Adresse", async () => {
      // Eine Seite außerhalb von BB hält den Kontext offen.
      const other = await context.newPage();
      await page.close();
      for (const target of ["#/fragen", "https://boese.example/", undefined]) {
        await push({ ...first, target });
        assert.deepEqual(await tap(), { opened: [`${origin}/#/fragen`], left: 0 }, target);
      }
      await other.close();
    });
  } finally {
    await fullBrowser.close();
    await new Promise((resolve) => server.close(resolve));
  }
});
