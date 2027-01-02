// scripts/layout-invariants.mjs
//
// Layout-Invarianten als ein Sweep (infrastructure-nx14s). Geprüft wird, was für jedes Design gelten muss,
// nicht wie etwas aussieht. Die Zustände stehen in `layout-states.mjs`, der Test in
// `layout-invariants.test.mjs`. Feste Werte sind nur die Schwellen aus dem Styleguide
// (`standards/frontend/styleguide.md`): 48 px Trefferfläche am Handy (`TouchTargets.minSize`), 16 px Schrift
// in Eingabefeldern unterhalb `md` (iOS zoomt sonst beim Fokus, design-system-btwhg), `md` ab 768 px
// (`Breakpoints` in `src/Client/DesignSystem/Tokens.fs`).
//
// Die Invarianten (Nummern wie in der Task):
//   1 kein seitliches Scrollen von Seite und Sheet
//   2 Trefferflächen am Handy mindestens 48 × 48 px (Knöpfe, Links, Tabs, Optionen, Schieberegler)
//   3 Eingabefelder am Handy mindestens 16 px Schrift
//   4 kein sichtbarer Text abgeschnitten (Ellipse mit `title` ist erlaubt)
//   5 nichts verdeckt: ein offenes Sheet, Popover oder Dialog liegt ganz im Bild und in jedem Behälter, der
//     abschneidet; sein Primärknopf und (ab 1024 px) die Knöpfe des Toasts sind das oberste Element; Texte nebeneinander in
//     einer Zeile überdecken sich nicht; am Ende gescrollt verdeckt keine feste Leiste unten und kein
//     schwebender Knopf in der unteren Hälfte ein Bedienelement
//   6 Sticky-Köpfe überlappen sich nach dem Scrollen nicht; in einer offenen Ebene bleiben Kopf, Tabs und
//     angeheftete Zeilen stehen, wenn ihr Körper scrollt
//   7 der Primärknopf eines Sheets ist ohne Scrollen erreichbar, auch bei offener Tastatur (kleinerer Viewport)
//   8 Spaltenköpfe einer Tabelle überlappen nicht und tragen ihren Text ganz
//   9 kein Layout-Sprung beim Nachladen: Bedienelemente und Überschriften, dazu die Behälter aus `deferred.holds`
//     (budgeting-wnkgj), wenn eine Liste ihren Platzhalter ersetzt
//  10 sichtbarer Text hat mindestens 4,5:1 gegen seinen tatsächlichen Hintergrund (ledger-dn4vy)
//  11 höchstens eine Ebene: sichtbar ist höchstens ein offenes Sheet oder ein Dialog, kein zweites darüber
//     (ledger-hme9k); ein Popover in einer Ebene und (ab 1024 px) der Toast zählen nicht
//  12 Rückmeldung (Regel R3, ADR 0098, design-system-gkded): unter 1024 px steht kein sichtbares Element in
//     `.toast-layer` (kein Toast am Handy) und höchstens eine feste Meldungsleiste `[data-testid="feedback-bar"]`; die
//     Leiste überdeckt kein sichtbares Bedienelement und keinen Text außerhalb ihrer selbst (außer in einer offenen
//     Ebene darüber), oben und am Ende gescrollt (was sein Scrollbereich noch unter der Leiste hervorholen kann,
//     zählt nicht); ihre Knöpfe (`[data-feedback-action]`, „+ Buchung“) sind das oberste Element, solange keine
//     Ebene offen ist; ihre Unterkante liegt auf der Oberkante der Navigation unten bzw. der Auswahl-Leiste oder
//     einer anderen festen Leiste am Rand, ohne sie am unteren Rand (ein Pixel Toleranz). Ab 1024 px steht
//     höchstens ein Toast.
//  13 eine Zeile bricht nicht um (budgeting-q8m4z): was ein Zustand über `oneRow` als eine Zeile nennt (etwa der
//     Kopf der Budget-Seite), steht in einer Zeile und ragt nicht aus seinem Elternelement. In einer Zeile heißt: die
//     senkrechten Bereiche aller sichtbaren Elemente überschneiden sich (die tiefste Oberkante liegt über der höchsten
//     Unterkante). Bricht ein Element um, beginnt es erst unter der Unterkante der Zeile davor. Eine feste Pixelzahl
//     braucht es dafür nicht, nur die übliche Toleranz von einem Pixel. Die Invariante greift nur in Zuständen mit
//     `oneRow`.
//  14 ein ungültiges Feld trägt den roten Rand (design-system-r7kfe, Styleguide §2 und §5): jedes sichtbare Element mit
//     `aria-invalid="true"` hat an allen vier Seiten einen Rand in der Fehlerfarbe (`--color-error`), mit und ohne
//     Fokus. Gemessen wird erst im jetzigen Fokus, dann im anderen (Fokus setzen oder nehmen), jeweils nach dem Ende
//     des Übergangs der Randfarbe; danach steht der Fokus wieder wie vorher. Anlass: ein leerer Betrag in „Neue
//     Buchung“ hatte nur rote Ziffern, `.input-field` ohne Layer schlug die Fehlerfarbe (Prüfliste f30-input-error).
//     Gegenrichtung: jedes sichtbare Element mit einer Fehlerklasse (`input-invalid`, `input-invalid-edge`,
//     `select-invalid`) trägt `aria-invalid="true"`. Sonst fände die Invariante ein Feld, dessen Aufrufer `AriaInvalid`
//     verliert, nicht mehr und bliebe still grün. Beides gilt nur für Felder, die ein Zustand des Sweeps sichtbar zeigt.
//     Die Invariante läuft als letzte Messung eines Zustands, weil sie den Fokus setzt und nimmt (ein `OnBlur` könnte
//     etwas auslösen, das die übrigen Messungen verfälschte).
//  15 Suche im Bild nach Scrollen (ledger-zqst5, Styleguide §7.3): was ein Zustand über `stays.items` nennt (etwa Suche,
//     Filter-Knopf und Chips des Kassenbuchs am Handy), steht nach dem Scrollen ans Ende ganz im Bild und ist an seiner
//     Mitte das oberste Element, keine Zeile und keine feste Leiste liegt darüber. Der haftende Behälter darum hat einen
//     Hintergrund (nicht durchsichtig); ist er durchscheinend, dann mit Unschärfe (`backdrop-filter`, Styleguide §7.3
//     „Backdrop-Blur“). Ein Hintergrund in einem Format, das die Messung nicht lesen kann, wird gemeldet. Nennt
//     `stays.sameAs` eine Schwesterleiste (etwa `ledger-filter-bar`), hat der Behälter denselben Hintergrund und
//     denselben `backdrop-filter` wie sie (gemessen an einem Probe-Element mit ihrer Klasse), damit die haftenden
//     Leisten nicht auseinanderlaufen. Sein Unterrand liegt höchstens um seinen Innenabstand unter dem untersten
//     Element aus `stays.items` (keine leere Fläche in der Zone, ohne Chips ist sie niedriger).
//     Direkt unter ihm ist das oberste Element eine Zeile aus `stays.under` (die Liste bleibt bedienbar); was
//     `stays.away` nennt (etwa die Kontowahl), liegt nach dem Scrollen nicht mehr im Bild. Dasselbe gilt
//     bei offener Tastatur mit dem Fokus in `stays.focus`. Scrollt die Seite gar nicht, meldet die Invariante das,
//     statt still grün zu bleiben. Sie greift nur in Zuständen mit `stays`.
//  16 kein abgeschnittener Fokusring (Review-Lauf über factsheets-rxszj): schneidet das Elternelement eines Bedienelements
//     über `overflow` hidden oder clip ab (eine Leiste oder Gruppe um ihre eigenen Knöpfe, etwa `Segmented.viewCompact`),
//     ragt der Ring mit Fokus per Tastatur an keiner Seite darüber hinaus, an der das Element selbst ganz im Behälter
//     liegt. Gemessen wird der berechnete Ring (`outline-offset` plus `outline-width`) nach einem Fokus wie per Tab-Taste;
//     ein Element ohne Ring (Tabs, §7.5) zählt nicht. Behälter weiter oben (Karte, Panel) und Scrollbereiche zählen nicht.
//     Läuft nach Invariante 14, weil sie den Fokus setzt; danach steht der Fokus wieder wie vorher.
//  17 Hand-Cursor am PC (design-system-mwbje, Styleguide §4): kann der Zeiger schweben (`(hover: hover)`, im Sweep jede
//     Breite ohne Touch), hat jedes sichtbare, nicht gesperrte `button`, `[role="button"]` und `a[href]` den berechneten
//     `cursor: pointer`. Gesperrt heißt `:disabled` oder `aria-disabled="true"` am Element oder darüber; ein Element mit
//     `pointer-events: none` nimmt keinen Zeiger an und zählt nicht. Anlass: Tailwind 4 setzt für `button` keinen
//     Hand-Cursor mehr, die Sprung-Zeilen der Steckbriefe zeigten am PC den Pfeil.
//
// Farbwerte selbst prüft der Sweep nicht: die entfallenen Farben verbietet der Token-Wächter überall unter
// src/Client (`entfallene-farbe` in scripts/token-guard.mjs), den Kontrast der Token-Paare
// scripts/contrast-guard.test.mjs. Invariante 10 misst, was erst die Seite ergibt: Farbe samt Alpha, das Produkt
// der `opacity` aller Vorfahren und die Hintergründe bis zum ersten deckenden (ausgegraute Zeile mit
// `opacity-50`, ledger-dn4vy). Ausgenommen sind gesperrte Bedienelemente (`disabled`, `aria-disabled`, WCAG
// 1.4.3), Platzhalter (kein Textknoten) und Text vor einem Verlauf oder Bild (dort gibt es keinen einen
// Hintergrund).
//
// Messregeln gegen Flackern: gemessen wird erst, wenn alle laufenden endlichen Animationen fertig sind
// (unendliche wie Spinner und pausierte zählen nicht) und die Lage steht, gescrollt wird bis zum Stillstand.
// Steht die Lage nicht, wirft `settle`, statt still zu messen. Toleranzen: ein Pixel für Lage und Überlappung
// (Invarianten 1, 4 bis 9), ein halber Pixel für die Trefferfläche (Invariante 2), keine für die Schrift
// (Invariante 3). Eine Verletzung nennt Zustand, Breite, Invariante, Selektor und Messwert.

/// Ab hier zeigt die App den Toast statt der Meldungsleiste (Invariante 12, Styleguide §7.13).
export const TOAST_FROM = 1024;

