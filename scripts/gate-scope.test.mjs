// scripts/gate-scope.test.mjs
//
// Wächter für den Umfang des Gates (infrastructure-mshaf): Trennung von test:scripts und test:sweeps, Pfadauswahl
// für Browser-Tests in verify.sh, Obergrenze der Zustandsliste. Ohne Browser.

import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { execFileSync } from "node:child_process";
import {
  BROWSER_SKIP_PATTERN,
  changedPaths,
  gateTestFiles,
  MAX_LAYOUT_STATES,
  reducedFiles,
  selectScope,
  splitViolations,
  usesBrowser,
  stateLimitViolation,
  sweepTestFiles,
} from "./gate-scope.mjs";
import { planRun, resolveTestFiles } from "./run-guards.mjs";
import { STATES } from "./layout-states.mjs";

const here = import.meta.dirname;

// ── Trennung der beiden Läufe ────────────────────────────────────────────

test("test:scripts wählt keinen Sweep-, Gegenbeweis- oder Werkzeug-Test, jede Testdatei steht in genau einem Lauf", () => {
  assert.deepEqual(splitViolations(here), []);
  const gate = resolveTestFiles([], here);
  const sweeps = resolveTestFiles([], here, { sweeps: true });
  assert.deepEqual(sweeps, ["scripts/key-invariants.test.mjs", "scripts/layout-invariants.test.mjs", "scripts/skizze-vergleich-invariants.test.mjs"]);
  assert.equal(gate.filter((f) => sweeps.includes(f)).length, 0, "keine Datei in beiden Läufen");
  const all = fs.readdirSync(here).filter((f) => f.endsWith(".test.mjs")).map((f) => path.join("scripts", f)).sort();
  assert.deepEqual([...gate, ...sweeps].sort(), all, "jede Testdatei in einem Lauf");
});

const withDir = (files, fn) => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "bb-gate-scope-"));
  try {
    for (const [name, source] of Object.entries(files)) fs.writeFileSync(path.join(dir, name), source);
    return fn(dir);
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
};

const BROWSER = 'import { test } from "node:test";\nimport { chromium } from "playwright";\n';

test("Gegenbeweis: eine Sweep-Datei, die das Muster verfehlt, macht die Trennung rot", () => {
  const files = {
    "layout-invariants.test.mjs": `${BROWSER}test("[layout] Sweep: alle Zustände", () => {});\n`,
    "layout-sweep.test.mjs": `${BROWSER}test("[layout] Gegenbeweis Invariante 1: zu breit", () => {});\n`,
    "tasten.test.mjs": `${BROWSER}test("[tastatur] Gegenbeweis T2: Doppelschritt", () => {});\n`,
    "werkzeug.test.mjs": `${BROWSER}test(\`[layout] settle wartet\`, () => {});\n`,
    "fokus.test.mjs": `${BROWSER}test('[fokus] Gegenbeweis P1: kein Fokus', () => {});\n`,
    "flow.test.mjs": `${BROWSER}test("[flow:x] Gegenbeweis: kein Sweep-Test", () => {});\n`,
  };
  withDir(files, (dir) => {
    const violations = splitViolations(dir);
    assert.equal(violations.length, 4, violations.join("\n"));
    for (const name of ["layout-sweep", "tasten", "werkzeug", "fokus"]) {
      assert.ok(violations.some((v) => v.startsWith(`scripts/${name}.test.mjs: Sweep-`)), name);
    }
    assert.ok(!gateTestFiles(dir).includes("scripts/layout-invariants.test.mjs"));
    assert.deepEqual(sweepTestFiles(dir), ["scripts/layout-invariants.test.mjs"]);
  });
});

