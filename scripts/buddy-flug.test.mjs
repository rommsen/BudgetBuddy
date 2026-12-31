// scripts/buddy-flug.test.mjs
//
// design-system-bf7ry: Buddys Flug im Browser. Ob geflogen wird, entscheiden reine Funktionen (`DeployFlight.decide`,
// `BuddyFlight.allowed`, geprüft in `src/Tests/BuddyFlightTests.fs`). Hier steht, was nur der Browser zeigt: Halten mit
// der Maus, Laden erst bei Bedarf, Bühne ohne Klicks, Ende ohne requestAnimationFrame, Merken nach der Landung und das
// Zusammenspiel mit einem wartenden Service Worker (ADR 0057). Wie der Flug aussieht, prüft kein Test.
//
// Dazu der Wechsel von Buddys Gesicht (design-system-de2yr) in der Kachel und im Flug. Welches Gesicht wann kommt, entscheiden
// `BudgetFace` und `BuddyFace` (geprüft in `src/Tests/BuddyFaceTests.fs`).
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
/// Nach einem Deploy: der Server liefert einen geänderten Worker aus, aber erst nach `release`. `asked` erfüllt sich mit
/// der ersten Anfrage danach.
let newWorker = null;

function holdNewWorker() {
  const held = {};
  held.asked = new Promise((resolve) => (held.ask = resolve));
  held.released = new Promise((resolve) => (held.release = resolve));
  return held;
}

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
    if (pathname === "/sw.js" && newWorker) {
      newWorker.ask();
      newWorker.released.then(() => res.end(`${fs.readFileSync(file, "utf8")}\n// neuer Stand\n`));
    } else res.end(fs.readFileSync(file));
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

const versionRead = (page) => page.waitForResponse(/ServerInfoApi\/getServerVersion/);

const FACE_KEY = "bb-buddy-gesicht";
const eur = (amount) => ({ Amount: amount, Currency: "EUR" });
/// Ein Monat, dessen Status `face` ergibt (Regel in `Components/Budget/Status.fs`).
const monthFor = (face) => ({
  Month: "2026-12-01", ToBeBudgeted: eur(face === "rot" ? -45 : 120), Groups: [], CopiedAt: null,
  MonthOverspent: eur(face === "gelb" ? -38.5 : 0), PreviousMonthOverspent: null, MonthOverspentParts: null, PreviousMonthOverspentParts: null,
});

/// Sammelt, welche Dateien des Flugs und des Wechsels die Seite anfragt.
function flightFiles(page) {
  const loaded = [];
  page.on("request", (r) => /buddy-(flug|teile|flamme|wechsel)/.test(r.url()) && loaded.push(path.basename(new URL(r.url()).pathname).replace(/-[\w-]{8}(\.\w+)$/, "$1")));
  return loaded;
}

/// Zählt im Fenster, wie oft die Bühne (`__flights`) und der große Kopf (`__turns`) sichtbar wurden und wie oft ein Bild
/// angefordert wird (`__frames`). `__both` sagt, ob beides je zugleich zu sehen war.
function watch({ key, remembered, noWebgl, faceKey, face }) {
  if (remembered && !localStorage.getItem(key)) localStorage.setItem(key, remembered);
  if (face && !localStorage.getItem(faceKey)) localStorage.setItem(faceKey, face);
  window.__flights = 0;
  window.__turns = 0;
  window.__both = false;
  window.__frames = 0;
  const raf = window.requestAnimationFrame.bind(window);
  window.requestAnimationFrame = (f) => {
    window.__frames++;
    return raf(f);
  };
  if (noWebgl) HTMLCanvasElement.prototype.getContext = () => null;
  let seen = false;
  let turning = false;
  const shows = (id) => {
    const element = document.querySelector(`[data-testid="${id}"]`);
    return element !== null && getComputedStyle(element).visibility === "visible";
  };
  new MutationObserver(() => {
    const visible = shows("buddy-buehne");
    const big = shows("buddy-wechsel");
    if (visible && !seen) window.__flights++;
    if (big && !turning) window.__turns++;
    if (visible && big) window.__both = true;
    seen = visible;
    turning = big;
  }).observe(document, { subtree: true, attributes: true, attributeFilter: ["style"] });
}

