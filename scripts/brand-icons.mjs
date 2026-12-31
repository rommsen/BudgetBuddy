#!/usr/bin/env node
// scripts/brand-icons.mjs
//
// Erzeugt alle Icon-Dateien der Marke aus den Gemini-Mastern unter standards/frontend/brand/master/
// (design-system-x1abn). Das Skript schneidet zu und skaliert, sonst nichts: kein Nachschärfen, kein
// Umfärben, keine Formänderung. Die einzige Änderung an Pixeln betrifft den Grund: Pixel nah an `#08081a`,
// die zusammenhängend mit dem Bildrand liegen, werden genau `#08081a`, damit auf dem Grund der App kein
// Quadrat zu ahnen ist. Die Figur samt Schein der Flamme bleibt, wie sie ist.
//
// Dazu die Schichten für den Wechsel des Gesichts (design-system-de2yr): der Kopf ohne Gesicht, freigestellt, und Augen und
// Mund je Status, vom Visier gelöst (`gesicht-loesen.mjs`). Aus denselben Schichten entstehen die drei freigestellten Köpfe
// für Leiste und Rail (design-system-jynde).
//
// Werkzeug: Playwright-Chromium dekodiert die JPEG-Master (Canvas `getImageData`) und rechnet die Schichten des Wechsels. Zuschnitt, Skalierung
// (Flächenmittel), PNG- und ICO-Kodierung laufen hier in Node ohne weitere Abhängigkeit.
//
//   npm run brand:icons

import { readFile, writeFile, mkdir } from "node:fs/promises";
import path from "node:path";
import zlib from "node:zlib";
import { fileURLToPath } from "node:url";
import { loadLift } from "./gesicht-loesen.mjs";

/// Grund der App (`--bg-app`) und Grund der Master.
export const BACKGROUND = [0x08, 0x08, 0x1a];

/// Kleinste Kantenlänge eines Masters.
export const MIN_MASTER_SIZE = 2048;

/// Kleinste Kantenlänge der Köpfe in Gelb und Rot (Roman, 2026-12-31): sie erscheinen höchstens 120 px groß.
export const MIN_FACE_MASTER_SIZE = 1024;

/// Höchste Abweichung je Farbkanal vom Grund, bis zu der ein randverbundenes Pixel genau Grund wird. Gemessen
/// 2026-12-17: Das Rauschen der Master liegt meist bei höchstens 8, in der unteren rechten Ecke vereinzelt bis 16.
export const BACKGROUND_TOLERANCE = 16;

/// Bis zu dieser Abweichung läuft ein weicher Übergang: ein randverbundenes Pixel zwischen beiden Schwellen rückt
/// anteilig zum Grund, damit der Schein der Flamme ohne sichtbare Kante in den Grund ausläuft. Der dunkle Rand der
/// Figur liegt bei mindestens 31 und hält die Füllung von der Figur fern.
export const FRINGE_TOLERANCE = 24;

// ============================================
// Prüfung der Master
// ============================================

/// Breite und Höhe aus dem Kopf einer JPEG- oder PNG-Datei, ohne das Bild zu dekodieren.
export function readImageSize(buffer) {
  if (buffer.length >= 24 && buffer.readUInt32BE(0) === 0x89504e47) {
    return { width: buffer.readUInt32BE(16), height: buffer.readUInt32BE(20) };
  }
  if (buffer.length >= 4 && buffer[0] === 0xff && buffer[1] === 0xd8) {
    let offset = 2;
    while (offset + 9 < buffer.length) {
      if (buffer[offset] !== 0xff) { offset++; continue; }
      const marker = buffer[offset + 1];
      if (marker === 0xd8 || marker === 0x01 || (marker >= 0xd0 && marker <= 0xd7)) { offset += 2; continue; }
      const length = buffer.readUInt16BE(offset + 2);
      const isFrame = marker >= 0xc0 && marker <= 0xcf && marker !== 0xc4 && marker !== 0xc8 && marker !== 0xcc;
      if (isFrame) return { width: buffer.readUInt16BE(offset + 7), height: buffer.readUInt16BE(offset + 5) };
      offset += 2 + length;
    }
  }
  return null;
}

