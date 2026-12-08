// Tests für scripts/run-guards.mjs (infrastructure-eq27s).
import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawn, spawnSync } from "node:child_process";
import {
  runWithDist, resolveTestFiles, nodeTestArgs, TEST_TIMEOUT_MS, concurrencyFrom, DEFAULT_CONCURRENCY,
  DEFAULT_PLAIN_CONCURRENCY, plainConcurrencyFrom, runParts, planRun, parseTail, combinedTail, splitTail,
} from "./run-guards.mjs";

const makeDir = () => fs.mkdtempSync(path.join(os.tmpdir(), "bb-run-guards-test-"));

test("setzt BB_GUARD_DIST auf das gebaute Verzeichnis und baut genau einmal", async () => {
  let builds = 0;
  let seen;
  await runWithDist({
    files: ["a.test.mjs"], baseEnv: {},
    makeDir,
    build: () => { builds++; },
    run: async (files, env) => { seen = { files, dist: env.BB_GUARD_DIST }; return 0; },
  });
  assert.equal(builds, 1);
  assert.deepEqual(seen.files, ["a.test.mjs"]);
  assert.match(seen.dist, /bb-run-guards-test-/);
});

test("gibt den Exit-Code des Testlaufs zurück und räumt bei rotem Lauf auf", async () => {
  let dist;
  const code = await runWithDist({
    files: [], makeDir, baseEnv: {},
    build: (d) => { dist = d; },
    run: async () => 3,
  });
  assert.equal(code, 3);
  assert.equal(fs.existsSync(dist), false);
});

test("räumt auch auf, wenn der Build oder der Lauf wirft", async () => {
  let dist;
  await assert.rejects(runWithDist({
    files: [], makeDir, baseEnv: {},
    build: (d) => { dist = d; throw new Error("build kaputt"); },
    run: async () => 0,
  }), /build kaputt/);
  assert.equal(fs.existsSync(dist), false);
});

test("reicht Dateiargumente durch, sonst alle *.test.mjs unter scripts/ außer den Sweep-Dateien", () => {
  assert.deepEqual(resolveTestFiles(["scripts/x.test.mjs"]), ["scripts/x.test.mjs"]);
  const all = resolveTestFiles([]);
  assert.ok(all.includes(path.join("scripts", "run-guards.test.mjs")));
  assert.ok(all.every((f) => f.endsWith(".test.mjs")));
  assert.ok(!all.includes(path.join("scripts", "layout-invariants.test.mjs")));
});

// infrastructure-mshaf: zwei Stränge statt vier.
test("zwei Dateien parallel, BB_GUARD_CONCURRENCY überschreibt", () => {
  assert.equal(concurrencyFrom({}), 2);
  assert.equal(concurrencyFrom({ BB_GUARD_CONCURRENCY: "1" }), 1);
  assert.equal(concurrencyFrom({ BB_GUARD_CONCURRENCY: "6" }), 6);
  assert.equal(concurrencyFrom({ BB_GUARD_CONCURRENCY: "x" }), 2);
  // Review-Lauf über infrastructure-b2d9t: "-1" brachte node --test zum Absturz, "2.5" wurde angenommen.
  for (const bad of ["0", "-1", "2.5"]) assert.equal(concurrencyFrom({ BB_GUARD_CONCURRENCY: bad }), 2, bad);
  const result = spawnSync(process.execPath, ["--input-type=module", "-e",
    `const m = await import(${JSON.stringify(path.join(import.meta.dirname, "run-guards.mjs"))}); console.log(m.TEST_CONCURRENCY);`], {
    env: { ...process.env, BB_GUARD_CONCURRENCY: "3" }, encoding: "utf8", timeout: 30000,
  });
  assert.equal(result.stdout.trim(), "3", result.stderr);
});