/// Styleguide-Schwellen.
export const TOUCH_MIN = 48;
export const INPUT_FONT_MIN = 16;
/// Kontrast für Text (Styleguide §2, ADR 0087 Punkt 6).
export const TEXT_CONTRAST_MIN = 4.5;
/// `md` aus `Breakpoints`: darunter gilt das Handy-Layout.
export const MOBILE_BELOW = 768;
/// Die zwei Breiten des Sweeps: Romans Handy (Galaxy S25 Ultra) und sein PC-Fenster. Roman hat am 20.11. die übrigen
/// Breiten (320, 390, 768, 900, 1024, 1280, 1920) gestrichen, sie betreffen in BB niemanden.
export const HANDY_WIDTH = 412;
export const PC_WIDTH = 1440;

/// Höhe des Viewports je Breite: Handy hochkant, sonst ein übliches Querformat. Der Zweig für 768 bis 1023 px trifft
/// keine Breite des Sweeps mehr, `key-invariants.mjs` misst aber bei `NO_PANEL_WIDTH` (900 px) und braucht ihn.
export const heightFor = (width) => (width < MOBILE_BELOW ? 844 : width < 1024 ? 1024 : 900);

/// Wie eine offene Bildschirmtastatur: der sichtbare Bereich halbiert sich. `Viewport.fs` schreibt daraus
/// `--vvh`, die Sheets schrumpfen mit.
export const keyboardHeight = (height) => Math.round(height / 2);

/// Wartet, bis alle laufenden endlichen Animationen fertig sind und die Lage steht. Unendliche Animationen
/// (Spinner, Puls) haben kein Ende, pausierte kommen nie an: beide werden übergangen (Vorbild
/// `scrollIntoStickyState` in ledger-filter-bar.test.mjs). Auf eine Animation wird je Runde höchstens
/// `waitMs` gewartet. Laufen nach `rounds` Runden noch Animationen oder steht die Lage nach `frames` Frames
/// nicht, wirft `settle` mit `where` (Zustand und Breite) und dem, was noch läuft: gemessen würde sonst mitten
/// in der Bewegung.
export async function settle(page, { where = "", rounds = 20, frames = 300, waitMs = 1000 } = {}) {
  const problem = await page.evaluate(
    async ({ rounds, frames, waitMs }) => {
      const finite = () =>
        document.getAnimations().filter((a) => {
          if (a.playState !== "running") return false;
          const end = a.effect?.getComputedTiming?.().endTime;
          return Number.isFinite(end);
        });
      const name = (a) => {
        const target = a.effect?.target;
        const holder = target?.closest?.("[data-testid]");
        const what = a.animationName ?? a.transitionProperty ?? a.id ?? "Animation";
        return `${what} an ${holder ? `[data-testid="${holder.getAttribute("data-testid")}"] ` : ""}${target?.tagName?.toLowerCase() ?? "?"}`;
      };
      let running = finite();
      for (let round = 0; round < rounds && running.length > 0; round++) {
        const timeout = new Promise((done) => setTimeout(done, waitMs));
        await Promise.race([Promise.all(running.map((a) => a.finished.catch(() => {}))), timeout]);
        running = finite();
      }
      if (running.length > 0) return `nach ${rounds} Runden laufen noch: ${running.map(name).join(", ")}`;
      // Dann steht die Lage: die Ebenen und die Seitenhöhe ändern sich fünf Frames lang nicht mehr (ein Popover
      // wächst etwa noch, wenn eine späte Antwort seine Liste füllt).
      const layout = () =>
        JSON.stringify([
          document.documentElement.scrollHeight,
          ...[...document.querySelectorAll(".bottom-sheet.active, [data-layer]")].map((el) => {
            const r = el.getBoundingClientRect();
            return [Math.round(r.top), Math.round(r.bottom), Math.round(r.left), Math.round(r.right)];
          }),
        ]);
      let last = null;
      let still = 0;
      for (let frame = 0; frame < frames && still < 5; frame++) {
        await new Promise((done) => requestAnimationFrame(done));
        const now = layout();
        still = now === last ? still + 1 : 0;
        last = now;
      }
      if (still < 5) {
        const moving = document.getAnimations().filter((a) => a.playState === "running").map(name);
        return `Lage steht nach ${frames} Frames nicht (zuletzt ${last})${moving.length ? `, es laufen: ${moving.join(", ")}` : ""}`;
      }
      return null;
    },
    { rounds, frames, waitMs }
  );
  if (problem) throw new Error(`settle${where ? ` (${where})` : ""}: ${problem}`);
}

/// Scrollt das Fenster ans Ende und wartet, bis die Lage fünf Frames lang steht.
export async function scrollToEndAndRest(page, { where = "" } = {}) {
  await page.evaluate(async () => {
    window.scrollTo({ top: document.documentElement.scrollHeight, behavior: "instant" });
    let last = -1;
    let still = 0;
    for (let frame = 0; frame < 300 && still < 5; frame++) {
      await new Promise((done) => requestAnimationFrame(done));
      const y = window.scrollY;
      still = y === last ? still + 1 : 0;
      last = y;
    }
  });
  await settle(page, { where });
}

/// Markiert die Elemente eines Locators, damit die Messung im Browser sie findet.
export async function mark(locator, attribute) {
  const count = await locator.count();
  for (let i = 0; i < count; i++) await locator.nth(i).evaluate((el, name) => el.setAttribute(name, ""), attribute);
  return count;
}