/// `face` ist das gemerkte Gesicht, `budget.face` der Status, den der Server gerade liefert (`null`: nicht lesbar). Ohne
/// `budget` kommt der Monat der Übersicht. `failOnce`: die erste Anfrage auf diesen Pfad scheitert.
/// `realClock`: die Uhr der Seite bleibt echt, für Fälle, die nur auf Bedingungen warten. Am 2026-12-31 stand die gestellte Uhr
/// dort unter Last wieder auf der Startzeit, Zeitgeber von BB liefen nicht mehr ab, und das Gate war rot. Der Grund in
/// Playwright ist offen.
async function openApp({ version, remembered, noWebgl = false, width = 1280, reducedMotion = "no-preference", face, budget, failOnce, realClock = false, route = "/budget" }) {
  const context = await browser.newContext({ viewport: { width, height: 720 }, reducedMotion, serviceWorkers: "block" });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  const errors = [];
  const loaded = flightFiles(page);
  const drawerAsked = page.waitForRequest(/buddy-flug/).catch(() => null);
  page.on("pageerror", (e) => errors.push(e.message));
  // Die Uhr der Seite läuft nur, wenn der Test sie weiterstellt (`runFor`): „es passiert nichts“ ist damit eine Aussage
  // über die Zeit der Seite, und ein Flug hängt nicht an der Geschwindigkeit des Rechners.
  if (!realClock) await page.clock.install({ time: START });
  await page.addInitScript(watch, { key: KEY, remembered, noWebgl, faceKey: FACE_KEY, face });
  await stateNamed("uebersicht").mock(page);
  const months = [];
  if (budget) {
    await page.route("**/api/BudgetApi/getBudgetMonth", (r) => {
      months.push(...JSON.parse(r.request().postData()));
      return r.fulfill({ contentType: "application/json", body: JSON.stringify(budget.face ? { Ok: monthFor(budget.face) } : { Error: "nicht lesbar" }) });
    });
  }
  if (failOnce) await page.route(failOnce, (r) => r.abort(), { times: 1 });
  await page.route("**/api/ServerInfoApi/getServerVersion", (r) => r.fulfill({ contentType: "application/json", body: JSON.stringify(version) }));
  await Promise.all([versionRead(page), page.goto(`${origin}/#${route}`, { waitUntil: "networkidle" })]);
  if (!realClock) await page.clock.pauseAt(new Date(START.getTime() + 3600_000));
  return { context, page, errors, loaded, months, drawerAsked, remembered: () => page.evaluate((key) => localStorage.getItem(key), KEY) };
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

/// Nach der Landung: der Kopf steht in der Kachel, und niemand fordert mehr Bilder an. Der Kopf blieb einmal unsichtbar,
/// wenn bei der Landung kein Funke mehr da war.
async function expectQuiet(page) {
  assert.equal(await tileOf(page).locator("img").evaluate((img) => getComputedStyle(img).opacity), "1", "der Kopf steht wieder in der Kachel");
  const before = await page.evaluate(() => window.__frames);
  await page.clock.runFor(500);
  assert.equal(await page.evaluate(() => window.__frames), before, "nach der Landung läuft kein requestAnimationFrame");
}

/// Das Gesicht im Bild der Kachel. `decode` scheitert, wenn das Bild fehlt.
const tileFace = (page) =>
  tileOf(page).locator("img").evaluate(async (img) => (await img.decode(), img.getAttribute("src")).match(/buddy-kopf-(?:(gelb|rot)-)?64/)[1] ?? "gruen");
const turns = (page) => page.evaluate(() => window.__turns);
const rememberedFace = (page) => page.evaluate((key) => localStorage.getItem(key), FACE_KEY);

/// Wartet, bis der Wechsel Nummer `count` beendet ist. Er läuft in echter Zeit, nicht nach der Uhr der Seite.
const turned = (page, count) =>
  page.waitForFunction((n) => window.__turns === n && getComputedStyle(document.querySelector('[data-testid="buddy-wechsel"]')).visibility === "hidden", count);

/// Hält jeden Wechsel an seinem Anfang an, bis `letTurn`: so hängt „während des Wechsels“ nicht am Tempo des Rechners.
const holdTurn = (page) =>
  page.evaluate(() => {
    const animate = Element.prototype.animate;
    const held = [];
    Element.prototype.animate = function (...args) {
      const run = animate.apply(this, args);
      if (this.closest('[data-testid="buddy-wechsel"]')) {
        run.pause();
        held.push(run);
      }
      return run;
    };
    window.__letTurn = () => {
      Element.prototype.animate = animate;
      held.forEach((run) => run.play());
    };
  });
const letTurn = (page) => page.evaluate(() => window.__letTurn());

/// BB kommt nach drei Minuten wieder in den Vordergrund und liest den Monat nach.
async function comeBack(page) {
  await page.clock.fastForward(180_000);
  await page.evaluate(() => document.dispatchEvent(new Event("visibilitychange")));
  // Elmish startet einen Aufruf über einen Zeitgeber, die Uhr der Seite muss dafür weiterlaufen.
  await Promise.all([page.waitForResponse(/getBudgetMonth/), page.clock.runFor(50)]);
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
    // Während des Flugs bleibt die Seite bedienbar: der Klick auf einen Ort geht durch die Bühne, Screenreader sehen sie nicht.
    assert.equal(await page.getByTestId("buddy-buehne").getAttribute("aria-hidden"), "true");
    assert.equal(await tile.locator("img").evaluate((img) => getComputedStyle(img).opacity), "0", "der Kopf ist unterwegs");
    await page.locator("aside").getByRole("button", { name: "Budget", exact: true }).click();
    await page.waitForURL(/#\/budget$/);
    // Ein zweiter Auslöser im Flug startet nichts, auch wenn der Zeiger bis nach der Landung liegen bleibt.
    await tile.hover();
    await flyToEnd(page);
    await expectQuiet(page);
    await page.clock.runFor(2000);
    assert.equal(await flights(page), 1, "für einen zweiten Flug muss der Zeiger die Kachel verlassen");

    // Ein Fehler mitten im Flug räumt auf: Bühne weg, Kopf zurück, und das nächste Halten fliegt wieder.
    // Bis dahin blieb die Bühne stehen, der Kopf fehlte, und bis zum Neuladen startete kein Flug mehr.
    const again = async (count) => {
      await page.mouse.move(700, 500);
      // Die Kachel federt nach der Landung in echter Zeit nach, erst danach ist der Flug zu Ende.
      await tile.evaluate((el) => Promise.allSettled(el.getAnimations().map((a) => a.finished)));
      await tile.hover();
      await page.clock.runFor(1100);
      await page.waitForFunction((n) => window.__flights === n, count);
    };
    await again(2);
    await page.evaluate(() => {
      const draw = WebGL2RenderingContext.prototype.drawElements;
      WebGL2RenderingContext.prototype.drawElements = function () {
        WebGL2RenderingContext.prototype.drawElements = draw;
        throw new Error("Fehler im Flug (Test)");
      };
    });
    await page.clock.runFor(100);
    assert.ok(await hidden(page), "nach einem Fehler im Flug ist die Bühne unsichtbar");
    await expectQuiet(page);
    await again(3);
    await flyToEnd(page);
    assert.deepEqual(errors, []);
  } finally {
    await context.close();
  }
});

