// infrastructure-xwkss: Vergleich Skizze gegen BB, die reine Logik und die Fälle ohne Browser.
//
// Der Lauf im Browser (Beispiel-Skizze gegen Testseite, abweichendes Paar) steht in
// scripts/skizze-vergleich-invariants.test.mjs und läuft in npm run test:sweeps.

import { test } from "node:test";
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import {
  BREITEN,
  compareMeasurements,
  formatDifference,
  parseArgs,
  validateAnsichten,
} from "./skizze-vergleich.mjs";

const repoRoot = path.resolve(import.meta.dirname, "..");
const SCRIPT = path.join(repoRoot, "scripts", "skizze-vergleich.mjs");

const STIL = {
  fontFamily: "Inter",
  fontSize: "14px",
  fontWeight: "400",
  color: "rgb(1, 2, 3)",
  height: "20px",
  padding: "0px 0px 0px 0px",
  border: "none | none | none | none",
  borderRadius: "0px 0px 0px 0px",
  background: "rgba(0, 0, 0, 0)",
  behind: "rgb(8, 8, 26)",
};

const el = (testid, over = {}) => ({
  testid,
  tag: "span",
  classes: ["text-sm", "text-text-secondary"],
  visible: true,
  ...over,
  style: { ...STIL, ...(over.style ?? {}) },
});

test("gleiche Messungen ergeben keinen Unterschied, die Reihenfolge der Klassen zählt nicht", () => {
  const skizze = [el("a"), el("b")];
  const bb = [el("a", { classes: ["text-text-secondary", "text-sm"] }), el("b")];
  assert.deepEqual(compareMeasurements(skizze, bb), []);
});

test("eine andere Klasse ist ein Unterschied mit den Klassen nur auf einer Seite", () => {
  const diffs = compareMeasurements([el("a")], [el("a", { classes: ["text-sm", "text-text-muted"] })]);
  assert.deepEqual(diffs, [
    { testid: "a", index: null, tag: { skizze: "span", bb: "span" }, art: "klassen", nurSkizze: ["text-text-secondary"], nurBb: ["text-text-muted"] },
  ]);
});

test("jede gemessene Eigenschaft wird verglichen", () => {
  for (const eigenschaft of Object.keys(STIL)) {
    const diffs = compareMeasurements([el("a")], [el("a", { style: { [eigenschaft]: "anders" } })]);
    assert.deepEqual(
      diffs.map((d) => [d.art, d.eigenschaft, d.skizze, d.bb]),
      [["stil", eigenschaft, STIL[eigenschaft], "anders"]],
      eigenschaft
    );
  }
});

test("Sichtbarkeit: verschieden ist ein Unterschied ohne Stilvergleich, beide unsichtbar vergleicht nur Klassen", () => {
  const anders = compareMeasurements([el("a")], [el("a", { visible: false, style: { height: "0px" } })]);
  assert.deepEqual(anders.map((d) => [d.art, d.skizze, d.bb]), [["sichtbar", true, false]]);
  const beide = compareMeasurements(
    [el("a", { visible: false })],
    [el("a", { visible: false, classes: ["text-sm"], style: { height: "0px" } })]
  );
  assert.deepEqual(beide.map((d) => d.art), ["klassen"]);
});

test("mehrfache data-testid werden paarweise bis zur kleineren Anzahl verglichen, mit Nummer", () => {
  const skizze = [el("zeile"), el("zeile"), el("zeile")];
  const bb = [el("zeile"), el("zeile", { style: { fontSize: "16px" } })];
  const diffs = compareMeasurements(skizze, bb);
  assert.deepEqual(diffs.map((d) => [d.testid, d.index, d.eigenschaft]), [["zeile", 2, "fontSize"]]);
  // Die Anzahl selbst ist kein Unterschied (die Daten sind verschieden).
  assert.deepEqual(compareMeasurements([el("zeile")], [el("zeile"), el("zeile")]), []);
});

