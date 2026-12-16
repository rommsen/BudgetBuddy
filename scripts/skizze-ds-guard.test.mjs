// infrastructure-wva2t: Tests für den data-ds-Wächter der Skizzen. Der Live-Test prüft die echten Skizzen unter
// design/skizzen/ gegen das echte src/Client/DesignSystem/; so läuft der Wächter in npm run test:scripts.

import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";

import { bausteineIn, checkSkizzenDs, findDsViolations, loadDsCatalog } from "./skizze-ds-guard.mjs";

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, "..");
const dsDir = path.join(repoRoot, "src", "Client", "DesignSystem");
const catalog = loadDsCatalog(dsDir);

const problems = (html) => findDsViolations(html, catalog).map((h) => [h.line, h.testid, h.problem]);

test("data-ds: ein Element mit data-testid ohne data-ds ist ein Treffer", () => {
  assert.deepEqual(problems('<main>\n<div data-testid="liste" class="p-2"></div>\n</main>'), [
    [2, "liste", "data-testid ohne data-ds"],
  ]);
});

test("data-ds: ein Baustein, den es im DS nicht gibt, ist ein Treffer", () => {
  assert.deepEqual(problems('<button data-testid="los" data-ds="Button.gibtsNicht"></button>'), [
    [1, "los", 'data-ds="Button.gibtsNicht": kein solcher Baustein in src/Client/DesignSystem/'],
  ]);
});

test("data-ds: ein privater Baustein zählt nicht", () => {
  assert.equal(catalog.has("Button.sizeToClass"), false);
  assert.equal(problems('<b data-testid="x" data-ds="Button.sizeToClass"></b>').length, 1);
});

test("data-ds: vorhandener Baustein, neue Variante und frei sind gültig", () => {
  const html = [
    '<button data-testid="a" data-ds="Button.overspentAction"></button>',
    '<span data-testid="b" data-ds="neu: Badge.hinweisNeu"></span>',
    '<p data-testid="c" data-ds="frei"></p>',
    '<i data-testid="d" data-ds="Tokens.Colors.accent"></i>',
    '<i data-testid="e" data-ds="ErrorDisplay.inline\'"></i>',
  ].join("\n");
  assert.deepEqual(problems(html), []);
});

test("data-ds: eine Angabe in falscher Form ist ein Treffer", () => {
  assert.deepEqual(
    problems('<p data-testid="a" data-ds="Knopf"></p>\n<p data-testid="b" data-ds="neu: knopf"></p>').map((p) => p[1]),
    ["a", "b"]
  );
});

test("data-ds: Kommentare und Skripte zählen nicht", () => {
  assert.deepEqual(problems('<!-- <p data-testid="a"></p> -->\n<script>x = \'<p data-testid="b">\';</script>'), []);
});

test("bausteineIn: Dateimodul, verschachteltes Modul und Namespace mit Modul", () => {
  const datei = ["module Client.DesignSystem.Foo", "", "let view x =", "    let inner = 1", "    inner", "let private hidden = 2", "module Sub =", "    let wert = \"a\"", "let danach = 3"].join("\n");
  assert.deepEqual([...bausteineIn(datei)].sort(), ["Foo.Sub.wert", "Foo.danach", "Foo.view"]);
  const ns = ["namespace Client.DesignSystem", "", "module Bar =", "    let a = 1", "    let private b = 2"].join("\n");
  assert.deepEqual([...bausteineIn(ns)], ["Bar.a"]);
});

test("checkSkizzenDs: nennt Datei und Zeile relativ zur Wurzel", () => {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "skizze-ds-"));
  try {
    const file = path.join(root, "design", "skizzen", "t", "liste.html");
    fs.mkdirSync(path.dirname(file), { recursive: true });
    fs.writeFileSync(file, '<body>\n<div data-testid="x"></div>\n</body>');
    const hits = checkSkizzenDs({ skizzenDir: path.join(root, "design", "skizzen"), dsDir, relativeTo: root });
    assert.deepEqual(hits.map((h) => `${h.file}:${h.line}`), ["design/skizzen/t/liste.html:2"]);
  } finally {
    fs.rmSync(root, { recursive: true, force: true });
  }
});

test("live: die Skizzen unter design/skizzen/ sind sauber (Exit 0)", () => {
  const res = spawnSync(process.execPath, [path.join(here, "skizze-ds-guard.mjs")], { encoding: "utf8" });
  assert.equal(res.status, 0, res.stdout + res.stderr);
});
