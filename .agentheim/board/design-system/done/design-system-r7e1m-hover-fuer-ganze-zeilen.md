---
id: design-system-r7e1m
title: Hover aus „Braucht dich“ für alle ganz klickbaren Zeilen ohne Hover
status: done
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

## Outcome

Die ganz klickbaren Zeilen aus der Liste von design-system-mwbje heben sich am PC beim Darüberfahren wie die Zeilen in „Braucht dich“. Tailwinds `hover:` gilt nur unter `(hover: hover)`, am Handy bleibt alles wie vorher.

**DS-Baustein** `src/Client/DesignSystem/Tokens.fs:357` neues Modul `RowHover`: `row = "touch-manipulation hover:bg-surface-hover transition-colors"` (wie `JumpRow.rowHover` und `Detail.overviewRowButton`), `onHoverSurface = "touch-manipulation hover:bg-surface-hover-strong transition-colors"` für Zeilen, die schon auf `surface-hover` stehen.

**Beleg je Baustein:**
1. `src/Client/DesignSystem/Button.fs:475` `budgetGroupHead`: `{RowHover.onHoverSurface}` (`hover:bg-surface-hover-strong`). `budgetGroupHeadStatic` (Zeile 482 ff.) unverändert, ohne Hover.
2. `src/Client/Components/Budget/MonthView.fs:463` `desktopGroupHead`: die ganze `tr` trägt bei `foldable` `{RowHover.onHoverSurface}`; der nicht klappbare Kopf (Suche oder Filter, Zweig `else`) bleibt ohne Hover. Die Klasse kommt aus dem DS, kein freier String in MonthView.
3. `src/Client/DesignSystem/Input.fs:1115` `valueRow`: `{RowHover.row}` (`hover:bg-surface-hover`), gilt für alle Aufrufer.
4. `src/Client/DesignSystem/Report.fs:362` `rowHeader`: bei `Section` und `Group` trägt die ganze Kopfzelle `th` `cursor-pointer {RowHover.row}` und klappt selbst per `onClick`, damit der gehobene Innenabstand neben dem Knopf auch wirkt; der Knopf `report-fold` ruft `stopPropagation`, der Klick zählt einmal (dasselbe Muster wie `desktopGroupHead` und `Button.budgetGroupToggle`). Fokus und Tastatur bleiben am Knopf. `surface-hover` (#1e1e3c) ist deckend, die feste Spalte bleibt beim seitlichen Scrollen zu. `Item`- und `Total`-Köpfe unverändert.
5. `src/Client/DesignSystem/CategoryMultiSelect.fs:182` und `src/Client/DesignSystem/CategoryPicker.fs:689` Kopfzeile „Versteckt (n)“: `{RowHover.row}`.

**Styleguide** (`standards/frontend/styleguide.md`, Komponenten-Inventar, mit `git diff --word-diff` geprüft, jede Einfügung am Ende des betroffenen Eintrags): Button, Eintrag `budgetGroupHead`/`budgetGroupHeadStatic` (Hover auf `surface-hover-strong` mit Grund: Fläche schon `surface-hover`; statischer Kopf ohne Hover); Input, Eintrag `valueRow`; Report, Eintrag `Group` (Kopf von `Section` und `Group` über die ganze Zelle, deckend in der festen Spalte); CategoryPicker, Satz nach „Ein Klick übernimmt sofort (§7.1)“, der `CategoryMultiSelect` mitnennt. Abweichung: `CategoryMultiSelect` hat im Inventar keine eigene Zeile (Absatz über dem Inventar nennt es unter „noch keine eigene Zeile“), deshalb steht das Hover dort in der Zeile CategoryPicker statt in einer neuen Zeile.

`/styleguide` zeigt die Bausteine weiter über die bestehenden Karten (Budget-Liste mit `budgetGroupHead`, Report, Picker), keine neue Karte.

**Ergebnisse**: `./verify.sh` im Worktree: `VERIFY: PASS (dotnet 7738 grün, node 542 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`. `npm run test:sweeps`: 63/63 grün (layout 42, fokus 4, tastatur 17), der Sweep `reports` ohne Verletzung.

Offen für Romans Blick (Prüfliste, PC): je Ort einmal darüberfahren; ob sich die Gruppenköpfe des Budgets auf `surface-hover-strong` von einer überfahrenen Kategorie-Zeile genug abheben ([human-eye]-Kriterium).
