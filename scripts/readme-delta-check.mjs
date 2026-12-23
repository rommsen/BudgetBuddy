#!/usr/bin/env node
// scripts/readme-delta-check.mjs
//
// Repo-lokales Gate gegen leise danebengehende README-Deltas (ADR 0040,
// infrastructure-b6kzp). Nimmt ein Paar aus README (oder context-map.md) und
// einem README_DELTA-Block (references/worker-return-format.md), wendet das
// Delta über das ECHTE Plugin-Modul (lib/readme-delta.mjs aus dem
// Agentheim-Plugin-Cache) an, prüft das Ergebnis gegen neun Kriterien und
// urteilt. Schreibt nie: das Schreiben bleibt beim Conductor (ADR 0054,
// compute-then-write).
//
// Warum das echte Modul und keine Kopie der Grammatik: lib/readme-delta.mjs
// liegt außerhalb dieses Repos, im Plugin-Cache
// (<home>/.claude/plugins/cache/agentheim/agentheim/<version>/lib/readme-delta.mjs)
// und wird beim nächsten Plugin-Update überschrieben. Eine nachgebaute
// Grammatik im Repo würde davon unbemerkt abdriften, genau der Fehler, den
// dieses Gate aufdecken soll (drei stille Fehlschläge am 2026-09-19). Die
// Versionsauflösung folgt derselben Regel wie lib/resolve-plugin-file.mjs:
// Cache-Wurzel aus os.homedir() (nie aus rohen Env-Variablen), darin das
// Semver-Maximum NUMERISCH je Feld (0.8.10 > 0.8.9 > 0.8.3, nicht lexikalisch),
// Nicht-Semver-Verzeichnisse übersprungen, keine hart kodierte Version.
//
// Exit 0: sauber. Exit 1: Delta inhaltlich abgelehnt (Prüfung + Grund
// benannt). Exit 2: das Gate konnte nicht urteilen (Plugin-Modul nicht
// gefunden, Eingabe ungültig), bewusst verschieden von Exit 1, damit ein
// Aufrufer "Gate sagt nein" von "Gate konnte nicht urteilen" unterscheiden
// kann. Kein stiller Durchlauf, kein Skip, kein Rückfall auf eine eigene
// Kopie der Grammatik.
//
// Aufruf:
//   node scripts/readme-delta-check.mjs --bc <kontext> --delta <datei|->
//
// `--delta -` liest den README_DELTA-Block (ein JSON-Array aus
// `{document, section, ops}`) von stdin. `document: "README.md"` löst auf
// `.agentheim/knowledge/contexts/<kontext>/README.md` auf (relativ zum
// aktuellen Arbeitsverzeichnis), `document: "context-map.md"` auf
// `.agentheim/knowledge/context-map.md`. Es gibt kein `--write` und keinen
// Schreibpfad in diesem Skript.

import { existsSync, readdirSync, readFileSync, statSync } from "node:fs";
import os from "node:os";
import path from "node:path";
import { pathToFileURL } from "node:url";

const SEMVER_RE = /^(\d+)\.(\d+)\.(\d+)$/;
const SECTION_HEADER_RE = /^## (.+)$/;
const COLUMN_ZERO_BULLET_RE = /^- /;
const MARKER_RE = /^<!--/;

// ---------------------------------------------------------------------------
// Plugin-Modul-Auflösung (mirrors lib/resolve-plugin-file.mjs's rule)
// ---------------------------------------------------------------------------

/** <home>/.claude/plugins/cache/agentheim/agentheim (nie aus rohen Env-Variablen). */
export function cacheRoot(homedir) {
  return path.join(homedir, ".claude", "plugins", "cache", "agentheim", "agentheim");
}

function compareSemver(a, b) {
  const pa = a.match(SEMVER_RE);
  const pb = b.match(SEMVER_RE);
  for (let i = 1; i <= 3; i++) {
    const d = Number(pa[i]) - Number(pb[i]);
    if (d !== 0) return d;
  }
  return 0;
}

/** Semver-Maximum NUMERISCH je Feld; Nicht-Semver-Namen werden übersprungen. */
export function pickNewestVersion(dirNames) {
  const versions = dirNames.filter((n) => SEMVER_RE.test(n));
  if (versions.length === 0) return null;
  return versions.reduce((best, v) => (compareSemver(v, best) > 0 ? v : best));
}

function listDirNames(root) {
  try {
    return readdirSync(root).filter((n) => {
      try {
        return statSync(path.join(root, n)).isDirectory();
      } catch {
        return false;
      }
    });
  } catch {
    return [];
  }
}

/**
 * Findet `<root>/<version>/lib/readme-delta.mjs` für die höchste Semver-
 * Version, die diese Datei tatsächlich enthält (ein halb geschriebenes
 * neueres Versionsverzeichnis kann die Auflösung so nicht brechen). Liefert
 * NIE eine eigene Kopie der Grammatik als Rückfall, nur den gefundenen Pfad
 * oder `null` mit Diagnose (durchsuchte Wurzel, gefundene Versionsverzeichnisse).
 */
export function resolveReadmeDeltaModule(root) {
  const names = listDirNames(root);
  const versions = names.filter((n) => SEMVER_RE.test(n)).sort((a, b) => compareSemver(b, a));
  for (const v of versions) {
    const candidate = path.join(root, v, "lib", "readme-delta.mjs");
    if (existsSync(candidate)) {
      return { modulePath: candidate, version: v, root, searchedVersions: versions };
    }
  }
  return { modulePath: null, version: null, root, searchedVersions: versions };
}

// ---------------------------------------------------------------------------
// Markdown-Strukturhelfer: eigenständig, unabhängig von der geladenen
// Anwend-Entscheidung des Plugin-Moduls (die kommt IMMER aus dem echten
// `applyReadmeDelta`; diese Helfer liefern nur die zusätzliche Diagnose, die
// das Modul selbst nicht exportiert).
// ---------------------------------------------------------------------------

function collapseWs(s) {
  return String(s).replace(/\s+/g, " ").trim();
}

/** `[start, end)` der Body-Zeilen eines `## `-Abschnitts, `null` wenn er fehlt. */
export function findSectionRange(lines, sectionName) {
  let start = -1;
  let end = lines.length;
  for (let i = 0; i < lines.length; i++) {
    const m = lines[i].match(SECTION_HEADER_RE);
    if (!m) continue;
    if (start === -1) {
      if (m[1].trim() === sectionName) start = i + 1;
    } else {
      end = i;
      break;
    }
  }
  return start === -1 ? null : { start, end };
}

export function allSectionHeaders(lines) {
  const heads = [];
  for (const l of lines) {
    const m = l.match(SECTION_HEADER_RE);
    if (m) heads.push(m[1].trim());
  }
  return heads;
}

/** Abschnittsende ohne abschließende Leerzeilen (der Einfügepunkt eines `append`). */
export function trimTrailingBlank(lines, start, end) {
  let at = end;
  while (at > start && lines[at - 1].trim() === "") at--;
  return at;
}

/** Zahl der Spalte-0-`- `-Zeilen in `[start, end)`. */
export function columnZeroBulletCount(lines, start, end) {
  let n = 0;
  for (let i = start; i < end; i++) if (COLUMN_ZERO_BULLET_RE.test(lines[i])) n++;
  return n;
}

/** Menge der Einrückungsbreiten aller `- `-Zeilen (jede Tiefe) in `[start, end)`. */
export function indentWidths(lines, start, end) {
  const widths = new Set();
  for (let i = start; i < end; i++) {
    const m = lines[i].match(/^(\s*)- /);
    if (m) widths.add(m[1].length);
  }
  return widths;
}

/** Erste Zeile des letzten zusammenhängenden Nicht-Leer-Blocks direkt vor `insertionPoint`. */
export function lastBlockFirstLine(lines, start, insertionPoint) {
  let i = insertionPoint - 1;
  if (i < start) return null;
  if (lines[i].trim() === "") return null;
  while (i > start && lines[i - 1].trim() !== "") i--;
  return lines[i];
}

