// infrastructure-xwkss: Vergleich Skizze gegen BB per Skript.
//
// Aufruf: npm run skizze:vergleich -- <task-id> [<ansicht>]
//
// Je Ansicht der Skizze (design/skizzen/<task-id>/<ansicht>.html) rendert das Skript die Skizze und den BB-Zustand
// aus design/skizzen/<task-id>/vergleich.mjs im Browser, an jeder Breite aus BREITEN, und vergleicht je
// `data-testid` die Klassenliste, die berechneten Stile und die Sichtbarkeit. Texte und Anzahlen vergleicht es nicht.
//
// vergleich.mjs exportiert als default ein Objekt Ansicht → Zustand. Ein Zustand ist entweder
//   - ein BB-Zustand im Format von scripts/layout-states.mjs: `route`, `mock(page)`, `open(page, { width, mobile })`
//     (etwa `stateNamed("budget")` aus layout-states.mjs, auch mit eigenen Feldern darüber), oder
//   - eine Testseite: `seite` (Pfad relativ zu vergleich.mjs), optional `open(page, …)`.
// Optional für beide: `wurzel` (CSS-Selektor, unter dem in BB gemessen wird, ohne Angabe `body`; die Skizze wird
// ganz gemessen) und `ausnahmen` ({ "<data-testid>": { hoehe: "Grund" } }: die Höhe hängt vom Inhalt ab).
// Die Datei zählt nicht zu MAX_LAYOUT_STATES und läuft nicht im Sweep.
//
// Exit 0 ohne Unterschiede, 1 mit Unterschieden, 2, wenn das Skript nicht urteilen kann (Skizze, vergleich.mjs oder
// Testseite fehlt, vergleich.mjs ungültig, Frontend oder Browser startet nicht, Zustand lässt sich nicht herstellen).
// BB-Zustände laufen gegen das gebaute Bundle (BB_GUARD_DIST oder ein eigener vite build), die API ist gemockt.

import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, "..");
const DEFAULT_SKIZZEN_DIR = path.join(repoRoot, "design", "skizzen");

/// Die Breiten aus .claude/rules/skizze-abgleich.md (Wächter in skizze-vergleich.test.mjs).
export const BREITEN = [390, 412, 768, 900, 1023, 1024, 1280, 1439, 1440];

/// Die verglichenen Stile mit ihrem Namen in der Ausgabe.
export const EIGENSCHAFTEN = {
  fontFamily: "Schriftfamilie",
  fontSize: "Schriftgröße",
  fontWeight: "Gewicht",
  color: "Farbe",
  height: "Höhe",
  padding: "Innenabstand",
  border: "Rand",
  borderRadius: "Radius",
  background: "Hintergrund",
  behind: "Fläche dahinter",
};

/// Was `ausnahmen` ausnehmen darf: nur die Höhe (Breiten misst das Skript nicht).
const AUSNAHME_EIGENSCHAFT = { hoehe: "height" };

// ============================================================
// Reine Logik
// ============================================================

const groupByTestid = (list) => {
  const groups = new Map();
  for (const m of list) {
    if (!groups.has(m.testid)) groups.set(m.testid, []);
    groups.get(m.testid).push(m);
  }
  return groups;
};

/**
 * Vergleicht die Messungen einer Ansicht an einer Breite. `skizze` und `bb` sind Listen von
 * `{ testid, tag, classes, visible, style }` in Dokumentreihenfolge. Mehrfache `data-testid` werden paarweise bis
 * zur kleineren Anzahl verglichen (`index` ab 1, sonst `null`). Trägt die Skizze eine `data-testid` sichtbar und
 * unsichtbar (PC- und Handy-Fassung in einer Datei), zählen dort nur die sichtbaren, in BB genauso; ist sie an dieser Breite nirgends
 * sichtbar, darf sie in BB fehlen (ledger-p2hd0). Gibt die Unterschiede zurück:
 * `art` ist `klassen`, `stil`, `sichtbar`, `nur-skizze` oder `nur-bb`.
 */
