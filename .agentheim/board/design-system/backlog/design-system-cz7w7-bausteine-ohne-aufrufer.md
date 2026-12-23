---
id: design-system-cz7w7
title: "Bausteine und CSS-Klassen ohne Aufrufer aus dem Design-System entfernen"
status: backlog
type: refactor
context: design-system
created: 2026-12-23
completed:
depends_on: []
blocks: []
tags: [aufraeumen, design-system]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Der Styleguide zeigt Bausteine, die keine Seite benutzt. Wer dort nachschlägt, baut mit etwas, das nie im Alltag geprüft wurde.

## What
Entfernen samt Tests, Galerie und Styleguide-Zeilen:
- `ErrorDisplay.warning`, `Loading.pageOverlay`, `neonPulse`, `progressBar`, `progressBarWithLabel`, `Money.accountListRow` und `accountListRowWith`, `Input.ComboBox`, `PageHeader.iconButtonBusy`, der Ton `FeedbackRunning`.
- In `styles.css`: `.filters`, `.filter-btn`, `.action-bar*`, `.action-chip`, `.btn-cancel`.
- `Modal.CloseOnBackdropClick` wirkt nie (der zentrierende Behälter fängt den Klick ab): Feld, Klick und Satz in der Galerie weg.
- `Settings.Types.ExternalMsg` hat nur `NoOp`: Rückgabewert und `match` in `src/Client/State.fs` weg.
- `YnabCategory.Hidden` ist immer falsch und wird im Client nicht gelesen: weg, F#- und Playwright-Fixtures im selben Schritt.

## Acceptance criteria
- [ ] Je Eintrag eine Suche ohne Aufrufer außerhalb von Galerie, Test und eigener Datei. Mit Aufrufer bleibt er und steht im Outcome.
- [ ] Keine Seite sieht anders aus: Sweeps einmal am Endstand grün.
- [ ] Styleguide-Inventar und `/styleguide` stimmen mit dem Code überein.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Aus der Backlog-Triage vom 2026-12-23. Am Code gelesen, nicht im Browser nachgestellt.
