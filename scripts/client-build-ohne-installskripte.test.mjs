// scripts/client-build-ohne-installskripte.test.mjs
//
// Wächter für infrastructure-v8f6m. Der Deploy vom 2026-12-05 brach im Docker-Bau ab, Stufe
// frontend-build, Schritt `npm install`: vite-plugin-fable 0.2.1 baute im `postinstall` seinen
// Fable.Daemon per `dotnet publish`, und das SDK 10.0.404 aus `apk add dotnet10-sdk` kannte die
// Option `--strict-indentation+` aus dem `Directory.Build.props` des Pakets nicht mehr
// (FSC : error FS0243). Seit 0.3.0 liefert das Paket den Compiler vorgebaut aus.
//
// Geprüft wird:
//   (a) node_modules/vite-plugin-fable hat kein Installationsskript, keine .fsproj und kein
//       Directory.Build.props (nichts, was beim Installieren gegen das SDK kompiliert);
//   (b) das Dockerfile installiert in der Stufe frontend-build mit `npm ci --ignore-scripts` und
//       holt kein SDK per `apk add dotnet10-sdk`;
//   (c) die Node-Prüfung läuft in der Stufe vor dem Bau und versteht die `engines.node`-Angabe des
//       installierten Vite;
//   (d) jede Datei, die `vite.config.js` relativ einbindet, wird in der Stufe vor dem Bau kopiert und
//       steht nicht in `.dockerignore`.
// (c) und (d) fallen sonst erst beim Deploy auf: der Docker-Bau läuft nicht im Gate.
//
//   npm run test:scripts -- scripts/client-build-ohne-installskripte.test.mjs
//
// Braucht keinen Browser und keinen Vite-Build.

import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { satisfiesEngine } from "./check-node-engine.mjs";

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, "..");

const INSTALL_SCRIPTS = ["preinstall", "install", "postinstall"];

/// Was im Paketverzeichnis beim Installieren kompilieren könnte. Leere Liste heißt: nichts.
export function installTimeBuildProblems(packageDir) {
  const problems = [];
  const manifest = JSON.parse(fs.readFileSync(path.join(packageDir, "package.json"), "utf8"));
  for (const name of INSTALL_SCRIPTS) {
    if (manifest.scripts && Object.hasOwn(manifest.scripts, name)) {
      problems.push(`package.json hat das Skript "${name}": ${manifest.scripts[name]}`);
    }
  }
  const walk = (dir) => {
    for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
      const full = path.join(dir, entry.name);
      // Eigene Abhängigkeiten des Pakets gehören nicht zu ihm.
      if (entry.isDirectory()) {
        if (entry.name !== "node_modules") walk(full);
      } else if (entry.name.endsWith(".fsproj") || entry.name === "Directory.Build.props") {
        problems.push(`im Paket liegt ${path.relative(packageDir, full)}`);
      }
    }
  };
  walk(packageDir);
  return problems;
}

