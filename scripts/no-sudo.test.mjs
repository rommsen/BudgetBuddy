// scripts/no-sudo.test.mjs
//
// Wächter für infrastructure-kjbhs: Auf docker-host gibt es kein sudo, `/opt/repos` und
// `/opt/stacks` gehören dem Deploy-Nutzer. Trotzdem bekam Code, der dort läuft, zweimal
// sudo: 9a55d706 (Post-receive-Hook kopierte compose.yaml mit sudo) und e1dea7ab
// (scripts/setup-deploy-remote.sh legte Bare-Repo und compose.yaml mit sudo an). Beide
// Fehler zeigten sich erst beim Lauf auf dem Host.
//
// Geprüft werden alle Dateien unter scripts/ außer `*.test.mjs` und Daten (`.json`, `.md`)
// sowie compose.yaml. Ein Treffer ist `sudo` als eigenes Wort, gefolgt von Leerraum, in einer
// Zeile, die nicht (nach Leerraum) mit `#` beginnt; bei `.mjs`, `.js` und `.fsx` zählt auch
// `//` als Kommentar. Gegenbeweis im selben Test (Test-Doktrin Punkt 7).
//
//   node --test scripts/no-sudo.test.mjs

import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.dirname(here);

const SUDO = /(^|[^A-Za-z0-9_.\/-])sudo\s/;
const SLASH_COMMENT = new Set([".mjs", ".js", ".fsx"]);

/// Reine Funktion: liefert die Zeilennummern (ab 1) mit einem sudo-Aufruf.
export function sudoLines(text, ext) {
  const hits = [];
  text.split("\n").forEach((line, i) => {
    const t = line.trimStart();
    if (t.startsWith("#")) return;
    if (SLASH_COMMENT.has(ext) && t.startsWith("//")) return;
    if (SUDO.test(line)) hits.push(i + 1);
  });
  return hits;
}

function watchedFiles() {
  const files = fs
    .readdirSync(here)
    .filter((f) => !f.endsWith(".test.mjs") && !/\.(json|md)$/.test(f))
    .map((f) => path.join("scripts", f))
    .filter((f) => fs.statSync(path.join(root, f)).isFile());
  return [...files, "compose.yaml"];
}

function violations(files) {
  return files.flatMap((f) =>
    sudoLines(fs.readFileSync(path.join(root, f), "utf8"), path.extname(f)).map((n) => `${f}:${n}`),
  );
}

test("Kein Skript unter scripts/ und nicht compose.yaml ruft sudo auf, docker-host hat keins", () => {
  const files = watchedFiles();
  assert.ok(files.includes(path.join("scripts", "setup-deploy-remote.sh")), "setup-deploy-remote.sh nicht geprüft");
  assert.ok(files.includes("compose.yaml"));
  const v = violations(files);
  assert.deepEqual(v, [], `sudo-Aufruf in: ${v.join(", ")}`);
});

test("Gegenbeweis: sudo am Zeilenanfang, in ssh-Anführungszeichen, nach &&, nach ; und in $(…) wird gemeldet", () => {
  const variant = (line) => sudoLines(`set -e\n${line}\n`, ".sh");
  assert.deepEqual(variant("sudo mkdir -p /opt/x"), [2]);
  assert.deepEqual(variant("  sudo mkdir -p /opt/x"), [2]);
  assert.deepEqual(variant('ssh "$REMOTE" "sudo mv a b"'), [2]);
  assert.deepEqual(variant("mkdir -p a && sudo mv a b"), [2]);
  assert.deepEqual(variant("cd a; sudo mv a b"), [2]);
  assert.deepEqual(variant("cd a;sudo mv a b"), [2]);
  assert.deepEqual(variant("x=$(sudo cat /etc/x)"), [2]);
  assert.deepEqual(variant("if [ -w a ]; then cat a > b; else sudo mkdir -p c && sudo mv d e; fi"), [2]);
  assert.deepEqual(sudoLines("const x = 1;\nexecSync('sudo rm -rf a');\n", ".mjs"), [2]);
});

test("Gegenbeweis: Kommentar und ein Wort wie pseudo werden nicht gemeldet", () => {
  assert.deepEqual(sudoLines("# sudo mkdir -p /opt/x\n  # sudo mv a b\n", ".sh"), []);
  assert.deepEqual(sudoLines("echo pseudo code\necho sudoers\n", ".sh"), []);
  assert.deepEqual(sudoLines("// sudo mv a b\n", ".mjs"), []);
  assert.deepEqual(sudoLines("# sudo im YAML-Kommentar\nname: x\n", ".yaml"), []);
});

test("Ein Treffer nennt Datei und Zeile", () => {
  const dir = fs.mkdtempSync(path.join(root, ".no-sudo-"));
  try {
    const rel = path.join(path.basename(dir), "x.sh");
    fs.writeFileSync(path.join(root, rel), "#!/usr/bin/env bash\n# sudo im Kommentar\nsudo mv a b\n");
    assert.deepEqual(violations([rel]), [`${rel}:3`]);
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
});
