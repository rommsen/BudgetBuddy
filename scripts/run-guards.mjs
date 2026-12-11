// Gesamtlauf der Wächter (npm run test:scripts), infrastructure-eq27s.
//
// Baut den Client einmal (vite build in ein temporäres Verzeichnis), setzt
// BB_GUARD_DIST darauf und startet `node --test`. screenshot-route.mjs
// (startFrontend) liefert dann statisch aus, statt je Wächter einen Vite mit
// Fable-Kompilierung zu starten. Argumente nach `--` (Dateien) gehen an
// `node --test` durch; ohne Argumente laufen alle scripts/*.test.mjs außer den
// Sweep-Dateien scripts/*-invariants.test.mjs, mit `--sweeps` (npm run test:sweeps)
// nur diese (infrastructure-mshaf). BB_GUARD_SCOPE=ohne-browser (verify.sh bei einem
// Diff ohne Client-Pfade) lässt die Browser-Tests außer [fable] aus (gate-scope.mjs).
// Die Dateien laufen in zwei Teilen nacheinander (infrastructure-b2d9t): erst die ohne Browser mit
// PLAIN_CONCURRENCY Strängen, dann die mit Browser mit TEST_CONCURRENCY (zwei) Strängen; am Ende steht eine
// gemeinsame Zusammenfassung im Format des spec-Reporters, die verify.sh liest.
// Das Build-Verzeichnis wird auch bei rotem Lauf, Fehler und Abbruch entfernt.
// Ist BB_GUARD_DIST beim Start schon gesetzt (verify.sh, Bundle aus Schritt 3),
// baut das Skript nicht selbst und lässt das Verzeichnis liegen (infrastructure-shsvf).
import { spawn, execFileSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import {
  USAGE_DIR_ENV,
  OWNER_ENV,
  markedFiles,
  leafTests,
  browserLeaves,
  tagViolations,
  tagSummary,
  summaryLine,
} from "./browser-usage.mjs";
import { BROWSER_SKIP_PATTERN, gateTestFiles, reducedFiles, sweepTestFiles, usesBrowser } from "./gate-scope.mjs";

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, "..");

/// Test-Parallelität der Dateien mit Browser: zwei Dateien gleichzeitig (infrastructure-mshaf). Mit vier Strängen fielen
/// Browser-Tests unter fremder Last (Docker-VM, Browser) mit Timeouts aus; mehr Parallelität ist keine Antwort auf Last.
/// Parallel ist sicher, weil der statische Server keine Fable-Kompilierung startet.
/// BB_GUARD_CONCURRENCY=<n> überschreibt den Wert (1 = seriell). CLAUDE.md nennt den Wert (Wächter in run-guards.test.mjs).
export const DEFAULT_CONCURRENCY = 2;
/// Zahl der Stränge aus einer Umgebungsvariablen: nur ganze Zahlen ab 1, sonst der Standard. `-1` brachte
/// `node --test` zum Absturz, `2.5` nahm es an (Review-Lauf über infrastructure-b2d9t).
const strandsFrom = (value, fallback) => {
  const n = Number(value);
  return Number.isInteger(n) && n >= 1 ? n : fallback;
};
export const concurrencyFrom = (env) => strandsFrom(env.BB_GUARD_CONCURRENCY, DEFAULT_CONCURRENCY);
export const TEST_CONCURRENCY = concurrencyFrom(process.env);

/// Test-Parallelität der Dateien ohne Browser (infrastructure-b2d9t). Ihre Laufzeit ist fast nur der Start eines
/// Node-Prozesses je Datei; sie laufen deshalb in einem eigenen Teil vor den Dateien mit Browser, mit mehr Strängen.
/// Die Teile laufen nacheinander: ein Browser-Test teilt sich die Maschine nie mit diesem Teil.
/// BB_GUARD_PLAIN_CONCURRENCY=<n> überschreibt den Wert. CLAUDE.md nennt ihn (Wächter in run-guards.test.mjs).
export const DEFAULT_PLAIN_CONCURRENCY = 6;
export const plainConcurrencyFrom = (env) => strandsFrom(env.BB_GUARD_PLAIN_CONCURRENCY, DEFAULT_PLAIN_CONCURRENCY);
export const PLAIN_CONCURRENCY = plainConcurrencyFrom(process.env);

