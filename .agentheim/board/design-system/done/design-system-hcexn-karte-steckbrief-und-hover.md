---
id: design-system-hcexn
title: "DS-Varianten für Steckbriefe: Karte mit Kachel, Sammeltopf mit gemeinsamem Betrag, Hover „anheben“ für Karten am PC als Regel in §6, Demo auf /styleguide"
status: done
type: feature
context: design-system
created: 2026-12-15
completed:
depends_on: [design-system-001-styleguide]
blocks: [factsheets-rxszj]
tags: [steckbrief, design-system, karte, hover, motion]
related_adrs: [0116, 0087]
related_research: []
prior_art: []
---

## Why
Die freigegebene Skizze der Steckbriefe (factsheets-mww7f) braucht eine Karte, die es in BB nicht gibt: Kachel mit
Anfangsbuchstabe, Anbieter, Kategorie, Betrag und Termin. Dazu den Sammeltopf, der den Betrag einer Kategorie einmal für
mehrere Steckbriefe zeigt. Roman wünscht für Karten am PC einen Hover-Effekt (2026-12-15, in der Skizze auf
„anheben“ gestellt). Kein vorhandener Baustein sieht gleich aus (CLAUDE.md „Skizzen“), deshalb neue DS-Varianten.

## What
Vorlage: Skizze https://claude.ai/artifact/6i7bi28thGbaACxkyKgtCW, Dateien unter
`/private/tmp/claude-501/s/523154514984/scratchpad/skizze-steckbriefe/project/` (`Main.dc.html`, `Handy.dc.html`),
Screenshots unter `/private/tmp/claude-501/s/523154514984/scratchpad/skizze-steckbriefe/screenshots/`
(`Main.png`, `Main-steckbrief-gewaehlt.png`, `Handy.png`). Neu rendern:
`node /private/tmp/claude-501/s/523154514984/scratchpad/render-dc.mjs <project> <ausgabe>`.

Alle Werte über Tokens aus dem Styleguide, keine Hex-Werte (guard:tokens). Wo die Skizze einen Wert nennt, den es als
Token nicht gibt, steht die Entscheidung im Outcome.

- **`Card.factsheet`** (Karte eines Steckbriefs, ein `button`):
  - Zeile 1: Kachel 40 px mit Radius 10 und dem Anfangsbuchstaben des Anbieters (Space Grotesk halbfett, Fläche wie
    `bg-hover`), daneben Anbieter halbfett mit Ellipse und darunter „<Kategorie> · <Art>“ in `text-secondary` 12 px,
    rechts Betrag Mono halbfett und darunter der Rhythmus („im Monat“, „im Jahr“) in 12 px.
  - Zeile 2: Plakette für den Zustand (läuft grau, gekündigt in `warning`-Tönung, beendet grau) und der Termin in 12 px.
    Liegt der Termin in den nächsten 30 Tagen, steht er in `warning` mit „in N Tagen“.
  - Ohne Target: rechts kein Betrag.
  - Gewählt: Rand im Akzent, Fläche wie die gewählte Zeile im Kassenbuch.
  - Am Handy dieselbe Karte, volle Breite, Trefferfläche ganze Karte.
- **`Card.factsheetGroup`** (Sammeltopf): gestrichelter Rand `border-strong`, Kopf mit Kategorie halbfett,
  „<Gruppe> · N Steckbriefe“, rechts Betrag einmal mit „<Rhythmus>, gemeinsam“. Darin die Karten ohne eigenen Betrag:
  Zeile 1 Kachel 36 px, Anbieter und „läuft auf <Person>“, Zeile 2 Plakette und Termin. Am PC zwei Spalten, am Handy
  untereinander als kompakte Zeile (Kachel 32 px, Anbieter, „<Person> · <Termin>“).
- **Hover für Karten am PC**: nur mit Maus (`@media (hover: hover)`), die Karte hebt sich um 3 px und bekommt einen
  Schatten, Übergang `Transitions.fast` (150 ms, `ease-out`). Beim Klick sinkt sie kurz ein. Mit
  `prefers-reduced-motion: reduce` keine Bewegung, nur der Schatten. Am Handy kein Hover.
- **Styleguide:** §6 bekommt die Regel „Karten heben sich beim Hover“ (Wann, Wann nicht, Quelle: Roman 2026-12-15,
  diese Task). Das Komponenten-Inventar nennt beide Varianten. `/styleguide` zeigt beide mit ausgedachten Daten:
  Karte mit Termin bald, gekündigt, ohne Target, gewählt, Sammeltopf mit zwei Steckbriefen.