/// Die Messung im Browser für die Invarianten 1 bis 5, 7 (ohne Tastatur), 8, 10 bis 13 und 17. Liefert Verletzungen als
/// `{ inv, selector, value }`.
function measureInPage({ mobile, narrow, touchMin, inputFontMin, contrastMin, checks, reachSelector }) {
  const out = [];
  const vw = document.documentElement.clientWidth;
  const vh = window.innerHeight;
  const tol = 1;
  const want = (n) => checks.includes(n);

  const describe = (el) => {
    const parts = [];
    const own = el.getAttribute("data-testid");
    const holder = own ? null : el.closest("[data-testid]");
    if (holder) parts.push(`[data-testid="${holder.getAttribute("data-testid")}"]`);
    let tag = el.tagName.toLowerCase();
    if (own) tag += `[data-testid="${own}"]`;
    const role = el.getAttribute("role");
    if (role) tag += `[role="${role}"]`;
    parts.push(tag);
    const name = (el.getAttribute("aria-label") || el.textContent || el.getAttribute("placeholder") || "").replace(/\s+/g, " ").trim();
    if (name) parts.push(`"${name.length > 40 ? name.slice(0, 40) + "…" : name}"`);
    return parts.join(" ");
  };
  const report = (inv, el, value) => out.push({ inv, selector: typeof el === "string" ? el : describe(el), value });
  const round = (n) => Math.round(n * 10) / 10;

  const inertOrHidden = (el) => !!el.closest('[inert], [aria-hidden="true"]');
  const shown = (el) => {
    if (inertOrHidden(el)) return false;
    if (!el.checkVisibility({ opacityProperty: true, visibilityProperty: true })) return false;
    const r = el.getBoundingClientRect();
    return r.width > 0 && r.height > 0;
  };
  // Ein Element in einer festen Ebene, die ganz außerhalb des Bildes liegt (ein zugefahrenes Sheet), ist
  // nicht erreichbar und zählt nicht.
  const parked = (el) => {
    for (let node = el; node && node !== document.body; node = node.parentElement) {
      if (getComputedStyle(node).position === "fixed") {
        const r = node.getBoundingClientRect();
        return r.bottom <= 0 || r.top >= vh || r.right <= 0 || r.left >= vw;
      }
    }
    return false;
  };
  const clips = (style) => style.overflowX !== "visible" || style.overflowY !== "visible";
  const scrolls = (style) => ["auto", "scroll"].includes(style.overflowX) || ["auto", "scroll"].includes(style.overflowY);
  // Der Bereich, in dem ein Behälter seinen Inhalt zeigt (ohne Rahmen).
  const clientRect = (el) => {
    const r = el.getBoundingClientRect();
    const s = getComputedStyle(el);
    const left = r.left + parseFloat(s.borderLeftWidth);
    const top = r.top + parseFloat(s.borderTopWidth);
    return { left, top, right: left + el.clientWidth, bottom: top + el.clientHeight };
  };
  const inside = (a, b) => a.left >= b.left - tol && a.right <= b.right + tol && a.top >= b.top - tol && a.bottom <= b.bottom + tol;
  const fmt = (r) => `${round(r.left)},${round(r.top)} bis ${round(r.right)},${round(r.bottom)}`;
  const topmost = (el) => {
    const r = el.getBoundingClientRect();
    const x = Math.min(Math.max(r.left + r.width / 2, 0), vw - 1);
    const y = Math.min(Math.max(r.top + r.height / 2, 0), vh - 1);
    const hit = document.elementFromPoint(x, y);
    return { ok: !!hit && (hit === el || el.contains(hit)), hit };
  };

  const overlays = [...document.querySelectorAll('.bottom-sheet.active, [data-layer]')].filter(shown);

  // 1 Kein seitliches Scrollen: Seite, Sheet und sein Körper.
  if (want(1)) {
    const root = document.documentElement;
    if (root.scrollWidth > root.clientWidth + tol) report(1, "html", `scrollWidth ${root.scrollWidth} > clientWidth ${root.clientWidth}`);
    if (document.body.scrollWidth > document.body.clientWidth + tol)
      report(1, "body", `scrollWidth ${document.body.scrollWidth} > clientWidth ${document.body.clientWidth}`);
    for (const layer of overlays) {
      for (const el of [layer, ...layer.querySelectorAll(":scope > .sheet-body, :scope > .sheet-pinned")]) {
        if (el.scrollWidth > el.clientWidth + tol) report(1, el, `scrollWidth ${el.scrollWidth} > clientWidth ${el.clientWidth}`);
      }
    }
  }

  // 2 Trefferflächen am Handy.
  if (want(2) && mobile) {
    // Der Schieberegler zählt mit: er war am Handy nur 16 bis 20 px hoch (banking-import-kqj13).
    for (const el of document.querySelectorAll('button, a[href], [role="tab"], [role="option"], input[type="range"]')) {
      if (!shown(el) || parked(el)) continue;
      const r = el.getBoundingClientRect();
      if (r.width < touchMin - 0.5 || r.height < touchMin - 0.5) report(2, el, `${round(r.width)} × ${round(r.height)} px`);
    }
  }

  // 3 Schrift in Eingabefeldern am Handy.
  if (want(3) && mobile) {
    const fields = 'input:not([type="checkbox"]):not([type="radio"]):not([type="hidden"]):not([type="range"]):not([type="file"]), textarea, select';
    for (const el of document.querySelectorAll(fields)) {
      if (!shown(el) || parked(el)) continue;
      const size = parseFloat(getComputedStyle(el).fontSize);
      if (size < inputFontMin) report(3, el, `font-size ${size}px`);
    }
  }

  // 4 Kein sichtbarer Text abgeschnitten.
  if (want(4)) {
    const textRect = (el) => {
      let box = null;
      for (const node of el.childNodes) {
        if (node.nodeType !== Node.TEXT_NODE || !node.textContent.trim()) continue;
        const range = document.createRange();
        range.selectNodeContents(node);
        for (const r of range.getClientRects()) {
          if (r.width === 0 || r.height === 0) continue;
          box = box
            ? { left: Math.min(box.left, r.left), top: Math.min(box.top, r.top), right: Math.max(box.right, r.right), bottom: Math.max(box.bottom, r.bottom) }
            : { left: r.left, top: r.top, right: r.right, bottom: r.bottom };
        }
      }
      return box;
    };
    const ellipsisWithTitle = (el, until) => {
      let ellipsis = false;
      let title = false;
      for (let node = el; node; node = node.parentElement) {
        const s = getComputedStyle(node);
        if (s.textOverflow === "ellipsis" || s.webkitLineClamp !== "none") ellipsis = true;
        if (node.hasAttribute("title") && node.getAttribute("title").trim()) title = true;
        if (node === until) break;
      }
      return ellipsis && title;
    };
    for (const el of document.body.querySelectorAll("*")) {
      // Text in einer Grafik (svg ist im HTML-DOM klein geschrieben) misst diese Regel nicht.
      if (["SCRIPT", "STYLE", "OPTION", "TEXTAREA"].includes(el.tagName) || el.closest("svg")) continue;
      if (!shown(el) || parked(el)) continue;
      const text = textRect(el);
      if (!text) continue;
      // Am Bildrand: Text, der seitlich aus dem Bild läuft, ist weg, solange kein Behälter dazwischen scrollt.
      let clipped = null;
      for (let node = el; node && node !== document.documentElement; node = node.parentElement) {
        const s = getComputedStyle(node);
        if (!clips(s)) continue;
        if (scrolls(s)) {
          // Ein Scrollbereich zeigt den Rest beim Scrollen, er schneidet nichts ab.
          clipped = "scroll";
          break;
        }
        const r = node.getBoundingClientRect();
        // Nur für Screenreader (sr-only): ein Pixel groß, der Text ist absichtlich nicht zu sehen.
        if (r.width <= 1 || r.height <= 1) {
          clipped = "sr-only";
          break;
        }
        const area = clientRect(node);
        if (!inside(text, area)) {
          if (!ellipsisWithTitle(el, node)) report(4, el, `Text ${fmt(text)} ragt aus ${describe(node)} (${fmt(area)})`);
          clipped = "cut";
          break;
        }
      }
      if (clipped === null && getComputedStyle(el).position !== "fixed") {
        const page = { left: 0, top: -Infinity, right: vw, bottom: Infinity };
        if (!inside(text, page)) report(4, el, `Text ${fmt(text)} ragt seitlich aus dem Bild (Breite ${vw})`);
      }
    }
    // Platzhalter eines leeren Felds passt ganz hinein (budgeting-g2ty9).
    const canvas = document.createElement("canvas").getContext("2d");
    for (const el of document.querySelectorAll("input[placeholder]")) {
      if (!shown(el) || parked(el) || el.value) continue;
      const s = getComputedStyle(el);
      canvas.font = s.font;
      const needed = canvas.measureText(el.placeholder).width;
      const room = el.clientWidth - parseFloat(s.paddingLeft) - parseFloat(s.paddingRight);
      if (needed > room + tol) report(4, el, `Platzhalter ${round(needed)} px in ${round(room)} px`);
    }
  }

  // 5 Nichts verdeckt: Ebenen ganz im Bild und in jedem abschneidenden Behälter, oben liegen sie selbst.
  if (want(5)) {
    const view = { left: 0, top: 0, right: vw, bottom: vh };
    for (const layer of overlays) {
      const r = layer.getBoundingClientRect();
      if (!inside(r, view)) report(5, layer, `${fmt(r)} liegt nicht ganz im Bild (${vw} × ${vh})`);
      for (let node = layer.parentElement; node && node !== document.body; node = node.parentElement) {
        if (!clips(getComputedStyle(node))) continue;
        const area = clientRect(node);
        if (!inside(r, area)) report(5, layer, `${fmt(r)} wird von ${describe(node)} (${fmt(area)}) abgeschnitten`);
      }
      // Über einer Ebene darf nur eine andere Ebene liegen (ein Popover in einem Sheet oder Dialog; ein zweites Sheet
      // oder ein zweiter Dialog meldet Invariante 11) oder ein Toast.
      const hit = topmost(layer);
      const above = hit.hit && (hit.hit.closest(".toast-layer") || overlays.some((o) => o !== layer && o.contains(hit.hit)));
      if (!hit.ok && !above) report(5, layer, `verdeckt von ${hit.hit ? describe(hit.hit) : "nichts"}`);
    }
    for (const el of document.querySelectorAll("[data-sweep-primary], .toast-layer button")) {
      if (!shown(el) || parked(el)) continue;
      const hit = topmost(el);
      if (!hit.ok) report(5, el, `verdeckt von ${hit.hit ? describe(hit.hit) : "nichts"}`);
    }
    // Texte nebeneinander in einer Zeile (Kinder eines waagerechten Flex-Behälters) überdecken sich nicht, etwa
    // Payee und Betrag (budgeting-m1bce, Fix a1c7c60).
    // Der sichtbare Text eines Kinds: jede Textzeile, beschnitten von jedem Behälter bis zum Kind, der abschneidet
    // (eine gekürzte Zeile zählt nur bis zu ihrer Ellipse).
    const contentRect = (el) => {
      let box = null;
      const walker = document.createTreeWalker(el, NodeFilter.SHOW_TEXT);
      for (let node = walker.nextNode(); node; node = walker.nextNode()) {
        if (!node.textContent.trim() || !shown(node.parentElement)) continue;
        const clipsTo = [];
        for (let up = node.parentElement; up; up = up === el ? null : up.parentElement) {
          if (clips(getComputedStyle(up))) clipsTo.push(clientRect(up));
        }
        const range = document.createRange();
        range.selectNodeContents(node);
        for (const line of range.getClientRects()) {
          let r = { left: line.left, top: line.top, right: line.right, bottom: line.bottom };
          for (const c of clipsTo) r = { left: Math.max(r.left, c.left), top: Math.max(r.top, c.top), right: Math.min(r.right, c.right), bottom: Math.min(r.bottom, c.bottom) };
          if (r.right - r.left <= 0 || r.bottom - r.top <= 0) continue;
          box = box
            ? { left: Math.min(box.left, r.left), top: Math.min(box.top, r.top), right: Math.max(box.right, r.right), bottom: Math.max(box.bottom, r.bottom) }
            : r;
        }
      }
      return box;
    };
    for (const row of document.body.querySelectorAll("*")) {
      const s = getComputedStyle(row);
      if (!s.display.endsWith("flex") || !s.flexDirection.startsWith("row") || s.flexWrap === "wrap") continue;
      if (!shown(row) || parked(row) || row.closest("svg")) continue;
      const texts = [...row.children]
        .filter((child) => shown(child) && (child.textContent ?? "").trim() !== "" && !["absolute", "fixed"].includes(getComputedStyle(child).position))
        .map((child) => ({ child, box: contentRect(child) }))
        .filter((t) => t.box);
      for (let i = 1; i < texts.length; i++) {
        const a = texts[i - 1].box;
        const b = texts[i].box;
        const w = Math.min(a.right, b.right) - Math.max(a.left, b.left);
        const h = Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top);
        if (w > tol && h > tol) report(5, texts[i].child, `Text überdeckt ${describe(texts[i - 1].child)} um ${round(w)} × ${round(h)} px`);
      }
    }
  }

  // 7 Primärknopf ohne Scrollen erreichbar: im Bild und in jedem Behälter, der abschneidet oder scrollt.
  if (want(7)) {
    const view = { left: 0, top: 0, right: vw, bottom: vh };
    for (const el of document.querySelectorAll(reachSelector)) {
      if (!shown(el)) {
        report(7, el, "nicht sichtbar");
        continue;
      }
      const r = el.getBoundingClientRect();
      if (!inside(r, view)) {
        report(7, el, `${fmt(r)} liegt nicht im Bild (${vw} × ${vh})`);
        continue;
      }
      for (let node = el.parentElement; node && node !== document.body; node = node.parentElement) {
        if (!clips(getComputedStyle(node))) continue;
        const area = clientRect(node);
        if (!inside(r, area)) {
          report(7, el, `${fmt(r)} nur nach Scrollen in ${describe(node)} (${fmt(area)})`);
          break;
        }
      }
    }
  }

  // 8 Spaltenköpfe: jeder trägt seinen Text ganz, benachbarte Texte überlappen nicht.
  if (want(8)) {
    for (const row of document.querySelectorAll("thead tr")) {
      const cells = [...row.children].filter(shown);
      let previous = null;
      // Die rechte Kante der Köpfe, die beim seitlichen Scrollen stehen bleiben (`sticky` mit `left`, die Ecke einer
      // Tabelle mit fester erster Spalte). Ein Kopf, dessen Kasten schon darunter liegt, ist weggescrollt und wird
      // nicht mit ihnen verglichen (Review zu budgeting-rp097: die gewählte Zelle rollt die Karte seitlich).
      let pinnedRight = -Infinity;
      for (const th of cells) {
        if (th.scrollWidth > th.clientWidth + tol) report(8, th, `scrollWidth ${th.scrollWidth} > clientWidth ${th.clientWidth}`);
        const range = document.createRange();
        range.selectNodeContents(th);
        const text = range.getBoundingClientRect();
        const style = getComputedStyle(th);
        const pinned = style.position === "sticky" && style.left !== "auto";
        const under = !pinned && th.getBoundingClientRect().left < pinnedRight - tol;
        if (text.width > 0 && !under) {
          if (previous && text.left < previous.right - tol) report(8, th, `Text beginnt bei ${round(text.left)}, der Kopf davor endet bei ${round(previous.right)}`);
          previous = text;
        }
        if (pinned) pinnedRight = Math.max(pinnedRight, th.getBoundingClientRect().right);
      }
    }
  }

  // 10 Kontrast sichtbarer Texte gegen ihren tatsächlichen Hintergrund.
  if (want(10)) {
    // Jede CSS-Farbe (auch oklab und color-mix) als sRGB mit Alpha: die Leinwand rechnet sie um.
    const canvas = document.createElement("canvas");
    canvas.width = canvas.height = 1;
    const ctx = canvas.getContext("2d", { willReadFrequently: true });
    const cache = new Map();
    const rgba = (css) => {
      if (cache.has(css)) return cache.get(css);
      ctx.clearRect(0, 0, 1, 1);
      ctx.fillStyle = "rgba(0, 0, 0, 0)";
      ctx.fillStyle = css;
      ctx.fillRect(0, 0, 1, 1);
      const [r, g, b, a] = ctx.getImageData(0, 0, 1, 1).data;
      const color = { r, g, b, a: a / 255 };
      cache.set(css, color);
      return color;
    };
    const over = (top, bottom) => ({
      r: top.r * top.a + bottom.r * (1 - top.a),
      g: top.g * top.a + bottom.g * (1 - top.a),
      b: top.b * top.a + bottom.b * (1 - top.a),
      a: 1,
    });
    const luminance = ({ r, g, b }) => {
      const lin = (c) => {
        const v = c / 255;
        return v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4;
      };
      return 0.2126 * lin(r) + 0.7152 * lin(g) + 0.0722 * lin(b);
    };
    const ratio = (a, b) => {
      const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x);
      return (hi + 0.05) / (lo + 0.05);
    };
    // Der Hintergrund hinter `el`: die Flächen der Vorfahren übereinander bis zur ersten deckenden. `null` vor
    // einem Verlauf oder Bild.
    const backdrop = (el) => {
      const layers = [];
      for (let node = el; node; node = node.parentElement) {
        const s = getComputedStyle(node);
        if (s.backgroundImage !== "none") return null;
        const bg = rgba(s.backgroundColor);
        if (bg.a > 0) layers.push(bg);
        if (bg.a >= 1) break;
      }
      // Unter allem liegt die Seite: ohne deckende Fläche zählt Schwarz wie der dunkle Grund der App.
      let color = { r: 0, g: 0, b: 0, a: 1 };
      for (const layer of layers.reverse()) color = over(layer, color);
      return color;
    };
    const opacityOf = (el) => {
      let product = 1;
      for (let node = el; node; node = node.parentElement) product *= parseFloat(getComputedStyle(node).opacity);
      return product;
    };
    const locked = (el) => !!el.closest(':disabled, [aria-disabled="true"]');
    for (const el of document.body.querySelectorAll("*")) {
      if (["SCRIPT", "STYLE", "OPTION", "TEXTAREA"].includes(el.tagName) || el.closest("svg")) continue;
      const hasText = [...el.childNodes].some((n) => n.nodeType === Node.TEXT_NODE && n.textContent.trim());
      if (!hasText || !shown(el) || parked(el) || locked(el)) continue;
      const s = getComputedStyle(el);
      // Nur für Screenreader (sr-only): ein Pixel groß, absichtlich nicht zu sehen.
      const r = el.getBoundingClientRect();
      if (r.width <= 1 || r.height <= 1) continue;
      // Text, der seine Farbe aus einem Verlauf nimmt (`bg-clip-text`), hat keine eine Farbe.
      if (s.backgroundClip === "text" || s.webkitBackgroundClip === "text") continue;
      const fill = rgba(s.webkitTextFillColor || s.color);
      const bg = backdrop(el);
      if (!bg) continue;
      const alpha = fill.a * opacityOf(el);
      if (alpha === 0) continue;
      const seen = over({ ...fill, a: alpha }, bg);
      const value = ratio(seen, bg);
      if (value < contrastMin - 0.005) report(10, el, `Kontrast ${value.toFixed(2)}:1 (Text ${s.color}, Deckkraft ${round(alpha)})`);
    }
  }

  // 11 Höchstens eine Ebene (ledger-hme9k, §7.1 Punkt 4 und §7.15): sichtbar ist höchstens ein offenes Sheet oder
  // ein Dialog. Ein Popover in einer Ebene (`data-layer="popover"`) und der Toast zählen nicht.
  if (want(11)) {
    const levels = [...document.querySelectorAll('.bottom-sheet.active, [data-layer="dialog"]')].filter(shown);
    if (levels.length > 1) {
      const label = (el) => {
        const title = el.querySelector(".sheet-header h3, h2, h3");
        const name = (title?.textContent ?? "").replace(/\s+/g, " ").trim();
        const kind = el.matches(".bottom-sheet") ? ".bottom-sheet" : '[data-layer="dialog"]';
        return name ? `${kind} "${name.length > 40 ? name.slice(0, 40) + "…" : name}"` : kind;
      };
      report(11, levels.map(label).join(" und "), `${levels.length} Ebenen offen`);
    }
  }

  // 12 Rückmeldung: ein Platz, am Handy kein Toast, die Leiste verdeckt nichts und liegt auf ihrer Kante.
  if (want(12)) {
    const toasts = [...document.querySelectorAll(".toast-layer > *")].filter(shown);
    if (narrow) {
      for (const t of toasts) report(12, t, "Toast am Handy (unter 1024 px zeigt die Leiste die Meldung)");
      // Nur die Leiste der App (`BarPlacement.Docked`); die Vorschauen im Styleguide stehen im Fluss der Seite.
      const bars = [...document.querySelectorAll('.feedback-bar-docked[data-testid="feedback-bar"]')].filter(shown);
      if (bars.length > 1) report(12, '[data-testid="feedback-bar"]', `${bars.length} Leisten`);
      const bar = bars[0];
      if (bar) {
        const b = bar.getBoundingClientRect();
        // Was ein Scrollbereich (oder die Seite) noch unter der Leiste hervorholen kann, ist nicht verdeckt.
        const canScrollFurther = (el) => {
          for (let node = el.parentElement; node && node !== document.body; node = node.parentElement) {
            const s = getComputedStyle(node);
            if (["auto", "scroll"].includes(s.overflowY) && node.scrollHeight > node.clientHeight + tol)
              return node.scrollTop + node.clientHeight < node.scrollHeight - tol;
          }
          const root = document.scrollingElement;
          return root.scrollTop + window.innerHeight < root.scrollHeight - tol;
        };
        const candidates = new Set(document.querySelectorAll('button, a[href], input, select, textarea, [role="option"], [role="tab"]'));
        for (const el of document.body.querySelectorAll("*")) {
          if ([...el.childNodes].some((n) => n.nodeType === Node.TEXT_NODE && n.textContent.trim())) candidates.add(el);
        }
        for (const el of candidates) {
          if (bar.contains(el) || el.contains(bar)) continue;
          if (el.closest('.bottom-sheet, .overlay, .toast-layer, [data-layer]')) continue;
          if (!shown(el) || parked(el)) continue;
          const r = el.getBoundingClientRect();
          const box = { left: Math.max(r.left, b.left), top: Math.max(r.top, b.top), right: Math.min(r.right, b.right), bottom: Math.min(r.bottom, b.bottom) };
          if (box.right - box.left <= tol || box.bottom - box.top <= tol) continue;
          if (canScrollFurther(el)) continue;
          const y = (box.top + box.bottom) / 2;
          for (const x of [box.left + tol + 0.5, (box.left + box.right) / 2, box.right - tol - 0.5]) {
            const hit = document.elementFromPoint(x, y);
            if (hit && bar.contains(hit)) {
              report(12, el, `von der Meldungsleiste verdeckt (${fmt(box)})`);
              break;
            }
          }
        }
        if (overlays.length === 0) {
          for (const el of bar.querySelectorAll("[data-feedback-action], button[data-testid]")) {
            if (!shown(el)) continue;
            const hit = topmost(el);
            if (!hit.ok) report(12, el, `Knopf der Leiste verdeckt von ${hit.hit ? describe(hit.hit) : "nichts"}`);
          }
        }
        // Die Kante darunter: die oberste feste Leiste am unteren Rand unter der Meldungsleiste, sonst der Rand.
        let edge = vh;
        for (const el of document.body.querySelectorAll("*")) {
          if (bar.contains(el) || el.contains(bar)) continue;
          if (el.closest('.bottom-sheet, .overlay, .toast-layer, [data-layer]')) continue;
          if (getComputedStyle(el).position !== "fixed" || !shown(el)) continue;
          const r = el.getBoundingClientRect();
          if (r.bottom < vh - tol || r.height >= vh / 2) continue;
          if (r.right <= b.left + tol || r.left >= b.right - tol) continue;
          edge = Math.min(edge, r.top);
        }
        if (Math.abs(b.bottom - edge) > tol) report(12, bar, `Unterkante ${round(b.bottom)} px, erwartet ${round(edge)} px`);
      }
    } else if (toasts.length > 1) {
      report(12, ".toast-layer", `${toasts.length} Toasts`);
    }
  }

  if (want(13)) {
    const items = [...document.querySelectorAll("[data-sweep-row]")].filter(shown);
    if (items.length > 1) {
      const rects = items.map((el) => el.getBoundingClientRect());
      const lowestTop = Math.max(...rects.map((r) => r.top));
      const highestBottom = Math.min(...rects.map((r) => r.bottom));
      if (lowestTop >= highestBottom - tol) {
        const below = items[rects.findIndex((r) => r.top === lowestTop)];
        report(13, below, `bricht um: Oberkanten ${rects.map((r) => round(r.top)).join(", ")}, Unterkanten ${rects.map((r) => round(r.bottom)).join(", ")}`);
      }
    }
    for (const el of items) {
      const r = el.getBoundingClientRect();
      const p = el.parentElement.getBoundingClientRect();
      if (r.left < p.left - tol || r.right > p.right + tol) report(13, el, `ragt aus der Zeile: ${round(r.left)} bis ${round(r.right)}, Zeile ${round(p.left)} bis ${round(p.right)}`);
    }
  }

  // 17 Hand-Cursor auf allem Klickbaren, nur wo der Zeiger schweben kann (am Handy gibt es keinen Cursor). Gesperrt
  // heißt wie in der Regel in `styles.css`: `:disabled` oder `aria-disabled="true"` am Element selbst. Gesperrtes zeigt
  // keinen Hand-Cursor (Styleguide §4), außer „gesperrt mit Grund“ (`data-blocked-reason`, `Button.rowIconAction`
  // Blocked): ein Klick zeigt dort den Grund, der Knopf gilt als klickbar.
  if (want(17) && matchMedia("(hover: hover)").matches) {
    for (const el of document.querySelectorAll('button, [role="button"], a[href]')) {
      if (!shown(el) || parked(el)) continue;
      const s = getComputedStyle(el);
      if (s.pointerEvents === "none") continue;
      const locked = el.matches(':disabled, [aria-disabled="true"]') && !el.hasAttribute("data-blocked-reason");
      if (locked && s.cursor === "pointer") report(17, el, "gesperrt mit cursor pointer");
      else if (!locked && s.cursor !== "pointer") report(17, el, `cursor ${s.cursor}`);
    }
  }

  return out;
}