export function compareMeasurements(skizze, bb, { ausnahmen = {} } = {}) {
  const s = groupByTestid(skizze);
  const b = groupByTestid(bb);
  const diffs = [];
  for (const testid of new Set([...s.keys(), ...b.keys()])) {
    const all = s.get(testid) ?? [];
    const shown = all.filter((m) => m.visible);
    const ss = shown.length > 0 ? shown : all;
    const allBb = b.get(testid) ?? [];
    const shownBb = allBb.filter((m) => m.visible);
    const bs = shownBb.length > 0 ? shownBb : allBb;
    if (bs.length === 0) {
      if (shown.length === 0) continue;
      diffs.push({ testid, index: null, tag: { skizze: ss[0].tag, bb: null }, art: "nur-skizze" });
      continue;
    }
    if (ss.length === 0) {
      diffs.push({ testid, index: null, tag: { skizze: null, bb: bs[0].tag }, art: "nur-bb" });
      continue;
    }
    const mehrfach = ss.length > 1 || bs.length > 1;
    const ausgenommen = new Set(Object.keys(ausnahmen[testid] ?? {}).map((k) => AUSNAHME_EIGENSCHAFT[k]));
    for (let i = 0; i < Math.min(ss.length, bs.length); i++) {
      const a = ss[i];
      const c = bs[i];
      const base = { testid, index: mehrfach ? i + 1 : null, tag: { skizze: a.tag, bb: c.tag } };
      const nurSkizze = a.classes.filter((k) => !c.classes.includes(k));
      const nurBb = c.classes.filter((k) => !a.classes.includes(k));
      if (nurSkizze.length > 0 || nurBb.length > 0) diffs.push({ ...base, art: "klassen", nurSkizze, nurBb });
      if (a.visible !== c.visible) {
        diffs.push({ ...base, art: "sichtbar", skizze: a.visible, bb: c.visible });
        continue;
      }
      if (!a.visible) continue;
      for (const eigenschaft of Object.keys(EIGENSCHAFTEN)) {
        if (ausgenommen.has(eigenschaft)) continue;
        if (a.style[eigenschaft] !== c.style[eigenschaft]) {
          diffs.push({ ...base, art: "stil", eigenschaft, skizze: a.style[eigenschaft], bb: c.style[eigenschaft] });
        }
      }
    }
  }
  return diffs;
}

const janein = (v) => (v ? "ja" : "nein");

/** Eine Zeile je Unterschied: Ansicht, Breite, data-testid (mit Nummer), Tag des gemessenen Elements, Werte. */
export function formatDifference(d) {
  const tags = [d.tag.skizze, d.tag.bb].filter(Boolean);
  const tag = tags.length === 2 && tags[0] !== tags[1] ? `Skizze ${tags[0]}, BB ${tags[1]}` : tags[0];
  const head = `${d.ansicht} @ ${d.breite} px, [data-testid="${d.testid}"]${d.index ? ` #${d.index}` : ""} (${tag})`;
  switch (d.art) {
    case "nur-skizze":
      return `${head}: nur in der Skizze`;
    case "nur-bb":
      return `${head}: nur in BB`;
    case "sichtbar":
      return `${head}: sichtbar: Skizze ${janein(d.skizze)}, BB ${janein(d.bb)}`;
    case "klassen": {
      const parts = [];
      if (d.nurSkizze.length) parts.push(`nur in der Skizze: ${d.nurSkizze.join(" ")}`);
      if (d.nurBb.length) parts.push(`nur in BB: ${d.nurBb.join(" ")}`);
      return `${head}: Klassen ${parts.join("; ")}`;
    }
    default:
      return `${head}: ${EIGENSCHAFTEN[d.eigenschaft]}: Skizze ${d.skizze}, BB ${d.bb}`;
  }
}

/** Prüft den default-Export von vergleich.mjs. Gibt die Fehler als Sätze zurück (leer: in Ordnung). */
export function validateAnsichten(ansichten) {
  if (!ansichten || typeof ansichten !== "object") return ["vergleich.mjs exportiert kein Objekt als default (Ansicht → Zustand)"];
  const errors = [];
  for (const [name, z] of Object.entries(ansichten)) {
    const hasRoute = z?.route !== undefined;
    const hasSeite = z?.seite !== undefined;
    if (hasRoute === hasSeite) {
      errors.push(`${name}: genau eins von route (BB-Zustand) und seite (Testseite)`);
      continue;
    }
    if (hasRoute) {
      if (typeof z.mock !== "function") errors.push(`${name}: mock(page) fehlt`);
      if (typeof z.open !== "function") errors.push(`${name}: open(page, …) fehlt`);
      if (typeof z.route !== "string" || !z.route.startsWith("/")) errors.push(`${name}: route beginnt mit /`);
    } else if (typeof z.seite !== "string" || z.seite.trim() === "") {
      errors.push(`${name}: seite ist ein Pfad relativ zu vergleich.mjs`);
    }
    if (z.wurzel !== undefined && (typeof z.wurzel !== "string" || z.wurzel.trim() === "")) errors.push(`${name}: wurzel ist ein CSS-Selektor`);
    for (const [testid, a] of Object.entries(z.ausnahmen ?? {})) {
      for (const [key, grund] of Object.entries(a ?? {})) {
        if (!Object.hasOwn(AUSNAHME_EIGENSCHAFT, key)) errors.push(`${name}: Ausnahme für ${testid}: nur hoehe lässt sich ausnehmen, nicht ${key}`);
        else if (typeof grund !== "string" || grund.trim() === "") errors.push(`${name}: Ausnahme für ${testid} braucht einen Grund (hoehe: "…")`);
      }
    }
  }
  return errors;
}