test("Gegenbeweis: eine Sweep-Datei ohne Browser und eine Testdatei ohne .test.mjs werden gemeldet", () => {
  const files = {
    "rein-invariants.test.mjs": 'import { test } from "node:test";\ntest("rechnet", () => {});\n',
    "layout-invariants.sweep.mjs": `${BROWSER}test("[layout] Sweep: alle Zustände", () => {});\n`,
    "hilfe.mjs": 'import { chromium } from "playwright";\nexport const x = 1;\n',
  };
  withDir(files, (dir) => {
    const violations = splitViolations(dir);
    assert.equal(violations.length, 2, violations.join("\n"));
    assert.match(violations.join("\n"), /rein-invariants\.test\.mjs: ohne Browser im Sweep-Lauf/);
    assert.match(violations.join("\n"), /layout-invariants\.sweep\.mjs: Tests mit Browser in keinem Lauf/);
  });
});

// ── Pfadauswahl ──────────────────────────────────────────────────────────

test("Pfadauswahl: nur Server und Tests laufen ohne Browser", () => {
  const sel = selectScope({ paths: ["src/Server/Api.fs", "src/Tests/LedgerTests.fs"] });
  assert.equal(sel.scope, "ohne-browser");
  assert.match(sel.reason, /2 Dateien/);
});

test("Pfadauswahl: nur Doku läuft ohne Browser", () => {
  assert.equal(selectScope({ paths: [".agentheim/board/x.md", "CLAUDE.md", "standards/frontend/styleguide.md"] }).scope, "ohne-browser");
});

test("Pfadauswahl: Client, Shared, scripts, Styles, vite.config.js, index.html und Paketdateien laufen alles", () => {
  for (const p of ["src/Client/App.fs", "src/Shared/Api.fs", "scripts/verify-lib.sh", "src/Client/styles.css", "docs/x/styles.css",
    "vite.config.js", "src/Client/index.html", "package.json", "package-lock.json"]) {
    const sel = selectScope({ paths: ["src/Server/Api.fs", p] });
    assert.equal(sel.scope, "alle", p);
    assert.ok(sel.reason.includes(p), sel.reason);
  }
});

test("Pfadauswahl: ähnliche Namen außerhalb der Client-Pfade laufen ohne Browser", () => {
  for (const p of ["src/ClientTools/x.fs", "docs/scripts.md", "src/Server/package.fsproj", "src/Tests/SharedTests.fs"]) {
    assert.equal(selectScope({ paths: [p] }).scope, "ohne-browser", p);
  }
});

test("Pfadauswahl: leerer Diff, unbestimmbarer Diff und BB_VERIFY_FULL=1 laufen alles", () => {
  assert.deepEqual(selectScope({ paths: [] }), { scope: "alle", reason: "Diff leer" });
  assert.deepEqual(selectScope({ paths: null }), { scope: "alle", reason: "Diff nicht bestimmbar" });
  assert.equal(selectScope({ paths: ["src/Server/Api.fs"], full: true }).scope, "alle");
  assert.match(selectScope({ paths: ["src/Server/Api.fs"], full: true }).reason, /BB_VERIFY_FULL=1/);
});

// Wegwerf-Repos unter os.tmpdir(), nie im Repo: git läuft nur mit `-C <tmp>` (Verifier-FAIL Iteration 1: Umbenennung
// und Pfade mit Umlaut wurden falsch erkannt).
const repoGit = (dir) => (args) => execFileSync("git", ["-C", dir, "-c", "user.name=t", "-c", "user.email=t@t", "-c", "commit.gpgsign=false", ...args],
  { encoding: "utf8", stdio: ["ignore", "pipe", "pipe"] });

/// Ein Repo mit Zweig `main` und drei Dateien, danach `onBranch` (Name des Zweigs oder null für main) und `change`.
function withRepo({ onBranch, change }, fn) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "bb-gate-scope-repo-"));
  try {
    const git = repoGit(dir);
    git(["init", "-q", "-b", "main"]);
    for (const f of ["src/Client/Moved.fs", "src/Client/Alt.fs", "src/Server/A.fs"]) {
      fs.mkdirSync(path.join(dir, path.dirname(f)), { recursive: true });
      fs.writeFileSync(path.join(dir, f), "// x\n");
    }
    git(["add", "--", "src"]);
    git(["commit", "-q", "-m", "basis"]);
    if (onBranch) git(["checkout", "-q", "-b", onBranch]);
    change({ dir, git, write: (f, text = "// neu\n") => {
      fs.mkdirSync(path.join(dir, path.dirname(f)), { recursive: true });
      fs.writeFileSync(path.join(dir, f), text);
    } });
    return fn(dir);
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
}