/**
 * Spalte-0-Bullet-Blöcke in `[start, end)`: ein Bullet läuft von seiner
 * eigenen `- `-Zeile bis (ausschließlich) zur nächsten Spalte-0-`- `-Zeile,
 * einem `#`-Header, einem `<!--`-Marker oder `end`. Nur für die Diagnose in
 * Prüfung 6 (erreichbare termHeads) gebraucht, die tatsächliche
 * Anwend-Entscheidung trifft immer das geladene Plugin-Modul, nie dieser
 * Helfer.
 */
export function findBulletBlocks(lines, start, end) {
  const bullets = [];
  let i = start;
  while (i < end) {
    if (!COLUMN_ZERO_BULLET_RE.test(lines[i])) {
      i++;
      continue;
    }
    const bstart = i;
    i++;
    while (i < end && !COLUMN_ZERO_BULLET_RE.test(lines[i]) && !lines[i].startsWith("#") && !MARKER_RE.test(lines[i])) {
      i++;
    }
    let bend = i;
    while (bend > bstart + 1 && lines[bend - 1].trim() === "") bend--;
    bullets.push({ start: bstart, end: bend });
  }
  return bullets;
}

/** Der fette Begriffskopf eines Bullets, an der ersten `(` trunkiert, Leerraum kollabiert. `null` ohne fetten Kopf. */
export function termHeadOf(text) {
  const m = collapseWs(text).match(/^- \*\*(.+?)\*\*/);
  if (!m) return null;
  let head = m[1];
  const parenIdx = head.indexOf("(");
  if (parenIdx !== -1) head = head.slice(0, parenIdx);
  return collapseWs(head);
}

/** Alle über `replace` erreichbaren termHeads eines Abschnitts (nur Bullets mit fettem Kopf). */
export function reachableTermHeads(lines, start, end) {
  const heads = [];
  for (const b of findBulletBlocks(lines, start, end)) {
    const h = termHeadOf(lines.slice(b.start, b.end).join("\n"));
    if (h) heads.push(h);
  }
  return heads;
}

// ---------------------------------------------------------------------------
// Prüfung 7 (alter Wortlaut bleibt stehen) und die Liste "ganz nachlesen"
// (infrastructure-ewasy). Beide werten die Zieldatei NACH dem Anwenden des
// ganzen Deltas aus.
// ---------------------------------------------------------------------------

/** Ein Backtick-Begriff gilt als selten, wenn er nach dem Anwenden höchstens so oft (in Backticks) in der Datei steht. */
export const RARE_MAX = 3;

/** Abschnitte, deren Einträge in der Liste "ganz nachlesen" landen können. */
export const REREAD_SECTIONS = ["Key commands", "Key events", "Ereignisse"];

/** Alle Begriffe in Backticks, Leerraum kollabiert, ohne Dubletten, in Fundreihenfolge. */
export function backtickTerms(text) {
  const out = [];
  for (const m of collapseWs(text).matchAll(/`([^`]+)`/g)) {
    const t = m[1].trim();
    if (t && !out.includes(t)) out.push(t);
  }
  return out;
}

/** Alle Sätze in „…“ (schließend mit “ oder ”), Leerraum kollabiert, ohne Dubletten. */
export function quotedSentences(text) {
  const out = [];
  for (const m of collapseWs(text).matchAll(/„([^“”„]+)[“”]/g)) {
    const s = m[1].trim();
    if (s && !out.includes(s)) out.push(s);
  }
  return out;
}

/**
 * Kollabierte Fassung von `content` (wie `collapseWs`, ohne trim) plus die
 * 1-basierte Zeilennummer je Zeichen, damit ein Treffer über einen
 * Zeilenumbruch hinweg auf seine Startzeile zurückgeführt werden kann.
 */
export function collapsedWithLines(content) {
  let text = "";
  const lineAt = [];
  let line = 1;
  let pendingWs = false;
  let wsLine = 1;
  for (const ch of String(content)) {
    if (/\s/.test(ch)) {
      if (!pendingWs) wsLine = line;
      pendingWs = true;
      if (ch === "\n") line++;
      continue;
    }
    if (pendingWs && text.length > 0) {
      text += " ";
      lineAt.push(wsLine);
    }
    pendingWs = false;
    text += ch;
    for (let k = 1; k < ch.length; k++) lineAt.push(line);
    lineAt.push(line);
  }
  return { text, lineAt };
}

/** Startzeilen (1-basiert, ohne Dubletten) aller Vorkommen von `needle` im kollabierten Text. */
export function occurrenceLines(collapsed, needle) {
  const lines = [];
  if (!needle) return lines;
  let from = 0;
  for (;;) {
    const idx = collapsed.text.indexOf(needle, from);
    if (idx === -1) break;
    const l = collapsed.lineAt[idx];
    if (!lines.includes(l)) lines.push(l);
    from = idx + 1;
  }
  return lines;
}

function countOccurrences(haystack, needle) {
  if (!needle) return 0;
  let n = 0;
  let from = 0;
  for (;;) {
    const idx = haystack.indexOf(needle, from);
    if (idx === -1) return n;
    n++;
    from = idx + 1;
  }
}

/** Seltene Backtick-Begriffe aus `terms`: nach dem Anwenden 1 bis RARE_MAX Mal in Backticks im kollabierten Text. */
function rareTerms(terms, collapsedText) {
  return terms.filter((t) => {
    const n = countOccurrences(collapsedText, `\`${t}\``);
    return n >= 1 && n <= RARE_MAX;
  });
}

/**
 * Prüfung 7. `replaceOps` sind die replace-Ops EINER Zieldatei (je
 * `{section, anchor, expected}`), `allBodies` die Bodies aller Ops des ganzen
 * Deltas (über alle Dateien und Abschnitte), `contentAfter` die Zieldatei
 * nach dem Anwenden des ganzen Deltas. Liefert je Treffer
 * `{ term, kind: "begriff"|"satz", section, anchor, lines }`.
 */
export function findStaleWording({ replaceOps, allBodies, contentAfter }) {
  const collapsed = collapsedWithLines(contentAfter);
  const bodyText = collapseWs(allBodies.join("\n"));
  const hits = [];
  for (const op of replaceOps) {
    const terms = backtickTerms(op.expected).filter((t) => !bodyText.includes(t));
    for (const term of rareTerms(terms, collapsed.text)) {
      hits.push({
        term,
        kind: "begriff",
        section: op.section,
        anchor: op.anchor,
        lines: occurrenceLines(collapsed, `\`${term}\``),
      });
    }
    for (const sentence of quotedSentences(op.expected)) {
      if (bodyText.includes(sentence)) continue;
      const lines = occurrenceLines(collapsed, sentence);
      if (lines.length > 0) {
        hits.push({ term: sentence, kind: "satz", section: op.section, anchor: op.anchor, lines });
      }
    }
  }
  return hits;
}

/** Kopf eines Eintrags unter Key commands / Key events / Ereignisse: kursiv oder in Backticks, sonst `null`. */
export function entryHeadOf(text) {
  const m = collapseWs(text).match(/^- (?:\*([^*]+)\*|`([^`]+)`)/);
  if (!m) return null;
  return (m[1] ?? m[2]).trim();
}

/**
 * Liste "ganz nachlesen": jeder Eintrag (kursiver oder Backtick-Kopf) unter
 * REREAD_SECTIONS, der einen seltenen Backtick-Begriff mit `expected` oder
 * `body` eines replace teilt. Liefert `{ section, head, line, terms }`,
 * `line` 1-basiert. Ändert den Exit-Code nicht.
 */
export function findRereadEntries({ replaceOps, contentAfter }) {
  const collapsedText = collapseWs(contentAfter);
  const terms = [];
  for (const op of replaceOps) {
    for (const t of [...backtickTerms(op.expected), ...backtickTerms(op.body)]) {
      if (!terms.includes(t)) terms.push(t);
    }
  }
  const rare = rareTerms(terms, collapsedText);
  if (rare.length === 0) return [];
  const lines = String(contentAfter).split("\n");
  const entries = [];
  for (const section of REREAD_SECTIONS) {
    const range = findSectionRange(lines, section);
    if (!range) continue;
    for (const b of findBulletBlocks(lines, range.start, range.end)) {
      const block = collapseWs(lines.slice(b.start, b.end).join("\n"));
      const head = entryHeadOf(block);
      if (!head) continue;
      const shared = rare.filter((t) => block.includes(`\`${t}\``));
      if (shared.length > 0) entries.push({ section, head, line: b.start + 1, terms: shared });
    }
  }
  return entries;
}

