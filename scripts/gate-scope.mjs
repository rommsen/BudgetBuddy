// scripts/gate-scope.mjs
//
// Was das Gate von den Wächtern in scripts/ läuft (infrastructure-mshaf).
//
// 1. Sweeps raus aus dem Gate: Layout-Sweep und Tasten-Sweep samt Gegenbeweisen und Werkzeug-Tests stehen in den
//    Dateien `scripts/*-invariants.test.mjs`. `npm run test:scripts` lässt sie aus, `npm run test:sweeps` läuft nur sie.
//    Die Trennung geht über den Dateinamen, weil node:test Hooks (`before`: Frontend und Chromium starten) auch dann
//    ausführt, wenn alle Tests einer Datei per Muster übersprungen werden.
// 2. Browser-Tests nur bei Client-Änderungen: `./verify.sh` bestimmt die geänderten Pfade (`changedPaths`) und wählt
//    über `selectScope` den Umfang. Bei `ohne-browser` laufen die Dateien ohne Playwright ganz, die Dateien mit
//    Playwright nur, wenn sie einen `[fable]`-Test haben, und darin nur die Tests ohne andere Browser-Kennung
//    (`--test-skip-pattern`, `BROWSER_SKIP_PATTERN`).
// 3. Obergrenze für die Zustandsliste des Layout-Sweeps (`MAX_LAYOUT_STATES`).

import { execFileSync } from "node:child_process";
import fs from "node:fs";
import path from "node:path";

/// Dateien des Sweep-Laufs: Layout-Sweep (`layout-invariants.test.mjs`), Tasten-Sweep (`key-invariants.test.mjs`) und der
/// Skizzen-Vergleich im Browser (`skizze-vergleich-invariants.test.mjs`, infrastructure-xwkss).
export const SWEEP_FILE_PATTERN = /-invariants\.test\.mjs$/;

export const isSweepFile = (file) => SWEEP_FILE_PATTERN.test(path.basename(file));

/// Alle Testdateien unter `dir`, als `scripts/<name>` (so übergibt `run-guards.mjs` sie an node --test).
export function allTestFiles(dir) {
  return fs
    .readdirSync(dir)
    .filter((f) => f.endsWith(".test.mjs"))
    .sort()
    .map((f) => path.join("scripts", f));
}

/// Die Dateien von `npm run test:scripts` (Gate) und `npm run test:sweeps`.
export const gateTestFiles = (dir) => allTestFiles(dir).filter((f) => !isSweepFile(f));
export const sweepTestFiles = (dir) => allTestFiles(dir).filter(isSweepFile);

