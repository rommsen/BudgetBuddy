---
id: design-system-cz7w7
title: "Bausteine und CSS-Klassen ohne Aufrufer aus dem Design-System entfernen"
status: backlog
type: refactor
context: design-system
created: 2026-12-23
completed:
depends_on: [infrastructure-pdp2v]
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
- `ErrorDisplay.warning`, `Loading.pageOverlay`, `neonPulse`, `progressBar`, `progressBarWithLabel`, `Money.accountListRow` und `accountListRowWith`, `Input.ComboBox`, `PageHeader.iconButtonBusy`, der Ton `FeedbackRunning` samt seinen Zweigen in `Client/Types.fs`, `Client/View.fs` und `Ledger/View.fs` (kein Aufrufer setzt ihn).
- In `styles.css`: `.filters`, `.filter-btn`, `.action-bar*`, `.action-chip`, `.btn-cancel`.
- `Modal.CloseOnBackdropClick` wirkt nie (der zentrierende Behälter fängt den Klick ab): Feld, Klick und Satz in der Galerie weg.
- `Settings.Types.ExternalMsg` hat nur `NoOp`: Rückgabewert und `match` in `src/Client/State.fs` weg.
- `YnabCategory.Hidden` ist immer falsch und wird im Client nicht gelesen: weg (nicht verwechseln mit `Hidden` der Monatsdaten in `Shared/Budgeting.fs`, das der Server speichert und filtert, das bleibt), F#- und Playwright-Fixtures im selben Schritt.

## Acceptance criteria
- [ ] Je Eintrag eine Suche ohne Aufrufer außerhalb von Galerie, Test und eigener Datei. Mit Aufrufer bleibt er und steht im Outcome.
- [ ] Klassen, `@keyframes` und Tokens, die nur ein gelöschter Baustein nutzte, sind mit weg (`animate-neon-pulse`). Kommentare nennen keinen gelöschten Baustein mehr (`Report.fs` und `token-guard.mjs` tun es heute).
- [ ] Keine Seite sieht anders aus: Sweeps einmal am Endstand grün.
- [ ] Styleguide-Inventar und `/styleguide` stimmen mit dem Code überein.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Verfeinert am 2026-12-23, Fundstellen am Code geprüft. Aus der Backlog-Triage vom selben Tag. Nach infrastructure-pdp2v, beide ändern `Segmented`, `ChipBar`, `styles.css` und die Galerie.
