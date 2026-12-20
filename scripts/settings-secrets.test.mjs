// scripts/settings-secrets.test.mjs
//
// Gerenderter Beleg für `infrastructure-s1r95`: die Settings-Seite zeigt gesetzte Secrets als
// "gesetzt" und speichert die Comdirect-Felder ohne neue Eingabe. Echter Vite-Client
// gegen gemockte Settings-API (erfundene Werte). Dass der Server die leeren Felder als "alten
// Wert behalten" liest, belegt `src/Tests/SettingsSecretsTests.fs`.
//
// infrastructure-t5m2b: hier bleibt das Speichern als Happy Path (was Fable.Remoting wirklich schickt). Sperre,
// verlorene Antwort, Rückfrage, Trennen samt gescheitertem ersten Versuch, TAN-Block und "nicht lesbar" prüfen
// `ClientCommandTests.fs` und `BankConnectionTests.fs` ("Einstellungen: Stand, Trennen und Rückfrage im Client");
// den Browser-Test „Bank trennen“ am Handy gibt es seit infrastructure-b2d9t nicht mehr.
//
// Ausführen: node --test scripts/settings-secrets.test.mjs
// (Teil von `npm run test:scripts`.)

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer } from "./screenshot-route.mjs";

const settings = {
  Comdirect: { HasClientId: true, HasClientSecret: true, HasUsername: true, HasPassword: true, AccountId: "konto-1" },
  DefaultAccountId: null, QuickAddAccountId: null,
  Sync: { DaysToFetch: 30, AutoFetchEnabled: true, AutoFetchIntervalMinutes: 360 },
  Ing: { HasUser: false, HasPin: false, Accounts: [], LoginBlock: null, SidecarConfigured: false, Depots: [] },
};
const json = (body) => ({ contentType: "application/json", body: JSON.stringify(body) });

let frontend, port, browser;
before(async () => {
  port = await getFreePort();
  frontend = await startFrontend(port, undefined);
  browser = await chromium.launch();
});
after(async () => {
  await browser?.close();
  await stopServer(frontend);
});

test("[flow:zugangsdaten-speichern] Speichern schickt den neuen Benutzernamen und lässt die übrigen Zugangsdaten leer", async () => {
  const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
  page.setDefaultTimeout(30000);
  const saved = [];
  await page.route("**/api/**", (route) => route.fulfill({ status: 500, contentType: "application/json", body: '{"error":"not mocked"}' }));
  await page.route("**/api/SettingsApi/getSettings", (r) => r.fulfill(json(settings)));
  await page.route("**/api/SettingsApi/getLenaFlagSettings", (r) => r.fulfill(json({ SavedColor: null, SuggestedColor: null })));
  await page.route("**/api/SyncApi/getBankConnectionStatus", (r) => r.fulfill(json("BankDisconnected")));
  await page.route("**/api/SettingsApi/saveComdirectCredentials", (r) => {
    saved.push(r.request().postDataJSON());
    r.fulfill(json({ Ok: null }));
  });

  await page.goto(`http://localhost:${port}/#/settings`);
  const card = page.getByRole("heading", { name: "Comdirect-Verbindung" }).locator("xpath=ancestor::div[2]");
  await card.getByText("Client-Secret", { exact: true }).waitFor();
  assert.equal(await card.getByText("gesetzt", { exact: true }).count(), 4, "alle vier Zugangsdaten stehen als gesetzt da");

  await card.getByRole("button", { name: "Bearbeiten" }).click();
  await card.getByPlaceholder("Deine Zugangsnummer").waitFor();
  // Der Hinweis steht unter dem Feld, das leere Feld zeigt keinen gespeicherten Wert.
  assert.equal(await card.getByText("Gesetzt. Leer lassen, um den Wert zu behalten").count(), 4);
  assert.equal(await card.getByPlaceholder("Deine Zugangsnummer").inputValue(), "");
  assert.equal(await card.getByPlaceholder("Deine API Client-ID").inputValue(), "");
  // banking-import-gc66m: jedes der fünf Felder hat ein Label, das per `for` auf das Feld zeigt (zugänglicher Name).
  for (const [label, placeholder] of [
    ["Client-ID", "Deine API Client-ID"],
    ["Client-Secret", "Dein API Client-Secret"],
    ["Benutzername (Zugangsnummer)", "Deine Zugangsnummer"],
    ["PIN", "Deine Comdirect-PIN"],
    ["Konto-ID", "Deine Comdirect Konto-ID"],
  ]) {
    assert.equal(
      await card.getByLabel(label).getAttribute("placeholder"),
      placeholder,
      `das Label „${label}“ benennt sein Feld`
    );
  }
  await card.getByLabel("Benutzername (Zugangsnummer)").fill("neuer-name");
  await card.getByRole("button", { name: "Zugangsdaten speichern" }).click();

  await card.getByRole("button", { name: "Bearbeiten" }).waitFor();
  // Fable.Remoting schickt die Argumente als Array.
  const [credentials] = saved[0];
  assert.equal(credentials.Username, "neuer-name");
  assert.equal(credentials.ClientId, "");
  assert.equal(credentials.ClientSecret, "");
  assert.equal(credentials.Password, "");
  assert.equal(await card.getByText("gesetzt", { exact: true }).count(), 4, "nach dem Speichern weiter gesetzt");
  await page.close();
});

