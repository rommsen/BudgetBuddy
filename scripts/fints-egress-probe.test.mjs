// scripts/fints-egress-probe.test.mjs
//
// Verhalten von scripts/fints-egress-probe.sh (infrastructure-wn83c, ADR 0102
// Punkt 2, ADR 0126 Punkt 8): Erreicht der Sidecar ohne Proxy (a) oder über den Proxy
// (b) ein fremdes Ziel, endet die Probe mit Exit 1 und nennt das Ziel. Scheitert nur die
// Verbindung zur ING (c) oder zur Consorsbank (d), warnt sie und endet mit 0. Läuft eine
// Probe gar nicht, Exit 1.
// Statt Docker liegt ein Stellvertreter `docker` vorn im PATH; er antwortet auf
// `docker exec ... <fall>` mit dem vorgegebenen Exit-Code. Kein Container, kein Netz.
// Den Python-Teil im echten Container belegt der lokale Lauf im Outcome der Task.
//
//   node --test scripts/fints-egress-probe.test.mjs

import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const script = path.join(here, "fints-egress-probe.sh");

/// `codes`: Exit-Code je Fall (direkt, fremd, ing, consors). Der Stellvertreter gibt als
/// letzte Zeile `Ergebnis <fall>` aus, die Probe soll sie weiterreichen.
function probe(codes) {
  const root = fs.realpathSync(fs.mkdtempSync(path.join(os.tmpdir(), "egress-probe-")));
  const bin = path.join(root, "bin");
  const log = path.join(root, "docker.log");
  fs.mkdirSync(bin);
  const cases = Object.entries(codes)
    .map(([fall, code]) => `  *" ${fall}") echo "Vorlauf"; echo "Ergebnis ${fall}"; exit ${code} ;;`)
    .join("\n");
  fs.writeFileSync(
    path.join(bin, "docker"),
    `#!/usr/bin/env bash
echo "$1 $2 $3 $4 \${@: -1}" >> "${log}"
case "$*" in
${cases}
esac
exit 1
`,
    { mode: 0o755 },
  );
  const res = spawnSync("bash", [script], {
    env: { PATH: `${bin}:${process.env.PATH}` },
    encoding: "utf8",
  });
  const calls = fs.existsSync(log) ? fs.readFileSync(log, "utf8").trim().split("\n") : [];
  fs.rmSync(root, { recursive: true, force: true });
  return { status: res.status, out: res.stdout + res.stderr, calls };
}

const BLOCKED = { direkt: 3, fremd: 3, ing: 0, consors: 0 };

test("gesperrt bis auf die zwei Banken: Exit 0, alle vier Fälle im Sidecar mit Python", () => {
  const r = probe(BLOCKED);
  assert.equal(r.status, 0, r.out);
  assert.deepEqual(r.calls, [
    "exec budgetbuddy-fints python -c direkt",
    "exec budgetbuddy-fints python -c fremd",
    "exec budgetbuddy-fints python -c ing",
    "exec budgetbuddy-fints python -c consors",
  ]);
  for (const fall of ["direkt", "fremd", "ing", "consors"]) assert.match(r.out, new RegExp(`: Ergebnis ${fall}\\n`));
  assert.doesNotMatch(r.out, /Vorlauf/);
  assert.doesNotMatch(r.out, /FEHLER|WARNUNG/);
});

test("erreicht der Sidecar ohne Proxy ein fremdes Ziel, Exit 1 mit dem Ziel", () => {
  const r = probe({ ...BLOCKED, direkt: 0 });
  assert.equal(r.status, 1, r.out);
  assert.match(r.out, /FEHLER: Der Sidecar erreicht ohne Proxy https:\/\/example\.org\./);
});

test("erreicht der Sidecar über den Proxy ein fremdes Ziel, Exit 1 mit dem Ziel", () => {
  const r = probe({ ...BLOCKED, fremd: 0 });
  assert.equal(r.status, 1, r.out);
  assert.match(r.out, /FEHLER: Der Sidecar erreicht über den Proxy https:\/\/example\.org\./);
});

test("scheitert nur die Verbindung zu einer Bank, nennt die Warnung sie und die Probe endet mit 0", () => {
  for (const [fall, host] of [
    ["ing", "fints.ing.de:443"],
    ["consors", "brokerage-hbci.consorsbank.de:443"],
  ]) {
    const r = probe({ ...BLOCKED, [fall]: 3 });
    assert.equal(r.status, 0, r.out);
    assert.deepEqual(r.out.match(/WARNUNG: \S+/g), [`WARNUNG: ${host}`]);
    assert.doesNotMatch(r.out, /FEHLER/);
  }
});

test("läuft eine Probe nicht (Container fehlt, HTTPS_PROXY fehlt), Exit 1", () => {
  for (const [fall, code] of [
    ["direkt", 1],
    ["fremd", 4],
    ["ing", 4],
    ["ing", 125],
    ["consors", 4],
  ]) {
    const r = probe({ ...BLOCKED, [fall]: code });
    assert.equal(r.status, 1, `${fall}=${code}: ${r.out}`);
    assert.match(r.out, /FEHLER: Probe \([abcd]\) lief nicht/);
  }
});