/** Argumente: `<task-id> [<ansicht>] [--skizzen <verzeichnis>]` (das `--` von npm fällt weg). */
export function parseArgs(argv) {
  const args = argv.filter((a) => a !== "--");
  const i = args.indexOf("--skizzen");
  const skizzenDir = i >= 0 && args[i + 1] ? path.resolve(args[i + 1]) : undefined;
  const positional = i >= 0 ? args.filter((_, j) => j !== i && j !== i + 1) : args;
  const [taskId, ansicht] = positional;
  return { taskId, ansicht: ansicht?.replace(/\.html$/, ""), skizzenDir };
}

// ============================================================
// Messung im Browser
// ============================================================

/**
 * Ob eine Fläche durchsichtig ist (berechnete `background-color` und `background-image`). Läuft in der Seite
 * (`measureInPage` bekommt den Quelltext) und ist deshalb rein, ohne Bezug auf den Rest des Moduls.
 */
export function isTransparent(backgroundColor, backgroundImage) {
  if (backgroundImage !== "none") return false;
  if (backgroundColor === "transparent") return true;
  // Alpha steht nur in rgba(…, a) oder in der Schreibweise mit „/ a“; rgb(255, 0, 0) ist deckend.
  const alpha = /^rgba\(.*,\s*([\d.]+%?)\s*\)$/.exec(backgroundColor) ?? /\/\s*([\d.]+%?)\s*\)$/.exec(backgroundColor);
  return alpha !== null && parseFloat(alpha[1]) === 0;
}

/// Läuft in der Seite: misst jedes Element mit `data-testid` unter `wurzel` (die Wurzel selbst eingeschlossen).
/// `isTransparent` kommt als Funktion mit, weil die Seite das Modul nicht kennt.
function measureInPage(wurzel, isTransparent) {
  const root = document.querySelector(wurzel);
  if (!root) return { fehler: `Wurzel ${wurzel} nicht gefunden` };
  const els = [...(root.matches("[data-testid]") ? [root] : []), ...root.querySelectorAll("[data-testid]")];
  const transparent = (s) => isTransparent(s.backgroundColor, s.backgroundImage);
  const surface = (s) => (s.backgroundImage === "none" ? s.backgroundColor : `${s.backgroundColor} ${s.backgroundImage}`);
  const behind = (el) => {
    for (let n = el.parentElement; n; n = n.parentElement) {
      const s = getComputedStyle(n);
      if (!transparent(s)) return surface(s);
    }
    return "keine";
  };
  const side = (s, k) => {
    const w = s[`border${k}Width`];
    const style = s[`border${k}Style`];
    return parseFloat(w) === 0 || style === "none" ? "none" : `${w} ${style} ${s[`border${k}Color`]}`;
  };
  return els.map((el) => {
    const s = getComputedStyle(el);
    const r = el.getBoundingClientRect();
    return {
      testid: el.getAttribute("data-testid"),
      tag: el.tagName.toLowerCase(),
      classes: [...el.classList],
      visible: el.checkVisibility({ visibilityProperty: true }) && r.width > 0 && r.height > 0,
      style: {
        fontFamily: s.fontFamily,
        fontSize: s.fontSize,
        fontWeight: s.fontWeight,
        color: s.color,
        height: `${Math.round(r.height * 10) / 10}px`,
        padding: `${s.paddingTop} ${s.paddingRight} ${s.paddingBottom} ${s.paddingLeft}`,
        border: ["Top", "Right", "Bottom", "Left"].map((k) => side(s, k)).join(" | "),
        borderRadius: `${s.borderTopLeftRadius} ${s.borderTopRightRadius} ${s.borderBottomRightRadius} ${s.borderBottomLeftRadius}`,
        background: surface(s),
        behind: behind(el),
      },
    };
  });
}