/// Invarianten 1 bis 5, 7, 8, 10 bis 13 und 17 im jetzigen Zustand.
export async function measure(page, { width, checks = [1, 2, 3, 4, 5, 7, 8, 10, 11, 12, 13, 17], reachSelector = "[data-sweep-primary], [data-sweep-reach]" }) {
  return page.evaluate(measureInPage, {
    mobile: width < MOBILE_BELOW,
    narrow: width < TOAST_FROM,
    touchMin: TOUCH_MIN,
    inputFontMin: INPUT_FONT_MIN,
    contrastMin: TEXT_CONTRAST_MIN,
    checks,
    reachSelector,
  });
}

/// Invariante 14: jedes sichtbare Feld mit `aria-invalid="true"` hat den Rand in der Fehlerfarbe, mit und ohne Fokus,
/// und jedes sichtbare Element mit einer Fehlerklasse trägt `aria-invalid="true"`. Setzt und nimmt den Fokus, deshalb
/// ruft `runState` sie als letzte Messung. Liefert Verletzungen als `{ inv: 14, selector, value }`.
export async function measureInvalidEdge(page) {
  return page.evaluate(async () => {
    const out = [];
    const vw = document.documentElement.clientWidth;
    const vh = window.innerHeight;
    const describe = (el) => {
      const parts = [];
      const own = el.getAttribute("data-testid");
      const holder = own ? null : el.closest("[data-testid]");
      if (holder) parts.push(`[data-testid="${holder.getAttribute("data-testid")}"]`);
      let tag = el.tagName.toLowerCase();
      if (own) tag += `[data-testid="${own}"]`;
      parts.push(tag);
      const name = (el.getAttribute("aria-label") || el.getAttribute("placeholder") || el.id || "").replace(/\s+/g, " ").trim();
      if (name) parts.push(`"${name.length > 40 ? name.slice(0, 40) + "…" : name}"`);
      return parts.join(" ");
    };
    const shown = (el) => {
      if (el.closest('[inert], [aria-hidden="true"]')) return false;
      if (!el.checkVisibility({ opacityProperty: true, visibilityProperty: true })) return false;
      const r = el.getBoundingClientRect();
      return r.width > 0 && r.height > 0;
    };
    const parked = (el) => {
      for (let node = el; node && node !== document.body; node = node.parentElement) {
        if (getComputedStyle(node).position === "fixed") {
          const r = node.getBoundingClientRect();
          return r.bottom <= 0 || r.top >= vh || r.right <= 0 || r.left >= vw;
        }
      }
      return false;
    };
    // Jede CSS-Farbe als sRGB mit Alpha (wie Invariante 10): die Leinwand rechnet sie um.
    const canvas = document.createElement("canvas");
    canvas.width = canvas.height = 1;
    const ctx = canvas.getContext("2d", { willReadFrequently: true });
    const rgba = (css) => {
      ctx.clearRect(0, 0, 1, 1);
      ctx.fillStyle = "rgba(0, 0, 0, 0)";
      ctx.fillStyle = css;
      ctx.fillRect(0, 0, 1, 1);
      return [...ctx.getImageData(0, 0, 1, 1).data].join(",");
    };
    // Die Fehlerfarbe dort, wo das Feld steht (ein Thema kann die Variable umsetzen).
    const errorColor = (el) => {
      const probe = document.createElement("span");
      probe.style.cssText = "color: var(--color-error); position: absolute; display: none;";
      el.parentElement.append(probe);
      const color = getComputedStyle(probe).color;
      probe.remove();
      return color;
    };
    const frame = () => new Promise((done) => requestAnimationFrame(done));
    // Der Rand wechselt per Übergang (`transition: border-color`): gemessen wird erst nach seinem Ende. Gewartet wird
    // nur auf Übergänge des Rands; eine andere Animation (das Schütteln von `animate-shake`, eine endlose) ändert die
    // Randfarbe nicht und kostete je Feld bis zu zweimal die Zeitgrenze.
    const borderTransitions = (el) =>
      el.getAnimations().filter((a) => a instanceof CSSTransition && a.transitionProperty.startsWith("border"));
    const rest = async (el) => {
      await frame();
      await frame();
      const timeout = new Promise((done) => setTimeout(done, 2000));
      await Promise.race([Promise.all(borderTransitions(el).map((a) => a.finished.catch(() => {}))), timeout]);
    };
    const check = (el, label) => {
      const s = getComputedStyle(el);
      const want = rgba(errorColor(el));
      for (const side of ["Top", "Right", "Bottom", "Left"]) {
        const width = parseFloat(s[`border${side}Width`]);
        const color = s[`border${side}Color`];
        if (s[`border${side}Style`] === "none" || width === 0) {
          out.push({ inv: 14, selector: describe(el), value: `${label}: kein Rand (${side.toLowerCase()})` });
          return;
        }
        if (rgba(color) !== want) {
          out.push({ inv: 14, selector: describe(el), value: `${label}: Randfarbe ${color}, erwartet ${errorColor(el)}` });
          return;
        }
      }
    };
    // Gegenrichtung: eine Fehlerklasse ohne `aria-invalid` fiele aus der Auswahl unten und bliebe ungeprüft.
    for (const el of document.querySelectorAll(".input-invalid, .input-invalid-edge, .select-invalid")) {
      if (!shown(el) || parked(el) || el.getAttribute("aria-invalid") === "true") continue;
      const classes = ["input-invalid", "input-invalid-edge", "select-invalid"].filter((c) => el.classList.contains(c));
      out.push({ inv: 14, selector: describe(el), value: `Fehlerklasse ${classes.join(" ")} ohne aria-invalid="true"` });
    }
    const fields = [...document.querySelectorAll('[aria-invalid="true"]')].filter((el) => shown(el) && !parked(el));
    for (const el of fields) {
      const before = document.activeElement;
      const focused = before === el;
      check(el, focused ? "mit Fokus" : "ohne Fokus");
      if (focused) el.blur();
      else el.focus({ preventScroll: true });
      await rest(el);
      // Ein Handler beim Fokuswechsel kann den Fehler auflösen: dann gibt es nichts mehr zu messen.
      if (el.isConnected && el.getAttribute("aria-invalid") === "true" && shown(el)) check(el, focused ? "ohne Fokus" : "mit Fokus");
      if (focused) el.focus({ preventScroll: true });
      else if (before && before !== document.body && before.isConnected) before.focus({ preventScroll: true });
      else el.blur();
      await rest(el);
    }
    return out;
  });
}

