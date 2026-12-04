// scripts/setup-deploy-remote.test.mjs
//
// Verhalten von scripts/setup-deploy-remote.sh. Regressionstest für den Bug aus e1dea7ab
// (infrastructure-kdrft): Auf docker-host gibt es kein sudo, das Skript rief es trotzdem
// unbedingt auf (Bare-Repo anlegen und chown, compose.yaml verschieben) und brach ab.
// Derselbe Fehler kam schon mit 9a55d706 vor (Hook kopierte compose.yaml mit sudo).
// Seit infrastructure-kjbhs kommt das Skript auch in den Zweigen ohne sudo aus, in denen
// etwas fehlt (Bare-Repo, Stack-Verzeichnis); scripts/no-sudo.test.mjs hält es für alle
// Skripte fest.
//
// Statt ssh, scp und sudo liegen Stellvertreter vorn im PATH: `ssh` führt den Befehl
// lokal aus, `scp` kopiert lokal, `sudo` scheitert immer wie auf docker-host und schreibt
// jeden Aufruf mit.
// Bare-Repo, Stack und Repo liegen in einem Temp-Verzeichnis (Übersteuerung per Umgebung),
// kein Zugriff auf /opt, auf docker-host oder auf das Remote des echten Repos.
//
//   node --test scripts/setup-deploy-remote.test.mjs

import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const script = path.join(here, "setup-deploy-remote.sh");

const NEW_COMPOSE = "name: budgetbuddy\n# neu aus dem Repo\n";
const OLD_COMPOSE = "name: budgetbuddy\n# alter Stand im Stack\n";

/// `bareRepo`: "fehlt", "da" oder "gesperrt" (vorhanden, hooks/ nicht beschreibbar).
/// `stackCompose`: "da" (Stack mit altem compose.yaml) oder "fehlt" (kein Stack-Verzeichnis).
function run({ bareRepo, stackCompose = "da" }) {
  const root = fs.realpathSync(fs.mkdtempSync(path.join(os.tmpdir(), "setup-deploy-")));
  const bin = path.join(root, "bin");
  const bare = path.join(root, "repos", "budgetbuddy.git");
  const stack = path.join(root, "stack");
  const remoteTmp = path.join(root, "remote-tmp");
  const repo = path.join(root, "repo");
  const sudoLog = path.join(root, "sudo.log");
  for (const d of [bin, remoteTmp, repo]) fs.mkdirSync(d, { recursive: true });
  if (stackCompose === "da") {
    fs.mkdirSync(stack, { recursive: true });
    fs.writeFileSync(path.join(stack, "compose.yaml"), OLD_COMPOSE);
  }
  fs.writeFileSync(path.join(repo, "compose.yaml"), NEW_COMPOSE);
  spawnSync("git", ["init", "-q", repo]);
  if (bareRepo !== "fehlt") {
    spawnSync("git", ["init", "-q", "--bare", bare]);
    if (bareRepo === "gesperrt") fs.chmodSync(path.join(bare, "hooks"), 0o555);
  }
  fs.writeFileSync(
    path.join(bin, "ssh"),
    `#!/usr/bin/env bash
while [[ "$1" == -* ]]; do shift; done
shift
exec bash -c "$*"
`,
    { mode: 0o755 },
  );
  fs.writeFileSync(
    path.join(bin, "scp"),
    `#!/usr/bin/env bash
cp "$1" "\${2#*:}"
`,
    { mode: 0o755 },
  );
  fs.writeFileSync(
    path.join(bin, "sudo"),
    `#!/usr/bin/env bash
echo "$*" >> "${sudoLog}"
echo "sudo: command not found" >&2
exit 1
`,
    { mode: 0o755 },
  );
  const res = spawnSync("bash", [script], {
    cwd: root,
    env: {
      PATH: `${bin}:${process.env.PATH}`,
      HOME: root,
      REMOTE: "docker-host",
      BARE_REPO: bare,
      STACK_DIR: stack,
      REMOTE_TMP: remoteTmp,
      REPO_DIR: repo,
    },
    encoding: "utf8",
  });
  const read = (p) => (fs.existsSync(p) ? fs.readFileSync(p, "utf8") : null);
  const result = {
    status: res.status,
    output: res.stdout + res.stderr,
    sudoCalls: read(sudoLog),
    hook: read(path.join(bare, "hooks", "post-receive")),
    hookMode: fs.existsSync(path.join(bare, "hooks", "post-receive"))
      ? fs.statSync(path.join(bare, "hooks", "post-receive")).mode
      : 0,
    stackCompose: read(path.join(stack, "compose.yaml")),
    tmpLeft: fs.existsSync(path.join(remoteTmp, "budgetbuddy-compose.yaml")),
    bareHead: fs.existsSync(path.join(bare, "HEAD")),
    deployRemote: spawnSync("git", ["-C", repo, "remote", "get-url", "deploy"], { encoding: "utf8" }).stdout.trim(),
  };
  if (bareRepo === "gesperrt") fs.chmodSync(path.join(bare, "hooks"), 0o755);
  fs.rmSync(root, { recursive: true, force: true });
  return { ...result, bare };
}

