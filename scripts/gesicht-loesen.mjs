// scripts/gesicht-loesen.mjs
//
// Löst Buddys Gesicht vom Visier (design-system-de2yr): eine Rechnung für den Kopf (`brand-icons.mjs`) und für die Figur im
// Flug (`teile.mjs`). Läuft im Browser: `loadLift(page)` stellt sie dort als `lift` bereit.

/// Löst die Ellipse `[Mitte x, Mitte y, Radius x, Radius y]` aus dem Bild `x` (2D-Kontext). Die Fläche dahinter füllt es
/// glatt vom Rand her, der Rest ist das leuchtende Auge oder der Mund. Gibt die freigestellte Schicht mit ihrer Lage zurück.
export function lift(x, [ex, ey, rx, ry]) {
  const bx = ex - rx - 2, by = ey - ry - 2, w = 2 * rx + 4, h = 2 * ry + 4;
  const image = x.getImageData(bx, by, w, h), d = image.data, face = new ImageData(w, h);
  const inside = new Uint8Array(w * h);
  for (let q = 0; q < w * h; q++) inside[q] = ((q % w) - rx - 2) ** 2 / rx ** 2 + (((q / w) | 0) - ry - 2) ** 2 / ry ** 2 < 1;
  const ground = [0, 1, 2].map((j) => {
    const g = new Float32Array(w * h);
    let sum = 0, count = 0;
    for (let q = 0; q < w * h; q++) if (!inside[q]) { g[q] = d[q * 4 + j]; sum += g[q]; count++; }
    for (let q = 0; q < w * h; q++) if (inside[q]) g[q] = sum / count;
    for (let round = 0; round < 600; round++) {
      for (let q = w; q < w * h - w; q++) if (inside[q]) g[q] += 1.8 * ((g[q - 1] + g[q + 1] + g[q - w] + g[q + w]) / 4 - g[q]);
    }
    return g;
  });
  for (let q = 0; q < w * h; q++) {
    if (!inside[q]) continue;
    const seen = [0, 1, 2].map((j) => d[q * 4 + j]), g = ground.map((v) => v[q]);
    let a = Math.max(...seen.map((v, j) => (v - g[j]) / (255 - g[j])));
    a = Math.min(1, Math.max(0, (a - 0.02) / 0.98));
    if (a > 0) seen.forEach((v, j) => (face.data[q * 4 + j] = Math.max(0, Math.min(255, (v - g[j] * (1 - a)) / a))));
    face.data[q * 4 + 3] = a * 255;
    g.forEach((v, j) => (d[q * 4 + j] = v));
  }
  x.putImageData(image, bx, by);
  const layer = document.createElement("canvas");
  layer.width = w;
  layer.height = h;
  layer.getContext("2d").putImageData(face, 0, 0);
  return { layer, x: bx, y: by, width: w, height: h };
}

export const loadLift = (page) => page.addScriptTag({ content: `window.lift = ${lift};` });