/// Fehlermeldung für einen Master, der nicht quadratisch ist oder kleiner als `min`, sonst `null`.
export function checkMaster(name, size, min = MIN_MASTER_SIZE) {
  if (!size) return `${name}: kein lesbares JPEG oder PNG.`;
  const { width, height } = size;
  if (width !== height) return `${name}: nicht quadratisch (${width} × ${height} px).`;
  if (width < min) return `${name}: zu klein (${width} × ${height} px, nötig mindestens ${min} px).`;
  return null;
}

// ============================================
// Grund und Zuschnitt
// ============================================

const deviation = (rgba, i) =>
  Math.max(Math.abs(rgba[i] - BACKGROUND[0]), Math.abs(rgba[i + 1] - BACKGROUND[1]), Math.abs(rgba[i + 2] - BACKGROUND[2]));

/// Gleicht den Grund an. Erfasst werden Pixel mit höchstens `fringe` Abweichung je Kanal, die über Nachbarn (vier
/// Richtungen) mit dem Bildrand zusammenhängen. Bis `tolerance` werden sie genau der Grund, darüber rücken sie linear
/// zum Grund (bei `fringe` unverändert). Alle werden deckend. Ändert `rgba` an Ort und Stelle und gibt die Maske der
/// erfassten Pixel zurück (1 = Grund); was nicht erfasst ist, bleibt, wie es ist.
export function flattenBackground(rgba, width, height, tolerance = BACKGROUND_TOLERANCE, fringe = FRINGE_TOLERANCE) {
  const mask = new Uint8Array(width * height);
  const stack = [];
  const visit = (x, y) => {
    const p = y * width + x;
    if (mask[p] || deviation(rgba, p * 4) > fringe) return;
    mask[p] = 1;
    stack.push(p);
  };
  for (let x = 0; x < width; x++) { visit(x, 0); visit(x, height - 1); }
  for (let y = 0; y < height; y++) { visit(0, y); visit(width - 1, y); }
  while (stack.length) {
    const p = stack.pop();
    const x = p % width;
    const y = (p - x) / width;
    if (x > 0) visit(x - 1, y);
    if (x < width - 1) visit(x + 1, y);
    if (y > 0) visit(x, y - 1);
    if (y < height - 1) visit(x, y + 1);
  }
  for (let p = 0; p < mask.length; p++) {
    if (!mask[p]) continue;
    const i = p * 4;
    const dev = deviation(rgba, i);
    const keep = dev <= tolerance ? 0 : (dev - tolerance) / (fringe - tolerance);
    for (let c = 0; c < 3; c++) rgba[i + c] = Math.round(BACKGROUND[c] + (rgba[i + c] - BACKGROUND[c]) * keep);
    rgba[i + 3] = 255;
  }
  return mask;
}

/// Begrenzung des Motivs: Zeilen und Spalten mit mindestens `minCount` Pixeln außerhalb des Grunds (Vorgabe ein
/// halbes Prozent der Breite). Vereinzelte Ausreißer aus dem Rauschen des Grunds fallen so nicht ins Gewicht.
export function contentBox(mask, width, height, minCount = Math.max(3, Math.ceil(width * 0.005))) {
  const rows = new Uint32Array(height);
  const cols = new Uint32Array(width);
  for (let y = 0; y < height; y++) {
    for (let x = 0; x < width; x++) {
      if (!mask[y * width + x]) { rows[y]++; cols[x]++; }
    }
  }
  const first = (counts) => counts.findIndex((c) => c >= minCount);
  const last = (counts) => counts.length - 1 - [...counts].reverse().findIndex((c) => c >= minCount);
  const left = first(cols);
  const top = first(rows);
  if (left < 0 || top < 0) return null;
  return { left, top, right: last(cols) + 1, bottom: last(rows) + 1 };
}

/// Quadrat (in Pixeln des Masters, auch über den Bildrand hinaus), in dem das Motiv mittig steht und mit seiner
/// längeren Seite `fraction` der Kantenlänge einnimmt.
export function squareAround(box, fraction) {
  const w = box.right - box.left;
  const h = box.bottom - box.top;
  const side = Math.max(w, h) / fraction;
  return { x: (box.left + box.right) / 2 - side / 2, y: (box.top + box.bottom) / 2 - side / 2, side };
}

