---
id: design-system-wvcej
title: "Hover und Tastaturmarkierung in den Auswahllisten am PC sichtbar machen (Kategorie, Payee, Mehrfachauswahl)"
status: doing
type: bug
context: design-system
created: 2026-12-30
completed:
depends_on: [design-system-001]
blocks: []
tags: [design-system, hover]
related_adrs: []
related_research: []
prior_art: [design-system-r7e1m, design-system-gffps]
---

## Why
In der Kategorie-Auswahl am PC sieht man kaum, welche Zeile unter der Maus liegt: `surface-hover` (#1e1e3c) auf `surface-elevated`
(#1a1a36) hat 1,05:1 (an den Farbwerten gerechnet). Roman hat die nächsthellere Stufe am 2026-12-30 freigegeben (Prüfliste
`w18b-picker-hover`).

## What
Im Popover nutzen Hover und Pfeiltasten-Markierung `surface-hover-strong` (#2a2a50, 1,24:1), es gibt kein neues Token. Betroffen:
`CategoryPicker.rowClassFor`, `PayeePicker.rowClassFor` und die Zeilen in `FilterPopover.fs` (Mehrfachauswahl). Weitere Listen auf
`surface-elevated` prüft der Worker und nennt sie im OUTCOME. Hover auf Karten (`surface-card`) bleibt, wie es ist.

## Acceptance criteria
- [ ] Zeilen unter der Maus und per Pfeiltaste markierte Zeilen tragen in den drei Listen `surface-hover-strong`.
- [ ] Jeder Text auf einer markierten Zeile hat mindestens 4,5:1, auch gedämpfte Zusätze und Beträge.
- [ ] Der Styleguide (`standards/frontend/styleguide.md` und `/styleguide`) nennt die Stufe für Listen im Popover.
- [ ] Am PC erkennt man die Zeile unter der Maus sofort, ohne dass sie wie ausgewählt aussieht. [human-eye]

## Notes
`surface-hover-strong` trägt laut `styles.css` Text in `text-primary`. Gedämpfte Texte deshalb nachmessen und bei Bedarf eine Stufe heller setzen.
