#!/usr/bin/env node
// infrastructure-wva2t: CSS-Build und Export der Skizzen unter design/skizzen/<task-id>/<ansicht>.html.
//
//   npm run skizze:css                                   baut design/skizzen/skizze.css
//   npm run skizze:artifact -- <task-id> <ansicht> [--out <datei|verzeichnis>]
//                                                        schreibt eine einzelne HTML-Datei zur Freigabe
//
// skizze.css entsteht aus src/Client/styles.css über Tailwinds eigenen Compiler (@tailwindcss/node), mit den Klassen
// aus src/Client/** und design/skizzen/** (Scanner aus @tailwindcss/oxide) und den `<style data-neu-token>`-Blöcken
// aller Skizzen. Die Klassen der Skizzen kommen so ins Skizzen-CSS, nie ins Produktions-CSS: styles.css schließt
// design/ per `@source not` aus, dieser Build gibt dem Compiler die Klassen selbst. Die Schriften aus
// src/Client/public/fonts/ werden relativ eingebunden; skizze.css ist gitignored.
//
// Der Export bettet das CSS samt Schriften (data-URI) in die Seite ein und ersetzt jeden lokalen Verweis
// (`href`/`src`). Die Datei sieht offline gleich aus wie die Repo-Skizze; der Conductor veröffentlicht sie als
// Artifact. Änderungen aus der Abnahme gehören in die Repo-Datei, danach neu exportieren.

import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { listSkizzen, neuTokenCss } from "./skizze-html.mjs";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
export const repoRoot = path.resolve(__dirname, "..");

export const defaultPaths = (root = repoRoot) => ({
  stylesCssPath: path.join(root, "src", "Client", "styles.css"),
  clientDir: path.join(root, "src", "Client"),
  skizzenDir: path.join(root, "design", "skizzen"),
  fontsDir: path.join(root, "src", "Client", "public", "fonts"),
});