/// Skaliert den Ausschnitt `square` des Bilds auf `size × size` per Flächenmittel (jedes Zielpixel ist der nach
/// Fläche gewichtete Mittelwert der Quellpixel unter ihm). Außerhalb des Bilds gilt der Grund.
export function resample(rgba, width, height, square, size) {
  const out = new Uint8Array(size * size * 4);
  const scale = square.side / size;
  const spans = (start) => {
    const result = [];
    for (let d = 0; d < size; d++) {
      const a = start + d * scale;
      const b = a + scale;
      const parts = [];
      for (let s = Math.floor(a); s < Math.ceil(b); s++) {
        const weight = Math.min(b, s + 1) - Math.max(a, s);
        if (weight > 0) parts.push([s, weight]);
      }
      result.push(parts);
    }
    return result;
  };
  const xs = spans(square.x);
  const ys = spans(square.y);
  for (let dy = 0; dy < size; dy++) {
    for (let dx = 0; dx < size; dx++) {
      let r = 0, g = 0, b = 0, total = 0;
      for (const [sy, wy] of ys[dy]) {
        for (const [sx, wx] of xs[dx]) {
          const weight = wy * wx;
          if (sx >= 0 && sy >= 0 && sx < width && sy < height) {
            const i = (sy * width + sx) * 4;
            r += rgba[i] * weight; g += rgba[i + 1] * weight; b += rgba[i + 2] * weight;
          } else {
            r += BACKGROUND[0] * weight; g += BACKGROUND[1] * weight; b += BACKGROUND[2] * weight;
          }
          total += weight;
        }
      }
      const o = (dy * size + dx) * 4;
      out[o] = Math.round(r / total); out[o + 1] = Math.round(g / total); out[o + 2] = Math.round(b / total); out[o + 3] = 255;
    }
  }
  return out;
}

// ============================================
// PNG und ICO
// ============================================

const CRC_TABLE = (() => {
  const table = new Uint32Array(256);
  for (let n = 0; n < 256; n++) {
    let c = n;
    for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
    table[n] = c >>> 0;
  }
  return table;
})();

const crc32 = (bytes) => {
  let c = 0xffffffff;
  for (const byte of bytes) c = CRC_TABLE[(c ^ byte) & 0xff] ^ (c >>> 8);
  return (c ^ 0xffffffff) >>> 0;
};

const chunk = (type, data) => {
  const length = Buffer.alloc(4);
  length.writeUInt32BE(data.length);
  const body = Buffer.concat([Buffer.from(type, "ascii"), data]);
  const crc = Buffer.alloc(4);
  crc.writeUInt32BE(crc32(body));
  return Buffer.concat([length, body, crc]);
};

/// Kodiert deckende RGBA-Pixel als PNG (RGB, 8 Bit, ohne Filter).
export function encodePng(rgba, width, height) {
  const header = Buffer.alloc(13);
  header.writeUInt32BE(width, 0);
  header.writeUInt32BE(height, 4);
  header[8] = 8; header[9] = 2; header[10] = 0; header[11] = 0; header[12] = 0;
  const raw = Buffer.alloc(height * (width * 3 + 1));
  for (let y = 0; y < height; y++) {
    const row = y * (width * 3 + 1);
    for (let x = 0; x < width; x++) {
      const i = (y * width + x) * 4;
      raw[row + 1 + x * 3] = rgba[i]; raw[row + 2 + x * 3] = rgba[i + 1]; raw[row + 3 + x * 3] = rgba[i + 2];
    }
  }
  return Buffer.concat([
    Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
    chunk("IHDR", header),
    chunk("IDAT", zlib.deflateSync(raw, { level: 9 })),
    chunk("IEND", Buffer.alloc(0)),
  ]);
}

/// ICO mit eingebetteten PNGs (`[{ size, png }]`), wie es Browser seit Jahren lesen.
export function buildIco(images) {
  const header = Buffer.alloc(6);
  header.writeUInt16LE(0, 0);
  header.writeUInt16LE(1, 2);
  header.writeUInt16LE(images.length, 4);
  let offset = 6 + 16 * images.length;
  const entries = images.map(({ size, png }) => {
    const entry = Buffer.alloc(16);
    entry[0] = size >= 256 ? 0 : size;
    entry[1] = size >= 256 ? 0 : size;
    entry.writeUInt16LE(1, 4);
    entry.writeUInt16LE(32, 6);
    entry.writeUInt32LE(png.length, 8);
    entry.writeUInt32LE(offset, 12);
    offset += png.length;
    return entry;
  });
  return Buffer.concat([header, ...entries, ...images.map((i) => i.png)]);
}