/// Invariante 16: der Fokusring eines Bedienelements wird von seinem Elternelement nicht abgeschnitten. Setzt und nimmt den Fokus wie
/// Invariante 14, deshalb ruft `runState` sie hinter allen anderen Messungen. Liefert Verletzungen als
/// `{ inv: 16, selector, value }`.
export async function measureFocusClip(page) {
  // Der Fokus soll `:focus-visible` treffen wie nach der Tab-Taste: Chromium zeigt den Ring bei einem Fokus per Skript,
  // wenn zuletzt eine Taste gedrückt wurde. Shift löst in der App nichts aus.
  await page.keyboard.press("Shift");
  return page.evaluate(async ({ tol }) => {
    const out = [];
    const vw = document.documentElement.clientWidth;
    const vh = window.innerHeight;
    const describe = (el) => {
      const parts = [];
      const own = el.getAttribute("data-testid");
      const holder = own ? null : el.closest("[data-testid]");
      if (holder) parts.push(`[data-testid="${holder.getAttribute("data-testid")}"]`);
      let tag = el.tagName.toLowerCase();
      if (own) tag += `[data-testid="${own}"]`;
      parts.push(tag);
      const name = (el.getAttribute("aria-label") || el.textContent || "").replace(/\s+/g, " ").trim();
      if (name) parts.push(`"${name.length > 40 ? name.slice(0, 40) + "…" : name}"`);
      return parts.join(" ");
    };
    const shown = (el) => {
      if (el.closest('[inert], [aria-hidden="true"]')) return false;
      if (!el.checkVisibility({ opacityProperty: true, visibilityProperty: true })) return false;
      const r = el.getBoundingClientRect();
      return r.width > 0 && r.height > 0;
    };
    // Der Behälter, der abschneidet: das Elternelement mit `overflow` hidden oder clip an einer Achse, also eine Leiste oder
    // Gruppe, die ihre eigenen Knöpfe beschneidet (etwa `Segmented.viewCompact`, factsheets-rxszj). Weiter oben liegende
    // Behälter zählen nicht: dort schneidet heute an vielen Stellen eine Karte oder ein Panel den Ring einer Zeile am
    // Rand ab, das ist ein eigener Fall. Ein Scrollbereich zählt ebenfalls nicht, dort ist der Ring am Rand eine Frage der
    // Scrollposition.
    const clippers = (el) => {
      const node = el.parentElement;
      if (!node || node === document.body) return [];
      const s = getComputedStyle(node);
      const x = s.overflowX === "hidden" || s.overflowX === "clip";
      const y = s.overflowY === "hidden" || s.overflowY === "clip";
      return x || y ? [{ node, x, y }] : [];
    };
    // Die Innenkante des Behälters (ohne Rand): bis dorthin malt der Ring eines Kinds.
    const inner = (node) => {
      const r = node.getBoundingClientRect();
      const s = getComputedStyle(node);
      return {
        left: r.left + parseFloat(s.borderLeftWidth),
        top: r.top + parseFloat(s.borderTopWidth),
        right: r.right - parseFloat(s.borderRightWidth),
        bottom: r.bottom - parseFloat(s.borderBottomWidth),
      };
    };
    // Die Seiten, an denen ein Ring mit Reichweite `reach` über den Behälter hinausragt, obwohl das Element selbst an
    // dieser Seite ganz im Behälter liegt.
    const cutSides = (r, reach, clip) => {
      const box = inner(clip.node);
      const sides = [];
      if (clip.x && r.left >= box.left - tol && r.left - reach < box.left - tol) sides.push("links");
      if (clip.x && r.right <= box.right + tol && r.right + reach > box.right + tol) sides.push("rechts");
      if (clip.y && r.top >= box.top - tol && r.top - reach < box.top - tol) sides.push("oben");
      if (clip.y && r.bottom <= box.bottom + tol && r.bottom + reach > box.bottom + tol) sides.push("unten");
      return sides;
    };
    // Vorauswahl ohne Fokus: der Ring der App reicht höchstens 4 px über das Element hinaus (`*:focus-visible` in
    // styles.css, 2 px Breite und 2 px Abstand). Nur wo der so weit reichende Ring abgeschnitten würde, wird fokussiert.
    const MAX_REACH = 4;
    const selector = 'button, a[href], summary, [tabindex]:not([tabindex="-1"]), [role="tab"], [role="option"], [role="switch"], [role="checkbox"], [role="radio"]';
    const candidates = [...document.querySelectorAll(selector)]
      .filter((el) => !el.disabled && el.getAttribute("aria-disabled") !== "true" && shown(el))
      .map((el) => ({ el, clips: clippers(el) }))
      .filter(({ el, clips }) => {
        const r = el.getBoundingClientRect();
        if (r.bottom <= 0 || r.top >= vh || r.right <= 0 || r.left >= vw) return false;
        return clips.some((c) => cutSides(r, MAX_REACH, c).length > 0);
      });
    const frame = () => new Promise((done) => requestAnimationFrame(done));
    const before = document.activeElement;
    for (const { el, clips } of candidates) {
      if (!el.isConnected || !shown(el)) continue;
      el.focus({ preventScroll: true });
      await frame();
      if (document.activeElement !== el || !el.matches(":focus-visible")) continue;
      const s = getComputedStyle(el);
      const width = parseFloat(s.outlineWidth);
      if (s.outlineStyle === "none" || !(width > 0)) continue;
      const reach = parseFloat(s.outlineOffset) + width;
      if (reach <= 0) continue;
      const r = el.getBoundingClientRect();
      for (const clip of clips) {
        const sides = cutSides(r, reach, clip);
        if (sides.length === 0) continue;
        const cls = typeof clip.node.className === "string" ? clip.node.className.split(/\s+/).find((c) => c.startsWith("overflow-")) : null;
        out.push({ inv: 16, selector: describe(el), value: `Fokusring ${sides.join(", ")} abgeschnitten (Ring ${reach} px nach außen, Behälter ${clip.node.tagName.toLowerCase()}${cls ? "." + cls : ""})` });
        break;
      }
    }
    if (before && before !== document.body && before.isConnected) before.focus({ preventScroll: true });
    else document.activeElement?.blur?.();
    return out;
  }, { tol: 1 });
}

