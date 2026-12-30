// scripts/contrast-guard.test.mjs
//
// Kontrast-Wächter für design-system-dak16 (ADR 0087 Punkt 6). Liest die Farbwerte aus
// src/Client/styles.css und rechnet nach WCAG 2 (relative Leuchtdichte, (L1 + 0,05) / (L2 + 0,05)).
// Jeder `--color-*` aus `@theme` steht in genau einer Klasse (CLASSES unten), sonst ist der Lauf rot:
//   - Fläche (`--color-surface-*`): Hintergrund, gegen den alle anderen Klassen geprüft werden,
//   - Fläche nur für `text-primary` (eine Fläche, auf der nur Text in text-primary steht): mindestens 4,5:1,
//   - Text/Rolle (`--color-text-*` und die Rollenfarben): mindestens 4,5:1 gegen jede Fläche,
//   - Rand (border-strong, Rand eines Bedienelements): mindestens 3:1 gegen jede Fläche,
//   - Rückfrage (`--color-question`, Flag-Symbol und Block der offenen Frage, ADR 0087 Punkt 8): mindestens 3:1 wie ein Bedienelement,
//   - Balken im Report „Vermögen“ (`--color-wealth-*`): mindestens 3:1 gegen die Karte und die Spalte des gewählten
//     Balkens, also die Flächen, auf denen ihre Segmente stehen (WCAG 1.4.11),
//   - bewusst ausgenommen, je Token mit Grund.
// Dazu: der Text auf dem Akzent (`on-accent`, also bg-app) hat mindestens 4,5:1 auf dem Akzent, und jeder
// geprüfte Wert (auch die `:root`-Werte, auf die ein Token per `var()` zeigt) ist genau einmal deklariert.
// Eine zweite Deklaration (etwa in `@media` oder `[data-…]`) würde der Wächter sonst nicht sehen.
//
//   node --test scripts/contrast-guard.test.mjs
//
// Braucht keinen Browser und keinen Vite-Build.

import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const stylesPath = path.join(here, "..", "src", "Client", "styles.css");