/// Öffnet eine Seite an einer Breite (Viewport wie im Sweep), stellt den Zustand her und misst.
async function renderAndMeasure(browser, breite, { goto, prepare, wurzel = "body", where }) {
  const { heightFor, MOBILE_BELOW, settle } = await import("./layout-invariants.mjs");
  const mobile = breite < MOBILE_BELOW;
  const context = await browser.newContext({ viewport: { width: breite, height: heightFor(breite) }, hasTouch: mobile, isMobile: mobile });
  try {
    const page = await context.newPage();
    page.setDefaultTimeout(20000);
    await goto(page);
    await page.addStyleTag({ content: "html { scroll-behavior: auto !important; }" });
    if (prepare) await prepare(page, { width: breite, mobile });
    await page.evaluate(() => document.fonts.ready);
    await settle(page, { where });
    // Als Ausdruck, damit `isTransparent` aus diesem Modul mitkommt (derselbe Code, den skizze-vergleich.test.mjs prüft).
    const result = await page.evaluate(`(${measureInPage})(${JSON.stringify(wurzel)}, ${isTransparent})`);
    if (result.fehler) throw new Error(`${where}: ${result.fehler}`);
    return result;
  } finally {
    await context.close();
  }
}

/// Lädt einen BB-Zustand wie der Sweep (runState in layout-invariants.mjs): was nicht gemockt ist, antwortet mit 500.
const bbGoto = (baseUrl, zustand) => async (page) => {
  await page.route("**/api/**", (route) => route.fulfill({ status: 500, contentType: "application/json", body: '{"error":"im Vergleich nicht gemockt"}' }));
  await zustand.mock(page);
  await page.goto(`${baseUrl}/#${zustand.route}`, { waitUntil: "load" });
};

const fileGoto = (file) => (page) => page.goto(pathToFileURL(file).href, { waitUntil: "load" });

// ============================================================
// Lauf
// ============================================================

class KannNichtUrteilen extends Error {}

/// Die Ansichten des Laufs mit Skizze und Zustand. Wirft KannNichtUrteilen mit allen fehlenden Pfaden.
async function resolveAnsichten({ taskId, ansicht, skizzenDir }) {
  const dir = path.join(skizzenDir, taskId);
  const vergleichPath = path.join(dir, "vergleich.mjs");
  const problems = [];
  if (ansicht && !fs.existsSync(path.join(dir, `${ansicht}.html`))) problems.push(`Skizze fehlt: ${path.join(dir, `${ansicht}.html`)}`);
  if (!ansicht && !fs.existsSync(dir)) problems.push(`Skizze fehlt: ${dir}`);
  if (fs.existsSync(dir) && !fs.existsSync(vergleichPath)) problems.push(`vergleich.mjs fehlt: ${vergleichPath}`);
  if (problems.length) throw new KannNichtUrteilen(problems.join("\n"));

  let ansichten;
  try {
    ansichten = (await import(pathToFileURL(vergleichPath).href)).default;
  } catch (err) {
    throw new KannNichtUrteilen(`vergleich.mjs lässt sich nicht laden (${vergleichPath}): ${err.message}`);
  }
  const invalid = validateAnsichten(ansichten);
  if (invalid.length) throw new KannNichtUrteilen(invalid.join("\n"));

  // Eine Testseite im Verzeichnis der Skizze ist selbst keine Ansicht.
  const testseiten = new Set(Object.values(ansichten).filter((z) => z.seite).map((z) => path.resolve(dir, z.seite)));
  const skizzen = fs
    .readdirSync(dir)
    .filter((f) => f.endsWith(".html") && !testseiten.has(path.join(dir, f)))
    .map((f) => f.replace(/\.html$/, ""));
  const names = ansicht ? [ansicht] : [...new Set([...skizzen, ...Object.keys(ansichten)])].sort();
  for (const name of names) {
    const zustand = ansichten[name];
    if (!zustand) problems.push(`${name}: kein Zustand in vergleich.mjs (${vergleichPath})`);
    else if (!skizzen.includes(name)) problems.push(`Skizze fehlt: ${path.join(dir, `${name}.html`)}`);
    else if (zustand.seite && !fs.existsSync(path.resolve(dir, zustand.seite))) problems.push(`Testseite fehlt: ${path.resolve(dir, zustand.seite)}`);
  }
  if (problems.length) throw new KannNichtUrteilen(problems.join("\n"));
  return names.map((name) => ({ name, skizze: path.join(dir, `${name}.html`), zustand: ansichten[name], dir }));
}

/**
 * Der ganze Vergleich. Gibt `{ code, differences, lines }` zurück; `log` und `error` bekommen die Ausgabe zeilenweise.
 * Mit `browser` nutzt der Lauf diesen Browser (Test), sonst startet er Chromium selbst.
 */
