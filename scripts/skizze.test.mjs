// infrastructure-wva2t: Tests für CSS-Build und Export der Skizzen (scripts/skizze.mjs) und für den Ausschluss von
// design/ aus dem Produktions-CSS. Der Produktions-Test liest das Bundle aus BB_GUARD_DIST, das
// npm run test:scripts (run-guards.mjs) baut oder von verify.sh übernimmt.

import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";

import { buildArtifact, buildSkizzeCss, defaultPaths } from "./skizze.mjs";
import { elements } from "./skizze-html.mjs";

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, "..");
const paths = defaultPaths(repoRoot);
const beispiel = path.join(paths.skizzenDir, "beispiel", "liste.html");

/// Steht nur in der Beispiel-Skizze. Als Selektor im CSS mit maskierten Klammern.
const NUR_SKIZZE = "grid-cols-[7rem_1fr_auto]";
const NUR_SKIZZE_SELEKTOR = ".grid-cols-\\[7rem_1fr_auto\\]";

const relFonts = path.relative(paths.skizzenDir, paths.fontsDir).split(path.sep).join("/");
const repoCss = () => buildSkizzeCss({ ...paths, fontUrl: (name) => `${relFonts}/${name}` });

/** Alle href/src-Werte einer Seite, die keine eingebettete Ressource (data:), kein Anker (#) und nicht leer sind.
 *  Eigenes Orakel, unabhängig von isLocalRef im geprüften Code. */
const localRefs = (html) =>
  elements(html)
    .flatMap((el) => ["href", "src"].map((a) => el.attrs.get(a)?.value))
    .filter((v) => v !== undefined && v !== "" && !v.startsWith("data:") && !v.startsWith("#"));

/** Klassenname als CSS-Selektor, wie Tailwind ihn maskiert (jedes Zeichen außer Buchstabe, Ziffer, _ und -). */
const selectorOf = (cls) => "." + cls.replace(/[^a-zA-Z0-9_-]/g, (c) => `\\${c}`);

function walkFiles(dir, out = []) {
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    if (["obj", "bin", "fable_modules", "node_modules"].includes(entry.name)) continue;
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) walkFiles(full, out);
    else if (entry.isFile() && !/\.(woff2|png|ico|jpg)$/.test(entry.name)) out.push(full);
  }
  return out;
}