/// Steht ein Sheet, Popover oder Dialog offen?
export const hasOpenLayer = (page) =>
  page.evaluate(() => [...document.querySelectorAll(".bottom-sheet.active, [data-layer]")].some((el) => el.checkVisibility()));

/// Invariante 6: nach dem Scrollen überlappt kein Sticky- oder fester Kopf einen anderen. Gemessen wird der sichtbare
/// Teil eines Kopfs: was ein Behälter mit `overflow` abschneidet (die Spaltenköpfe einer seitlich scrollenden Tabelle
/// rechts außerhalb ihrer Karte), liegt nicht über einem Panel daneben (budgeting-rp097).
export async function measureSticky(page, { where = "" } = {}) {
  await scrollToEndAndRest(page, { where });
  return page.evaluate(() => {
    const out = [];
    const tol = 1;
    const vw = document.documentElement.clientWidth;
    const vh = window.innerHeight;
    const describe = (el) => {
      const own = el.getAttribute("data-testid");
      const holder = own ? el : el.closest("[data-testid]");
      const tag = el.tagName.toLowerCase();
      return holder ? `[data-testid="${holder.getAttribute("data-testid")}"]${holder === el ? "" : " " + tag}` : tag;
    };
    const heads = [];
    for (const el of document.body.querySelectorAll("*")) {
      const s = getComputedStyle(el);
      if (s.position !== "sticky" && s.position !== "fixed") continue;
      if (el.closest('.bottom-sheet, .overlay, .toast-layer, [data-layer], [inert], [aria-hidden="true"]')) continue;
      if (!el.checkVisibility({ opacityProperty: true, visibilityProperty: true })) continue;
      const full = el.getBoundingClientRect();
      // Ein Rahmen über das ganze Bild ist kein Kopf.
      if (full.width >= vw - tol && full.height >= vh - tol) continue;
      let r = { left: full.left, top: full.top, right: full.right, bottom: full.bottom };
      for (let node = el.parentElement; node && node !== document.body; node = node.parentElement) {
        const ns = getComputedStyle(node);
        if (ns.overflowX === "visible" && ns.overflowY === "visible") continue;
        const c = node.getBoundingClientRect();
        r = { left: Math.max(r.left, c.left), top: Math.max(r.top, c.top), right: Math.min(r.right, c.right), bottom: Math.min(r.bottom, c.bottom) };
      }
      if (r.right - r.left < 1 || r.bottom - r.top < 1) continue;
      if (r.bottom <= 0 || r.top >= vh || r.right <= 0 || r.left >= vw) continue;
      heads.push({ el, r });
    }
    // Ein Kopf in einem anderen Kopf ist dessen Teil.
    const outer = heads.filter((h) => !heads.some((o) => o !== h && o.el.contains(h.el)));
    for (let i = 0; i < outer.length; i++) {
      for (let j = i + 1; j < outer.length; j++) {
        // Zellen derselben Tabellenzeile stehen nebeneinander; überlappen sie, ist eine nach seitlichem Scrollen unter
        // die feste erste Spalte geglitten, wie gewollt (Review zu budgeting-rp097).
        if (outer[i].el.matches("th, td") && outer[i].el.parentElement === outer[j].el.parentElement) continue;
        const a = outer[i].r;
        const b = outer[j].r;
        const w = Math.min(a.right, b.right) - Math.max(a.left, b.left);
        const h = Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top);
        if (w > tol && h > tol)
          out.push({ inv: 6, selector: `${describe(outer[i].el)} und ${describe(outer[j].el)}`, value: `überlappen ${Math.round(w)} × ${Math.round(h)} px` });
      }
    }
    return out;
  });
}

/// Invariante 5 am Ende: Seite und jeder Scrollbereich der Seite stehen am Ende (`measureSticky` hat sie dorthin
/// gescrollt). Dann verdeckt keine feste Leiste am unteren Rand (Auswahl-Leiste, Tastatur-Hinweis) und kein
/// schwebender Knopf in der unteren Hälfte des Bilds ("+ Buchung" im Kassenbuch) ein Bedienelement: weiter scrollen
/// geht nicht, es bliebe unerreichbar. Gemessen wird am unteren Rand des sichtbaren Teils (ein Pixel Toleranz),
/// dort rückt eine Leiste von unten zuerst darüber, links, in der Mitte und rechts: ein schwebender Knopf steht
/// am Rand, nicht in der Mitte einer Zeile.
export async function measureBottomCover(page, { where = "" } = {}) {
  await page.evaluate(async () => {
    for (const el of document.body.querySelectorAll("*")) {
      if (el.closest('.bottom-sheet, .overlay, .toast-layer, [data-layer]')) continue;
      const s = getComputedStyle(el);
      if (!["auto", "scroll"].includes(s.overflowY) || el.scrollHeight <= el.clientHeight + 1) continue;
      el.scrollTop = el.scrollHeight;
    }
    await new Promise((done) => requestAnimationFrame(() => requestAnimationFrame(done)));
  });
  await settle(page, { where });
  return page.evaluate(() => {
    const out = [];
    const tol = 1;
    const vw = document.documentElement.clientWidth;
    const vh = window.innerHeight;
    const describe = (el) => {
      const holder = el.closest("[data-testid]");
      const name = (el.getAttribute("aria-label") || el.textContent || "").replace(/\s+/g, " ").trim();
      const cls = typeof el.className === "string" ? el.className.split(/\s+/).find((c) => /^[a-z]+(-[a-z]+)+$/.test(c)) : null;
      return `${holder ? `[data-testid="${holder.getAttribute("data-testid")}"] ` : ""}${el.tagName.toLowerCase()}${cls ? `.${cls}` : ""}${name ? ` "${name.length > 40 ? name.slice(0, 40) + "…" : name}"` : ""}`;
    };
    const fixedAncestor = (el) => {
      for (let node = el; node && node !== document.documentElement; node = node.parentElement) {
        if (getComputedStyle(node).position === "fixed") return node;
      }
      return null;
    };
    for (const el of document.querySelectorAll('button, a[href], input, select, textarea, [role="option"], [role="tab"]')) {
      if (el.closest('.bottom-sheet, .overlay, .toast-layer, [data-layer], [inert], [aria-hidden="true"]')) continue;
      if (fixedAncestor(el)) continue;
      if (!el.checkVisibility({ opacityProperty: true, visibilityProperty: true })) continue;
      // Der sichtbare Teil: im Bild und in jedem Behälter, der abschneidet.
      let r = el.getBoundingClientRect();
      let box = { left: Math.max(r.left, 0), top: Math.max(r.top, 0), right: Math.min(r.right, vw), bottom: Math.min(r.bottom, vh) };
      for (let node = el.parentElement; node && node !== document.body; node = node.parentElement) {
        const s = getComputedStyle(node);
        if (s.overflowX === "visible" && s.overflowY === "visible") continue;
        const c = node.getBoundingClientRect();
        box = { left: Math.max(box.left, c.left), top: Math.max(box.top, c.top), right: Math.min(box.right, c.right), bottom: Math.min(box.bottom, c.bottom) };
      }
      if (box.right - box.left < tol || box.bottom - box.top < tol) continue;
      const y = Math.max(box.top, box.bottom - tol - 0.5);
      for (const x of [box.left + tol + 0.5, (box.left + box.right) / 2, box.right - tol - 0.5]) {
        const hit = document.elementFromPoint(x, y);
        if (!hit || hit === el || el.contains(hit)) continue;
        const bar = fixedAncestor(hit);
        if (!bar) continue;
        const b = bar.getBoundingClientRect();
        if (b.bottom < vh - tol && b.top < vh / 2) continue;
        out.push({ inv: 5, selector: describe(el), value: `am Ende gescrollt verdeckt von ${describe(bar)}` });
        break;
      }
    }
    return out;
  });
}