## Acceptance criteria
- [ ] `Card.factsheet` und `Card.factsheetGroup` liegen in `src/Client/DesignSystem/`, nehmen ihre Werte als
      Parameter (keine Abhängigkeit auf `Shared.Factsheets`) und stehen mit den genannten Fällen auf `/styleguide`.
- [ ] Neben der Skizze verglichen (Screenshot von `/styleguide` neben `Main.png` und `Handy.png`), Abweichungen nur mit
      Grund im Outcome.
- [ ] Der Hover wirkt nur bei `hover: hover`, mit `prefers-reduced-motion: reduce` ohne Bewegung (im Outcome belegt,
      etwa per Screenshot mit emuliertem Medium). Der Effekt selbst wird nicht im Browser getestet (Test-Doktrin
      Punkt 5, feste Designwerte).
- [ ] Die Karte ist ein `button` mit sichtbarem Fokusrand, Trefferfläche am Handy die ganze Karte.
- [ ] Styleguide §6 und das Komponenten-Inventar nachgezogen. `guard:classes` und `guard:tokens` grün.
- [ ] `npm run test:sweeps` grün (sichtbare UI-Änderung), `./verify.sh` endet mit `VERIFY: PASS`.
- [ ] Die Karte wirkt ruhig und ist auf einen Blick lesbar, der Hover dezent. [human-eye]

## Notes
- Freigabe der Skizze: Roman 2026-12-15 („ja zu beidem“), samt der Punkte der orangen Notiz (Plakette läuft grau,
  gekündigt gelb, Betrag im Sammeltopf nur am Topf).
- Nach dem Bau ein Punkt in der Prüfliste (`/styleguide`, PC und Handy).

## Outcome

Zwei neue DS-Varianten für die Steckbriefe und das Anheben beim Hover, mit ausgedachten Daten auf `/styleguide` (Abschnitt „4. Card“, Untertitel „Card.factsheet / Card.factsheetGroup“). Ein Aufrufer in der Produktion kommt erst mit factsheets-rxszj.

**Bausteine** (`src/Client/DesignSystem/Card.fs`, Abschnitt „Steckbriefe“):
- `Card.factsheet` (Record `FactsheetCard`): `button` über die ganze Karte, Zeile 1 Kachel 40 px (Radius 10, Anfangsbuchstabe in Display-Schrift 600 17 px auf `bg-surface-hover`), Anbieter halbfett mit Ellipse und `title`, darunter „Kategorie · Art“ 12 px `text-secondary`, rechts Betrag Mono 600 und Rhythmus 12 px; `Amount = None` (ohne Target) zeigt rechts nichts. Zeile 2 Plakette und Termin 12 px. Gewählt: Rand im Akzent, `aria-current="true"`.
- `Card.factsheetGroup` (Records `FactsheetGroup`, `FactsheetGroupMember`): gestrichelter Rand `border-strong`, Radius 12, Kopf Kategorie halbfett, „Gruppe · N Steckbriefe“ (Einzahl bei 1), rechts Betrag einmal mit „Rhythmus, gemeinsam“. Darin je Steckbrief ein `button`: am PC zwei Spalten, kleine Karte mit Kachel 36 px, Anbieter, „läuft auf Person“, Plakette und Termin; am Handy untereinander als kompakte Zeile mit Kachel 32 px, Anbieter, „Person · Termin“ (Termin bald in Gelb). Die kompakte Zeile ist gemessen 54 px hoch: so hoch wie ihre zwei Textzeilen (14 und 12 px) mit 8 px Innenabstand oben und unten und dem Rand. Doc-Kommentar und Inventar nennen das so.
- Reine Funktionen: `Card.factsheetDue` (Termin plus „· in N Tagen“ bei 2 bis 30 Tagen, „· in 1 Tag“, „· heute“; vergangen oder ohne Tage unverändert und nicht bald), `Card.factsheetInitial`, `Card.factsheetStateLabel`. Eigener Typ `Card.FactsheetState` (Running, Cancelled, Ended), keine Abhängigkeit auf `Shared.Factsheets`.
- Anheben und Drücken: `Tokens.Lift.card` = `transition-all duration-150 ease-out` (Werte von `Transitions.fast`, als Literal, damit Tailwind die Klasse findet) `hover:shadow-card-lift motion-safe:hover:-translate-y-[3px] motion-safe:active:translate-y-0 motion-safe:active:scale-[0.99]`. Tailwind 4 setzt `hover:` nur unter `@media (hover: hover)`. Das Schrumpfen beim Drücken folgt der Skizze (`Main.dc.html` Zeile 24, `.kt:active{transform:scale(.99)}`) und wirkt ohne Hover, also auch am Handy; am PC geht die angehobene Karte dabei zugleich auf die Fläche zurück. Gilt für die Karte und für die Steckbriefe im Sammeltopf. Neuer Theme-Token `--shadow-card-lift` in `src/Client/styles.css` (`0 10px 24px rgba(0,0,0,.45), 0 0 0 1px var(--color-border-default)`). Neuer Token `FontSizes.tileInitial` (17 px); dafür zählt die Ausnahme für Tokens.fs in `scripts/token-guard-exceptions.json` 20 statt 19.