test("eine data-testid nur auf einer Seite ist ein Unterschied", () => {
  const diffs = compareMeasurements([el("a"), el("nur-skizze", { tag: "h1" })], [el("a"), el("nur-bb", { tag: "div" })]);
  assert.deepEqual(diffs, [
    { testid: "nur-skizze", index: null, tag: { skizze: "h1", bb: null }, art: "nur-skizze" },
    { testid: "nur-bb", index: null, tag: { skizze: null, bb: "div" }, art: "nur-bb" },
  ]);
});

test("eine Ausnahme nimmt nur die Höhe genau dieser data-testid aus", () => {
  const skizze = [el("liste"), el("titel")];
  const bb = [el("liste", { style: { height: "300px", fontSize: "16px" } }), el("titel", { style: { height: "300px" } })];
  const ausnahmen = { liste: { hoehe: "Zeilenzahl hängt von den Daten ab" } };
  const diffs = compareMeasurements(skizze, bb, { ausnahmen });
  assert.deepEqual(diffs.map((d) => [d.testid, d.eigenschaft]), [["liste", "fontSize"], ["titel", "height"]]);
});

test("die Meldung nennt Ansicht, Breite, data-testid, Tag und beide Werte", () => {
  const line = formatDifference({
    ansicht: "liste",
    breite: 412,
    testid: "zeile",
    index: 2,
    tag: { skizze: "span", bb: "div" },
    art: "stil",
    eigenschaft: "fontSize",
    skizze: "14px",
    bb: "20px",
  });
  assert.equal(line, 'liste @ 412 px, [data-testid="zeile"] #2 (Skizze span, BB div): Schriftgröße: Skizze 14px, BB 20px');
  assert.equal(
    formatDifference({ ansicht: "liste", breite: 1440, testid: "a", index: null, tag: { skizze: "span", bb: "span" }, art: "klassen", nurSkizze: ["x"], nurBb: [] }),
    'liste @ 1440 px, [data-testid="a"] (span): Klassen nur in der Skizze: x'
  );
  assert.equal(
    formatDifference({ ansicht: "liste", breite: 390, testid: "a", index: null, tag: { skizze: null, bb: "div" }, art: "nur-bb" }),
    'liste @ 390 px, [data-testid="a"] (div): nur in BB'
  );
  assert.equal(
    formatDifference({ ansicht: "liste", breite: 390, testid: "a", index: null, tag: { skizze: "p", bb: "p" }, art: "sichtbar", skizze: false, bb: true }),
    'liste @ 390 px, [data-testid="a"] (p): sichtbar: Skizze nein, BB ja'
  );
});

test("die Breiten sind die aus .claude/rules/skizze-abgleich.md", () => {
  const rule = fs.readFileSync(path.join(repoRoot, ".claude", "rules", "skizze-abgleich.md"), "utf8");
  const satz = /bei ((?:\d+, )+\d+ und \d+) px/.exec(rule);
  assert.ok(satz, "Satz mit den Breiten in der Regel");
  assert.deepEqual(satz[1].split(/, | und /).map(Number), BREITEN);
});

test("validateAnsichten meldet jede falsche Angabe in vergleich.mjs", () => {
  const ok = {
    liste: { seite: "./liste-bb.html" },
    budget: { route: "/budget", mock: async () => {}, open: async () => {}, wurzel: "main", ausnahmen: { a: { hoehe: "Grund" } } },
  };
  assert.deepEqual(validateAnsichten(ok), []);
  assert.deepEqual(validateAnsichten(null), ["vergleich.mjs exportiert kein Objekt als default (Ansicht → Zustand)"]);
  const errors = validateAnsichten({
    beides: { route: "/a", seite: "x.html", mock: async () => {}, open: async () => {} },
    keins: {},
    ohneMock: { route: "/a", open: async () => {} },
    route: { route: "a", mock: async () => {}, open: async () => {} },
    ausnahme: { seite: "x.html", ausnahmen: { a: { hoehe: "" }, b: { breite: "Grund" } } },
    wurzel: { seite: "x.html", wurzel: 3 },
  });
  assert.deepEqual(errors, [
    "beides: genau eins von route (BB-Zustand) und seite (Testseite)",
    "keins: genau eins von route (BB-Zustand) und seite (Testseite)",
    "ohneMock: mock(page) fehlt",
    "route: route beginnt mit /",
    "ausnahme: Ausnahme für a braucht einen Grund (hoehe: \"…\")",
    "ausnahme: Ausnahme für b: nur hoehe lässt sich ausnehmen, nicht breite",
    "wurzel: wurzel ist ein CSS-Selektor",
  ]);
});