export async function runVergleich({ taskId, ansicht, skizzenDir = DEFAULT_SKIZZEN_DIR, browser = null, log = console.log, error = console.error }) {
  let frontend = null;
  let frontendPort = null;
  let ownBrowser = null;
  let ownDist = null;
  const stopServer = async () => {
    if (!frontend) return;
    const { stopServer: stop } = await import("./screenshot-route.mjs");
    await stop(frontend, frontendPort);
  };
  try {
    const ansichten = await resolveAnsichten({ taskId, ansicht, skizzenDir });

    try {
      const { writeSkizzeCss } = await import("./skizze.mjs");
      await writeSkizzeCss();
    } catch (err) {
      throw new KannNichtUrteilen(`Skizzen-CSS lässt sich nicht bauen: ${err.message}`);
    }

    // BB läuft wie im Sweep aus dem gebauten Bundle (statisch, ohne Backend; die API ist gemockt). Ist BB_GUARD_DIST
    // gesetzt, nimmt der Lauf dieses Bundle, sonst baut er eins in ein temporäres Verzeichnis. Der Vite-Dev-Server
    // mit Fable lud die erste Seite nicht innerhalb der 20 s je Zustand.
    let baseUrl = null;
    if (ansichten.some((a) => a.zustand.route)) {
      try {
        const { assertPrebuiltDist, buildClient } = await import("./run-guards.mjs");
        const { getFreePort, startStaticFrontend } = await import("./screenshot-route.mjs");
        let dist = process.env.BB_GUARD_DIST;
        if (dist) assertPrebuiltDist(dist);
        else {
          dist = ownDist = fs.mkdtempSync(path.join(os.tmpdir(), "bb-skizze-vergleich-"));
          log("Baue BB (vite build) …");
          buildClient(dist);
        }
        frontendPort = await getFreePort();
        frontend = await startStaticFrontend(dist, frontendPort);
        baseUrl = `http://127.0.0.1:${frontendPort}`;
      } catch (err) {
        throw new KannNichtUrteilen(`Frontend startet nicht: ${err.message}`);
      }
    }

    if (!browser) {
      try {
        const { chromium } = await import("playwright");
        ownBrowser = await chromium.launch();
        browser = ownBrowser;
      } catch (err) {
        throw new KannNichtUrteilen(`Browser startet nicht: ${err.message}`);
      }
    }

    const differences = [];
    for (const a of ansichten) {
      const { zustand } = a;
      const bbTarget = zustand.route
        ? { goto: bbGoto(baseUrl, zustand), prepare: zustand.open, wurzel: zustand.wurzel }
        : { goto: fileGoto(path.resolve(a.dir, zustand.seite)), prepare: zustand.open, wurzel: zustand.wurzel };
      for (const breite of BREITEN) {
        let skizze;
        let bb;
        try {
          [skizze, bb] = await Promise.all([
            renderAndMeasure(browser, breite, { goto: fileGoto(a.skizze), where: `Skizze ${a.name} @ ${breite} px` }),
            renderAndMeasure(browser, breite, { ...bbTarget, where: `BB ${a.name} @ ${breite} px` }),
          ]);
        } catch (err) {
          throw new KannNichtUrteilen(`Zustand lässt sich nicht herstellen: ${err.message}`);
        }
        for (const d of compareMeasurements(skizze, bb, { ausnahmen: zustand.ausnahmen })) {
          differences.push({ ansicht: a.name, breite, ...d });
        }
      }
    }

    const lines = differences.map(formatDifference);
    for (const line of lines) log(line);
    const namen = ansichten.map((a) => a.name).join(", ");
    log(
      differences.length
        ? `${differences.length} Unterschiede (Ansichten: ${namen}; ${BREITEN.length} Breiten).`
        : `Keine Unterschiede (Ansichten: ${namen}; Breiten ${BREITEN.join(", ")} px).`
    );
    return { code: differences.length ? 1 : 0, differences, lines };
  } catch (err) {
    if (!(err instanceof KannNichtUrteilen)) throw err;
    error(err.message);
    return { code: 2, differences: [], lines: [] };
  } finally {
    if (ownBrowser) await ownBrowser.close();
    await stopServer();
    if (ownDist) fs.rmSync(ownDist, { recursive: true, force: true });
  }
}

async function main(argv) {
  const { taskId, ansicht, skizzenDir } = parseArgs(argv);
  if (!taskId) {
    console.error("Aufruf: npm run skizze:vergleich -- <task-id> [<ansicht>] [--skizzen <verzeichnis>]");
    return 2;
  }
  const { code } = await runVergleich({ taskId, ansicht, ...(skizzenDir ? { skizzenDir } : {}) });
  return code;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  main(process.argv.slice(2)).then(
    (code) => process.exit(code),
    (err) => {
      console.error(err.stack ?? err.message);
      process.exit(2);
    }
  );
}