/// `favicon.svg`: der Kopf als eingebettetes PNG, kein nachgezeichneter Vektor.
export function embeddedPngSvg(png, size) {
  const data = png.toString("base64");
  return `<svg xmlns="http://www.w3.org/2000/svg" width="${size}" height="${size}" viewBox="0 0 ${size} ${size}">`
    + `<image width="${size}" height="${size}" href="data:image/png;base64,${data}"/></svg>\n`;
}

// ============================================
// Ablauf
// ============================================

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const MASTER_DIR = path.join(ROOT, "standards/frontend/brand/master");
const PUBLIC_DIR = path.join(ROOT, "src/Client/public");

const LAYER_DIR = path.join(ROOT, "src/Client/DesignSystem/buddy");

/// Die Master. `cropLike` nimmt den Zuschnitt eines anderen, deckungsgleichen Masters, damit der Kopf beim Wechsel nicht
/// springt.
export const MASTERS = {
  figur: { file: "buddy-figur-2048.jpeg", min: MIN_MASTER_SIZE },
  kopf: { file: "buddy-kopf-2048.jpeg", min: MIN_MASTER_SIZE },
  micro: { file: "buddy-kopf-micro-2048.jpeg", min: MIN_MASTER_SIZE },
  "kopf-gelb": { file: "buddy-kopf-gelb-1024.jpeg", min: MIN_FACE_MASTER_SIZE, cropLike: "kopf" },
  "kopf-rot": { file: "buddy-kopf-rot-1024.jpeg", min: MIN_FACE_MASTER_SIZE, cropLike: "kopf" },
};

/// Anteil des Motivs an der Kantenlänge: Figur im App-Symbol, Figur in der sicheren Zone, Kopf eng.
const FIGURE_FRACTION = 0.84;
const MASKABLE_FRACTION = 0.76;
const HEAD_FRACTION = 0.94;

/// Jede Ausgabedatei: Master, Anteil, Kantenlänge, Ziel relativ zu `src/Client/public/`.
const OUTPUTS = [
  { master: "figur", fraction: FIGURE_FRACTION, size: 192, file: "icons/icon-192.png" },
  { master: "figur", fraction: FIGURE_FRACTION, size: 512, file: "icons/icon-512.png" },
  { master: "figur", fraction: FIGURE_FRACTION, size: 180, file: "icons/apple-touch-icon.png" },
  { master: "figur", fraction: MASKABLE_FRACTION, size: 512, file: "icons/maskable-512.png" },
  { master: "kopf", fraction: HEAD_FRACTION, size: 32, file: "icons/favicon-32.png" },
  { master: "micro", fraction: HEAD_FRACTION, size: 16, file: "icons/favicon-16.png" },
  { master: "kopf", fraction: HEAD_FRACTION, size: 64, file: "brand/buddy-kopf-64.png" },
  { master: "kopf", fraction: HEAD_FRACTION, size: 128, file: "brand/buddy-kopf-128.png" },
  { master: "kopf-gelb", fraction: HEAD_FRACTION, size: 64, file: "brand/buddy-kopf-gelb-64.png" },
  { master: "kopf-gelb", fraction: HEAD_FRACTION, size: 128, file: "brand/buddy-kopf-gelb-128.png" },
  { master: "kopf-rot", fraction: HEAD_FRACTION, size: 64, file: "brand/buddy-kopf-rot-64.png" },
  { master: "kopf-rot", fraction: HEAD_FRACTION, size: 128, file: "brand/buddy-kopf-rot-128.png" },
];