test("parseArgs: Task-Id, Ansicht und --skizzen", () => {
  assert.deepEqual(parseArgs(["--", "beispiel"]), { taskId: "beispiel", ansicht: undefined, skizzenDir: undefined });
  assert.deepEqual(parseArgs(["beispiel", "liste.html", "--skizzen", "x"]), { taskId: "beispiel", ansicht: "liste", skizzenDir: path.resolve("x") });
  assert.deepEqual(parseArgs([]), { taskId: undefined, ansicht: undefined, skizzenDir: undefined });
});

/// Ruft das Skript als Prozess auf (ohne Browser: es endet vor dem Start).
const run = (args) => spawnSync(process.execPath, [SCRIPT, ...args], { cwd: repoRoot, encoding: "utf8" });

test("fehlt die Skizze, endet das Skript mit Exit 2 und nennt den Pfad", () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "skizze-vergleich-"));
  try {
    fs.mkdirSync(path.join(dir, "t1"));
    fs.writeFileSync(path.join(dir, "t1", "vergleich.mjs"), "export default { liste: { seite: './x.html' } };");
    const r = run(["t1", "liste", "--skizzen", dir]);
    assert.equal(r.status, 2, r.stdout + r.stderr);
    assert.match(r.stderr, new RegExp(`Skizze fehlt: ${path.join(dir, "t1", "liste.html").replace(/[.*+?^${}()|[\]\\]/g, "\\$&")}`));
    // Ohne Ansicht und ohne Verzeichnis der Task: der Pfad des Verzeichnisses.
    const r2 = run(["t2", "--skizzen", dir]);
    assert.equal(r2.status, 2, r2.stdout + r2.stderr);
    assert.ok(r2.stderr.includes(`Skizze fehlt: ${path.join(dir, "t2")}`), r2.stderr);
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
});

test("fehlt vergleich.mjs, endet das Skript mit Exit 2 und nennt den Pfad", () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "skizze-vergleich-"));
  try {
    fs.mkdirSync(path.join(dir, "t1"));
    fs.writeFileSync(path.join(dir, "t1", "liste.html"), "<html><body></body></html>");
    const r = run(["t1", "liste", "--skizzen", dir]);
    assert.equal(r.status, 2, r.stdout + r.stderr);
    assert.ok(r.stderr.includes(`vergleich.mjs fehlt: ${path.join(dir, "t1", "vergleich.mjs")}`), r.stderr);
    // Eine Ansicht ohne Zustand und ein Zustand ohne Skizze kann das Skript auch nicht beurteilen.
    fs.writeFileSync(path.join(dir, "t1", "vergleich.mjs"), "export default { andere: { seite: './x.html' } };");
    const r2 = run(["t1", "--skizzen", dir]);
    assert.equal(r2.status, 2, r2.stdout + r2.stderr);
    assert.ok(r2.stderr.includes("liste: kein Zustand in vergleich.mjs"), r2.stderr);
    assert.ok(r2.stderr.includes(`Skizze fehlt: ${path.join(dir, "t1", "andere.html")}`), r2.stderr);
    // Eine fehlende Testseite nennt ihren Pfad.
    fs.writeFileSync(path.join(dir, "t1", "vergleich.mjs"), "export default { liste: { seite: './fehlt.html' } };");
    const r3 = run(["t1", "--skizzen", dir]);
    assert.equal(r3.status, 2, r3.stdout + r3.stderr);
    assert.ok(r3.stderr.includes(`Testseite fehlt: ${path.join(dir, "t1", "fehlt.html")}`), r3.stderr);
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
});

test("ohne Task-Id endet das Skript mit Exit 2 und dem Aufruf", () => {
  const r = run([]);
  assert.equal(r.status, 2);
  assert.match(r.stderr, /Aufruf: npm run skizze:vergleich -- <task-id> \[<ansicht>\]/);
});
