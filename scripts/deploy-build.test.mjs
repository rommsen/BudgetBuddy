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

const NEW_COMPOSE = "name: budgetbuddy\n# neu aus build\n";
const OLD_COMPOSE = "name: budgetbuddy\n# alter Stand im Stack\n";

/// Legt Build- und Stack-Verzeichnis und einen Stellvertreter für `docker` an.
/// `failBuildOf`: Endung des Build-Kontexts, dessen `docker build` scheitert.
/// `health`: was `docker inspect` je Container meldet, als Text oder als Folge
/// (ein Eintrag je Abfrage, danach bleibt der letzte).
/// Bei `compose` schreibt der Stellvertreter mit, in welchem Verzeichnis er läuft
/// und ob dort schon die neue `compose.yaml` aus `build/` liegt.
function run({ failBuildOf = null, health = {}, timeout = "0", interval = "0" } = {}) {
  const root = fs.realpathSync(fs.mkdtempSync(path.join(os.tmpdir(), "deploy-build-")));
  const bin = path.join(root, "bin");
  const build = path.join(root, "build");
  const stack = path.join(root, "stack");
  const log = path.join(root, "docker.log");
  const composeLog = path.join(root, "compose.log");
  for (const d of [bin, build, path.join(build, "fints-sidecar"), stack]) fs.mkdirSync(d, { recursive: true });
  fs.writeFileSync(path.join(build, "compose.yaml"), NEW_COMPOSE);
  fs.writeFileSync(path.join(stack, "compose.yaml"), OLD_COMPOSE);
  const healthCases = Object.entries(health)
    .map(([c, s]) => {
      const seq = (Array.isArray(s) ? s : [s]).map((x) => `"${x}"`).join(" ");
      const counter = path.join(root, `inspect-${c}.count`);
      return `      *" ${c}")
        n=$(cat "${counter}" 2>/dev/null || echo 0); echo $((n + 1)) > "${counter}"
        seq=(${seq}); i=$(( n < \${#seq[@]} ? n : \${#seq[@]} - 1 )); echo "\${seq[$i]}"; exit 0 ;;`;
    })
    .join("\n");
  fs.writeFileSync(
    path.join(bin, "docker"),
    `#!/usr/bin/env bash
echo "$*" >> "${log}"
case "$1" in
  build)
    ${failBuildOf ? `case "$*" in *"${failBuildOf}") echo "build kaputt" >&2; exit 1 ;; esac` : ""}
    exit 0 ;;
  compose)
    if cmp -s "$PWD/compose.yaml" "${path.join(build, "compose.yaml")}"; then neu=ja; else neu=nein; fi
    echo "$* pwd=$PWD neu=$neu" >> "${composeLog}"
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
    cwd: root,
    env: {
      PATH: `${bin}:${process.env.PATH}`,
      DEPLOY_HEALTH_TIMEOUT: timeout,
      DEPLOY_HEALTH_INTERVAL: interval,
    },
    encoding: "utf8",
  });
  const read = (f) => (fs.existsSync(f) ? fs.readFileSync(f, "utf8").trim().split("\n") : []);
  const calls = read(log);
  const composeCalls = read(composeLog);
  // Kopiert heißt: im Stack liegt jetzt der Inhalt aus build/, nicht mehr der alte.
  const copied = fs.readFileSync(path.join(stack, "compose.yaml"), "utf8") === NEW_COMPOSE;
  fs.rmSync(root, { recursive: true, force: true });
  return { status: res.status, calls, composeCalls, copied, out: res.stdout + res.stderr, stack };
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
  assert.equal(r.copied, false);
});

test("baut beide Images, startet den Stack und endet mit 0, wenn beide healthy sind", () => {
  const r = run({ health: healthy });
  assert.equal(r.status, 0, r.out);
  assert.ok(r.calls.some((c) => /^build -t budgetbuddy-fints:latest .*\/fints-sidecar$/.test(c)));
  assert.ok(r.calls.some((c) => /^build -t budgetbuddy:latest .*\/build$/.test(c)));
  assert.ok(r.calls.includes("compose up -d"));
  assert.equal(r.copied, true);
  // compose up läuft im Stack-Verzeichnis, und dort liegt da schon die neue compose.yaml.
  assert.deepEqual(r.composeCalls, [`compose up -d pwd=${r.stack} neu=ja`]);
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

test("wartet, bis ein Container nach starting healthy meldet, und endet dann mit 0", () => {
  const r = run({
    health: { "budgetbuddy-app": ["starting", "healthy"], "budgetbuddy-fints": "healthy" },
    timeout: "1",
    interval: "1",
  });
  assert.equal(r.status, 0, r.out);
  assert.equal(r.calls.filter((c) => c.startsWith("inspect") && c.endsWith(" budgetbuddy-app")).length, 2);
  assert.match(r.out, /Deploy erfolgreich/);
});