const scopeIn = (dir, git) => selectScope({ paths: changedPaths(dir, git ?? repoGit(dir)) }).scope;

// `expect` ist der Client-Pfad, den changedPaths liefern muss. Ohne diese Prüfung bliebe der Test grün, wenn der Pfad
// verloren geht: die Liste wäre leer, und „Diff leer“ ergibt ebenfalls `alle` (Review-Lauf 2026-12-08, infrastructure-mshaf).
const CASES = {
  "Umbenennung aus src/Client/ heraus, committet im Worktree": { onBranch: "wt/x", expect: "src/Client/Moved.fs", change: ({ git }) => {
    git(["mv", "src/Client/Moved.fs", "src/Server/Moved.fs"]); git(["commit", "-q", "-m", "mv"]);
  } },
  "Umbenennung aus src/Client/ heraus, gestaged auf main": { onBranch: null, expect: "src/Client/Moved.fs", change: ({ git }) => {
    git(["mv", "src/Client/Moved.fs", "src/Server/Moved.fs"]);
  } },
  "neue Client-Datei mit Umlaut, nicht eingecheckt": { onBranch: "wt/x", expect: "src/Client/Ä b.fs", change: ({ write }) => write("src/Client/Ä b.fs") },
  "neue Client-Datei mit Umlaut, committet": { onBranch: "wt/x", expect: "src/Client/Übersicht.fs", change: ({ write, git }) => {
    write("src/Client/Übersicht.fs"); git(["add", "--", "src/Client/Übersicht.fs"]); git(["commit", "-q", "-m", "neu"]);
  } },
  "Client-Datei mit Leerzeichen, geändert auf main": { onBranch: null, expect: "src/Client/mit leer.fs", change: ({ write, git }) => {
    write("src/Client/mit leer.fs"); git(["add", "--", "src/Client/mit leer.fs"]); git(["commit", "-q", "-m", "leer"]);
    write("src/Client/mit leer.fs", "// geändert\n");
  } },
  "gelöschte Client-Datei": { onBranch: "wt/x", expect: "src/Client/Alt.fs", change: ({ git }) => { git(["rm", "-q", "src/Client/Alt.fs"]); git(["commit", "-q", "-m", "rm"]); } },
};

test("Geänderte Pfade im echten Repo: Umbenennung, Umlaut, Leerzeichen und Löschung unter src/Client/ laufen alles", () => {
  for (const [name, setup] of Object.entries(CASES)) {
    withRepo(setup, (dir) => {
      const paths = changedPaths(dir, repoGit(dir));
      assert.ok(paths?.includes(setup.expect), `${name}: ${setup.expect} fehlt in ${JSON.stringify(paths)}`);
      assert.equal(scopeIn(dir), "alle", name);
    });
  }
});

test("Geänderte Pfade im echten Repo: nur src/Server/ geändert läuft ohne Browser, im Worktree und auf main, Pfade samt neuer Dateien", () => {
  withRepo({ onBranch: "wt/x", change: ({ write, git }) => {
    write("src/Server/A.fs", "// geändert\n"); git(["commit", "-q", "-am", "srv"]); write("src/Server/Neu b.fs");
  } }, (dir) => {
    assert.deepEqual(changedPaths(dir, repoGit(dir)), ["src/Server/A.fs", "src/Server/Neu b.fs"]);
    assert.equal(scopeIn(dir), "ohne-browser");
  });
  withRepo({ onBranch: null, change: ({ write }) => write("src/Server/A.fs", "// geändert\n") }, (dir) => {
    assert.deepEqual(changedPaths(dir, repoGit(dir)), ["src/Server/A.fs"]);
  });
});