/// Der Text der Stufe `AS <name>`: ab ihrer FROM-Zeile bis zum nächsten FROM, ohne Kommentarzeilen,
/// Fortsetzungszeilen zusammengezogen. null, wenn es die Stufe nicht gibt.
export function dockerStage(dockerfile, name) {
  const lines = dockerfile.replace(/\\\r?\n/g, " ").split(/\r?\n/);
  const start = lines.findIndex((l) => new RegExp(`^\\s*FROM\\s.+\\sAS\\s+${name}\\s*$`, "i").test(l));
  if (start < 0) return null;
  const rest = lines.slice(start);
  const next = rest.slice(1).findIndex((l) => /^\s*FROM\s/i.test(l));
  return (next < 0 ? rest : rest.slice(0, next + 1)).filter((l) => !/^\s*#/.test(l)).join("\n");
}

/// Verstöße der Stufe frontend-build gegen den Installationsweg ohne Skripte.
export function frontendStageProblems(dockerfile) {
  const stage = dockerStage(dockerfile, "frontend-build");
  if (stage === null) return ["keine Stufe AS frontend-build"];
  const problems = [];
  const runs = stage.split("\n").filter((l) => /^\s*RUN\s/i.test(l));
  if (!runs.some((l) => /\bnpm\s+ci\b/.test(l) && /--ignore-scripts\b/.test(l))) {
    problems.push("kein RUN npm ci --ignore-scripts");
  }
  if (runs.some((l) => /\bnpm\s+(install|i)\b/.test(l))) {
    problems.push("RUN npm install führt Installationsskripte aus");
  }
  if (runs.some((l) => /\bapk\s+add\b/.test(l) && /\bdotnet10-sdk\b/.test(l))) {
    problems.push("apk add dotnet10-sdk holt das SDK ohne feste Quelle");
  }
  return problems;
}

test("vite-plugin-fable kompiliert beim Installieren nichts", () => {
  const dir = path.join(repoRoot, "node_modules", "vite-plugin-fable");
  assert.ok(fs.existsSync(dir), "node_modules/vite-plugin-fable fehlt, erst npm install");
  assert.deepEqual(installTimeBuildProblems(dir), []);
});

test("das Dockerfile installiert die Frontend-Stufe mit npm ci --ignore-scripts und ohne dotnet10-sdk aus apk", () => {
  const dockerfile = fs.readFileSync(path.join(repoRoot, "Dockerfile"), "utf8");
  assert.deepEqual(frontendStageProblems(dockerfile), []);
});

test("Gegenbeweis: ein Paket wie vite-plugin-fable 0.2.1 wird gemeldet", () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "bb-vpf-"));
  try {
    fs.writeFileSync(
      path.join(dir, "package.json"),
      JSON.stringify({ name: "vite-plugin-fable", version: "0.2.1", scripts: { postinstall: "dotnet publish Fable.Daemon" } }),
    );
    fs.writeFileSync(path.join(dir, "Directory.Build.props"), "<Project />");
    fs.mkdirSync(path.join(dir, "Fable.Daemon"));
    fs.writeFileSync(path.join(dir, "Fable.Daemon", "Fable.Daemon.fsproj"), "<Project />");
    fs.mkdirSync(path.join(dir, "node_modules", "dep"), { recursive: true });
    fs.writeFileSync(path.join(dir, "node_modules", "dep", "Fremd.fsproj"), "<Project />");
    const problems = installTimeBuildProblems(dir);
    assert.equal(problems.length, 3, problems.join("\n"));
    assert.match(problems[0], /postinstall/);
    assert.ok(problems.some((p) => p.endsWith("Directory.Build.props")));
    assert.ok(problems.some((p) => p.endsWith("Fable.Daemon.fsproj")));
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
});

test("Gegenbeweis: das Dockerfile vor infrastructure-v8f6m wird gemeldet", () => {
  const alt = [
    "FROM node:22-alpine AS frontend-build",
    "RUN apk add --no-cache dotnet10-sdk",
    "# RUN npm ci --ignore-scripts",
    "RUN npm install",
    "RUN npm run build",
    "FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS backend-build",
    "RUN npm ci --ignore-scripts",
  ].join("\n");
  assert.deepEqual(frontendStageProblems(alt), [
    "kein RUN npm ci --ignore-scripts",
    "RUN npm install führt Installationsskripte aus",
    "apk add dotnet10-sdk holt das SDK ohne feste Quelle",
  ]);
});

test("npm ci --ignore-scripts über eine Fortsetzungszeile zählt", () => {
  const mit = ["FROM x AS frontend-build", "RUN npm ci \\", "    --ignore-scripts"].join("\n");
  assert.deepEqual(frontendStageProblems(mit), []);
});

test("die Node-Prüfung im Dockerfile folgt engines.node von Vite 8", () => {
  const range = "^20.19.0 || >=22.12.0";
  assert.equal(satisfiesEngine("20.19.0", range), true);
  assert.equal(satisfiesEngine("20.18.9", range), false);
  assert.equal(satisfiesEngine("21.7.3", range), false);
  assert.equal(satisfiesEngine("22.11.0", range), false);
  assert.equal(satisfiesEngine("22.12.0", range), true);
  assert.equal(satisfiesEngine("24.1.0", range), true);
  assert.equal(satisfiesEngine("18.20.0", range), false);
  // Unbekannte Form oder fehlende Angabe gilt als nicht erfüllt.
  assert.equal(satisfiesEngine("24.1.0", "~22"), false);
  assert.equal(satisfiesEngine("24.1.0", undefined), false);
});

