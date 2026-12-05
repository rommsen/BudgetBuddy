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
//       holt kein SDK per `apk add dotnet10-sdk`.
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

test("das Dockerfile ruft die Node-Prüfung in der Frontend-Stufe vor dem Bau auf", () => {
  const stage = dockerStage(fs.readFileSync(path.join(repoRoot, "Dockerfile"), "utf8"), "frontend-build");
  const lines = stage.split("\n");
  const check = lines.findIndex((l) => /^\s*RUN\s+node\s+scripts\/check-node-engine\.mjs\b/.test(l));
  const build = lines.findIndex((l) => /^\s*RUN\s+npm\s+run\s+build\b/.test(l));
  assert.ok(check >= 0, "RUN node scripts/check-node-engine.mjs fehlt");
  assert.ok(build > check, "die Node-Prüfung muss vor npm run build laufen");
});
