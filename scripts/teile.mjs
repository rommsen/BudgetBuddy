#!/usr/bin/env node
// scripts/teile.mjs
//
// Zerlegt Buddy in die Teile der 3D-Figur für den Flug (design-system-bf7ry). Liest den Master
// standards/frontend/brand/master/buddy-figur-2048.jpeg und schreibt nach src/Client/DesignSystem/buddy/:
//   - buddy-teile.webp: die Farben je Teil, dazu die neu gezeichneten Rückseiten von Kopf und Rumpf und in der untersten
//     Zeile Augen und Mund in Gelb und Rot aus buddy-figur-{gelb,rot}-1024.jpeg (design-system-de2yr)
//   - buddy-teile.json: TEILE, also Umriss, Tiefe und Lage im Bild je Teil (gelesen von buddy-flug.mjs)
// Beide gehören zusammen und entstehen immer im selben Lauf. buddy-flamme.webp erzeugt das Skript nicht, sie ist einmalig
// freigestellt. Das Skript stammt aus der Skizze (design/skizzen/design-system-bf7ry/teile.mjs) und rechnet gleich.
//
//   npm run brand:teile

import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { chromium } from "playwright";
import { loadLift } from "./gesicht-loesen.mjs";

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const MASTERS = path.join(ROOT, "standards/frontend/brand/master");
const OUT = path.join(ROOT, "src/Client/DesignSystem/buddy");

