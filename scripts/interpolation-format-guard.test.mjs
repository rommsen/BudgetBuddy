// scripts/interpolation-format-guard.test.mjs
//
// Wächter gegen Formatangaben in interpolierten Strings (infrastructure-rm6zb): der echte Stand von `src/Client/`
// und `src/Shared/` ist sauber, und eine eingepflanzte Formatangabe macht ihn rot (Gegenbeweis). Anlass: Fix af94b183.

import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { findFormatSpecifiers, scanDirectory } from "./interpolation-format-guard.mjs";

const srcDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..", "src");
const clientDir = path.join(srcDir, "Client");
const sharedDir = path.join(srcDir, "Shared");

const hits = (text) => findFormatSpecifiers(text).map((h) => `${h.line} ${h.hole}`);

test("src/Client und src/Shared haben keine Formatangabe in einem interpolierten String", () => {
  assert.deepEqual(
    [...scanDirectory(clientDir).map((v) => `Client/${v}`), ...scanDirectory(sharedDir).map((v) => `Shared/${v}`)],
    [],
    "Fable übersetzt {x:Format} nicht, richtig ist (string x).PadLeft(2, '0') oder ein Formatierer aus src/Shared"
  );
});

test("erkennt Formatangaben in $\"…\", $@\"…\", $\"\"\"…\"\"\", nach einem Aufruf, mit Datumsformat und nach einem Escape {{, je mit Zeile", () => {
  const text = [
    'let a = $"{x:D2}"',
    'let b = $"{a.B:N2}"',
    'let c = $"{today.Year:D4}-{today.Month:D2}-01"',
    'let d = $"""{x:D2}"""',
    'let e = $@"{x:N2}"',
    'let f = $"{f (a, b):F1}"',
    'let g = $"{d:yyyy-MM-dd}"',
    'let h = $"{{ {x:D2}"',
  ].join("\n");
  assert.deepEqual(hits(text), [
    "1 {x:D2}",
    "2 {a.B:N2}",
    "3 {today.Year:D4}",
    "3 {today.Month:D2}",
    "4 {x:D2}",
    "5 {x:N2}",
    "6 {f (a, b):F1}",
    "7 {d:yyyy-MM-dd}",
    "8 {x:D2}",
  ]);
});

test("liest @$\"…\" und $@\"…\" als wörtliche Strings, in denen \\ kein Escape ist", () => {
  const text = [String.raw`let e = @$"C:\{x:N2}"`, String.raw`let f = $@"C:\{x:N2}"`].join("\n");
  assert.deepEqual(hits(text), ["1 {x:N2}", "2 {x:N2}"]);
});

test("meldet nichts für Löcher ohne Formatangabe, Escapes, Doppelpunkte in Strings, Klammern und Operatoren, Text außerhalb, Strings ohne $ und Kommentare", () => {
  const text = [
    'let a = $"{x}"',
    'let b = $"Fehler: {x}"',
    'let c = $"{{x:D2}}"',
    'let d = $"""{if a then b else "hover:bg-surface-hover"}"""',
    'let e = $"{(x: int)}"',
    'let f = $"{x :: xs}"',
    'let g = $"{(o :> obj)}"',
    'let h = $"md:min-h-[36px] {cls}"',
    'let i = "{x:D2}"',
    '// $"{x:D2}"',
  ].join("\n");
  assert.deepEqual(hits(text), []);
});

test("meldet nichts für :?>, :? und := im Loch und stürzt an Ausrichtung, einem einzelnen {{ und $$\"\"\"…\"\"\" nicht ab", () => {
  const text = [
    'let a = $"{o :?> string}"',
    'let b = $"{o :? string}"',
    'let c = $"{r := 1}"',
    'let d = $"{x,5}"',
    'let e = $$"""{{x:D2}} {x}"""',
    'let e2 = $"{{a:b {x}"',
    "let f = '\"'",
    'let g = $"{x:D2}"',
  ].join("\n");
  assert.deepEqual(hits(text), ["8 {x:D2}"]);
});

// Review-Fund: `(*)` ist der Operator `*` in Klammern, kein Anfang eines Blockkommentars. Läse der Wächter ihn als
// Kommentar, übersähe er alles bis zum nächsten `*)`.
test("liest (*) als Operator und (* … *) als Blockkommentar", () => {
  const text = ["let p = List.reduce (*) xs", 'let q = $"{x:D2}"', '(* $"{x:D2}" *)'].join("\n");
  assert.deepEqual(hits(text), ["2 {x:D2}"]);
});

// Review-Fund: ein interpolierter String in einem Loch wird selbst auf Formatangaben geprüft.
test("erkennt eine Formatangabe in einem interpolierten String in einem Loch", () => {
  assert.deepEqual(hits('let a = $"{f $"{x:D2}"}"'), ["1 {x:D2}"]);
});

test("Gegenbeweis: eine eingepflanzte Formatangabe in einer Kopie von src/Client macht den Wächter rot", () => {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "interpolation-format-guard-"));
  try {
    const copy = path.join(root, "Client");
    fs.cpSync(clientDir, copy, { recursive: true, filter: (src) => !/node_modules|[\\/](bin|obj)([\\/]|$)/.test(src) });
    assert.deepEqual(scanDirectory(copy), [], "die Kopie ist sauber");
    const target = path.join(copy, "Components", "Overview", "Types.fs");
    const lines = fs.readFileSync(target, "utf8").split("\n");
    lines.splice(3, 0, 'let k = $"{m:D2}"');
    fs.writeFileSync(target, lines.join("\n"));
    assert.deepEqual(scanDirectory(copy), ['Components/Overview/Types.fs:4: {m:D2}']);
  } finally {
    fs.rmSync(root, { recursive: true, force: true });
  }
});
