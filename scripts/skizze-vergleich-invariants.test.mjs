// infrastructure-xwkss: Vergleich Skizze gegen BB im Browser.
//
// Die Beispiel-Skizze gegen eine Testseite mit gleichem Markup endet mit Exit 0; ein absichtlich abweichendes Paar
// (andere Klasse, andere Schriftgröße über eine ungeschichtete Regel, gleiche Klasse auf anderer Fläche) meldet jeden
// der drei Unterschiede an jeder Breite und endet mit Exit 1, eine data-testid außerhalb der Wurzel und eine Höhe mit
// Ausnahme meldet es nicht. Ein BB-Zustand aus scripts/layout-states.mjs mit `wurzel` misst nur darunter. Die
// Vergleichslogik selbst prüft scripts/skizze-vergleich.test.mjs ohne Browser im Gate.
//
// Läuft nicht im Gate. Ausführen: npm run test:sweeps oder npm run test:scripts -- scripts/skizze-vergleich-invariants.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import path from "node:path";
import { pathToFileURL } from "node:url";
import { chromium } from "playwright";
import { stateNamed } from "./layout-states.mjs";
import { getFreePort, startStaticFrontend, stopServer } from "./screenshot-route.mjs";
import { BREITEN, runVergleich } from "./skizze-vergleich.mjs";

const repoRoot = path.resolve(import.meta.dirname, "..");
const FIXTURES = path.join(repoRoot, "scripts", "fixtures", "skizze-vergleich");

let browser;

before(async () => {
  browser = await chromium.launch();
});

after(async () => {
  if (browser) await browser.close();
});

test("[layout] Skizzen-Vergleich: die Beispiel-Skizze gegen eine Testseite mit gleichem Markup endet ohne Unterschied", async () => {
  const errors = [];
  const { code, lines } = await runVergleich({ taskId: "beispiel", browser, log: () => {}, error: (e) => errors.push(e) });
  assert.deepEqual(errors, []);
  assert.deepEqual(lines, []);
  assert.equal(code, 0);
});

/// Ruft das Skript als Prozess auf (asynchron, damit der Browserstart gezählt wird) und liefert Exit-Code und Ausgabe.
function runCli(args) {
  return new Promise((resolve, reject) => {
    const child = spawn(process.execPath, [path.join(repoRoot, "scripts", "skizze-vergleich.mjs"), ...args], { cwd: repoRoot });
    let stdout = "";
    let stderr = "";
    child.stdout.on("data", (b) => (stdout += b));
    child.stderr.on("data", (b) => (stderr += b));
    child.on("error", reject);
    child.on("exit", (code) => resolve({ code, stdout, stderr }));
  });
}

/// Liest die berechnete Hintergrundfarbe eines Elements aus einer Fixture-Seite.
async function backgroundOf(file, selector) {
  const page = await browser.newPage();
  try {
    await page.goto(pathToFileURL(path.join(FIXTURES, file)).href, { waitUntil: "load" });
    return await page.locator(selector).evaluate((e) => getComputedStyle(e).backgroundColor);
  } finally {
    await page.close();
  }
}