test("Ohne sudo, Bare-Repo und compose.yaml gehören dem Nutzer: Setup läuft durch und ruft sudo nie auf", () => {
  // kaputt vor e1dea7ab: GIVEN kein sudo auf dem Host, WHEN das Setup läuft, THEN Exit 0.
  const r = run({ bareRepo: "da" });
  assert.equal(r.status, 0, r.output);
  assert.equal(r.sudoCalls, null, `sudo aufgerufen: ${r.sudoCalls}`);
  assert.match(r.hook, /scripts\/deploy-build\.sh/);
  assert.ok(r.hookMode & 0o100, "Hook ist nicht ausführbar");
  assert.equal(r.stackCompose, NEW_COMPOSE);
  assert.equal(r.tmpLeft, false, "Temp-Datei liegt noch");
  assert.equal(r.deployRemote, `docker-host:${r.bare}`);
});

test("Fehlt das Bare-Repo, legt das Setup es ohne sudo an", () => {
  // kaputt vor infrastructure-kjbhs: GIVEN kein Bare-Repo und kein sudo, WHEN das Setup läuft,
  // THEN steht das Repo mit Hook und sudo wurde nie aufgerufen.
  const r = run({ bareRepo: "fehlt" });
  assert.equal(r.status, 0, r.output);
  assert.equal(r.sudoCalls, null, `sudo aufgerufen: ${r.sudoCalls}`);
  assert.ok(r.bareHead, "Bare-Repo fehlt");
  assert.match(r.hook, /scripts\/deploy-build\.sh/);
});

test("Fehlt compose.yaml im Stack, legt das Setup Verzeichnis und Datei ohne sudo an", () => {
  // kaputt vor infrastructure-kjbhs: GIVEN kein Stack-Verzeichnis und kein sudo, WHEN das Setup
  // läuft, THEN liegt das neue compose.yaml im Stack und sudo wurde nie aufgerufen.
  const r = run({ bareRepo: "da", stackCompose: "fehlt" });
  assert.equal(r.status, 0, r.output);
  assert.equal(r.sudoCalls, null, `sudo aufgerufen: ${r.sudoCalls}`);
  assert.equal(r.stackCompose, NEW_COMPOSE);
  assert.equal(r.tmpLeft, false, "Temp-Datei liegt noch");
});

test("Ist das vorhandene Bare-Repo nicht beschreibbar, bricht das Setup mit Fehler ab", () => {
  // Seit e1dea7ab gibt es kein chown auf ein vorhandenes Repo mehr: ein fremdes Repo scheitert beim Hook.
  const r = run({ bareRepo: "gesperrt" });
  assert.notEqual(r.status, 0, r.output);
  assert.match(r.output, /post-receive/);
});