/** Normalisiert ein `--keep`-Argument (Leerraum kollabiert, umschließende Backticks oder „…“ entfernt). */
export function normalizeKeep(value) {
  let v = collapseWs(value);
  const bt = v.match(/^`([^`]+)`$/);
  if (bt) v = bt[1].trim();
  const q = v.match(/^„(.+)[“”]$/);
  if (q) v = q[1].trim();
  return v;
}

// ---------------------------------------------------------------------------
// Handänderungen (--hand): ALT/NEU-Paare aus dem OUTCOME eines Workers.
// ---------------------------------------------------------------------------

const ALT_LINE_RE = /^\s*- ALT: ?(.*)$/;
const NEU_LINE_RE = /^\s*NEU: ?(.*)$/;

/**
 * Liest ALT/NEU-Paare aus einem OUTCOME oder ganzen RESULT-Block: eine Zeile
 * `- ALT: <text>`, direkt gefolgt von einer Zeile `NEU: <text>` (führende
 * Leerzeichen egal). Liefert `{ pairs: [{alt, neu, line}], error }`; `error`
 * ist gesetzt, wenn ein ALT ohne folgendes NEU steht (Eingabe ungültig).
 */
export function parseHandPairs(text) {
  const lines = String(text).split(/\r?\n/);
  const pairs = [];
  for (let i = 0; i < lines.length; i++) {
    const a = lines[i].match(ALT_LINE_RE);
    if (!a) continue;
    const n = i + 1 < lines.length ? lines[i + 1].match(NEU_LINE_RE) : null;
    if (!n) {
      return { pairs, error: `ALT ohne folgende Zeile "NEU: …" (Zeile ${i + 1}): „${shorten(a[1].trim())}“` };
    }
    pairs.push({ alt: a[1].trim(), neu: n[1].trim(), line: i + 1 });
    i++;
  }
  return { pairs, error: null };
}

/** Kürzt einen Text für Meldungen (Leerraum kollabiert, höchstens `max` Zeichen). */
export function shorten(text, max = 80) {
  const t = collapseWs(text);
  return t.length <= max ? t : `${t.slice(0, max - 1)}…`;
}

/** Regex, die `text` mit beliebigem Leerraum (auch Zeilenumbruch plus Einrückung) zwischen den Wörtern findet. */
function wsFlexibleRegex(text) {
  const words = collapseWs(text).split(" ").filter(Boolean);
  const escaped = words.map((w) => w.replace(/[.*+?^${}()|[\]\\]/g, "\\$&"));
  return new RegExp(escaped.join("\\s+"), "g");
}

/** Wie oft `needle` in `content` steht, Leerraum zwischen Wörtern beliebig. */
export function countFlexible(content, needle) {
  if (!collapseWs(needle)) return 0;
  return [...String(content).matchAll(wsFlexibleRegex(needle))].length;
}

/**
 * Wendet die Paare der Reihe nach auf `content` an. Jedes ALT muss im Stand
 * nach dem Delta (`content`) genau einmal stehen, sonst landet es mit seiner
 * Anzahl in `errors`. Liefert `{ content, errors: [{alt, count, line}] }`.
 */
export function applyHandPairs(content, pairs) {
  const errors = [];
  for (const p of pairs) {
    const count = countFlexible(content, p.alt);
    if (count !== 1) errors.push({ alt: p.alt, count, line: p.line });
  }
  if (errors.length > 0) return { content, errors };
  let out = String(content);
  for (const p of pairs) {
    const count = countFlexible(out, p.alt);
    if (count !== 1) {
      errors.push({ alt: p.alt, count, line: p.line });
      continue;
    }
    out = out.replace(wsFlexibleRegex(p.alt), () => p.neu);
  }
  return { content: out, errors };
}

// ---------------------------------------------------------------------------
// Prüfung 8 (nicht angeschlossen).
// ---------------------------------------------------------------------------

export const UNWIRED_TRIGGER_RE = /ohne Aufrufer in der Produktion/i;
const UNWIRED_HINT_RE = /ohne Aufrufer/i;

/**
 * Zerlegt einen Body oder NEU-Text in Sätze: ein Satz endet an „. “, „; “
 * oder am Textende. Was in runden Klammern oder in „…“ steht, gehört zum
 * Satz (dort wird nicht getrennt). Leerraum ist kollabiert.
 */
export function splitSentences(text) {
  const t = collapseWs(text);
  const out = [];
  let depth = 0;
  let start = 0;
  for (let i = 0; i < t.length; i++) {
    const ch = t[i];
    if (ch === "(" || ch === "„") depth++;
    else if ((ch === ")" || ch === "“" || ch === "”") && depth > 0) depth--;
    else if (depth === 0 && (ch === "." || ch === ";") && t[i + 1] === " ") {
      const s = t.slice(start, i + 1).trim();
      if (s) out.push(s);
      start = i + 2;
    }
  }
  const rest = t.slice(start).trim();
  if (rest) out.push(rest);
  return out;
}

/** Regex für Task-Ids `<bc>-<5 Zeichen>` zu den gegebenen BC-Namen. */
export function taskIdRegex(bcNames) {
  const alt = [...bcNames].sort((a, b) => b.length - a.length).join("|");
  return new RegExp(`(?<![\\w-])(?:${alt})-[a-z0-9]{5}(?![\\w-])`, "g");
}

/**
 * Prüfung 8. `texts` sind `{ text, source }` (Bodies und NEU-Texte; bei einem
 * NEU trägt `source.alt` das zugehörige ALT). Greift nur, wenn ein Text
 * „ohne Aufrufer in der Produktion“ trägt oder `unwired` Task-Ids nennt.
 * Betroffene Ids: `unwired`, sonst jede Id in einem Satz mit diesem Hinweis.
 * Jeder Satz, der eine betroffene Id nennt, muss „ohne Aufrufer“ tragen,
 * außer er beginnt mit einem der `keepSentences`. Liefert
 * `{ active, taskIds, hits: [{sentence, source}], usedKeeps }`.
 */
export function findUnwiredSentences({ texts, unwired = [], keepSentences = [], bcNames }) {
  const idRe = taskIdRegex(bcNames);
  const triggered = texts.some((t) => UNWIRED_TRIGGER_RE.test(collapseWs(t.text)));
  if (!triggered && unwired.length === 0) return { active: false, taskIds: [], hits: [], usedKeeps: [] };
  let taskIds = [...unwired];
  if (taskIds.length === 0) {
    for (const t of texts) {
      for (const s of splitSentences(t.text)) {
        if (!UNWIRED_TRIGGER_RE.test(s)) continue;
        for (const m of s.matchAll(idRe)) if (!taskIds.includes(m[0])) taskIds.push(m[0]);
      }
    }
  }
  const keeps = keepSentences.map((k) => collapseWs(k));
  const usedKeeps = [];
  const hits = [];
  for (const t of texts) {
    for (const s of splitSentences(t.text)) {
      const ids = [...s.matchAll(idRe)].map((m) => m[0]);
      if (!ids.some((id) => taskIds.includes(id))) continue;
      if (UNWIRED_HINT_RE.test(s)) continue;
      const keep = keeps.find((k) => s.startsWith(k));
      if (keep !== undefined) {
        if (!usedKeeps.includes(keep)) usedKeeps.push(keep);
        continue;
      }
      hits.push({ sentence: s, source: t.source });
    }
  }
  return { active: true, taskIds, hits, usedKeeps };
}

// ---------------------------------------------------------------------------
// Prüfung 9: Namen in den READMEs aller BCs, die es im Code nicht mehr gibt,
// und Ankündigungen („erst mit <Id>“), die mit der eigenen Task eintreten.
// ---------------------------------------------------------------------------

/** Was als Code zählt. `vite.config.js` gehört dazu, weil die READMEs seine Schlüssel nennen. */
export const CODE_ROOTS = ["src", "scripts", "fints-sidecar", "vite.config.js"];
const SKIPPED_DIRS = new Set(["node_modules", "fable_modules", "bin", "obj", "dist"]);
const NOT_CODE_RE = /\.(md|png|webp|ico|woff2|lock|db)$/i;
/** Die Tests dieses Gates zitieren README-Text, ein gelöschter Name lebte dort weiter. */
const OWN_TESTS_RE = /^readme-delta-/;
const WORD_RE = /[\p{L}_][\p{L}\p{N}_]*/gu;

/** Alle ganzen Wörter aus Inhalt und Dateinamen des Codes; `null`, wenn es unter `repoRoot` keinen Code gibt. */
export function collectCodeWords(repoRoot) {
  const words = new Set();
  let files = 0;
  const visit = (full, name) => {
    if (statSync(full).isDirectory()) {
      for (const n of readdirSync(full)) {
        if (!SKIPPED_DIRS.has(n) && !OWN_TESTS_RE.test(n)) visit(path.join(full, n), n);
      }
      return;
    }
    if (/\.md$/i.test(name)) return;
    files++;
    for (const m of name.matchAll(WORD_RE)) words.add(m[0]);
    if (NOT_CODE_RE.test(name)) return;
    for (const m of readFileSync(full, "utf8").matchAll(WORD_RE)) words.add(m[0]);
  };
  for (const root of CODE_ROOTS) {
    const full = path.join(repoRoot, root);
    if (existsSync(full)) visit(full, root);
  }
  return files === 0 ? null : words;
}

/** Sätze einer README mit der Zeile je Zeichen: getrennt je Absatz, Listenpunkt und Tabellenzeile, ohne Codeblöcke. */
function sentencesWithLines(content) {
  const blocks = [];
  let current = null;
  let fenced = false;
  String(content).split("\n").forEach((text, i) => {
    if (/^\s*```/.test(text)) {
      fenced = !fenced;
      current = null;
    } else if (fenced || text.trim() === "") {
      current = null;
    } else if (!current || /^\s*([-*+]|\d+\.) |^\s*\||^#/.test(text)) {
      current = { line: i + 1, lines: [text] };
      blocks.push(current);
    } else {
      current.lines.push(text);
    }
  });
  const out = [];
  for (const b of blocks) {
    const collapsed = collapsedWithLines(b.lines.join("\n"));
    let from = 0;
    for (const sentence of splitSentences(collapsed.text)) {
      const at = collapsed.text.indexOf(sentence, from);
      from = at + sentence.length;
      out.push({ sentence, lineAt: (offset) => b.line - 1 + collapsed.lineAt[at + offset] });
    }
  }
  return out;
}