const stripComments = (css) => css.replace(/\/\*[\s\S]*?\*\//g, "");

/** Alle Deklarationen `--name: wert;` aus `@theme` und `:root`, die erste zählt (weitere meldet `redeclared`). */
export function readCustomProperties(css) {
  const props = new Map();
  for (const m of stripComments(css).matchAll(/(--[a-z0-9-]+)\s*:\s*([^;{}]+);/gi)) {
    if (!props.has(m[1])) props.set(m[1], m[2].trim());
  }
  return props;
}

/** Die `--color-*`-Namen aus dem `@theme`-Block. */
export function themeColorTokens(css) {
  const body = stripComments(css).match(/@theme\b[^{]*\{([^}]*)\}/);
  if (!body) throw new Error("styles.css hat keinen @theme-Block");
  return [...body[1].matchAll(/(--color-[a-z0-9-]+)\s*:/gi)].map((m) => m[1]);
}

/** Die Kette der Namen, über die `name` per `var()` aufgelöst wird, einschließlich `name`. */
export function resolutionChain(props, name) {
  const chain = [name];
  for (;;) {
    const ref = props.get(chain.at(-1))?.match(/^var\((--[a-z0-9-]+)\)$/i);
    if (!ref || chain.includes(ref[1])) return chain;
    chain.push(ref[1]);
  }
}

/** Namen aus `names`, die in `css` mehr als einmal deklariert sind: [{ name, count }]. */
export function redeclared(css, names) {
  const counts = new Map();
  for (const m of stripComments(css).matchAll(/(?<![\w-])(--[a-z0-9-]+)\s*:/gi)) {
    counts.set(m[1], (counts.get(m[1]) ?? 0) + 1);
  }
  return [...new Set(names)].filter((n) => (counts.get(n) ?? 0) > 1).map((n) => ({ name: n, count: counts.get(n) }));
}

/**
 * Ordnet jeden Token einer Klasse zu. Eine Klasse hat `prefix` (alle Tokens mit dem Präfix außer denen in
 * `exclude`) oder `tokens` (feste Liste). Ergebnis: { byClass: Map<klasse, token[]>, unclassified: token[],
 * ambiguous: token[] }.
 */
export function classify(tokens, classes) {
  const byClass = new Map(Object.keys(classes).map((k) => [k, []]));
  const unclassified = [];
  const ambiguous = [];
  for (const t of tokens) {
    const hits = Object.entries(classes).filter(
      ([, c]) => (c.prefix && t.startsWith(c.prefix) && !(c.exclude ?? []).includes(t)) || (c.tokens && t in c.tokens)
    );
    if (hits.length === 0) unclassified.push(t);
    else if (hits.length > 1) ambiguous.push(`${t} (${hits.map(([k]) => k).join(", ")})`);
    else byClass.get(hits[0][0]).push(t);
  }
  return { byClass, unclassified, ambiguous };
}

/** Löst `var(--x)` auf, bis ein Hex-Wert dasteht. Wirft, wenn keiner herauskommt. */
export function resolveHex(props, name) {
  let value = props.get(name);
  const seen = new Set([name]);
  while (value !== undefined) {
    const hex = value.match(/^#([0-9a-f]{6})$/i);
    if (hex) return `#${hex[1].toLowerCase()}`;
    const ref = value.match(/^var\((--[a-z0-9-]+)\)$/i);
    if (!ref || seen.has(ref[1])) break;
    seen.add(ref[1]);
    value = props.get(ref[1]);
  }
  throw new Error(`${name} hat keinen sechsstelligen Hex-Wert in styles.css (gefunden: ${props.get(name)})`);
}

const channel = (c) => {
  const s = c / 255;
  return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4;
};

/** Relative Leuchtdichte nach WCAG 2. */
export function luminance(hex) {
  const n = parseInt(hex.slice(1), 16);
  const [r, g, b] = [(n >> 16) & 255, (n >> 8) & 255, n & 255].map(channel);
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

/** Kontrastverhältnis zweier Hex-Farben nach WCAG 2. */
export function contrast(a, b) {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x);
  return (hi + 0.05) / (lo + 0.05);
}

/** Alle Paare unter `min`: [{ fg, bg, ratio }]. */
export function failures(props, foregrounds, backgrounds, min) {
  const out = [];
  for (const fg of foregrounds) {
    for (const bg of backgrounds) {
      const ratio = contrast(resolveHex(props, fg), resolveHex(props, bg));
      if (ratio < min) out.push({ fg, bg, ratio: Math.round(ratio * 100) / 100 });
    }
  }
  return out;
}

// Ein `tokens`-Eintrag ist { token: Grund }. Der Grund steht nur bei den Ausnahmen in der Meldung, er hält
// aber auch fest, warum ein Token in seiner Klasse steht.
const CLASSES = {
  flaeche: { prefix: "--color-surface-", exclude: ["--color-surface-hover-strong", "--color-surface-report-outlier"] },
  flaecheTextPrimary: {
    tokens: {
      "--color-surface-hover-strong":
        "„Später“ eingerastet unter der Karte, Text darauf nur in text-primary (ledger-s2cg3); beim Hover eines Budget-Gruppenkopfs dazu der Pfeil in text-secondary (design-system-r7e1m); Zeile einer Auswahlliste unter der Maus, die ihre Textfarben umsetzt (design-system-wvcej, eigener Test unten)",
    },
  },
  textRolle: {
    prefix: "--color-text-",
    tokens: {
      "--color-accent": "Akzent: Hauptaktion und Auswahl",
      "--color-attention": "Aufmerksamkeit",
      "--color-error": "Fehler",
      "--color-success": "Erfolg",
      "--color-info": "Hinweis",
      "--color-attention-soft": "Betrag in einer gelb hinterlegten Zelle des Reports (budgeting-jjy6p)",
      "--color-success-soft": "Grün gedämpft: Geld da in der Pille Verfügbar, Eingänge im Kassenbuch (design-system-y63wj)",
    },
  },
  // budgeting-jjy6p: die gelb hinterlegte Zelle eines Ausreißers im Report trägt nur den Betrag in attention-soft.
  flaecheAusreisser: {
    tokens: { "--color-surface-report-outlier": "Ausreißer im Report, Betrag darauf nur in attention-soft (budgeting-jjy6p)" },
  },
  // design-system-y63wj: die Pille Verfügbar trägt auf ihrer Fläche nur den Betrag in genau einer Schriftfarbe.
  flaechePilleGruen: {
    tokens: { "--color-pill-success-fill": "Fläche nur für success-soft: Pille Verfügbar mit Geld da (design-system-y63wj)" },
  },
  flaechePilleRot: {
    tokens: { "--color-pill-error-fill": "Fläche nur für error: Pille Verfügbar im Minus (design-system-y63wj)" },
  },
  // budgeting-hv4t8: „Verteilen“ getönt im grünen Block trägt auf seiner Fläche nur die Schrift success-soft.
  flaecheVerteilen: {
    tokens: { "--color-distribute-fill": "Fläche nur für success-soft: Knopf „Verteilen“ getönt (budgeting-hv4t8)" },
  },
  rand: { tokens: { "--color-border-strong": "Rand eines Bedienelements (WCAG 1.4.11)" } },
  frage: { tokens: { "--color-question": "Flag-Symbol einer Rückfrage und Tönung des Blocks, nie Schrift (ledger-p2hd0)" } },
  // ledger-xk67j: Segmente der Balken und Farbfelder der Kacheln, nie Schrift.
  balkenVermoegen: { prefix: "--color-wealth-" },
  ausgenommen: {
    tokens: {
      "--color-border-default": "Trennlinie zwischen Flächen, kein Bedienelement (WCAG 1.4.11 gilt nicht)",
      "--color-border-subtle": "Trennlinie zwischen Flächen, kein Bedienelement (WCAG 1.4.11 gilt nicht)",
      "--color-on-accent": "steht nur auf dem Akzent, eigener Test unten",
      "--color-report-bar": "Balken je Monat im Sheet eines Reports, der Betrag steht als Text daneben (budgeting-rp097)",
      "--color-report-bar-running": "Balken des laufenden Monats im Sheet eines Reports, der Betrag steht als Text daneben (budgeting-rp097)",
    },
  },
};

const css = fs.readFileSync(stylesPath, "utf8");
const props = readCustomProperties(css);
const themeTokens = themeColorTokens(css);
const { byClass, unclassified, ambiguous } = classify(themeTokens, CLASSES);
const SURFACES = byClass.get("flaeche");
const show = (list) => list.map((f) => `${f.fg} auf ${f.bg}: ${f.ratio}:1`).join("\n");

test("Jeder --color-* aus @theme steht in genau einer Klasse", () => {
  assert.deepEqual(unclassified, [], `unklassifiziert (in CLASSES eintragen): ${unclassified.join(", ")}`);
  assert.deepEqual(ambiguous, [], `in mehr als einer Klasse: ${ambiguous.join(", ")}`);
  const stale = Object.values(CLASSES).flatMap((c) => Object.keys(c.tokens ?? {})).filter((t) => !themeTokens.includes(t));
  assert.deepEqual(stale, [], "in CLASSES, aber nicht in @theme");
  for (const k of ["flaeche", "flaecheTextPrimary", "flaecheAusreisser", "flaechePilleGruen", "flaechePilleRot", "flaecheVerteilen", "textRolle", "rand", "frage", "balkenVermoegen"]) assert.ok(byClass.get(k).length > 0, `Klasse ${k} ist leer`);
});

test("Jeder geprüfte Farbwert ist in styles.css genau einmal deklariert", () => {
  const checked = themeTokens.flatMap((t) => resolutionChain(props, t));
  const twice = redeclared(css, checked);
  assert.deepEqual(twice, [], twice.map((d) => `${d.name} ${d.count}-mal deklariert`).join("\n"));
});

test("Text- und Rollenfarben haben mindestens 4,5:1 gegen jede Fläche", () => {
  const bad = failures(props, byClass.get("textRolle"), SURFACES, 4.5);
  assert.deepEqual(bad, [], show(bad));
});

// design-system-r7e1m: der Gruppenkopf des Budgets hebt sich beim Hover auf surface-hover-strong, sein Pfeil bleibt
// text-secondary. Name und Summen stehen in text-primary.
test("text-primary und text-secondary haben mindestens 4,5:1 auf den Flächen nur für text-primary", () => {
  const bad = failures(props, ["--color-text-primary", "--color-text-secondary"], byClass.get("flaecheTextPrimary"), 4.5);
  assert.deepEqual(bad, [], show(bad));
});

/**
 * Die Farbwerte, wie sie in einer Zeile mit den Klassen `className` gelten: jede Klasse `[--name:wert]` (mit oder ohne
 * `hover:`) setzt eine Variable um. Ergebnis: { surface: Token der Fläche, props: Map mit den Umsetzungen }.
 */
export function rowScope(props, className) {
  const scoped = new Map(props);
  let surface = null;
  for (const c of className.split(/\s+/).map((c) => c.replace(/^hover:/, ""))) {
    const override = c.match(/^\[(--[a-z0-9-]+):(.+)\]$/i);
    if (override) scoped.set(override[1], override[2]);
    const bg = c.match(/^bg-(surface-[a-z-]+)$/);
    if (bg) surface = `--color-${bg[1]}`;
  }
  return { surface, props: scoped };
}

// design-system-wvcej: in den Auswahllisten war die Zeile unter der Maus nicht zu erkennen (surface-hover auf
// surface-elevated, 1,05:1). Auf der helleren Fläche fallen text-muted und error unter 4,5:1, deshalb setzt die Zeile
// sie um. Gelesen werden die Klassen aus Tokens.fs, dieselben, die die Zeilen tragen.
const tokensSource = fs.readFileSync(path.join(here, "..", "src", "Client", "DesignSystem", "Tokens.fs"), "utf8");
for (const [name, way] of [["inPopover", "unter der Maus"], ["markedInPopover", "per Pfeiltaste markiert"]]) {
  test(`Zeile einer Auswahlliste ${way}: hebt sich ab, jeder Text hat 4,5:1, der Rand des Kästchens 3:1`, () => {
    const className = tokensSource.match(new RegExp(`let ${name} = "([^"]+)"`))?.[1];
    assert.ok(className, `RowHover.${name} fehlt in Tokens.fs`);
    const row = rowScope(props, className);
    const step = contrast(resolveHex(row.props, row.surface), resolveHex(props, "--color-surface-elevated"));
    assert.ok(step >= 1.2, `${row.surface} auf surface-elevated: ${step.toFixed(2)}:1`);
    const bad = [
      ...failures(row.props, byClass.get("textRolle"), [row.surface], 4.5),
      ...failures(row.props, ["--border-strong"], [row.surface], 3),
    ];
    assert.deepEqual(bad, [], show(bad));
  });
}

test("Gegenprobe: ohne Umsetzung fallen text-muted, error und border-strong auf surface-hover-strong durch, surface-hover hebt sich nicht ab", () => {
  const row = rowScope(props, "hover:bg-surface-hover-strong");
  assert.deepEqual(failures(row.props, byClass.get("textRolle"), [row.surface], 4.5).map((f) => f.fg).sort(), ["--color-error", "--color-text-muted"]);
  assert.equal(failures(row.props, ["--border-strong"], [row.surface], 3).length, 1);
  const before = rowScope(props, "hover:bg-surface-hover");
  assert.ok(contrast(resolveHex(props, before.surface), resolveHex(props, "--color-surface-elevated")) < 1.2);
});

test("attention-soft hat mindestens 4,5:1 auf der Zelle eines Ausreißers", () => {
  const bad = failures(props, ["--color-attention-soft"], byClass.get("flaecheAusreisser"), 4.5);
  assert.deepEqual(bad, [], show(bad));
});

test("success-soft hat mindestens 4,5:1 auf der Fläche der Pille mit Geld da", () => {
  const bad = failures(props, ["--color-success-soft"], byClass.get("flaechePilleGruen"), 4.5);
  assert.deepEqual(bad, [], show(bad));
});

test("success-soft hat mindestens 4,5:1 auf der Fläche von „Verteilen“", () => {
  const bad = failures(props, ["--color-success-soft"], byClass.get("flaecheVerteilen"), 4.5);
  assert.deepEqual(bad, [], show(bad));
});

test("error hat mindestens 4,5:1 auf der Fläche der Pille im Minus", () => {
  const bad = failures(props, ["--color-error"], byClass.get("flaechePilleRot"), 4.5);
  assert.deepEqual(bad, [], show(bad));
});

test("Ränder von Bedienelementen haben mindestens 3:1 gegen jede Fläche", () => {
  const bad = failures(props, byClass.get("rand"), SURFACES, 3);
  assert.deepEqual(bad, [], show(bad));
});

test("Der Text auf dem Akzent (on-accent = bg-app) hat mindestens 4,5:1", () => {
  assert.equal(resolveHex(props, "--color-on-accent"), resolveHex(props, "--bg-app"), "on-accent ist bg-app");
  const bad = failures(props, ["--color-on-accent"], ["--color-accent"], 4.5);
  assert.deepEqual(bad, [], show(bad));
});

test("Text auf dem Grün (on-accent) hat mindestens 4,5:1", () => {
  const bad = failures(props, ["--color-on-accent"], ["--color-success"], 4.5);
  assert.deepEqual(bad, [], show(bad));
});

test("Die Farbe einer Rückfrage hat im Flag-Symbol mindestens 3:1 gegen jede Fläche", () => {
  const bad = failures(props, byClass.get("frage"), SURFACES, 3);
  assert.deepEqual(bad, [], show(bad));
});

test("Die Balken des Reports „Vermögen“ haben mindestens 3:1 gegen die Karte und die Spalte des gewählten Balkens", () => {
  const bad = failures(props, byClass.get("balkenVermoegen"), ["--color-surface-card", "--color-surface-elevated"], 3);
  assert.deepEqual(bad, [], show(bad));
});

/** `color` mit Deckkraft `alpha` auf `base`, als Hex. */
const tinted = (color, base, alpha) => {
  const channels = (hex) => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16));
  const [f, b] = [channels(color), channels(base)];
  return "#" + f.map((v, i) => Math.round(v * alpha + b[i] * (1 - alpha)).toString(16).padStart(2, "0")).join("");
};

