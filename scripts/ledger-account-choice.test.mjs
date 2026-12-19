// scripts/ledger-account-choice.test.mjs
//
// Wächter für `ledger-ybmqc`: das Kassenbuch öffnet im zuletzt gewählten Konto (auch nach
// komplettem Neuladen, gemerkt je Gerät in localStorage), und am Handy (412x915) steht das
// Auswahlfeld „Konto“ mit Saldo, das ein BottomSheet „Konto“ mit „Alle Konten“ und allen Konten
// öffnet (ledger-d9z3n). Gemessen am echten, per Vite gestarteten Fable-Client gegen gemockte
// Ledger-Antworten.
//
// Ausführen: node --test scripts/ledger-account-choice.test.mjs
// (Teil von `npm run test:scripts`.)

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer, waitForPageLoaded, pollUntil } from "./screenshot-route.mjs";
import {
  buildAccountsFixture,
  buildBalancesFixture,
  buildEntriesFixture,
  mockLedgerApi,
} from "./ledger-status-column.mjs";

let frontend;
let frontendPort;
let browser;
const accountsFixture = buildAccountsFixture(3);
const balancesFixture = buildBalancesFixture(accountsFixture.Accounts);
const entriesFixture = buildEntriesFixture(accountsFixture.DefaultAccountId, 12);
const requestedAccounts = [];

async function openPage(width, height) {
  const context = await browser.newContext({ viewport: { width, height } });
  const page = await context.newPage();
  page.setDefaultTimeout(30000);
  await page.route("**/api/**", (route) =>
    route.fulfill({ status: 500, contentType: "application/json", body: '{"error":"not mocked in this test"}' })
  );
  await page.route("**/api/LedgerApi/mirrorYnabBudget", () => {});
  await mockLedgerApi(page, { accountsFixture, balancesFixture, entriesFixture });
  await page.route("**/api/LedgerApi/getLedgerEntriesPage", (route) => {
    requestedAccounts.push(route.request().postData() ?? "");
    route.fulfill({ contentType: "application/json", body: JSON.stringify(entriesFixture) });
  });
  await page.goto(`http://127.0.0.1:${frontendPort}/#/ledger`, { waitUntil: "load" });
  await waitForPageLoaded(page, "/ledger");
  return { context, page };
}

const second = () => accountsFixture.Accounts[1];
const stored = (page) => page.evaluate(() => window.localStorage.getItem("ledger.selectedAccountFilter"));

before(async () => {
  frontendPort = await getFreePort();
  frontend = await startFrontend(frontendPort, undefined);
  browser = await chromium.launch();
});

after(async () => {
  if (browser) await browser.close();
  await stopServer(frontend, frontendPort);
});

// ledger-d9z3n: unter 1024 px ist die Kontowahl ein Auswahlfeld „Konto“ mit Saldo, das ein Sheet „Konto“ öffnet.
test("[flow:konto-wechseln] Handy: Feld zeigt Konto und Saldo, Sheet listet alle Konten mit Saldo, Tipp wechselt und schließt", async () => {
  const { context, page } = await openPage(412, 915);
  const field = page.getByTestId("ledger-account-field");
  await field.waitFor();
  // `Button.view` mit `AriaExpanded`, ohne `Title` und `AriaLabel` (infrastructure-wjwqv; den Gegenfall prüft
  // `budget-page.test.mjs` am Knopf „Suche leeren“).
  const filterButton = page.getByTestId("ledger-handy-filters").getByRole("button", { name: "Filter", exact: true });
  assert.equal(await filterButton.getAttribute("aria-expanded"), "false");
  assert.equal(await filterButton.getAttribute("title"), null, "kein title");
  assert.equal(await filterButton.getAttribute("aria-label"), null, "kein aria-label");
  assert.match(await field.innerText(), /Konto/);
  assert.match(await field.innerText(), new RegExp(accountsFixture.Accounts[0].Name));
  await page.getByTestId("ledger-account-field-balance").waitFor();
  assert.equal(await page.getByTestId("ledger-account-switcher").count(), 0, "kein Titel-Knopf mehr");
  await field.click();
  const sheet = page.locator(".bottom-sheet.active").getByTestId("ledger-account-sheet");
  await sheet.waitFor();
  const text = await sheet.innerText();
  assert.ok(text.includes("Alle Konten"), "Alle Konten fehlt im Sheet");
  for (const a of accountsFixture.Accounts) assert.ok(text.includes(a.Name), `${a.Name} fehlt im Sheet`);
  assert.ok(
    text.indexOf("Alle Konten") < text.indexOf(accountsFixture.Accounts[0].Name),
    "Alle Konten steht nicht zuoberst"
  );
  assert.ok(/€/.test(text), "Salden stehen im Sheet");
  const chosen = sheet.locator('[aria-current="true"]');
  assert.equal(await chosen.count(), 1, "genau ein Konto ist gewählt");
  assert.match(await chosen.innerText(), new RegExp(accountsFixture.Accounts[0].Name));
  const before = requestedAccounts.length;
  await sheet.getByText(second().Name).click();
  // Das Sheet bleibt im DOM und gleitet aus; offen heißt `.bottom-sheet.active`.
  await page.waitForFunction(() => document.querySelectorAll(".bottom-sheet.active").length === 0);
  assert.match(await field.innerText(), new RegExp(second().Name));
  assert.equal(await stored(page), `account:${second().Id}`);
  await pollUntil(() => requestedAccounts.length > before);
  assert.ok(requestedAccounts.length > before, "Liste wurde nicht neu geladen");
  // Neuladen: das Handy öffnet im gemerkten Konto.
  await page.reload({ waitUntil: "load" });
  await waitForPageLoaded(page, "/ledger");
  await page.getByTestId("ledger-account-field").waitFor();
  assert.match(await page.getByTestId("ledger-account-field").innerText(), new RegExp(second().Name));
  await context.close();
});