/** Satz für die Meldung; ein langer nur um die Stelle `at` herum, damit der Fund im Text steht. */
function excerpt(sentence, at, max = 240) {
  if (sentence.length <= max) return sentence;
  const start = Math.max(0, Math.min(at - max / 2, sentence.length - max));
  const end = start + max;
  return `${start > 0 ? "…" : ""}${sentence.slice(start, end)}${end < sentence.length ? "…" : ""}`;
}

const DATE_SOURCE =
  "\\d{4}-\\d{2}-\\d{2}|\\d{1,2}\\.\\d{1,2}\\.\\d{4}|" +
  "(?:Januar|Februar|März|April|Mai|Juni|Juli|August|September|Oktober|November|Dezember) \\d{4}";

/** camelCase oder PascalCase mit mindestens zwei Teilen; einzelne Wörter wie `Push` sind zu mehrdeutig. */
const COMPOUND_NAME_RE = /[a-z0-9][A-Z]|[A-Z]{2}[a-z]/;

/**
 * Namen in Backticks, die in `codeWords` nicht als ganzes Wort stehen, in
 * Sätzen ohne Vermerk („nicht mehr“, „entfallen“, „gelöscht“, „bis <Datum
 * oder Task>“). Liefert `{ name, line, sentence }`, `line` 1-basiert, lange
 * Sätze als Ausschnitt um den Namen.
 */
