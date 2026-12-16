#!/usr/bin/env node
// infrastructure-wva2t: data-ds-Wächter für Skizzen unter design/skizzen/**/*.html.
//
// Jedes Element mit `data-testid` trägt ein `data-ds`, das sagt, woraus der Worker es baut:
//   - `data-ds="<Modul>.<Baustein>"`: ein Baustein, den es in src/Client/DesignSystem/ gibt (etwa
//     `Button.overspentAction`, verschachtelt `Tokens.Colors.accent`),
//   - `data-ds="neu: <Modul>.<Baustein>"`: eine neue DS-Variante, die die Task anlegt,
//   - `data-ds="frei"`: Markup ohne Baustein.
// Ob ein Baustein reicht, entscheidet Roman bei der Freigabe; der Wächter prüft nur, dass die Angabe da ist und
// ein genannter Baustein existiert.
//
// Ein Baustein ist eine öffentliche `let`-Bindung auf der obersten Ebene einer DS-Datei (`module
// Client.DesignSystem.Button` mit `let overspentAction` auf Spalte 0) oder eines darin verschachtelten Moduls
// (`module Colors =` mit `let accent` eine Ebene tiefer). `private` zählt nicht.
//
// Exit 0 = sauber, 1 = Treffer.

import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { elements, lineAt, listSkizzen } from "./skizze-html.mjs";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(__dirname, "..");

const MODULE_LINE = /^(\s*)module\s+([\w.]+)\s*(=)?\s*$/;
const LET_LINE = /^(\s*)let\s+((?:(?:inline|rec|mutable|private)\s+)*)([A-Za-z_][\w']*)/;

/** Die Bausteine einer DS-Datei als Namen `Modul.Baustein` (bzw. `Modul.Unter.Baustein`). */
export function bausteineIn(fsSource) {
  const names = new Set();
  // Stapel offener Module: { indent der Bindungen, Name }.
  const stack = [];
  for (const line of fsSource.replace(/\r\n/g, "\n").split("\n")) {
    if (line.trim() === "" || line.trimStart().startsWith("//")) continue;
    const indent = line.length - line.trimStart().length;
    const mod = MODULE_LINE.exec(line);
    if (mod) {
      while (stack.length > 0 && stack.at(-1).bodyIndent > indent) stack.pop();
      const name = mod[2].replace(/^Client\.DesignSystem\./, "");
      // `module A.B.X` ohne `=` ist das Dateimodul, seine Bindungen stehen auf Spalte 0.
      stack.push({ bodyIndent: mod[3] ? indent + 4 : 0, name });
      continue;
    }
    while (stack.length > 0 && stack.at(-1).bodyIndent > indent) stack.pop();
    const let_ = LET_LINE.exec(line);
    if (!let_ || stack.length === 0) continue;
    if (/\bprivate\b/.test(let_[2])) continue;
    if (stack.at(-1).bodyIndent !== indent) continue;
    names.add([...stack.map((s) => s.name), let_[3]].join("."));
  }
  return names;
}

/** Alle Bausteine aus `dsDir` (jede `.fs`-Datei). */
export function loadDsCatalog(dsDir) {
  const names = new Set();
  for (const entry of fs.readdirSync(dsDir).filter((f) => f.endsWith(".fs")).sort()) {
    for (const name of bausteineIn(fs.readFileSync(path.join(dsDir, entry), "utf8"))) names.add(name);
  }
  return names;
}

const BAUSTEIN_NAME = /^[A-Z]\w*(?:\.[A-Za-z_]\w*'?)+$/;

/**
 * Treffer in einer Skizze: [{ line, testid, problem }]. Gemeldet wird ein Element mit `data-testid` ohne
 * `data-ds`, ein `data-ds` in falscher Form und ein `data-ds="Modul.Baustein"`, das es im Katalog nicht gibt.
 */
export function findDsViolations(html, catalog) {
  const line = lineAt(html);
  const hits = [];
  for (const el of elements(html)) {
    const testid = el.attrs.get("data-testid")?.value;
    const ds = el.attrs.get("data-ds");
    if (!ds) {
      if (testid !== undefined) hits.push({ line: line(el.offset), testid, problem: "data-testid ohne data-ds" });
      continue;
    }
    const value = ds.value.trim();
    const where = { line: line(el.offset), testid: testid ?? "(ohne data-testid)" };
    if (value === "frei") continue;
    const neu = /^neu:\s*(.*)$/.exec(value);
    if (neu) {
      if (!BAUSTEIN_NAME.test(neu[1])) hits.push({ ...where, problem: `data-ds="${value}": erwartet "neu: Modul.Baustein"` });
      continue;
    }
    if (!BAUSTEIN_NAME.test(value)) {
      hits.push({ ...where, problem: `data-ds="${value}": erwartet "Modul.Baustein", "neu: Modul.Baustein" oder "frei"` });
    } else if (!catalog.has(value)) {
      hits.push({ ...where, problem: `data-ds="${value}": kein solcher Baustein in src/Client/DesignSystem/` });
    }
  }
  return hits;
}

/** Prüft alle Skizzen unter `skizzenDir`: [{ file, line, testid, problem }], Pfade relativ zu `relativeTo`. */
export function checkSkizzenDs({ skizzenDir, dsDir, relativeTo = repoRoot }) {
  const catalog = loadDsCatalog(dsDir);
  const out = [];
  for (const file of listSkizzen(skizzenDir)) {
    const rel = path.relative(relativeTo, file).split(path.sep).join("/");
    for (const hit of findDsViolations(fs.readFileSync(file, "utf8"), catalog)) out.push({ file: rel, ...hit });
  }
  return out;
}

export function run(argv, log = console.log) {
  let skizzenDir = path.join(repoRoot, "design", "skizzen");
  let dsDir = path.join(repoRoot, "src", "Client", "DesignSystem");
  for (let i = 0; i < argv.length; i++) {
    if (argv[i] === "--skizzen-dir") skizzenDir = path.resolve(argv[++i]);
    else if (argv[i] === "--ds-dir") dsDir = path.resolve(argv[++i]);
  }
  const hits = checkSkizzenDs({ skizzenDir, dsDir });
  if (hits.length === 0) {
    log("data-ds-Wächter: jedes Element mit data-testid nennt einen gültigen Baustein.");
    return 0;
  }
  log(`data-ds-Wächter: ${hits.length} Treffer`);
  for (const h of hits) log(`  ${h.file}:${h.line}  [${h.testid}]  ${h.problem}`);
  return 1;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  process.exit(run(process.argv.slice(2)));
}
