// scripts/minus-ausgleichen.test.mjs
//
// budgeting-q8m4z: Minus in „Zu verteilen“ ausgleichen. Der eine Happy Path am Handy (412 px, Touch): „Ausgleichen“ in
// „Zu tun“ öffnet die Budget-Seite mit dem Sheet, „Rest“ füllt eine Zeile, „Weiter“ der Tastatur springt ins nächste Feld,
// „Zurücknehmen“ schickt einen Auftrag `assignMany`, „Rückgängig“ einen zweiten in die Gegenrichtung. Status, Knopf,
// Zeilen und Reihenfolgen prüfen die .NET-Tests (`BalanceClientTests.fs`), das Layout der Sweep (`budget-ausgleichen*`).
//
// Ausführen: npm run test:scripts -- scripts/minus-ausgleichen.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { getFreePort, startFrontend, stopServer } from "./screenshot-route.mjs";
import { stateNamed } from "./layout-states.mjs";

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

const json = (route, body) => route.fulfill({ contentType: "application/json", body: JSON.stringify(body) });
const eur = (amount) => ({ Amount: amount, Currency: "EUR" });
const guid = (n) => `00000000-0000-0000-0000-${String(n).padStart(12, "0")}`;
const category = (n, name, available) => ({
  Id: guid(n), Name: name, Assigned: eur(available), Activity: eur(0), Available: eur(available),
  Underfunded: null, Target: null, Pause: null, OpenWriteBack: null, CarryoverInYnab: null, ActivityInYnab: null,
});
const MONTH = "2026-11-01";
const month = {
  Month: MONTH,
  ToBeBudgeted: eur(-182.9),
  CopiedAt: null, ToBeBudgetedInYnab: null, MonthOverspent: null, PreviousMonthOverspent: null, MonthOverspentParts: null, PreviousMonthOverspentParts: null,
  Groups: [
    { Name: "Lebenshaltung", Categories: [category(501, "Lebensmittel", 187.7), category(502, "Restaurant", 92)] },
    { Name: "Rücklagen", Categories: [category(503, "Urlaub", 1240)] },
  ],
};
const reportFor = (sent, id) => ({
  ApplicationId: id,
  Month: MONTH,
  Lines: sent.Lines.map((l) => {
    const name = month.Groups.flatMap((g) => g.Categories).find((c) => c.Id === l.CategoryId).Name;
    const amount = Number(l.Amount.Amount);
    const sign = sent.Direction === "ToToBeBudgeted" ? -1 : 1;
    return { CategoryId: l.CategoryId, CategoryName: name, OldAssigned: eur(0), NewAssigned: eur(sign * amount), Outcome: "Written" };
  }),
  ActualToBeBudgeted: null,
});

test("[flow:minus-ausgleichen] Am Handy über Zu tun ausgleichen, mit Rest und Weiter füllen, zurücknehmen und zurückholen", async () => {
  const context = await browser.newContext({ viewport: { width: 412, height: 915 }, hasTouch: true, isMobile: true });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  try {
    await page.route("**/api/**", (r) => r.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht gemockt"}' }));
    await stateNamed("uebersicht-zu-tun-minus").mock(page);
    await page.route("**/api/BudgetApi/getBudgetFrame", (r) =>
      json(r, { Ok: { CurrentMonth: MONTH, Months: [MONTH], CategoryOrder: [guid(501), guid(502), guid(503)], MonthStartHidden: [] } })
    );
    await page.route("**/api/BudgetApi/getBudgetMonth", (r) => json(r, { Ok: month }));
    await page.route("**/api/BudgetApi/getRecentMoveCategories", (r) => json(r, { Ok: [] }));
    const sent = [];
    await page.route("**/api/BudgetApi/assignMany", (r) => {
      const [key, request] = JSON.parse(r.request().postData() ?? "[]");
      sent.push({ key, request });
      return json(r, { Ok: reportFor(request, `0000000${sent.length}-0000-0000-0000-000000000000`) });
    });

    await page.goto(`http://127.0.0.1:${port}/#/`, { waitUntil: "load" });
    const first = page.locator('[data-testid="overview-todo-first"]');
    await first.getByText("Zu verteilen ist im Minus").waitFor();
    await first.getByRole("button", { name: "Ausgleichen" }).tap();
    await page.waitForURL(/#\/budget$/);

    const sheet = page.locator(".bottom-sheet.fixed-height.active");
    const row = (name) => sheet.locator('[data-testid="balance-row"]').filter({ has: page.getByText(name, { exact: true }) });
    await row("Restaurant").waitFor();
    // Erst ins Feld tippen, dann „Rest“: die Pille hält den Fokus im Feld, die Tastatur bleibt offen.
    await row("Restaurant").locator("input").tap();
    await row("Restaurant").getByRole("button", { name: "Rest" }).tap();
    assert.equal(await row("Restaurant").locator("input").inputValue(), "92,00", "Rest füllt das Verfügbar");
    const afterRest = await page.evaluate(() => document.activeElement?.id);
    assert.equal(afterRest, `balance-field-${guid(502)}`, "nach „Rest“ hat das Feld weiter den Fokus");

    // „Weiter“ der Tastatur: Enter im Feld springt ins nächste, der Fokus bleibt in einem Eingabefeld.
    await page.keyboard.press("Enter");
    const focused = await page.evaluate(() => ({ tag: document.activeElement?.tagName, id: document.activeElement?.id }));
    assert.equal(focused.tag, "INPUT", "der Fokus bleibt in einem Feld");
    assert.equal(focused.id, `balance-field-${guid(503)}`, "das nächste Feld");
    await page.keyboard.type("90,90");

    const submit = page.locator('[data-testid="balance-submit"] button');
    await submit.filter({ hasText: "182,90 € zurücknehmen" }).tap();
    const line = sheet.locator('[data-testid="feedback-sheet-line"]');
    await line.filter({ hasText: "182,90 € aus 2 Kategorien zurückgenommen" }).waitFor();
    await line.getByRole("button", { name: "Rückgängig" }).tap();
    await line.filter({ hasText: "Rückgängig: 182,90 € zurück in 2 Kategorien" }).waitFor();

    assert.equal(sent.length, 2, "zwei Aufträge");
    const [run, undo] = sent;
    assert.equal(run.request.Direction, "ToToBeBudgeted", "zurücknehmen");
    assert.equal(undo.request.Direction, "FromToBeBudgeted", "zurückholen");
    assert.deepEqual(undo.request.Lines, run.request.Lines, "dieselben Zeilen und Beträge");
    assert.deepEqual(run.request.Lines.map((l) => l.CategoryId), [guid(502), guid(503)], "Restaurant und Urlaub");
    assert.ok(run.request.CommandId && undo.request.CommandId && run.request.CommandId !== undo.request.CommandId, "eigene Befehls-Id");
    assert.equal(undo.key, MONTH, "Monat des Laufs");
  } finally {
    await context.close();
  }
});
