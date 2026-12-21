---
id: ledger-hhgab
title: "Konto außerhalb des Budgets: keine Kategorien im Picker, und eine Buchung ohne Kategorie erscheint nicht gelb als offener Fall"
status: backlog
type: bug
context: ledger
created: 2026-12-21
completed:
depends_on: []
blocks: []
tags: [kassenbuch, depot, kategorie]
related_adrs: [0117, 0048, 0087]
related_research: []
prior_art: [ledger-nwd34, ledger-qj7tk]
---

## Why
Die erste Bewertung des Direkt-Depots (Konto außerhalb des Budgets) steht im Detail mit „ohne Kategorie“ in Gelb, wie
ein offener Fall. Roman fragte am 21.12. „Aber ohne Kategorie?“. Fachlich ist das richtig: Buchungen außerhalb des
Budgets haben keine Kategorie und zählen nicht ins Unkategorisierte (ADR 0117). Die Anzeige sagt aber etwas anderes, und
sie kommt jeden Monat mit jeder Bewertung wieder.

## What
Der Client entscheidet „ohne Kategorie, offener Fall“ nur aus der Buchung (`isWithoutCategory` in
`src/Client/Components/Ledger/View.fs`: keine Kategorie, kein Split, kein Übertrag), ohne die Budget-Achse des Kontos.
Der Server lässt dieselben Buchungen aus dem Unkategorisierten weg. Auf einem Konto außerhalb des Budgets soll eine
Buchung ohne Kategorie neutral erscheinen, nicht als offener Fall. Dazu bietet der Kategorie-Picker im Detail heute
auch auf einem Konto außerhalb des Budgets alle Kategorien an; Roman kann so eine Kategorie setzen. Entscheidung Roman
2026-12-21: das soll nicht gehen. Offen für die Verfeinerung bleibt nur der Wortlaut an der Stelle der Kategorie (etwa
„außerhalb des Budgets“) und was dann an Stelle des Pickers steht.

## Acceptance criteria
- [ ] Wortlaut an der Stelle der Kategorie auf Konten außerhalb des Budgets mit Roman entschieden (Detail, Liste PC und Handy, Auswahl-Zusammenfassung „Nach Kategorie“).
- [ ] Auf einem Konto außerhalb des Budgets bietet kein Weg eine Kategorie an: Kategorie-Picker im Detail und im Durchgehen, Split-Editor, Regel anlegen mit Kategorie, „Neue Buchung“ (Entscheidung Roman 2026-12-21).
- [ ] Der Server lehnt eine Kategorie für eine Buchung auf einem Konto außerhalb des Budgets ab (`setEntryCategory`, Split mit Kategorie, Regel beim Import), mit konkreter Meldung; Handler-Test und Zeile in der Endpoint-Negativtabelle.
- [ ] Eine Buchung ohne Kategorie auf einem Konto außerhalb des Budgets ist in keiner Ansicht gelb markiert und zählt nirgends im Client als offener Fall; Regressionstest vor dem Fix rot.
- [ ] Auf Konten im Budget bleibt „ohne Kategorie“ unverändert gelb.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Gefunden beim Glattziehen von ledger-tfcyr (21.12.2026, Screenshot der Bewertung des ING Depot am Handy). Frontend-Task:
Styleguide-Gate gilt, Farbe laut ADR 0087 Punkt 3.