test("CLAUDE.md nennt die Zahl der Stränge, die run-guards.mjs nutzt", () => {
  const claude = fs.readFileSync(path.join(import.meta.dirname, "..", "CLAUDE.md"), "utf8");
  const match = /mit (\d+) Testdateien parallel \(`TEST_CONCURRENCY`/.exec(claude);
  assert.ok(match, "CLAUDE.md: Satz „mit <n> Testdateien parallel (`TEST_CONCURRENCY`“ fehlt");
  assert.equal(Number(match[1]), DEFAULT_CONCURRENCY);
});

test("CLAUDE.md nennt die Zahl der Stränge ohne Browser, die run-guards.mjs nutzt", () => {
  const claude = fs.readFileSync(path.join(import.meta.dirname, "..", "CLAUDE.md"), "utf8");
  const match = /mit (\d+) Testdateien parallel \(`PLAIN_CONCURRENCY`/.exec(claude);
  assert.ok(match, "CLAUDE.md: Satz „mit <n> Testdateien parallel (`PLAIN_CONCURRENCY`“ fehlt");
  assert.equal(Number(match[1]), DEFAULT_PLAIN_CONCURRENCY);
});

test("jeder Test hat eine Zeitgrenze, ein hängender Test hält das Gate nicht an", () => {
  const args = nodeTestArgs(["scripts/x.test.mjs"]);
  assert.ok(args.includes(`--test-timeout=${TEST_TIMEOUT_MS}`));
  assert.ok(TEST_TIMEOUT_MS > 0 && TEST_TIMEOUT_MS <= 300000);
  assert.equal(args.at(-1), "scripts/x.test.mjs");
});

// infrastructure-shsvf: ein fertiges Bundle aus `npm run build` wird übernommen, nicht neu gebaut.
const makeBundle = () => {
  const dir = makeDir();
  fs.writeFileSync(path.join(dir, "index.html"), "<!doctype html>");
  return dir;
};

test("nimmt ein fertiges Bundle aus BB_GUARD_DIST an: kein Build, kein Löschen", async () => {
  const bundle = makeBundle();
  try {
    let builds = 0;
    let seen;
    const code = await runWithDist({
      files: ["a.test.mjs"],
      baseEnv: { BB_GUARD_DIST: bundle },
      makeDir: () => { throw new Error("makeDir darf nicht laufen"); },
      build: () => { builds++; },
      run: async (files, env) => { seen = env.BB_GUARD_DIST; return 0; },
    });
    assert.equal(code, 0);
    assert.equal(builds, 0);
    assert.equal(seen, bundle);
    assert.equal(fs.existsSync(path.join(bundle, "index.html")), true);
  } finally {
    fs.rmSync(bundle, { recursive: true, force: true });
  }
});

test("ein fremdes Bundle bleibt auch bei rotem Lauf und bei Wurf liegen", async () => {
  const bundle = makeBundle();
  try {
    const opts = { files: [], baseEnv: { BB_GUARD_DIST: bundle }, build: () => { throw new Error("kein Build"); } };
    assert.equal(await runWithDist({ ...opts, run: async () => 3 }), 3);
    assert.equal(fs.existsSync(path.join(bundle, "index.html")), true);
    await assert.rejects(runWithDist({ ...opts, run: async () => { throw new Error("lauf kaputt"); } }), /lauf kaputt/);
    assert.equal(fs.existsSync(path.join(bundle, "index.html")), true);
  } finally {
    fs.rmSync(bundle, { recursive: true, force: true });
  }
});

test("BB_GUARD_DIST ohne index.html ist ein Fehler, der den Pfad nennt; kein Test läuft", async () => {
  const empty = makeDir();
  try {
    let ran = false;
    await assert.rejects(
      runWithDist({ files: [], baseEnv: { BB_GUARD_DIST: empty }, build: () => {}, run: async () => { ran = true; return 0; } }),
      (err) => err.message.includes(empty) && /index\.html/.test(err.message),
    );
    assert.equal(ran, false);
    assert.equal(fs.existsSync(empty), true);
  } finally {
    fs.rmSync(empty, { recursive: true, force: true });
  }
});

test("run-guards.mjs bricht bei BB_GUARD_DIST ohne index.html mit Exit ungleich 0 und Pfad in der Meldung ab", () => {
  const empty = makeDir();
  try {
    const result = spawnSync(process.execPath, [path.join(import.meta.dirname, "run-guards.mjs"), "--", "scripts/gibt-es-nicht.test.mjs"], {
      env: { ...process.env, BB_GUARD_DIST: empty },
      encoding: "utf8",
      timeout: 30000,
    });
    assert.notEqual(result.status, 0);
    assert.ok(result.stderr.includes(empty), result.stderr);
    assert.doesNotMatch(result.stdout, /# tests/);
  } finally {
    fs.rmSync(empty, { recursive: true, force: true });
  }
});

test("verify.sh reicht das Bundle aus Schritt 3 nur bei grünem Build an Schritt 6 weiter", () => {
  const source = fs.readFileSync(path.join(import.meta.dirname, "..", "verify.sh"), "utf8");
  const step3 = source.slice(source.indexOf("# ── 3."), source.indexOf("# ── 4./5."));
  const step6 = source.slice(source.indexOf("# ── 6."), source.indexOf("# ── Ergebnis"));
  // Das Flag wird nur im grünen Zweig von Schritt 3 gesetzt.
  const okBranch = step3.slice(step3.indexOf("then"), step3.indexOf("else"));
  assert.match(step3, /BUILD_DIST=""/);
  assert.match(okBranch, /BUILD_DIST="\$ROOT\/dist\/public"/);
  // Schritt 6 setzt BB_GUARD_DIST nur mit dem Flag, sonst ohne Variable.
  assert.match(step6, /if \[ -n "\$BUILD_DIST" \]/);
  assert.match(step6, /env BB_GUARD_SCOPE="\$GUARD_SCOPE" BB_GUARD_DIST="\$BUILD_DIST" npm run test:scripts/);
  assert.match(step6, /env -u BB_GUARD_DIST BB_GUARD_SCOPE="\$GUARD_SCOPE" npm run test:scripts/);
  // build.outDir in vite.config.js zeigt auf dasselbe Verzeichnis.
  const vite = fs.readFileSync(path.join(import.meta.dirname, "..", "vite.config.js"), "utf8");
  assert.match(vite, /outDir:\s*['"]\.\.\/\.\.\/dist\/public['"]/);
});

// ============================================================
// Zwei Teile: ohne Browser mit mehr Strängen, dann mit Browser mit zwei (infrastructure-b2d9t)
// ============================================================

const SOURCES = {
  "scripts/a-plain.test.mjs": 'import { test } from "node:test";\n',
  "scripts/b-browser.test.mjs": 'import { chromium } from "playwright";\n',
  "scripts/c-plain.test.mjs": 'import fs from "node:fs";\n',
  "scripts/d-browser.test.mjs": 'import { chromium } from "playwright";\n',
};
const readSource = (f) => SOURCES[f];

test("Die Dateien ohne Browser laufen zuerst und mit mehr Strängen, dann die mit Browser mit zwei, die Reihenfolge bleibt", () => {
  const parts = runParts(Object.keys(SOURCES), readSource, { plain: 6, browser: 2 });
  assert.deepEqual(parts, [
    { name: "ohne Browser", files: ["scripts/a-plain.test.mjs", "scripts/c-plain.test.mjs"], concurrency: 6 },
    { name: "mit Browser", files: ["scripts/b-browser.test.mjs", "scripts/d-browser.test.mjs"], concurrency: 2 },
  ]);
});

test("Ein leerer Teil fällt weg, nur Dateien mit Browser ergeben einen Teil mit zwei Strängen", () => {
  assert.deepEqual(runParts(["scripts/b-browser.test.mjs"], readSource), [
    { name: "mit Browser", files: ["scripts/b-browser.test.mjs"], concurrency: DEFAULT_CONCURRENCY },
  ]);
  assert.deepEqual(runParts([], readSource), []);
});

test("Ohne Browser laufen sechs Dateien parallel, BB_GUARD_PLAIN_CONCURRENCY überschreibt nur mit ganzen Zahlen ab 1", () => {
  assert.equal(plainConcurrencyFrom({}), DEFAULT_PLAIN_CONCURRENCY);
  assert.equal(plainConcurrencyFrom({ BB_GUARD_PLAIN_CONCURRENCY: "3" }), 3);
  assert.equal(plainConcurrencyFrom({ BB_GUARD_PLAIN_CONCURRENCY: "x" }), DEFAULT_PLAIN_CONCURRENCY);
  for (const bad of ["0", "-1", "2.5"]) assert.equal(plainConcurrencyFrom({ BB_GUARD_PLAIN_CONCURRENCY: bad }), DEFAULT_PLAIN_CONCURRENCY, bad);
  assert.ok(nodeTestArgs(["scripts/x.test.mjs"], null, { concurrency: 6 }).includes("--test-concurrency=6"));
});

test("planRun teilt den echten Gate-Lauf: jede Datei mit Playwright im Teil mit Browser, in beiden Umfängen", () => {
  for (const scope of ["alle", "ohne-browser"]) {
    const { files, parts, notes } = planRun({ scope });
    assert.deepEqual(parts.flatMap((p) => p.files).sort(), [...files].sort(), `${scope}: jede Datei in genau einem Teil`);
    const browser = parts.find((p) => p.name === "mit Browser");
    const plain = parts.find((p) => p.name === "ohne Browser");
    assert.ok(browser && plain, `${scope}: zwei Teile`);
    assert.equal(browser.concurrency, DEFAULT_CONCURRENCY);
    assert.ok(browser.files.includes(path.join("scripts", "durchgehen.test.mjs")), `${scope}: Datei mit Browser und [fable]-Test`);
    assert.ok(browser.files.includes(path.join("scripts", "remoting-roundtrip.test.mjs")), `${scope}: [fable]-Datei mit Browser`);
    assert.ok(plain.files.includes(path.join("scripts", "run-guards.test.mjs")), `${scope}: Datei ohne Browser`);
    assert.ok(notes.some((n) => n.startsWith("Teile: ohne Browser")), notes.join("\n"));
  }
});

// Ausgabe zweier Teile wie vom spec-Reporter, der erste mit einem roten Test.
const PART_ONE = `ℹ tests 2
ℹ suites 0
ℹ pass 1
ℹ fail 1
ℹ cancelled 0
ℹ skipped 0
ℹ todo 0
ℹ duration_ms 100.5

✖ failing tests:

test at scripts/a.test.mjs:3:1
✖ rot im ersten Teil (1.2ms)
  AssertionError [ERR_ASSERTION]: 1 == 2
`;
const PART_TWO = `ℹ tests 3
ℹ suites 0
ℹ pass 3
ℹ fail 0
ℹ cancelled 0
ℹ skipped 0
ℹ todo 0
ℹ duration_ms 200.25
`;

test("Die Zusammenfassung eines Teils beginnt an der letzten Zeile ℹ tests, eine frühere aus einem Test bleibt Ausgabe", () => {
  const text = `ℹ tests 99\n✔ danach (1ms)\n${PART_TWO}`;
  const { before, summary } = splitTail(text);
  assert.equal(before, "ℹ tests 99\n✔ danach (1ms)\n");
  assert.equal(summary, PART_TWO);
  assert.deepEqual(splitTail("✔ ohne Zusammenfassung\n"), { before: "✔ ohne Zusammenfassung\n", summary: "" });
});

test("Aus der Zusammenfassung eines Teils werden die Zahlen und die roten Tests gelesen", () => {
  const { counts, failing } = parseTail(PART_ONE);
  assert.equal(counts.tests, 2);
  assert.equal(counts.fail, 1);
  assert.equal(counts.duration_ms, 100.5);
  assert.ok(failing.includes("✖ rot im ersten Teil (1.2ms)"));
  assert.deepEqual(parseTail(PART_TWO).failing, []);
});

test("die gemeinsame Zusammenfassung liest verify.sh wie einen einzigen Lauf: Summen und jeder rote Test einmal", () => {
  const part = (name, files, concurrency) => ({ name, files, concurrency });
  const combined = combinedTail([
    { part: part("ohne Browser", ["a"], 6), tail: PART_ONE, seconds: 1 },
    { part: part("mit Browser", ["b", "c"], 2), tail: PART_TWO, seconds: 2 },
  ]);
  // Davor stehen die Zeilen der Teile bis zu ihrer Zusammenfassung, der rote Test auch im Strom des ersten Teils.
  const log = `✖ rot im ersten Teil (1.2ms)\n✔ grün (1ms)\n${combined}`;
  const d = makeDir();
  try {
    const file = path.join(d, "6.log");
    fs.writeFileSync(file, log);
    const lib = (script) => spawnSync("bash", ["-c", `source "${path.join(import.meta.dirname, "verify-lib.sh")}"; ${script}`], { encoding: "utf8", timeout: 30000 }).stdout;
    assert.equal(lib(`vl_node_count "${file}" tests`), "5");
    assert.equal(lib(`vl_node_count "${file}" fail`), "1");
    assert.equal(lib(`vl_node_count "${file}" pass`), "4");
    assert.deepEqual(lib(`vl_node_failed_tests "${file}"`).trim().split("\n"), ["rot im ersten Teil (scripts/a.test.mjs:3:1)"]);
  } finally {
    fs.rmSync(d, { recursive: true, force: true });
  }
  assert.match(combined, /^Teile von test:scripts: ohne Browser: 1 Dateien mit 6 Strängen, 1\.0 s; mit Browser: 2 Dateien mit 2 Strängen, 2\.0 s$/m);
  assert.match(combined, /^ℹ duration_ms 300\.750$/m);
});

// Review-Lauf über infrastructure-b2d9t: stürzte node --test in einem Teil vor der Zusammenfassung ab, zeigte die
// gemeinsame Zusammenfassung nur die Zahlen des anderen Teils, und verify.sh meldete „0 rot, 0 abgebrochen“.
test("Ein Teil ohne Zusammenfassung zählt als abgebrochen und nennt die letzten Zeilen seiner Fehlerausgabe", () => {
  const part = (name, files, concurrency) => ({ name, files, concurrency });
  const combined = combinedTail([
    { part: part("ohne Browser", ["a"], 6), tail: "", errTail: ["RangeError: kaputt", "    at run (runner:1:1)", ""], seconds: 0.1 },
    { part: part("mit Browser", ["b", "c"], 2), tail: PART_TWO, seconds: 2 },
  ]);
  assert.match(combined, /^Teile von test:scripts: ohne Browser: 1 Dateien mit 6 Strängen, 0\.1 s, ohne Zusammenfassung \(abgebrochen\); mit Browser: 2 Dateien mit 2 Strängen, 2\.0 s$/m);
  assert.match(combined, /^ {2}RangeError: kaputt$/m, combined);
  const d = makeDir();
  try {
    const file = path.join(d, "6.log");
    fs.writeFileSync(file, combined);
    const lib = (script) => spawnSync("bash", ["-c", `source "${path.join(import.meta.dirname, "verify-lib.sh")}"; ${script}`], { encoding: "utf8", timeout: 30000 }).stdout;
    assert.equal(lib(`vl_node_count "${file}" tests`), "3");
    assert.equal(lib(`vl_node_count "${file}" cancelled`), "1", "verify.sh muss den abgestürzten Teil als abgebrochen sehen");
  } finally {
    fs.rmSync(d, { recursive: true, force: true });
  }
});

test("zwei echte Teile nacheinander: ein roter Test im ersten Teil steht einmal in der Zusammenfassung, der Exit ist rot", () => {
  const d = makeDir();
  try {
    // Ein Test des ersten Teils druckt selbst eine Zeile wie die Zusammenfassung; was danach kommt, geht nicht verloren.
    fs.writeFileSync(path.join(d, "eins.test.mjs"), 'import { test } from "node:test";\nimport assert from "node:assert";\ntest("druckt eine falsche Zusammenfassung", () => { console.log("ℹ tests 99"); });\ntest("rot in Teil eins", () => assert.equal(1, 2));\ntest("grün nach der falschen Zeile", () => {});\n');
    fs.writeFileSync(path.join(d, "zwei.test.mjs"), 'import { test } from "node:test";\ntest("grün in Teil zwei", () => {});\ntest("noch grün in Teil zwei", () => {});\n');
    const runner = path.join(d, "lauf.mjs");
    fs.writeFileSync(runner, `import { runCounted } from ${JSON.stringify(path.join(import.meta.dirname, "run-guards.mjs"))};
const parts = [
  { name: "ohne Browser", files: [${JSON.stringify(path.join(d, "eins.test.mjs"))}], concurrency: 6 },
  { name: "mit Browser", files: [${JSON.stringify(path.join(d, "zwei.test.mjs"))}], concurrency: 2 },
];
const { gateCode } = await runCounted([], process.env, { parts });
process.exit(gateCode);
`);
    const env = { ...process.env };
    delete env.NODE_TEST_CONTEXT;
    const result = spawnSync(process.execPath, [runner], { encoding: "utf8", env, timeout: 60000 });
    assert.notEqual(result.status, 0, result.stdout + result.stderr);
    const out = result.stdout;
    const last = (label) => out.split("\n").filter((l) => new RegExp(`^ℹ ${label} [0-9.]+$`).test(l)).at(-1);
    assert.equal(last("tests"), "ℹ tests 5");
    assert.equal(last("fail"), "ℹ fail 1");
    assert.equal(last("pass"), "ℹ pass 4");
    assert.ok(out.includes("✔ grün nach der falschen Zeile"), `die Ausgabe nach der falschen Zeile fehlt:\n${out}`);
    assert.equal(out.split("\n").filter((l) => l === "✖ failing tests:").length, 1, out);
    assert.ok(out.indexOf("✔ grün in Teil zwei") > out.indexOf("rot in Teil eins"), "Teil zwei läuft nach Teil eins");
  } finally {
    fs.rmSync(d, { recursive: true, force: true });
  }
});

// Review-Lauf über infrastructure-b2d9t: runNodeTest fing SIGINT und SIGTERM ab und reichte sie ans Kind weiter, danach
// startete runCounted den nächsten Teil. Ctrl+C im ersten Teil startete so noch den Browser-Teil.
test("SIGTERM während des ersten Teils beendet den Lauf rot, der zweite Teil startet nicht", async () => {
  const d = makeDir();
  const started = path.join(d, "eins-laeuft");
  const release = path.join(d, "freigabe");
  const secondRan = path.join(d, "zwei-lief");
  try {
    // Teil eins meldet seinen Start und wartet auf die Freigabe (höchstens 60 s), Teil zwei schreibt seine Marke.
    fs.writeFileSync(path.join(d, "eins.test.mjs"), `import { test } from "node:test";
import fs from "node:fs";
test("wartet auf die Freigabe", async () => {
  fs.writeFileSync(${JSON.stringify(started)}, "ja");
  const end = Date.now() + 60000;
  while (!fs.existsSync(${JSON.stringify(release)}) && Date.now() < end) await new Promise((r) => setTimeout(r, 50));
});
`);
    fs.writeFileSync(path.join(d, "zwei.test.mjs"), `import { test } from "node:test";
import fs from "node:fs";
test("schreibt die Marke", () => fs.writeFileSync(${JSON.stringify(secondRan)}, "ja"));
`);
    const runner = path.join(d, "lauf.mjs");
    fs.writeFileSync(runner, `import { runCounted } from ${JSON.stringify(path.join(import.meta.dirname, "run-guards.mjs"))};
const parts = [
  { name: "ohne Browser", files: [${JSON.stringify(path.join(d, "eins.test.mjs"))}], concurrency: 6 },
  { name: "mit Browser", files: [${JSON.stringify(path.join(d, "zwei.test.mjs"))}], concurrency: 2 },
];
const { gateCode } = await runCounted([], process.env, { parts });
process.exit(gateCode);
`);
    const env = { ...process.env };
    delete env.NODE_TEST_CONTEXT;
    const child = spawn(process.execPath, [runner], { env, stdio: ["ignore", "pipe", "pipe"] });
    let out = "";
    child.stdout.on("data", (c) => { out += c; });
    child.stderr.on("data", (c) => { out += c; });
    const exited = new Promise((resolve) => child.on("close", (code, signal) => resolve({ code, signal })));
    const deadline = Date.now() + 60000;
    while (!fs.existsSync(started)) {
      assert.ok(Date.now() < deadline, `Teil eins hat nicht begonnen:\n${out}`);
      await new Promise((r) => setTimeout(r, 50));
    }
    child.kill("SIGTERM");
    const { code, signal } = await exited;
    // Gibt das wartende Kind frei, falls node --test es nicht beendet hat.
    fs.writeFileSync(release, "ja");
    assert.equal(fs.existsSync(secondRan), false, `Teil zwei lief nach SIGTERM:\n${out}`);
    assert.equal(signal, null, `der Lauf endete durch das Signal selbst statt mit Exit-Code:\n${out}`);
    assert.equal(code, 143, out);
  } finally {
    fs.writeFileSync(release, "ja");
    fs.rmSync(d, { recursive: true, force: true });
  }
});
