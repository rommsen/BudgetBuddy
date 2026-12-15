---
id: design-system-hcexn
title: "DS-Varianten für Steckbriefe: Karte mit Kachel, Sammeltopf mit gemeinsamem Betrag, Hover „anheben“ für Karten am PC als Regel in §6, Demo auf /styleguide"
status: doing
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