test("[flow:buddy-deploy] Nach einem Deploy fliegt Buddy beim Laden einmal und merkt die Version nach der Landung", async () => {
  const { context, page, errors, loaded, remembered } = await openApp({ version: NEW, remembered: OLD });
  try {
    await prepared(page);
    await page.clock.runFor(1000);
    await started(page);
    assert.equal(await remembered(), OLD, "gemerkt wird erst nach der Landung");
    await flyToEnd(page);
    await page.waitForFunction(([key, version]) => localStorage.getItem(key) === version, [KEY, NEW]);
    await expectQuiet(page);
    loaded.length = 0;
    // Mit angehaltener Uhr käme die App nach dem Neuladen nicht bis zur Abfrage der Version.
    await page.clock.resume();
    await Promise.all([versionRead(page), page.reload({ waitUntil: "networkidle" })]);
    await page.clock.runFor(3000);
    assert.equal(await flights(page), 0, "dieselbe Version, kein zweiter Flug");
    assert.deepEqual(loaded, [], "dieselbe Version, nichts geladen");
    assert.deepEqual(errors, []);
  } finally {
    await context.close();
  }

  // Erster Besuch: sofort merken, ohne Flug. Bliebe die Version ungemerkt, flöge Buddy nach keinem Deploy.
  const first = await openApp({ version: NEW });
  try {
    await first.page.waitForFunction(([key, version]) => localStorage.getItem(key) === version, [KEY, NEW]);
    await first.page.clock.runFor(3000);
    assert.equal(await flights(first.page), 0, "erster Besuch, kein Flug");
    assert.deepEqual(first.loaded, [], "erster Besuch, nichts geladen");
  } finally {
    await first.context.close();
  }

  // Ohne Flug: reduzierte Bewegung, schmales Fenster, kein WebGL 2. Kein Fehler, die Version bleibt ungemerkt.
  for (const options of [{ reducedMotion: "reduce" }, { width: 1000 }, { noWebgl: true }]) {
    const quiet = await openApp({ version: NEW, remembered: OLD, ...options });
    try {
      const what = JSON.stringify(options);
      // Ohne WebGL 2 lädt der Zeichner und lehnt dann ab, sonst lädt gar nichts.
      if (options.noWebgl) await quiet.drawerAsked;
      await quiet.page.clock.runFor(3000);
      assert.equal(await flights(quiet.page), 0, what);
      assert.equal(await quiet.remembered(), OLD, what);
      assert.deepEqual(quiet.errors, [], what);
      assert.deepEqual(quiet.loaded, options.noWebgl ? ["buddy-flug.js"] : [], `${what}: keine Bilder`);
    } finally {
      await quiet.context.close();
    }
  }
});