// banking-import-n4z2a, Kriterium 5: am Handy (412 px, Touch) schließt der Wechsel von „Benutzername“ zu „Passwort“ der
// Karte ING die Tastatur nicht. Die Tastatur bleibt offen, solange der Fokus ohne Umweg von Eingabefeld zu Eingabefeld
// geht; das prüft nur das echte DOM.
// banking-import-gc66m: in der Kontenwahl zeigt das Label „Ab (Stichtag)“ jedes Kontos per `for` auf sein Datumsfeld
// (`DateFieldProps.Id`); ein Tipp aufs Label gibt den Fokus ins Feld.
test("[fokus] Karte ING am Handy: der Tipp von Benutzername auf Passwort gibt den Fokus direkt weiter, der Tipp auf „Ab (Stichtag)“ ins Datumsfeld", async () => {
  const context = await browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
  const page = await context.newPage();
  page.setDefaultTimeout(30000);
  try {
    await page.route("**/api/**", (route) => route.fulfill({ status: 500, contentType: "application/json", body: '{"error":"not mocked"}' }));
    await page.route("**/api/SettingsApi/getSettings", (r) =>
      r.fulfill(json({ ...settings, Ing: { HasUser: true, HasPin: true, Accounts: [], LoginBlock: null, SidecarConfigured: true, Depots: [] } }))
    );
    await page.route("**/api/SettingsApi/getLenaFlagSettings", (r) => r.fulfill(json({ SavedColor: null, SuggestedColor: null })));
    await page.route("**/api/SyncApi/getBankConnectionStatus", (r) => r.fulfill(json("BankDisconnected")));
    await page.route("**/api/LedgerApi/getBudgetAccounts", (r) => r.fulfill(json({ Ok: [] })));
    await page.route("**/api/SettingsApi/testIngConnection", (r) =>
      r.fulfill(json({ Ok: { BankAccounts: [
        { Iban: "DE00 0000 0000 0000 0047 11", ProductName: "Girokonto", StatementsAllowed: true },
        { Iban: "DE00000000000000000815", ProductName: "Extra-Konto", StatementsAllowed: true },
      ], OfferedDepots: [] } }))
    );

    await page.goto(`http://localhost:${port}/#/settings`);
    const card = page.locator('[data-testid="settings-ing-card"]');
    await card.getByRole("button", { name: "Bearbeiten" }).tap();
    const user = card.locator("#ing-user");
    const pin = card.locator("#ing-pin");
    await user.tap();
    await page.keyboard.type("1234567890");
    // Wohin der Fokus beim Verlassen von „Benutzername“ geht: ein Umweg über die Seite schlösse die Tastatur.
    await user.evaluate((el) => {
      window.__ingFocusTarget = "noch nicht verlassen";
      el.addEventListener("focusout", (e) => { window.__ingFocusTarget = e.relatedTarget?.id ?? "kein Ziel"; }, { once: true });
    });
    await pin.tap();
    await page.keyboard.type("geheim1");
    assert.equal(await page.evaluate(() => window.__ingFocusTarget), "ing-pin", "der Fokus geht direkt ins Passwort");
    assert.equal(await page.evaluate(() => document.activeElement?.id), "ing-pin", "das Passwort hat den Fokus");
    assert.equal(await user.inputValue(), "1234567890", "das Feld Benutzername bleibt dasselbe, mit dem Text");

    // Kontenwahl nach einem gelungenen Verbindungstest: je Konto ein Stichtag mit Label per `for`.
    await card.getByRole("button", { name: "Abbrechen" }).tap();
    await card.getByRole("button", { name: "Verbindung testen" }).tap();
    const startDates = card.getByLabel("Ab (Stichtag)", { exact: true });
    await startDates.first().waitFor();
    assert.deepEqual(
      await startDates.evaluateAll((els) => els.map((el) => el.id)),
      ["ing-start-DE00000000000000004711", "ing-start-DE00000000000000000815"],
      "das Label jedes Kontos benennt sein Datumsfeld"
    );
    await card.locator("label", { hasText: "Ab (Stichtag)" }).nth(1).tap();
    assert.equal(await page.evaluate(() => document.activeElement?.id), "ing-start-DE00000000000000000815", "der Tipp aufs Label fokussiert das Feld");
  } finally {
    await context.close();
  }
});
