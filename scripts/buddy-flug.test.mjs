// scripts/buddy-flug.test.mjs
//
// design-system-bf7ry: Buddys Flug im Browser. Ob geflogen wird, entscheiden reine Funktionen (`DeployFlight.decide`,
// `BuddyFlight.allowed`, geprüft in `src/Tests/BuddyFlightTests.fs`). Hier steht, was nur der Browser zeigt: Halten mit
// der Maus, Laden erst bei Bedarf, Bühne ohne Klicks, Ende ohne requestAnimationFrame, Merken nach der Landung und das
// Zusammenspiel mit einem wartenden Service Worker (ADR 0057). Wie der Flug aussieht, prüft kein Test.
//
// Ausführen: npm run test:scripts -- scripts/buddy-flug.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import fs from "node:fs";
import http from "node:http";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { chromium } from "playwright";
import { stateNamed } from "./layout-states.mjs";

const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const KEY = "bb-server-version";
const OLD = "2026-12-21T08:00:00Z";
const NEW = "2026-12-22T12:00:00Z";
const START = new Date("2026-12-22T12:30:00Z");
/// Mehr Bilder, als ein Flug mit der springenden Uhr aus `flyToEnd` braucht.
const MAX_FRAMES = 400;

// Mit BB_GUARD_DIST (scripts/run-guards.mjs) gibt es schon ein gebautes Bundle: kein zweiter Build. Gebraucht wird der
// gebaute Stand, nur dort gibt es Service Worker und Precache.
const sharedDist = process.env.BB_GUARD_DIST;
let outDir;
let browser;
let server;
let origin;
/// Der Server liefert ab `true` einen geänderten Worker aus, wie nach einem Deploy.
let newWorker = false;

const TYPES = { ".js": "text/javascript", ".html": "text/html", ".css": "text/css", ".webp": "image/webp", ".png": "image/png", ".svg": "image/svg+xml" };

before(async () => {
  if (sharedDist) {
    outDir = sharedDist;
  } else {
    outDir = fs.mkdtempSync(path.join(os.tmpdir(), "bb-buddy-flug-"));
    execFileSync("npx", ["vite", "build", "--outDir", outDir, "--emptyOutDir"], { cwd: repoRoot, stdio: "pipe", timeout: 240000 });
  }
  server = http.createServer((req, res) => {
    const pathname = new URL(req.url, "http://localhost").pathname;
    // Nur der Fall mit Service Worker fragt hier an, die anderen antworten per page.route.
    if (pathname === "/api/ServerInfoApi/getServerVersion") {
      res.writeHead(200, { "Content-Type": "application/json" }).end(JSON.stringify(NEW));
      return;
    }
    const file = path.join(outDir, pathname === "/" ? "index.html" : pathname);
    if (!file.startsWith(outDir) || !fs.existsSync(file) || !fs.statSync(file).isFile()) {
      res.writeHead(404).end();
      return;
    }
    res.writeHead(200, { "Content-Type": TYPES[path.extname(file)] ?? "application/octet-stream", "Cache-Control": "no-cache" });
    // Der neue Worker kommt spät: ohne Warten auf ihn wäre Buddy da längst unterwegs.
    if (pathname === "/sw.js" && newWorker) setTimeout(() => res.end(`${fs.readFileSync(file, "utf8")}\n// neuer Stand\n`), 4000);
    else res.end(fs.readFileSync(file));
  });
  await new Promise((resolve) => server.listen(0, "127.0.0.1", resolve));
  origin = `http://127.0.0.1:${server.address().port}`;
  browser = await chromium.launch();
});

after(async () => {
  if (browser) await browser.close();
  if (server) await new Promise((resolve) => server.close(resolve));
  if (outDir && !sharedDist) fs.rmSync(outDir, { recursive: true, force: true });
});

/// Zählt im Fenster, wie oft die Bühne sichtbar wurde (`__flights`) und wie oft ein Bild angefordert wird (`__frames`).
function watch({ key, remembered, noWebgl }) {
  if (remembered && !localStorage.getItem(key)) localStorage.setItem(key, remembered);
  window.__flights = 0;
  window.__frames = 0;
  const raf = window.requestAnimationFrame.bind(window);
  window.requestAnimationFrame = (f) => {
    window.__frames++;
    return raf(f);
  };
  if (noWebgl) HTMLCanvasElement.prototype.getContext = () => null;
  let seen = false;
  new MutationObserver(() => {
    const stage = document.querySelector('[data-testid="buddy-buehne"]');
    const visible = stage !== null && getComputedStyle(stage).visibility === "visible";
    if (visible && !seen) window.__flights++;
    seen = visible;
  }).observe(document, { subtree: true, attributes: true, attributeFilter: ["style"] });
}