test("Das Badge der Hinweisleiste im Detail hat rot und gelb mindestens 4,5:1, am Handy und am PC", () => {
  const source = fs.readFileSync(path.join(here, "..", "src", "Client", "DesignSystem", "Detail.fs"), "utf8");
  const badges = fs.readFileSync(path.join(here, "..", "src", "Client", "DesignSystem", "Badge.fs"), "utf8");
  for (const [tone, variant, token] of [["NoticeRed", "Error", "error"], ["NoticeYellow", "Warning", "attention"]]) {
    const line = source.match(new RegExp(`\\| ${tone} -> "bg-${token}/\\[([\\d.]+)\\]", Badge\\.${variant}, (None|Some "bg-transparent!")`));
    const fill = badges.match(new RegExp(`\\| ${variant} -> "bg-${token}/(\\d+) text-${token} `));
    assert.ok(line && fill, `${tone}: Klassen nicht gefunden`);
    const color = resolveHex(props, `--color-${token}`);
    for (const surface of ["--color-surface-elevated", "--color-surface-card"]) {
      const notice = tinted(color, resolveHex(props, surface), Number(line[1]));
      const filled = tinted(color, notice, Number(fill[1]) / 100);
      const ratio = contrast(color, line[2] === "None" ? filled : notice);
      assert.ok(ratio >= 4.5, `${tone} auf ${surface}: ${ratio.toFixed(2)}`);
      // Gegenprobe: mit Füllung fiele Rot im Sheet durch.
      if (tone === "NoticeRed" && surface === "--color-surface-elevated") assert.ok(contrast(color, filled) < 4.5, "Gegenprobe");
    }
  }
});

