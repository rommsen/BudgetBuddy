---
id: ADR-0125
title: Die Zurücktaste am Handy schließt die oberste Ebene über CloseWatcher, ohne Eintrag im Verlauf
scope: design-system
status: accepted
date: 2026-12-23
supersedes: []
superseded_by: []
related_tasks: [design-system-b4k7r, design-system-m4e7q]
related_adrs: [0005]
related_research: []
---

# ADR-0125: Die Zurücktaste am Handy schließt die oberste Ebene über CloseWatcher, ohne Eintrag im Verlauf

## Context

Ein offenes Sheet ist nur Zustand im Model. Androids Zurücktaste ging deshalb im Verlauf zurück und verließ die Seite. Ein
Eintrag im Verlauf je Sheet (`history.pushState`) stört `UrlRouter` und `trailAfter` und bleibt nach × übrig.

## Decision

- `DesignSystem/CloseRequests.fs` führt eine gemeinsame Liste der offenen Ebenen. `BottomSheet`, `Modal` und die
  Rückfragen im Sheet melden sich selbst an.
- Unter 1024 px lebt genau ein `CloseWatcher`, solange eine Ebene offen ist. Er gehört keiner Ebene: wer oben liegt,
  entscheidet sich beim Druck. Danach ist er verbraucht und wird ersetzt, falls noch etwas offen ist.
- Ein Druck ruft `OnClose` der obersten Ebene, mit `BottomSheet.viewWithBack` deren eigenen Rückweg.
- Wer die Taste Esc nimmt, ruft `preventDefault`. Dann löst der Browser den Watcher nicht aus.

## Consequences

- Der Verlauf bleibt unberührt, der Aufrufer eines Sheets tut nichts.
- Ein Browser ohne `CloseWatcher` verhält sich wie vorher: Zurück verlässt die Seite.
- Unter 1024 px schließt Esc jetzt auch Sheets, die Esc bisher nicht hörten. Eine Seite, die Esc am Dokument hört, lässt es
  dafür liegen, wenn sie das offene Sheet nicht kennt (`sheetOwnsEscape` im Kassenbuch).
- Popover und aufgeklappte Auswahlfelder sind keine Ebenen. Zurück schließt das Sheet, in dem sie stehen.
