// scripts/interpolation-format-guard.mjs
//
// Wächter gegen Formatangaben in interpolierten Strings (infrastructure-rm6zb): Fable übersetzt `{ausdruck:Format}`
// in `$"…"` nicht. `$"{today.Month:D2}"` ergibt im Client `"%P(D2)"`, unter .NET aber `"11"`, die .NET-Tests bleiben
// grün. Anlass war Fix af94b183: der Monat der Übersicht ging als `'%P(D4)-%P(D2)-01'` an den Server.
//
// Erkannt werden `$"…"`, `$@"…"`, `@$"…"` und `$"""…"""`. Ein Loch `{…}` trägt eine Formatangabe, wenn darin auf
// oberster Ebene ein `:` steht, also nicht in `(…)`, `[…]`, `{…}` und nicht in einem String- oder Zeichenliteral im
// Loch. Die Operatoren `::`, `:>`, `:?>`, `:?` und `:=` zählen nicht. `{{` und `}}` sind Escapes. Gewöhnliche Strings,
// Zeilenkommentare `//` und Blockkommentare `(* … *)` werden übersprungen. `$$"""…"""` (erweiterte Interpolation)
// gibt es im Repo nicht; der Wächter überspringt solche Strings ohne Prüfung der Löcher.
//
// Keine Ausnahmeliste: Formatangaben haben im Client keinen erlaubten Fall. Richtig ist
// `(string x).PadLeft(2, '0')` oder ein vorhandener Formatierer aus `src/Shared`.
//
// Ausführen: npm run test:scripts -- scripts/interpolation-format-guard.test.mjs

import fs from "node:fs";
import path from "node:path";

/// Die Löcher mit Formatangabe in einem F#-Text: je Treffer Zeile (ab 1) und das Loch, etwa `{x:D2}`.
export function findFormatSpecifiers(text) {
  const found = [];
  const lineStarts = [0];
  for (let k = 0; k < text.length; k++) if (text[k] === "\n") lineStarts.push(k + 1);
  const lineOf = (pos) => {
    let lo = 0;
    let hi = lineStarts.length - 1;
    while (lo < hi) {
      const mid = (lo + hi + 1) >> 1;
      if (lineStarts[mid] <= pos) lo = mid;
      else hi = mid - 1;
    }
    return lo + 1;
  };

  // Ein Zeichenliteral ab `i` (`'a'`, `'\n'`, `'A'`): Länge oder 0. Typvariablen wie `'T` sind keins.
  const charLiteralLength = (i) => {
    if (text[i + 1] === "\\") {
      const end = text.indexOf("'", i + 2);
      return end > 0 && end - i <= 10 && !text.slice(i, end).includes("\n") ? end - i + 1 : 0;
    }
    return text[i + 1] !== undefined && text[i + 1] !== "\n" && text[i + 2] === "'" ? 3 : 0;
  };

  // Beginnt ab `i` ein String? Dann seine Art und die Länge des Anfangs.
  const stringStart = (i) => {
    if (text.startsWith('$$"""', i)) return { kind: "extended", open: 5 };
    const s = text.slice(i, i + 4);
    if (s.startsWith('$"""')) return { kind: "triple", interpolated: true, open: 4 };
    if (s.startsWith('$@"') || s.startsWith('@$"')) return { kind: "verbatim", interpolated: true, open: 3 };
    if (s.startsWith('$"')) return { kind: "regular", interpolated: true, open: 2 };
    if (s.startsWith('"""')) return { kind: "triple", interpolated: false, open: 3 };
    if (s.startsWith('@"')) return { kind: "verbatim", interpolated: false, open: 2 };
    if (s.startsWith('"')) return { kind: "regular", interpolated: false, open: 1 };
    return null;
  };

  // Liest einen String ab `i` (Anfang schon erkannt) und gibt die Position nach seinem Ende zurück.
  const scanString = (i, start) => {
    let j = i + start.open;
    if (start.kind === "extended") {
      const end = text.indexOf('"""', j);
      return end < 0 ? text.length : end + 3;
    }
    while (j < text.length) {
      const c = text[j];
      if (start.kind === "regular") {
        if (c === "\\") { j += 2; continue; }
        if (c === '"') return j + 1;
      } else if (start.kind === "verbatim") {
        if (c === '"' && text[j + 1] === '"') { j += 2; continue; }
        if (c === '"') return j + 1;
      } else if (text.startsWith('"""', j)) {
        let end = j + 3;
        while (text[end] === '"') end++; // `""""` endet mit dem letzten Dreier
        return end;
      }
      if (start.interpolated) {
        if ((c === "{" && text[j + 1] === "{") || (c === "}" && text[j + 1] === "}")) { j += 2; continue; }
        if (c === "{") { j = scanHole(j); continue; }
      }
      j++;
    }
    return text.length;
  };

  // Liest ein Loch ab `{` bei `i`, meldet eine Formatangabe und gibt die Position nach `}` zurück.
  const scanHole = (i) => {
    let depth = 0;
    let format = false;
    let j = i + 1;
    while (j < text.length) {
      const c = text[j];
      const str = stringStart(j);
      if (str) { j = scanString(j, str); continue; }
      if (c === "'") {
        const len = charLiteralLength(j);
        if (len) { j += len; continue; }
      }
      if (c === "(" || c === "[" || c === "{") depth++;
      else if (c === ")" || c === "]") depth--;
      else if (c === "}") {
        if (depth === 0) {
          if (format) found.push({ line: lineOf(i), hole: text.slice(i, j + 1) });
          return j + 1;
        }
        depth--;
      } else if (c === ":" && depth === 0) {
        const next = text[j + 1];
        if (next === ":" || next === ">" || next === "?" || next === "=") { j += 2; continue; }
        format = true;
      }
      j++;
    }
    return text.length;
  };

  let i = 0;
  while (i < text.length) {
    const c = text[i];
    if (c === "/" && text[i + 1] === "/") {
      const end = text.indexOf("\n", i);
      i = end < 0 ? text.length : end + 1;
      continue;
    }
    if (c === "(" && text[i + 1] === "*" && text[i + 2] !== ")") {
      const end = text.indexOf("*)", i + 2);
      i = end < 0 ? text.length : end + 2;
      continue;
    }
    if (c === "'") {
      const len = charLiteralLength(i);
      if (len) { i += len; continue; }
    }
    const str = stringStart(i);
    if (str) { i = scanString(i, str); continue; }
    i++;
  }
  return found;
}

function* sourceFiles(dir) {
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) {
      if (entry.name === "node_modules" || entry.name === "bin" || entry.name === "obj" || entry.name.startsWith(".")) continue;
      yield* sourceFiles(full);
    } else if (entry.name.endsWith(".fs")) {
      yield full;
    }
  }
}

/// Alle Formatangaben in den `.fs` unter `dir`: je Treffer `<pfad relativ zu dir>:<zeile>: <loch>`.
export function scanDirectory(dir) {
  const violations = [];
  for (const full of sourceFiles(dir)) {
    const file = path.relative(dir, full).split(path.sep).join("/");
    for (const hit of findFormatSpecifiers(fs.readFileSync(full, "utf8"))) violations.push(`${file}:${hit.line}: ${hit.hole}`);
  }
  return violations;
}
