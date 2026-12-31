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
// Am Handy sitzt der Kopf in der Leiste unten, von 768 bis 1023 px in der Rail (design-system-jynde): Halten mit dem Finger,
// ausgeblendete Leiste, Start und Landung im Bild.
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
/// angefordert wird (`__frames`). `__both` sagt, ob beides je zugleich zu sehen war. `__faces` zählt, wie oft BB nach einem
/// Lesen des Monats ein Gesicht übernahm: es merkt sich dabei jedes Mal das gezeigte.
function watch({ key, remembered, noWebgl, faceKey, face }) {
  if (remembered && !localStorage.getItem(key)) localStorage.setItem(key, remembered);
  if (face && !localStorage.getItem(faceKey)) localStorage.setItem(faceKey, face);
  window.__flights = 0;
  window.__turns = 0;
  window.__both = false;
  window.__frames = 0;
  window.__faces = 0;
  const setItem = Storage.prototype.setItem;
  Storage.prototype.setItem = function (name, value) {
    if (name === faceKey) window.__faces++;
    return setItem.call(this, name, value);
  };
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

/// Hält die gestellte Uhr eine Stunde nach dem Start an. Playwright 1.56.1 verliert diesen Stand selten wieder (gemessen am
/// 2026-12-31: etwa jeder zehnte Lauf, am PC wie am Handy): Ein noch laufender Takt endet nach `pauseAt` und setzt die Zeit auf
/// seinen alten Wert (`_advanceNow` in `ClockController`). Dann wird kein Bild mehr gezeichnet, und sie rückt hier erneut vor.
async function holdClock(page) {
  for (let hour = 1; hour < 6; hour++) {
    if ((await page.evaluate(() => Date.now())) >= START.getTime() + 3600_000) return;
    await page.clock.pauseAt(new Date(START.getTime() + hour * 3600_000));
  }
  assert.fail("die Uhr der Seite bleibt nicht stehen");
}

/// `face` ist das gemerkte Gesicht, `budget.face` der Status, den der Server gerade liefert (`null`: nicht lesbar). Ohne
/// `budget` kommt der Monat der Übersicht. `failOnce`: die erste Anfrage auf diesen Pfad scheitert.
/// `realClock`: die Uhr der Seite bleibt echt, für Fälle, die nur auf Bedingungen warten. Am 2026-12-31 stand die gestellte Uhr
/// dort unter Last wieder auf der Startzeit, Zeitgeber von BB liefen nicht mehr ab, und das Gate war rot. Der Grund ist
/// wahrscheinlich derselbe wie bei `holdClock`.
async function openApp({ version, remembered, noWebgl = false, width = 1280, reducedMotion = "no-preference", face, budget, failOnce, realClock = false, route = "/budget", touch = false, height = 720 }) {
  const context = await browser.newContext({ viewport: { width, height }, reducedMotion, serviceWorkers: "block", hasTouch: touch, isMobile: touch });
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
  // Das erste Lesen des Monats ist angekommen. Lief es noch, wenn der Test die App in den Vordergrund holte, las BB nicht neu und
  // der Wechsel blieb aus: am 2026-12-31 war das Gate damit rot, nachgestellt mit einer um 300 ms späteren Antwort.
  if (budget?.face) await page.waitForFunction(() => window.__faces > 0);
  if (!realClock) await holdClock(page);
  return { context, page, errors, loaded, months, drawerAsked, remembered: () => page.evaluate((key) => localStorage.getItem(key), KEY) };
}

/// Der sichtbare Kopf. Leiste, Rail und Seitenleiste stehen zugleich im Dokument.
const tileOf = (page) => page.locator('[data-testid="buddy-kachel"]').filter({ visible: true });
const flights = (page) => page.evaluate(() => window.__flights);
const hidden = (page) => page.evaluate(() => getComputedStyle(document.querySelector('[data-testid="buddy-buehne"]')).visibility === "hidden");
const started = (page) => page.waitForFunction(() => window.__flights === 1);

/// Zeichner und Bilder sind geladen und einmal unsichtbar gezeichnet: die Figur hat dann ihre erste Lage.
const prepared = (page) => page.waitForFunction(() => document.querySelector('[data-testid="buddy-figur"]').style.transform !== "");

/// Stellt die Uhr der Seite weiter, bis die Bühne wieder unsichtbar ist. Sie springt um 250 ms je Bild (`fastForward`),
/// sonst zeichnet der Browser im Gate ohne Grafikkarte rund 600 Bilder und braucht dafür eine Minute.
async function flyToEnd(page) {
  for (let i = 0; i < MAX_FRAMES && !(await hidden(page)); i++) {
    await holdClock(page);
    await page.clock.fastForward(250);
  }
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
  tileOf(page).locator("img").evaluate(async (img) => (await img.decode(), img.getAttribute("src")).match(/buddy-kopf-(?:frei-)?(gruen|gelb|rot)?/)[1] ?? "gruen");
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
    /// Die Lage des großen Kopfs über den ganzen Wechsel, alle 25 ms, als [links, oben, rechts, unten].
    window.__turnPath = () => {
      const path = [];
      for (let t = 0; t < 1500; t += 25) {
        held.forEach((run) => (run.currentTime = t));
        const box = document.querySelector('[data-testid="buddy-wechsel"]').getBoundingClientRect();
        path.push([box.left, box.top, box.right, box.bottom]);
      }
      return path;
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

  // Am Handy fliegt er ebenso, aus der Leiste unten.
  const phone = await openApp({ version: NEW, remembered: OLD, width: 412, height: 915, touch: true });
  try {
    await prepared(phone.page);
    await phone.page.clock.runFor(1000);
    await started(phone.page);
    assert.equal(await phone.remembered(), OLD, "Handy: gemerkt wird erst nach der Landung");
    await flyToEnd(phone.page);
    await phone.page.waitForFunction(([key, version]) => localStorage.getItem(key) === version, [KEY, NEW]);
    await expectQuiet(phone.page);
  } finally {
    await phone.context.close();
  }

  // Ohne Flug: reduzierte Bewegung, kein WebGL 2, beim Durchgehen am Handy ausgeblendete Leiste. Kein Fehler, die Version
  // bleibt ungemerkt.
  for (const options of [{ reducedMotion: "reduce" }, { noWebgl: true }, { width: 412, height: 915, touch: true, route: "/review" }]) {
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

  // Wechselt die Breite, trägt der dann sichtbare Kopf das aktuelle Gesicht, und der nächste Wechsel startet von ihm.
  const lean = { face: "gelb" };
  const turnedPhone = await openApp({ version: null, face: "gruen", budget: lean, width: 412, height: 915, route: "/settings" });
  try {
    await turned(turnedPhone.page, 1);
    assert.equal(await tileFace(turnedPhone.page), "gelb", "Leiste");
    for (const [width, height, next, count] of [[900, 412, "rot", 2], [1280, 720, "gruen", 3]]) {
      await turnedPhone.page.setViewportSize({ width, height });
      assert.equal(await tileFace(turnedPhone.page), lean.face, `${width} px: Gesicht nach dem Wechsel der Breite`);
      lean.face = next;
      await holdTurn(turnedPhone.page);
      await comeBack(turnedPhone.page);
      await turnedPhone.page.waitForFunction((n) => window.__turns === n, count);
      const middle = (el) => {
        const box = el.getBoundingClientRect();
        return [Math.round(box.left + box.width / 2), Math.round(box.top + box.height / 2)];
      };
      assert.deepEqual(await turnedPhone.page.getByTestId("buddy-wechsel").evaluate(middle), await tileOf(turnedPhone.page).evaluate(middle), `${width} px: Start am sichtbaren Kopf`);
      await letTurn(turnedPhone.page);
      await turned(turnedPhone.page, count);
      assert.equal(await tileFace(turnedPhone.page), next, `${width} px: neues Gesicht`);
    }

    // Verschwindet der Kopf mitten im Wechsel, endet der Wechsel sofort. Der dann sichtbare Kopf trägt das neue Gesicht.
    lean.face = "gelb";
    await holdTurn(turnedPhone.page);
    await comeBack(turnedPhone.page);
    await turnedPhone.page.waitForFunction(() => window.__turns === 4);
    await turnedPhone.page.setViewportSize({ width: 412, height: 915 });
    await turnedPhone.page.clock.runFor(100);
    await turned(turnedPhone.page, 4);
    assert.equal(await tileFace(turnedPhone.page), "gelb", "Leiste nach dem abgebrochenen Wechsel");
    await expectQuiet(turnedPhone.page);
    assert.deepEqual(turnedPhone.errors, []);
  } finally {
    await turnedPhone.context.close();
  }

  // Verschwindet die Leiste, während die Bilder des Wechsels laden, erscheint der große Kopf nicht. Bis zum Review am 2026-12-31
  // blitzte er dann oben links auf.
  const slow = { face: "gelb" };
  const loading = await openApp({ version: null, face: "gelb", budget: slow, width: 412, height: 915 });
  try {
    let release;
    const released = new Promise((resolve) => (release = resolve));
    await loading.page.route("**/wechsel-kopf*", async (r) => (await released, r.continue()));
    slow.face = "rot";
    const asked = loading.page.waitForRequest(/wechsel-kopf/);
    await comeBack(loading.page);
    await asked;
    await loading.page.evaluate(() => (location.hash = "#/review"));
    await loading.page.clock.runFor(100);
    await tileOf(loading.page).waitFor({ state: "hidden" });
    release();
    await loading.page.waitForFunction((key) => localStorage.getItem(key) === "rot", FACE_KEY);
    assert.equal(await turns(loading.page), 0, "ohne Kopf kein großer Kopf");
    assert.deepEqual(loading.errors, []);
  } finally {
    await loading.context.close();
  }
});

/// Ein Finger über das Protokoll des Browsers: echte Zeiger-Ereignisse samt Klick beim Loslassen.
async function finger(page) {
  const session = await page.context().newCDPSession(page);
  const send = (type, points) => session.send("Input.dispatchTouchEvent", { type, touchPoints: points });
  return {
    async down(locator, part = 0.5) {
      const box = await locator.boundingBox();
      await send("touchStart", [{ x: box.x + box.width / 2, y: box.y + box.height * part }]);
    },
    up: () => send("touchEnd", []),
    cancel: () => send("touchCancel", []),
  };
}

test("[flow:buddy-handy] Am Handy eine Sekunde auf „Übersicht“ halten startet einen Flug, ein Tipp führt zur Übersicht, Loslassen, Wegziehen und Scrollen brechen ab", async () => {
  const budget = { face: "gruen" };
  const { context, page, errors, loaded } = await openApp({ version: null, face: "gruen", budget, width: 412, height: 915, touch: true });
  try {
    const place = page.getByTestId("buddy-ort").filter({ visible: true });
    const touch = await finger(page);
    const go = async (route) => {
      await page.evaluate((hash) => (location.hash = hash), `#${route}`);
      await page.clock.runFor(100);
    };
    const onBudget = () => assert.match(page.url(), /#\/budget$/, "noch auf derselben Seite");

    // Ein kurzer Tipp auf die Beschriftung führt zur Übersicht und lädt nichts vom Flug.
    await touch.down(place, 0.85);
    await page.clock.runFor(100);
    await touch.up();
    await page.waitForURL(/#\/$/);
    await page.clock.runFor(2000);
    assert.deepEqual(loaded, [], "der Tipp lädt weder Zeichner noch Bilder");
    assert.equal(await flights(page), 0, "Tipp");

    // Zu früh losgelassen, weggezogen, vom Scrollen übernommen.
    await go("/budget");
    await touch.down(place);
    await page.clock.runFor(900);
    await touch.up();
    await page.clock.runFor(2000);
    assert.equal(await flights(page), 0, "zu früh losgelassen");
    await go("/budget");
    await touch.down(place);
    await prepared(page);
    await page.clock.runFor(300);
    // Knapp über 10 px. Ein echter Finger meldet erst ab rund 15 px eine Bewegung, dann übernimmt ihn Chromium zum Scrollen.
    await place.evaluate((el) => {
      const box = el.getBoundingClientRect();
      const at = { clientX: box.left + box.width / 2 + 11, clientY: box.top + box.height / 2 };
      el.dispatchEvent(new PointerEvent("pointermove", { bubbles: true, pointerType: "touch", ...at }));
    });
    await page.clock.runFor(2000);
    await touch.up();
    assert.equal(await flights(page), 0, "weggezogen");
    await go("/budget");
    await touch.down(place);
    await page.clock.runFor(300);
    await touch.cancel();
    await page.clock.runFor(2000);
    assert.equal(await flights(page), 0, "der Browser scrollt");
    onBudget();

    // Dreht jemand das Handy beim Halten, verschwindet der gehaltene Kopf. Bis zum Review am 2026-12-31 flog Buddy dann aus dem
    // Kopf der Rail los, den niemand hielt.
    await touch.down(place);
    await prepared(page);
    await page.clock.runFor(300);
    await page.setViewportSize({ width: 915, height: 412 });
    await page.clock.runFor(2000);
    assert.equal(await flights(page), 0, "das Handy gedreht");
    await touch.up();
    await page.setViewportSize({ width: 412, height: 915 });
    await go("/budget");

    // Beim Halten auf der Beschriftung öffnet sich kein Menü und nichts wird markiert. Der Kopf ist unruhig.
    await touch.down(place, 0.85);
    await page.clock.runFor(500);
    assert.equal(await place.evaluate((el) => el.dispatchEvent(new MouseEvent("contextmenu", { bubbles: true, cancelable: true }))), false, "kein Menü");
    assert.equal(await place.evaluate((el) => getComputedStyle(el).userSelect), "none");
    assert.equal(await tileOf(page).evaluate((el) => el.getAnimations().length), 1, "der Kopf bewegt sich");
    await page.clock.runFor(600);
    await started(page);
    await touch.up();
    await page.clock.runFor(500);
    onBudget();

    // Im Flug gehen Tipps durch die Bühne.
    await page.getByRole("button", { name: "Kassenbuch", exact: true }).filter({ visible: true }).tap();
    await page.waitForURL(/#\/ledger$/);
    await flyToEnd(page);
    await expectQuiet(page);
    const settled = () => tileOf(page).evaluate((el) => Promise.allSettled(el.getAnimations().map((a) => a.finished)));
    await settled();

    // Bleibt der Finger liegen, startet kein zweiter Flug. Das Loslassen führt auch dann nicht zur Übersicht.
    await go("/budget");
    await touch.down(place);
    await page.clock.runFor(1100);
    await page.waitForFunction(() => window.__flights === 2);
    await flyToEnd(page);
    await settled();
    await page.clock.runFor(2000);
    assert.equal(await flights(page), 2, "der Finger muss neu aufsetzen");
    await touch.up();
    onBudget();

    // Verschwindet die Leiste im Flug, endet er. Ohne Leiste ändert sich das Gesicht ohne Wechsel, danach trägt es der Kopf.
    await touch.down(place);
    await page.clock.runFor(1100);
    await page.waitForFunction(() => window.__flights === 3);
    await touch.up();
    await go("/review");
    await tileOf(page).waitFor({ state: "hidden" });
    await page.clock.runFor(100);
    assert.ok(await hidden(page), "ohne Kopf kein Flug");
    budget.face = "rot";
    await comeBack(page);
    await page.waitForFunction((key) => localStorage.getItem(key) === "rot", FACE_KEY);
    assert.equal(await turns(page), 0, "ohne Kopf kein Wechsel");
    await go("/budget");
    await tileOf(page).waitFor();
    assert.equal(await tileFace(page), "rot");
    await expectQuiet(page);
    assert.deepEqual(errors, []);
  } finally {
    await context.close();
  }
});

/// Schreibt je Bild des Flugs mit, wo der Ausschnitt der Figur liegt (`__figure`), als [links, oben, rechts, unten].
function traceFlight() {
  window.__figure = [];
  const viewport = WebGL2RenderingContext.prototype.viewport;
  WebGL2RenderingContext.prototype.viewport = function (x, y, w, h) {
    viewport.call(this, x, y, w, h);
    if (this.canvas.dataset.testid !== "buddy-figur" || getComputedStyle(this.canvas).visibility !== "visible") return;
    // Die Lage setzt der Zeichner direkt danach.
    queueMicrotask(() => {
      const m = new DOMMatrix(this.canvas.style.transform);
      window.__figure.push([m.e, m.f, m.e + w * m.a, m.f + h * m.d]);
    });
  };
}

test("[layout] Der große Kopf bleibt am Handy ganz im Bild, und Buddy startet und landet im Kopf der Leiste und der Rail", async () => {
  for (const [width, height] of [[320, 640], [412, 915], [900, 412]]) {
    const what = `${width} × ${height}`;
    // Rot sinkt beim Wechsel, das ist die tiefste Lage.
    const budget = { face: "gruen" };
    const { context, page, errors } = await openApp({ version: null, face: "gruen", budget, width, height, touch: true });
    try {
      // Unter der Leiste liegt am Handy die Safe-Area, hier nachgestellt.
      await page.addStyleTag({ content: "nav.safe-area-pb { padding-bottom: 34px }" });
      await page.evaluate(traceFlight);
      budget.face = "rot";
      await holdTurn(page);
      await comeBack(page);
      await page.waitForFunction(() => window.__turns === 1);
      const big = await page.evaluate(() => window.__turnPath());
      assert.ok(big.some(([left, , right]) => right - left > 119), `${what}: der große Kopf ist gewachsen`);
      for (const [left, top, right, bottom] of big) {
        assert.ok(left >= 0 && top >= 0 && right <= width && bottom <= height, `${what}: großer Kopf bei ${[left, top, right, bottom].map(Math.round)}`);
      }
      await letTurn(page);
      await turned(page, 1);

      const box = await tileOf(page).boundingBox();
      if (width < 768) assert.ok(height - box.y - box.height >= 34, `${what}: die Safe-Area liegt unter dem Kopf`);
      const touch = await finger(page);
      await touch.down(page.getByTestId("buddy-ort").filter({ visible: true }));
      // Beim Halten weicht der Kopf dem Finger aus und bleibt im Bild. In der Rail hob er sich bis zum Review am 2026-12-31 oben hinaus.
      const held = await tileOf(page).evaluate((el) => {
        const [tremble] = el.getAnimations();
        tremble.pause();
        return Array.from({ length: 40 }, (_, i) => {
          tremble.currentTime = i * 25;
          const { left, top, right, bottom } = el.getBoundingClientRect();
          return [left, top, right, bottom];
        });
      });
      for (const [left, top, right, bottom] of held) {
        assert.ok(left >= 0 && top >= 0 && right <= width && bottom <= height, `${what}: Kopf beim Halten bei ${[left, top, right, bottom].map(Math.round)}`);
      }
      await page.clock.runFor(300);
      await prepared(page);
      await page.clock.runFor(800);
      await started(page);
      await touch.up();
      await flyToEnd(page);
      const figure = await page.evaluate(() => window.__figure);
      // So liegt der Ausschnitt, wenn sich der Kopf der Figur mit dem Kopf in der Navigation deckt (`dock` in buddy-flug.mjs).
      const w = (box.width * 0.94) / 0.456;
      const dock = { right: box.x + box.width / 2 + (0.5 - 0.465 + 0.68) * w, top: box.y + box.height / 2 + (0.5 - 0.29 - 0.68) * w };
      for (const [when, frame] of [["Abflug", figure[0]], ["Landung", figure.at(-1)]]) {
        assert.ok(Math.abs(frame[2] - dock.right) <= 3, `${what}, ${when}: rechts ${frame[2]} statt ${dock.right}`);
        assert.ok(Math.abs(frame[1] - Math.max(0, dock.top)) <= 3, `${what}, ${when}: oben ${frame[1]} statt ${dock.top}`);
      }
      // Aus der Leiste unten geht es nur nach oben. Mit den Routen vom PC sank er beim Abflug aus dem Bild.
      if (width < 768) assert.ok(Math.max(...figure.map(([, top]) => top)) <= dock.top + 3, `${what}: Buddy sinkt unter die Leiste`);
      assert.deepEqual(errors, []);
    } finally {
      await context.close();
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
