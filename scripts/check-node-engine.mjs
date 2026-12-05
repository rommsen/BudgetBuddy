// scripts/check-node-engine.mjs
//
// Prüft im Docker-Bau (Stufe frontend-build, infrastructure-v8f6m), ob die Node-Version aus apk
// die Angabe `engines.node` von Vite erfüllt. Vite 8 verlangt `^20.19.0 || >=22.12.0`. Ist Node zu
// alt, endet das Skript mit Exit 1 und der Bau bricht ab, bevor `npm run build` läuft.
//
//   node scripts/check-node-engine.mjs            (liest node_modules/vite/package.json)
//
// Verstanden werden Alternativen aus `^X.Y.Z` und `>=X.Y.Z`, getrennt durch `||`. Jede andere Form
// gilt als nicht erfüllt, damit die Prüfung nie still durchläuft.

import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

function parseVersion(text) {
  const m = /^(\d+)\.(\d+)\.(\d+)/.exec(text);
  return m ? [Number(m[1]), Number(m[2]), Number(m[3])] : null;
}

function compare(a, b) {
  for (let i = 0; i < 3; i++) if (a[i] !== b[i]) return a[i] - b[i];
  return 0;
}

/// Erfüllt `version` (etwa "22.12.0") die Angabe `range` (etwa "^20.19.0 || >=22.12.0")?
export function satisfiesEngine(version, range) {
  const v = parseVersion(version);
  if (v === null || typeof range !== "string") return false;
  return range
    .split("||")
    .map((part) => part.trim())
    .some((part) => {
      const m = /^(\^|>=)(\d+\.\d+\.\d+)$/.exec(part);
      if (!m) return false;
      const min = parseVersion(m[2]);
      if (compare(v, min) < 0) return false;
      return m[1] === ">=" || v[0] === min[0];
    });
}

const isMain = process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url);
if (isMain) {
  const vitePackage = path.resolve("node_modules/vite/package.json");
  const range = JSON.parse(fs.readFileSync(vitePackage, "utf8")).engines?.node;
  const version = process.versions.node;
  if (!satisfiesEngine(version, range)) {
    console.error(`Node ${version} erfüllt engines.node von Vite (${range}) nicht.`);
    process.exit(1);
  }
  console.log(`Node ${version} erfüllt engines.node von Vite (${range}).`);
}