/// Invariante 6 in einer offenen Ebene: scrollt ihr Körper, bleiben Kopf, Tabs und angeheftete Zeilen stehen.
/// Ist der Körper zu kurz zum Scrollen, verlängert ihn für die Messung ein leerer Block.
export async function measureLayerSticky(page, { where = "" } = {}) {
  const before = await page.evaluate(() => {
    const fixed = '.sheet-header, .sheet-pinned, [role="tablist"]';
    const layers = [...document.querySelectorAll(".bottom-sheet.active, [data-layer]")].filter((el) => el.checkVisibility());
    const marked = [];
    layers.forEach((layer, i) => {
      const body = layer.querySelector(".sheet-body");
      if (!body) return;
      const filler = document.createElement("div");
      filler.setAttribute("data-sweep-filler", "");
      filler.style.height = "2000px";
      body.append(filler);
      for (const el of layer.querySelectorAll(fixed)) {
        if (!el.checkVisibility() || body.contains(el) && !["sticky"].includes(getComputedStyle(el).position)) continue;
        const id = `${i}-${marked.length}`;
        el.setAttribute("data-sweep-fixed", id);
        const r = el.getBoundingClientRect();
        marked.push({ id, top: r.top, left: r.left });
      }
      // Alles, was in der Ebene scrollt, ans Ende: der Körper und jeder Behälter um ihn.
      for (let node = body; node && node !== layer.parentElement; node = node.parentElement) {
        const s = getComputedStyle(node);
        if (["auto", "scroll"].includes(s.overflowY)) node.scrollTop = node.scrollHeight;
      }
    });
    return marked;
  });
  await settle(page, { where: `${where}, Ebene gescrollt` });
  return page.evaluate((before) => {
    const out = [];
    for (const { id, top, left } of before) {
      const el = document.querySelector(`[data-sweep-fixed="${id}"]`);
      el.removeAttribute("data-sweep-fixed");
      const r = el.getBoundingClientRect();
      const dy = r.top - top;
      const dx = r.left - left;
      if (Math.abs(dy) > 1 || Math.abs(dx) > 1) {
        const holder = el.closest("[data-testid]");
        const what = el.getAttribute("role") ? `[role="${el.getAttribute("role")}"]` : `.${el.className.split(/\s+/)[0]}`;
        out.push({ inv: 6, selector: `${holder ? `[data-testid="${holder.getAttribute("data-testid")}"] ` : ""}${el.tagName.toLowerCase()}${what}`, value: `rückt beim Scrollen der Ebene um ${Math.round(dx)} / ${Math.round(dy)} px` });
      }
    }
    for (const filler of document.querySelectorAll("[data-sweep-filler]")) filler.remove();
    return out;
  }, before);
}

/// Invariante 15 im Browser: misst die markierten Elemente (`data-sweep-stays`, `data-sweep-under`) im jetzigen
/// Viewport. `prefix` steht vor jedem Messwert (etwa „bei offener Tastatur: “), `sameAs` ist die Klasse der
/// Schwesterleiste oder `null`.
const measureStaysInPage = ({ prefix, sameAs }) => {
  const out = [];
  const tol = 1;
  const vw = document.documentElement.clientWidth;
  const vh = window.innerHeight;
  const describe = (el) => {
    const holder = el.closest("[data-testid]");
    const name = (el.getAttribute("aria-label") || el.getAttribute("placeholder") || el.textContent || "").replace(/\s+/g, " ").trim();
    return `${holder ? `[data-testid="${holder.getAttribute("data-testid")}"] ` : ""}${el.tagName.toLowerCase()}${name ? ` "${name.length > 40 ? name.slice(0, 40) + "…" : name}"` : ""}`;
  };
  const report = (el, value) => out.push({ inv: 15, selector: describe(el), value: `${prefix}${value}` });
  const items = [...document.querySelectorAll("[data-sweep-stays]")];
  if (window.scrollY < 1) {
    report(items[0] ?? document.body, "die Seite scrollt nicht, gemessen würde nichts");
    return out;
  }
  let zone = null;
  for (const el of items) {
    const r = el.getBoundingClientRect();
    if (r.top < -tol || r.bottom > vh + tol || r.left < -tol || r.right > vw + tol) {
      report(el, `nach dem Scrollen ${Math.round(r.top)} bis ${Math.round(r.bottom)}, nicht ganz im Bild (Höhe ${vh})`);
      continue;
    }
    const hit = document.elementFromPoint((r.left + r.right) / 2, (r.top + r.bottom) / 2);
    if (hit && hit !== el && !el.contains(hit)) {
      report(el, `verdeckt von ${describe(hit)}`);
      continue;
    }
    for (let node = el.parentElement; node && node !== document.body; node = node.parentElement) {
      const position = getComputedStyle(node).position;
      if (position === "sticky" || position === "fixed") {
        zone = node;
        break;
      }
    }
  }
  for (const el of document.querySelectorAll("[data-sweep-away]")) {
    const r = el.getBoundingClientRect();
    if (r.bottom > tol && r.top < vh - tol && el.checkVisibility()) report(el, `haftet, soll wegscrollen (${Math.round(r.top)} bis ${Math.round(r.bottom)})`);
  }
  if (!zone) {
    if (out.length === 0) report(items[0], "kein haftender Behälter um die Elemente");
    return out;
  }
  const s = getComputedStyle(zone);
  // Deckkraft des Hintergrunds aus `rgb()`, `rgba()` oder `color(srgb …)` (so liefert Chromium `color-mix` in srgb);
  // `null` bei einem anderen Format, das wird gemeldet statt als deckend durchgewinkt.
  const alpha = (() => {
    const m = s.backgroundColor.match(/^rgba?\(([^)]+)\)$/) ?? s.backgroundColor.match(/^color\(srgb ([^)]+)\)$/);
    if (!m) return null;
    const parts = m[1].split(/[\s,/]+/).filter(Boolean);
    return parts.length >= 4 ? Number(parts[3]) : 1;
  })();
  const blur = (s.backdropFilter || s.webkitBackdropFilter || "none").includes("blur(");
  if (alpha === null) report(zone, `Hintergrund in unbekanntem Format (${s.backgroundColor}), Deckkraft nicht messbar`);
  else if (alpha === 0) report(zone, `kein Hintergrund (${s.backgroundColor}), die Zeilen scheinen ungedämpft durch`);
  else if (alpha < 1 && !blur) report(zone, `Hintergrund durchscheinend (${s.backgroundColor}) ohne Unschärfe, die Zeilen scheinen lesbar durch`);
  if (sameAs) {
    const probe = document.createElement("div");
    probe.className = sameAs;
    zone.parentElement.append(probe);
    const p = getComputedStyle(probe);
    const want = { background: p.backgroundColor, filter: p.backdropFilter || p.webkitBackdropFilter || "none" };
    probe.remove();
    const have = { background: s.backgroundColor, filter: s.backdropFilter || s.webkitBackdropFilter || "none" };
    if (have.background !== want.background || have.filter !== want.filter)
      report(zone, `Hintergrund ${have.background} mit backdrop-filter ${have.filter}, anders als .${sameAs} (${want.background} mit ${want.filter})`);
  }
  const z = zone.getBoundingClientRect();
  const lowest = Math.max(...items.map((el) => el.getBoundingClientRect().bottom));
  const padding = parseFloat(s.paddingBottom) || 0;
  if (z.bottom - lowest > padding + tol)
    report(zone, `Unterrand ${Math.round(z.bottom - lowest)} px unter dem untersten Element (Innenabstand ${Math.round(padding)} px), leere Fläche in der Zone`);
  const y = z.bottom + 8;
  if (y >= vh) {
    report(zone, `füllt das Bild bis ${Math.round(z.bottom)} (Höhe ${vh}), für die Liste bleibt nichts`);
    return out;
  }
  const below = document.elementFromPoint(vw / 2, y);
  if (!below || !below.closest("[data-sweep-under]")) report(zone, `8 px darunter (y ${Math.round(y)}) liegt ${below ? describe(below) : "nichts"}, keine Zeile der Liste`);
  return out;
};

/// Invariante 15: Seite ans Ende scrollen und messen, mit `stays.focus` dazu bei offener Tastatur (halber Viewport,
/// wie Invariante 7). Danach steht der Viewport wieder wie vorher.
export async function measureStays(page, state, { width, height, mobile, where }) {
  if ((await mark(state.stays.items(page), "data-sweep-stays")) === 0) throw new Error("stays.items nicht gefunden");
  if ((await mark(state.stays.under(page), "data-sweep-under")) === 0) throw new Error("stays.under nicht gefunden");
  if (state.stays.away && (await mark(state.stays.away(page), "data-sweep-away")) === 0) throw new Error("stays.away nicht gefunden");
  await scrollToEndAndRest(page, { where });
  const sameAs = state.stays.sameAs ?? null;
  const found = await page.evaluate(measureStaysInPage, { prefix: "", sameAs });
  if (mobile && state.stays.focus) {
    const field = state.stays.focus(page);
    await field.focus();
    await page.setViewportSize({ width, height: keyboardHeight(height) });
    await settle(page, { where: `${where}, offene Tastatur` });
    // Wie das Handy beim Öffnen der Tastatur: das fokussierte Feld rückt ins Bild, falls nötig.
    await field.evaluate((el) => el.scrollIntoView({ block: "nearest" }));
    await settle(page, { where: `${where}, offene Tastatur` });
    found.push(...(await page.evaluate(measureStaysInPage, { prefix: "bei offener Tastatur: ", sameAs })));
    await field.evaluate((el) => el.blur());
    await page.setViewportSize({ width, height });
    await settle(page, { where });
  }
  return found;
}

/// Invariante 9: die Lage der sichtbaren Bedienelemente und Überschriften vor einer verzögerten Antwort.
/// `holds`: weitere Elemente, die stehen bleiben müssen (der Behälter einer Liste, deren Platzhalter verschwindet).
export async function snapshotPositions(page, holds = null) {
  if (holds && (await mark(holds, "data-sweep-hold")) === 0) throw new Error("deferred.holds nicht gefunden");
  await page.evaluate(() => {
    let n = 0;
    for (const el of document.querySelectorAll("button, a[href], input, select, textarea, h1, h2, h3, [role=tab], [data-sweep-hold]")) {
      if (!el.checkVisibility({ opacityProperty: true, visibilityProperty: true })) continue;
      const r = el.getBoundingClientRect();
      if (r.width === 0 || r.height === 0) continue;
      el.setAttribute("data-sweep-y", String(r.top + window.scrollY));
      el.setAttribute("data-sweep-x", String(r.left + window.scrollX));
      n++;
    }
    return n;
  });
}

/// Invariante 9: was sich nach der Antwort verschoben hat.
export async function measureJump(page) {
  return page.evaluate(() => {
    const out = [];
    for (const el of document.querySelectorAll("[data-sweep-y]")) {
      if (!el.isConnected || !el.checkVisibility({ opacityProperty: true, visibilityProperty: true })) continue;
      const r = el.getBoundingClientRect();
      const dy = r.top + window.scrollY - Number(el.getAttribute("data-sweep-y"));
      const dx = r.left + window.scrollX - Number(el.getAttribute("data-sweep-x"));
      if (Math.abs(dy) > 1 || Math.abs(dx) > 1) {
        const holder = el.closest("[data-testid]");
        const name = (el.getAttribute("aria-label") || el.textContent || "").replace(/\s+/g, " ").trim().slice(0, 40);
        out.push({
          inv: 9,
          selector: `${holder ? `[data-testid="${holder.getAttribute("data-testid")}"] ` : ""}${el.tagName.toLowerCase()} "${name}"`,
          value: `verschoben um ${Math.round(dx)} / ${Math.round(dy)} px`,
        });
      }
    }
    return out;
  });
}

