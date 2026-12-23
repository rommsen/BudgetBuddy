// scripts/readme-delta-check.test.mjs
//
// Tests für das Gate gegen leise danebengehende README-Deltas (ADR 0040,
// infrastructure-b6kzp). Läuft über Node's eingebauten Test-Runner:
//
//   node --test scripts/readme-delta-check.test.mjs
//
// Alle Fixtures sind SYNTHETISCH (in einem temporären Verzeichnis
// zusammengebaut, nie gegen den Live-Baum unter .agentheim/), genau wie
// `lib/test/readme-delta.test.mjs` es selbst hält, damit eine legitime
// README-Änderung diese Tests nicht rot macht. T1 bis T6, T8 verlassen sich
// auf das ECHTE, auf dieser Maschine installierte Plugin-Modul (kein Mock,
// keine eigene Kopie der Grammatik, genau das ist der Punkt des Gates); T7
// und T9 zeigen das Lade-/Auflösungsverhalten über eine eigens präparierte
// (leere bzw. doppelt versionierte) Fake-Cache-Wurzel, per $HOME überschrieben.

import { test } from "node:test";
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { mkdtempSync, mkdirSync, writeFileSync, readFileSync, rmSync, cpSync, existsSync } from "node:fs";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import {
  cacheRoot,
  pickNewestVersion,
  resolveReadmeDeltaModule,
  findSectionRange,
  evaluateOp,
  collapsedWithLines,
  occurrenceLines,
  parseHandPairs,
  applyHandPairs,
  splitSentences,
  findUnwiredSentences,
  taskIdRegex,
  findDeadNames,
  findOwnTaskPromises,
  ownTaskIds,
} from "./readme-delta-check.mjs";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const SCRIPT = path.join(__dirname, "readme-delta-check.mjs");
const REPO_ROOT = path.join(__dirname, "..");

const DEMO_README = `# demo

## Ereignisse
- **AlphaEvent** passiert wenn etwas.
- **BetaEvent** passiert wenn anderes.

Das ist Fließtext am Ende des Abschnitts.

## BacktickEreignisse
- \`GammaEvent\` passiert wenn drittens.
- \`DeltaEvent\` passiert wenn viertens.

## Sichten
- **Foo:** macht foo.
- **Bar:** macht bar.
  - Unterbullet mit Einrückung
- **Baz:** macht baz.
`;

/**
 * Baut ein frisches, synthetisches Repo-Verzeichnis mit .agentheim/knowledge/contexts/<bc>/README.md.
 * `src/Code.fs` enthält alle Wörter der README, damit Prüfung 9 in den Tests der anderen Prüfungen schweigt.
 */
function makeFixtureRepo(bc = "demo", readmeContent = DEMO_README) {
  const dir = mkdtempSync(path.join(os.tmpdir(), "readme-delta-check-fixture-"));
  const contextDir = path.join(dir, ".agentheim", "knowledge", "contexts", bc);
  mkdirSync(contextDir, { recursive: true });
  writeFileSync(path.join(contextDir, "README.md"), readmeContent, "utf8");
  mkdirSync(path.join(dir, "src"));
  writeFileSync(path.join(dir, "src", "Code.fs"), readmeContent, "utf8");
  return dir;
}

function runGate({ cwd, bc = "demo", delta, homedir, extraArgs = [] }) {
  const deltaPath = path.join(cwd, "delta.json");
  writeFileSync(deltaPath, JSON.stringify(delta), "utf8");
  writeFileSync(path.join(cwd, "src", "Delta.fs"), JSON.stringify(delta), "utf8");
  const env = { ...process.env };
  if (homedir) env.HOME = homedir;
  const result = spawnSync(process.execPath, [SCRIPT, "--bc", bc, "--delta", deltaPath, ...extraArgs], {
    cwd,
    env,
    encoding: "utf8",
  });
  return { status: result.status, stdout: result.stdout, stderr: result.stderr };
}

