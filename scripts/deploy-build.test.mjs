// scripts/deploy-build.test.mjs
//
// Verhalten von scripts/deploy-build.sh (infrastructure-kdrft): Scheitert der Build
// eines der Images, läuft `docker compose up` nicht, und das Skript endet mit einem
// Fehler. Sonst startet es den Stack und prüft die Health aller Container.
// infrastructure-wn83c: dazu das Image des Egress-Proxys, dessen Health, der
// Neustart von tailscale, wenn die App nach ihm anlief, und die Egress-Probe
// (scripts/fints-egress-probe.sh, deren eigene Fälle in fints-egress-probe.test.mjs).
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
/// `started`: was `docker inspect` als StartedAt je Container meldet.
/// `probe`: Exit-Code des Stellvertreters für `docker exec ... <fall>` je Fall der
/// Probe (direkt, fremd, ing, consors); Vorgabe: (a) und (b) scheitern, (c) und (d) klappen.
function run({
  failBuildOf = null,
  health = {},
  started = {},
  probe = { direkt: 3, fremd: 3, ing: 0, consors: 0 },
  timeout = "0",
  interval = "0",
} = {}) {
  const root = fs.realpathSync(fs.mkdtempSync(path.join(os.tmpdir(), "deploy-build-")));
  const bin = path.join(root, "bin");
  const build = path.join(root, "build");
  const stack = path.join(root, "stack");
  const log = path.join(root, "docker.log");
  const composeLog = path.join(root, "compose.log");
  for (const d of [bin, build, path.join(build, "fints-sidecar"), path.join(build, "fints-egress"), stack])
    fs.mkdirSync(d, { recursive: true });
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
  const startedCases = Object.entries(started)
    .map(([c, t]) => `      *StartedAt*" ${c}") echo "${t}"; exit 0 ;;`)
    .join("\n");
  const probeCases = Object.entries(probe)
    .map(([fall, code]) => `      *" ${fall}") echo "Probe ${fall}"; exit ${code} ;;`)
    .join("\n");
  fs.writeFileSync(
    path.join(bin, "docker"),
    `#!/usr/bin/env bash
# Bei exec nur Container, Programm und Fall, nicht den Python-Text (mehrzeilig).
if [ "$1" = exec ]; then echo "exec $2 $3 \${@: -1}" >> "${log}"; else echo "$*" >> "${log}"; fi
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
${startedCases}
      *StartedAt*) exit 1 ;;
${healthCases}
    esac
    exit 1 ;;
  exec)
    case "$*" in
${probeCases}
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

const healthy = {
  "budgetbuddy-app": "healthy",
  "budgetbuddy-fints": "healthy",
  "budgetbuddy-fints-egress": "healthy",
};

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

test("baut alle drei Images, startet den Stack und endet mit 0, wenn alle healthy sind", () => {
  const r = run({ health: healthy });
  assert.equal(r.status, 0, r.out);
  assert.ok(r.calls.some((c) => /^build -t budgetbuddy-fints:latest .*\/fints-sidecar$/.test(c)));
  assert.ok(r.calls.some((c) => /^build -t budgetbuddy:latest .*\/build$/.test(c)));
  assert.ok(r.calls.some((c) => /^build -t budgetbuddy-fints-egress:latest .*\/fints-egress$/.test(c)));
  assert.ok(r.calls.includes("compose up -d"));
  assert.equal(r.copied, true);
  // compose up läuft im Stack-Verzeichnis, und dort liegt da schon die neue compose.yaml.
  assert.deepEqual(r.composeCalls, [`compose up -d pwd=${r.stack} neu=ja`]);
  const up = r.calls.indexOf("compose up -d");
  assert.ok(r.calls.slice(0, up).filter((c) => c.startsWith("build")).length === 3, "alle drei Builds vor compose up");
});

/// Was an `BB_VERSION` im Dockerfile nicht stimmt, `null`, wenn alles stimmt.
function versionStepProblem(dockerfile) {
  const lines = dockerfile.split("\n");
  const args = lines.flatMap((l, i) => (/^ARG BB_VERSION\b/.test(l) ? [i] : []));
  if (args.length !== 1) return `ARG BB_VERSION steht ${args.length} mal da, nicht einmal`;
  if (lines[args[0] + 1] !== "ENV BB_VERSION=${BB_VERSION}") return "auf ARG folgt kein ENV";
  const later = lines.slice(args[0]).find((l) => /^(FROM|RUN|COPY|ADD)\b/.test(l));
  return later ? `Bauschritt nach dem ARG: ${later}` : null;
}

// design-system-bf7ry: an der Version erkennt der Client einen Deploy. Der Server liest sie aus dem Image, ein Neustart
// ohne Deploy ändert sie also nicht. Die Angabe steht im Dockerfile hinter allen Schritten, die etwas kopieren oder
// ausführen: davor verwürfe der neue Wert bei jedem Deploy deren Cache.
test("die App bekommt den Zeitpunkt des Baus (UTC) als BB_VERSION, das Dockerfile legt ihn als Letztes ab", () => {
  const before = Math.floor(Date.now() / 1000) * 1000;
  const r = run({ health: healthy });
  const build = r.calls.find((c) => c.includes("-t budgetbuddy:latest"));
  const version = / --build-arg BB_VERSION=(\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ) /.exec(build)?.[1];
  assert.ok(version, build);
  assert.ok(Date.parse(version) >= before && Date.parse(version) <= Date.now(), `${version} ist nicht der Zeitpunkt des Baus`);
  assert.equal(r.calls.filter((c) => c.includes("BB_VERSION")).length, 1, "nur der Bau der App");

  const dockerfile = fs.readFileSync(path.join(here, "..", "Dockerfile"), "utf8");
  assert.equal(versionStepProblem(dockerfile), null);
  // Gegenbeweis: steht die Angabe vor einem Bauschritt oder fehlt sie, meldet die Prüfung es.
  assert.match(versionStepProblem(`FROM a\nARG BB_VERSION\nENV BB_VERSION=\${BB_VERSION}\nCOPY . .\n`), /COPY/);
  assert.match(versionStepProblem("FROM a\nCOPY . .\n"), /ARG/);
});

test("meldet der Sidecar nicht healthy, endet das Skript mit Fehler und nennt ihn", () => {
  const r = run({ health: { ...healthy, "budgetbuddy-fints": "unhealthy" } });
  assert.notEqual(r.status, 0);
  assert.match(r.out, /budgetbuddy-fints:unhealthy/);
  assert.doesNotMatch(r.out, /budgetbuddy-app:/);
});

test("meldet die App nicht healthy, endet das Skript mit Fehler", () => {
  const r = run({ health: { "budgetbuddy-fints": "healthy", "budgetbuddy-fints-egress": "healthy" } });
  assert.notEqual(r.status, 0);
  assert.match(r.out, /budgetbuddy-app:unbekannt/);
});

test("wartet, bis ein Container nach starting healthy meldet, und endet dann mit 0", () => {
  const r = run({
    health: { ...healthy, "budgetbuddy-app": ["starting", "healthy"] },
    timeout: "1",
    interval: "1",
  });
  assert.equal(r.status, 0, r.out);
  assert.equal(
    r.calls.filter((c) => c.startsWith("inspect") && c.includes("Health") && c.endsWith(" budgetbuddy-app")).length,
    2,
  );
  assert.match(r.out, /Deploy erfolgreich/);
});

test("scheitert der Build des Egress-Proxys, läuft compose up nicht", () => {
  const r = run({ failBuildOf: "/fints-egress", health: healthy });
  assert.notEqual(r.status, 0);
  assert.ok(!r.calls.some((c) => c.startsWith("compose")), r.calls.join("\n"));
  assert.equal(r.copied, false);
});

test("meldet der Egress-Proxy nicht healthy, endet das Skript mit Fehler und nennt ihn", () => {
  const r = run({ health: { ...healthy, "budgetbuddy-fints-egress": "unhealthy" } });
  assert.equal(r.status, 1, r.out);
  assert.match(r.out, /budgetbuddy-fints-egress:unhealthy/);
  assert.ok(!r.calls.some((c) => c.startsWith("exec")), "Probe lief trotz unhealthy Proxy");
});

// Welche Fälle die Probe prüft, steht in fints-egress-probe.test.mjs; hier nur,
// dass der Deploy sie im Sidecar aufruft, und zwar erst nach der Health-Prüfung.
test("die Egress-Probe läuft im Sidecar erst nach der letzten Health-Abfrage", () => {
  const r = run({ health: healthy });
  assert.equal(r.status, 0, r.out);
  const firstExec = r.calls.findIndex((c) => c.startsWith("exec budgetbuddy-fints "));
  assert.ok(firstExec >= 0, `kein exec im Sidecar:\n${r.calls.join("\n")}`);
  const lastHealth = r.calls.map((c) => c.startsWith("inspect") && c.includes("Health")).lastIndexOf(true);
  assert.ok(lastHealth >= 0, "keine Health-Abfrage");
  assert.ok(firstExec > lastHealth, `Probe vor der Health-Prüfung:\n${r.calls.join("\n")}`);
});

// Die Fälle der Probe selbst prüft fints-egress-probe.test.mjs; hier nur, dass ihr
// Exit 1 den Deploy rot macht.
test("schlägt die Egress-Probe fehl, endet der Deploy mit Exit 1", () => {
  const r = run({ health: healthy, probe: { direkt: 0, fremd: 3, ing: 0, consors: 0 } });
  assert.equal(r.status, 1, r.out);
  assert.match(r.out, /ohne Proxy https:\/\/example\.org/);
  assert.doesNotMatch(r.out, /Deploy erfolgreich/);
});

// Bug, den dieser Fall verhindert (beim lokalen Nachstellen von infrastructure-wn83c
// gefunden): Legt Compose das Netz fints neu an und bleibt das App-Image gleich,
// startet die App nur neu. tailscale_budgetbuddy bliebe im alten, leeren
// Netz-Namensraum, BB wäre über Tailscale nicht erreichbar.
test("lief die App nach tailscale an, startet das Skript tailscale neu", () => {
  // Docker kürzt Nullen am Ende der Nanosekunden: .12Z ist später als .1Z, ein
  // reiner Textvergleich sähe es umgekehrt ('Z' kommt nach '2').
  const r = run({
    health: healthy,
    started: {
      "budgetbuddy-app": "2026-12-04T17:23:53.12Z",
      tailscale_budgetbuddy: "2026-12-04T17:23:53.1Z",
    },
  });
  assert.equal(r.status, 0, r.out);
  const restart = r.calls.indexOf("compose restart tailscale-budgetbuddy");
  assert.ok(restart > r.calls.indexOf("compose up -d"), r.calls.join("\n"));
});

test("lief tailscale nach der App an oder fehlt eine Zeit, bleibt tailscale unberührt", () => {
  for (const started of [
    { "budgetbuddy-app": "2026-12-04T17:23:53.1Z", tailscale_budgetbuddy: "2026-12-04T17:23:53.12Z" },
    { "budgetbuddy-app": "2026-12-04T17:23:53Z", tailscale_budgetbuddy: "2026-12-04T17:23:53.000000001Z" },
    { "budgetbuddy-app": "2026-12-04T17:23:53.5Z" },
    {},
  ]) {
    const r = run({ health: healthy, started });
    assert.equal(r.status, 0, r.out);
    assert.ok(!r.calls.some((c) => c.startsWith("compose restart")), JSON.stringify(started));
  }
});
