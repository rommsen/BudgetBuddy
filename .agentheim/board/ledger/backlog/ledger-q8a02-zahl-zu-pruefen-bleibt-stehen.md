---
id: ledger-q8a02
title: "Zahl „zu prüfen“ in der Seitenleiste und „n durchgehen“ im Kopf bleiben nach dem Prüfen stehen"
status: backlog
type: bug
context: ledger
created: 2026-12-23
completed:
depends_on: []
blocks: []
tags: [kassenbuch, uebersicht, client]
related_adrs: []
related_research: []
prior_art: [ledger-etfe2]
---

## Why
Prüft Roman im Kassenbuch auf einem einzelnen Konto (Taste G, Wisch, Stapel), bleiben die Zahl an „Übersicht“ und „n durchgehen“ im Kopf auf dem alten Wert, bis er die Übersicht betritt. Ist alles geprüft, steht dort weiter „5 durchgehen“. In „Alle im Budget“ stimmt der Kopf, die Seitenleiste nicht.

## What
Nach jeder gelungenen Änderung, die den Prüfstand berührt, lädt die Wurzel die Zahl neu, auch wenn die Übersicht nicht offen ist. Heute setzt sie nur `RecentLoaded` (`Overview/State.fs`), und `overviewCmd` (`src/Client/State.fs`) schickt nur bei `CurrentPage = Overview` und kennt den Prüfvermerk nicht. `headerReviewCount` (`Ledger/View.fs`) nimmt im Einzelkonto diese Zahl.

## Acceptance criteria
- [ ] GIVEN ein einzelnes Konto WHEN Roman eine Buchung prüft (Taste, Wisch, Stapel) THEN stimmen Seitenleiste und Kopf danach, ohne die Seite zu wechseln.
- [ ] Dasselbe nach „Rückgängig“, Löschen, Verwerfen und Anlegen.
- [ ] Eine gescheiterte Änderung lässt die Zahl stehen.
- [ ] Mehrere Prüfungen kurz hintereinander enden auf dem richtigen Wert (eine alte Antwort überschreibt keine neuere).
- [ ] Regressionstest am `update` der Wurzel, vor dem Fix rot. `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Aus der Backlog-Triage vom 2026-12-23. Am Code gelesen, nicht im Browser nachgestellt. Reine Anzeige, kein Geld und keine Daten falsch.