export function findDeadNames(content, codeWords, bcNames) {
  const taskId = taskIdRegex(bcNames).source;
  const noted = new RegExp(
    `(?<!\\p{L})(?:nicht mehr|entfallen|gelöscht|bis (?:zum )?(?:${DATE_SOURCE}|\`?${taskId}))(?!\\p{L})`,
    "iu"
  );
  const hits = [];
  for (const { sentence, lineAt } of sentencesWithLines(content)) {
    if (noted.test(sentence)) continue;
    for (const span of sentence.matchAll(/`([^`]+)`/g)) {
      for (const m of span[1].matchAll(/(?<![\p{L}\p{N}_-])[A-Za-z][A-Za-z0-9]*(?![\p{L}\p{N}_-])/gu)) {
        if (!COMPOUND_NAME_RE.test(m[0]) || codeWords.has(m[0])) continue;
        const at = span.index + 1 + m.index;
        hits.push({ name: m[0], line: lineAt(at), sentence: excerpt(sentence, at) });
      }
    }
  }
  return hits;
}

/** Sätze, die eine der Task-Ids nach „erst mit“ oder „erst ab“ nennen, auch in einer Aufzählung. */
export function findOwnTaskPromises(content, taskIds) {
  if (taskIds.length === 0) return [];
  const re = new RegExp(`(?<!\\p{L})erst (?:mit|ab) (?:[\\w\`-]+(?:, | und | oder ))*\`?(?:${taskIds.join("|")})(?![\\w-])`, "iu");
  const hits = [];
  for (const { sentence, lineAt } of sentencesWithLines(content)) {
    const m = sentence.match(re);
    if (m) hits.push({ line: lineAt(m.index), sentence: excerpt(sentence, m.index) });
  }
  return hits;
}

/** Eigene Task-Ids: `--task`, sonst aus Worktree-Verzeichnis, Dateinamen `<id>.…` und `TASK_ID:` im RESULT-Block. */
export function ownTaskIds({ task, cwd, files, handText, bcNames }) {
  if (task) return [task];
  const candidates = [path.basename(cwd), ...files.map((f) => path.basename(f).split(".")[0])];
  for (const m of String(handText ?? "").matchAll(/^TASK_ID:\s*(\S+)/gm)) candidates.push(m[1]);
  const whole = new RegExp(`^${taskIdRegex(bcNames).source}$`);
  return [...new Set(candidates.filter((c) => whole.test(c)))];
}

/** Knapper, lesbarer Diff (Präfix/Suffix-getrimmt), [human-eye] only, keine Anwend-Entscheidung. */
export function simpleUnifiedDiff(label, beforeLines, afterLines) {
  let i = 0;
  const n = Math.min(beforeLines.length, afterLines.length);
  while (i < n && beforeLines[i] === afterLines[i]) i++;
  let bEnd = beforeLines.length;
  let aEnd = afterLines.length;
  while (bEnd > i && aEnd > i && beforeLines[bEnd - 1] === afterLines[aEnd - 1]) {
    bEnd--;
    aEnd--;
  }
  const removed = beforeLines.slice(i, bEnd);
  const added = afterLines.slice(i, aEnd);
  const out = [];
  out.push(`--- ${label} (vorher)`);
  out.push(`+++ ${label} (nachher)`);
  out.push(`@@ -${i + 1},${removed.length} +${i + 1},${added.length} @@`);
  for (const l of removed) out.push(`-${l}`);
  for (const l of added) out.push(`+${l}`);
  return out.join("\n");
}

// ---------------------------------------------------------------------------
// Prüfung 1 bis 6, je Op
// ---------------------------------------------------------------------------

/**
 * Wertet EINEN Op aus (die Disposition kommt vom echten Plugin-Modul, alles
 * andere ist Diagnose obendrauf). Reihenfolge folgt der Aufgabenstellung:
 * 1 Disposition, 2 Abschnitt vorhanden, 3 Einfügepunkt bei append,
 * 4 Bullet-Budget, 5 Einrückungsprofil bei replace, 6 Anker-Erreichbarkeit.
 */
export function evaluateOp({ op, disposition, section, linesBefore, rangeBefore, linesAfter }) {
  if (disposition === "merged") {
    return {
      ok: false,
      check: 1,
      reason: `Prüfung 1 (Disposition) verletzt: "merged" für Op "${op.op}" in Abschnitt "${section}": das "expected" des Ops passt nicht mehr auf den aktuellen Bullet-Extent.`,
    };
  }

  if (disposition === "appended-fallback") {
    const headers = allSectionHeaders(linesBefore);
    const list = headers.length ? headers.map((h) => `## ${h}`).join(", ") : "(keine Abschnitte gefunden)";
    return {
      ok: false,
      check: 2,
      reason: `Prüfung 2 (Abschnitt vorhanden) verletzt: Abschnitt "${section}" existiert nicht in der Zieldatei. Vorhandene Abschnitte: ${list}`,
    };
  }

  if (disposition === "anchor-missing") {
    if (!rangeBefore) {
      return {
        ok: false,
        check: 6,
        reason: `Prüfung 6 (Anker-Erreichbarkeit) verletzt: Anker "${op.anchor}" nicht erreichbar, Abschnitt "${section}" wurde nicht gefunden.`,
      };
    }
    const heads = reachableTermHeads(linesBefore, rangeBefore.start, rangeBefore.end);
    const detail = heads.length
      ? `erreichbare termHeads in "${section}": ${heads.join(", ")}`
      : `Abschnitt "${section}" ist per replace grundsätzlich nicht erreichbar (kein Bullet mit fettem Begriffskopf).`;
    return {
      ok: false,
      check: 6,
      reason: `Prüfung 6 (Anker-Erreichbarkeit) verletzt: Anker "${op.anchor}" trägt kein Bullet in "${section}". ${detail}`,
    };
  }

  if (disposition !== "applied" && disposition !== "noop-already") {
    return {
      ok: false,
      check: 1,
      reason: `Prüfung 1 (Disposition) verletzt: unbekannte Disposition "${disposition}" für Op "${op.op}" in Abschnitt "${section}".`,
    };
  }

  if (disposition === "noop-already") {
    return { ok: true };
  }

  // disposition === "applied": Prüfung 3/4/5, je nach Op-Art.
  if (!rangeBefore) {
    return {
      ok: false,
      check: 2,
      reason: `Prüfung 2 (Abschnitt vorhanden) verletzt: Abschnitt "${section}" wurde vor dem Anwenden nicht gefunden, obwohl die Disposition "applied" lautet.`,
    };
  }
  const rangeAfter = findSectionRange(linesAfter, section);
  if (!rangeAfter) {
    return {
      ok: false,
      check: 1,
      reason: `Prüfung 1 (Disposition) verletzt: Abschnitt "${section}" ist nach dem Anwenden nicht mehr auffindbar.`,
    };
  }

  if (op.op === "append") {
    const insertionPoint = trimTrailingBlank(linesBefore, rangeBefore.start, rangeBefore.end);
    const blockFirstLine = lastBlockFirstLine(linesBefore, rangeBefore.start, insertionPoint);
    if (blockFirstLine === null || !COLUMN_ZERO_BULLET_RE.test(blockFirstLine)) {
      return {
        ok: false,
        check: 3,
        reason: `Prüfung 3 (Einfügepunkt bei append) verletzt: der Einfügepunkt in "${section}" liegt hinter Fließtext, nicht hinter einem Bullet.`,
      };
    }
    const before = columnZeroBulletCount(linesBefore, rangeBefore.start, rangeBefore.end);
    const after = columnZeroBulletCount(linesAfter, rangeAfter.start, rangeAfter.end);
    if (after !== before + 1) {
      return {
        ok: false,
        check: 4,
        reason: `Prüfung 4 (Bullet-Budget) verletzt: ${before} Spalte-0-Bullets vor "append", ${after} danach (erwartet ${before + 1}) in "${section}".`,
      };
    }
    return { ok: true };
  }

  if (op.op === "replace") {
    const before = columnZeroBulletCount(linesBefore, rangeBefore.start, rangeBefore.end);
    const after = columnZeroBulletCount(linesAfter, rangeAfter.start, rangeAfter.end);
    if (after !== before) {
      return {
        ok: false,
        check: 4,
        reason: `Prüfung 4 (Bullet-Budget) verletzt: ${before} Spalte-0-Bullets vor "replace", ${after} danach (erwartet unverändert) in "${section}".`,
      };
    }
    const widthsBefore = indentWidths(linesBefore, rangeBefore.start, rangeBefore.end);
    const widthsAfter = indentWidths(linesAfter, rangeAfter.start, rangeAfter.end);
    const lost = [...widthsBefore].filter((w) => !widthsAfter.has(w));
    if (lost.length > 0) {
      return {
        ok: false,
        check: 5,
        reason: `Prüfung 5 (Einrückungsprofil) verletzt: Breite(n) [${lost.join(", ")}] in "${section}" vor "replace" vorhanden, danach verschwunden.`,
      };
    }
    return { ok: true };
  }

  // Kein Fallback für unbekannte op.op hier: main() ruft validateOpShape()
  // VOR jedem applyReadmeDelta()-Aufruf auf und weist ein unbekanntes op.op
  // (oder ein fehlendes body/anchor/expected) bereits mit Exit 2 zurück.
  // evaluateOp() sieht folglich nie eine unbekannte Op-Art; ein eigener
  // Rückfallzweig hier wäre unerreichbarer, ungetesteter Code.
}

// ---------------------------------------------------------------------------
// CLI
// ---------------------------------------------------------------------------

export function resolveDocumentPath(repoRoot, bc, document) {
  if (document === "README.md") {
    return path.join(repoRoot, ".agentheim", "knowledge", "contexts", bc, "README.md");
  }
  if (document === "context-map.md") {
    return path.join(repoRoot, ".agentheim", "knowledge", "context-map.md");
  }
  return null;
}

function parseArgs(argv) {
  const args = { bc: null, delta: null, help: false, keep: [], hand: null, unwired: [], keepSentence: [], also: [], task: null };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === "--help" || a === "-h") args.help = true;
    else if (a === "--bc") args.bc = argv[++i];
    else if (a === "--delta") args.delta = argv[++i];
    else if (a === "--keep") args.keep.push(argv[++i]);
    else if (a === "--hand") args.hand = argv[++i];
    else if (a === "--unwired") args.unwired.push(argv[++i]);
    else if (a === "--also") args.also.push(argv[++i]);
    else if (a === "--task") args.task = argv[++i];
    else if (a === "--keep-sentence") args.keepSentence.push(argv[++i]);
  }
  return args;
}