test("Gegenprobe: ohne --no-renames, -z und core.quotePath=false werden Umbenennung und Umlaut verfehlt", () => {
  // Der alte Aufruf: Rename-Erkennung an, Ausgabe zeilenweise und maskiert. Die Zeilen werden für den Vergleich wie
  // früher getrennt (an \n), hier in NUL umgesetzt, damit changedPaths sie unverändert verarbeitet.
  const withoutOptions = (dir) => (args) => {
    const plain = args.filter((a, i) => !["--no-renames", "-z", "core.quotePath=false"].includes(a) && !(a === "-c" && args[i + 1] === "core.quotePath=false"));
    const out = repoGit(dir)(plain);
    return ["diff", "ls-files"].includes(plain[0]) ? out.replace(/\n/g, "\0") : out;
  };
  withRepo(CASES["Umbenennung aus src/Client/ heraus, committet im Worktree"], (dir) => {
    assert.equal(scopeIn(dir, withoutOptions(dir)), "ohne-browser");
  });
  withRepo(CASES["neue Client-Datei mit Umlaut, nicht eingecheckt"], (dir) => {
    assert.equal(scopeIn(dir, withoutOptions(dir)), "ohne-browser");
  });
});

// Der Aufruf aus verify.sh liest BB_VERIFY_FULL aus der Umgebung (Review-Lauf 2026-12-08, infrastructure-mshaf).
// GIT_DIR, GIT_INDEX_FILE und GIT_WORK_TREE werden entfernt, damit git im Kindprozess nur das Wegwerf-Repo sieht.
const runScopeScript = (cwd, extraEnv) => {
  const env = { ...process.env, ...extraEnv };
  for (const key of ["GIT_DIR", "GIT_INDEX_FILE", "GIT_WORK_TREE"]) delete env[key];
  if (!("BB_VERIFY_FULL" in extraEnv)) delete env.BB_VERIFY_FULL;
  return execFileSync(process.execPath, [path.join(here, "gate-scope.mjs")], { cwd, env, encoding: "utf8" }).split("\n")[0];
};

test("Aufruf aus verify.sh: BB_VERIFY_FULL=1 läuft bei einem Diff nur unter src/Server/ alles, ohne die Variable ohne Browser", () => {
  withRepo({ onBranch: null, change: ({ write }) => write("src/Server/A.fs", "// geändert\n") }, (dir) => {
    assert.equal(runScopeScript(dir, {}), "ohne-browser");
    assert.equal(runScopeScript(dir, { BB_VERIFY_FULL: "1" }), "alle");
  });
});

test("Geänderte Pfade: ohne Zweig main ist der Diff unbestimmbar", () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "bb-gate-scope-repo-"));
  try {
    const git = repoGit(dir);
    git(["init", "-q", "-b", "anders"]);
    fs.writeFileSync(path.join(dir, "a.txt"), "a");
    git(["add", "--", "a.txt"]);
    git(["commit", "-q", "-m", "a"]);
    assert.equal(changedPaths(dir, git), null);
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
});

const fakeGit = (branch, answers) => {
  const git = (args) => {
    if (args[0] === "rev-parse") return `${branch}\n`;
    const answer = answers[args.join(" ")];
    if (answer instanceof Error) throw answer;
    return answer ?? "";
  };
  return { git };
};

test("Geänderte Pfade: scheitert git, ist der Diff unbestimmbar", () => {
  const { git } = fakeGit("wt/x", { "merge-base HEAD main": new Error("kein main") });
  assert.equal(changedPaths("/repo", git), null);
});

// ── Umfang ohne Browser ──────────────────────────────────────────────────

test("Ohne Browser: Dateien mit Playwright laufen nur mit [fable]-Test, Dateien ohne Playwright ganz", () => {
  const sources = {
    "scripts/rein.test.mjs": 'import { test } from "node:test";\ntest("rechnet", () => {});\n',
    "scripts/layout.test.mjs": `${BROWSER}test("[layout] Seite", () => {});\n`,
    "scripts/dynamisch.test.mjs": 'const { chromium } = await import("playwright");\ntest("[flow:x] y", () => {});\n',
    "scripts/fable.test.mjs": `${BROWSER}test(\`[fable] Dezimal \${1}\`, () => {});\ntest("[flow:x] y", () => {});\n`,
  };
  const { run, skipped } = reducedFiles(Object.keys(sources), (f) => sources[f]);
  assert.deepEqual(run, ["scripts/rein.test.mjs", "scripts/fable.test.mjs"]);
  assert.deepEqual(skipped, ["scripts/layout.test.mjs", "scripts/dynamisch.test.mjs"]);
});

