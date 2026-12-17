---
id: design-system-mwbje
title: "Klickbares zeigt am PC den Hand-Cursor, Sprung-Zeilen (JumpRow) bekommen ein Hover wie die Zeilen in „Braucht dich“; ein Sweep-Invariant hält den Cursor für alle Seiten fest"
status: doing
type: bug
context: design-system
created: 2026-12-17
completed:
depends_on: []
blocks: []
tags: [design-system, hover, cursor, sweep]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Roman, 2026-12-17: Die Sprung-Zeilen im Detail eines Steckbriefs („Kategorie „X“ im Budget ›“, „Buchungen der
Kategorie ›“) und die Zeile zum Steckbrief im Kategorie-Detail des Budgets reagieren am PC weder mit Hover noch mit
anderem Cursor. Erwartet ist das Verhalten der Zeilen in „Braucht dich“ (Panel des Kassenbuchs/Budgets): Fläche hebt
sich beim Darüberfahren, Hand-Cursor. „Sollte wahrscheinlich generell mal geprüft werden.“

Ursache für den Cursor: Tailwind 4 setzt in seinem Preflight für `button` kein `cursor: pointer` mehr. BB hat keine
globale Regel dafür (`src/Client/styles.css` setzt `cursor: pointer` nur für einzelne Klassen), also zeigt jeder
Knopf ohne eigenes `cursor-pointer` den Pfeil. Das ist ein Fehler in jeder Ansicht, nicht nur bei den Steckbriefen.

## What
1. **Cursor global:** in `src/Client/styles.css` (Base-Layer) eine Regel, die aktivierten Knöpfen, `[role="button"]`
   und Links mit `href` den Hand-Cursor gibt; gesperrte (`:disabled`, `aria-disabled="true"`) behalten ihren heutigen
   Cursor (`cursor-not-allowed`/`cursor-default` laut Styleguide §4, Button-Eintrag). Bestehende Einzelregeln mit
   `cursor: pointer` bleiben oder fallen weg, wenn die globale Regel sie abdeckt.
2. **Hover an `JumpRow`:** beide Varianten (`JumpRow.inspector` mit Single/Several/Create und die Sprung-Zeilen unter
   den Feldern eines Steckbriefs) bekommen am PC ein Hover wie die Zeilen in „Braucht dich“: dieselbe Hover-Klasse aus
   dem DS (dort nachschlagen, nicht erfinden; vermutlich `bg-surface-hover` über ein Token), mit Tailwinds `hover:`
   (am Handy also ohne Wirkung), Übergang wie dort.
3. **Prüfung für alle Seiten:** eine neue Invariante im Layout-Sweep (`scripts/layout-invariants.mjs`): jedes sichtbare,
   nicht gesperrte `button`, `[role="button"]` und `a[href]` hat am PC (`(hover: hover)`, also bei den PC-Breiten)
   `getComputedStyle(el).cursor === "pointer"`. Mit Gegenbeweis (absichtlich kaputte Seite mit `cursor: default`, der
   Detektor schlägt an) wie bei den anderen Invarianten. Kein neuer Layout-Zustand nötig; die Invariante läuft über alle
   bestehenden Zustände.
4. **Hover der übrigen Zeilen-Knöpfe sichten:** der Worker listet im OUTCOME jeden DS-Baustein, der als ganze Zeile
   oder Fläche klickbar ist und am PC kein Hover hat (Suche in `src/Client/DesignSystem/` nach `Html.button` ohne
   `hover:`), mit `datei:zeile`. Behoben werden in dieser Task nur `JumpRow` und Bausteine, deren Hover der Styleguide
   schon vorschreibt; der Rest kommt als Liste in den Prüflisten-Punkt, Roman entscheidet.

## Acceptance criteria
- [ ] Am PC zeigen alle aktivierten Knöpfe, `[role="button"]` und Links den Hand-Cursor; gesperrte nicht. Belegt durch
      die neue Sweep-Invariante samt Gegenbeweis, `npm run test:sweeps` grün.
- [ ] `JumpRow` (Zeile im Kategorie-Detail in allen drei Ausprägungen und die Sprung-Zeilen im Steckbrief) hat am PC
      ein Hover mit derselben Klasse wie die Zeilen in „Braucht dich“; am Handy keins (Tailwind `hover:`).
- [ ] Styleguide (`standards/frontend/styleguide.md`) nennt den Hand-Cursor als Regel für Klickbares (§4) und das Hover
      von `JumpRow` im Komponenten-Inventar (Eintrag hinter einem abgeschlossenen Eintrag, `.claude/rules/skizze-abgleich.md`).
- [ ] OUTCOME listet die gesichteten Zeilen-Knöpfe ohne Hover mit `datei:zeile` (Punkt 4 im What).
- [ ] Regressionstest: die neue Invariante ist vor dem Fix rot (mindestens auf den Zuständen mit Steckbrief-Detail und
      Kategorie-Detail), danach grün (Test-Doktrin Punkt 8, Layoutbug im Sweep).
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Roman, 2026-12-17, Screenshots: Sprung-Zeilen im Steckbrief ohne Hover, Zeile zum Steckbrief im Budget ohne Hover,
  als Vorbild die Zeile „Tagesgeld ING weicht ab“ in „Braucht dich“ (Fläche heller, Hand-Cursor).
- Sichtbare Änderung: nach dem work-Lauf ein Punkt in der Prüfliste (Hover der Sprung-Zeilen, Liste aus Punkt 4).
