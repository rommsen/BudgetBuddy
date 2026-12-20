---
id: ledger-nwd34
title: "Bewertungsbuchung einmal im Monat: der Kontostand der Depot-Konten folgt dem Marktwert, im Budget wirkt sie wie Zinsen, ein nicht zugeordneter Kauf bucht nur den Kurseffekt"
status: backlog
type: feature
context: ledger
created: 2026-12-18
completed:
depends_on: [budgeting-wbvzn, banking-import-rrvwj]
blocks: []
tags: [kassenbuch, bewertung, depot, budget, backend]
related_adrs: [0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Der Geldmarkt-ETF soll mit echtem Wert im Budget stehen, der Ertrag wie Zinsen nach „Zu verteilen“ gehen (ADR 0117 Punkt 5, Roman 2026-12-18: einmal im Monat).

## What
`ValuationRecorded` mit Payload (Marktwert, Kontostand davor, Abruf, je Position ISIN, Stück, Kurs, Kurszeitpunkt), Herkunft Bewertung, Actor `DepotFetch`. Takt: beim ersten Depotbestand eines Kalendermonats mit Kurszeitpunkt im neuen Monat, Datum ist der Tag des Kurszeitpunkts, kein Eintrag bei 0 Cent. Betrag: Marktwert minus Kontostand bei gleicher Stückzahl seit der letzten Bewertung oder mit zugeordnetem Übertrag in passender Richtung; sonst nur der Kurseffekt und am Konto der Hinweis „Kauf oder Verkauf nicht zugeordnet“. Im Budget-Konto Einnahme nach „Zu verteilen“ (Rückgang nimmt daraus, auch ins Minus), außerhalb ohne Budget-Wirkung.

## Acceptance criteria
- [ ] Reine Tests: gleiche Stückzahl, Kauf vor Zuordnung (nur Kurseffekt, Hinweis), Kauf nach Zuordnung (Ausgleich auf den Marktwert), Verkauf mit Gewinn, zweiter Bestand im selben Monat (kein Eintrag), gleicher Kurszeitpunkt (kein Eintrag), Rückgang (negative Einnahme).
- [ ] Replay-Test grün.
- [ ] Die Historie der Buchung nennt Bewertung, Kurs und Kurszeitpunkt.
- [ ] Eine Bewertung auf einem Konto außerhalb des Budgets ändert „Zu verteilen“ nicht.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).

ADR 0117, Nachtrag 2026-12-20 (Punkt 5): auf einem Konto außerhalb des Budgets ist der Betrag immer Marktwert minus
Kontostand, ohne Hinweis „Kauf oder Verkauf nicht zugeordnet“, weil Käufe ins Direkt-Depot als Ausgabe mit Kategorie
auf dem Giro gebucht werden, nie als Übertrag. Beim Verfeinern als Kriterium aufnehmen (eigener Fall: Kauf auf einem
Konto außerhalb ohne Übertrag gleicht auf den Marktwert aus).
