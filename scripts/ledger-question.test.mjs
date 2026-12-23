// scripts/ledger-question.test.mjs
//
// Rückfrage an einen Nutzer im Kassenbuch-Detail (ledger-p2hd0), am echten, per Vite gestarteten Fable-Client gegen
// gemockte Antworten (nie die echte Entwicklungsdatenbank): der Knopf „Lena fragen“ bzw. „Frage zurücknehmen“ samt Marke
// in der Zeile, und ab drei Nutzern die Auswahl „Fragen“ mit Fokus und Pfeiltasten. Welche Texte und Zustände nach einem
// Befehl stehen, prüfen `LedgerQuestionClientTests.fs` und `LedgerPcOrderTests.fs`.
//
// Ausführen: node --test scripts/ledger-question.test.mjs
// (Teil von `npm run test:scripts`.)

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer, waitForPageLoaded } from "./screenshot-route.mjs";
import { buildAccountsFixture, buildBalancesFixture, buildEntryFixture, mockFilterBarApi } from "./ledger-filter-bar.mjs";
import { MAX_ID, mockUsers, openQuestion, user, USERS } from "./user-fixture.mjs";

let frontend;
let frontendPort;
let browser;

const TODAY = new Date().toLocaleDateString("sv-SE", { timeZone: "Europe/Berlin" }) + "T00:00:00.0000000";
const [ROMAN] = USERS;
const MAX = user(MAX_ID, "Max");
const QUESTION_ID = "6f1e0c2a-5b7d-4e3f-9a10-0000000000f7";

/// Das Kassenbuch mit drei Buchungen und diesen Nutzern. `calls` sammelt die Befehle zur Rückfrage.
async function open(users) {
  const context = await browser.newContext({ viewport: { width: 1440, height: 900 } });
  const page = await context.newPage();
  page.setDefaultTimeout(30000);
  const calls = [];
  const accountsFixture = buildAccountsFixture(2);
  const entries = ["Rewe", "Bahn", "Kiosk"].map((payee, n) =>
    buildEntryFixture(accountsFixture.DefaultAccountId, n + 1, { Date: TODAY, NeedsReview: false, Payee: payee })
  );
  await page.route("**/api/**", (route) =>
    route.fulfill({ status: 500, contentType: "application/json", body: '{"error":"not mocked in this test"}' })
  );
  await mockUsers(page, users);
  await mockFilterBarApi(page, {
    accountsFixture,
    balancesFixture: buildBalancesFixture(accountsFixture.Accounts),
    resolveEntries: () => entries,
  });
  const answer = (route, question, undo) =>
    route.fulfill({ contentType: "application/json", body: JSON.stringify({ Ok: { Question: question, Undo: undo } }) });
  await page.route("**/api/LedgerApi/getEntryHistory", (route) => route.fulfill({ contentType: "application/json", body: "[]" }));
  await page.route("**/api/LedgerApi/askUser", (route) => {
    const [entryId, asked] = route.request().postDataJSON();
    calls.push(["askUser", entryId, asked.UserId ?? asked[1]]);
    const target = users.find((u) => u.Id.UserId === calls.at(-1)[2]);
    answer(route, openQuestion(QUESTION_ID, ROMAN, target), { EntryId: entryId, ExpectedQuestionId: QUESTION_ID, PreviousQuestionId: null });
  });
  await page.route("**/api/LedgerApi/withdrawQuestion", (route) => {
    const [entryId, questionId] = route.request().postDataJSON();
    calls.push(["withdrawQuestion", entryId, questionId]);
    answer(route, null, { EntryId: entryId, ExpectedQuestionId: null, PreviousQuestionId: questionId });
  });
  await page.goto(`http://127.0.0.1:${frontendPort}/#/ledger`, { waitUntil: "load" });
  await waitForPageLoaded(page, "/ledger");
  await row(page, "Rewe").locator("td").nth(2).click();
  await ask(page).waitFor();
  return { context, page, calls, entryId: entries[0].Id };
}

const row = (page, text) => page.locator("table tbody tr", { hasText: text }).first();
const ask = (page) => page.getByTestId("ledger-detail-panel").getByTestId("detail-ask");
const askReads = (page, text) =>
  page.waitForFunction((t) => document.querySelector('[data-testid="detail-ask"]')?.textContent?.trim() === t, text);

before(async () => {
  frontendPort = await getFreePort();
  frontend = await startFrontend(frontendPort, undefined);
  browser = await chromium.launch();
});

after(async () => {
  if (browser) await browser.close();
  await stopServer(frontend, frontendPort);
});

test("[flow:rueckfrage] Am PC Lena fragen und zurücknehmen, mit drei Nutzern Max über die Auswahl fragen", async () => {
  const two = await open(USERS);
  try {
    await askReads(two.page, "Lena fragen");
    await ask(two.page).click();
    await askReads(two.page, "Frage zurücknehmen");
    assert.equal(await row(two.page, "Rewe").getByTestId("question-mark").innerText().then((t) => t.trim()), "an Lena");
    await ask(two.page).click();
    await askReads(two.page, "Lena fragen");
    assert.equal(await row(two.page, "Rewe").getByTestId("question-mark").count(), 0, "die Marke ist weg");
    assert.deepEqual(two.calls, [["askUser", two.entryId, USERS[1].Id.UserId], ["withdrawQuestion", two.entryId, QUESTION_ID]]);
  } finally {
    await two.context.close();
  }

  const three = await open([...USERS, MAX]);
  try {
    await askReads(three.page, "Fragen");
    await ask(three.page).click();
    await three.page.getByRole("menuitem", { name: "Max fragen" }).click();
    await askReads(three.page, "Frage zurücknehmen");
    assert.deepEqual(three.calls, [["askUser", three.entryId, MAX_ID]]);
  } finally {
    await three.context.close();
  }
});

// Die Liste dahinter bewegt mit den Pfeilen ihre Markierung und schließt mit Esc das Detail: die offene Auswahl behält
// diese Tasten für sich und gibt den Fokus danach zurück.
test("[tastatur] Die Auswahl „Fragen“ öffnet mit L, wandert mit den Pfeilen und schließt mit Esc, das Detail bleibt offen", async () => {
  const { context, page, calls, entryId } = await open([...USERS, MAX]);
  const focused = () => page.evaluate(() => document.activeElement?.textContent?.trim());
  try {
    await ask(page).focus();
    await page.keyboard.press("l");
    await page.getByRole("menu").waitFor();
    assert.equal(await focused(), "Lena fragen", "der erste Eintrag hat den Fokus");
    await page.keyboard.press("ArrowDown");
    assert.equal(await focused(), "Max fragen");
    await page.keyboard.press("ArrowDown");
    assert.equal(await focused(), "Lena fragen", "wieder von vorn");
    assert.equal(await page.getByTestId("detail-title").filter({ visible: true }).first().innerText(), "Rewe", "die Markierung blieb");
    await page.keyboard.press("Escape");
    await page.getByRole("menu").waitFor({ state: "detached" });
    assert.equal(await focused(), "Fragen", "der Fokus ist zurück am Knopf");
    assert.ok(await ask(page).isVisible(), "das Detail blieb offen");
    await page.keyboard.press("Enter");
    await page.getByRole("menu").waitFor();
    await page.keyboard.press("ArrowUp");
    await page.keyboard.press("Enter");
    await askReads(page, "Frage zurücknehmen");
    assert.deepEqual(calls, [["askUser", entryId, MAX_ID]], "Enter fragt genau einmal");
  } finally {
    await context.close();
  }
});
