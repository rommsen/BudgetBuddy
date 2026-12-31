#!/usr/bin/env node
// Skizze design-system-jynde: die drei Köpfe ohne dunklen Grund für die Leiste am Handy.
//
//   node design/skizzen/design-system-jynde/kopf-frei.mjs
//
// Legt je Status den freigestellten Kopf (kopf-leer.webp) und die Schichten augen-/mund-<status>.webp übereinander und
// schreibt kopf-frei-<status>.webp (128 px). Die Schichten stammen aus design-system-de2yr/gesichter.mjs.
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { chromium } from "playwright";

const HERE = path.dirname(fileURLToPath(import.meta.url));
const uri = (name) => `data:image/webp;base64,${fs.readFileSync(path.join(HERE, `${name}.webp`)).toString("base64")}`;
const browser = await chromium.launch(), page = await browser.newPage();
for (const status of ["gruen", "gelb", "rot"]) {
  const out = await page.evaluate(async (sources) => {
    const canvas = document.createElement("canvas"); canvas.width = canvas.height = 128;
    const context = canvas.getContext("2d"); context.imageSmoothingQuality = "high";
    for (const src of sources) { const image = new Image(); image.src = src; await image.decode(); context.drawImage(image, 0, 0, 128, 128); }
    return canvas.toDataURL("image/webp", 0.95);
  }, [uri("kopf-leer"), uri(`augen-${status}`), uri(`mund-${status}`)]);
  fs.writeFileSync(path.join(HERE, `kopf-frei-${status}.webp`), Buffer.from(out.split(",")[1], "base64"));
}
await browser.close();
