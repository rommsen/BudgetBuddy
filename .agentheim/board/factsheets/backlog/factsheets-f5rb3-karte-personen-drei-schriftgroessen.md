---
id: factsheets-f5rb3
title: Karte „Personen“ mit höchstens drei Schriftgrößen
status: backlog
type: feature
context: factsheets
created: 2026-12-18
completed:
depends_on: [design-system-001]
blocks: []
tags: [factsheets, einstellungen, typografie]
related_adrs: []
related_research: []
prior_art: [factsheets-pqk6h]
---

## Why
Die Karte „Personen“ in den Einstellungen zeigt am Handy fünf Schriftgrößen: 12 px (Einleitung, Zahl, Label „Neue
Person“), 13 px (gelber Hinweis), 14 px (Kopf), 15 px (Name), 16 px (Feld). Styleguide §4 und §7.14 erlauben je
Ansicht höchstens drei (Fund aus review-design im Review-Lauf 15.12.). Roman in der Prüfliste (Punkt
s15b-personen-schriftgroessen, 18.12.): Option B, Hinweis auf 12 px und Kopf wie die Namen. Beim Verfeinern
entschieden (Roman, 18.12.): nur der Kopf dieser Karte wächst, die anderen Karten der Einstellungen behalten 14 px.

## What
1. **Gelber Hinweis 12 px.** Der Hinweis „<Name> steht an N Steckbriefen …“ (`ErrorDisplay.attentionNoteSlot` in
   `src/Client/Components/Settings/PersonsView.fs`) steht in `FontSizes.xs` statt `FontSizes.compact`. Dafür bekommt
   `ErrorDisplay` eine Variante des Slots mit 12 px (Fläche, Rand, Farbe, Live-Region und `aria-describedby`-Ziel wie
   `attentionNoteSlot`). `attentionNoteSlot` selbst bleibt bei 13 px für andere Aufrufer.
2. **Kopf wie die Namen.** Der Kopf „Personen“ steht in `FontSizes.body` (15 px am Handy, 16 px ab `md`), halbfett
   in der Display-Schrift wie die übrigen Köpfe. `cardHeadWith` in `src/Client/Components/Settings/View.fs` bekommt
   dafür eine Angabe zur Größe; alle anderen Karten bleiben bei `text-sm`.

Danach stehen in der Karte (Text außerhalb von Knöpfen) am Handy 12, 15 und 16 px, am PC 12 und 16 px.

Abweichung von der Skizze der Karte (factsheets-pqk6h), mit Grund: §7.14 (höchstens drei Größen) und Romans Wahl
Option B. Abweichung vom Muster der Einstellungen, mit Grund: Roman, 18.12., nur diese Karte.

## Acceptance criteria
- [ ] Gemessen mit `getComputedStyle` in der Karte `settings-persons` samt Kopf, am Handy 412 px mit sichtbarem gelben
      Hinweis und am PC 1440 px: Text außerhalb von Knöpfen hat am Handy nur 12, 15 und 16 px, am PC nur 12 und 16 px.
      Messprotokoll (Selektor, Tag, Größe) im OUTCOME.
- [ ] Der gelbe Hinweis steht in 12 px, Farbe, Fläche und Rand wie vorher; er bleibt Live-Region und Ziel von
      `aria-describedby` des blassen ✕ (der bestehende Test zum Hinweis bleibt grün).
- [ ] Der Kopf „Personen“ hat dieselbe Größe wie ein Name in der Liste (15 px am Handy, 16 px am PC), die Köpfe der
      anderen Karten in den Einstellungen bleiben 14 px (gemessen an mindestens zwei Nachbarkarten).
- [ ] Styleguide (`standards/frontend/styleguide.md`): ErrorDisplay nennt die neue Variante mit Anwendungsfall (Karte
      Personen), §7.14 nennt die Karte nicht als Ausnahme; geprüft mit
      `git diff --word-diff -- standards/frontend/styleguide.md`. `/styleguide` zeigt die neue Variante neben
      `attentionNoteSlot`.
- [ ] `npm run test:sweeps` grün, `./verify.sh` endet mit `VERIFY: PASS`.
- [ ] Die Karte wirkt mit dem größeren Kopf neben den Nachbarkarten nicht fremd. [human-eye]

## Notes
- Kein eigener Browser-Test für die Größen (Test-Doktrin Punkt 5: feste Designwerte prüft der Styleguide, die
  Tokens `guard:tokens`). Die Messung im OUTCOME ist der Beleg, der Verifier misst nach.
- Sichtbare Änderung: nach dem work-Lauf ein Punkt in der Prüfliste (Einstellungen, Karte Personen, Handy und PC).