/// Die Schichten des Wechsels aus den drei Köpfen, 256 px und deckungsgleich, mit dem Zuschnitt `square` (in Pixeln des
/// Kopfs in Grün mit `width`) wie die Kachel. Gibt Dateiname und WebP-Bytes zurück.
async function faceLayers(page, heads, square, width) {
  await loadLift(page);
  const files = await page.evaluate(async ({ heads, square }) => {
    const N = 1024; // Stellen von Augen und Mund gelten in diesem Maß
    const PARTS = { augen: [[397, 525, 66, 82], [667, 525, 66, 82]], mund: [[532, 621, 96, 48]] };
    const canvas = (size) => {
      const c = document.createElement("canvas");
      c.width = c.height = size;
      const x = c.getContext("2d", { willReadFrequently: true });
      x.imageSmoothingQuality = "high";
      return [c, x];
    };
    const files = {};
    const save = (name, from) => {
      const [c, x] = canvas(256);
      x.drawImage(from, square.x, square.y, square.side, square.side, 0, 0, 256, 256);
      files[name] = c.toDataURL("image/webp", 0.95).split(",")[1];
    };
    for (const [mood, src] of Object.entries(heads)) {
      const image = new Image();
      image.src = src;
      await image.decode();
      const [c, x] = canvas(N);
      x.drawImage(image, 0, 0, N, N);
      for (const [part, places] of Object.entries(PARTS)) {
        const [layer, lx] = canvas(N);
        for (const place of places) {
          const face = lift(x, place);
          lx.drawImage(face.layer, face.x, face.y);
        }
        save(`wechsel-${part}-${mood}.webp`, layer);
      }
      if (mood !== "gruen") continue;
      // Der Kopf ohne Gesicht, der Grund vom Rand her durchsichtig.
      const im = x.getImageData(0, 0, N, N), d = im.data, seen = new Uint8Array(N * N), todo = [0, N - 1, N * N - N, N * N - 1];
      while (todo.length) {
        const q = todo.pop();
        if (seen[q]) continue;
        seen[q] = 1;
        const off = Math.max(Math.abs(d[q * 4] - 8), Math.abs(d[q * 4 + 1] - 8), Math.abs(d[q * 4 + 2] - 26));
        if (off > 28) continue;
        d[q * 4 + 3] = 255 * Math.min(1, Math.max(0, (off - 14) / 14));
        const X = q % N;
        if (X) todo.push(q - 1);
        if (X < N - 1) todo.push(q + 1);
        if (q >= N) todo.push(q - N);
        if (q < N * N - N) todo.push(q + N);
      }
      x.putImageData(im, 0, 0);
      save("wechsel-kopf.webp", c);
    }
    return files;
  }, { heads, square: { x: (square.x * 1024) / width, y: (square.y * 1024) / width, side: (square.side * 1024) / width } });
  return Object.entries(files).map(([name, base64]) => [name, Buffer.from(base64, "base64")]);
}

/// Der freigestellte Kopf je Status für Leiste und Rail, 128 px: die fertigen Schichten aus `faceLayers` übereinander. Vorlage:
/// design/skizzen/design-system-jynde/kopf-frei.mjs. Gibt Dateiname und WebP-Bytes zurück.
async function freeHeads(page, layers) {
  const uri = (name) => `data:image/webp;base64,${layers.find(([file]) => file === `wechsel-${name}.webp`)[1].toString("base64")}`;
  const heads = [];
  for (const mood of ["gruen", "gelb", "rot"]) {
    const base64 = await page.evaluate(async (sources) => {
      const canvas = document.createElement("canvas");
      canvas.width = canvas.height = 128;
      const context = canvas.getContext("2d");
      context.imageSmoothingQuality = "high";
      for (const src of sources) {
        const image = new Image();
        image.src = src;
        await image.decode();
        context.drawImage(image, 0, 0, 128, 128);
      }
      return canvas.toDataURL("image/webp", 0.95).split(",")[1];
    }, [uri("kopf"), uri(`augen-${mood}`), uri(`mund-${mood}`)]);
    heads.push([`buddy-kopf-frei-${mood}.webp`, Buffer.from(base64, "base64")]);
  }
  return heads;
}

const dataUri = (buffer) => `data:image/jpeg;base64,${buffer.toString("base64")}`;

async function withPage(work) {
  const { chromium } = await import("playwright");
  const browser = await chromium.launch();
  try {
    return await work(await browser.newPage());
  } finally {
    await browser.close();
  }
}

