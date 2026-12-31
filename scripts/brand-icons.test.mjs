// scripts/brand-icons.test.mjs
//
// Die Logik von `npm run brand:icons` (design-system-x1abn): Prüfung der Master, Angleichen des Grunds,
// Zuschnitt auf das Motiv und das ICO-Gerüst. Die erzeugten Bilddateien selbst prüft kein Test (Test-Doktrin
// Punkt 6), sie gleicht der Worker im Outcome neben den Mastern ab.
//
//   node --test scripts/brand-icons.test.mjs

import { test } from "node:test";
import assert from "node:assert/strict";
import zlib from "node:zlib";
import {
  BACKGROUND,
  MASTERS,
  MIN_FACE_MASTER_SIZE,
  buildIco,
  checkMaster,
  contentBox,
  embeddedPngSvg,
  encodePng,
  flattenBackground,
  readImageSize,
  resample,
  squareAround,
} from "./brand-icons.mjs";

/// Bild `width × height` im Grund, `paint(x, y)` liefert für einzelne Pixel eine andere Farbe.
function image(width, height, paint = () => null) {
  const rgba = new Uint8Array(width * height * 4);
  for (let y = 0; y < height; y++) {
    for (let x = 0; x < width; x++) {
      const [r, g, b] = paint(x, y) ?? BACKGROUND;
      rgba.set([r, g, b, 255], (y * width + x) * 4);
    }
  }
  return rgba;
}

const pixel = (rgba, width, x, y) => [...rgba.subarray((y * width + x) * 4, (y * width + x) * 4 + 3)];

test("ein Master unter 2048 px oder nicht quadratisch wird mit Name und Maßen abgelehnt", () => {
  assert.equal(checkMaster("kopf.jpeg", { width: 2048, height: 2048 }), null);
  assert.equal(checkMaster("gross.jpeg", { width: 4096, height: 4096 }), null);
  assert.equal(checkMaster("kopf.jpeg", { width: 2048, height: 2047 }), "kopf.jpeg: nicht quadratisch (2048 × 2047 px).");
  assert.equal(
    checkMaster("kopf.jpeg", { width: 2047, height: 2047 }),
    "kopf.jpeg: zu klein (2047 × 2047 px, nötig mindestens 2048 px)."
  );
  assert.equal(checkMaster("kaputt.jpeg", null), "kaputt.jpeg: kein lesbares JPEG oder PNG.");
});

// design-system-de2yr: Romans Bilder in Gelb und Rot haben 1024 px, die Master in Grün behalten ihre Grenze.
test("für die Gesichter in Gelb und Rot reichen 1024 px, die Master in Grün brauchen weiter 2048 px", () => {
  const small = { width: 1024, height: 1024 };
  assert.equal(checkMaster("kopf-gelb.jpeg", small, MIN_FACE_MASTER_SIZE), null);
  assert.equal(
    checkMaster("kopf-rot.jpeg", { width: 1023, height: 1023 }, MIN_FACE_MASTER_SIZE),
    "kopf-rot.jpeg: zu klein (1023 × 1023 px, nötig mindestens 1024 px)."
  );
  assert.equal(checkMaster("kopf.jpeg", small), "kopf.jpeg: zu klein (1024 × 1024 px, nötig mindestens 2048 px).");
  assert.deepEqual(Object.fromEntries(Object.entries(MASTERS).map(([key, m]) => [key, m.min])), {
    figur: 2048, kopf: 2048, micro: 2048, "kopf-gelb": 1024, "kopf-rot": 1024,
  });
});