**Styleguide** (`standards/frontend/styleguide.md`): §6 hat die Regel „Karten heben sich beim Hover“ mit Wann, Wann nicht und Quelle (Roman 2026-12-15, Skizze mit Hover „anheben“ und Klick `scale(.99)`, diese Task), samt Schrumpfen beim Drücken. Die Zeile **Card** im Komponenten-Inventar nennt `factsheet` und `factsheetGroup`.

**Tests**: `src/Tests/FactsheetCardTests.fs` mit 8 Fällen. 7 für `factsheetDue` an den Grenzen 0, 1, 16, 30, 31 und -1 Tage sowie ohne Tage; 4 davon waren vor der Umsetzung rot (Stub gab immer „nicht bald“ zurück). 1 Fall für den Anfangsbuchstaben. Den Hover-Effekt selbst prüft kein Browser-Test (Test-Doktrin Punkt 5, feste Designwerte). Kein neuer Zustand in `scripts/layout-states.mjs`, deshalb fällt auch keiner weg: der Abschnitt auf `/styleguide` ist eine Demo, den Zustand für die Seite selbst bringt factsheets-rxszj mit.

**Gate** (Iteration 2): `./verify.sh` endete mit `VERIFY: PASS (dotnet 7487 grün, node 469 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`. `npm run test:sweeps`: 58 Tests, 58 grün, 0 rot. `npm run check:readme-delta -- --bc design-system --delta … --hand …` endete mit Exit 0.

**Hover und Drücken belegt** (Playwright gegen den gebauten Stand, Skript `/private/tmp/claude-501/s/523154514984/scratchpad/hcexn-tools/shots.mjs`, Karte `styleguide-factsheet-soon`):
- PC 1440 px (`hover: hover`): beim Hover steigt die Oberkante von 420 auf 417 px (3 px), Schatten `rgba(0,0,0,.45) 0 10px 24px, rgb(42,42,74) 0 0 0 1px`.
- PC mit `reducedMotion: reduce`: Oberkante bleibt bei 420 px, der Schatten ist da.
- Handy 412 px mit Touch (`hover: hover` ist falsch): nach dem Hover keine Verschiebung und kein Schatten.
- Drücken (Maus gedrückt gehalten, Messung nach 400 ms): PC Karte 443 → 438,57 px breit (`scale` 0.99, `translate` 0px), Steckbrief im Topf 433 → 428,67 px. Handy Karte 380 → 376,2 px, Steckbrief im Topf 358 → 354,42 px (jeweils `scale` 0.99). PC mit `reducedMotion: reduce`: Karte bleibt 443 px, Steckbrief 433 px, `scale` none, keine Verschiebung. Bild: `/private/tmp/claude-501/s/523154514984/scratchpad/hcexn-shots/pc-press.png`, `/private/tmp/claude-501/s/523154514984/scratchpad/hcexn-shots/handy-press.png`.
- Trefferfläche am Handy: Karte 380 × 94 px, Steckbrief im Sammeltopf 358 × 54 px, jeweils ganz der `button`. Fokus per Tab: Rand 2 px im Akzent mit 2 px Abstand (globales `*:focus-visible`), siehe `pc-fokus.png`.

**Screenshots** (Vergleich mit `Main.png`, `Main-steckbrief-gewaehlt.png` und `Handy.png` der Skizze):
- `/private/tmp/claude-501/s/523154514984/scratchpad/hcexn-shots/pc-steckbriefe.png`, `/private/tmp/claude-501/s/523154514984/scratchpad/hcexn-shots/pc-hover.png` (Karte „Lindwurm“ angehoben), `/private/tmp/claude-501/s/523154514984/scratchpad/hcexn-shots/pc-reduced-hover.png` (nur Schatten), `/private/tmp/claude-501/s/523154514984/scratchpad/hcexn-shots/pc-fokus.png`
- `/private/tmp/claude-501/s/523154514984/scratchpad/hcexn-shots/handy-steckbriefe.png`
- Ganze Route aus `npm run screenshot:route`: `/private/tmp/claude-501/s/523154514984/scratchpad/hcexn-shots/pc-1440x900-styleguide.png`, `/private/tmp/claude-501/s/523154514984/scratchpad/hcexn-shots/handy-390x844-styleguide.png`

