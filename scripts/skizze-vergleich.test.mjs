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
  isTransparent,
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

test("bei einer Zeile in der Skizze und zwei in BB wird das erste Vorkommen verglichen, mit Nummer 1", () => {
  const diffs = compareMeasurements([el("zeile")], [el("zeile", { style: { fontSize: "16px" } }), el("zeile")]);
  assert.deepEqual(diffs.map((d) => [d.testid, d.index, d.eigenschaft, d.skizze, d.bb]), [["zeile", 1, "fontSize", "14px", "16px"]]);
});

// ledger-p2hd0: eine Skizze mit eigener PC- und Handy-Fassung (`hidden lg:block`, `lg:hidden`) trägt jede Kennung zweimal,
// an jeder Breite ist eine davon unsichtbar. BB hat nur die sichtbare: verglichen wird sie mit der sichtbaren.
test("trägt die Skizze eine Kennung sichtbar und unsichtbar, zählt nur die sichtbare", () => {
  const twice = [el("a", { visible: false }), el("a")];
  assert.deepEqual(compareMeasurements(twice, [el("a")]), []);
  assert.deepEqual(
    compareMeasurements(twice, [el("a", { style: { height: "48px" } })]).map((d) => [d.art, d.eigenschaft]),
    [["stil", "height"]],
    "die sichtbare wird verglichen"
  );
  assert.deepEqual(compareMeasurements(twice, [el("a", { visible: false })]).map((d) => d.art), ["sichtbar"], "in BB unsichtbar");
  // Auch BB kann beide Fassungen tragen, in jeder Reihenfolge.
  assert.deepEqual(compareMeasurements(twice, [el("a", { visible: false }), el("a")]), []);
  assert.deepEqual(compareMeasurements(twice, [el("a"), el("a", { visible: false })]), []);
});

test("eine an dieser Breite unsichtbare Kennung der Skizze darf in BB fehlen, eine sichtbare nicht", () => {
  assert.deepEqual(compareMeasurements([el("a"), el("chip", { visible: false })], [el("a")]), []);
  assert.deepEqual(compareMeasurements([el("a"), el("chip")], [el("a")]).map((d) => [d.testid, d.art]), [["chip", "nur-skizze"]]);
  assert.deepEqual(
    compareMeasurements([el("chip", { visible: false })], [el("chip")]).map((d) => d.art),
    ["sichtbar"],
    "in BB sichtbar bleibt ein Unterschied"
  );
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
  assert.equal(
    formatDifference({ ansicht: "liste", breite: 768, testid: "a", index: null, tag: { skizze: "h1", bb: null }, art: "nur-skizze" }),
    'liste @ 768 px, [data-testid="a"] (h1): nur in der Skizze'
  );
  assert.equal(
    formatDifference({ ansicht: "liste", breite: 1024, testid: "a", index: 3, tag: { skizze: "span", bb: "span" }, art: "klassen", nurSkizze: [], nurBb: ["y", "z"] }),
    'liste @ 1024 px, [data-testid="a"] #3 (span): Klassen nur in BB: y z'
  );
});

test("die Breiten sind die aus .claude/rules/skizze-abgleich.md", () => {
  const rule = fs.readFileSync(path.join(repoRoot, ".claude", "rules", "skizze-abgleich.md"), "utf8");
  // Jeder Satz mit einer Breitenliste, auch über einen Zeilenumbruch hinweg.
  const liste = /bei ((?:\d+,\s+)+\d+\s+und\s+\d+) px/g;
  const treffer = [...rule.matchAll(liste)];
  assert.ok(treffer.length > 0, "Satz mit den Breiten in der Regel");
  for (const t of treffer) assert.deepEqual(t[1].split(/,\s+|\s+und\s+/).map(Number), BREITEN, t[0]);
  const abschnitt = rule.slice(rule.indexOf("### Vergleich per Skript"), rule.indexOf("\n## ", rule.indexOf("### Vergleich per Skript")));
  assert.ok([...abschnitt.matchAll(liste)].length > 0, "Satz mit den Breiten im Abschnitt „Vergleich per Skript“");
});

// Regressionstest: Die Prüfung auf eine durchsichtige Fläche hielt deckende Farben wie rgb(255, 0, 0) für durchsichtig
// (die Regex sah „, 0)“ am Ende als Alpha 0), sodass „Fläche dahinter“ eine rote oder gelbe Fläche übersprang.
test("nur eine Farbe mit Alpha 0 oder transparent gilt als durchsichtige Fläche", () => {
  const faelle = [
    ["rgb(255, 0, 0)", false],
    ["rgb(250, 204, 0)", false],
    ["rgba(0, 0, 0, 0.5)", false],
    ["rgb(0 0 0 / 0.4)", false],
    ["transparent", true],
    ["rgba(0, 0, 0, 0)", true],
    ["rgb(0 0 0 / 0)", true],
  ];
  for (const [farbe, durchsichtig] of faelle) assert.equal(isTransparent(farbe, "none"), durchsichtig, farbe);
  // Mit Hintergrundbild ist die Fläche nie durchsichtig.
  assert.equal(isTransparent("rgba(0, 0, 0, 0)", "linear-gradient(red, blue)"), false);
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
    ohneOpen: { route: "/a", mock: async () => {} },
    seiteLeer: { seite: " " },
  });
  assert.deepEqual(errors, [
    "beides: genau eins von route (BB-Zustand) und seite (Testseite)",
    "keins: genau eins von route (BB-Zustand) und seite (Testseite)",
    "ohneMock: mock(page) fehlt",
    "route: route beginnt mit /",
    "ausnahme: Ausnahme für a braucht einen Grund (hoehe: \"…\")",
    "ausnahme: Ausnahme für b: nur hoehe lässt sich ausnehmen, nicht breite",
    "wurzel: wurzel ist ein CSS-Selektor",
    "ohneOpen: open(page, …) fehlt",
    "seiteLeer: seite ist ein Pfad relativ zu vergleich.mjs",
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

test("ist vergleich.mjs ungültig, endet das Skript mit Exit 2 und nennt den Fehler", () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "skizze-vergleich-"));
  try {
    fs.mkdirSync(path.join(dir, "t1"));
    fs.writeFileSync(path.join(dir, "t1", "liste.html"), "<html><body></body></html>");
    fs.writeFileSync(path.join(dir, "t1", "vergleich.mjs"), "export default { liste: {} };");
    const r = run(["t1", "--skizzen", dir]);
    assert.equal(r.status, 2, r.stdout + r.stderr);
    assert.ok(r.stderr.includes("liste: genau eins von route (BB-Zustand) und seite (Testseite)"), r.stderr);
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
});

test("ohne Task-Id endet das Skript mit Exit 2 und dem Aufruf", () => {
  const r = run([]);
  assert.equal(r.status, 2);
  assert.match(r.stderr, /Aufruf: npm run skizze:vergleich -- <task-id> \[<ansicht>\]/);
});