/// Die Teile eines Laufs: erst die Dateien ohne Browser mit `plain` Strängen, dann die mit Browser mit `browser`
/// Strängen. Mit Browser heißt mit Playwright-Import (`usesBrowser`, gate-scope.mjs, dieselbe Auswahl wie beim Umfang
/// `ohne-browser`). Leere Teile fallen weg; die Reihenfolge der Dateien bleibt in jedem Teil.
export function runParts(files, read, { plain = PLAIN_CONCURRENCY, browser = TEST_CONCURRENCY } = {}) {
  const withoutBrowser = [];
  const withBrowser = [];
  for (const file of files) (usesBrowser(read(file)) ? withBrowser : withoutBrowser).push(file);
  return [
    { name: "ohne Browser", files: withoutBrowser, concurrency: plain },
    { name: "mit Browser", files: withBrowser, concurrency: browser },
  ].filter((part) => part.files.length > 0);
}

/// Höchstdauer je Test in Millisekunden. Ohne sie hing ein Lauf drei Stunden ohne Ausgabe
/// (infrastructure-t5m2b): ein hängender Test wird damit rot, statt das Gate anzuhalten.
export const TEST_TIMEOUT_MS = 120000;

/// Die Argumente für `node --test`. Mit `countFile` schreibt ein zweiter Reporter je Test eine
/// Zeile dorthin (Zählung der Browser-Tests), die Ausgabe auf stdout bleibt `spec`.
/// Mit `skipPattern` überspringt node --test die Tests mit passendem Namen (Umfang `ohne-browser`, gate-scope.mjs).
/// `concurrency` ist die Zahl der Stränge dieses Teils (ohne Angabe `TEST_CONCURRENCY`).
export function nodeTestArgs(files, countFile, { skipPattern, concurrency = TEST_CONCURRENCY } = {}) {
  const reporters = countFile
    ? ["--test-reporter=spec", "--test-reporter-destination=stdout",
       `--test-reporter=${path.join(here, "test-count-reporter.mjs")}`, `--test-reporter-destination=${countFile}`]
    : [];
  const skip = skipPattern ? [`--test-skip-pattern=${skipPattern}`] : [];
  return ["--test", `--test-concurrency=${concurrency}`, `--test-timeout=${TEST_TIMEOUT_MS}`, ...skip, ...reporters, ...files];
}

/// Umgebung für einen gezählten Lauf: der Hook landet in jedem Node-Prozess darunter.
export function countingEnv(env, usageDir) {
  const hook = `--import=${path.join(here, "browser-usage-hook.mjs")}`;
  const nodeOptions = [env.NODE_OPTIONS, hook].filter(Boolean).join(" ");
  const counted = { ...env, NODE_OPTIONS: nodeOptions, [USAGE_DIR_ENV]: usageDir };
  // Ein Lauf innerhalb eines Tests (Gegenbeweis) beginnt eine eigene Zuordnung.
  delete counted[OWNER_ENV];
  delete counted.NODE_TEST_CONTEXT;
  return counted;
}

/// Lässt `node --test` laufen, prüft die Kennungen der Browser-Tests und zählt sie je Kennung. Gibt
/// Exit-Code, Zusammenfassung und Verstöße zurück. Mit `parts` (`runParts`) läuft je Teil ein eigenes
/// `node --test` mit eigener Zahl von Strängen, nacheinander; gezählt wird über alle Teile.
/// Kommt während eines Teils SIGINT oder SIGTERM, startet kein weiterer Teil und der Lauf endet mit 130 bzw. 143
/// (Review-Lauf über infrastructure-b2d9t: vorher startete Ctrl+C im ersten Teil noch den Browser-Teil).
export async function runCounted(files, env, { flows, stdio = "inherit", skipPattern, parts } = {}) {
  const work = fs.mkdtempSync(path.join(os.tmpdir(), "bb-browser-usage-"));
  const usageDir = path.join(work, "marks");
  fs.mkdirSync(usageDir);
  const plan = parts ?? [{ name: "alle", files, concurrency: TEST_CONCURRENCY }];
  const split = plan.length > 1 && stdio === "inherit";
  try {
    let code = 0;
    const lines = [];
    const outputs = [];
    for (const [index, part] of plan.entries()) {
      const countFile = path.join(work, `tests-${index}.jsonl`);
      const started = Date.now();
      const result = await runNodeTest(part.files, countingEnv(env, usageDir), {
        countFile, stdio, skipPattern, concurrency: part.concurrency, holdTail: split,
      });
      code = code || result.code;
      outputs.push({ part, tail: result.tail, errTail: result.errTail, seconds: (Date.now() - started) / 1000 });
      if (fs.existsSync(countFile)) lines.push(...fs.readFileSync(countFile, "utf8").split("\n"));
      if (result.signal) {
        code = SIGNAL_EXIT[result.signal];
        break;
      }
    }
    if (split) process.stdout.write(combinedTail(outputs));
    const leaves = browserLeaves(leafTests(lines), markedFiles(usageDir));
    const summary = tagSummary(leaves);
    const violations = tagViolations(leaves, flows);
    return { code, summary, violations, gateCode: gateExitCode(code, violations) };
  } finally {
    fs.rmSync(work, { recursive: true, force: true });
  }
}

