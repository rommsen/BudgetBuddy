// scripts/deploy-sweeps.test.mjs
//
// scripts/deploy.sh läuft vor dem Push `npm run test:sweeps` und bricht bei Rot ab (infrastructure-mshaf). `git` und
// `npm` sind hier Attrappen im PATH, die ihre Aufrufe in eine Datei schreiben: kein echter Push, kein echter Sweep.
// Vor dem Push sichert deploy.sh die Messzeilen `Budget-Ladezeit:` über ssh (learn nach dem Deploy vom 2026-12-16);
// `ssh` ist eine Attrappe, und HOME zeigt auf das Testverzeichnis, damit nichts im echten Messordner landet.

import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawnSync } from "node:child_process";

const DEPLOY = path.join(import.meta.dirname, "deploy.sh");

function runDeploy(args, npmExit, { sshExit = 1, sshOut = "" } = {}) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "bb-deploy-sweeps-"));
  const log = path.join(dir, "calls.log");
  try {
    fs.writeFileSync(path.join(dir, "git"),
      `#!/bin/sh\necho "git $*" >> "${log}"\nif [ "$1" = "rev-parse" ]; then echo main; fi\nexit 0\n`, { mode: 0o755 });
    fs.writeFileSync(path.join(dir, "npm"), `#!/bin/sh\necho "npm $*" >> "${log}"\nexit ${npmExit}\n`, { mode: 0o755 });
    // Attrappen für ssh und curl (Review-Lauf 2026-12-08): ruft deploy.sh später einen Host auf, landet der Aufruf
    // im Protokoll und endet mit Exit 1, statt ans echte Netz zu gehen.
    fs.writeFileSync(path.join(dir, "curl"), `#!/bin/sh\necho "curl $*" >> "${log}"\nexit 1\n`, { mode: 0o755 });
    fs.writeFileSync(path.join(dir, "ssh"),
      `#!/bin/sh\necho "ssh $*" >> "${log}"\nprintf '%s' '${sshOut}'\nexit ${sshExit}\n`, { mode: 0o755 });
    const result = spawnSync("bash", [DEPLOY, ...args], {
      env: { ...process.env, PATH: `${dir}:${process.env.PATH}`, HOME: dir },
      encoding: "utf8",
      timeout: 30000,
    });
    const calls = fs.existsSync(log) ? fs.readFileSync(log, "utf8").trim().split("\n") : [];
    const messDir = path.join(dir, "my_apps", "budgetbuddy-messung");
    const saved = fs.existsSync(messDir)
      ? fs.readdirSync(messDir).map((f) => fs.readFileSync(path.join(messDir, f), "utf8"))
      : [];
    return { status: result.status, out: result.stdout + result.stderr, calls, saved };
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

// learn nach dem Deploy vom 2026-12-16: die Messzeilen der Sonde stehen nur im Log des laufenden Containers, der Deploy
// ersetzt ihn. Ohne Sicherung vor dem Push sind sie weg.
test("Vor dem Push sichert der Deploy die Messzeilen Budget-Ladezeit in den Messordner", () => {
  const lines = "Budget-Ladezeit: gesamt_ms=1\nBudget-Ladezeit: gesamt_ms=2\n";
  const { status, calls, saved } = runDeploy(["--skip-sweeps"], 0, { sshExit: 0, sshOut: lines });
  assert.equal(status, 0);
  assert.deepEqual(saved, [lines]);
  const sshAt = calls.findIndex((c) => c.startsWith("ssh docker-host"));
  assert.ok(sshAt >= 0 && sshAt < calls.indexOf("git push deploy main"), calls.join("\n"));
});

test("Ohne Messzeilen im Log läuft der Deploy weiter und legt keine leere Datei an", () => {
  const { status, out, calls, saved } = runDeploy(["--skip-sweeps"], 0, { sshExit: 1 });
  assert.equal(status, 0);
  assert.deepEqual(saved, []);
  assert.match(out, /Keine Messzeilen/);
  assert.ok(calls.includes("git push deploy main"), calls.join("\n"));
});

test("Scheitert das Lesen der Messzeilen, bricht der Deploy vor dem Push ab", () => {
  const { status, out, calls } = runDeploy(["--skip-sweeps"], 0, { sshExit: 255 });
  assert.notEqual(status, 0);
  assert.match(out, /Messzeilen ließen sich nicht lesen/);
  assert.ok(!calls.some((c) => c.startsWith("git push")), calls.join("\n"));
});
