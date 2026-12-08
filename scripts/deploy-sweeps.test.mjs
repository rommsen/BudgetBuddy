// scripts/deploy-sweeps.test.mjs
//
// scripts/deploy.sh läuft vor dem Push `npm run test:sweeps` und bricht bei Rot ab (infrastructure-mshaf). `git` und
// `npm` sind hier Attrappen im PATH, die ihre Aufrufe in eine Datei schreiben: kein echter Push, kein echter Sweep.

import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawnSync } from "node:child_process";

const DEPLOY = path.join(import.meta.dirname, "deploy.sh");

function runDeploy(args, npmExit) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "bb-deploy-sweeps-"));
  const log = path.join(dir, "calls.log");
  try {
    fs.writeFileSync(path.join(dir, "git"),
      `#!/bin/sh\necho "git $*" >> "${log}"\nif [ "$1" = "rev-parse" ]; then echo main; fi\nexit 0\n`, { mode: 0o755 });
    fs.writeFileSync(path.join(dir, "npm"), `#!/bin/sh\necho "npm $*" >> "${log}"\nexit ${npmExit}\n`, { mode: 0o755 });
    // Attrappen für ssh und curl (Review-Lauf 2026-12-08): ruft deploy.sh später einen Host auf, landet der Aufruf
    // im Protokoll und endet mit Exit 1, statt ans echte Netz zu gehen.
    for (const tool of ["ssh", "curl"]) {
      fs.writeFileSync(path.join(dir, tool), `#!/bin/sh\necho "${tool} $*" >> "${log}"\nexit 1\n`, { mode: 0o755 });
    }
    const result = spawnSync("bash", [DEPLOY, ...args], {
      env: { ...process.env, PATH: `${dir}:${process.env.PATH}` },
      encoding: "utf8",
      timeout: 30000,
    });
    const calls = fs.existsSync(log) ? fs.readFileSync(log, "utf8").trim().split("\n") : [];
    return { status: result.status, out: result.stdout + result.stderr, calls };
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
}

test("Rote Sweeps brechen den Deploy vor dem Push ab und nennen den Schalter", () => {
  const { status, out, calls } = runDeploy([], 1);
  assert.notEqual(status, 0);
  assert.deepEqual(calls, ["npm run test:sweeps"]);
  assert.match(out, /Deploy abgebrochen/);
  assert.match(out, /--skip-sweeps/);
});

test("Grüne Sweeps laufen vor dem Push", () => {
  const { status, calls } = runDeploy([], 0);
  assert.equal(status, 0);
  assert.equal(calls[0], "npm run test:sweeps");
  assert.ok(calls.includes("git push deploy main"), calls.join("\n"));
});

test("--skip-sweeps überspringt die Sweeps und sagt es in der Ausgabe", () => {
  const { status, out, calls } = runDeploy(["--skip-sweeps"], 1);
  assert.equal(status, 0);
  assert.ok(!calls.some((c) => c.startsWith("npm")), calls.join("\n"));
  assert.match(out, /Sweeps übersprungen \(--skip-sweeps\)/);
});

// Review-Lauf 2026-12-08 (infrastructure-mshaf): ein Tippfehler im Schalter darf weder Sweeps noch Push auslösen.
test("Ein unbekanntes Argument bricht den Deploy vor Sweeps und Push ab und nennt den richtigen Schalter", () => {
  const { status, out, calls } = runDeploy(["--skip-sweep"], 0);
  assert.notEqual(status, 0);
  assert.match(out, /'--skip-sweep'/);
  assert.match(out, /--skip-sweeps/);
  assert.deepEqual(calls, []);
});
