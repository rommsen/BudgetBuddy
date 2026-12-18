---
id: design-system-r7e1m
title: Hover aus „Braucht dich“ für alle ganz klickbaren Zeilen ohne Hover
status: backlog
type: feature
context: design-system
created: 2026-12-18
completed:
depends_on: [design-system-001]
blocks: []
tags: [design-system, hover]
related_adrs: []
related_research: []
prior_art: [design-system-mwbje]
---

## Why
design-system-mwbje hat Klickbarem am PC den Hand-Cursor gegeben und dabei Zeilen gelistet, die als Ganzes klickbar
sind, sich am PC beim Darüberfahren aber nicht heben (OUTCOME dort, Punkt 4). Roman in der Prüfliste (Punkt
w17-mwbje-ohne-hover, 18.12.): „alle“ bekommen das Hover aus „Braucht dich“.

## What
Jede der folgenden Zeilen hebt sich am PC beim Darüberfahren wie eine Zeile in „Braucht dich“
(`Detail.overviewRowButton`: `hover:bg-surface-hover`, dazu `touch-manipulation` und `transition-colors` wie
`JumpRow.rowHover`). Tailwinds `hover:` gilt nur unter `(hover: hover)`, am Handy bleibt alles wie heute.

1. `Button.budgetGroupHead` (`src/Client/DesignSystem/Button.fs`, Gruppenkopf der Budget-Liste am Handy und bei
   Zeilen wie am Handy am PC, ganze Zeile 48 px).
2. Gruppenkopf der Budget-Tabelle am PC: die ganze Zeile `tr` in `desktopGroupHead`
   (`src/Client/Components/Budget/MonthView.fs`), die schon selbst klappt, nicht nur `Button.budgetGroupToggle`.
   Das Hover gehört als Klasse in den DS (etwa an `ListRoles` oder eine Funktion in `Button`), nicht als freier
   String in MonthView.
3. `Input.valueRow` (`src/Client/DesignSystem/Input.fs`, Zeile „Kategorie  alle ›“ im Filter-Sheet des Kassenbuchs,
   alle Aufrufer).
4. `toggle` mit `report-fold` in `src/Client/DesignSystem/Report.fs` (Kopf eines Abschnitts und einer Gruppe): die
   ganze Kopfzelle `th` hebt sich, nicht nur die Fläche des Knopfs innerhalb ihres Innenabstands.
5. Kopfzeile „Versteckt (n)“ zum Aufklappen in `CategoryMultiSelect.fs` und `CategoryPicker.fs`.

Abweichung von der Vorlage, festgelegt beim Verfeinern: Die Gruppenköpfe des Budgets (1 und 2) tragen ihre Fläche
schon in `surface-hover` (`ListRoles.budgetGroupHead`). Dort hebt das Hover eine Stufe weiter auf
`surface-hover-strong` (`Backgrounds.hoverStrong`, Token schon vorhanden), sonst sähe man nichts.

Nicht in dieser Task: `Button.orderNameRow` (Seite Kategorien) aus der Liste von mwbje hat das Hover schon an der
umgebenden Zeile (`hover:bg-surface-hover` seit f5501a3e).

## Acceptance criteria
- [ ] Die fünf Bausteine aus „What“ tragen am PC ein Hover aus Tailwinds `hover:`: 3 bis 5 `hover:bg-surface-hover`,
      1 und 2 `hover:bg-surface-hover-strong`; am Handy (kein `(hover: hover)`) ändert sich nichts. Beleg im OUTCOME
      je Baustein mit `datei:zeile` und der Klasse.
- [ ] Gesperrte oder statische Varianten bekommen kein Hover: `Button.budgetGroupHeadStatic` und der Kopf der
      Budget-Tabelle, wenn die Gruppe nicht klappbar ist (Suche oder Filter gesetzt).
- [ ] Im Report hebt sich die ganze Kopfzelle des Abschnitts oder der Gruppe, auch der Innenabstand links und rechts
      vom Knopf; die feste Spalte bleibt beim seitlichen Scrollen deckend (Sweep `reports` ohne neue Verletzung).
- [ ] Styleguide (`standards/frontend/styleguide.md`) nennt im Komponenten-Inventar bei Button (`budgetGroupHead`),
      Input (`valueRow`), Report, CategoryPicker und CategoryMultiSelect das Hover, beim Budget-Gruppenkopf mit dem
      Grund für `surface-hover-strong`; geprüft mit `git diff --word-diff -- standards/frontend/styleguide.md`
      (`.claude/rules/skizze-abgleich.md`).
- [ ] `/styleguide` zeigt die geänderten Bausteine weiter (die Karten der Budget-Liste, Report, Picker), ohne neue Karte.
- [ ] `npm run test:sweeps` grün (Layout- und Tasten-Sweep), `./verify.sh` endet mit `VERIFY: PASS`.
- [ ] Am PC hebt sich jede der fünf Zeilen beim Darüberfahren sichtbar, die Gruppenköpfe des Budgets bleiben von
      einer überfahrenen Kategorie-Zeile zu unterscheiden. [human-eye]

## Notes
- Kein Browser-Test für die Klassen (Test-Doktrin Punkt 5 und 6: feste Designwerte stehen im Styleguide). Der
  Verifier prüft die Klassen im Diff.
- Sichtbare Änderung: nach dem work-Lauf ein Punkt in der Prüfliste (PC, je Ort einmal darüberfahren).
- Quelle: OUTCOME von design-system-mwbje (Abschnitt „Gesichtete Zeilen-Knöpfe ohne Hover“), Prüfpunkt
  w17-mwbje-ohne-hover.
