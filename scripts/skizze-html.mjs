// infrastructure-wva2t: Leser für Skizzen unter design/skizzen/<task-id>/<ansicht>.html.
//
// Die Wächter (tailwind-class-guard.mjs, token-guard.mjs, skizze-ds-guard.mjs) und der CSS-Build (skizze.mjs)
// lesen F# über ihre eigenen Leser; für die HTML-Skizzen reicht dieser kleine Leser für `class`- und
// `style`-Attribute, `<style>`-Blöcke und die Attribute der Elemente. Kein HTML-Parser: Skizzen sind von Hand oder
// vom Conductor geschriebenes, schlichtes Markup.
//
// Alle Funde tragen den Offset im Original, damit die Wächter Zeilen nennen können. HTML-Kommentare zählen nie,
// der Inhalt von `<script>` zählt nicht als Markup.

import fs from "node:fs";
import path from "node:path";

/** Ersetzt jedes Zeichen außer Zeilenumbrüchen durch ein Leerzeichen (Offsets und Zeilen bleiben gleich). */
export const blank = (s) => s.replace(/[^\n]/g, " ");

/** Zeilennummer (ab 1) zu einem Offset in `source`. */
export function lineAt(source) {
  const starts = [0];
  for (let i = 0; i < source.length; i++) if (source[i] === "\n") starts.push(i + 1);
  return (offset) => {
    let lo = 0;
    let hi = starts.length - 1;
    while (lo < hi) {
      const mid = (lo + hi + 1) >> 1;
      if (starts[mid] <= offset) lo = mid;
      else hi = mid - 1;
    }
    return lo + 1;
  };
}

/** Das HTML ohne Kommentare (gleiche Länge). */
export const withoutComments = (html) => html.replace(/<!--[\s\S]*?(?:-->|$)/g, blank);

const STYLE_BLOCK = /(<style\b([^>]*)>)([\s\S]*?)<\/style>/gi;
const SCRIPT_BLOCK = /(<script\b[^>]*>)([\s\S]*?)<\/script>/gi;

/** Hat ein Start-Tag (Attributtext) das Attribut `data-neu-token`? */
const isNeuTokenTag = (attrs) => /(?:^|\s)data-neu-token(?=[\s=/>]|$)/i.test(attrs);

/**
 * Alle `<style>`-Blöcke: [{ css, offset, neuToken }]. `offset` zeigt auf den Anfang des Inhalts, `neuToken` ist
 * wahr für den Block `<style data-neu-token>`, in dem allein eine Skizze neue Tokens mit Literalen definiert.
 */
export function styleBlocks(html) {
  const text = withoutComments(html);
  const out = [];
  for (const m of text.matchAll(STYLE_BLOCK)) {
    out.push({ css: m[3], offset: m.index + m[1].length, neuToken: isNeuTokenTag(m[2]) });
  }
  return out;
}

/** Der Inhalt aller `data-neu-token`-Blöcke, aneinandergehängt (für den CSS-Build und den Klassen-Wächter). */
export const neuTokenCss = (html) =>
  styleBlocks(html)
    .filter((b) => b.neuToken)
    .map((b) => b.css)
    .join("\n");

/** Das Markup ohne Kommentare und ohne den Inhalt von `<style>` und `<script>` (gleiche Länge). */
export function markupOnly(html) {
  return withoutComments(html)
    .replace(STYLE_BLOCK, (all, open, _attrs, css) => open + blank(css) + all.slice(open.length + css.length))
    .replace(SCRIPT_BLOCK, (all, open, js) => open + blank(js) + all.slice(open.length + js.length));
}

const ATTR = /([^\s=/>"']+)(?:\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s>"']+)))?/g;

/**
 * Alle Start-Tags im Markup: [{ tag, offset, attrs: Map<name, { value, offset }> }]. `offset` beim Attribut zeigt
 * auf den Anfang des Werts. Namen sind klein geschrieben.
 */
export function elements(html) {
  const text = markupOnly(html);
  const out = [];
  for (const m of text.matchAll(/<([a-zA-Z][\w-]*)((?:"[^"]*"|'[^']*'|[^'">])*)>/g)) {
    const attrText = m[2];
    const base = m.index + 1 + m[1].length;
    const attrs = new Map();
    for (const a of attrText.matchAll(ATTR)) {
      const value = a[2] ?? a[3] ?? a[4] ?? "";
      const quote = a[2] !== undefined ? '"' : a[3] !== undefined ? "'" : null;
      const valueStart = quote ? a[0].indexOf(quote, a[1].length) + 1 : a[0].length - value.length;
      attrs.set(a[1].toLowerCase(), { value, offset: base + a.index + valueStart });
    }
    out.push({ tag: m[1].toLowerCase(), offset: m.index, attrs });
  }
  return out;
}

/** Jeder Wert eines Attributs `name` im Markup: [{ value, offset }]. */
export function attributeValues(html, name) {
  return elements(html)
    .map((el) => el.attrs.get(name))
    .filter(Boolean);
}

/** Die Klassen aller `class`-Attribute: [{ token, offset }]. */
export function classTokens(html) {
  const out = [];
  for (const { value, offset } of attributeValues(html, "class")) {
    for (const m of value.matchAll(/\S+/g)) out.push({ token: m[0], offset: offset + m.index });
  }
  return out;
}

/** Alle Skizzen-Dateien unter `skizzenDir` (rekursiv, `.html`), sortiert. Fehlt das Verzeichnis: leer. */
export function listSkizzen(skizzenDir) {
  if (!fs.existsSync(skizzenDir)) return [];
  const out = [];
  const walk = (dir) => {
    for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
      const full = path.join(dir, entry.name);
      if (entry.isDirectory()) walk(full);
      else if (entry.isFile() && entry.name.endsWith(".html")) out.push(full);
    }
  };
  walk(skizzenDir);
  return out.sort();
}
