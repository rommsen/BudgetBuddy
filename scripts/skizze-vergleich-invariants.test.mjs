// infrastructure-xwkss: Vergleich Skizze gegen BB im Browser.
//
// Die Beispiel-Skizze gegen eine Testseite mit gleichem Markup endet mit Exit 0; ein absichtlich abweichendes Paar
// (andere Klasse, andere Schriftgröße über eine ungeschichtete Regel, gleiche Klasse auf anderer Fläche) meldet jeden
// der drei Unterschiede an jeder Breite und endet mit Exit 1. Die Vergleichslogik selbst prüft
// scripts/skizze-vergleich.test.mjs ohne Browser im Gate.
//
// Läuft nicht im Gate. Ausführen: npm run test:sweeps oder npm run test:scripts -- scripts/skizze-vergleich-invariants.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import path from "node:path";
import { chromium } from "playwright";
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

const quiet = { log: () => {}, error: () => {} };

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

test("[layout] Skizzen-Vergleich: ein abweichendes Paar meldet jeden der drei Unterschiede mit data-testid und Breite und endet mit Exit 1", async () => {
  const { code, stdout, stderr } = await runCli(["abweichend", "--skizzen", FIXTURES]);
  assert.equal(code, 1, stdout + stderr);
  const lines = stdout.split("\n");
  for (const breite of BREITEN) {
    const at = (testid, rest) => lines.some((l) => l.startsWith(`liste @ ${breite} px, [data-testid="${testid}"] (span): ${rest}`));
    assert.ok(at("v-klasse", "Klassen nur in der Skizze: text-text-secondary; nur in BB: text-text-muted"), `andere Klasse @ ${breite}\n${stdout}`);
    assert.ok(at("v-groesse", "Schriftgröße: Skizze 14px, BB 20px"), `andere Schriftgröße @ ${breite}\n${stdout}`);
    assert.ok(at("v-flaeche", "Fläche dahinter: Skizze "), `andere Fläche @ ${breite}\n${stdout}`);
    // Bei v-flaeche weicht nur die Fläche ab, bei v-groesse sind die Klassen gleich.
    assert.ok(!at("v-flaeche", "Klassen"), stdout);
    assert.ok(!at("v-groesse", "Klassen"), stdout);
  }
  // Im Prozess dasselbe Ergebnis wie in der Ausgabe.
  const inProcess = await runVergleich({ taskId: "abweichend", skizzenDir: FIXTURES, browser, ...quiet });
  assert.equal(inProcess.code, 1);
  assert.deepEqual(inProcess.lines, lines.filter((l) => l.startsWith("liste @ ")));
});