test("skizze:css baut BBs Tokens, Schriften, die Klassen der Skizze und das neue Token", async () => {
  const css = await repoCss();
  assert.ok(css.includes("--color-beispiel-neu: #5fc9b0"), "neues Token aus dem data-neu-token-Block fehlt");
  assert.ok(css.includes(".bg-beispiel-neu\\/10"), "Klasse zum neuen Token fehlt");
  assert.ok(css.includes(NUR_SKIZZE_SELEKTOR), "Klasse aus der Skizze fehlt");
  const accent = /--color-accent:\s*([^;]+);/.exec(fs.readFileSync(paths.stylesCssPath, "utf8"))?.[1].trim();
  assert.ok(accent, "--color-accent fehlt in styles.css");
  assert.ok(css.includes(`--color-accent: ${accent}`), "Token aus styles.css fehlt");
  const fonts = [...css.matchAll(/url\('([^']*\.woff2)'\)/g)].map((m) => m[1]);
  assert.equal(fonts.length, 3, css.slice(0, 200));
  for (const font of fonts) {
    assert.ok(!font.startsWith("/"), `Schrift nicht relativ: ${font}`);
    assert.ok(fs.existsSync(path.resolve(paths.skizzenDir, font)), `Schrift fehlt: ${font}`);
  }
});

test("das Produktions-CSS enthält keine Klasse, die nur in einer Skizze steht", () => {
  // Voraussetzung: die Klasse steht in der Beispiel-Skizze und nirgends unter src/Client/.
  assert.ok(fs.readFileSync(beispiel, "utf8").includes(NUR_SKIZZE));
  const inClient = walkFiles(paths.clientDir).filter((f) => fs.readFileSync(f, "utf8").includes(NUR_SKIZZE));
  assert.deepEqual(inClient, [], "die Klasse steht auch unter src/Client/, der Test belegt so nichts");

  const dist = process.env.BB_GUARD_DIST;
  assert.ok(dist, "BB_GUARD_DIST fehlt: über npm run test:scripts starten, das baut das Bundle");
  const cssFiles = walkFiles(dist).filter((f) => f.endsWith(".css"));
  assert.ok(cssFiles.length > 0, `kein CSS in ${dist}`);
  const css = cssFiles.map((f) => fs.readFileSync(f, "utf8")).join("\n");
  // Gegenbeweis: mindestens eine Arbitrary-Klasse aus prop.className unter src/Client/ steht in derselben
  // maskierten Schreibweise im Bundle. Die Klassen werden zur Laufzeit gesucht, damit kein Umbau einer Seite den
  // Test mit falscher Meldung rot macht.
  const clientArbitrary = new Set(
    walkFiles(paths.clientDir)
      .filter((f) => f.endsWith(".fs"))
      .flatMap((f) => [...fs.readFileSync(f, "utf8").matchAll(/prop\.className\s+"([^"]*)"/g)].flatMap((m) => m[1].split(/\s+/)))
      .filter((c) => /^[a-z][a-z-]*-\[[^\]]+\]$/.test(c))
  );
  assert.ok(clientArbitrary.size > 0, "keine Arbitrary-Klasse in prop.className unter src/Client/ gefunden");
  assert.ok([...clientArbitrary].some((c) => css.includes(selectorOf(c))), "Suche nach maskierten Selektoren greift nicht");
  assert.ok(!css.includes(NUR_SKIZZE_SELEKTOR), "Klasse aus design/skizzen/ steht im Produktions-CSS");
  assert.ok(!css.includes("beispiel-neu"), "Token aus der Skizze steht im Produktions-CSS");
});

/**
 * Die Dateien, die Tailwind für styles.css scannt, wenn die automatische Quellensuche bei `base` beginnt (wie
 * @tailwindcss/vite: Wurzel plus die `@source`-Angaben aus dem Stylesheet).
 */
async function scannedFiles(css, base) {
  const { compile } = await import("@tailwindcss/node");
  const { Scanner } = await import("@tailwindcss/oxide");
  const compiler = await compile(css, { base: path.dirname(paths.stylesCssPath), onDependency: () => {} });
  const root = compiler.root === null ? [{ base, pattern: "**/*", negated: false }] : [];
  const scanner = new Scanner({ sources: [...root, ...compiler.sources] });
  scanner.scan();
  return scanner.files;
}

test("styles.css schließt design/ aus Tailwinds Quellen aus, auch wenn die Suche bei der Repo-Wurzel beginnt", async () => {
  // Heute beginnt die Suche bei Vites root (src/Client) und erreicht design/ nicht; der Ausschluss hält, wenn sich
  // das ändert (anderes root, ein @source auf das Repo).
  const styles = fs.readFileSync(paths.stylesCssPath, "utf8");
  const inDesign = (files) => files.filter((f) => f.startsWith(path.join(repoRoot, "design") + path.sep));
  assert.deepEqual(inDesign(await scannedFiles(styles, repoRoot)), []);
  // Gegenbeweis: ohne die @source-not-Zeile scannt Tailwind die Beispiel-Skizze.
  const ohne = styles.replace(/^@source not "\.\.\/\.\.\/design";$/m, "");
  assert.notEqual(ohne, styles, "die @source-not-Zeile fehlt in styles.css");
  assert.ok(inDesign(await scannedFiles(ohne, repoRoot)).includes(beispiel));
});

test("skizze:artifact schreibt die Beispiel-Skizze ohne lokale Verweise, mit CSS und Schriften eingebettet", async () => {
  assert.notDeepEqual(localRefs(fs.readFileSync(beispiel, "utf8")), [], "die Repo-Skizze verweist auf skizze.css");
  const html = await buildArtifact({ taskId: "beispiel", view: "liste", paths });
  assert.deepEqual(localRefs(html), []);
  assert.doesNotMatch(html, /<link\b[^>]*stylesheet/i);
  assert.ok(html.includes(NUR_SKIZZE_SELEKTOR));
  assert.equal([...html.matchAll(/url\('data:font\/woff2;base64,/g)].length, 3);
  assert.ok(html.includes('data-testid="beispiel-umschalter"'));
});

test("skizze:artifact bettet lokale Skripte und Bilder ein und setzt lokale Links auf #", async () => {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "skizze-artifact-"));
  try {
    const dir = path.join(root, "t");
    fs.mkdirSync(dir, { recursive: true });
    fs.writeFileSync(path.join(dir, "umschalter.js"), "window.umschalter = 1;");
    fs.writeFileSync(path.join(dir, "bild.svg"), '<svg xmlns="http://www.w3.org/2000/svg"/>');
    fs.writeFileSync(
      path.join(dir, "liste.html"),
      '<html><head><link rel="stylesheet" href="../skizze.css"></head><body class="p-2">' +
        '<a href="panel.html">Panel</a><img src="bild.svg" alt=""><script src="umschalter.js"></script></body></html>'
    );
    const html = await buildArtifact({ taskId: "t", view: "liste", paths: { ...paths, skizzenDir: root } });
    assert.deepEqual(localRefs(html), []);
    assert.ok(html.includes("window.umschalter = 1;"));
    assert.ok(html.includes('src="data:image/svg+xml;base64,'));
    assert.ok(html.includes('href="#"'));
  } finally {
    fs.rmSync(root, { recursive: true, force: true });
  }
});

test("skizze:artifact lehnt eine Skizze mit externer Adresse ab", async () => {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "skizze-artifact-"));
  try {
    fs.mkdirSync(path.join(root, "t"));
    fs.writeFileSync(path.join(root, "t", "liste.html"), '<link rel="stylesheet" href="https://example.org/x.css">');
    await assert.rejects(buildArtifact({ taskId: "t", view: "liste", paths: { ...paths, skizzenDir: root } }), /externe Adressen/);
  } finally {
    fs.rmSync(root, { recursive: true, force: true });
  }
});

test("npm run skizze:artifact -- beispiel liste --out schreibt die Datei an den angegebenen Pfad", () => {
  const out = fs.mkdtempSync(path.join(os.tmpdir(), "skizze-out-"));
  try {
    const res = spawnSync(process.execPath, [path.join(here, "skizze.mjs"), "artifact", "beispiel", "liste", "--out", out], {
      encoding: "utf8",
    });
    assert.equal(res.status, 0, res.stdout + res.stderr);
    const file = path.join(out, "skizze-beispiel-liste.html");
    assert.ok(fs.existsSync(file), res.stdout);
    assert.deepEqual(localRefs(fs.readFileSync(file, "utf8")), []);
  } finally {
    fs.rmSync(out, { recursive: true, force: true });
  }
});