test("[flow:buddy-wechsel] Ändert sich der Budgetstatus, wechselt Buddy auf jeder Seite einmal das Gesicht, in der Kachel und im Flug", async () => {
  // Gemerkt ist Grün, der Monat ist gelb: der Wechsel läuft beim Öffnen, auch ohne Übersicht.
  const budget = { face: "gelb" };
  const { context, page, errors, loaded, months } = await openApp({ version: null, face: "gruen", budget, route: "/settings" });
  try {
    await turned(page, 1);
    assert.deepEqual(months, ["2026-12-01"], "gelesen ist der laufende Monat, einmal");
    assert.equal(await tileFace(page), "gelb");
    assert.equal(await rememberedFace(page), "gelb");
    assert.equal(loaded.filter((file) => file === "buddy-wechsel.js").length, 1);

    // Während des Wechsels ist die Seite bedienbar, und Halten startet keinen Flug.
    budget.face = "rot";
    await holdTurn(page);
    await comeBack(page);
    await page.waitForFunction(() => window.__turns === 2);
    const big = page.getByTestId("buddy-wechsel");
    assert.equal(await tileOf(page).locator("img").evaluate((img) => getComputedStyle(img).opacity), "0", "der Kopf ist aus der Kachel");
    assert.equal(await big.evaluate((el) => getComputedStyle(el).pointerEvents), "none");
    assert.equal(await big.evaluate((el) => el.closest("[aria-hidden]") !== null), true);
    await tileOf(page).hover();
    await page.clock.runFor(1100);
    await letTurn(page);
    await turned(page, 2);
    assert.equal(await flights(page), 0, "kein Flug im Wechsel");
    assert.equal(await tileFace(page), "rot");
    await expectQuiet(page);

    // Im Flug tauscht er unterwegs, danach steht dasselbe Gesicht in der Kachel, ohne zweiten Wechsel.
    await page.mouse.move(700, 500);
    await tileOf(page).hover();
    await prepared(page);
    await page.clock.runFor(1100);
    await started(page);
    budget.face = "gruen";
    await comeBack(page);
    await flyToEnd(page);
    await expectQuiet(page);
    await tileOf(page).evaluate((el) => Promise.allSettled(el.getAnimations().map((a) => a.finished)));
    assert.equal(await tileFace(page), "gruen");
    assert.equal(await rememberedFace(page), "gruen");
    assert.equal(await turns(page), 2, "nach der Landung kein zweiter Wechsel");
    assert.equal(await page.evaluate(() => window.__both), false, "der große Kopf ist im Flug unsichtbar");
    assert.deepEqual(errors, []);
  } finally {
    await context.close();
  }

  // Lädt ein Bild einmal nicht, tauscht nur die Kachel, und der nächste Wechsel läuft wieder. Bis zum Review am 2026-12-31
  // blieb der Wechsel nach einem Netzfehler bis zum Neuladen aus.
  const later = { face: "gelb" };
  const broken = await openApp({ version: null, face: "gruen", budget: later, failOnce: "**/wechsel-kopf*" });
  try {
    await broken.page.waitForFunction((key) => localStorage.getItem(key) === "gelb", FACE_KEY);
    assert.equal(await tileFace(broken.page), "gelb", "ohne Wechsel steht das neue Bild");
    assert.equal(await turns(broken.page), 0, "das Bild fehlte");
    later.face = "rot";
    await comeBack(broken.page);
    await turned(broken.page, 1);
    assert.equal(await tileFace(broken.page), "rot");
  } finally {
    await broken.context.close();
  }

  // Beim Laden nach einem Deploy: erst der Wechsel, dann der Flug.
  const both = await openApp({ version: NEW, remembered: OLD, face: "gruen", budget: { face: "rot" }, realClock: true });
  try {
    await turned(both.page, 1);
    await started(both.page);
    assert.equal(await both.page.evaluate(() => window.__both), false, "nie beides zugleich");
    assert.equal(await tileFace(both.page), "rot");
  } finally {
    await both.context.close();
  }

  // Ohne Wechsel: erster Besuch, weniger Bewegung. Das Bild steht sofort da.
  for (const options of [{}, { face: "gruen", reducedMotion: "reduce" }]) {
    const still = await openApp({ version: null, budget: { face: "rot" }, realClock: true, ...options });
    try {
      const what = JSON.stringify(options);
      await still.page.waitForFunction((key) => localStorage.getItem(key) === "rot", FACE_KEY);
      assert.equal(await tileFace(still.page), "rot", what);
      assert.equal(await turns(still.page), 0, what);
      assert.deepEqual(still.loaded, [], `${what}: der Wechsel lädt nicht`);
    } finally {
      await still.context.close();
    }
  }

  // Unter 1024 px liest BB keinen Status. Wird das Fenster breiter, kommt der Kopf mit dem Wechsel.
  const narrow = await openApp({ version: null, face: "gruen", budget: { face: "rot" }, width: 1000, route: "/settings", realClock: true });
  try {
    assert.deepEqual(narrow.months, [], "kein Lesen ohne Kopf");
    await narrow.page.setViewportSize({ width: 1280, height: 720 });
    await turned(narrow.page, 1);
    assert.equal(await tileFace(narrow.page), "rot");
  } finally {
    await narrow.context.close();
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
    assert.deepEqual(cached.filter((url) => /buddy-(flug|teile|flamme|wechsel)/.test(url)), []);

    newWorker = holdNewWorker();
    const loaded = flightFiles(page);
    await page.clock.install();
    // Je Laden der Seite eine Zeile: war Buddy unterwegs?
    await page.addInitScript(watch, { key: KEY, remembered: OLD, noWebgl: false });
    await page.addInitScript(() => {
      const loads = JSON.parse(sessionStorage.getItem("loads") ?? "[]");
      addEventListener("pagehide", () => sessionStorage.setItem("loads", JSON.stringify([...loads, window.__flights])));
    });
    // Der neue Worker ist unterwegs, die Version gelesen: Buddy wartet, er lädt nicht einmal den Zeichner.
    await Promise.all([newWorker.asked, versionRead(page), page.goto(`${origin}/`, { waitUntil: "networkidle" })]);
    await page.clock.runFor(3000);
    assert.equal(await flights(page), 0, "solange der neue Worker lädt, kein Flug");
    assert.deepEqual(loaded, [], "solange der neue Worker lädt, kein Zeichner");
    newWorker.release();
    await page.waitForFunction(() => JSON.parse(sessionStorage.getItem("loads") ?? "[]").length >= 1 && window.__flights === 1, null, { timeout: 60000 });
    const loads = await page.evaluate(() => JSON.parse(sessionStorage.getItem("loads")));
    assert.deepEqual(loads, [0], "genau ein Neuladen, davor kein Flug");
  } finally {
    newWorker?.release();
    newWorker = null;
    await context.close();
  }
});