const uri = (name) => "data:image/jpeg;base64," + fs.readFileSync(path.join(MASTERS, name)).toString("base64");
const src = uri("buddy-figur-2048.jpeg"), faces = { gelb: uri("buddy-figur-gelb-1024.jpeg"), rot: uri("buddy-figur-rot-1024.jpeg") };
const b = await chromium.launch(); const p = await b.newPage(); p.on("console", (m) => console.log(m.text())); await loadLift(p);
const r = await p.evaluate(async ({ src, faces }) => {
  const N = 2048, K = 0.625, A = 144, img = new Image(); img.src = src; await img.decode();
  const cv = new OffscreenCanvas(N, N), x = cv.getContext("2d", { willReadFrequently: true }); x.drawImage(img, 0, 0);
  const d = x.getImageData(0, 0, N, N).data;
  const ground = (i) => Math.max(Math.abs(d[i] - 8), Math.abs(d[i + 1] - 8), Math.abs(d[i + 2] - 26)) <= 26;
  const navy = (i) => d[i] < 48 && d[i + 1] < 64 && d[i + 2] < 98 && d[i + 2] > d[i + 1] - 4;
  const mask = (pts) => { x.clearRect(0, 0, N, N); x.fillStyle = "#fff"; x.beginPath(); pts.forEach(([X, Y], i) => (i ? x.lineTo(X, Y) : x.moveTo(X, Y))); x.fill(); const a = x.getImageData(0, 0, N, N).data, o = new Uint8Array(N * N); for (let q = 0; q < N * N; q++) o[q] = a[q * 4 + 3] > 127; return o; };
  const jaw = [[1455, 891], [1187, 893], [1120, 908], [980, 919], [820, 912], [780, 905], [718, 891], [0, 891]];
  const ellR = (rx, ry) => Array.from({ length: A }, (_, i) => { const t = (i / A) * 2 * Math.PI; return 1 / Math.hypot(Math.cos(t) / rx, Math.sin(t) / ry); });
  const inE = (X, Y, cx, cy, rx, ry, e = 2) => Math.abs((X - cx) / rx) ** e + Math.abs((Y - cy) / ry) ** e < 1;
  // Teile: c Mitte, H halbe Tiefe, z Lage in der Tiefe, m erlaubter Bereich im Bild, gap verdeckte Winkel (Grad, y nach unten), E feste Ellipse, no verdeckte Stellen
  const earL = (X, Y) => inE(X, Y, 556, 628, 84, 138), earR = (X, Y) => X > 1346 && Y > 480 && Y < 770, ballL = (X, Y) => inE(X, Y, 631, 1040, 99, 114);
  const P = {
    kopf: { c: [955, 590], H: 335, z: 0, m: mask([[0, 0], [1455, 0], ...jaw]), gap: [[148, 196], [-20, 22]], no: (X, Y) => earL(X, Y) || earR(X, Y), back: "kopf" },
    "ohr-l": { c: [555, 628], H: 100, z: 0, E: [53, 109], m: mask([[480, 490], [612, 490], [612, 770], [480, 770]]) },
    "ohr-r": { c: [1346, 628], H: 100, z: 0, E: [56, 104], m: mask([[1352, 500], [1420, 500], [1420, 750], [1352, 750]]) },
    rumpf: { c: [960, 1230], H: 235, z: 0, m: mask([...jaw.slice(1, 7).map(([X, Y]) => [X, Y + 6]), [600, 1000], [600, 1590], [1330, 1590], [1330, 1250], [1305, 1142], [1303, 1100], [1296, 1055], [1284, 1010], [1264, 972], [1236, 930]]), gap: [[178, 232], [234, 306]], cutY: 1576, no: (X, Y) => ballL(X, Y) || inE(X, Y, 975, 900, 200, 76) || Y < 905, back: "rumpf" },
    hals: { c: [975, 893], H: 150, z: 0, E: [158, 54], m: mask([[790, 916], [1150, 916], [1150, 950], [790, 950]]) },
    duese: { c: [970, 1588], H: 160, z: 0, E: [166, 68], m: mask([[800, 1600], [1140, 1600], [1140, 1668], [800, 1668]]) },
    "kugel-l": { c: [628, 1040], H: 82, z: 25, E: [73, 88], m: mask([[570, 940], [710, 940], [710, 1130], [632, 1130], [628, 1085], [610, 1040], [575, 1010]]) },
    "oberarm-l": { c: [548, 1108], H: 52, z: 78, m: mask([[528, 1012], [556, 1012], [585, 1026], [604, 1046], [617, 1074], [612, 1145], [570, 1203], [545, 1195], [530, 1186], [519, 1160], [502, 1128], [482, 1111], [462, 1099]]) },
    "unterarm-l": { c: [440, 1262], H: 88, z: 74, m: mask([[440, 1088], [482, 1111], [502, 1128], [519, 1160], [530, 1188], [545, 1197], [570, 1203], [560, 1320], [505, 1385], [470, 1406], [430, 1414], [385, 1410], [345, 1392], [310, 1355], [310, 1250]]) },
    "finger-l1": { c: [378, 1455], H: 40, z: 74, m: mask([[310, 1360], [345, 1394], [385, 1412], [441, 1418], [441, 1460], [400, 1560], [300, 1560]]) },
    "finger-l2": { c: [478, 1446], H: 30, z: 86, m: mask([[442, 1416], [505, 1388], [530, 1400], [530, 1500], [450, 1500], [442, 1450]]) },
    "kugel-r": { c: [1262, 1036], H: 78, z: 0, E: [76, 84], m: mask([[1268, 940], [1345, 940], [1345, 1100], [1306, 1100], [1306, 1020]]) },
    "oberarm-r": { c: [1384, 1090], H: 52, z: 0, m: mask([[1344, 1012], [1434, 1030], [1422, 1070], [1420, 1110], [1432, 1140], [1448, 1168], [1310, 1130], [1340, 1080], [1347, 1050]]) },
    "elbogen-r": { c: [1454, 1101], H: 46, z: 0, E: [46, 52], m: mask([[1434, 1060], [1474, 1060], [1474, 1146], [1434, 1146]]) },
    "unterarm-r": { c: [1566, 1040], H: 88, z: 0, m: mask([[1440, 1030], [1500, 950], [1548, 922], [1590, 912], [1630, 920], [1668, 948], [1690, 985], [1700, 1010], [1700, 1100], [1600, 1200], [1450, 1200], [1482, 1110], [1468, 1060], [1447, 1045]]) },
    daumen: { c: [1592, 868], H: 30, z: 58, m: mask([[1545, 912], [1545, 830], [1575, 800], [1610, 800], [1632, 840], [1634, 922], [1590, 911]]) },
    "finger-r": { c: [1712, 926], H: 38, z: -42, m: mask([[1640, 902], [1700, 908], [1800, 888], [1800, 930], [1694, 990], [1668, 948], [1640, 924]]) },
  };
  // Lücken aus Nachbarfarben füllen (Pyramide: verkleinern mit Gewicht, wieder vergrößern)
  const pushPull = (col, w, W, H) => {
    if (W < 2 || H < 2) return; const W2 = (W + 1) >> 1, H2 = (H + 1) >> 1, c2 = new Float32Array(W2 * H2 * 3), w2 = new Float32Array(W2 * H2);
    for (let Y = 0; Y < H; Y++) for (let X = 0; X < W; X++) { const q = Y * W + X, k = (Y >> 1) * W2 + (X >> 1); if (w[q] > 0) { w2[k] += w[q]; for (let j = 0; j < 3; j++) c2[k * 3 + j] += col[q * 3 + j] * w[q]; } }
    for (let k = 0; k < W2 * H2; k++) if (w2[k] > 0) { for (let j = 0; j < 3; j++) c2[k * 3 + j] /= w2[k]; w2[k] = 1; }
    pushPull(c2, w2, W2, H2);
    for (let Y = 0; Y < H; Y++) for (let X = 0; X < W; X++) { const q = Y * W + X; if (w[q] >= 1) continue; const fx = Math.max(0, Math.min(W2 - 1.001, X / 2 - 0.25)), fy = Math.max(0, Math.min(H2 - 1.001, Y / 2 - 0.25)), ix = fx | 0, iy = fy | 0, ax = fx - ix, ay = fy - iy, jx = Math.min(W2 - 1, ix + 1), jy = Math.min(H2 - 1, iy + 1);
      for (let j = 0; j < 3; j++) col[q * 3 + j] = (c2[(iy * W2 + ix) * 3 + j] * (1 - ax) + c2[(iy * W2 + jx) * 3 + j] * ax) * (1 - ay) + (c2[(jy * W2 + ix) * 3 + j] * (1 - ax) + c2[(jy * W2 + jx) * 3 + j] * ax) * ay; }
    w.fill(1);
  };
  const mix = (a, b, t) => a.map((v, i) => v + (b[i] - v) * t);
  const rueck = (X, Y) => { const l = Math.min(1, Math.max(0, 0.5 + (960 - X) / 640 - (Y - 1230) / 1500)); let c = mix([14, 98, 92], [74, 212, 112], sm(0, 1, l)); c = mix(c, [150, 235, 130], 0.5 * Math.exp(-(((X - 770) / 90) ** 2) - ((Y - 1030) / 130) ** 2)); return mix(c, [196, 150, 62], 0.55 * sm(1400, 1580, Y)); };
  const tiles = [], data = {}, sm = (a, b, t) => { const u = Math.min(1, Math.max(0, (t - a) / (b - a))); return u * u * (3 - 2 * u); };
  const tile = (n, w, h, paint) => { const c = document.createElement("canvas"); c.width = w; c.height = h; paint(c.getContext("2d")); tiles.push({ n, c }); };
  const scaled = (n, col, W, H, deco) => { const im = new ImageData(W, H); for (let q = 0; q < W * H; q++) { for (let j = 0; j < 3; j++) im.data[q * 4 + j] = col[q * 3 + j]; im.data[q * 4 + 3] = 255; } const t = new OffscreenCanvas(W, H), tc = t.getContext("2d"); tc.putImageData(im, 0, 0); deco?.(tc); tile(n, Math.round(W * K), Math.round(H * K), (c) => { c.imageSmoothingQuality = "high"; c.drawImage(t, 0, 0, Math.round(W * K), Math.round(H * K)); }); };
  let headBox = null; const sprites = {};
  for (const [n, t] of Object.entries(P)) {
    const [cx, cy] = t.c; let R;
    if (t.E) R = ellR(...t.E); else {
      R = Array.from({ length: A }, (_, i) => { const a = (i / A) * 2 * Math.PI, deg = (a * 180) / Math.PI; if (t.gap?.some(([f, g]) => [deg, deg - 360].some((v) => v >= f && v <= g))) return null;
        const ok = (r) => { const X = Math.round(cx + Math.cos(a) * r), Y = Math.round(cy + Math.sin(a) * r); if (X < 0 || Y < 0 || X >= N || Y >= N || (t.cutY && Y > t.cutY)) return false; const q = Y * N + X; return t.m[q] && !ground(q * 4) && !navy(q * 4); };
        for (let r = 640; r > 4; r--) if (ok(r) && ok(r - 1) && ok(r - 2) && ok(r - 4)) return r + 1; return null; });
      const miss = R.filter((v) => v === null).length;
      for (let i = 0; i < A; i++) if (R[i] === null) { let f = i, g = i; while (R[(f + A) % A] === null || (f !== i && R[(f + A) % A]?.fill)) f--; while (R[g % A] === null) g++; const a = R[(f + A) % A], e = R[g % A], n0 = g - f; const add = []; for (let k = 1; k < n0; k++) add.push([(f + k + A) % A, a + ((e - a) * k) / n0]); add.forEach(([k, v]) => (R[k] = v)); }
      const med = R.map((_, i) => [R[(i + A - 1) % A], R[i], R[(i + 1) % A]].sort((a, b) => a - b)[1]); R = med; for (let k = 0; k < (/finger|daumen/.test(n) ? 14 : n === "rumpf" ? 1 : 3); k++) R = R.map((_, i) => (R[(i + A - 1) % A] + 2 * R[i] + R[(i + 1) % A]) / 4);
      console.log(n, "verdeckt", miss, "Radius", Math.round(Math.min(...R)), Math.round(Math.max(...R)));
    }
    const Rmax = Math.max(...R); let x0 = 1e9, x1 = 0, y0 = 1e9, y1 = 0; R.forEach((v, i) => { const a = (i / A) * 2 * Math.PI, X = cx + Math.cos(a) * v, Y = cy + Math.sin(a) * v; x0 = Math.min(x0, X); x1 = Math.max(x1, X); y0 = Math.min(y0, Y); y1 = Math.max(y1, Y); });
    x0 = Math.floor(x0) - 10; y0 = Math.floor(y0) - 10; const W = Math.ceil((x1 + 10 - x0) / 8) * 8, H = Math.ceil((y1 + 10 - y0) / 8) * 8;
    const rho = (X, Y) => { const a = (Math.atan2(Y - cy, X - cx) / (2 * Math.PI) + 1) % 1 * A, i = a | 0, f = a - i, r = R[i % A] * (1 - f) + R[(i + 1) % A] * f; return [Math.hypot(X - cx, Y - cy) / r, r]; };
    const make = (no) => { const col = new Float32Array(W * H * 3), w = new Float32Array(W * H); for (let Y = 0; Y < H; Y++) for (let X = 0; X < W; X++) { const gx = x0 + X, gy = y0 + Y, q = gy * N + gx, [u, rr] = rho(gx, gy); if (u * rr > rr - 4 || !t.m[q] || ground(q * 4) || no?.(gx, gy, u) || (/finger|daumen/.test(n) && (navy(q * 4) || d[q * 4] > d[q * 4 + 2] + 14)) || ((t.E || (u > 0.88 && !(n === "rumpf" && gy > 1450 && gx < 860))) && [0, 4, -4, 4 * N, -4 * N].some((o) => navy((q + o) * 4)))) continue; const k = Y * W + X; w[k] = 1; for (let j = 0; j < 3; j++) col[k * 3 + j] = d[q * 4 + j]; } pushPull(col, w, W, H); return col; };
    const front = make(t.no);
    if (n === "kopf") { headBox = [x0, y0, W, H];
      for (const [s, ex, ey, rx, ry] of [["auge-l", 846, 592, 82, 100], ["auge-r", 1146, 592, 70, 98], ["mund", 996, 706, 108, 66]]) { // Augen und Mund lösen, Visier dahinter füllen
        const bx = ex - rx - 2, by = ey - ry - 2, bw = 2 * rx + 4, bh = 2 * ry + 4, f = [0, 1, 2].map(() => new Float32Array(bw * bh)), e = new Uint8Array(bw * bh);
        for (let Y = 0; Y < bh; Y++) for (let X = 0; X < bw; X++) e[Y * bw + X] = inE(bx + X, by + Y, ex, ey, rx, ry);
        f.forEach((g, j) => { let su = 0, c = 0; for (let q = 0; q < bw * bh; q++) { g[q] = front[((by - y0 + ((q / bw) | 0)) * W + bx - x0 + (q % bw)) * 3 + j]; if (!e[q]) { su += g[q]; c++; } } for (let q = 0; q < bw * bh; q++) if (e[q]) g[q] = su / c; for (let it = 0; it < 500; it++) for (let q = bw; q < bw * bh - bw; q++) if (e[q]) g[q] += 1.93 * ((g[q - 1] + g[q + 1] + g[q - bw] + g[q + bw]) / 4 - g[q]); });
        const im = new ImageData(bw, bh);
        for (let q = 0; q < bw * bh; q++) if (e[q]) { const k = ((by - y0 + ((q / bw) | 0)) * W + bx - x0 + (q % bw)) * 3, o = [0, 1, 2].map((j) => front[k + j]), g = f.map((v) => v[q]); let a = 0; o.forEach((v, j) => (a = Math.max(a, (v - g[j]) / (255 - g[j])))); a = Math.max(0, Math.min(1, a)); o.forEach((v, j) => { im.data[q * 4 + j] = a > 0.004 ? g[j] + (v - g[j]) / a : 0; front[k + j] = g[j]; }); im.data[q * 4 + 3] = a * 255; }
        const o = new OffscreenCanvas(bw, bh); o.getContext("2d").putImageData(im, 0, 0); tile(s, Math.round(bw * K), Math.round(bh * K), (c) => c.drawImage(o, 0, 0, Math.round(bw * K), Math.round(bh * K))); sprites[s] = { c: [ex, ey], s: [bw, bh] }; }
    }
    scaled(n, front, W, H);
    if (t.back) { // Rückseite: Farben vom Rand her, gespiegelt, damit das Licht von rechts kommt; am Rand gleich der Vorderseite
      const bare = make((X, Y, u) => t.no(X, Y) || (n === "kopf" ? inE(X, Y, 987, 613, 322, 234, 3) || (Y < 480 && Math.abs(X - 955) < 250) : u < 0.8)), back = new Float32Array(bare.length);
      for (let Y = 0; Y < H; Y++) for (let X = 0; X < W; X++) { const k = Y * W + X, mx = Math.max(0, Math.min(W - 1, Math.round(2 * (cx - x0) - X))), l = Y * W + mx, [u] = rho(x0 + X, y0 + Y), e = n === "rumpf" ? sm(0.84, 0.98, u) : sm(0.6, 0.97, u); for (let j = 0; j < 3; j++) back[k * 3 + j] = (n === "rumpf" ? rueck(x0 + X, y0 + Y)[j] : bare[l * 3 + j]) * (1 - e) + (e > 0 ? (u > 0.9 ? front : bare)[k * 3 + j] : 0) * e; }
      scaled(n + "-rueck", back, W, H, (c) => { c.translate(-x0, -y0); c.lineJoin = c.lineCap = "round"; const rr = (X, Y, w, h, r) => { c.beginPath(); c.roundRect(X, Y, w, h, r); };
        if (n === "kopf") { c.strokeStyle = "rgba(45,130,135,.75)"; c.lineWidth = 15; c.beginPath(); c.moveTo(775, 320); c.quadraticCurveTo(800, 440, 955, 440); c.quadraticCurveTo(1110, 440, 1135, 320); c.stroke();
          c.fillStyle = "rgb(15,33,62)"; for (let i = 0; i < 3; i++) { rr(840 + i * 12, 640 + i * 44, 230 - i * 24, 20, 10); c.fill(); } }
        else { c.fillStyle = "rgba(12,70,72,.45)"; rr(800, 1050, 320, 330, 60); c.fill(); c.strokeStyle = "rgb(15,33,62)"; c.lineWidth = 18; c.stroke(); c.strokeStyle = "rgba(190,240,120,.65)"; c.lineWidth = 9; rr(814, 1064, 292, 302, 48); c.stroke();
          c.fillStyle = "rgb(15,33,62)"; for (let i = 0; i < 3; i++) { rr(870, 1240 + i * 38, 180, 17, 9); c.fill(); }
          c.beginPath(); c.arc(960, 1150, 42, 0, 7); c.fill(); const g = c.createRadialGradient(960, 1150, 4, 960, 1150, 30); g.addColorStop(0, "#c9ffd9"); g.addColorStop(1, "#4fe38a"); c.fillStyle = g; c.beginPath(); c.arc(960, 1150, 28, 0, 7); c.fill(); } }); }
    data[n] = { c: [cx, cy, t.z], H: t.H, R: R.map((v) => Math.round(v * 10) / 10), box: [x0, y0, W, H], back: !!t.back };
  }
  // Münze: Vorderseite als Kreis, verdeckte Stelle hinter dem Daumen gespiegelt, Rand mit Riffeln
  { const im = new ImageData(360, 360); for (let Y = 0; Y < 360; Y++) for (let X = 0; X < 360; X++) { const u = (X - 180) / 180, v = (Y - 180) / 180; let gx = Math.round(1688 + u * 169), gy = Math.round(703 + v * 181); if (inE(gx, gy, 1594, 880, 62, 92) || (gx < 1648 && gy > 800 && Math.hypot(u, v) > 0.7 && gx < 1655)) gx = 2 * 1688 - gx; const i = (gy * N + gx) * 4, k = (Y * 360 + X) * 4; for (let j = 0; j < 3; j++) im.data[k + j] = d[i + j]; im.data[k + 3] = 255; }
    const o = new OffscreenCanvas(360, 360); o.getContext("2d").putImageData(im, 0, 0); tile("muenze", 240, 240, (c) => { c.imageSmoothingQuality = "high"; c.drawImage(o, 0, 0, 240, 240); });
    tile("muenzrand", 256, 16, (c) => { for (let i = 0; i < 32; i++) { c.fillStyle = i % 2 ? "#e88a10" : "#c9650a"; c.fillRect(i * 8, 0, 8, 16); } }); }
  // Atlas packen
  tiles.sort((a, b) => b.c.height - a.c.height); const AW = 1408; let X = 4, Y = 4, h = 0; const pos = {};
  for (const t of tiles) { if (X + t.c.width + 4 > AW) { X = 4; Y += h + 8; h = 0; } pos[t.n] = [X, Y, t.c.width, t.c.height]; X += t.c.width + 8; h = Math.max(h, t.c.height); }
  // Die Gesichter in Gelb und Rot: Stellen und Maße wie Augen und Mund in Grün (`sprites`), eine Zeile unter allem anderen.
  Y += h + 8; X = 4; h = 0; const moods = [];
  for (const [mood, url] of Object.entries(faces)) {
    const i = new Image(); i.src = url; await i.decode();
    const m = new OffscreenCanvas(N, N), mc = m.getContext("2d", { willReadFrequently: true }); mc.imageSmoothingQuality = "high"; mc.drawImage(i, 0, 0, N, N);
    for (const n of ["auge-l", "auge-r", "mund"]) {
      const { c: [ex, ey], s: [bw, bh] } = sprites[n], [, , w, hh] = pos[n], f = lift(mc, [ex, ey, (bw - 4) / 2, (bh - 4) / 2]);
      pos[`${n}-${mood}`] = [X, Y, w, hh]; moods.push([f.layer, X, Y, w, hh]); X += w + 8; h = Math.max(h, hh); } }
  const at = document.createElement("canvas"); at.width = AW; at.height = Y + h + 4; const ac = at.getContext("2d"); for (const t of tiles) { const [px, py] = pos[t.n]; if (!sprites[t.n]) for (const [ox, oy] of [[-2, 0], [2, 0], [0, -2], [0, 2]]) ac.drawImage(t.c, px + ox, py + oy); ac.drawImage(t.c, px, py); }
  ac.imageSmoothingQuality = "high"; for (const m of moods) ac.drawImage(...m);
  return { url: at.toDataURL("image/webp", 0.92), json: { size: [at.width, at.height], pos, parts: data, sprites } };
}, { src, faces });
fs.writeFileSync(`${OUT}/buddy-teile.webp`, Buffer.from(r.url.split(",")[1], "base64")); fs.writeFileSync(`${OUT}/buddy-teile.json`, JSON.stringify(r.json) + "\n");
console.log(r.json.size, fs.statSync(`${OUT}/buddy-teile.webp`).size, JSON.stringify(r.json).length); await b.close();
