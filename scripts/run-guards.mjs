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
import { BROWSER_SKIP_PATTERN, gateTestFiles, reducedFiles, sweepTestFiles } from "./gate-scope.mjs";

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, "..");

/// Test-Parallelität des Gesamtlaufs: zwei Dateien gleichzeitig (infrastructure-mshaf). Mit vier Strängen fielen
/// Browser-Tests unter fremder Last (Docker-VM, Browser) mit Timeouts aus; mehr Parallelität ist keine Antwort auf Last.
/// Parallel ist sicher, weil der statische Server keine Fable-Kompilierung startet.
/// BB_GUARD_CONCURRENCY=<n> überschreibt den Wert (1 = seriell). CLAUDE.md nennt den Wert (Wächter in run-guards.test.mjs).
export const DEFAULT_CONCURRENCY = 2;
export const concurrencyFrom = (env) => Number(env.BB_GUARD_CONCURRENCY) || DEFAULT_CONCURRENCY;
export const TEST_CONCURRENCY = concurrencyFrom(process.env);

/// Höchstdauer je Test in Millisekunden. Ohne sie hing ein Lauf drei Stunden ohne Ausgabe
/// (infrastructure-t5m2b): ein hängender Test wird damit rot, statt das Gate anzuhalten.
export const TEST_TIMEOUT_MS = 120000;

/// Die Argumente für `node --test`. Mit `countFile` schreibt ein zweiter Reporter je Test eine
/// Zeile dorthin (Zählung der Browser-Tests), die Ausgabe auf stdout bleibt `spec`.
/// Mit `skipPattern` überspringt node --test die Tests mit passendem Namen (Umfang `ohne-browser`, gate-scope.mjs).
export function nodeTestArgs(files, countFile, { skipPattern } = {}) {
  const reporters = countFile
    ? ["--test-reporter=spec", "--test-reporter-destination=stdout",
       `--test-reporter=${path.join(here, "test-count-reporter.mjs")}`, `--test-reporter-destination=${countFile}`]
    : [];
  const skip = skipPattern ? [`--test-skip-pattern=${skipPattern}`] : [];
  return ["--test", `--test-concurrency=${TEST_CONCURRENCY}`, `--test-timeout=${TEST_TIMEOUT_MS}`, ...skip, ...reporters, ...files];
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
/// Exit-Code, Zusammenfassung und Verstöße zurück.
export async function runCounted(files, env, { flows, stdio = "inherit", skipPattern } = {}) {
  const work = fs.mkdtempSync(path.join(os.tmpdir(), "bb-browser-usage-"));
  const usageDir = path.join(work, "marks");
  const countFile = path.join(work, "tests.jsonl");
  fs.mkdirSync(usageDir);
  try {
    const code = await runNodeTest(files, countingEnv(env, usageDir), { countFile, stdio, skipPattern });
    const lines = fs.existsSync(countFile) ? fs.readFileSync(countFile, "utf8").split("\n") : [];
    const leaves = browserLeaves(leafTests(lines), markedFiles(usageDir));
    const summary = tagSummary(leaves);
    const violations = tagViolations(leaves, flows);
    return { code, summary, violations, gateCode: gateExitCode(code, violations) };
  } finally {
    fs.rmSync(work, { recursive: true, force: true });
  }
}

/// Exit-Code des Gates: rot, wenn ein Test rot ist oder ein Browser-Test gegen die Kennungsregel
/// verstößt (Doktrin Punkt 5). Die Zahl der Browser-Tests macht das Gate nicht rot.
export function gateExitCode(code, violations) {
  return code || (violations.length > 0 ? 1 : 0);
}

/// Der Lauf im Gate: meldet die Zahl je Kennung und jeden Verstoß.
async function runGate(files, env, { skipPattern } = {}) {
  const { summary, violations, gateCode } = await runCounted(files, env, { skipPattern });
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

/// Der Plan eines Laufs: Dateien, Skip-Muster und die Zeilen, die nennen, was ausgelassen wird. `scope` kommt aus
/// BB_GUARD_SCOPE (verify.sh); `ohne-browser` gilt nur für den Gate-Lauf ohne Dateiargumente.
export function planRun({ args = [], sweeps = false, scope, dir = here, read = (f) => fs.readFileSync(path.join(dir, path.basename(f)), "utf8") }) {
  const files = resolveTestFiles(args, dir, { sweeps });
  const notes = [];
  if (!sweeps && args.length === 0) {
    notes.push(`Nicht in diesem Lauf: ${sweepTestFiles(dir).join(", ")} (Sweeps, Gegenbeweise und Werkzeug-Tests, npm run test:sweeps)`);
  }
  if (scope !== "ohne-browser" || sweeps || args.length > 0) return { files, skipPattern: undefined, notes };
  const { run, skipped } = reducedFiles(files, read);
  notes.push(`Umfang ohne-browser: ${skipped.length} Dateien mit Browser ohne [fable]-Test übersprungen: ${skipped.map((f) => path.basename(f)).join(", ")}`);
  notes.push("Umfang ohne-browser: in den übrigen Dateien übersprungen sind Tests mit [layout], [fokus], [tastatur], [scroll] und [flow:…]; es laufen die Tests ohne Browser und die mit [fable]");
  return { files: run, skipPattern: BROWSER_SKIP_PATTERN, notes };
}

export function buildClient(outDir) {
  execFileSync("npx", ["vite", "build", "--outDir", outDir, "--emptyOutDir"], {
    cwd: repoRoot,
    stdio: "inherit",
    timeout: 300000,
  });
}

function runNodeTest(files, env, { countFile, stdio = "inherit", skipPattern } = {}) {
  return new Promise((resolve) => {
    const child = spawn(
      process.execPath,
      nodeTestArgs(files, countFile, { skipPattern }),
      { cwd: repoRoot, env, stdio }
    );
    const forward = (sig) => () => child.kill(sig);
    const onInt = forward("SIGINT");
    const onTerm = forward("SIGTERM");
    process.on("SIGINT", onInt);
    process.on("SIGTERM", onTerm);
    child.on("error", () => resolve(1));
    child.on("exit", (code, signal) => {
      process.off("SIGINT", onInt);
      process.off("SIGTERM", onTerm);
      resolve(code ?? (signal ? 1 : 0));
    });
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
  const { files, skipPattern, notes } = planRun({ args, sweeps, scope: process.env.BB_GUARD_SCOPE });
  for (const note of notes) console.log(note);
  let code = 1;
  try {
    code = await runWithDist({ files, run: (f, env) => runGate(f, env, { skipPattern }) });
  } catch (err) {
    console.error(err.message);
  }
  process.exit(code);
}