/// Exit-Code nach einem Signal, wie bei einer Shell (128 + Signalnummer).
const SIGNAL_EXIT = { SIGINT: 130, SIGTERM: 143 };

/// Die Zeilen ab der Zusammenfassung des spec-Reporters (`ℹ tests N`): Zahlen und der Abschnitt `✖ failing tests:`.
/// `{ counts, failing }`, `failing` sind die Zeilen nach der Überschrift.
export function parseTail(text) {
  const counts = {};
  const failing = [];
  let inFailing = false;
  for (const line of text.split("\n")) {
    if (/^✖ failing tests:$/.test(line)) { inFailing = true; continue; }
    if (inFailing) { failing.push(line); continue; }
    const match = /^ℹ (\w+) ([0-9.]+)$/.exec(line);
    if (match) counts[match[1]] = Number(match[2]);
  }
  return { counts, failing };
}

/// Die eine Zusammenfassung über alle Teile im Format des spec-Reporters: Zahlen summiert, die roten Tests aller
/// Teile unter einer Überschrift. verify.sh liest die letzte `ℹ tests`-Zeile und den Abschnitt `✖ failing tests:`.
/// Ein Teil ohne Zusammenfassung (node --test abgestürzt oder abgebrochen) zählt als ein abgebrochener Test, die
/// Zeile „Teile von test:scripts“ nennt ihn, und die letzten Zeilen seiner Fehlerausgabe (`errTail`) stehen davor.
/// So meldet verify.sh „0 rot, 1 abgebrochen“ samt Ende des Logs, statt still nur die Zahlen des anderen Teils zu
/// zeigen (Review-Lauf über infrastructure-b2d9t).
export function combinedTail(outputs) {
  const parsed = outputs.map((o) => {
    const read = parseTail(o.tail ?? "");
    const aborted = read.counts.tests === undefined;
    return { ...o, ...read, aborted, counts: aborted ? { ...read.counts, cancelled: 1 } : read.counts };
  });
  const parts = parsed.map((o) => `${o.part.name}: ${o.part.files.length} Dateien mit ${o.part.concurrency} Strängen, ${o.seconds.toFixed(1)} s${o.aborted ? ", ohne Zusammenfassung (abgebrochen)" : ""}`);
  const sum = (key) => parsed.reduce((total, o) => total + (o.counts[key] ?? 0), 0);
  const keys = ["tests", "suites", "pass", "fail", "cancelled", "skipped", "todo"];
  const out = [];
  for (const o of parsed.filter((p) => p.aborted)) {
    const lines = (o.errTail ?? []).filter((l) => l.trim() !== "");
    out.push(`Teil ${o.part.name} ohne Zusammenfassung, letzte Zeilen der Fehlerausgabe:`);
    out.push(...(lines.length > 0 ? lines.map((l) => `  ${l}`) : ["  (keine)"]));
  }
  out.push(`Teile von test:scripts: ${parts.join("; ")}`);
  for (const key of keys) out.push(`ℹ ${key} ${sum(key)}`);
  out.push(`ℹ duration_ms ${sum("duration_ms").toFixed(3)}`);
  const failing = parsed.flatMap((o) => o.failing);
  if (failing.some((line) => line.trim() !== "")) out.push("", "✖ failing tests:", ...failing);
  return out.join("\n") + "\n";
}

/// Beginn der Zusammenfassung des spec-Reporters.
const SUMMARY_START = /^ℹ tests \d+$/m;

/// Teilt den gehaltenen Rest eines Teils an der letzten Zeile `ℹ tests N`: `before` sind Zeilen davor (etwa die
/// Ausgabe eines Tests, der selbst eine solche Zeile druckt), `summary` die Zusammenfassung des Teils.
export function splitTail(text) {
  const all = [...text.matchAll(/^ℹ tests \d+$/gm)];
  if (all.length === 0) return { before: text, summary: "" };
  const start = all.at(-1).index;
  return { before: text.slice(0, start), summary: text.slice(start) };
}