const HELP_TEXT = `readme-delta-check: Gate gegen leise danebengehende README-Deltas (ADR 0040)

Aufruf:
  node scripts/readme-delta-check.mjs --bc <kontext> --delta <datei|->
  npm run check:readme-delta -- --bc <kontext> --delta <datei|->

Optionen:
  --bc <kontext>     Bounded-Context-Name (löst "README.md" auf
                      .agentheim/knowledge/contexts/<kontext>/README.md auf)
  --delta <datei|->  Pfad zur README_DELTA-JSON-Datei, oder "-" für stdin
  --keep "<begriff>" nimmt einen Treffer aus Prüfung 7 oder 9 bewusst aus (mehrfach
                      erlaubt). Jeder genutzte --keep wird ausgegeben, ein
                      --keep ohne Treffer ist eine ungültige Eingabe (Exit 2).
  --hand <datei>     Handänderungen: OUTCOME oder ganzer RESULT-Block mit Paaren
                      aus einer Zeile "- ALT: <text>" und direkt danach
                      "NEU: <text>" (führende Leerzeichen egal). Jedes ALT muss
                      nach dem Delta genau einmal in der README stehen; die
                      Paare werden auf eine Kopie angewendet, Prüfung 7 und 8
                      laufen auf dem Endstand. Ein ALT ohne NEU ist Exit 2.
  --unwired <id>     schaltet Prüfung 8 für diese Task-Id ein (mehrfach erlaubt)
  --keep-sentence "<anfang>"
                     nimmt einen Satz, der so beginnt, aus Prüfung 8 aus
                      (mehrfach erlaubt; ohne Treffer Exit 2)
  --also <bc>=<datei>
                     rechnet für Prüfung 9 ein weiteres Delta (.json) oder
                      Handänderungen (jede andere Endung) der README eines
                      anderen BC mit (mehrfach erlaubt, der Reihe nach)
  --task <id>        eigene Task-Id für Prüfung 9; ohne Angabe aus dem
                      Worktree-Verzeichnis, den Dateinamen und TASK_ID
  --help             diese Hilfe

Prüfungen je Op: 1 Disposition, 2 Abschnitt vorhanden, 3 Einfügepunkt bei
append, 4 Bullet-Budget, 5 Einrückungsprofil bei replace, 6 Anker-Erreichbarkeit.

Prüfung 7 (alter Wortlaut bleibt stehen), nach dem Anwenden des ganzen Deltas:
  Für jedes replace sind Kandidaten die Begriffe in Backticks und die Sätze in
  „…“ aus "expected", die in keinem "body" des Deltas vorkommen. Ein Treffer ist
  ein seltener Begriff (nach dem Anwenden höchstens ${RARE_MAX}-mal in Backticks in
  der Datei) oder ein „…“-Satz, der danach noch irgendwo in der Datei steht,
  auch über Zeilenumbrüche hinweg. Ausgabe je Treffer: Begriff, Op (Abschnitt
  und Anker), Zeilennummer(n). Treffer ergeben Exit 1, außer per --keep.

  Mit --hand läuft Prüfung 7 auf dem Stand nach den Handänderungen, und jedes
  NEU zählt wie ein "body".

Prüfung 8 (nicht angeschlossen): Trägt ein body oder NEU „ohne Aufrufer in
  der Produktion“ oder ist --unwired gesetzt, muss jeder Satz aus bodies und
  NEU-Texten, der die betroffene Task-Id nennt, „ohne Aufrufer“ tragen.
  Betroffen sind die Ids aus --unwired, sonst jede Id in einem Satz mit dem
  Hinweis. Ein Satz endet an „. “, „; “ oder am Textende; was in Klammern
  oder „…“ steht, gehört zum Satz. Treffer ergeben Exit 1, außer per
  --keep-sentence.

Prüfung 9 (Namen ohne Code, eigene Task-Id), über die READMEs aller BCs nach
  Delta, --hand und --also:
  Jeder Name in Backticks aus mehreren Teilen (camelCase, PascalCase), der in
  ${CODE_ROOTS.join(", ")} nicht als ganzes Wort steht, ist
  ein Treffer (Datei, Zeile, Satz). Kein Treffer, wenn sein Satz „nicht mehr“,
  „entfallen“, „gelöscht“ oder „bis <Datum oder Task>“ sagt. --keep "<name>"
  gilt nur für diesen Lauf, der nächste meldet den Namen wieder.
  Steht die eigene Task-Id nach „erst mit“ oder „erst ab“, ist der Satz nach
  der Integration falsch. Treffer ergeben Exit 1.

Liste "ganz nachlesen" (ändert den Exit-Code nie):
  Jeder Eintrag unter ## ${REREAD_SECTIONS.join(", ## ")} mit kursivem oder
  Backtick-Kopf, der einen seltenen Backtick-Begriff mit "expected" oder "body"
  eines replace teilt, steht mit Kopf und Zeilennummer in der Liste. Jeden
  Eintrag ganz lesen und im OUTCOME mit "passt" oder "nachgezogen" nennen.

Exit-Codes:
  0  Delta sauber, kann integriert werden
  1  Delta inhaltlich abgelehnt (Prüfung + Grund in der Meldung)
  2  Gate konnte nicht urteilen (Plugin-Modul nicht gefunden, Eingabe ungültig)

Schreibt nie. Lädt IMMER das echte lib/readme-delta.mjs aus dem
Plugin-Cache (Semver-höchste Version), nie eine eigene Kopie der Grammatik.
`;