// ---------------------------------------------------------------------------
// T1: ledger-t7v2q nachgestellt: append in einen Abschnitt, der auf
// Fließtext endet, muss Exit 1 mit Grund "hinter Fließtext" ergeben.
// ---------------------------------------------------------------------------
test("T1: append hinter Fließtext wird abgelehnt (ledger-t7v2q)", () => {
  const dir = makeFixtureRepo();
  try {
    const res = runGate({
      cwd: dir,
      delta: [
        {
          document: "README.md",
          section: "Ereignisse",
          ops: [{ op: "append", body: "- **EpsilonEvent** passiert wenn fünftens." }],
        },
      ],
    });
    assert.equal(res.status, 1);
    assert.match(res.stderr, /hinter Fließtext/);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

// ---------------------------------------------------------------------------
// T2: design-system-m4kp7 nachgestellt: replace, dessen expected nur einen
// Teil des Extents deckt, muss Exit 1 mit Grund "merged" ergeben.
// ---------------------------------------------------------------------------
test("T2: replace mit partiellem expected wird als merged abgelehnt (design-system-m4kp7)", () => {
  const dir = makeFixtureRepo();
  try {
    const res = runGate({
      cwd: dir,
      delta: [
        {
          document: "README.md",
          section: "Sichten",
          ops: [
            {
              op: "replace",
              anchor: "Bar:",
              // Nur die erste Zeile, der echte Extent umfasst auch den Unterbullet.
              expected: "- **Bar:** macht bar.",
              body: "- **Bar:** macht bar neu.",
            },
          ],
        },
      ],
    });
    assert.equal(res.status, 1);
    assert.match(res.stderr, /merged/);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

// ---------------------------------------------------------------------------
// T3: ledger-ezrw0 nachgestellt: replace mit flachgeklopftem Body,
// Disposition applied, muss trotzdem Exit 1 ergeben (Prüfung 4 und 5).
// ---------------------------------------------------------------------------
test("T3: replace mit applied-Disposition, aber verlorener Einrückung, wird trotzdem abgelehnt (ledger-ezrw0, der Kern)", () => {
  const dir = makeFixtureRepo();
  try {
    const res = runGate({
      cwd: dir,
      delta: [
        {
          document: "README.md",
          section: "Sichten",
          ops: [
            {
              op: "replace",
              anchor: "Bar:",
              expected: "- **Bar:** macht bar.\n  - Unterbullet mit Einrückung",
              // Voller Extent als expected (das Werkzeug meldet "applied"), aber
              // der Unterbullet wird auf Spalte 0 flachgeklopft, genau der Bug.
              body: "- **Bar:** macht bar neu.\n- Unterbullet ohne Einrückung mehr",
            },
          ],
        },
      ],
    });
    assert.equal(res.status, 1);
    // Prüfung 4 (Bullet-Budget) greift hier zuerst, weil das Flachklopfen einen
    // zusätzlichen Spalte-0-Bullet erzeugt, der Punkt: das Werkzeug selbst hat
    // "applied" gemeldet, das Gate widerspricht trotzdem.
    assert.match(res.stderr, /Prüfung 4|Prüfung 5/);
    assert.doesNotMatch(res.stderr, /^merged$/);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test("T3b: reine Einrückungs-Verletzung (Budget bleibt gleich) greift eigenständig über Prüfung 5", () => {
  const readme = `# demo

## Sichten
- **Qux:** macht qux.
    - tief eingerückter Unterbullet
`;
  const dir = makeFixtureRepo("demo", readme);
  try {
    const res = runGate({
      cwd: dir,
      delta: [
        {
          document: "README.md",
          section: "Sichten",
          ops: [
            {
              op: "replace",
              anchor: "Qux:",
              expected: "- **Qux:** macht qux.\n    - tief eingerückter Unterbullet",
              body: "- **Qux:** macht qux neu.\n  - weniger tief eingerückter Unterbullet",
            },
          ],
        },
      ],
    });
    assert.equal(res.status, 1);
    assert.match(res.stderr, /Prüfung 5/);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

// ---------------------------------------------------------------------------
// T4: falscher Abschnittsname: Exit 1, Meldung nennt die vorhandenen
// Überschriften.
// ---------------------------------------------------------------------------
test("T4: unbekannter Abschnitt nennt die vorhandenen Überschriften", () => {
  const dir = makeFixtureRepo();
  try {
    const res = runGate({
      cwd: dir,
      delta: [
        {
          document: "README.md",
          section: "Sichten",
          ops: [{ op: "append", body: "- **Neu:** x." }],
        },
        {
          document: "README.md",
          section: "NichtVorhanden",
          ops: [{ op: "append", body: "- **Y:** y." }],
        },
      ],
    });
    assert.equal(res.status, 1);
    assert.match(res.stderr, /Ereignisse/);
    assert.match(res.stderr, /Sichten/);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

// ---------------------------------------------------------------------------
// T5: replace auf ein backtick-geführtes Bullet: Exit 1, Meldung nennt die
// erreichbaren termHeads.
// ---------------------------------------------------------------------------
test("T5: replace auf ein backtick-geführtes Bullet nennt die erreichbaren termHeads", () => {
  const dir = makeFixtureRepo();
  try {
    const res = runGate({
      cwd: dir,
      delta: [
        {
          document: "README.md",
          section: "BacktickEreignisse",
          ops: [
            {
              op: "replace",
              anchor: "GammaEvent",
              expected: "- `GammaEvent` passiert wenn drittens.",
              body: "- `GammaEvent` passiert jetzt anders.",
            },
          ],
        },
      ],
    });
    assert.equal(res.status, 1);
    assert.match(res.stderr, /nicht erreichbar/);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

// ---------------------------------------------------------------------------
// T6: Gegenprobe: ein sauberes append ans Listenende und ein sauberer
// replace über den vollen Extent ergeben Exit 0, einen nicht leeren Diff und
// die Versionszeile.
// ---------------------------------------------------------------------------
test("T6: sauberes append und sauberer replace ergeben Exit 0 mit Diff und Versionszeile", () => {
  const dir = makeFixtureRepo();
  try {
    const res = runGate({
      cwd: dir,
      delta: [
        {
          document: "README.md",
          section: "Sichten",
          ops: [
            { op: "append", body: "- **Qux:** macht qux." },
            {
              op: "replace",
              anchor: "Bar:",
              expected: "- **Bar:** macht bar.\n  - Unterbullet mit Einrückung",
              body: "- **Bar:** macht bar neu.\n  - Unterbullet mit Einrückung, angepasst",
            },
          ],
        },
      ],
    });
    assert.equal(res.status, 0);
    assert.match(res.stdout, /^Plugin-Version: \d+\.\d+\.\d+/);
    assert.ok(res.stdout.includes("+- **Qux:** macht qux."));
    assert.ok(res.stdout.includes("+- **Bar:** macht bar neu."));
    assert.notEqual(res.stdout.trim().length, 0);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

// ---------------------------------------------------------------------------
// T7: Lader, Fehlerfall: leere oder fehlende Cache-Wurzel ergibt Exit 2 mit
// benannter Ursache, kein Skip, kein Exit 0.
// ---------------------------------------------------------------------------
test("T7: leere Cache-Wurzel ergibt Exit 2 mit benannter Ursache, kein stiller Durchlauf", () => {
  const dir = makeFixtureRepo();
  const fakeHome = mkdtempSync(path.join(os.tmpdir(), "readme-delta-check-emptyhome-"));
  try {
    const res = runGate({
      cwd: dir,
      homedir: fakeHome,
      delta: [
        {
          document: "README.md",
          section: "Sichten",
          ops: [{ op: "append", body: "- **Neu:** x." }],
        },
      ],
    });
    assert.equal(res.status, 2);
    assert.match(res.stderr, /Grund:/);
    assert.match(res.stderr, new RegExp(fakeHome.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")));
    assert.equal(res.stdout, "");
  } finally {
    rmSync(dir, { recursive: true, force: true });
    rmSync(fakeHome, { recursive: true, force: true });
  }
});

// ---------------------------------------------------------------------------
// T8: Kopplung an die Verfahrensregel: CLAUDE.md enthält den Aufrufbefehl
// und den Skriptpfad wörtlich.
// ---------------------------------------------------------------------------
test("T8: CLAUDE.md enthält den Aufrufbefehl und den Skriptpfad wörtlich", () => {
  const claudeMd = readFileSync(path.join(REPO_ROOT, "CLAUDE.md"), "utf8");
  assert.ok(claudeMd.includes("npm run check:readme-delta"), 'CLAUDE.md muss "npm run check:readme-delta" enthalten');
  assert.ok(
    claudeMd.includes("scripts/readme-delta-check.mjs"),
    'CLAUDE.md muss den Pfad "scripts/readme-delta-check.mjs" enthalten'
  );
});

// ---------------------------------------------------------------------------
// T9: Versionsauflösung: bei Fake-Verzeichnissen 0.9.4 und 0.10.0 wird
// 0.10.0 gewählt (numerischer Semver-Vergleich, nicht lexikalisch).
// ---------------------------------------------------------------------------
test("T9: Versionsauflösung wählt 0.10.0 vor 0.9.4 (numerisch, nicht lexikalisch)", () => {
  // Unit-Ebene: die reine Auflösungsfunktion.
  assert.equal(pickNewestVersion(["0.9.4", "0.10.0"]), "0.10.0");
  assert.equal(pickNewestVersion(["0.10.0", "0.9.4"]), "0.10.0");
  assert.equal(pickNewestVersion(["0.8.10", "0.8.9", "0.8.3"]), "0.8.10");
  assert.equal(pickNewestVersion(["nicht-semver", "auch-nicht"]), null);

  // End-to-End: eine echte Fake-Cache-Wurzel mit zwei funktionsfähigen
  // Versionsverzeichnissen (beide eine Kopie des echten Moduls, nur die
  // Verzeichnisnamen unterscheiden sich), damit die Auflösung selbst,
  // nicht die Modul-Funktionalität, geprüft wird.
  const realRoot = cacheRoot(os.homedir());
  const realResolved = resolveReadmeDeltaModule(realRoot);
  assert.ok(realResolved.modulePath, "dieser Test braucht ein installiertes Agentheim-Plugin auf der Testmaschine");

  const fakeHome = mkdtempSync(path.join(os.tmpdir(), "readme-delta-check-fakehome-"));
  const fakeRoot = cacheRoot(fakeHome);
  for (const v of ["0.9.4", "0.10.0"]) {
    const libDir = path.join(fakeRoot, v, "lib");
    mkdirSync(libDir, { recursive: true });
    cpSync(realResolved.modulePath, path.join(libDir, "readme-delta.mjs"));
  }

  const dir = makeFixtureRepo();
  try {
    assert.equal(resolveReadmeDeltaModule(fakeRoot).version, "0.10.0");

    const res = runGate({
      cwd: dir,
      homedir: fakeHome,
      delta: [
        {
          document: "README.md",
          section: "Sichten",
          ops: [{ op: "append", body: "- **Neu:** x." }],
        },
      ],
    });
    assert.equal(res.status, 0);
    assert.match(res.stdout, /^Plugin-Version: 0\.10\.0/);
  } finally {
    rmSync(dir, { recursive: true, force: true });
    rmSync(fakeHome, { recursive: true, force: true });
  }
});

// ---------------------------------------------------------------------------
// T10: ein missgebildeter Op darf nie unabgefangen an applyReadmeDelta()
// durchgereicht werden (Verifier-Fund, Iteration 1 → 2). lib/readme-delta.mjs
// wirft in allen drei Fällen (unbekannte op.op, fehlendes body, fehlendes
// anchor/expected bei replace); ohne Absicherung wäre das ein Exit 1 mit
// Stack-Trace statt des benannten Exit 2. Drei Fälle, weil jeder einen
// anderen Zweig von validateOpShape() trifft: unbekannte op.op, fehlendes
// body bei append, fehlendes body/anchor/expected bei replace.
// ---------------------------------------------------------------------------
test("T10a: unbekannte op.op ergibt Exit 2, nicht Exit 1 mit Stack-Trace", () => {
  const dir = makeFixtureRepo();
  try {
    const res = runGate({
      cwd: dir,
      delta: [{ document: "README.md", section: "Sichten", ops: [{ op: "bogus", body: "- **Neu:** x." }] }],
    });
    assert.equal(res.status, 2);
    assert.match(res.stderr, /Grund:/);
    assert.match(res.stderr, /unbekannte Op "bogus"/);
    assert.doesNotMatch(res.stderr, /at applyReadmeDelta/);
    assert.equal(res.stdout, "");
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('T10b: append ohne "body" ergibt Exit 2, nicht Exit 1 mit Stack-Trace', () => {
  const dir = makeFixtureRepo();
  try {
    const res = runGate({
      cwd: dir,
      delta: [{ document: "README.md", section: "Sichten", ops: [{ op: "append" }] }],
    });
    assert.equal(res.status, 2);
    assert.match(res.stderr, /Grund:/);
    assert.match(res.stderr, /"body"/);
    assert.equal(res.stdout, "");
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('T10c: replace ohne "body"/"expected" ergibt Exit 2, nicht Exit 1 mit Stack-Trace', () => {
  const dir = makeFixtureRepo();
  try {
    const res = runGate({
      cwd: dir,
      delta: [{ document: "README.md", section: "Sichten", ops: [{ op: "replace", anchor: "Foo:" }] }],
    });
    assert.equal(res.status, 2);
    assert.match(res.stderr, /Grund:/);
    assert.match(res.stderr, /"body"/);
    assert.equal(res.stdout, "");
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

// ---------------------------------------------------------------------------
// Ergänzend: ein paar reine Helfer-Tests gegen die exportierten Bausteine,
// unabhängig vom CLI-Aufruf (schneller, präziser für Grenzfälle).
// ---------------------------------------------------------------------------

test("cacheRoot leitet sich rein aus dem Homedir ab", () => {
  const root = cacheRoot("/home/roman");
  assert.equal(root, path.join("/home/roman", ".claude", "plugins", "cache", "agentheim", "agentheim"));
});

test("resolveReadmeDeltaModule liefert null mit Diagnose, wenn kein Versionsverzeichnis das Modul enthält", () => {
  const dir = mkdtempSync(path.join(os.tmpdir(), "readme-delta-check-halfwritten-"));
  try {
    mkdirSync(path.join(dir, "0.5.0", "lib"), { recursive: true }); // kein readme-delta.mjs drin
    mkdirSync(path.join(dir, "nicht-semver"), { recursive: true });
    const result = resolveReadmeDeltaModule(dir);
    assert.equal(result.modulePath, null);
    assert.deepEqual(result.searchedVersions, ["0.5.0"]);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test("findSectionRange findet einen Abschnitt namentlich und grenzt ihn am nächsten Header ab", () => {
  const lines = DEMO_README.split("\n");
  const range = findSectionRange(lines, "BacktickEreignisse");
  assert.ok(range);
  assert.ok(lines.slice(range.start, range.end).some((l) => l.includes("GammaEvent")));
  assert.ok(!lines.slice(range.start, range.end).some((l) => l.startsWith("## ")));
});

test("evaluateOp: noop-already ist immer ok, unabhängig von Op-Art", () => {
  const result = evaluateOp({
    op: { op: "append", body: "- **Foo:** macht foo." },
    disposition: "noop-already",
    section: "Sichten",
    linesBefore: ["## Sichten", "- **Foo:** macht foo."],
    rangeBefore: { start: 1, end: 2 },
    linesAfter: ["## Sichten", "- **Foo:** macht foo."],
  });
  assert.deepEqual(result, { ok: true });
});

test("evaluateOp: appended-fallback wird als Prüfung 2 mit vorhandenen Überschriften abgelehnt", () => {
  const linesBefore = ["## Eins", "- **A:** a.", "## Zwei", "- **B:** b."];
  const result = evaluateOp({
    op: { op: "append", body: "- **C:** c." },
    disposition: "appended-fallback",
    section: "Drei",
    linesBefore,
    rangeBefore: null,
    linesAfter: [...linesBefore, "- **C:** c."],
  });
  assert.equal(result.ok, false);
  assert.equal(result.check, 2);
  assert.match(result.reason, /Eins/);
  assert.match(result.reason, /Zwei/);
});

if (existsSync(REPO_ROOT)) {
  test("das Gate-Skript selbst existiert unter scripts/readme-delta-check.mjs", () => {
    assert.ok(existsSync(SCRIPT));
  });
}

// ---------------------------------------------------------------------------
// Prüfung 7 (alter Wortlaut bleibt stehen) und Liste "ganz nachlesen"
// (infrastructure-ewasy). Erfundene README, angelehnt an ledger-ay81j.
// ---------------------------------------------------------------------------
const STALE_README = `# demo

## Ubiquitous language
- **Sendefehler**: der offene Fehlschlag beim Senden, mit dem \`fester_schluessel\`
  der Notiz und dem Hinweis „geht beim nächsten Lauf mit“.
- **Sperre**: hält Schreiber auseinander, nutzt den \`fester_schluessel\` als Marke.
- **Häufig:** nennt \`oft_term\`, \`oft_term\` und \`oft_term\`.
- **Ruhig:** sagt, die Notiz geht beim nächsten
  Lauf mit, ohne Hast.

## Key commands
- *NotizErneutSenden*: ruft \`resendNote\` auf, trägt die Notiz einen Schlüssel, geht er mit.
- *NotizLesen*: liest eine Notiz.
- \`archiveNote\`: legt die Notiz ab.

## Ereignisse
- \`NoteSendFailed\`: Senden gescheitert, Grund in \`reason_text\`.
`;

const SENDEFEHLER_EXPECTED =
  "- **Sendefehler**: der offene Fehlschlag beim Senden, mit dem `fester_schluessel`\n  der Notiz und dem Hinweis „geht beim nächsten Lauf mit“.";

function sendefehlerDelta(body, extraOps = []) {
  return [
    {
      document: "README.md",
      section: "Ubiquitous language",
      ops: [{ op: "replace", anchor: "Sendefehler", expected: SENDEFEHLER_EXPECTED, body }, ...extraOps],
    },
  ];
}

function withStaleRepo(fn, readme = STALE_README) {
  const dir = makeFixtureRepo("demo", readme);
  try {
    return fn(dir);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
}

test("P7a: seltener Backtick-Begriff bleibt in anderem Bullet stehen, Exit 1 mit Begriff und Zeile (ledger-ay81j Iteration 1)", () =>
  withStaleRepo((dir) => {
    const res = runGate({
      cwd: dir,
      delta: sendefehlerDelta("- **Sendefehler**: der offene Fehlschlag beim Senden, ohne Schlüssel, „geht beim nächsten Lauf mit“."),
    });
    assert.equal(res.status, 1, res.stderr);
    assert.match(res.stderr, /alter Wortlaut bleibt stehen/);
    assert.match(res.stderr, /`fester_schluessel` aus replace "Sendefehler" in "Ubiquitous language"/);
    // Bullet **Sperre** liegt nach dem Anwenden in Zeile 5.
    assert.match(res.stderr, /Zeile 5\b/);
  }));

test("P7a Gegenfall: derselbe Begriff steht im body eines Ops, Exit 0", () =>
  withStaleRepo((dir) => {
    const res = runGate({
      cwd: dir,
      delta: sendefehlerDelta(
        "- **Sendefehler**: der offene Fehlschlag beim Senden, mit neuem Schlüssel statt `fester_schluessel`, „geht beim nächsten Lauf mit“."
      ),
    });
    assert.equal(res.status, 0, res.stderr);
    assert.doesNotMatch(res.stderr, /alter Wortlaut/);
  }));

test("P7a Gegenfall: der Begriff steht nur im body eines anderen Ops in einem anderen Abschnitt, Exit 0", () =>
  withStaleRepo((dir) => {
    const res = runGate({
      cwd: dir,
      delta: [
        ...sendefehlerDelta("- **Sendefehler**: der offene Fehlschlag beim Senden, ohne Schlüssel, „geht beim nächsten Lauf mit“."),
        {
          document: "README.md",
          section: "Key commands",
          ops: [{ op: "append", body: "- *NotizSperren*: setzt die Sperre über `fester_schluessel`." }],
        },
      ],
    });
    assert.equal(res.status, 0, res.stderr);
    assert.doesNotMatch(res.stderr, /alter Wortlaut/);
  }));

test("P7b: „…“-Satz aus expected bleibt über einen Zeilenumbruch hinweg stehen, Exit 1", () =>
  withStaleRepo((dir) => {
    const res = runGate({
      cwd: dir,
      delta: sendefehlerDelta("- **Sendefehler**: der offene Fehlschlag beim Senden, mit dem `fester_schluessel`, wartet auf Roman."),
    });
    assert.equal(res.status, 1, res.stderr);
    assert.match(res.stderr, /„geht beim nächsten Lauf mit“ aus replace "Sendefehler"/);
    // **Ruhig:** beginnt nach dem Anwenden in Zeile 7, der Satz läuft in Zeile 8 weiter.
    assert.match(res.stderr, /„geht beim nächsten Lauf mit“[^\n]*Zeile 7\b/);
  }));

test("P7b Gegenfall: der Satz steht nirgends mehr, Exit 0", () =>
  withStaleRepo(
    (dir) => {
      const res = runGate({
        cwd: dir,
        delta: sendefehlerDelta("- **Sendefehler**: der offene Fehlschlag beim Senden, mit dem `fester_schluessel`, wartet auf Roman."),
      });
      assert.equal(res.status, 0, res.stderr);
    },
    STALE_README.replace("sagt, die Notiz geht beim nächsten\n  Lauf mit, ohne Hast.", "sagt nichts.")
  ));

// Häufiger Begriff, in KEINEM body: nur die Seltenheitsschwelle (RARE_MAX) hält
// ihn aus Prüfung 7 und aus der Liste "ganz nachlesen" heraus.
const FREQUENT_README = STALE_README.replace("Lauf mit, ohne Hast.", "Lauf mit, ohne Hast.\n  `oft_term` bleibt.").replace(
  "- *NotizLesen*: liest eine Notiz.",
  "- *NotizLesen*: liest eine Notiz über `oft_term`."
);
const RUHIG_REPLACE = {
  document: "README.md",
  section: "Ubiquitous language",
  ops: [
    {
      op: "replace",
      anchor: "Ruhig:",
      expected: "- **Ruhig:** sagt, die Notiz geht beim nächsten\n  Lauf mit, ohne Hast.\n  `oft_term` bleibt.",
      body: "- **Ruhig:** sagt nichts.",
    },
  ],
};

test("P7c: häufiger Begriff (mehr als dreimal nach dem Anwenden, in keinem body) ergibt keinen Treffer", () =>
  withStaleRepo((dir) => {
    // Nach dem Anwenden: dreimal in **Häufig:**, einmal in *NotizLesen*, also viermal.
    const res = runGate({ cwd: dir, delta: [RUHIG_REPLACE] });
    assert.equal(res.status, 0, res.stderr);
    assert.doesNotMatch(res.stderr, /oft_term/);
  }, FREQUENT_README));

test("P8c: häufiger gemeinsamer Begriff setzt keinen Eintrag in die Liste „ganz nachlesen“", () =>
  withStaleRepo((dir) => {
    const res = runGate({ cwd: dir, delta: [RUHIG_REPLACE] });
    assert.equal(res.status, 0, res.stderr);
    assert.match(res.stdout, /Ganz nachlesen: keine Einträge/);
    assert.doesNotMatch(res.stdout, /NotizLesen/);
  }, FREQUENT_README));

test("P7c Gegenfall: derselbe Begriff ist bei höchstens drei Vorkommen selten und ergibt einen Treffer", () =>
  withStaleRepo((dir) => {
    const res = runGate({
      cwd: dir,
      delta: [
        {
          document: "README.md",
          section: "Ubiquitous language",
          ops: [
            {
              op: "replace",
              anchor: "Ruhig:",
              expected: "- **Ruhig:** sagt, die Notiz geht beim nächsten\n  Lauf mit, ohne Hast.\n  `oft_term` bleibt.",
              body: "- **Ruhig:** sagt nichts.",
            },
          ],
        },
      ],
    });
    // **Häufig:** steht nach dem Anwenden in Zeile 7, dort nur noch drei `oft_term`.
    assert.equal(res.status, 1, res.stderr);
    assert.match(res.stderr, /`oft_term` aus replace "Ruhig:"[^\n]*Zeile 7\b/);
  }, STALE_README.replace("Lauf mit, ohne Hast.", "Lauf mit, ohne Hast.\n  `oft_term` bleibt.")));

test("P7d: --keep nimmt genau den Treffer aus und wird ausgegeben", () =>
  withStaleRepo((dir) => {
    const res = runGate({
      cwd: dir,
      delta: sendefehlerDelta("- **Sendefehler**: der offene Fehlschlag beim Senden, ohne Schlüssel."),
      extraArgs: ["--keep", "fester_schluessel"],
    });
    // Der Satz bleibt Treffer, nur der Begriff ist ausgenommen.
    assert.equal(res.status, 1, res.stderr);
    assert.doesNotMatch(res.stderr, /fester_schluessel/);
    assert.match(res.stderr, /„geht beim nächsten Lauf mit“/);
    assert.match(res.stdout, /--keep genutzt: "fester_schluessel"/);

    const both = runGate({
      cwd: dir,
      delta: sendefehlerDelta("- **Sendefehler**: der offene Fehlschlag beim Senden, ohne Schlüssel."),
      extraArgs: ["--keep", "`fester_schluessel`", "--keep", "„geht beim nächsten Lauf mit“"],
    });
    assert.equal(both.status, 0, both.stderr);
    assert.match(both.stdout, /--keep genutzt: "geht beim nächsten Lauf mit"/);
  }));

test("P7d Gegenfall: --keep ohne Treffer ergibt Exit 2", () =>
  withStaleRepo((dir) => {
    const res = runGate({
      cwd: dir,
      delta: sendefehlerDelta(
        "- **Sendefehler**: der offene Fehlschlag beim Senden, mit dem `fester_schluessel`, „geht beim nächsten Lauf mit“."
      ),
      extraArgs: ["--keep", "gibt_es_nicht"],
    });
    assert.equal(res.status, 2);
    assert.match(res.stderr, /--keep ohne Treffer[^\n]*gibt_es_nicht/);
  }));

test("P8: Key command mit gemeinsamem seltenen Befehl landet in der Liste, Exit-Code unverändert (ledger-ay81j Iteration 2)", () =>
  withStaleRepo((dir) => {
    const res = runGate({
      cwd: dir,
      delta: sendefehlerDelta(
        "- **Sendefehler**: der offene Fehlschlag beim Senden, mit dem `fester_schluessel`, „geht beim nächsten Lauf mit“.\n  Erneut senden über `resendNote`; Grund steht in `reason_text`."
      ),
    });
    assert.equal(res.status, 0, res.stderr);
    assert.match(res.stdout, /Ganz nachlesen/);
    // Nach dem Anwenden (ein Zeile mehr im Sendefehler-Bullet): Key command in Zeile 12, Ereignis in Zeile 17.
    assert.match(res.stdout, /README\.md:12 ## Key commands: NotizErneutSenden \(gemeinsam: `resendNote`\)/);
    assert.match(res.stdout, /README\.md:17 ## Ereignisse: NoteSendFailed \(gemeinsam: `reason_text`\)/);
    assert.doesNotMatch(res.stdout, /NotizLesen|archiveNote/);
  }));

test("P8 Gegenfall: ohne gemeinsamen seltenen Begriff bleibt die Liste leer", () =>
  withStaleRepo((dir) => {
    const res = runGate({
      cwd: dir,
      delta: sendefehlerDelta(
        "- **Sendefehler**: der offene Fehlschlag beim Senden, mit dem `fester_schluessel`, „geht beim nächsten Lauf mit“."
      ),
    });
    assert.equal(res.status, 0, res.stderr);
    assert.match(res.stdout, /Ganz nachlesen: keine Einträge/);
    assert.doesNotMatch(res.stdout, /NotizErneutSenden/);
  }));

// Auf einer Kopie: Der Bestand unter .agentheim/ folgt dem Code erst beim Integrieren, Prüfung 9 darf
// diesen Test in einem Worktree nicht rot machen.
test("P9: echte ledger-README mit leerem Delta ergibt Exit 0 ohne Einträge in der Liste", () => {
  const readme = readFileSync(
    path.join(REPO_ROOT, ".agentheim", "knowledge", "contexts", "ledger", "README.md"),
    "utf8"
  );
  withLedgerRepo((dir) => {
    const res = runGate({ cwd: dir, bc: "ledger", delta: [] });
    assert.equal(res.status, 0, res.stderr);
    assert.match(res.stdout, /Ganz nachlesen: keine Einträge/);
  }, readme);
});

test("collapsedWithLines führt einen Treffer über einen Zeilenumbruch auf seine Startzeile zurück", () => {
  const c = collapsedWithLines("eins\nzwei drei\n  vier fünf\n");
  assert.equal(c.text, "eins zwei drei vier fünf");
  assert.deepEqual(occurrenceLines(c, "drei vier"), [2]);
  assert.deepEqual(occurrenceLines(c, "fünf"), [3]);
});

// Liste "ganz nachlesen" unter ## Key events und über das expected eines replace.
const KEY_EVENTS_README =
  STALE_README +
  "\n## Key events\n- *NoteLocked*: Sperre gesetzt, Halter in `lock_owner`.\n- *NoteKeyed*: Schlüssel vergeben, siehe `fester_schluessel`.\n";

test("P8d: Eintrag unter ## Key events mit gemeinsamem seltenen Begriff aus dem body landet in der Liste", () =>
  withStaleRepo((dir) => {
    const res = runGate({
      cwd: dir,
      delta: sendefehlerDelta(
        "- **Sendefehler**: der offene Fehlschlag beim Senden, mit dem `fester_schluessel`, „geht beim nächsten Lauf mit“.\n  Halter steht in `lock_owner`."
      ),
    });
    assert.equal(res.status, 0, res.stderr);
    assert.match(res.stdout, /README\.md:\d+ ## Key events: NoteLocked \(gemeinsam: `lock_owner`\)/);
  }, KEY_EVENTS_README));

test("P8e: Eintrag, der einen seltenen Begriff nur mit dem expected eines replace teilt, landet in der Liste", () =>
  withStaleRepo((dir) => {
    const res = runGate({
      cwd: dir,
      delta: sendefehlerDelta("- **Sendefehler**: der offene Fehlschlag beim Senden, ohne Schlüssel, „geht beim nächsten Lauf mit“."),
    });
    // Prüfung 7 schlägt wegen `fester_schluessel` an, die Liste erscheint trotzdem.
    assert.equal(res.status, 1, res.stderr);
    assert.match(res.stdout, /README\.md:\d+ ## Key events: NoteKeyed \(gemeinsam: `fester_schluessel`\)/);
    assert.doesNotMatch(res.stdout, /NoteLocked/);
  }, KEY_EVENTS_README));

// ---------------------------------------------------------------------------
// Handänderungen (--hand) und Prüfung 8 „nicht angeschlossen“
// (infrastructure-w7x9j). Gegenprobe: ledger-s2f8v, Iteration 1 fiel beim
// Verifier durch, weil die Handänderung **Übertrag (Paar)** einen nicht
// angeschlossenen Weg als heutiges Verhalten beschrieb. Fixtures sind gekürzte
// Auszüge der ledger-README vor ledger-s2f8v, des Deltas und der ALT/NEU-Paare.
// ---------------------------------------------------------------------------
const UNWIRED_FIXTURES = path.join(__dirname, "fixtures", "readme-delta-unwired");
const unwiredFixture = (name) => readFileSync(path.join(UNWIRED_FIXTURES, name), "utf8");
const BC_NAMES = ["ledger", "banking-import", "infrastructure"];

/** Fixture-Repo mit der gekürzten ledger-README; schreibt die Hand-Datei daneben. */
function withLedgerRepo(fn, readme = unwiredFixture("README.md")) {
  const dir = makeFixtureRepo("ledger", readme);
  try {
    return fn(dir);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
}

function runLedgerGate(dir, { delta = JSON.parse(unwiredFixture("delta.json")), hand, extraArgs = [] } = {}) {
  const args = [...extraArgs];
  if (hand !== undefined) {
    const handPath = path.join(dir, "hand.md");
    writeFileSync(handPath, hand, "utf8");
    writeFileSync(path.join(dir, "src", "Hand.fs"), hand, "utf8");
    args.push("--hand", handPath);
  }
  return runGate({ cwd: dir, bc: "ledger", delta, extraArgs: args });
}

// Gegenprobe ledger-s2f8v Iteration 1: die Handänderung **Übertrag (Paar)** beschreibt den
// nicht angeschlossenen Weg als heutiges Verhalten.
test("Handänderungen: der erste Stand der Gegenprobe ergibt Exit 1 und nennt nur den Satz aus Übertrag (Paar) mit gekürztem ALT", () =>
  withLedgerRepo((dir) => {
    const res = runLedgerGate(dir, { hand: unwiredFixture("hand-iter1.md") });
    assert.equal(res.status, 1, res.stderr);
    assert.match(res.stderr, /nicht angeschlossen/);
    assert.match(res.stderr, /„die Gegenbuchung einer Split-Zeile gehört nicht dazu, sie folgt ohne YNAB-Ziel der Aufteilung/);
    // Das ALT ist länger als 80 Zeichen und endet in der Meldung mit dem Kürzungszeichen.
    assert.match(res.stderr, /zu ALT „die Gegenbuchung einer Split-Zeile gehört nicht dazu, Übertragszeilen[^“\n]*…“\)/);
    // Nur dieser eine Satz fällt auf.
    assert.equal((res.stderr.match(/^ {2}„/gm) || []).length, 1, res.stderr);
  }));

// Gegenprobe ledger-s2f8v Iteration 2. Die Fixture-README führt `amountTransferUnlinkedReason`
// zusätzlich unter **Betrag eines Übertrags**: wäre ein ALT Quelle für Prüfung 7, fiele dieser Lauf durch.
test("Handänderungen: der zweite Stand der Gegenprobe ergibt Exit 0, ein Begriff aus einem ALT darf anderswo stehen bleiben", () =>
  withLedgerRepo((dir) => {
    const res = runLedgerGate(dir, { hand: unwiredFixture("hand-iter2.md") });
    assert.equal(res.status, 0, res.stderr);
    assert.match(res.stdout, /Handänderungen: 3 Paare angewendet/);
  }));

test("Handänderungen: ein ALT, das nach dem Delta null- oder zweimal in der README steht, ergibt Exit 1 mit beiden ALTs", () =>
  withLedgerRepo((dir) => {
    // `splitTransferWithoutYnabReason` steht in **Andere Seite nachführen** und in *KategorieÄndern*.
    const hand =
      "- ALT: ein Satz, den es nirgends gibt.\n  NEU: ein neuer Satz.\n" +
      "- ALT: mit `splitTransferWithoutYnabReason`\n  NEU: mit `splitCounterpartTransferReason`\n";
    const res = runLedgerGate(dir, { hand });
    assert.equal(res.status, 1, res.stderr);
    assert.match(res.stderr, /„ein Satz, den es nirgends gibt\.“ steht 0-mal/);
    assert.match(res.stderr, /„mit `splitTransferWithoutYnabReason`“ steht 2-mal/);
  }));

test("Handänderungen: ein ALT, das erst der body des Deltas in die README bringt, ergibt Exit 0", () =>
  withLedgerRepo((dir) => {
    // Steht vor dem Delta nirgends, danach einmal im angehängten body.
    const hand = "- ALT: Memo der Zeile, ohne Zeilen-Memo das der Buchung\n  NEU: Memo der Zeile, sonst das der Buchung\n";
    const res = runLedgerGate(dir, { hand });
    assert.equal(res.status, 0, res.stderr);
    assert.match(res.stdout, /Handänderungen: 1 Paare angewendet/);
  }));

test("Prüfung 8: ohne „ohne Aufrufer in der Produktion“ und ohne --unwired greift sie nicht", () =>
  withLedgerRepo((dir) => {
    const delta = JSON.parse(unwiredFixture("delta.json"));
    for (const op of delta[0].ops) op.body = op.body.replace(/ohne Aufrufer in der Produktion/g, "angeschlossen");
    const hand = unwiredFixture("hand-iter1.md").replace(/ohne Aufrufer in der Produktion/g, "angeschlossen");
    const res = runLedgerGate(dir, { delta, hand });
    assert.equal(res.status, 0, res.stderr);
    assert.doesNotMatch(res.stderr, /nicht angeschlossen/);
  }));

test("Prüfung 8: --unwired schaltet sie auch ohne Hinweis im Delta ein", () =>
  withLedgerRepo((dir) => {
    const delta = JSON.parse(unwiredFixture("delta.json"));
    for (const op of delta[0].ops) op.body = op.body.replace(/ohne Aufrufer in der Produktion/g, "angeschlossen");
    const res = runLedgerGate(dir, { delta, extraArgs: ["--unwired", "ledger-s2f8v"] });
    assert.equal(res.status, 1, res.stderr);
    assert.match(res.stderr, /nicht angeschlossen/);
    assert.match(res.stderr, /\(body von replace "Split-Zeilen-Übertrag"/);
  }));

test("Prüfung 8: ein NEU mit „ohne Aufrufer in der Produktion“ schaltet sie auch ein, wenn kein body den Satz trägt", () =>
  withLedgerRepo((dir) => {
    // Die bodies sagen nur „ohne Aufrufer“; den Auslöser liefern die NEU-Texte von hand-iter1.md.
    const delta = JSON.parse(unwiredFixture("delta.json"));
    for (const op of delta[0].ops) op.body = op.body.replace(/ohne Aufrufer in der Produktion/g, "ohne Aufrufer");
    const res = runLedgerGate(dir, { delta, hand: unwiredFixture("hand-iter1.md") });
    assert.equal(res.status, 1, res.stderr);
    assert.match(res.stderr, /„die Gegenbuchung einer Split-Zeile gehört nicht dazu, sie folgt ohne YNAB-Ziel der Aufteilung/);
    assert.equal((res.stderr.match(/^ {2}„/gm) || []).length, 1, res.stderr);
  }));

test("Prüfung 7 und Prüfung 8 melden beide, bevor das Gate mit Exit 1 endet", () => {
  // Der body von **Split-Zeilen-Übertrag** verliert `transfer_transaction_id`, **Fremd-Id** führt ihn weiter.
  const readme =
    unwiredFixture("README.md") + "\n## Key events\n- *Fremd-Id*: YNAB liefert sie als `transfer_transaction_id`.\n";
  return withLedgerRepo((dir) => {
    const delta = JSON.parse(unwiredFixture("delta.json"));
    delta[0].ops[0].body = delta[0].ops[0].body.replace(" (`transfer_transaction_id` der Zeile)", "");
    const res = runLedgerGate(dir, { delta, hand: unwiredFixture("hand-iter1.md") });
    assert.equal(res.status, 1, res.stderr);
    assert.match(res.stderr, /Prüfung 7 \(alter Wortlaut bleibt stehen\) verletzt:\n {2}`transfer_transaction_id`/);
    assert.match(res.stderr, /Prüfung 8 \(nicht angeschlossen\) verletzt/);
  }, readme);
});

test("Handänderungen: ein ALT ohne direkt folgendes NEU ergibt Exit 2", () =>
  withLedgerRepo((dir) => {
    const hand = "- ALT: die Gegenbuchung einer Split-Zeile gehört nicht dazu\n\n  NEU: zu spät\n";
    const res = runLedgerGate(dir, { hand });
    assert.equal(res.status, 2, res.stderr);
    assert.match(res.stderr, /ALT ohne folgende Zeile/);
  }));

test("Prüfung 7: ein Begriff, der in einem NEU steht, gilt nicht als stehengeblieben", () =>
  withStaleRepo((dir) => {
    // Das Delta nimmt `fester_schluessel` aus **Sendefehler**; **Sperre** behält ihn, per Hand nur umformuliert.
    const hand = path.join(dir, "hand.md");
    writeFileSync(
      hand,
      "- ALT: hält Schreiber auseinander, nutzt\n  NEU: trennt Schreiber, nutzt weiter\n",
      "utf8"
    );
    const delta = sendefehlerDelta("- **Sendefehler**: der offene Fehlschlag beim Senden, ohne Schlüssel, „geht beim nächsten Lauf mit“.");
    assert.equal(runGate({ cwd: dir, delta, extraArgs: ["--hand", hand] }).status, 1);
    writeFileSync(hand, "- ALT: hält Schreiber auseinander, nutzt\n  NEU: trennt Schreiber über `fester_schluessel`, nutzt\n", "utf8");
    const res = runGate({ cwd: dir, delta, extraArgs: ["--hand", hand] });
    assert.equal(res.status, 0, res.stderr);
  }));

test("Prüfung 7 läuft auf dem Stand nach den Handänderungen: eine per Hand nachgezogene Fundstelle ist kein Treffer", () =>
  withStaleRepo((dir) => {
    // Das Delta nimmt `fester_schluessel` aus **Sendefehler**; **Sperre** führt ihn noch.
    const delta = sendefehlerDelta("- **Sendefehler**: der offene Fehlschlag beim Senden, ohne Schlüssel, „geht beim nächsten Lauf mit“.");
    assert.equal(runGate({ cwd: dir, delta }).status, 1);
    const hand = path.join(dir, "hand.md");
    writeFileSync(hand, "- ALT: nutzt den `fester_schluessel` als Marke.\n  NEU: nutzt eine eigene Marke.\n", "utf8");
    const res = runGate({ cwd: dir, delta, extraArgs: ["--hand", hand] });
    assert.equal(res.status, 0, res.stderr);
  }));

test("Prüfung 8: --keep-sentence nimmt einen begründeten Satz aus, ein --keep-sentence ohne Treffer ist Exit 2", () =>
  withLedgerRepo((dir) => {
    const hand = unwiredFixture("hand-iter1.md");
    const ok = runLedgerGate(dir, { hand, extraArgs: ["--keep-sentence", "die Gegenbuchung einer Split-Zeile"] });
    assert.equal(ok.status, 0, ok.stderr);
    assert.match(ok.stdout, /--keep-sentence genutzt: "die Gegenbuchung einer Split-Zeile"/);
    const dead = runLedgerGate(dir, { hand, extraArgs: ["--keep-sentence", "Ein Satz, den es nicht gibt"] });
    assert.equal(dead.status, 2, dead.stderr);
    assert.match(dead.stderr, /--keep-sentence ohne Treffer in Prüfung 8: "Ein Satz, den es nicht gibt"/);
  }));

test("ohne --hand bleibt ein bestehender Aufruf mit Hinweis im Delta bei Exit 0", () =>
  withLedgerRepo((dir) => {
    const res = runLedgerGate(dir);
    assert.equal(res.status, 0, res.stderr);
    assert.doesNotMatch(res.stdout, /Handänderungen/);
  }));

test("parseHandPairs liest ALT und NEU mit beliebigen führenden Leerzeichen aus einem RESULT-Block", () => {
  const text = "RESULT: SUCCESS\n```\n## Outcome\n  - ALT: alt eins\nNEU: neu eins\n- ALT: alt zwei\n      NEU: neu zwei\n```\n";
  const { pairs, error } = parseHandPairs(text);
  assert.equal(error, null);
  assert.deepEqual(
    pairs.map((p) => [p.alt, p.neu]),
    [
      ["alt eins", "neu eins"],
      ["alt zwei", "neu zwei"],
    ]
  );
});

test("parseHandPairs meldet ein ALT, dem nicht direkt ein NEU folgt", () => {
  assert.match(parseHandPairs("- ALT: a\n- ALT: b\n  NEU: c\n").error, /ALT ohne folgende Zeile .*„a“/);
  assert.match(parseHandPairs("- ALT: am Ende").error, /„am Ende“/);
});

test("applyHandPairs ersetzt über Zeilenumbrüche hinweg und meldet null- oder zweimal vorkommende ALTs", () => {
  const content = "- **A**: eins zwei\n  drei vier.\n- **B**: fünf.\n- **C**: fünf.\n";
  const ok = applyHandPairs(content, [{ alt: "zwei drei", neu: "ZWEI-DREI", line: 1 }]);
  assert.deepEqual(ok.errors, []);
  assert.equal(ok.content, "- **A**: eins ZWEI-DREI vier.\n- **B**: fünf.\n- **C**: fünf.\n");
  const bad = applyHandPairs(content, [
    { alt: "fünf.", neu: "x", line: 1 },
    { alt: "sechs", neu: "y", line: 3 },
  ]);
  assert.deepEqual(
    bad.errors.map((e) => [e.alt, e.count]),
    [
      ["fünf.", 2],
      ["sechs", 0],
    ]
  );
  assert.equal(bad.content, content);
});

test("splitSentences trennt an „. “ und „; “, nie in Klammern oder in „…“, und am Textende", () => {
  assert.deepEqual(splitSentences("Erst a (x; y. z) b. Dann „c. d“ e; zuletzt f"), [
    "Erst a (x; y. z) b.",
    "Dann „c. d“ e;",
    "zuletzt f",
  ]);
  assert.deepEqual(splitSentences("ohne Trenner.Kein Leerzeichen"), ["ohne Trenner.Kein Leerzeichen"]);
});

test("findUnwiredSentences leitet die Task-Ids aus Sätzen mit „ohne Aufrufer in der Produktion“ ab", () => {
  const texts = [
    { text: "Neu gebaut (ledger-s2f8v, ohne Aufrufer in der Produktion bis X). Alt bleibt (ledger-g6x1m).", source: { kind: "body", anchor: "A", section: "S" } },
    { text: "Folgt der Aufteilung (ledger-s2f8v).", source: { kind: "neu", alt: "folgt mit ledger-s2f8v." } },
  ];
  const r = findUnwiredSentences({ texts, bcNames: BC_NAMES });
  assert.equal(r.active, true);
  assert.deepEqual(r.taskIds, ["ledger-s2f8v"]);
  assert.deepEqual(r.hits.map((h) => h.sentence), ["Folgt der Aufteilung (ledger-s2f8v)."]);
  assert.equal(r.hits[0].source.alt, "folgt mit ledger-s2f8v.");
});

test("findUnwiredSentences greift ohne Hinweis und ohne --unwired nicht, mit --unwired auch ohne Hinweis", () => {
  const texts = [{ text: "Folgt der Aufteilung (ledger-s2f8v).", source: { kind: "neu", alt: "a" } }];
  assert.deepEqual(findUnwiredSentences({ texts, bcNames: BC_NAMES }), { active: false, taskIds: [], hits: [], usedKeeps: [] });
  const r = findUnwiredSentences({ texts, unwired: ["ledger-s2f8v"], bcNames: BC_NAMES });
  assert.equal(r.hits.length, 1);
});

test("findUnwiredSentences: ein Satz mit „ohne Aufrufer“ in Klammern oder per --keep-sentence ausgenommen ist kein Treffer, der Keep-Text wirkt nur am Satzanfang", () => {
  const texts = [
    {
      text:
        "Löscht samt Gruppe (ledger-s2f8v; Ohne Aufrufer bis X). Mit YNAB-Ziel bleibt der Weg (ledger-s2f8v). " +
        "Der Fall „Mit YNAB-Ziel“ zieht nach (ledger-s2f8v).",
      source: { kind: "body" },
    },
  ];
  const r = findUnwiredSentences({ texts, unwired: ["ledger-s2f8v"], keepSentences: ["Mit YNAB-Ziel"], bcNames: BC_NAMES });
  assert.deepEqual(r.hits.map((h) => h.sentence), ["Der Fall „Mit YNAB-Ziel“ zieht nach (ledger-s2f8v)."]);
  assert.deepEqual(r.usedKeeps, ["Mit YNAB-Ziel"]);
});

test("taskIdRegex erkennt Ids nur zu bekannten BC-Namen und nicht als Teil eines längeren Worts", () => {
  const found = (s) => [...s.matchAll(taskIdRegex(BC_NAMES))].map((m) => m[0]);
  assert.deepEqual(found("ledger-s2f8v, banking-import-pf5n2, Order-ID-Abgleich, foo-ledger-abcde, ledger-abcdef"), [
    "ledger-s2f8v",
    "banking-import-pf5n2",
  ]);
});

// ---------------------------------------------------------------------------
// Prüfung 9 (Namen ohne Code, eigene Task-Id nach „erst mit“), infrastructure-h9xj7.
// Gegenprobe ledger-fb961: Die Task löschte einen Bezeichner, den die README
// eines anderen BC noch als heutiges Verhalten beschrieb.
// ---------------------------------------------------------------------------
const NAMES_CODE = "let bookEntryWith port = port\nlet openEntries = []\n";

/** Repo mit den READMEs `readmes` (je BC der Text unter ## Sprache) und `files` (Pfad -> Inhalt). */
function withNamesRepo(readmes, fn, files = { "src/Server/Book.fs": NAMES_CODE }) {
  const dir = mkdtempSync(path.join(os.tmpdir(), "readme-delta-check-names-"));
  const write = (rel, text) => {
    mkdirSync(path.dirname(path.join(dir, rel)), { recursive: true });
    writeFileSync(path.join(dir, rel), text, "utf8");
  };
  try {
    for (const [bc, text] of Object.entries(readmes)) {
      write(`.agentheim/knowledge/contexts/${bc}/README.md`, `# ${bc}\n\n## Sprache\n${text}\n`);
    }
    for (const [rel, text] of Object.entries(files)) write(rel, text);
    return fn(dir, write);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
}

/** Lauf für budgeting, ohne Delta, wenn keins genannt ist. */
function runNames(dir, extraArgs = [], delta = []) {
  const deltaPath = path.join(dir, "delta.json");
  writeFileSync(deltaPath, JSON.stringify(delta), "utf8");
  return spawnSync(process.execPath, [SCRIPT, "--bc", "budgeting", "--delta", deltaPath, ...extraArgs], {
    cwd: dir,
    encoding: "utf8",
  });
}

const LIVE = "- **Liste:** zeigt `openEntries`.";
const DEAD = "- **Liste:** zeigt `openEntries`.\n- **Befehl:** Gebucht wird über\n  `Handlers.bookEntry cmd`. Danach lädt die Seite.";

test("Prüfung 9: ein gelöschter Bezeichner in einer fremden README ergibt Exit 1 mit Datei, Zeile und Satz (ledger-fb961)", () =>
  withNamesRepo({ budgeting: LIVE, ledger: DEAD }, (dir) => {
    const res = runNames(dir);
    assert.equal(res.status, 1, res.stderr);
    assert.match(res.stderr, /Prüfung 9 \(Namen ohne Code\) verletzt/);
    // `bookEntry` gilt als gelöscht, obwohl es `bookEntryWith` gibt.
    assert.match(
      res.stderr,
      /`bookEntry` in \.agentheim\/knowledge\/contexts\/ledger\/README\.md Zeile 6: „- \*\*Befehl:\*\* Gebucht wird über `Handlers\.bookEntry cmd`\.“/
    );
    assert.doesNotMatch(res.stderr, /openEntries/);
  }));

test("Prüfung 9: ein Bezeichner, der noch im Code steht, wird nicht gemeldet", () =>
  withNamesRepo({ budgeting: LIVE, ledger: LIVE }, (dir) => {
    const res = runNames(dir);
    assert.equal(res.status, 0, res.stderr);
  }));

test("Prüfung 9: ein Satz mit Vermerk ergibt Exit 0, der Vermerk gilt nur für seinen Satz", () => {
  const notes = [
    "`bookEntry` ist entfallen.",
    "`bookEntry` gibt es nicht mehr.",
    "`bookEntry` wurde gelöscht.",
    "Bis ledger-ab12c lief das über `bookEntry`.",
    "Bis banking-import-ab12c lief das über `bookEntry`.",
    "Das lief bis zum 14.12.2026 über `bookEntry`.",
    "Das lief bis 2026-12-14 über `bookEntry`.",
    "Das lief bis Dezember 2026 über `bookEntry`.",
  ];
  for (const n of notes) {
    withNamesRepo({ budgeting: LIVE, ledger: `- ${n}`, "banking-import": LIVE }, (dir) => {
      const res = runNames(dir);
      assert.equal(res.status, 0, `${n}: ${res.stderr}`);
    });
  }
  withNamesRepo({ budgeting: LIVE, ledger: "- Der Push ist entfallen. Gebucht wird über `bookEntry`." }, (dir) =>
    assert.equal(runNames(dir).status, 1)
  );
  withNamesRepo({ budgeting: LIVE, ledger: "- Der Push ist entfallen\n- Gebucht wird über `bookEntry`" }, (dir) =>
    assert.equal(runNames(dir).status, 1)
  );
  // „bis“ ohne Datum oder Task ist kein Vermerk.
  withNamesRepo({ budgeting: LIVE, ledger: "- `bookEntry` nimmt bis zu drei Zeilen." }, (dir) =>
    assert.equal(runNames(dir).status, 1)
  );
});

test("Prüfung 9: --keep nimmt den Namen aus, ein --keep ohne Treffer bleibt Exit 2", () =>
  withNamesRepo({ budgeting: LIVE, ledger: DEAD }, (dir) => {
    const res = runNames(dir, ["--keep", "`bookEntry`"]);
    assert.equal(res.status, 0, res.stderr);
    assert.match(res.stdout, /--keep genutzt: "bookEntry"/);
    const dead = runNames(dir, ["--keep", "bookEntry", "--keep", "openEntries"]);
    assert.equal(dead.status, 2);
    assert.match(dead.stderr, /--keep ohne Treffer in Prüfung 7.*"openEntries"/);
  }));

test("Prüfung 9 urteilt über den Stand nach Delta und Handänderungen", () =>
  withNamesRepo({ budgeting: DEAD, ledger: LIVE }, (dir, write) => {
    assert.equal(runNames(dir).status, 1);
    write("hand.md", "- ALT: `Handlers.bookEntry cmd`\n  NEU: `bookEntryWith`\n");
    const hand = runNames(dir, ["--hand", path.join(dir, "hand.md")]);
    assert.equal(hand.status, 0, hand.stderr);
    const delta = [
      {
        document: "README.md",
        section: "Sprache",
        ops: [{ op: "append", body: "- **Neu:** ruft `closeEntry`." }],
      },
    ];
    const res = runNames(dir, ["--hand", path.join(dir, "hand.md")], delta);
    assert.equal(res.status, 1);
    assert.match(res.stderr, /`closeEntry` in .*budgeting\/README\.md/);
  }));

test("Prüfung 9: --also rechnet das Delta oder die Handänderungen eines weiteren BC mit", () =>
  withNamesRepo({ budgeting: LIVE, ledger: DEAD }, (dir, write) => {
    write("hand-ledger.md", "- ALT: `Handlers.bookEntry cmd`\n  NEU: `bookEntryWith`\n");
    const hand = runNames(dir, ["--also", `ledger=${path.join(dir, "hand-ledger.md")}`]);
    assert.equal(hand.status, 0, hand.stderr);

    const op = {
      op: "replace",
      anchor: "Befehl:",
      expected: "- **Befehl:** Gebucht wird über `Handlers.bookEntry cmd`. Danach lädt die Seite.",
      body: "- **Befehl:** Gebucht wird über `bookEntryWith`.",
    };
    write("ledger.json", JSON.stringify([{ document: "README.md", section: "Sprache", ops: [op] }]));
    const delta = runNames(dir, ["--also", `ledger=${path.join(dir, "ledger.json")}`]);
    assert.equal(delta.status, 0, delta.stderr);

    write("ledger.json", JSON.stringify([{ document: "README.md", section: "Sprache", ops: [{ ...op, anchor: "Fehlt" }] }]));
    const stale = runNames(dir, ["--also", `ledger=${path.join(dir, "ledger.json")}`]);
    assert.equal(stale.status, 1);
    assert.match(stale.stderr, /--also ledger/);

    for (const bad of ["ledger", `fremd=${path.join(dir, "ledger.json")}`, "ledger=/gibt/es/nicht.json"]) {
      assert.equal(runNames(dir, ["--also", bad]).status, 2, bad);
    }
  }));

test("Prüfung 9 liest Code in src, scripts, fints-sidecar und vite.config.js, nicht Doku, Abhängigkeiten oder die eigenen Tests", () => {
  const readmes = { budgeting: "- ruft `bookEntry`." };
  for (const rel of ["src/A.fs", "scripts/a.mjs", "fints-sidecar/a.py", "vite.config.js", "src/bookEntry.svg"]) {
    withNamesRepo(readmes, (dir) => assert.equal(runNames(dir).status, 0, rel), { "src/B.fs": "", [rel]: "bookEntry" });
  }
  for (const rel of [
    "src/README.md",
    "src/bin/A.fs",
    "scripts/node_modules/a.js",
    "scripts/readme-delta-check.test.mjs",
    "scripts/fixtures/readme-delta-unwired/delta.json",
    "design/a.js",
  ]) {
    withNamesRepo(readmes, (dir) => assert.equal(runNames(dir).status, 1, rel), { "src/B.fs": "", [rel]: "bookEntry" });
  }
});

test("Prüfung 9 ohne Code-Verzeichnis kann nicht urteilen und ergibt Exit 2", () =>
  withNamesRepo(
    { budgeting: LIVE },
    (dir) => {
      const res = runNames(dir);
      assert.equal(res.status, 2);
      assert.match(res.stderr, /kein Code/);
    },
    {}
  ));

test("Prüfung 9: die eigene Task-Id nach „erst mit“ oder „erst ab“ ergibt Exit 1, eine fremde Exit 0", () => {
  for (const word of ["erst mit", "erst ab"]) {
    withNamesRepo({ budgeting: LIVE, ledger: `- **Liste:** gelesen ${word} budgeting-ab12c.` }, (dir) => {
      const own = runNames(dir, ["--task", "budgeting-ab12c"]);
      assert.equal(own.status, 1);
      assert.match(own.stderr, /Prüfung 9 \(eigene Task-Id\) verletzt/);
      assert.match(own.stderr, /ledger\/README\.md Zeile 4: „- \*\*Liste:\*\* gelesen erst/);
      const other = runNames(dir, ["--task", "budgeting-zz999"]);
      assert.equal(other.status, 0, other.stderr);
      assert.equal(runNames(dir, ["--task", "ab12c"]).status, 2);
    });
  }
});

test("Prüfung 9: ohne --task kommt die eigene Task-Id aus Dateiname, Worktree oder TASK_ID, sonst sagt das Gate, dass sie fehlt", () => {
  const bcNames = ["ledger", "budgeting"];
  const none = { task: null, cwd: "/repo", files: ["/tmp/delta.json"], handText: null, bcNames };
  assert.deepEqual(ownTaskIds(none), []);
  assert.deepEqual(ownTaskIds({ ...none, task: "ledger-ab12c" }), ["ledger-ab12c"]);
  assert.deepEqual(ownTaskIds({ ...none, cwd: "/repo/.worktrees/ledger-ab12c" }), ["ledger-ab12c"]);
  assert.deepEqual(ownTaskIds({ ...none, files: ["/r/ledger-ab12c.delta-budgeting.iter-1.json"] }), ["ledger-ab12c"]);
  assert.deepEqual(ownTaskIds({ ...none, handText: "RESULT: SUCCESS\nTASK_ID: ledger-ab12c\nSUMMARY: ledger-zz999" }), [
    "ledger-ab12c",
  ]);
  withNamesRepo({ budgeting: LIVE }, (dir) => {
    assert.match(runNames(dir).stdout, /eigene Task-Id unbekannt, --task <id> angeben/);
  });
  // Durch das ganze Skript: die Id kommt aus dem Namen der Delta-Datei.
  withNamesRepo({ budgeting: LIVE, ledger: "- **Liste:** gelesen erst mit ledger-ab12c." }, (dir) => {
    const delta = path.join(dir, "ledger-ab12c.delta-budgeting.iter-1.json");
    writeFileSync(delta, "[]");
    const res = runNames(dir, ["--delta", delta]);
    assert.equal(res.status, 1);
    assert.match(res.stderr, /Prüfung 9 \(eigene Task-Id\) verletzt/);
  });
});

test("findOwnTaskPromises findet die Id auch in Backticks, in einer Aufzählung und über einen Umbruch", () => {
  const find = (text) => findOwnTaskPromises(text, ["ledger-ab12c"]).map((h) => h.line);
  assert.deepEqual(find("- a\n- geschrieben erst\n  mit `ledger-ab12c`"), [2]);
  assert.deepEqual(find("- Erst mit budgeting-zz999 und ledger-ab12c."), [1]);
  assert.deepEqual(find("- seit ledger-ab12c, erst mit ledger-ab12cd"), []);
});

test("findDeadNames zeigt von einem langen Satz den Ausschnitt um den Namen", () => {
  const [hit] = findDeadNames(`- ${"davor ".repeat(80)}\`goneName\` ${"danach ".repeat(80)}`, new Set(), ["ledger"]);
  assert.match(hit.sentence, /^….*`goneName`.*…$/);
  assert.ok(hit.sentence.length < 250);
});

test("findDeadNames nennt je Fundstelle die Zeile des Namens und übergeht einfache Wörter, Schlüssel und Codeblöcke", () => {
  const codeWords = new Set(["liveName"]);
  const text = [
    "- Das nutzt `liveName` und",
    "  `goneName` sowie `GoneType`.",
    "",
    "`push`, `Push`, `snake_case`, `kebab-Case`, goneName ohne Backticks",
    "```",
    "goneName `goneName`",
    "```",
  ].join("\n");
  assert.deepEqual(
    findDeadNames(text, codeWords, ["ledger"]).map((h) => [h.name, h.line]),
    [
      ["goneName", 2],
      ["GoneType", 2],
    ]
  );
});