async function openApp({ version, remembered, noWebgl = false, width = 1280, reducedMotion = "no-preference" }) {
  const context = await browser.newContext({ viewport: { width, height: 720 }, reducedMotion, serviceWorkers: "block" });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  const errors = [];
  const loaded = [];
  page.on("pageerror", (e) => errors.push(e.message));
  page.on("request", (r) => /buddy-(flug|teile|flamme)/.test(r.url()) && loaded.push(path.basename(new URL(r.url()).pathname).replace(/-[\w-]{8}(\.\w+)$/, "$1")));
  // Die Uhr der Seite läuft nur, wenn der Test sie weiterstellt (`runFor`): „es passiert nichts“ ist damit eine Aussage
  // über die Zeit der Seite, und ein Flug hängt nicht an der Geschwindigkeit des Rechners.
  await page.clock.install({ time: START });
  await page.addInitScript(watch, { key: KEY, remembered, noWebgl });
  await stateNamed("uebersicht").mock(page);
  await page.route("**/api/ServerInfoApi/getServerVersion", (r) => r.fulfill({ contentType: "application/json", body: JSON.stringify(version) }));
  await page.goto(`${origin}/#/budget`, { waitUntil: "networkidle" });
  await page.clock.pauseAt(new Date(START.getTime() + 3600_000));
  return { context, page, errors, loaded, remembered: () => page.evaluate((key) => localStorage.getItem(key), KEY) };
}

const tileOf = (page) => page.locator('[data-testid="buddy-kachel"]');
const flights = (page) => page.evaluate(() => window.__flights);
const hidden = (page) => page.evaluate(() => getComputedStyle(document.querySelector('[data-testid="buddy-buehne"]')).visibility === "hidden");
const started = (page) => page.waitForFunction(() => window.__flights === 1);

/// Zeichner und Bilder sind geladen und einmal unsichtbar gezeichnet: die Figur hat dann ihre erste Lage.
const prepared = (page) => page.waitForFunction(() => document.querySelector('[data-testid="buddy-figur"]').style.transform !== "");

/// Stellt die Uhr der Seite weiter, bis die Bühne wieder unsichtbar ist. Sie springt um 250 ms je Bild (`fastForward`),
/// sonst zeichnet der Browser im Gate ohne Grafikkarte rund 600 Bilder und braucht dafür eine Minute.
async function flyToEnd(page) {
  for (let i = 0; i < MAX_FRAMES && !(await hidden(page)); i++) await page.clock.fastForward(250);
  assert.ok(await hidden(page), "nach der Landung ist die Bühne unsichtbar");
}

/// Nach der Landung: der Kopf steht in der Kachel, und niemand fordert mehr Bilder an.
async function expectQuiet(page) {
  assert.equal(await tileOf(page).locator("img").evaluate((img) => getComputedStyle(img).opacity), "1", "der Kopf steht wieder in der Kachel");
  const before = await page.evaluate(() => window.__frames);
  await page.clock.runFor(500);
  assert.equal(await page.evaluate(() => window.__frames), before, "nach der Landung läuft kein requestAnimationFrame");
}