test("[layout] Skizzen-Vergleich: ein abweichendes Paar meldet jeden der drei Unterschiede mit data-testid und Breite und endet mit Exit 1", async () => {
  const { code, stdout, stderr } = await runCli(["abweichend", "--skizzen", FIXTURES]);
  assert.equal(code, 1, stdout + stderr);
  const lines = stdout.split("\n");
  // Fläche dahinter: in BB ist der Abschnitt durchsichtig, gemeldet wird die Fläche von body; in der Skizze die Karte.
  const app = await backgroundOf("abweichend/liste-bb.html", "body");
  const karte = await backgroundOf("abweichend/liste.html", "section");
  assert.notEqual(app, karte);
  for (const breite of BREITEN) {
    const at = (testid, rest) => lines.some((l) => l.startsWith(`liste @ ${breite} px, [data-testid="${testid}"] (span): ${rest}`));
    assert.ok(at("v-klasse", "Klassen nur in der Skizze: text-text-secondary; nur in BB: text-text-muted"), `andere Klasse @ ${breite}\n${stdout}`);
    assert.ok(at("v-groesse", "Schriftgröße: Skizze 14px, BB 20px"), `andere Schriftgröße @ ${breite}\n${stdout}`);
    assert.ok(lines.includes(`liste @ ${breite} px, [data-testid="v-flaeche"] (span): Fläche dahinter: Skizze ${karte}, BB ${app}`), `andere Fläche @ ${breite}\n${stdout}`);
    // Bei v-flaeche weicht nur die Fläche ab, bei v-groesse sind die Klassen gleich.
    assert.ok(!at("v-flaeche", "Klassen"), stdout);
    assert.ok(!at("v-groesse", "Klassen"), stdout);
  }
  // v-aussen steht außerhalb der Wurzel, die Höhe von v-hoehe ist ausgenommen: keine Zeile zu beiden.
  assert.ok(!stdout.includes('"v-aussen"'), stdout);
  assert.ok(!stdout.includes('"v-hoehe"'), stdout);
  // Kein weiterer Unterschied: je Breite fünf Zeilen, die drei oben und ihre Folgen (v-klasse: Farbe aus der anderen
  // Klasse, v-groesse: Höhe aus der größeren Schrift).
  assert.equal(lines.filter((l) => l.startsWith("liste @ ")).length, 5 * BREITEN.length, stdout);
  for (const breite of BREITEN) {
    assert.ok(lines.some((l) => l.startsWith(`liste @ ${breite} px, [data-testid="v-klasse"] (span): Farbe: `)), stdout);
    assert.ok(lines.some((l) => l.startsWith(`liste @ ${breite} px, [data-testid="v-groesse"] (span): Höhe: `)), stdout);
  }
});

test("[layout] Skizzen-Vergleich: ein BB-Zustand mit Wurzel misst nur darunter, eine data-testid außerhalb erscheint nicht", async () => {
  const dist = process.env.BB_GUARD_DIST;
  assert.ok(dist, "BB_GUARD_DIST fehlt (npm run test:sweeps setzt es)");
  // Welche data-testid in diesem Zustand außerhalb von main stehen, liest der Test aus BB selbst.
  const zustand = stateNamed("kategorien");
  const port = await getFreePort();
  const frontend = await startStaticFrontend(dist, port);
  let aussen;
  try {
    const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
    await page.route("**/api/**", (route) => route.fulfill({ status: 500, contentType: "application/json", body: "{}" }));
    await zustand.mock(page);
    await page.goto(`http://127.0.0.1:${port}/#${zustand.route}`, { waitUntil: "load" });
    await zustand.open(page, { width: 1440, mobile: false });
    aussen = await page.evaluate(() => [...new Set([...document.querySelectorAll("[data-testid]")].filter((e) => !e.closest("main")).map((e) => e.dataset.testid))]);
    await page.close();
  } finally {
    await stopServer(frontend, port);
  }
  assert.ok(aussen.length > 0, "der Zustand hat data-testid außerhalb von main");

  const errors = [];
  const { code, lines } = await runVergleich({ taskId: "bb-zustand", skizzenDir: FIXTURES, browser, log: () => {}, error: (e) => errors.push(e) });
  assert.notEqual(code, 2, errors.join("\n"));
  // Gemessen wurde BB: die Skizze hat keine data-testid, also steht jede unter main als „nur in BB“.
  assert.ok(lines.some((l) => l.endsWith(": nur in BB")), lines.join("\n"));
  for (const testid of aussen) {
    assert.ok(!lines.some((l) => l.includes(`[data-testid="${testid}"]`)), `${testid} liegt außerhalb der Wurzel\n${lines.join("\n")}`);
  }
});