/** Textblock der Liste "ganz nachlesen" für stdout. */
export function formatRereadList(entries) {
  if (entries.length === 0) return "\nGanz nachlesen: keine Einträge\n";
  const lines = entries.map(
    (e) => `  ${e.relDoc}:${e.line} ## ${e.section}: ${e.head} (gemeinsam: ${e.terms.map((t) => `\`${t}\``).join(", ")})`
  );
  return `\nGanz nachlesen (je Eintrag "passt" oder "nachgezogen" ins OUTCOME):\n${lines.join("\n")}\n`;
}

/** Herkunft eines Satzes aus Prüfung 8 für die Meldung. */
function describeSource(source) {
  if (source.kind === "neu") return `(NEU zu ALT „${shorten(source.alt, 80)}“)`;
  if (source.op === "replace") return `(body von replace "${source.anchor}" in "${source.section}")`;
  return `(body von append in "${source.section}")`;
}

function fail2(message) {
  process.stderr.write(`${message}\n`);
  process.exit(2);
}

/**
 * Prüft die Form EINES Ops, BEVOR er an das echte applyReadmeDelta()
 * gereicht wird. Das Plugin-Modul wirft bei einer unbekannten op.op
 * (`throw new Error(...)`, lib/readme-delta.mjs) und bei fehlendem
 * body/anchor/expected (TypeError auf undefined.split, ebenda). Unabgefangen
 * wäre das ein Exit 1 mit Stack-Trace statt des benannten Exit 2, den
 * ADR 0040 für "Gate konnte nicht urteilen" vorschreibt.
 * Gibt bei ungültiger Form eine Grund-Meldung zurück, sonst null.
 */
export function validateOpShape(op, section) {
  if (!op || typeof op !== "object" || Array.isArray(op)) {
    return `Op in Abschnitt "${section}" ist kein Objekt.`;
  }
  if (op.op !== "append" && op.op !== "replace") {
    return `unbekannte Op "${op.op}" in Abschnitt "${section}" (erwartet "append" oder "replace").`;
  }
  if (typeof op.body !== "string") {
    return `Op "${op.op}" in Abschnitt "${section}" hat kein "body" (String erwartet).`;
  }
  if (op.op === "replace") {
    if (typeof op.anchor !== "string") {
      return `Op "replace" in Abschnitt "${section}" hat kein "anchor" (String erwartet).`;
    }
    if (typeof op.expected !== "string") {
      return `Op "replace" in Abschnitt "${section}" hat kein "expected" (String erwartet).`;
    }
  }
  return null;
}

/** `<bc>=<datei>` aus --also. */
function splitAlso(value) {
  const at = String(value).indexOf("=");
  return at < 1 ? { bc: null, file: null } : { bc: value.slice(0, at), file: value.slice(at + 1) };
}

/**
 * Wendet eine --also-Datei auf `content` an: `.json` als Delta (nur Einträge
 * für README.md), alles andere als ALT/NEU-Paare. Liefert `{ content }` oder
 * `{ error }`, wenn sie nicht auf den Stand passt; wirft bei ungültiger Form.
 */
function applyAlso(content, file, text, applyReadmeDelta) {
  if (!file.endsWith(".json")) {
    const { pairs, error } = parseHandPairs(text);
    if (error) throw new Error(error);
    const applied = applyHandPairs(content, pairs);
    const [first] = applied.errors;
    return first
      ? { error: `ALT „${shorten(first.alt, 160)}“ steht ${first.count}-mal in der README.` }
      : { content: applied.content };
  }
  let out = content;
  for (const { document, section, ops } of JSON.parse(text)) {
    if (document !== "README.md") continue;
    for (const op of ops) {
      const shapeError = validateOpShape(op, section);
      if (shapeError) throw new Error(shapeError);
      const { content: after, dispositions } = applyReadmeDelta(out, { section, ops: [op] });
      if (dispositions[0] !== "applied" && dispositions[0] !== "noop-already") {
        return { error: `Op "${op.op}" ${op.anchor ? `auf "${op.anchor}" ` : ""}in "${section}" ergibt "${dispositions[0]}".` };
      }
      out = after;
    }
  }
  return { content: out };
}

async function main(argv) {
  const args = parseArgs(argv);
  if (args.help) {
    process.stdout.write(HELP_TEXT);
    process.exit(0);
  }
  if (!args.bc || !args.delta) {
    fail2(`Grund: fehlende Pflichtargumente --bc und/oder --delta.\n\n${HELP_TEXT}`);
    return;
  }

  const root = cacheRoot(os.homedir());
  const resolved = resolveReadmeDeltaModule(root);
  if (!resolved.modulePath) {
    fail2(
      `Grund: kein installiertes Agentheim-Plugin gefunden, kein "lib/readme-delta.mjs" unter ` +
        `${resolved.root} in Versionsverzeichnis(sen) [${resolved.searchedVersions.join(", ") || "keine"}]. ` +
        `Kein stiller Durchlauf, kein Skip, keine eigene Kopie der Grammatik als Rückfall.`
    );
    return;
  }

  let moduleExports;
  try {
    moduleExports = await import(pathToFileURL(resolved.modulePath).href);
  } catch (err) {
    fail2(`Grund: Plugin-Modul ${resolved.modulePath} konnte nicht geladen werden: ${err.message}`);
    return;
  }
  const applyReadmeDelta = moduleExports.applyReadmeDelta;
  if (typeof applyReadmeDelta !== "function") {
    fail2(`Grund: ${resolved.modulePath} exportiert kein "applyReadmeDelta".`);
    return;
  }
  const fallbackSection = moduleExports.FALLBACK_SECTION || "Ubiquitous language";

  let deltaText;
  try {
    deltaText = args.delta === "-" ? readFileSync(0, "utf8") : readFileSync(args.delta, "utf8");
  } catch (err) {
    fail2(`Grund: README_DELTA konnte nicht gelesen werden (${args.delta}): ${err.message}`);
    return;
  }

  let entries;
  try {
    entries = JSON.parse(deltaText);
  } catch (err) {
    fail2(`Grund: README_DELTA ist kein gültiges JSON: ${err.message}`);
    return;
  }
  if (!Array.isArray(entries)) {
    fail2(`Grund: README_DELTA muss ein JSON-Array aus {document, section, ops} sein.`);
    return;
  }

  let handPairs = null;
  let handText = null;
  if (args.hand) {
    try {
      handText = readFileSync(args.hand, "utf8");
    } catch (err) {
      fail2(`Grund: Datei mit Handänderungen konnte nicht gelesen werden (${args.hand}): ${err.message}`);
      return;
    }
    const parsed = parseHandPairs(handText);
    if (parsed.error) {
      fail2(`Grund: Handänderungen ungültig: ${parsed.error}`);
      return;
    }
    handPairs = parsed.pairs;
  }

  const repoRoot = process.cwd();
  const currentContent = new Map(); // docPath -> content
  const replaceOpsByDoc = new Map(); // docPath -> [{section, anchor, expected, body}]
  const allBodies = [];
  const bodySources = []; // { text, source } für Prüfung 8
  const diffBlocks = [];

  for (const entry of entries) {
    const { document, section, ops } = entry || {};
    const docPath = resolveDocumentPath(repoRoot, args.bc, document);
    if (!docPath) {
      fail2(`Grund: unbekanntes document "${document}" (erwartet "README.md" oder "context-map.md").`);
      return;
    }
    if (!currentContent.has(docPath)) {
      if (!existsSync(docPath)) {
        fail2(`Grund: Zieldatei nicht gefunden: ${docPath}`);
        return;
      }
      currentContent.set(docPath, readFileSync(docPath, "utf8"));
    }
    const relDoc = path.relative(repoRoot, docPath);

    for (const op of ops || []) {
      const shapeError = validateOpShape(op, section);
      if (shapeError) {
        fail2(`Grund: ${shapeError}`);
        return;
      }

      const before = currentContent.get(docPath);
      const linesBefore = before.split("\n");
      const rangeBefore = findSectionRange(linesBefore, section);

      let after, dispositions;
      try {
        ({ content: after, dispositions } = applyReadmeDelta(before, { section, ops: [op] }));
      } catch (err) {
        // Sicherheitsnetz zusätzlich zu validateOpShape(): lib/readme-delta.mjs
        // liegt außerhalb dieses Repos und kann sich mit einer künftigen
        // Plugin-Version ändern; ein Wurf von dort darf trotzdem nie
        // unabgefangen als Exit 1 mit Stack-Trace nach außen dringen.
        fail2(
          `Grund: Plugin-Modul lehnte Op "${op.op}" in Abschnitt "${section}" ab: ${err.message}`
        );
        return;
      }
      const disposition = dispositions[0];
      const linesAfter = after.split("\n");

      // Diff des berührten Abschnitts (oder, wenn der Abschnitt fehlte, des
      // Fallback-Abschnitts bzw. notfalls des ganzen Dokuments), [human-eye].
      let diffRange = rangeBefore;
      let diffLabel = section;
      if (!diffRange) {
        diffRange = findSectionRange(linesBefore, fallbackSection);
        diffLabel = fallbackSection;
      }
      if (diffRange) {
        const afterRange = findSectionRange(linesAfter, diffLabel) || { start: 0, end: linesAfter.length };
        diffBlocks.push(
          simpleUnifiedDiff(
            `${relDoc} :: ## ${diffLabel}`,
            linesBefore.slice(diffRange.start, diffRange.end),
            linesAfter.slice(afterRange.start, afterRange.end)
          )
        );
      } else {
        diffBlocks.push(simpleUnifiedDiff(`${relDoc} (kein Abschnitt gefunden)`, linesBefore, linesAfter));
      }

      const result = evaluateOp({ op, disposition, section, linesBefore, rangeBefore, linesAfter });
      if (!result.ok) {
        process.stdout.write(`Plugin-Version: ${resolved.version}\n\n`);
        process.stdout.write(diffBlocks.join("\n\n") + "\n");
        process.stderr.write(`${result.reason}\n`);
        process.exit(1);
        return;
      }

      currentContent.set(docPath, after);
      allBodies.push(op.body);
      bodySources.push({
        text: op.body,
        source: { kind: "body", op: op.op, anchor: op.anchor, section },
      });
      if (op.op === "replace") {
        if (!replaceOpsByDoc.has(docPath)) replaceOpsByDoc.set(docPath, []);
        replaceOpsByDoc.get(docPath).push({ section, anchor: op.anchor, expected: op.expected, body: op.body });
      }
    }
  }

  // Handänderungen auf eine Kopie der README anwenden (Stand nach dem Delta).
  if (handPairs) {
    const readmePath = resolveDocumentPath(repoRoot, args.bc, "README.md");
    if (!currentContent.has(readmePath)) {
      if (!existsSync(readmePath)) {
        fail2(`Grund: Zieldatei nicht gefunden: ${readmePath}`);
        return;
      }
      currentContent.set(readmePath, readFileSync(readmePath, "utf8"));
    }
    const applied = applyHandPairs(currentContent.get(readmePath), handPairs);
    if (applied.errors.length > 0) {
      process.stdout.write(`Plugin-Version: ${resolved.version}\n\n`);
      process.stdout.write(diffBlocks.join("\n\n") + "\n");
      const lines = applied.errors.map(
        (e) => `  „${shorten(e.alt, 160)}“ steht ${e.count}-mal in der README (Zeile ${e.line} der Hand-Datei)`
      );
      process.stderr.write(
        `Handänderungen: jedes ALT muss nach dem Delta genau einmal in der README stehen:\n${lines.join("\n")}\n`
      );
      process.exit(1);
      return;
    }
    currentContent.set(readmePath, applied.content);
    // NEU-Texte zählen für Prüfung 7 wie bodies; Quelle der Kandidaten bleiben die "expected" des Deltas.
    for (const p of handPairs) {
      allBodies.push(p.neu);
      bodySources.push({ text: p.neu, source: { kind: "neu", alt: p.alt } });
    }
  }

  // Prüfung 8 (nicht angeschlossen) über alle bodies und NEU-Texte.
  const contextsDir = path.join(repoRoot, ".agentheim", "knowledge", "contexts");
  const bcNames = new Set([args.bc]);
  if (existsSync(contextsDir)) for (const n of listDirNames(contextsDir)) bcNames.add(n);
  const unwired = findUnwiredSentences({
    texts: bodySources,
    unwired: args.unwired,
    keepSentences: args.keepSentence,
    bcNames: [...bcNames],
  });
  const keepSentences = args.keepSentence.map((k) => collapseWs(k));
  const unusedKeepSentences = keepSentences.filter((k) => !unwired.usedKeeps.includes(k));
  if (unusedKeepSentences.length > 0) {
    fail2(
      `Grund: --keep-sentence ohne Treffer in Prüfung 8: ${unusedKeepSentences.map((k) => `"${k}"`).join(", ")}. ` +
        `Tote Ausnahmen werden nicht angenommen.`
    );
    return;
  }

  // Prüfung 9 über die READMEs aller BCs, im Endstand samt --also.
  const finalReadmes = new Map(); // docPath -> content
  for (const bc of bcNames) {
    const readmePath = resolveDocumentPath(repoRoot, bc, "README.md");
    if (currentContent.has(readmePath)) finalReadmes.set(readmePath, currentContent.get(readmePath));
    else if (existsSync(readmePath)) finalReadmes.set(readmePath, readFileSync(readmePath, "utf8"));
  }
  for (const value of args.also) {
    const { bc, file } = splitAlso(value);
    const readmePath = bc && resolveDocumentPath(repoRoot, bc, "README.md");
    if (!finalReadmes.has(readmePath)) {
      fail2(`Grund: --also "${value}" ungültig, erwartet <bc>=<datei> mit einem BC, der eine README hat.`);
      return;
    }
    let result;
    try {
      result = applyAlso(finalReadmes.get(readmePath), file, readFileSync(file, "utf8"), applyReadmeDelta);
    } catch (err) {
      fail2(`Grund: --also "${value}" konnte nicht gelesen oder angewendet werden: ${err.message}`);
      return;
    }
    if (result.error) {
      process.stderr.write(`--also ${bc}: ${result.error}\nDiese Datei zuerst mit --bc ${bc} prüfen.\n`);
      process.exit(1);
      return;
    }
    finalReadmes.set(readmePath, result.content);
  }
  const codeWords = collectCodeWords(repoRoot);
  if (!codeWords) {
    fail2(`Grund: kein Code unter ${CODE_ROOTS.join(", ")} in ${repoRoot}, Prüfung 9 kann nicht urteilen.`);
    return;
  }
  const taskIds = ownTaskIds({
    task: args.task,
    cwd: repoRoot,
    files: [args.delta, args.hand ?? ""],
    handText,
    bcNames: [...bcNames],
  });
  const taskIdShape = new RegExp(`^${taskIdRegex([...bcNames]).source}$`);
  if (args.task && !taskIdShape.test(args.task)) {
    fail2(`Grund: --task "${args.task}" ist keine Task-Id (<bc>-<5 Zeichen>).`);
    return;
  }
  const deadNames = [];
  const promises = [];
  for (const [docPath, content] of finalReadmes) {
    const relDoc = path.relative(repoRoot, docPath);
    for (const h of findDeadNames(content, codeWords, [...bcNames])) deadNames.push({ ...h, relDoc });
    for (const h of findOwnTaskPromises(content, taskIds)) promises.push({ ...h, relDoc });
  }

  // Prüfung 7 und Liste "ganz nachlesen", über den Endzustand jeder Zieldatei.
  const hits = [];
  const reread = [];
  for (const [docPath, replaceOps] of replaceOpsByDoc) {
    const contentAfter = currentContent.get(docPath);
    const relDoc = path.relative(repoRoot, docPath);
    for (const h of findStaleWording({ replaceOps, allBodies, contentAfter })) hits.push({ ...h, relDoc });
    for (const e of findRereadEntries({ replaceOps, contentAfter })) reread.push({ ...e, relDoc });
  }
  const keeps = args.keep.map(normalizeKeep);
  const unusedKeeps = keeps.filter(
    (k) => !hits.some((h) => h.term === k) && !deadNames.some((h) => h.name === k)
  );
  if (unusedKeeps.length > 0) {
    fail2(
      `Grund: --keep ohne Treffer in Prüfung 7 und 9: ${unusedKeeps.map((k) => `"${k}"`).join(", ")}. ` +
        `Tote Ausnahmen werden nicht angenommen.`
    );
    return;
  }
  const remaining = hits.filter((h) => !keeps.includes(h.term));
  const remainingNames = deadNames.filter((h) => !keeps.includes(h.name));

  process.stdout.write(`Plugin-Version: ${resolved.version}\n\n`);
  process.stdout.write(diffBlocks.join("\n\n") + "\n");
  if (handPairs) process.stdout.write(`\nHandänderungen: ${handPairs.length} Paare angewendet\n`);
  if (unwired.active) {
    process.stdout.write(`\nPrüfung 8 (nicht angeschlossen) für: ${unwired.taskIds.join(", ") || "keine Task-Id gefunden"}\n`);
  }
  process.stdout.write(
    `\nPrüfung 9: ${finalReadmes.size} READMEs, ` +
      (taskIds.length > 0
        ? `eigene Task-Id ${taskIds.join(", ")}\n`
        : `eigene Task-Id unbekannt, --task <id> angeben („erst mit <id>“ ist ungeprüft)\n`)
  );
  for (const k of unwired.usedKeeps) process.stdout.write(`\n--keep-sentence genutzt: "${k}"`);
  if (unwired.usedKeeps.length > 0) process.stdout.write("\n");
  for (const k of keeps) process.stdout.write(`\n--keep genutzt: "${k}"`);
  if (keeps.length > 0) process.stdout.write("\n");
  process.stdout.write(formatRereadList(reread));

  let failed = false;
  if (remaining.length > 0) {
    const lines = remaining.map(
      (h) =>
        `  ${h.kind === "satz" ? `„${h.term}“` : `\`${h.term}\``} aus replace "${h.anchor}" in "${h.section}" ` +
        `steht noch in ${h.relDoc} Zeile ${h.lines.join(", ")}`
    );
    process.stderr.write(
      `Prüfung 7 (alter Wortlaut bleibt stehen) verletzt:\n${lines.join("\n")}\n` +
        `Jede Fundstelle nachziehen oder bewusst per --keep "<begriff>" ausnehmen (Grund ins OUTCOME).\n`
    );
    failed = true;
  }
  if (unwired.hits.length > 0) {
    process.stderr.write(`Prüfung 8 (nicht angeschlossen) verletzt, Task-Id(s) ${unwired.taskIds.join(", ")}:\n`);
    for (const h of unwired.hits) process.stderr.write(`  „${h.sentence}“\n    ${describeSource(h.source)}\n`);
    process.stderr.write(
      `Jeder Satz über die nicht angeschlossene Fähigkeit sagt „ohne Aufrufer“ (mit der Task-Id des Anschlusses); ` +
        `eine begründete Ausnahme per --keep-sentence "<anfang>" (Grund ins OUTCOME).\n`
    );
    failed = true;
  }
  const place = (h) => `${h.relDoc} Zeile ${h.line}: „${h.sentence}“`;
  if (remainingNames.length > 0) {
    process.stderr.write(
      `Prüfung 9 (Namen ohne Code) verletzt:\n` +
        remainingNames.map((h) => `  \`${h.name}\` in ${place(h)}\n`).join("") +
        `Den Satz kürzen oder nachziehen; nur wenn die Geschichte noch hilft, ein Vermerk im selben Satz ` +
        `(„entfallen“, „nicht mehr“, „gelöscht“, „bis <Datum oder Task>“). Steht die Änderung in der Datei ` +
        `eines anderen BC, diese per --also <bc>=<datei> mitgeben. --keep "<name>" gilt nur für diesen Lauf.\n`
    );
    failed = true;
  }
  if (promises.length > 0) {
    process.stderr.write(
      `Prüfung 9 (eigene Task-Id) verletzt, nach der Integration gilt der Satz schon:\n` +
        promises.map((h) => `  ${place(h)}\n`).join("")
    );
    failed = true;
  }
  process.exit(failed ? 1 : 0);
}

const isMain = (() => {
  try {
    return pathToFileURL(process.argv[1]).href === import.meta.url;
  } catch {
    return false;
  }
})();

if (isMain) {
  main(process.argv.slice(2));
}
