// scripts/deploy-build.test.mjs
//
// Verhalten von scripts/deploy-build.sh (infrastructure-kdrft): Scheitert der Build
// eines der beiden Images, läuft `docker compose up` nicht, und das Skript endet
// mit einem Fehler. Sonst startet es den Stack und prüft die Health beider Container.
// Statt Docker liegt ein Stellvertreter `docker` vorn im PATH, der jeden Aufruf
// mitschreibt; kein echtes Image, kein echter Stack.
//
//   node --test scripts/deploy-build.test.mjs

import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const script = path.join(here, "deploy-build.sh");

/// Legt Build- und Stack-Verzeichnis und einen Stellvertreter für `docker` an.
/// `failBuildOf`: Endung des Build-Kontexts, dessen `docker build` scheitert.
/// `health`: was `docker inspect` je Container meldet.
function run({ failBuildOf = null, health = {} } = {}) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "deploy-build-"));
  const bin = path.join(root, "bin");
  const build = path.join(root, "build");
  const stack = path.join(root, "stack");
  const log = path.join(root, "docker.log");
  for (const d of [bin, build, path.join(build, "fints-sidecar"), stack]) fs.mkdirSync(d, { recursive: true });
  fs.writeFileSync(path.join(build, "compose.yaml"), "name: budgetbuddy\n");
  const healthCases = Object.entries(health)
    .map(([c, s]) => `      *" ${c}") echo "${s}"; exit 0 ;;`)
    .join("\n");
  fs.writeFileSync(
    path.join(bin, "docker"),
    `#!/usr/bin/env bash
echo "$*" >> "${log}"
case "$1" in
  build)
    ${failBuildOf ? `case "$*" in *"${failBuildOf}") echo "build kaputt" >&2; exit 1 ;; esac` : ""}
    exit 0 ;;
  inspect)
    case "$*" in
${healthCases}
    esac
    exit 1 ;;
esac
exit 0
`,
    { mode: 0o755 },
  );
  const res = spawnSync("bash", [script, build, stack], {
    env: {
      PATH: `${bin}:${process.env.PATH}`,
      DEPLOY_HEALTH_TIMEOUT: "0",
      DEPLOY_HEALTH_INTERVAL: "0",
    },
    encoding: "utf8",
  });
  const calls = fs.existsSync(log) ? fs.readFileSync(log, "utf8").trim().split("\n") : [];
  const copied = fs.existsSync(path.join(stack, "compose.yaml"));
  fs.rmSync(root, { recursive: true, force: true });
  return { status: res.status, calls, copied, out: res.stdout + res.stderr, build };
}

const healthy = { "budgetbuddy-app": "healthy", "budgetbuddy-fints": "healthy" };

test("scheitert der Build des Sidecars, läuft compose up nicht", () => {
  const r = run({ failBuildOf: "/fints-sidecar", health: healthy });
  assert.notEqual(r.status, 0);
  assert.ok(!r.calls.some((c) => c.startsWith("compose")), r.calls.join("\n"));
  assert.equal(r.copied, false);
});

test("scheitert der Build der App, läuft compose up nicht", () => {
  const r = run({ failBuildOf: "/build", health: healthy });
  assert.notEqual(r.status, 0);
  assert.ok(r.calls.some((c) => c.includes("budgetbuddy:latest")), "App-Build wurde gar nicht versucht");
  assert.ok(!r.calls.some((c) => c.startsWith("compose")), r.calls.join("\n"));
});

test("baut beide Images, startet den Stack und endet mit 0, wenn beide healthy sind", () => {
  const r = run({ health: healthy });
  assert.equal(r.status, 0, r.out);
  assert.ok(r.calls.some((c) => /^build -t budgetbuddy-fints:latest .*\/fints-sidecar$/.test(c)));
  assert.ok(r.calls.some((c) => /^build -t budgetbuddy:latest .*\/build$/.test(c)));
  assert.ok(r.calls.includes("compose up -d"));
  assert.equal(r.copied, true);
  const up = r.calls.indexOf("compose up -d");
  assert.ok(r.calls.slice(0, up).filter((c) => c.startsWith("build")).length === 2, "beide Builds vor compose up");
});

test("meldet der Sidecar nicht healthy, endet das Skript mit Fehler und nennt ihn", () => {
  const r = run({ health: { "budgetbuddy-app": "healthy", "budgetbuddy-fints": "unhealthy" } });
  assert.notEqual(r.status, 0);
  assert.match(r.out, /budgetbuddy-fints:unhealthy/);
  assert.doesNotMatch(r.out, /budgetbuddy-app:/);
});

test("meldet die App nicht healthy, endet das Skript mit Fehler", () => {
  const r = run({ health: { "budgetbuddy-fints": "healthy" } });
  assert.notEqual(r.status, 0);
  assert.match(r.out, /budgetbuddy-app:unbekannt/);
});