/// Exit-Code des Gates: rot, wenn ein Test rot ist oder ein Browser-Test gegen die Kennungsregel
/// verstößt (Doktrin Punkt 5). Die Zahl der Browser-Tests macht das Gate nicht rot.
export function gateExitCode(code, violations) {
  return code || (violations.length > 0 ? 1 : 0);
}

/// Der Lauf im Gate: meldet die Zahl je Kennung und jeden Verstoß.
async function runGate(files, env, { skipPattern, parts } = {}) {
  const { summary, violations, gateCode } = await runCounted(files, env, { skipPattern, parts });
  console.log(summaryLine(summary));
  for (const violation of violations) console.error(`Browser-Wächter rot: ${violation}`);
  return gateCode;
}

/// Die Dateien eines Laufs: Argumente gehen durch, sonst die des Gates (alle scripts/*.test.mjs ohne die Sweep-Dateien)
/// oder mit `sweeps` nur die Sweep-Dateien (gate-scope.mjs).
export function resolveTestFiles(args, dir = here, { sweeps = false } = {}) {
  if (args.length > 0) return args;
  return sweeps ? sweepTestFiles(dir) : gateTestFiles(dir);
}

/// Der Plan eines Laufs: Dateien, Skip-Muster, Teile (`runParts`) und die Zeilen, die nennen, was ausgelassen wird.
/// `scope` kommt aus BB_GUARD_SCOPE (verify.sh); `ohne-browser` gilt nur für den Gate-Lauf ohne Dateiargumente. Eine
/// Datei, die sich nicht lesen lässt, zählt zum Teil ohne Browser (node --test meldet sie dann selbst).
export function planRun({ args = [], sweeps = false, scope, dir = here, read = (f) => fs.readFileSync(path.join(dir, path.basename(f)), "utf8") }) {
  const files = resolveTestFiles(args, dir, { sweeps });
  const notes = [];
  const safeRead = (f) => {
    try {
      return read(f);
    } catch {
      return "";
    }
  };
  const plan = (run, skipPattern) => {
    const parts = runParts(run, safeRead);
    notes.push(`Teile: ${parts.map((p) => `${p.name} ${p.files.length} Dateien mit ${p.concurrency} Strängen`).join(", danach ")}`);
    return { files: run, skipPattern, notes, parts };
  };
  if (!sweeps && args.length === 0) {
    notes.push(`Nicht in diesem Lauf: ${sweepTestFiles(dir).join(", ")} (Sweeps, Gegenbeweise und Werkzeug-Tests, npm run test:sweeps)`);
  }
  if (scope !== "ohne-browser" || sweeps || args.length > 0) return plan(files, undefined);
  const { run, skipped } = reducedFiles(files, read);
  notes.push(`Umfang ohne-browser: ${skipped.length} Dateien mit Browser ohne [fable]-Test übersprungen: ${skipped.map((f) => path.basename(f)).join(", ")}`);
  notes.push("Umfang ohne-browser: in den übrigen Dateien übersprungen sind Tests mit [layout], [fokus], [tastatur], [scroll], [worker] und [flow:…]; es laufen die Tests ohne Browser und die mit [fable]");
  return plan(run, BROWSER_SKIP_PATTERN);
}

export function buildClient(outDir) {
  execFileSync("npx", ["vite", "build", "--outDir", outDir, "--emptyOutDir"], {
    cwd: repoRoot,
    stdio: "inherit",
    timeout: 300000,
  });
}

/// Wie viel Fehlerausgabe eines Teils für die Zusammenfassung bleibt.
const ERR_TAIL_LINES = 10;
const ERR_TAIL_CHARS = 8000;