/// Verstöße der Stufe frontend-build gegen "Node-Prüfung vor dem Bau".
export function nodeCheckProblems(dockerfile) {
  const stage = dockerStage(dockerfile, "frontend-build");
  if (stage === null) return ["keine Stufe AS frontend-build"];
  const lines = stage.split("\n");
  const check = lines.findIndex((l) => /^\s*RUN\s+node\s+scripts\/check-node-engine\.mjs\b/.test(l));
  const build = lines.findIndex((l) => /^\s*RUN\s+npm\s+run\s+build\b/.test(l));
  if (check < 0) return ["RUN node scripts/check-node-engine.mjs fehlt"];
  if (build >= 0 && build < check) return ["die Node-Prüfung muss vor npm run build laufen"];
  return [];
}

test("das Dockerfile ruft die Node-Prüfung in der Frontend-Stufe vor dem Bau auf", () => {
  assert.deepEqual(nodeCheckProblems(fs.readFileSync(path.join(repoRoot, "Dockerfile"), "utf8")), []);
});

test("Gegenbeweis: fehlende oder zu späte Node-Prüfung wird gemeldet", () => {
  const ohne = ["FROM x AS frontend-build", "RUN npm ci --ignore-scripts", "RUN npm run build"].join("\n");
  assert.deepEqual(nodeCheckProblems(ohne), ["RUN node scripts/check-node-engine.mjs fehlt"]);
  const spaet = ["FROM x AS frontend-build", "RUN npm run build", "RUN node scripts/check-node-engine.mjs"].join("\n");
  assert.deepEqual(nodeCheckProblems(spaet), ["die Node-Prüfung muss vor npm run build laufen"]);
  // Eine Prüfung in einer anderen Stufe zählt nicht.
  const fremd = ["FROM x AS frontend-build", "RUN npm run build", "FROM y AS z", "RUN node scripts/check-node-engine.mjs"].join("\n");
  assert.deepEqual(nodeCheckProblems(fremd), ["RUN node scripts/check-node-engine.mjs fehlt"]);
});

// Die Prüfung im Dockerfile liest `engines.node` aus dem installierten Vite. Eine Form, die
// `satisfiesEngine` nicht versteht (etwa ">=22"), gilt als nicht erfüllt und bräche erst den Docker-Bau
// beim Deploy ab. Deshalb hier die echte Angabe, nicht nur die fest eingetragene oben.
test("check-node-engine versteht die engines.node-Angabe des installierten Vite", () => {
  const range = JSON.parse(fs.readFileSync(path.join(repoRoot, "node_modules", "vite", "package.json"), "utf8")).engines?.node;
  assert.equal(typeof range, "string", "Vite nennt engines.node");
  for (const part of range.split("||").map((p) => p.trim())) {
    assert.match(part, /^(\^|>=)\d+\.\d+\.\d+$/, `Form "${part}" versteht check-node-engine.mjs nicht`);
  }
  // Eine sehr hohe Version erfüllt jede Angabe mit einer Alternative ">=".
  assert.equal(satisfiesEngine("999.0.0", range), true, `keine nach oben offene Alternative in "${range}"`);
});

