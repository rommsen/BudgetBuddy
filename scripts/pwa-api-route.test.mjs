// scripts/pwa-api-route.test.mjs
//
// Regression zu infrastructure-yr83a. Bug: Nach einem Proxy-Neustart (Deploy) kamen POST-Anfragen an
// `/api/` in Firefox unvollständig beim Server an ("Unexpected end of request content", Fehler 500),
// bis der Worker von Hand abgemeldet wurde. Der erzeugte Worker hat einen `fetch`-Handler, hatte für
// `/api/` aber keine Route. Firefox schickte die Anfrage dann selbst ans Netz ("network fallback"),
// und auf diesem Weg verliert Firefox beim erneuten Senden den Rumpf. Abhilfe: der Worker beantwortet
// `/api/` selbst mit `NetworkOnly` (ohne Cache, ADR 0010).
//
// Dass der gebaute `sw.js` für `/api/` je eine `NetworkOnly`-Route für POST und GET und keine
// Cache-Strategie hat, prüft `scripts/pwa-update.test.mjs` ohne Browser. Hier steht, was nur der
// Browser zeigt: mit installiertem Worker (Chromium) kommt ein Remoting-Aufruf per POST vollständig
// an, die Antwort stammt aus dem Worker, kein Eintrag landet außerhalb des Precache, und ein
// Verbindungsabbruch endet mit Status 0 (das Retry aus infrastructure-y6atr greift weiter).
// Die API wird hier nicht per `page.route` gemockt: Playwright fängt Anfragen eines Service Workers
// nicht ab. Ein eigener kleiner Server liefert den Build samt `sw.js` und beantwortet `/api/`.
// Den Rumpf-Verlust in Firefox selbst kann der Wächter nicht nachstellen, das prüft die Gegenprobe
// nach dem Deploy.
//
// Ausführen: npm run test:scripts -- scripts/pwa-api-route.test.mjs

import { test, before, after } from "node:test";
import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import fs from "node:fs";
import http from "node:http";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { chromium } from "playwright";

const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
// Mit BB_GUARD_DIST (scripts/run-guards.mjs) gibt es schon ein gebautes Bundle: kein zweiter Build.
const sharedDist = process.env.BB_GUARD_DIST;
let outDir;

before(() => {
  if (sharedDist) {
    outDir = sharedDist;
  } else {
    outDir = fs.mkdtempSync(path.join(os.tmpdir(), "bb-pwa-api-route-"));
    execFileSync("npx", ["vite", "build", "--outDir", outDir, "--emptyOutDir"], {
      cwd: repoRoot,
      stdio: "pipe",
      timeout: 240000,
    });
  }
});

after(() => {
  if (outDir && !sharedDist) fs.rmSync(outDir, { recursive: true, force: true });
});

test("[worker] POST an /api/ geht mit installiertem Worker vollständig über den Worker ans Netz", async () => {
  const received = [];
  const server = http.createServer((req, res) => {
    const pathname = new URL(req.url, "http://localhost").pathname;
    if (pathname.startsWith("/api/")) {
      // Verbindungsabbruch wie beim Proxy-Neustart: der Browser sieht einen Netzfehler.
      if (pathname === "/api/TestApi/drop") {
        req.socket.destroy();
        return;
      }
      const chunks = [];
      req.on("data", (c) => chunks.push(c));
      req.on("end", () => {
        received.push({ method: req.method, pathname, body: Buffer.concat(chunks).toString("utf8") });
        res.writeHead(200, { "Content-Type": "application/json" }).end('{"ok":true}');
      });
      return;
    }
    const file = path.join(outDir, pathname === "/" ? "index.html" : pathname);
    if (!file.startsWith(outDir) || !fs.existsSync(file) || !fs.statSync(file).isFile()) {
      res.writeHead(404).end();
      return;
    }
    const type = file.endsWith(".js") ? "text/javascript" : file.endsWith(".html") ? "text/html" : "application/octet-stream";
    res.writeHead(200, { "Content-Type": type });
    fs.createReadStream(file).pipe(res);
  });
  await new Promise((resolve) => server.listen(0, "127.0.0.1", resolve));
  const origin = `http://127.0.0.1:${server.address().port}`;
  const browser = await chromium.launch();
  try {
    const context = await browser.newContext();
    const page = await context.newPage();
    page.setDefaultTimeout(60000);
    // offline.html liegt im Scope `/`, lädt aber keine App und damit keine eigenen /api-Aufrufe.
    await page.goto(`${origin}/offline.html`);
    await page.evaluate(async () => {
      await navigator.serviceWorker.register("/sw.js");
      await navigator.serviceWorker.ready;
      if (!navigator.serviceWorker.controller) {
        await new Promise((resolve) => navigator.serviceWorker.addEventListener("controllerchange", resolve, { once: true }));
      }
    });

    // Remoting-Aufruf wie Fable.Remoting: XHR, POST, JSON-Rumpf. Der Rumpf ist groß genug, um in
    // mehreren Stücken zu kommen.
    const body = JSON.stringify([{ Payee: "Rumpftest", Memo: "x".repeat(200000) }]);
    const xhr = (url, payload) =>
      page.evaluate(
        ({ url, payload }) =>
          new Promise((resolve) => {
            const r = new XMLHttpRequest();
            r.open("POST", url);
            r.setRequestHeader("Content-Type", "application/json");
            r.onloadend = () => resolve(r.status);
            r.send(payload);
          }),
        { url, payload }
      );

    const responseSeen = page.waitForResponse((r) => r.url().endsWith("/api/TestApi/echo"));
    const status = await xhr("/api/TestApi/echo", body);
    const response = await responseSeen;
    assert.equal(status, 200);
    assert.equal(response.fromServiceWorker(), true, "die Antwort muss aus dem Worker stammen (respondWith)");
    const echo = received.find((r) => r.pathname === "/api/TestApi/echo");
    assert.ok(echo, "der Aufruf kam nicht beim Server an");
    assert.equal(echo.method, "POST");
    assert.equal(echo.body, body, "der Rumpf kam nicht vollständig an");

    const cacheEntries = await page.evaluate(async () => {
      const names = await caches.keys();
      const out = [];
      for (const name of names) {
        const keys = await (await caches.open(name)).keys();
        out.push({ name, apiUrls: keys.map((k) => k.url).filter((u) => new URL(u).pathname.startsWith("/api/")) });
      }
      return out;
    });
    assert.ok(cacheEntries.length > 0, "der Precache fehlt");
    for (const { name, apiUrls } of cacheEntries) {
      assert.match(name, /precache/, `Cache außerhalb des Precache: ${name}`);
      assert.deepEqual(apiUrls, [], `API-Antwort im Cache ${name}`);
    }

    // Steht der Server nicht (Verbindung weg), endet der Aufruf mit Status 0.
    assert.equal(await xhr("/api/TestApi/drop", "[]"), 0);
  } finally {
    await browser.close();
    await new Promise((resolve) => server.close(resolve));
  }
});