test("[flow:buddy-runde] Eine Sekunde auf der Kachel startet genau einen Flug, vorher weg oder ein Klick startet keinen", async () => {
  const { context, page, errors, loaded } = await openApp({ version: null });
  try {
    const tile = tileOf(page);
    assert.deepEqual(loaded, [], "Zeichner und Bilder laden erst beim Halten");

    // Zu früh weg, dann ein Klick während des Haltens.
    await tile.hover();
    await prepared(page);
    assert.deepEqual([...new Set(loaded)].sort(), ["buddy-flamme.webp", "buddy-flug.js", "buddy-teile.webp"]);
    await page.clock.runFor(900);
    await page.mouse.move(700, 500);
    await page.clock.runFor(2000);
    assert.equal(await flights(page), 0, "Zeiger ging vorher weg");
    await tile.hover();
    await page.clock.runFor(900);
    await tile.click();
    await page.waitForURL(/#\/$/);
    await page.clock.runFor(2000);
    assert.equal(await flights(page), 0, "der Klick führt zur Übersicht, ohne Flug");

    await page.mouse.move(700, 500);
    await tile.hover();
    await page.clock.runFor(1100);
    await started(page);
    await page.clock.runFor(1000);
    // Während des Flugs bleibt die Seite bedienbar: der Klick auf einen Ort geht durch die Bühne.
    assert.equal(await tile.locator("img").evaluate((img) => getComputedStyle(img).opacity), "0", "der Kopf ist unterwegs");
    await page.locator("aside").getByRole("button", { name: "Budget", exact: true }).click();
    await page.waitForURL(/#\/budget$/);
    // Ein zweiter Auslöser im Flug startet nichts, auch wenn der Zeiger bis nach der Landung liegen bleibt.
    await tile.hover();
    await flyToEnd(page);
    await expectQuiet(page);
    await page.clock.runFor(2000);
    assert.equal(await flights(page), 1, "für einen zweiten Flug muss der Zeiger die Kachel verlassen");
    assert.deepEqual(errors, []);
  } finally {
    await context.close();
  }
});

test("[flow:buddy-deploy] Nach einem Deploy fliegt Buddy beim Laden einmal und merkt die Version nach der Landung", async () => {
  const { context, page, errors, remembered } = await openApp({ version: NEW, remembered: OLD });
  try {
    await prepared(page);
    await page.clock.runFor(1000);
    await started(page);
    assert.equal(await remembered(), OLD, "gemerkt wird erst nach der Landung");
    await flyToEnd(page);
    await page.waitForFunction(([key, version]) => localStorage.getItem(key) === version, [KEY, NEW]);
    await expectQuiet(page);
    await page.reload({ waitUntil: "networkidle" });
    await page.clock.runFor(3000);
    assert.equal(await flights(page), 0, "dieselbe Version, kein zweiter Flug");
    assert.deepEqual(errors, []);
  } finally {
    await context.close();
  }

  // Ohne Flug: reduzierte Bewegung, schmales Fenster, kein WebGL 2. Kein Fehler, die Version bleibt ungemerkt.
  for (const options of [{ reducedMotion: "reduce" }, { width: 1000 }, { noWebgl: true }]) {
    const quiet = await openApp({ version: NEW, remembered: OLD, ...options });
    try {
      const what = JSON.stringify(options);
      await quiet.page.clock.runFor(3000);
      assert.equal(await flights(quiet.page), 0, what);
      assert.equal(await quiet.remembered(), OLD, what);
      assert.deepEqual(quiet.errors, [], what);
      assert.deepEqual(quiet.loaded.filter((file) => file.endsWith(".webp")), [], `${what}: keine Bilder`);
    } finally {
      await quiet.context.close();
    }
  }
});

test("[worker] Wartet nach einem Deploy ein neuer Service Worker, fliegt Buddy erst nach dem Neuladen, und der Precache enthält ihn nicht", async () => {
  const context = await browser.newContext({ viewport: { width: 1280, height: 720 } });
  try {
    // Erster Besuch ohne App (offline.html liegt im Scope): der alte Worker übernimmt.
    const page = await context.newPage();
    await page.goto(`${origin}/offline.html`);
    const cached = await page.evaluate(async () => {
      await navigator.serviceWorker.register("/sw.js");
      await navigator.serviceWorker.ready;
      const names = await caches.keys();
      return (await Promise.all(names.map(async (name) => (await (await caches.open(name)).keys()).map((r) => r.url)))).flat();
    });
    assert.ok(cached.length > 0, "der Precache fehlt");
    assert.deepEqual(cached.filter((url) => /buddy-(flug|teile|flamme)/.test(url)), []);

    newWorker = true;
    // Je Laden der Seite eine Zeile: war Buddy unterwegs?
    await page.addInitScript(watch, { key: KEY, remembered: OLD, noWebgl: false });
    await page.addInitScript(() => {
      const loads = JSON.parse(sessionStorage.getItem("loads") ?? "[]");
      addEventListener("pagehide", () => sessionStorage.setItem("loads", JSON.stringify([...loads, window.__flights])));
    });
    await page.goto(`${origin}/`);
    await page.waitForFunction(() => JSON.parse(sessionStorage.getItem("loads") ?? "[]").length >= 1 && window.__flights === 1, null, { timeout: 60000 });
    const loads = await page.evaluate(() => JSON.parse(sessionStorage.getItem("loads")));
    assert.deepEqual(loads, [0], "genau ein Neuladen, davor kein Flug");
  } finally {
    newWorker = false;
    await context.close();
  }
});