/// Fängt jede Anfrage an `/api/` ab, für die kein später registrierter Mock greift: sie antwortet mit 500, ihr Pfad
/// landet in der gelieferten Menge. Vor den Mocks aufrufen (Playwright fragt die zuletzt registrierte Route zuerst). Er hängt am
/// Kontext: Routen der Seite gehen immer vor, ein Mock am Kontext (`mockApp`, laufender Monat) käme sonst nie dran.
/// Der Sweep meldet die Menge am Ende jedes Zustands; Gate-Tests prüfen damit, dass ihre Mocks reichen (ledger-zhcmq:
/// ledger-fb961 nahm `getBudgetAccounts` aus den Mocks, nur der Sweep merkte es).
export async function collectUnmocked(page) {
  const unmocked = new Set();
  await page.context().route("**/api/**", (route) => {
    unmocked.add(new URL(route.request().url()).pathname);
    return route.fulfill({ status: 500, contentType: "application/json", body: '{"error":"nicht gemockt"}' });
  });
  return unmocked;
}

/// Ein Zustand bei einer Breite: neue Seite, Mocks, Zustand herstellen, alle Invarianten messen. Liefert die
/// Verletzungen mit Zustand und Breite. Nur für Gegenbeweise: `inject` setzt zusätzliches CSS, `prepare(page)`
/// ändert die Seite, beides bevor gemessen wird.
export async function runState(browser, baseUrl, state, width, { inject = null, prepare = null, checks = null } = {}) {
  const height = state.height ?? heightFor(width);
  const mobile = width < MOBILE_BELOW;
  const context = await browser.newContext({ viewport: { width, height }, hasTouch: mobile, isMobile: mobile });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  const found = [];
  let unmocked = new Set();
  const want = (n) => (checks ?? state.checks ?? [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17]).includes(n);
  try {
    // Was nicht gemockt ist, antwortet mit 500 und wird gemeldet: ein Fehler-Toast verfälschte die Messung.
    unmocked = await collectUnmocked(page);
    await state.mock(page);
    let release = null;
    if (state.deferred && want(9)) {
      const gate = Promise.withResolvers();
      release = gate.resolve;
      await page.route(state.deferred.api, async (route) => {
        await gate.promise;
        // `body` ist die Antwort oder `(page) => Antwort`, wenn sie von der Breite abhängt.
        const { body } = state.deferred;
        await route.fulfill({ contentType: "application/json", body: JSON.stringify(typeof body === "function" ? body(page) : body) });
      });
    }
    await page.goto(`${baseUrl}/#${state.route}`, { waitUntil: "load" });
    // Das Dokument scrollt in der App weich (`scroll-behavior: smooth` am html, styles.css). Dieses Scrollen ist keine
    // Web-Animation, `settle` sieht es nicht: unter Last maß der Sweep die Lage mitten im Scrollen (Gate-Flakes
    // regeln-panel und targets-pruefen-nicht-neu-gelesen, infrastructure-q8f3n). Ohne Animation steht nach jedem Scrollen
    // gleich das Ende da; ob und wohin die App scrollt, bleibt ihre Sache. Bewegung prüft der Sweep ohnehin nicht.
    await page.addStyleTag({ content: "html { scroll-behavior: auto !important; }" });
    await state.open(page, { width, mobile, deferred: release !== null });
    if (inject) await page.addStyleTag({ content: inject });
    if (prepare) await prepare(page);
    const where = `${state.name} @ ${width} px`;
    await settle(page, { where });

    if (release) {
      await snapshotPositions(page, state.deferred.holds?.(page));
      release();
      await state.deferred.loaded(page).waitFor();
      await settle(page, { where });
      found.push(...(await measureJump(page)));
    }

    // Ein Zustand, dessen Primärknopf fehlt, prüfte die Invarianten 5 und 7 sonst stillschweigend nicht.
    // `primary` und `reach` dürfen je Breite `null` liefern (am PC ein Popover mit Fuß, am Handy ein Sheet ohne).
    const primary = state.primary?.(page, { width, mobile });
    if (primary && (await mark(primary, "data-sweep-primary")) === 0) throw new Error("Primärknopf nicht gefunden");
    const reach = state.reach?.(page, { width, mobile });
    if (reach && (await mark(reach, "data-sweep-reach")) === 0) throw new Error("reach nicht gefunden");
    // Invariante 13 nur mit `oneRow`: eine Zeile aus weniger als zwei Elementen prüfte sie stillschweigend nicht.
    const row = state.oneRow?.(page, { width, mobile });
    if (row && (await mark(row, "data-sweep-row")) < 2) throw new Error("oneRow nennt weniger als zwei Elemente");
    found.push(...(await measure(page, { width, checks: [1, 2, 3, 4, 5, 7, 8, 10, 11, 12, 13, 17].filter(want) })));

    // Mit offener Tastatur: das Feld hat den Fokus, der Viewport halbiert sich, was `keyboard.reach` nennt,
    // bleibt ohne Scrollen sichtbar.
    if (want(7) && state.keyboard && mobile) {
      const field = state.keyboard.focus(page);
      await field.focus();
      if ((await mark(state.keyboard.reach(page), "data-sweep-keyboard")) === 0) throw new Error("keyboard.reach nicht gefunden");
      await page.setViewportSize({ width, height: keyboardHeight(height) });
      // Wie das Handy beim Öffnen der Tastatur: das fokussierte Feld rückt in seinem Scrollbereich ins Bild.
      await settle(page, { where: `${where}, offene Tastatur` });
      await field.evaluate((el) => el.scrollIntoView({ block: "nearest" }));
      await settle(page, { where: `${where}, offene Tastatur` });
      for (const v of await measure(page, { width, checks: [7], reachSelector: "[data-sweep-keyboard]" })) found.push({ ...v, value: `bei offener Tastatur: ${v.value}` });
      await page.setViewportSize({ width, height });
      await settle(page, { where });
    }

    // Sticky-Köpfe der Seite zählen nur ohne offene Ebene: mit Sheet ist die Seite dahinter gesperrt, dann
    // zählen Kopf und Tabs der Ebene. Am Ende der Seite misst Invariante 5 noch, ob eine feste Leiste unten
    // etwas verdeckt.
    if (await hasOpenLayer(page)) {
      if (want(6)) found.push(...(await measureLayerSticky(page, { where })));
    } else if (want(6) || want(5) || want(12)) {
      const sticky = await measureSticky(page, { where });
      if (want(6)) found.push(...sticky);
      if (want(5)) found.push(...(await measureBottomCover(page, { where })));
      // Invariante 12 auch am Ende gescrollt: dort kann nichts mehr unter der Leiste hervorkommen.
      if (want(12)) for (const v of await measure(page, { width, checks: [12] })) found.push({ ...v, value: `am Ende gescrollt: ${v.value}` });
    }

    // Invariante 15 nur mit `stays` und ohne offene Ebene; vor Invariante 14, die den Fokus setzt und nimmt.
    if (want(15) && state.stays) {
      if (await hasOpenLayer(page)) throw new Error("stays mit offener Ebene: die Seite dahinter scrollt nicht");
      found.push(...(await measureStays(page, state, { width, height, mobile, where })));
    }

    // Invariante 14 zuletzt, hinter Tastatur, Sticky und Invariante 12: sie setzt und nimmt den Fokus, und ein künftiger
    // Zustand könnte über `OnBlur` etwas auslösen (etwa Speichern beim Verlassen in Zuweisen), das die Messungen davor
    // verfälschte.
    if (want(14)) found.push(...(await measureInvalidEdge(page)));
    // Invariante 16 ganz am Ende: sie fokussiert Bedienelemente, ein Handler beim Fokus könnte die Seite ändern.
    if (want(16)) found.push(...(await measureFocusClip(page)));
  } finally {
    await context.close();
  }
  if (unmocked.size > 0) throw new Error(`nicht gemockt: ${[...unmocked].sort().join(", ")}`);
  return withoutExceptions(state.exceptions, width, found).map((v) => ({ state: state.name, width, ...v }));
}

/// Eine benannte Ausnahme eines Zustands gilt nur für ihre Breite, ihre Invariante und ihren Selektor.
export const withoutExceptions = (exceptions, width, found) =>
  found.filter((v) => !(exceptions ?? []).some((e) => e.width === width && e.inv === v.inv && v.selector.startsWith(e.selector)));

/// Die Zeile, mit der `sweep` einen abgebrochenen Lauf meldet: die erste Zeile der Meldung. Bei einer Zeitgrenze von
/// Playwright steht dort nur „locator.waitFor: Timeout 20000ms exceeded.“ ohne Selektor; dann kommt die erste Zeile
/// „waiting for …“ aus dem Call-Log dazu, auch aus `cause`, wenn ein Zustand die Zeitgrenze mit eigener Meldung
/// umhüllt (Review-Lauf über infrastructure-s4w7k). Playwright färbt das Call-Log mit ANSI-Codes, die fallen weg.
export const errorLine = (error) => {
  const first = String(error?.message ?? error).split("\n")[0];
  // eslint-disable-next-line no-control-regex
  const log = [error, error?.cause].map((e) => String(e?.message ?? "").replace(/\u001b\[\d+m/g, "")).join("\n");
  const waiting = /Timeout \d+ms exceeded/.test(log) ? log.match(/^\s*- (waiting for .*)$/m) : null;
  return waiting ? `${first} (${waiting[1].trim()})` : first;
};

/// Alle Zustände bei allen ihren Breiten, mit mehreren Seiten zugleich.
export async function sweep(browser, baseUrl, states, { concurrency = 4 } = {}) {
  const jobs = states.flatMap((state) => state.widths.map((width) => ({ state, width })));
  const violations = [];
  const errors = [];
  let next = 0;
  const worker = async () => {
    while (next < jobs.length) {
      const { state, width } = jobs[next++];
      try {
        violations.push(...(await runState(browser, baseUrl, state, width)));
      } catch (error) {
        errors.push(`${state.name} @ ${width}: ${errorLine(error)}`);
      }
    }
  };
  await Promise.all(Array.from({ length: concurrency }, worker));
  return { violations, errors, runs: jobs.length };
}

/// Eine Zeile je Verletzung: Zustand, Breite, Invariante, Selektor, Messwert.
export const formatViolation = (v) => `${v.state} @ ${v.width} px, ${v.rule ?? `Invariante ${v.inv}`}: ${v.selector}: ${v.value}`;