test("Browser-Erkennung: nur ein echter Playwright-Import zählt, ein Import als Text in Testdaten nicht", () => {
  for (const source of [
    'import { chromium } from "playwright";',
    "  import { chromium, devices } from 'playwright-core';",
    'import {\n  chromium,\n} from "playwright";',
    'async function f() {\n    const { chromium } = await import("playwright");\n}',
    'import { test } from "@playwright/test";',
  ]) assert.ok(usesBrowser(source), source);
  for (const source of [
    `const BROWSER = 'import { chromium } from "playwright";\\n';`,
    '"dynamisch.test.mjs": \'const { chromium } = await import("playwright");\',',
    'import { chromium } from "./playwright.mjs";',
    '// Playwright startet Chromium: import { chromium } from "playwright" steht im Kommentar',
  ]) assert.ok(!usesBrowser(source), source);
  assert.equal(usesBrowser(fs.readFileSync(path.join(here, "gate-scope.test.mjs"), "utf8")), false, "dieser Wächter startet keinen Browser");
  assert.equal(usesBrowser(fs.readFileSync(path.join(here, "settings-secrets.test.mjs"), "utf8")), true);
  assert.equal(usesBrowser(fs.readFileSync(path.join(here, "export-design-system-run.test.mjs"), "utf8")), true, "import() in einer Funktion");
});

test("Ohne Browser: das Skip-Muster trifft jede Browser-Kennung außer [fable] und keinen Test ohne Kennung", () => {
  const skip = new RegExp(BROWSER_SKIP_PATTERN);
  for (const name of ["[layout] a", "[fokus] b", "[tastatur] c", "[scroll] d", "[worker] f", "[flow:geld-zuweisen] e"]) assert.ok(skip.test(name), name);
  for (const name of ["[fable] a", "rechnet richtig", "Gegenbeweis: [layout] im Satz"]) assert.ok(!skip.test(name), name);
});

test("Der Plan von verify.sh: ohne-browser nur im Gate-Lauf ohne Dateiargumente, und er nennt, was ausgelassen wird", () => {
  const plan = planRun({ scope: "ohne-browser", dir: here });
  assert.equal(plan.skipPattern, BROWSER_SKIP_PATTERN);
  assert.ok(plan.files.includes("scripts/remoting-roundtrip.test.mjs"), "[fable] bleibt");
  assert.ok(plan.files.includes("scripts/gate-scope.test.mjs"), "ohne Browser bleibt");
  assert.ok(!plan.files.includes("scripts/settings-secrets.test.mjs"), "Browser ohne [fable] fällt weg");
  assert.match(plan.notes.join("\n"), /settings-secrets\.test\.mjs/);
  assert.match(plan.notes.join("\n"), /test:sweeps/);
  assert.equal(planRun({ scope: "alle", dir: here }).skipPattern, undefined);
  assert.equal(planRun({ scope: "ohne-browser", sweeps: true, dir: here }).skipPattern, undefined);
  assert.deepEqual(planRun({ scope: "ohne-browser", args: ["scripts/x.test.mjs"], dir: here }).files, ["scripts/x.test.mjs"]);
});

// ── Obergrenze der Zustandsliste ─────────────────────────────────────────

test("Die Zustandsliste des Layout-Sweeps hält die Obergrenze", () => {
  assert.equal(stateLimitViolation(STATES), null, `${STATES.length} Zustände`);
});

test("Gegenbeweis: ein Zustand mehr als die Obergrenze ist rot und nennt Zahl und Konstante", () => {
  const states = Array.from({ length: MAX_LAYOUT_STATES + 1 }, (_, i) => ({ name: `z${i}` }));
  assert.match(stateLimitViolation(states), new RegExp(`${MAX_LAYOUT_STATES + 1} Zustände, erlaubt sind ${MAX_LAYOUT_STATES}`));
  assert.equal(stateLimitViolation(states.slice(1)), null);
});