**Werte der Skizze auf Tokens abgebildet**:
- Kartenfläche `#111128` → `bg-surface-card` und Rand `#1c1c38` → `border-border-subtle` (beide genau gleich).
- Fläche der Kachel `#1e1e3c` → `bg-surface-hover` (gleich). Buchstabe `#c6c6dc` → `text-primary`: dafür gibt es keinen Token, der Wert liegt gleich weit von `text-primary` und `text-secondary` entfernt, und der hellere ist besser lesbar.
- Text `.lbl` `#a3a3bd` und Termin (gedämpft) → `text-secondary` (gleich). Gelb `#cdb27a` → `attention` (gleich).
- Plakette grau `#1a1a36` → `bg-surface-elevated` (gleich). Plakette gekündigt `rgba(attention, .14)` → `bg-attention/10` (`Backgrounds.attentionSubtle`, bestehende Tönung statt neuer 14 %).
- Gewählt: Die Skizze nimmt `#16162e` und einen Akzentrand. Nach der Task gilt die Fläche der gewählten Zeile im Kassenbuch (`ListRoles.selectedFill`, 7 % Akzent). Sie liegt als Verlauf `from-accent/[0.07] to-accent/[0.07]` über `bg-surface-card`, sonst schiene der dunklere App-Grund durch. Der Rand ist `border-accent`.
- Gestrichelter Rand `#3a3a5e` → `border-strong` (nach der Task, heller als in der Skizze).
- Ring im Hover-Schatten `#3a3a5e` → `var(--color-border-default)` (`#2a2a4a`). Das ist der nächste Rahmen-Token, `border-strong` wäre zu laut. Schwarz mit 0,45 wie in der Skizze.
- Radien: Karte und Topf 12 → `Radius.sm` (12 px). Kachel 10 → `Radius.tile`. Kachel im Topf 9 → `Radius.tile` (10 px, für 9 gibt es keinen Wert). Kleine Karte im Topf 10 → `rounded-[10px]`. Kompakte Zeile und ihre Kachel 8 → `rounded-[8px]` (`--radius-sm` 8 px steht nur in `:root`, nicht im Theme).
- Schrift: 17 px → neuer Token `FontSizes.tileInitial`. Anbieter und Betrag 15 px am Handy und 14 px am PC → `ListRoles.primarySize`. 12 px → `text-xs`. Betrag → `Presets.monoNumber`.
- Abstände: Innenabstand 12 px am Handy und 14 px am PC → `p-3 md:p-3.5`. Zeilenabstand 8 und 10 → `gap-2 md:gap-2.5`. Topf: Innenabstand 10 → `p-2.5`, Abstand 6 am Handy und 8 am PC → `gap-1.5 md:gap-2`.

**Abweichungen von Skizze oder Task, mit Grund**:
- Kopf des Sammeltopfs am Handy: „2 Steckbriefe“ ohne „Gruppe ·“, wie in `Handy.png`. Die Task nennt „<Gruppe> · N Steckbriefe“ ohne Gerät; am PC steht die Gruppe.
- Kompakte Zeile am Handy ohne Plakette, wie in der Skizze. Sie ist 54 px hoch, weil zwei Textzeilen (14 und 12 px) höher sind als die Kachel 32 px. In der Skizze ist es genauso.
- Kachel der kompakten Zeile mit 14 px statt der 15 px der Grundschrift am Handy (`FontSizes.sm`).
- Wörter „in 1 Tag“ und „heute“: die Task nennt nur „in N Tagen“. Die Einzahl und der Fall am selben Tag sind für richtiges Deutsch ergänzt.
- Handy-Rand: Die kleine Karte im Topf hat am Handy einen durchsichtigen Rand (`max-md:border-transparent`). Gewählt hat sie den Akzentrand.

**Kann-Sammlung design-system** (eine Zeile): Der Fokusrand einer Karte (2 px Akzent mit Abstand, global) und der Rand der gewählten Karte (1 px Akzent) sehen sich ähnlich. Prüfen, ob die gewählte Karte mit Fokus deutlich genug ist.