/// Testnamen, die zum Sweep gehören: die Sweeps, die Gegenbeweise zu ihren Invarianten (Layout 1 bis 15, Tasten T1 bis
/// T9, Fokus P1 bis P3) und die Werkzeug-Tests (`settle`). Gesucht wird der Name als erstes Argument eines Testaufrufs am
/// Zeilenanfang, damit ein solcher Name als Text in einem Wächter (etwa hier in gate-scope.test.mjs) nicht zählt.
const SWEEP_TEST_NAME = /^\s*(?:test|it|t\.test)\(\s*["'`]\[(?:layout|tastatur|fokus)\] (?:Sweep|Tasten-Sweep|settle|Gegenbeweis (?:Invariante|[TP]\d))/m;

/// Hat der Quelltext einen Sweep-, Gegenbeweis- oder Werkzeug-Test des Sweeps?
export const hasSweepTest = (source) => SWEEP_TEST_NAME.test(source);

/// Startet die Datei einen Browser über Playwright? Gezählt wird nur ein echter Import: eine `import … from`-Zeile
/// (auch das Ende eines mehrzeiligen Imports, `} from "playwright"`) oder ein `import("playwright")`, vor dem auf der
/// Zeile kein Anführungszeichen steht. Ein Import als Text in Testdaten (etwa in gate-scope.test.mjs) zählt nicht.
const PLAYWRIGHT = `["'](?:playwright|playwright-core|@playwright\\/test)["']`;
const STATIC_BROWSER_IMPORT = new RegExp(`^\\s*(?:import\\b[^"'\`\\n]*|\\}\\s*)from\\s*${PLAYWRIGHT}`, "m");
const DYNAMIC_BROWSER_IMPORT = new RegExp(`^[^"'\`\\n]*\\bimport\\s*\\(\\s*${PLAYWRIGHT}`, "m");
export const usesBrowser = (source) => STATIC_BROWSER_IMPORT.test(source) || DYNAMIC_BROWSER_IMPORT.test(source);

/// Hat der Quelltext einen Test mit Kennung `[fable]`?
export const hasFableTest = (source) => /["'`]\[fable\] /.test(source);

/// Verstöße gegen die Trennung der beiden Läufe. Leer, wenn jeder Sweep-Test im Sweep-Lauf steht und jeder Test mit
/// Browser in genau einem Lauf.
export function splitViolations(dir, read = (f) => fs.readFileSync(path.join(dir, path.basename(f)), "utf8")) {
  const violations = [];
  const gate = gateTestFiles(dir);
  const sweeps = sweepTestFiles(dir);
  for (const file of gate) {
    if (hasSweepTest(read(file))) {
      violations.push(`${file}: Sweep-, Gegenbeweis- oder Werkzeug-Test im Gate-Lauf; die Datei gehört nach test:sweeps (Name auf -invariants.test.mjs)`);
    }
  }
  for (const file of sweeps) {
    if (gate.includes(file)) violations.push(`${file}: läuft in beiden Läufen`);
    if (!usesBrowser(read(file))) violations.push(`${file}: ohne Browser im Sweep-Lauf; die Datei gehört nach test:scripts`);
  }
  for (const name of fs.readdirSync(dir)) {
    if (!name.endsWith(".mjs") || name.endsWith(".test.mjs")) continue;
    const source = read(name);
    if (/from\s*["']node:test["']/.test(source) && (usesBrowser(source) || hasSweepTest(source))) {
      violations.push(`scripts/${name}: Tests mit Browser in keinem Lauf; Testdateien enden auf .test.mjs`);
    }
  }
  return violations;
}

/// Pfade, bei deren Änderung alle Tests aus test:scripts laufen.
const CLIENT_PREFIXES = ["src/Client/", "src/Shared/", "scripts/"];
const CLIENT_FILES = ["vite.config.js", "index.html", "package.json", "package-lock.json"];

export function touchesClient(file) {
  const p = file.replace(/\\/g, "/");
  return CLIENT_PREFIXES.some((prefix) => p.startsWith(prefix))
    || CLIENT_FILES.includes(path.posix.basename(p))
    || p.endsWith(".css");
}

/// Umfang von test:scripts für eine Liste geänderter Pfade. `paths` null heißt: der Diff ließ sich nicht bestimmen.
/// Ergebnis `{ scope: "alle" | "ohne-browser", reason }`.
export function selectScope({ paths, full = false }) {
  if (full) return { scope: "alle", reason: "BB_VERIFY_FULL=1 erzwingt alle Tests" };
  if (paths === null || paths === undefined) return { scope: "alle", reason: "Diff nicht bestimmbar" };
  if (paths.length === 0) return { scope: "alle", reason: "Diff leer" };
  const client = paths.filter(touchesClient);
  if (client.length > 0) {
    const shown = client.slice(0, 3).join(", ") + (client.length > 3 ? ` und ${client.length - 3} weitere` : "");
    return { scope: "alle", reason: `Diff berührt Client, Shared, scripts, Styles oder Paketdateien (${shown})` };
  }
  return { scope: "ohne-browser", reason: `Diff ohne Client-Pfade (${paths.length} ${paths.length === 1 ? "Datei" : "Dateien"})` };
}

/// Die Browser-Tests, die bei `ohne-browser` nicht laufen: jede Kennung außer `[fable]`.
export const BROWSER_SKIP_PATTERN = "^\\[(?:layout|fokus|tastatur|scroll|worker|flow:[^\\]]*)\\] ";

/// Die Dateien eines `ohne-browser`-Laufs: ohne Playwright ganz, mit Playwright nur bei einem `[fable]`-Test.
export function reducedFiles(files, read) {
  const run = [];
  const skipped = [];
  for (const file of files) {
    const source = read(file);
    if (!usesBrowser(source) || hasFableTest(source)) run.push(file);
    else skipped.push(file);
  }
  return { run, skipped };
}

/// Die geänderten Pfade: im Worktree gegen die Merge-Basis mit `main` (committet und uncommittet), auf `main` die
/// uncommitteten gegen `HEAD`, jeweils samt neuer Dateien. Null, wenn git scheitert.
///
/// Die Optionen sind Pflicht (Verifier infrastructure-mshaf, Iteration 1): ohne `--no-renames` nennt `git diff` bei einer
/// Umbenennung aus `src/Client/` heraus nur den neuen Pfad; ohne `core.quotePath=false` kommen Pfade mit Umlaut in
/// Anführungszeichen und oktal maskiert (`"src/Client/\303\204.fs"`); `-z` trennt an NUL, damit Leerzeichen und
/// Zeilenumbrüche im Namen ganz bleiben.
export const DIFF_ARGS = (base) => ["-c", "core.quotePath=false", "diff", "--name-only", "--no-renames", "-z", base];
export const UNTRACKED_ARGS = ["-c", "core.quotePath=false", "ls-files", "-z", "--others", "--exclude-standard"];

export function changedPaths(cwd, git = (args) => execFileSync("git", args, { cwd, encoding: "utf8", stdio: ["ignore", "pipe", "ignore"] })) {
  try {
    const branch = git(["rev-parse", "--abbrev-ref", "HEAD"]).trim();
    const base = branch === "main" ? "HEAD" : git(["merge-base", "HEAD", "main"]).trim();
    if (!base) return null;
    const entries = (out) => out.split("\0").filter(Boolean);
    const diff = entries(git(DIFF_ARGS(base)));
    const added = entries(git(UNTRACKED_ARGS));
    return [...new Set([...diff, ...added])].sort();
  } catch {
    return null;
  }
}

/// Obergrenze der Zustände in `scripts/layout-states.mjs`: 61, seit infrastructure-s4w7k die Liste von 165 auf 61
/// zusammengestrichen hat (je Seite der Grundzustand, je Art von Ebene ein offener, dazu Zustände mit Bugbezug).
/// Wer einen Zustand hinzufügt, nennt in der Task, welcher dafür wegfällt (Doktrin Punkt 5 und 8). 62 seit
/// budgeting-jjy6p: die neue Seite Reports (Zustand `reports`) zeigte kein bestehender Zustand, keiner fiel dafür weg.
/// 63 seit budgeting-rp097: Panel (PC) und Sheet (Handy) der Reports sind neue Ebenen einer Seite (Zustand
/// `reports-buchungen`); `reports` misst schon das Popover am PC und die Tabelle am Handy, keiner fiel dafür weg.
/// 66 seit factsheets-rxszj: die neue Seite Steckbriefe (Zustände `steckbriefe`, `steckbriefe-gewaehlt`,
/// `steckbriefe-bearbeiten`: Übersicht mit Panel und Korb, Panel und Sheet gewählt, Formular mit Fehlern am Feld) zeigte
/// kein bestehender Zustand, keiner fiel dafür weg.
export const MAX_LAYOUT_STATES = 66;

/// Meldung, wenn die Liste mehr Zustände hat als erlaubt, sonst null.
export function stateLimitViolation(states, max = MAX_LAYOUT_STATES) {
  if (states.length <= max) return null;
  return `scripts/layout-states.mjs hat ${states.length} Zustände, erlaubt sind ${max} (MAX_LAYOUT_STATES in scripts/gate-scope.mjs). Einen bestehenden Zustand erweitern oder einen streichen.`;
}

// Aufruf aus verify.sh: erste Zeile der Umfang, zweite der Grund.
if (process.argv[1] && path.resolve(process.argv[1]) === path.resolve(import.meta.filename)) {
  const { scope, reason } = selectScope({ paths: changedPaths(process.cwd()), full: process.env.BB_VERIFY_FULL === "1" });
  console.log(scope);
  console.log(reason);
}
