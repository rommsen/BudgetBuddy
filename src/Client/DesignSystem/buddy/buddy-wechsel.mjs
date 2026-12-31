// Der Wechsel von Buddys Gesicht in der Kachel (design-system-de2yr), aus der freigegebenen Skizze
// design/skizzen/design-system-de2yr/gesichter.html, aus der Leiste am Handy nach design/skizzen/design-system-jynde/handy.html:
// Der Kopf wächst aus der Kachel, blinzelt, tauscht das Gesicht, reagiert kurz und schrumpft zurück. Der Client lädt dieses Modul und seine Bilder erst vor dem ersten Wechsel, es steht nicht im
// Precache (vite.config.js). Die Bilder schreibt scripts/brand-icons.mjs. Wann gewechselt wird, entscheidet F#
// (BuddyFace.fs, BuddyFlight.fs).

import headUrl from "./wechsel-kopf.webp";
import eyesGreen from "./wechsel-augen-gruen.webp";
import mouthGreen from "./wechsel-mund-gruen.webp";
import eyesYellow from "./wechsel-augen-gelb.webp";
import mouthYellow from "./wechsel-mund-gelb.webp";
import eyesRed from "./wechsel-augen-rot.webp";
import mouthRed from "./wechsel-mund-rot.webp";

const IMAGES = {
  kopf: headUrl,
  "augen-gruen": eyesGreen, "mund-gruen": mouthGreen,
  "augen-gelb": eyesYellow, "mund-gelb": mouthYellow,
  "augen-rot": eyesRed, "mund-rot": mouthRed,
};
const TURN_MS = 1500, BIG = 120; // Dauer und Größe des Kopfs in px
const REACT = { // Haltung nach dem Tausch: Zeitpunkt (Anteil), Versatz nach unten (px), Drehung (Grad)
  gruen: [[0.5, -9, 0], [0.57, 0, 0], [0.64, -6, 0], [0.7, 0, 0]],
  gelb: [[0.52, 0, -8], [0.68, 0, -8], [0.76, 0, 0]],
  rot: [[0.5, 5, -4], [0.56, 6, 4], [0.62, 7, -3], [0.68, 7, 2], [0.76, 5, 0]],
};

const big = (stage) => stage.querySelector('[data-testid="buddy-wechsel"]');
const layer = (stage, name) => big(stage).querySelector(`[data-schicht="${name}"]`);

// Wechselt von `from` nach `to` ("gruen", "gelb", "rot") und erfüllt sich, wenn der Kopf wieder in der Kachel steht. `paint`
// setzt das neue Bild in die Kachel, solange der Kopf unterwegs ist. Auch nach einem Fehler steht der Kopf in der Kachel und
// die Schicht ist unsichtbar.
export const turn = async (stage, tile, from, to, paint) => {
  await Promise.all(Object.entries(IMAGES).map(([name, url]) => {
    const image = layer(stage, name);
    if (!image.naturalWidth) image.src = url; // auch ein gescheitertes Bild lädt beim nächsten Wechsel neu
    return image.decode();
  }));
  if (!tile.getClientRects().length) return; // beim Laden verschwunden, das neue Bild setzt BuddyFlight.fs
  const head = tile.querySelector("img"), figure = big(stage), runs = [];
  const r = tile.getBoundingClientRect(), x0 = r.left + r.width / 2, y0 = r.top + r.height / 2;
  const x1 = Math.max(x0, BIG / 2 + 10), y1 = y0 > innerHeight / 2 ? y0 - 64 : y0 + 44, small = r.width / BIG;
  // Aus der Leiste unten wächst er nach oben, sonst ragte er aus dem Bild.
  const pose = (x, y, s, a = 0) => `translate(${x - BIG / 2}px,${y - BIG / 2}px) rotate(${a}deg) scale(${s})`;
  const options = { duration: TURN_MS, fill: "both" };
  // Verschwindet die Kachel unterwegs (Leiste am Handy ausgeblendet, Breite gewechselt), ist der Wechsel sofort zu Ende.
  const watch = setInterval(() => { if (!tile.getClientRects().length) runs[0]?.finish(); }, 50);
  try {
    head.style.opacity = "0"; figure.style.visibility = "visible";
    runs.push(figure.animate([
      { transform: pose(x0, y0, small), easing: "cubic-bezier(.2,.9,.3,1)" },
      { transform: pose(x1, y1, 1.08), offset: 0.17, easing: "ease-in-out" },
      { transform: pose(x1, y1, 1), offset: 0.24 },
      { transform: pose(x1, y1, 1), offset: 0.42, easing: "ease-in-out" },
      ...REACT[to].map(([offset, dy, a]) => ({ transform: pose(x1, y1 + dy, 1, a), offset, easing: "ease-in-out" })),
      { transform: pose(x1, y1, 1), offset: 0.82, easing: "cubic-bezier(.6,0,.8,.4)" },
      { transform: pose(x0, y0, small) },
    ], options));
    for (const [kind, origin, shut] of [["augen", "50% 52%", "scaleY(.06)"], ["mund", "52.3% 63%", "scale(.3,.5)"]]) {
      const old = layer(stage, `${kind}-${from}`), fresh = layer(stage, `${kind}-${to}`);
      old.style.transformOrigin = fresh.style.transformOrigin = origin;
      runs.push(old.animate([
        { opacity: 1, transform: "none" }, { opacity: 1, transform: "none", offset: 0.27, easing: "ease-in" },
        { opacity: 1, transform: shut, offset: 0.34 }, { opacity: 0, transform: shut, offset: 0.341 }, { opacity: 0, transform: shut },
      ], options));
      runs.push(fresh.animate([
        { opacity: 0, transform: shut }, { opacity: 0, transform: shut, offset: 0.34 },
        { opacity: 1, transform: shut, offset: 0.341, easing: "ease-out" }, { opacity: 1, transform: "none", offset: 0.42 }, { opacity: 1, transform: "none" },
      ], options));
    }
    paint();
    await runs[0].finished;
  } finally {
    clearInterval(watch);
    head.style.opacity = ""; figure.style.visibility = "";
    runs.forEach((run) => run.cancel());
  }
};