/// Relative Importe einer Konfigurationsdatei, als Pfade ab Repo-Wurzel ("scripts/x.mjs").
export function relativeImports(source) {
  return [...source.matchAll(/^\s*import\s[^'"]*['"](\.{1,2}\/[^'"]+)['"]/gm)].map((m) => path.posix.normalize(m[1]));
}

/// Trifft eine Zeile aus .dockerignore den Pfad? Verstanden werden Ordner ("scripts/"), genaue Pfade
/// und Muster mit `*` und `**`. Ausnahmen mit `!` gibt es in dieser Datei nicht; kommt eine dazu, schlägt
/// der Test unten fehl.
export function dockerignoreHits(ignoreText, file) {
  return ignoreText
    .split(/\r?\n/)
    .map((l) => l.trim())
    .filter((l) => l !== "" && !l.startsWith("#"))
    .filter((pattern) => {
      const bare = pattern.replace(/^\//, "").replace(/\/$/, "");
      const rx = bare
        .split("**/")
        .map((seg) => seg.replace(/[.+^${}()|[\]\\]/g, "\\$&").replace(/\*/g, "[^/]*"))
        .join("(?:.*/)?");
      return new RegExp(`^${rx}(?:/.*)?$`).test(file);
    });
}

/// Dateien, die vite.config.js einbindet, die aber im Bau der Stufe frontend-build fehlen würden.
export function configImportProblems(dockerfile, viteConfig, ignoreText) {
  const stage = dockerStage(dockerfile, "frontend-build");
  if (stage === null) return ["keine Stufe AS frontend-build"];
  const lines = stage.split("\n");
  const build = lines.findIndex((l) => /^\s*RUN\s+npm\s+run\s+build\b/.test(l));
  const copied = lines
    .slice(0, build < 0 ? lines.length : build)
    .filter((l) => /^\s*COPY\s/i.test(l) && !/--from=/.test(l))
    .flatMap((l) => l.trim().split(/\s+/).slice(1, -1))
    .map((src) => path.posix.normalize(src).replace(/\/$/, ""));
  const problems = [];
  for (const file of relativeImports(viteConfig)) {
    if (!copied.some((src) => src === "." || file === src || file.startsWith(`${src}/`))) {
      problems.push(`${file} wird vor npm run build nicht kopiert`);
    }
    const hits = dockerignoreHits(ignoreText, file);
    if (hits.length > 0) problems.push(`${file} steht in .dockerignore (${hits.join(", ")})`);
  }
  return problems;
}

test("jede Datei, die vite.config.js einbindet, liegt beim Bau in der Frontend-Stufe", () => {
  const read = (name) => fs.readFileSync(path.join(repoRoot, name), "utf8");
  const ignore = read(".dockerignore");
  assert.ok(!/^\s*!/m.test(ignore), ".dockerignore hat eine Ausnahme mit !, dockerignoreHits kennt die nicht");
  const config = read("vite.config.js");
  assert.ok(relativeImports(config).length >= 1, "vite.config.js bindet simplejson-list-fix.mjs relativ ein");
  assert.deepEqual(configImportProblems(read("Dockerfile"), config, ignore), []);
});

test("Gegenbeweis: ein nicht kopierter oder ignorierter Import von vite.config.js wird gemeldet", () => {
  const config = "import { defineConfig } from 'vite';\nimport fix from './scripts/simplejson-list-fix.mjs';\n";
  const ohne = ["FROM x AS frontend-build", "COPY vite.config.js ./", "RUN npm run build", "COPY scripts/simplejson-list-fix.mjs ./scripts/"].join("\n");
  assert.deepEqual(configImportProblems(ohne, config, ""), ["scripts/simplejson-list-fix.mjs wird vor npm run build nicht kopiert"]);
  const mit = ["FROM x AS frontend-build", "COPY scripts/simplejson-list-fix.mjs ./scripts/", "RUN npm run build"].join("\n");
  assert.deepEqual(configImportProblems(mit, config, ""), []);
  const ordner = ["FROM x AS frontend-build", "COPY scripts ./scripts", "RUN npm run build"].join("\n");
  assert.deepEqual(configImportProblems(ordner, config, ""), []);
  assert.deepEqual(configImportProblems(mit, config, "scripts/\n"), ["scripts/simplejson-list-fix.mjs steht in .dockerignore (scripts/)"]);
  assert.deepEqual(configImportProblems(mit, config, "**/*.mjs\n"), ["scripts/simplejson-list-fix.mjs steht in .dockerignore (**/*.mjs)"]);
  assert.deepEqual(configImportProblems(mit, config, "*.md\nnode_modules/\n**/fable_modules/\n"), []);
});
