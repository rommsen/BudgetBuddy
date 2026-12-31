// scripts/consors-tan.test.mjs
//
// Karte Consors mit TAN (banking-import-nqgt0, ADR 0126). Echter Client gegen gemockte Antworten (erfundene Werte, nie eine
// echte Bank).
//
// Im Browser bleiben der Happy Path am Handy vom Sheet „Abrufen“ bis zum gespeicherten Depot und der Sprung zur Karte,
// während die Einstellungen schon offen sind: das schließende Sheet stellt die Scrollposition der Seite wieder her, die Karte
// muss trotzdem im Bild stehen. Welche Antwort was zeigt, prüfen `SettingsConsorsCardTests.fs` und `FetchSheetTests.fs` unter
// .NET, das Layout der Sweep.
//
// Ausführen: npm run test:scripts -- scripts/consors-tan.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer } from "./screenshot-route.mjs";
import { stateNamed, mockSettingsIng, consorsView, consorsCard, syncSession } from "./layout-states.mjs";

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

const TAN = "739164";
const NO_ING = { HasUser: false, HasPin: false, Accounts: [], LoginBlock: null, SidecarConfigured: false, Depots: [] };

/// Die App am Handy mit einem Server, der „TAN nötig“ führt, bis die TAN kommt. `ing`: das Ergebnis der ING im Abruf.
async function open({ ing = { BankSkipped: "NotSetUp" } } = {}) {
  const context = await browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  const server = { tanNeeded: true, tans: [], depots: [], urls: [], finishFetch: null };
  page.on("request", (r) => server.urls.push(r.url()));
  await page.route("**/api/**", (r) => r.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht gemockt"}' }));
  // Die Einstellungen zuletzt: ihr Nutzer des Geräts gälte sonst nicht, und „Wer bist du?“ stünde vor jeder Seite.
  await stateNamed("abrufen-tan").mock(page);
  await mockSettingsIng(NO_ING, consorsView())(page);
  const settings = () => ({
    Comdirect: null,
    DefaultAccountId: null,
    QuickAddAccountId: null,
    Sync: { DaysToFetch: 30, AutoFetchEnabled: true, AutoFetchIntervalMinutes: 360 },
    Ing: NO_ING,
    Consors: consorsView({ TanNeeded: server.tanNeeded }),
  });
  await page.route("**/api/SettingsApi/getSettings", (r) => json(r, settings()));
  await page.route("**/api/SettingsApi/connectConsorsWithTan", (r) => {
    server.tans.push(JSON.parse(r.request().postData()));
    server.tanNeeded = false;
    return json(r, { Ok: { ConsorsConnected: [[{ Key: "4321", Product: "Depot", LedgerAccountName: null }], "HoldingsNotAsked"] } });
  });
  await page.route("**/api/SettingsApi/saveConsorsDepot", (r) => {
    server.depots.push(JSON.parse(r.request().postData()));
    return json(r, { Ok: null });
  });
  await page.route("**/api/SyncApi/startSync", async (r) => {
    await new Promise((resolve) => (server.finishFetch = resolve));
    const none = syncSession("Completed");
    await json(r, {
      Ok: {
        Fetched: {
          ...none,
          Banks: [
            { Bank: "Ing", Outcome: ing },
            { Bank: "Consors", Outcome: { BankSkipped: "TanNeeded" } },
            { Bank: "Comdirect", Outcome: { BankRan: [none.Counts, null] } },
          ],
        },
      },
    });
  });
  await page.goto(`http://localhost:${port}/`);
  await page.locator('[data-testid="overview-month"]').waitFor();
  await page.getByRole("button", { name: "Abrufen" }).locator("visible=true").first().tap();
  await page.waitForFunction(() => document.querySelector('.bottom-sheet.active [data-testid="fetch-running"]'));
  return { context, page, server };
}

const sheet = (page) => page.locator(".bottom-sheet.active").first();
const tanField = (page) => consorsCard(page).getByTestId("settings-consors-tan-input");

/// Kopf und TAN-Feld der Karte stehen im Bild, der Fokus liegt auf dem Kopf.
async function atCard(page) {
  await tanField(page).waitFor();
  await page.waitForFunction(() => document.activeElement?.id === "consors-verbindung-kopf");
  await page.waitForFunction(() => {
    const inView = (el) => {
      const box = el?.getBoundingClientRect();
      return Boolean(box) && box.top >= 0 && box.bottom <= window.innerHeight;
    };
    return inView(document.getElementById("consors-verbindung-kopf")) && inView(document.getElementById("consors-tan"));
  });
}

test("[flow:consors-tan] Vom Sheet „Abrufen“ über „TAN eingeben“ zur Karte, nach dem Neuladen anmelden, das Depot speichern, „Zu tun“ nennt Consors nicht mehr", async () => {
  const { context, page, server } = await open();
  try {
    server.finishFetch();
    await sheet(page).getByRole("button", { name: "TAN eingeben" }).tap();
    await atCard(page);
    // Der Wechsel in die Consorsbank-App: Android lädt die Seite danach womöglich neu.
    await page.reload();
    await tanField(page).tap();
    await page.keyboard.type(TAN);
    await consorsCard(page).getByRole("button", { name: "Mit TAN anmelden" }).dblclick();
    await consorsCard(page).getByRole("button", { name: "Depot speichern" }).tap();
    await consorsCard(page).getByText("Depot gespeichert").waitFor();
    await consorsCard(page).getByText("Konto „Consors-Depot“").waitFor();
    assert.deepEqual(server.tans, [[TAN]], "genau ein Aufruf mit der TAN");
    assert.deepEqual(server.depots, [[{ ChoiceKey: "4321", ChoiceName: "Consors-Depot" }]], "das Depot mit dem vorbelegten Namen");
    const stored = await page.evaluate(() => JSON.stringify([{ ...localStorage }, { ...sessionStorage }, location.href]));
    assert.ok(!stored.includes(TAN) && !server.urls.some((url) => url.includes(TAN)), "die TAN steht weder im Speicher des Browsers noch in einer Adresse");
    await page.getByRole("button", { name: "Übersicht" }).or(page.getByRole("link", { name: "Übersicht" })).locator("visible=true").first().tap();
    await page.locator('[data-testid="overview-todos"]').waitFor();
    await page.waitForFunction(() => !document.body.innerText.includes("Consors braucht eine TAN"));
  } finally {
    await context.close();
  }
});

test("[scroll] „TAN eingeben“ bei offenen Einstellungen: nach dem Schließen des Sheets steht die Karte Consors im Bild", async () => {
  const { context, page, server } = await open({ ing: { BankSkipped: { LoginBlocked: "Die ING hat das Passwort abgelehnt." } } });
  try {
    server.tanNeeded = false;
    await sheet(page).getByRole("button", { name: "Schließen" }).tap();
    await page.evaluate(() => (location.hash = "#/settings"));
    await consorsCard(page).getByText("Eingerichtet").waitFor();
    // Der Abruf endet mit „TAN nötig“, während die Einstellungen offen sind.
    server.tanNeeded = true;
    server.finishFetch();
    await tanField(page).waitFor();
    await page.evaluate(() => window.scrollTo(0, 0));
    await page.getByRole("button", { name: "Ansehen" }).tap();
    await sheet(page).getByRole("button", { name: "TAN eingeben" }).tap();
    await atCard(page);
  } finally {
    await context.close();
  }
});