// Gegenprobe: der Wächter rechnet richtig und meldet einen zu dunklen Wert.
test("Gegenprobe: border-strong als Textfarbe fällt auf bg-hover unter 4,5:1 und wird gemeldet", () => {
  const probe = new Map(props);
  probe.set("--color-probe", "#6a6c86");
  const bad = failures(probe, ["--color-probe"], ["--bg-hover"], 4.5);
  assert.equal(bad.length, 1, "der zu dunkle Wert muss gemeldet werden");
  assert.ok(bad[0].ratio < 4.5 && bad[0].ratio > 3, `Verhältnis ${bad[0].ratio}`);
});

// Gegenprobe zur Pille: text-muted fällt auf der grünen Pillen-Fläche unter 4,5:1. Deshalb steht die Fläche nicht
// unter dem Präfix surface- und trägt nur success-soft (design-system-y63wj).
test("Gegenprobe: text-muted auf der grünen Pillen-Fläche fällt unter 4,5:1 und wird gemeldet", () => {
  const bad = failures(props, ["--color-text-muted"], ["--color-pill-success-fill"], 4.5);
  assert.equal(bad.length, 1, "text-muted auf der Pillen-Fläche muss gemeldet werden");
});

test("Gegenprobe: bekannte Verhältnisse nach WCAG 2", () => {
  assert.equal(Math.round(contrast("#ffffff", "#000000") * 100) / 100, 21);
  // Weiß auf dem alten neon-orange (#ff6b2c): 2,84:1 laut Recherche farbschema-neon-dark-2026-11-07.
  assert.equal(Math.round(contrast("#ffffff", "#ff6b2c") * 100) / 100, 2.84);
  assert.throws(() => resolveHex(new Map([["--x", "var(--y)"]]), "--x"), /keinen sechsstelligen Hex-Wert/);
});

test("Gegenprobe: ein neuer Token ohne Klasse und eine zweite Deklaration in @media werden gefunden", () => {
  const probe = [
    "@theme { --color-surface-card: var(--bg-card); --color-text-muted: var(--text-muted); --color-probe: #ff6b2c; }",
    "/* --text-muted: #000; zählt nicht */",
    ":root { --bg-card: #111128; --text-muted: #8787a5; }",
    "@media (min-width: 1px) { :root { --text-muted: #555; } }",
  ].join("\n");
  assert.deepEqual(classify(themeColorTokens(probe), CLASSES).unclassified, ["--color-probe"]);
  const p = readCustomProperties(probe);
  assert.deepEqual(resolutionChain(p, "--color-text-muted"), ["--color-text-muted", "--text-muted"]);
  assert.deepEqual(redeclared(probe, themeColorTokens(probe).flatMap((t) => resolutionChain(p, t))), [
    { name: "--text-muted", count: 2 },
  ]);
});