/// Schriften stehen in styles.css absolut (`url('/fonts/…')`, so liefert der Server sie aus).
const FONT_URL = /url\(\s*(["']?)\/fonts\/([^"')]+)\1\s*\)/g;

/**
 * Baut das Skizzen-CSS als Text. `fontUrl(name)` liefert den Verweis je Schriftdatei (relativ für skizze.css,
 * data-URI für den Export).
 */
export async function buildSkizzeCss({ stylesCssPath, clientDir, skizzenDir, fontUrl }) {
  const { compile, optimize } = await import("@tailwindcss/node");
  const { Scanner } = await import("@tailwindcss/oxide");
  const neu = listSkizzen(skizzenDir)
    .map((file) => neuTokenCss(fs.readFileSync(file, "utf8")))
    .filter((css) => css.trim() !== "");
  const input = [fs.readFileSync(stylesCssPath, "utf8"), ...neu].join("\n");
  const compiler = await compile(input, { base: path.dirname(stylesCssPath), onDependency: () => {} });
  const sources = [{ base: clientDir, pattern: "**/*", negated: false }];
  if (fs.existsSync(skizzenDir)) sources.push({ base: skizzenDir, pattern: "**/*.html", negated: false });
  const candidates = new Scanner({ sources }).scan();
  // optimize löst die Verschachtelung auf wie der Produktions-Build (Lightning CSS).
  return optimize(compiler.build(candidates)).code.replace(FONT_URL, (_all, _q, name) => `url('${fontUrl(name)}')`);
}

/** Baut design/skizzen/skizze.css und gibt den Pfad zurück. */
export async function writeSkizzeCss(paths = defaultPaths()) {
  const out = path.join(paths.skizzenDir, "skizze.css");
  const rel = path.relative(paths.skizzenDir, paths.fontsDir).split(path.sep).join("/");
  const css = await buildSkizzeCss({ ...paths, fontUrl: (name) => `${rel}/${name}` });
  fs.mkdirSync(paths.skizzenDir, { recursive: true });
  fs.writeFileSync(out, css);
  return out;
}

const MIME = {
  ".woff2": "font/woff2",
  ".png": "image/png",
  ".jpg": "image/jpeg",
  ".jpeg": "image/jpeg",
  ".svg": "image/svg+xml",
  ".webp": "image/webp",
  ".ico": "image/x-icon",
};

const dataUri = (file) =>
  `data:${MIME[path.extname(file).toLowerCase()] ?? "application/octet-stream"};base64,${fs.readFileSync(file).toString("base64")}`;

/** Ist ein `href`/`src`-Wert ein Verweis auf eine lokale Datei? */
export const isLocalRef = (value) => !/^(?:[a-z][a-z0-9+.-]*:|#|\/\/)/i.test(value.trim()) && value.trim() !== "";
const isRemoteRef = (value) => /^(?:https?:)?\/\//i.test(value.trim());

/**
 * Die Seite zur Freigabe als Text: CSS samt Schriften eingebettet, lokale Stylesheets, Skripte und Bilder
 * eingebettet, lokale Links auf `#`. Ein Verweis auf eine externe Adresse ist ein Fehler (die Datei muss offline
 * gleich aussehen).
 */
export async function buildArtifact({ taskId, view, paths = defaultPaths() }) {
  const viewName = view.replace(/\.html$/, "");
  const file = path.join(paths.skizzenDir, taskId, `${viewName}.html`);
  if (!fs.existsSync(file)) throw new Error(`Skizze nicht gefunden: ${path.relative(repoRoot, file)}`);
  const dir = path.dirname(file);
  const css = await buildSkizzeCss({ ...paths, fontUrl: (name) => dataUri(path.join(paths.fontsDir, name)) });
  let html = fs.readFileSync(file, "utf8");

  const remote = [...html.matchAll(/\s(?:href|src)\s*=\s*(["'])(.*?)\1/gi)].map((m) => m[2]).filter(isRemoteRef);
  if (remote.length > 0) throw new Error(`Skizze verweist auf externe Adressen: ${remote.join(", ")}`);

  html = html.replace(/<link\b[^>]*>/gi, (tag) => {
    const href = /\shref\s*=\s*(["'])(.*?)\1/i.exec(tag)?.[2];
    if (!href || !isLocalRef(href) || !/\brel\s*=\s*(["'])stylesheet\1/i.test(tag)) return tag;
    if (path.resolve(dir, href) === path.join(paths.skizzenDir, "skizze.css")) return `<style>\n${css}\n</style>`;
    return `<style>\n${fs.readFileSync(path.resolve(dir, href), "utf8")}\n</style>`;
  });
  html = html.replace(/<script\b([^>]*)\ssrc\s*=\s*(["'])(.*?)\2([^>]*)>\s*<\/script>/gi, (all, before, _q, src, after) =>
    isLocalRef(src) ? `<script${before}${after}>\n${fs.readFileSync(path.resolve(dir, src), "utf8")}\n</script>` : all
  );
  html = html.replace(/(\ssrc\s*=\s*)(["'])(.*?)\2/gi, (all, attr, q, src) =>
    isLocalRef(src) ? `${attr}${q}${dataUri(path.resolve(dir, src))}${q}` : all
  );
  html = html.replace(/(\shref\s*=\s*)(["'])(.*?)\2/gi, (all, attr, q, href) => (isLocalRef(href) ? `${attr}${q}#${q}` : all));
  return html;
}

/** Schreibt die Seite zur Freigabe. `out` ist eine Datei (`….html`) oder ein Verzeichnis; ohne Angabe das Temp-Verzeichnis. */
export async function writeArtifact({ taskId, view, out, paths = defaultPaths() }) {
  const html = await buildArtifact({ taskId, view, paths });
  const name = `skizze-${taskId}-${view.replace(/\.html$/, "")}.html`;
  const target = out ? (out.endsWith(".html") ? path.resolve(out) : path.join(path.resolve(out), name)) : path.join(os.tmpdir(), name);
  fs.mkdirSync(path.dirname(target), { recursive: true });
  fs.writeFileSync(target, html);
  return target;
}

async function main(argv) {
  const args = argv.filter((a) => a !== "--");
  const [command, ...rest] = args;
  if (command === "css") {
    const out = await writeSkizzeCss();
    console.log(`Skizzen-CSS geschrieben: ${path.relative(repoRoot, out)}`);
    return 0;
  }
  if (command === "artifact") {
    const outIndex = rest.indexOf("--out");
    const out = outIndex >= 0 ? rest[outIndex + 1] : undefined;
    const positional = rest.filter((_, i) => i !== outIndex && i !== outIndex + 1);
    const [taskId, view] = outIndex >= 0 ? positional : rest;
    if (!taskId || !view) {
      console.error("Aufruf: npm run skizze:artifact -- <task-id> <ansicht> [--out <datei|verzeichnis>]");
      return 2;
    }
    const target = await writeArtifact({ taskId, view, out });
    console.log(`Skizze zur Freigabe geschrieben: ${target}`);
    return 0;
  }
  console.error("Aufruf: node scripts/skizze.mjs css | artifact <task-id> <ansicht> [--out <datei|verzeichnis>]");
  return 2;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  main(process.argv.slice(2)).then(
    (code) => process.exit(code),
    (err) => {
      console.error(err.message);
      process.exit(1);
    }
  );
}