async function decodeMasters(page, buffers) {
  const decoded = {};
  for (const [key, buffer] of Object.entries(buffers)) {
    const base64 = await page.evaluate(async (src) => {
      const image = new Image();
      image.src = src;
      await image.decode();
      const canvas = document.createElement("canvas");
      canvas.width = image.naturalWidth;
      canvas.height = image.naturalHeight;
      const context = canvas.getContext("2d", { colorSpace: "srgb" });
      context.drawImage(image, 0, 0);
      const bytes = context.getImageData(0, 0, canvas.width, canvas.height).data;
      let binary = "";
      for (let i = 0; i < bytes.length; i += 0x8000) binary += String.fromCharCode(...bytes.subarray(i, i + 0x8000));
      return btoa(binary);
    }, dataUri(buffer));
    decoded[key] = new Uint8Array(Buffer.from(base64, "base64"));
  }
  return decoded;
}

async function main() {
  const buffers = {};
  const sizes = {};
  const errors = [];
  for (const [key, { file, min }] of Object.entries(MASTERS)) {
    const buffer = await readFile(path.join(MASTER_DIR, file));
    const size = readImageSize(buffer);
    const error = checkMaster(file, size, min);
    if (error) errors.push(error);
    buffers[key] = buffer;
    sizes[key] = size;
  }
  if (errors.length) {
    console.error(`brand:icons abgebrochen, Master in ${path.relative(ROOT, MASTER_DIR)} ungeeignet:\n  ${errors.join("\n  ")}`);
    process.exit(1);
  }

  const pixels = await withPage((page) => decodeMasters(page, buffers));
  const boxes = {};
  for (const key of Object.keys(MASTERS)) {
    const { width, height } = sizes[key];
    const mask = flattenBackground(pixels[key], width, height);
    boxes[key] = contentBox(mask, width, height);
    if (!boxes[key]) {
      console.error(`brand:icons abgebrochen: ${MASTERS[key].file} zeigt kein Motiv auf dem Grund.`);
      process.exit(1);
    }
    const b = boxes[key];
    console.log(`${MASTERS[key].file}: Motiv ${b.right - b.left} × ${b.bottom - b.top} px ab (${b.left}, ${b.top})`);
  }

  /// Der Zuschnitt eines Masters in seinen Pixeln.
  const squareOf = (key, fraction) => {
    const { cropLike } = MASTERS[key];
    if (!cropLike) return squareAround(boxes[key], fraction);
    const scale = sizes[key].width / sizes[cropLike].width;
    const { x, y, side } = squareAround(boxes[cropLike], fraction);
    return { x: x * scale, y: y * scale, side: side * scale };
  };

  const written = {};
  for (const output of OUTPUTS) {
    const { width, height } = sizes[output.master];
    const square = squareOf(output.master, output.fraction);
    const png = encodePng(resample(pixels[output.master], width, height, square, output.size), output.size, output.size);
    const target = path.join(PUBLIC_DIR, output.file);
    await mkdir(path.dirname(target), { recursive: true });
    await writeFile(target, png);
    written[output.file] = png;
    console.log(`  ${output.file} (${output.size} px)`);
  }

  await writeFile(
    path.join(PUBLIC_DIR, "icons/favicon.ico"),
    buildIco([
      { size: 16, png: written["icons/favicon-16.png"] },
      { size: 32, png: written["icons/favicon-32.png"] },
    ])
  );
  console.log("  icons/favicon.ico (16 und 32 px)");
  await writeFile(path.join(PUBLIC_DIR, "favicon.svg"), embeddedPngSvg(written["brand/buddy-kopf-64.png"], 64));
  console.log("  favicon.svg (Kopf 64 px als eingebettetes PNG)");

  const heads = { gruen: dataUri(buffers.kopf), gelb: dataUri(buffers["kopf-gelb"]), rot: dataUri(buffers["kopf-rot"]) };
  const { layers, free } = await withPage(async (page) => {
    const layers = await faceLayers(page, heads, squareOf("kopf", HEAD_FRACTION), sizes.kopf.width);
    return { layers, free: await freeHeads(page, layers) };
  });
  for (const [name, bytes] of layers) {
    await writeFile(path.join(LAYER_DIR, name), bytes);
    console.log(`  ${path.relative(ROOT, path.join(LAYER_DIR, name))} (256 px)`);
  }
  for (const [name, bytes] of free) {
    await writeFile(path.join(PUBLIC_DIR, "brand", name), bytes);
    console.log(`  brand/${name} (128 px, freigestellt)`);
  }
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  await main();
}