/// Startet `node --test` und gibt `{ code, tail }` zurück. Mit `holdTail` geht die Ausgabe bis zur ersten Zeile
/// `ℹ tests N` gleich auf stdout; ab dort wird sie gehalten, weil auch ein Test diese Zeile ausgeben kann. Am Ende
/// beginnt die Zusammenfassung an der letzten solchen Zeile (`splitTail`): was davor steht, geht noch auf stdout, der
/// Rest (Zahlen und rote Tests) kommt als `tail` zurück. Mehrere Teile bekommen so eine gemeinsame Zusammenfassung.
/// Mit `holdTail` geht auch stderr gleich weiter, die letzten Zeilen kommen als `errTail` zurück (für einen Teil ohne
/// Zusammenfassung, `combinedTail`). Kam SIGINT oder SIGTERM, nennt `signal` es; der Aufrufer startet dann nichts mehr.
function runNodeTest(files, env, { countFile, stdio = "inherit", skipPattern, concurrency, holdTail = false } = {}) {
  return new Promise((resolve) => {
    const child = spawn(
      process.execPath,
      nodeTestArgs(files, countFile, { skipPattern, concurrency }),
      { cwd: repoRoot, env, stdio: holdTail ? ["inherit", "pipe", "pipe"] : stdio }
    );
    let pending = "";
    let tail = null;
    let errText = "";
    let signal = null;
    if (holdTail) {
      child.stderr.setEncoding("utf8");
      child.stderr.on("data", (chunk) => {
        process.stderr.write(chunk);
        errText = (errText + chunk).slice(-ERR_TAIL_CHARS);
      });
      child.stdout.setEncoding("utf8");
      child.stdout.on("data", (chunk) => {
        if (tail !== null) { tail += chunk; return; }
        pending += chunk;
        const start = pending.search(SUMMARY_START);
        if (start >= 0) {
          process.stdout.write(pending.slice(0, start));
          tail = pending.slice(start);
          pending = "";
          return;
        }
        const cut = pending.lastIndexOf("\n") + 1;
        process.stdout.write(pending.slice(0, cut));
        pending = pending.slice(cut);
      });
    }
    const forward = (sig) => () => {
      signal = signal ?? sig;
      child.kill(sig);
    };
    const onInt = forward("SIGINT");
    const onTerm = forward("SIGTERM");
    process.on("SIGINT", onInt);
    process.on("SIGTERM", onTerm);
    let finished = false;
    const done = (code) => {
      if (finished) return;
      finished = true;
      process.off("SIGINT", onInt);
      process.off("SIGTERM", onTerm);
      if (holdTail && tail === null && pending) process.stdout.write(pending);
      const { before, summary } = splitTail(tail ?? "");
      if (before) process.stdout.write(before);
      resolve({ code, tail: summary, errTail: errText.split("\n").slice(-ERR_TAIL_LINES), signal });
    };
    child.on("error", () => done(1));
    child.on("close", (code, signal) => done(code ?? (signal ? 1 : 0)));
  });
}

/// Prüft ein vom Aufrufer gebautes Bundle (BB_GUARD_DIST beim Start, infrastructure-shsvf).
/// Ohne index.html ist es kein Bundle; das ist ein Fehler, kein stiller Rückfall auf einen Build.
export function assertPrebuiltDist(dist) {
  if (!fs.existsSync(path.join(dist, "index.html"))) {
    throw new Error(`BB_GUARD_DIST=${dist} enthält kein index.html, kein fertiges Bundle. Variable entfernen oder vorher npm run build ausführen.`);
  }
}

/// Baut, lässt `run` mit BB_GUARD_DIST laufen, räumt immer auf, gibt den
/// Exit-Code von `run` zurück. Die Funktionen sind austauschbar (Test).
/// Ist BB_GUARD_DIST in `baseEnv` schon gesetzt (verify.sh reicht dist/public aus
/// Schritt 3 durch), wird nicht gebaut und nicht gelöscht: das Verzeichnis gehört
/// dem Aufrufer.
export async function runWithDist({
  build = buildClient,
  run = runGate,
  files,
  baseEnv = process.env,
  makeDir = () => fs.mkdtempSync(path.join(os.tmpdir(), "bb-guard-dist-")),
}) {
  const prebuilt = baseEnv.BB_GUARD_DIST;
  if (prebuilt) {
    assertPrebuiltDist(prebuilt);
    console.log(`Bundle aus BB_GUARD_DIST: ${prebuilt} (kein eigener Build)`);
    return await run(files, { ...baseEnv });
  }
  const dist = makeDir();
  try {
    build(dist);
    return await run(files, { ...baseEnv, BB_GUARD_DIST: dist });
  } finally {
    fs.rmSync(dist, { recursive: true, force: true });
  }
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const argv = process.argv.slice(2).filter((a) => a !== "--");
  const sweeps = argv.includes("--sweeps");
  const args = argv.filter((a) => a !== "--sweeps");
  const { files, skipPattern, notes, parts } = planRun({ args, sweeps, scope: process.env.BB_GUARD_SCOPE });
  for (const note of notes) console.log(note);
  let code = 1;
  try {
    code = await runWithDist({ files, run: (f, env) => runGate(f, env, { skipPattern, parts }) });
  } catch (err) {
    console.error(err.message);
  }
  process.exit(code);
}
