#!/usr/bin/env node
// Skizze design-system-de2yr: Buddys drei Gesichter aus den Mastern lösen.
//
//   node design/skizzen/design-system-de2yr/gesichter.mjs
//
// Schreibt neben die Skizze:
//   kopf-<status>.webp    der Kopf je Status für die Kachel (128 px, Zuschnitt wie public/brand/buddy-kopf-128.png)
//   kopf-leer.webp        derselbe Kopf ohne Gesicht, freigestellt (256 px), für den Wechsel
//   augen-, mund-<status>.webp  das Gesicht als eigene Schicht, deckungsgleich zu kopf-leer (256 px)
//   buddy-teile.webp      der Atlas des Flugs, unten um Augen und Mund in Gelb und Rot ergänzt
//   gesichter.json        Größe des neuen Atlas und Lage der neuen Stücke
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { chromium } from "playwright";

const HERE = path.dirname(fileURLToPath(import.meta.url)), ROOT = path.resolve(HERE, "../../.."), MASTER = path.join(ROOT, "standards/frontend/brand/master");
const uri = (file, type = "jpeg") => `data:image/${type};base64,${fs.readFileSync(file).toString("base64")}`;
const input = {
  kopf: { gruen: uri(`${MASTER}/buddy-kopf-2048.jpeg`), gelb: uri(`${MASTER}/buddy-kopf-gelb-1024.jpeg`), rot: uri(`${MASTER}/buddy-kopf-rot-1024.jpeg`) },
  figur: { gelb: uri(`${MASTER}/buddy-figur-gelb-1024.jpeg`), rot: uri(`${MASTER}/buddy-figur-rot-1024.jpeg`) },
  atlas: uri(path.join(ROOT, "src/Client/DesignSystem/buddy/buddy-teile.webp"), "webp"),
};
const b = await chromium.launch(), p = await b.newPage();
const out = await p.evaluate(async (input) => {
  const load = async (src) => { const i = new Image(); i.src = src; await i.decode(); return i; };
  const canvas = (w, h) => { const c = document.createElement("canvas"); c.width = w; c.height = h; const x = c.getContext("2d", { willReadFrequently: true }); x.imageSmoothingQuality = "high"; return [c, x]; };
  const files = {}, save = (name, c) => (files[name] = c.toDataURL("image/webp", 0.95));
  // Löst eine Ellipse vom Visier: füllt die Fläche dahinter glatt vom Rand her, der Rest ist das leuchtende Gesicht.
  const lift = (x, [ex, ey, rx, ry]) => {
    const bx = ex - rx - 2, by = ey - ry - 2, w = 2 * rx + 4, h = 2 * ry + 4, im = x.getImageData(bx, by, w, h), d = im.data, face = new ImageData(w, h);
    const inside = new Uint8Array(w * h); for (let q = 0; q < w * h; q++) inside[q] = ((q % w) - rx - 2) ** 2 / rx ** 2 + (((q / w) | 0) - ry - 2) ** 2 / ry ** 2 < 1;
    const bg = [0, 1, 2].map((j) => { const g = new Float32Array(w * h); let s = 0, n = 0;
      for (let q = 0; q < w * h; q++) if (!inside[q]) { g[q] = d[q * 4 + j]; s += g[q]; n++; } for (let q = 0; q < w * h; q++) if (inside[q]) g[q] = s / n;
      for (let it = 0; it < 600; it++) for (let q = w; q < w * h - w; q++) if (inside[q]) g[q] += 1.8 * ((g[q - 1] + g[q + 1] + g[q - w] + g[q + w]) / 4 - g[q]);
      return g; });
    for (let q = 0; q < w * h; q++) if (inside[q]) { const o = [0, 1, 2].map((j) => d[q * 4 + j]), g = bg.map((v) => v[q]);
      let a = Math.max(...o.map((v, j) => (v - g[j]) / (255 - g[j]))); a = Math.min(1, Math.max(0, (a - 0.02) / 0.98));
      if (a > 0) o.forEach((v, j) => (face.data[q * 4 + j] = Math.max(0, Math.min(255, (v - g[j] * (1 - a)) / a)))); face.data[q * 4 + 3] = a * 255;
      g.forEach((v, j) => (d[q * 4 + j] = v)); }
    x.putImageData(im, bx, by); const [c, cx] = canvas(w, h); cx.putImageData(face, 0, 0); return { c, bx, by, w, h };
  };

  // Köpfe
  const N = 1024, EYES = [[397, 525, 66, 82], [667, 525, 66, 82]], MOUTH = [[532, 621, 96, 48]], [sx, sy, side] = [76, 72, 872];
  for (const [status, src] of Object.entries(input.kopf)) {
    const [c, x] = canvas(N, N); x.drawImage(await load(src), 0, 0, N, N);
    const cut = (from, size) => { const [o, ox] = canvas(size, size); ox.drawImage(from, sx, sy, side, side, 0, 0, size, size); return o; };
    save(`kopf-${status}.webp`, cut(c, 128));
    for (const [name, list] of [["augen", EYES], ["mund", MOUTH]]) { const [l, lx] = canvas(N, N); for (const e of list) { const f = lift(x, e); lx.drawImage(f.c, f.bx, f.by); } save(`${name}-${status}.webp`, cut(l, 256)); }
    if (status !== "gruen") continue;
    const im = x.getImageData(0, 0, N, N), d = im.data, seen = new Uint8Array(N * N), todo = [0, N - 1, N * N - N, N * N - 1]; // Grund vom Rand her durchsichtig
    const off = (q) => Math.max(Math.abs(d[q * 4] - 8), Math.abs(d[q * 4 + 1] - 8), Math.abs(d[q * 4 + 2] - 26));
    while (todo.length) { const q = todo.pop(); if (seen[q]) continue; seen[q] = 1; const v = off(q); if (v > 28) continue; d[q * 4 + 3] = 255 * Math.min(1, Math.max(0, (v - 14) / 14));
      const X = q % N; if (X) todo.push(q - 1); if (X < N - 1) todo.push(q + 1); if (q >= N) todo.push(q - N); if (q < N * N - N) todo.push(q + N); }
    x.putImageData(im, 0, 0); save("kopf-leer.webp", cut(c, 256));
  }

  // Atlas: Stellen und Maße wie in scripts/teile.mjs
  const atlas = await load(input.atlas), AW = atlas.width, AH = atlas.height, K = 0.625, [a, ax] = canvas(AW, AH + 144), pos = {}; ax.drawImage(atlas, 0, 0); let X = 4;
  for (const [status, src] of Object.entries(input.figur)) {
    const [, x] = canvas(2048, 2048); x.drawImage(await load(src), 0, 0, 2048, 2048);
    for (const [n, e] of [["auge-l", [846, 592, 82, 100]], ["auge-r", [1146, 592, 70, 98]], ["mund", [996, 706, 108, 66]]]) {
      const f = lift(x, e), w = Math.round(f.w * K), h = Math.round(f.h * K); ax.drawImage(f.c, X, AH + 8, w, h); pos[`${n}-${status}`] = [X, AH + 8, w, h]; X += w + 8; } }
  files["buddy-teile.webp"] = a.toDataURL("image/webp", 0.92);
  return { files, json: { size: [AW, AH + 144], pos } };
}, input);
await b.close();
for (const [name, url] of Object.entries(out.files)) fs.writeFileSync(path.join(HERE, name), Buffer.from(url.split(",")[1], "base64"));
fs.writeFileSync(path.join(HERE, "gesichter.json"), JSON.stringify(out.json) + "\n");
console.log(out.json);
