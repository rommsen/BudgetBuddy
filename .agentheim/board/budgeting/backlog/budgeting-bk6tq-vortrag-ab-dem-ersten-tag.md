---
id: budgeting-bk6tq
title: "Auffüllen auf einen festen Betrag rechnet am Monatswechsel falsch, weil späte Abbuchungen im neuen Monat landen"
status: backlog
type: spike
context: budgeting
created: 2026-10-29
completed:
depends_on: []
blocks: []
tags: [budget, monatswechsel]
related_adrs: [0063, 0065, 0084]
related_research: []
prior_art: []
---

## Why
Füllt Roman „Lebensmittel“ am Ersten auf 1.400 € auf, gehen danach noch Einkäufe vom 30. und 31. ab, die erst am 1. bis 3. gebucht werden. Der neue Monat trägt sie zusätzlich.
BB rechnet inzwischen selbst: Die Art „auffüllen bis“ (`RefillRule`, im Formular unter „Ansparen“) nimmt Betrag − (Übertrag + Zugewiesen). Der Übertrag vom Monatsende kennt die späte Abbuchung nicht, das Problem besteht also. „Zurücklegen“ (`MonthlyRule`) ist nicht betroffen.

## What
Erst die Frage: Will Roman „auffüllen bis“ für solche Kategorien benutzen?
- **Nein:** Task streichen, offene Frage in `vision.md` („Löst BB das Auffüllen-bis-Problem“) schließen.
- **Ja:** aus einer Sicherung der Datenbank den Abstand Kauf zu Buchung an zwei Monatswechseln messen, dann eine Formel im Budget wählen und als Feature neu schreiben. Der Import bleibt, wie er ist.

## Acceptance criteria
- [ ] Nach Romans Antwort festlegen.

## Notes
Umgeschrieben am 2026-12-23. Überholt: Kassenbuch und YNAB mit demselben Datum, Duplikatprüfung gegen YNAB, offener ING-Adapter. Vorgemerkte Umsätze scheiden für die ING aus, sie liefert keine (ADR 0102). Comdirect holt nur `BOOKED`.
Rahmen (Roman, 2026-10-29): keine Rückdatierung bestehender Buchungen, ein später Abgang im neuen Monat ist an sich nicht schlimm.
