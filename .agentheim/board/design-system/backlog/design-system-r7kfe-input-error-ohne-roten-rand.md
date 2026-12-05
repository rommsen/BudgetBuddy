---
id: design-system-r7kfe
title: Ungültige Betragsfelder bekommen den roten Rand wie Textfelder, ein Sweep-Wächter prüft den Rand jedes Felds mit aria-invalid
status: backlog
type: bug
context: design-system
created: 2026-11-30
completed:
depends_on: [design-system-001]
blocks: []
tags: [input, fehler, betrag]
related_adrs: []
related_research: []
prior_art: [budgeting-q8m4z, banking-import-n4z2a]
---

## Why
Styleguide §2 und §5: Ein Fehler an einer Eingabe steht rot am Feld. Ohne roten Rand fällt ein Feldfehler nur über den
Text darunter auf. Roman (Prüfliste f30-input-error, 2026-12-05): leerer Betrag in „Neue Buchung“, „Kein roter Rand
da“.

## What
Ursprünglicher Fund (Review-Lauf zu budgeting-q8m4z): `border-error` im Tailwind-Layer verliert gegen `.input-field`
ohne Layer in `src/Client/styles.css`. Für Textfelder ist das seit banking-import-n4z2a (de10daf5, deployt) behoben:
`Input.text` und alles mit `State = Error` (auch `DateField`) bekommen `input-invalid-edge`.

Offen sind die Betragsfelder. `Input.amountFieldClass` (`src/Client/DesignSystem/Input.fs`) setzt bei ungültiger
Eingabe nur `input-invalid` (Ziffern rot). Nur `amountFieldEndClass` (Sheet „Minus ausgleichen“) hängt
`input-invalid-edge` an. Der Styleguide beschreibt das heute so („ein einzelnes großes Betragsfeld bleibt
`amountFieldClass true`“, ohne Rand). Roman erwartet den Rand, also ändert sich der Styleguide mit.

- `amountFieldClass hero true` hängt `input-invalid-edge` an: rote Ziffern **und** roter Rand, auch mit Fokus. Damit
  haben alle Aufrufer den Rand. Heute sind das: Neue Buchung im Kassenbuch (`Ledger/View.fs` ~2161 und ~4383, Hero),
  das Betragsfeld in der Liste (~3305), der Split-Editor (`DesignSystem/SplitEditor.fs` ~166), Zuweisen sowie Holen und
  Abgeben (`Budget/MovesView.fs` ~66 und ~310) und das Target-Formular (`Budget/TargetFormView.fs` ~279).
  `amountFieldEndClass` braucht danach kein eigenes `edge` mehr.
- Kein Schütteln dazu: Die Betragsfelder melden den Fehler teils schon beim Tippen (wie `amountFieldEndClass`).
- Styleguide §5, Zeile **Input**: `amountFieldClass` „ungültig mit roten Ziffern und rotem Rand, auch mit Fokus“. Der
  Halbsatz „ein einzelnes großes Betragsfeld bleibt `amountFieldClass true`“ bleibt nur als Unterscheidung zur
  rechtsbündigen Reihe stehen. `/styleguide` zeigt ein ungültiges Hero-Betragsfeld.
- **Regressionstest als Invariante im Layout-Sweep** (Test-Doktrin Punkt 8): Jedes sichtbare Feld mit
  `aria-invalid="true"` hat als berechnete `border-color` die Fehlerfarbe (`--color-error`), mit und ohne Fokus. Dazu ein
  Gegenbeweis mit absichtlich kaputter Seite (ein Feld mit `aria-invalid` ohne roten Rand). Damit der Sweep den Zustand
  besucht, braucht `scripts/layout-states.mjs` mindestens einen Zustand mit ungültigem Betrag in „Neue Buchung“ (Handy
  und PC) und einen mit ungültigem Textfeld, etwa die Karte ING oder Regeln mit leerem Pflichtfeld.
- Setzt ein Betragsfeld bei ungültiger Eingabe kein `aria-invalid`, wird das im selben Schritt nachgezogen. Die
  Invariante soll jedes ungültige Feld finden.

## Acceptance criteria
- [ ] Neue Invariante im Sweep: Ein Feld mit `aria-invalid="true"` hat die Fehlerfarbe als Randfarbe, auch mit Fokus.
      Der Gegenbeweis zeigt, dass sie bei einem Feld ohne roten Rand anschlägt.
- [ ] Der Sweep besucht „Neue Buchung“ mit ungültigem Betrag bei 412 px und 1440 px. Vor dem Fix ist die Invariante
      dort rot, danach grün. Das Outcome nennt den roten Lauf.
- [ ] Der Sweep besucht mindestens einen Zustand mit ungültigem Textfeld (`State = Error`). Er ist grün und belegt
      den Fix aus de10daf5.
- [ ] Alle ungültigen Betragsfelder (Aufrufer von `amountFieldClass` mit `invalid = true`) tragen `aria-invalid="true"`.
- [ ] Styleguide §5 (Zeile Input) und `/styleguide` zeigen den roten Rand am ungültigen Betragsfeld.
- [ ] Prüfliste: Punkt nach (a), „Neue Buchung“ mit leerem Betrag am Handy und am PC, roter Rand sichtbar. [human-eye]
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Erfasst per `quick-capture` am 2026-11-30, verfeinert am 2026-12-05 nach Romans Befund in der Prüfliste.