test("die Maße kommen aus dem Kopf von JPEG und PNG", () => {
  // JPEG: SOI, ein APP0- und ein DHT-Segment (DHT liegt im Bereich der Frame-Marker, ist aber keiner), dann SOF0
  // mit Höhe 300 und Breite 200.
  const jpeg = Buffer.from([
    0xff, 0xd8,
    0xff, 0xe0, 0x00, 0x04, 0x00, 0x00,
    0xff, 0xc4, 0x00, 0x06, 0x00, 0x09, 0x00, 0x07,
    0xff, 0xc0, 0x00, 0x0b, 0x08, 0x01, 0x2c, 0x00, 0xc8, 0x03, 0x00, 0x00, 0x00,
  ]);
  assert.deepEqual(readImageSize(jpeg), { width: 200, height: 300 });
  const png = Buffer.alloc(24);
  png.writeUInt32BE(0x89504e47, 0);
  png.writeUInt32BE(640, 16);
  png.writeUInt32BE(480, 20);
  assert.deepEqual(readImageSize(png), { width: 640, height: 480 });
  assert.equal(readImageSize(Buffer.from("kein Bild")), null);
});

test("Grund am Rand wird genau #08081a, der Saum läuft weich aus, eingeschlossene Pixel und die Figur bleiben", () => {
  // 7 × 7: Rauschen und Saum am Rand, ein Ring aus Figurfarbe um ein grundnahes Pixel in der Mitte.
  const ring = (x, y) => x >= 2 && x <= 4 && y >= 2 && y <= 4;
  const rgba = image(7, 7, (x, y) => {
    if (x === 3 && y === 3) return [10, 11, 29];
    if (ring(x, y)) return [40, 200, 90];
    if (x === 0 && y === 0) return [10, 11, 29];
    if (x === 6 && y === 1) return [8 + 16, 8, 26];
    if (x === 1 && y === 6) return [8 + 20, 8 + 10, 26];
    if (x === 5 && y === 6) return [8 + 24, 8, 26];
    if (x === 6 && y === 6) return [8 + 25, 8, 26];
    return null;
  });
  const mask = flattenBackground(rgba, 7, 7);
  assert.deepEqual(pixel(rgba, 7, 0, 0), BACKGROUND, "Rauschen am Rand wird Grund");
  assert.deepEqual(pixel(rgba, 7, 6, 1), BACKGROUND, "Abweichung 16 wird noch genau Grund");
  assert.deepEqual(pixel(rgba, 7, 1, 6), [18, 13, 26], "Abweichung 20 rückt zur Hälfte zum Grund");
  assert.deepEqual(pixel(rgba, 7, 5, 6), [32, 8, 26], "Abweichung 24 bleibt");
  assert.deepEqual(pixel(rgba, 7, 6, 6), [33, 8, 26], "Abweichung 25 wird nicht erfasst");
  assert.deepEqual(pixel(rgba, 7, 3, 3), [10, 11, 29], "grundnah, aber eingeschlossen: bleibt");
  assert.deepEqual(pixel(rgba, 7, 2, 2), [40, 200, 90], "Figur bleibt");
  assert.deepEqual([mask[3 * 7 + 3], mask[6 * 7 + 6], mask[0], mask[6 * 7 + 1]], [0, 0, 1, 1]);
});

test("die Begrenzung des Motivs übergeht vereinzelte Ausreißer", () => {
  // Motiv x 4..9, y 2..5 (je Zeile und Spalte mindestens 3 Pixel), dazu ein Ausreißer bei (0, 9).
  const mask = new Uint8Array(12 * 12).fill(1);
  for (let y = 2; y <= 5; y++) for (let x = 4; x <= 9; x++) mask[y * 12 + x] = 0;
  mask[9 * 12 + 0] = 0;
  assert.deepEqual(contentBox(mask, 12, 12), { left: 4, top: 2, right: 10, bottom: 6 });
  assert.equal(contentBox(new Uint8Array(16).fill(1), 4, 4), null);
});

test("das Quadrat legt das Motiv mittig mit seiner längeren Seite auf den Anteil", () => {
  const square = squareAround({ left: 100, top: 300, right: 940, bottom: 720 }, 0.84);
  assert.equal(square.side, 1000);
  assert.equal(square.x, 20);
  assert.equal(square.y, 10);
});

