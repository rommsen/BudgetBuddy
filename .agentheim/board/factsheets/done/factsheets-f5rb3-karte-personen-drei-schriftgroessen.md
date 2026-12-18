---
id: factsheets-f5rb3
title: Karte „Personen“ mit höchstens drei Schriftgrößen
status: done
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

## Outcome

Die Karte „Personen“ in den Einstellungen bleibt bei höchstens drei Schriftgrößen (§7.14, Romans Option B).

- `src/Client/DesignSystem/ErrorDisplay.fs`: neue Variante `attentionNoteSlotXs`, derselbe Platz wie `attentionNoteSlot` (Id, `data-testid`, `aria-live="polite"`, Fläche `bg-attention/10`, Rand `border-attention/40`, Farbe `text-attention`), Text in `FontSizes.xs` (12 px). `attentionNoteSlot` bleibt bei 13 px. Beide laufen über eine private Funktion `attentionNoteSlotWith`; die zwei Klassen stehen als eigene Bindungen da, damit `guard:classes` sie auflösen kann (ein durchgereichter Klassen-Parameter wäre für den Wächter ein undefiniertes Token).
- `src/Client/Components/Settings/PersonsView.fs`: der gelbe Hinweis nutzt `attentionNoteSlotXs`.
- `src/Client/Components/Settings/View.fs`: `cardHeadWith` nimmt eine Größe `CardTitleSize` (`CardTitleSmall` 14 px, `CardTitleBody` = `FontSizes.body`). Nur die Karte „Personen“ nutzt `CardTitleBody`, alle anderen Köpfe bleiben `CardTitleSmall`. Der Fokus-Zusatz `[&:focus:not(:focus-visible)]:outline-none` steht jetzt an jedem Kopf, wirkt aber nur am fokussierbaren Kopf der Karte ING.
- `src/Client/Components/Styleguide/View.fs`: `/styleguide` zeigt `attentionNoteSlotXs` direkt unter `attentionNoteSlot` in der Karte ErrorDisplay.
- `standards/frontend/styleguide.md`: Eintrag ErrorDisplay nennt `attentionNoteSlotXs` mit Anwendungsfall Karte Personen; der Anwendungsfall „Karte Personen“ steht nicht mehr bei `attentionNoteSlot`. §7.14 nennt die Karte nicht als Ausnahme (kein Eintrag dort, unverändert). Wortweises Diff: `[-Stapel;-]{+Stapel), `attentionNoteSlotXs` (derselbe Platz mit Text in 12 px statt 13 px, … §7.14;+} Karte [-Personen),-]{+Personen in den Einstellungen, factsheets-f5rb3),+}`. Der Eintrag Button verweist für Blocked weiter auf `attentionNoteSlot` als Ziel von `aria-describedby`; nicht angepasst, um die Merges mit den parallelen Tasks am Button-Eintrag sauber zu halten (die Xs-Variante ist derselbe Platz).

Messprotokoll (`getComputedStyle`, Zustand „einstellungen“ aus `scripts/layout-states.mjs` mit Mocks, Tipp auf das gesperrte Löschen von „Erika Mustermann …“, gelber Hinweis sichtbar; gemessen jedes sichtbare Element mit eigenem Text oder Feld in der Karte samt Kopf, ohne Inhalt von Knöpfen; Skript im Scratchpad `f5rb3-measure.mjs`):

Handy 412 px:
- `h2` Kopf „Personen“: 15 px
- `p` in `settings-persons` (Einleitung): 12 px
- `span` in `settings-person-row` (Name „Erika Mustermann …“): 15 px
- `span` in `settings-person-row` („2 Steckbriefe“): 12 px
- `span` in `settings-person-row` (Name „Max Beispiel“): 15 px
- `p` in `settings-persons-hint` (gelber Hinweis): 12 px
- `label` in `settings-persons` („Neue Person“): 12 px
- `input` in `settings-persons` (Feld „Name“): 16 px
- Größen: 12, 15, 16 px

PC 1440 px:
- `h2` Kopf „Personen“: 16 px; Namen 16 px; Einleitung, Zahl, Hinweis, Label 12 px; Feld 16 px
- Größen: 12, 16 px

Nachbarköpfe (`h2`), Handy und PC gleich: „YNAB Verbindung“, „Comdirect-Verbindung“, „ING-Verbindung“, „Sync-Einstellungen“, „Kassenbuch: Lena fragen“ je 14 px.

Prüfung: `./verify.sh` endet mit `VERIFY: PASS` (dotnet 7738 grün, node 542 grün, guard:classes, guard:tokens). `npm run test:sweeps` grün (63 von 63). Offen für Roman: ob die Karte mit dem größeren Kopf neben den Nachbarkarten fremd wirkt [human-eye], Einstellungen, Karte Personen, Handy und PC.