test("Skalieren mittelt nach Fläche und füllt außerhalb des Bilds mit dem Grund", () => {
  // 4 × 4, linke Hälfte weiß: auf 2 × 2 links weiß, rechts Grund.
  const rgba = image(4, 4, (x) => (x < 2 ? [255, 255, 255] : null));
  const half = resample(rgba, 4, 4, { x: 0, y: 0, side: 4 }, 2);
  assert.deepEqual([...half.subarray(0, 8)], [255, 255, 255, 255, 8, 8, 26, 255]);
  // Ausschnitt halb über den linken Rand: das linke Zielpixel liegt ganz außerhalb, ist also Grund.
  const shifted = resample(rgba, 4, 4, { x: -2, y: 0, side: 4 }, 2);
  assert.deepEqual([...shifted.subarray(0, 8)], [8, 8, 26, 255, 255, 255, 255, 255]);
  // Ein Zielpixel über weiß und Grund zu gleichen Teilen bekommt den Mittelwert.
  const mixed = resample(rgba, 4, 4, { x: 0, y: 0, side: 4 }, 1);
  assert.deepEqual([...mixed], [132, 132, 141, 255]);
});

test("das ICO verweist auf jedes eingebettete PNG mit Größe, Länge und Versatz", () => {
  const a = Buffer.from([1, 2, 3]);
  const b = Buffer.from([4, 5, 6, 7, 8]);
  const ico = buildIco([{ size: 16, png: a }, { size: 32, png: b }]);
  assert.equal(ico.readUInt16LE(2), 1);
  assert.equal(ico.readUInt16LE(4), 2);
  assert.deepEqual([ico[6], ico[7], ico.readUInt32LE(6 + 8), ico.readUInt32LE(6 + 12)], [16, 16, 3, 38]);
  assert.deepEqual([ico[22], ico[23], ico.readUInt32LE(22 + 8), ico.readUInt32LE(22 + 12)], [32, 32, 5, 41]);
  assert.deepEqual([...ico.subarray(38)], [1, 2, 3, 4, 5, 6, 7, 8]);
});

test("das PNG trägt Maße und Pixel unverändert, jeder Chunk hat seine CRC", () => {
  const rgba = image(3, 2, (x, y) => [x * 40, y * 90, 200 + x]);
  const png = encodePng(rgba, 3, 2);
  assert.deepEqual(readImageSize(png), { width: 3, height: 2 });
  // IHDR: 8 Bit, Farbtyp 2 (RGB), passend zum Rohstrom mit drei Bytes je Pixel.
  assert.deepEqual([...png.subarray(24, 26)], [8, 2]);
  const idatLength = png.readUInt32BE(33);
  assert.equal(png.toString("ascii", 37, 41), "IDAT");
  const raw = zlib.inflateSync(png.subarray(41, 41 + idatLength));
  // Je Zeile ein Filterbyte 0, dann RGB.
  assert.deepEqual([...raw], [0, 0, 0, 200, 40, 0, 201, 80, 0, 202, 0, 0, 90, 200, 40, 90, 201, 80, 90, 202]);
  // IEND hat die bekannte CRC 0xAE426082.
  assert.equal(png.readUInt32BE(png.length - 4), 0xae426082);
});

test("favicon.svg enthält das PNG als einziges eingebettetes Bild, ohne Vektorpfad", () => {
  const png = Buffer.from([0x89, 0x50, 0x4e, 0x47, 1, 2, 3]);
  const svg = embeddedPngSvg(png, 64);
  assert.equal(svg.match(/<image /g)?.length, 1);
  assert.doesNotMatch(svg, /<path|<circle|<rect|<polygon/);
  const href = svg.match(/href="data:image\/png;base64,([^"]+)"/);
  assert.ok(href, "href mit PNG-Data-URI fehlt");
  assert.deepEqual(Buffer.from(href[1], "base64"), png);
  assert.match(svg, /viewBox="0 0 64 64"/);
});
