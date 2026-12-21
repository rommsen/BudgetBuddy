---
id: ledger-nwd34
title: "Bewertungsbuchung einmal im Monat: der Kontostand der Depot-Konten folgt dem Marktwert, im Budget wirkt sie wie Zinsen, ein nicht zugeordneter Kauf bucht nur den Kurseffekt"
status: backlog
type: feature
context: ledger
created: 2026-12-18
completed:
depends_on: [budgeting-wbvzn, banking-import-rrvwj]
blocks: [ledger-qj7tk, ledger-tfcyr]
tags: [kassenbuch, bewertung, depot, budget, backend]
related_adrs: [0117, 0016, 0083]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v, ledger-zjh7n]
---

## Why
Der Geldmarkt-ETF soll mit echtem Wert im Budget stehen, der Ertrag wie Zinsen nach „Zu verteilen“ gehen (ADR 0117
Punkt 5, Roman 2026-12-18: einmal im Monat). Das Direkt-Depot soll mit seinem Marktwert im Kassenbuch stehen, ohne
Budget-Wirkung. Heute speichert „Depotbestand beobachten“ (banking-import-rrvwj) den Bestand und setzt den Bankstand,
der Kontostand der Depot-Konten bleibt aber 0.

## What
Am Ende von „Depotbestand beobachten“ (`Ledger.CommandHandlers.recordDepotHoldings`, unter derselben Schreib-Sperre,
nach dem Ablegen des Bestands) prüft BB je Konto des Depots, ob eine **Bewertungsbuchung** fällig ist, und schreibt
sie (*KontoBewerten*). Regeln laut ADR 0117 Punkt 5 mit den Nachträgen 2026-12-20 (Punkt 5) und 2026-12-21:

- **Was zählt:** je Konto die Positionen seiner zugeordneten ISINs aus dem Depotbestand, ohne Papiere mit der Marke
  „neu“. **Marktwert** ist die Summe der Positionswerte (`value_amount`), Stück und Wert je Stück aus der Position. Ein
  Konto ohne gezählte Position und ohne Bewertung bekommt keine. Eine gezählte Position ohne Wert oder Positionen in
  verschiedenen Währungen: keine Bewertung für das Konto (wie beim Bankstand), Log-Zeile.
- **Kurszeitpunkt des Kontos:** der jüngste Kurszeitpunkt seiner gezählten Positionen, ohne Kurszeitpunkt der
  Stichtag, ohne Stichtag der Abrufzeitpunkt. Monat und Tag in Europe/Berlin.
- **Takt:** fällig, wenn es für das Konto keine nicht gelöschte Bewertung gibt, deren Kurszeitpunkt im selben
  Kalendermonat liegt oder später, und der Kurszeitpunkt jünger ist als der der letzten Bewertung. Ein Monat gilt
  erst als bewertet, wenn eine Buchung geschrieben ist: ergibt der Betrag 0 Cent, entsteht nichts, und der nächste
  Bestand im selben Monat rechnet neu. So entsteht die Bewertung beim Glattziehen ohne eigenen Auslöser, und die
  erste Bewertung eines Kontos kommt mit dem ersten Bestand, in dem es gezählte Positionen hat.
- **Basis-Bewertung:** die letzte nicht gelöschte Bewertung des Kontos mit vollem Ausgleich (Ausgleich `Full`).
  Eine Bewertung mit Ausgleich `PriceEffectOnly` ist nie Basis, sonst würde ein Kauf im Folgemonat doch als
  Kursgewinn gebucht.
- **Betrag im Budget-Konto:**
  - Ausgleich `Full` = Marktwert minus Kontostand, wenn je ISIN die Stückzahl der Basis gleich ist oder seit der
    Basis-Bewertung ein Übertrag in passender Richtung im Konto gesetzt wurde (Kauf: Betrag über 0 hinein, Verkauf:
    unter 0 hinaus). „Seit“ heißt in der Ereignisreihenfolge nach der Basis-Bewertung, nicht nach Buchungsdatum.
    Ohne Basis zählt die Stückzahl 0.
  - Sonst Ausgleich `PriceEffectOnly` = Stück der Basis × (Wert je Stück jetzt minus Wert je Stück der letzten
    Bewertung), je ISIN summiert. Ohne Basis ist das 0, also kein Eintrag.
- **Betrag außerhalb des Budgets:** immer Marktwert minus Kontostand, Ausgleich `Full` (Nachtrag 2026-12-20 Punkt 5).
  Die erste Bewertung des Auffangkontos bucht damit den ganzen Marktwert der eingeordneten Papiere; eine
  Anfangsbuchung gibt es nicht (Nachtrag 2026-12-21).
- **Kontostand** ist die Summe der nicht gelöschten Buchungen des Kontos vor der neuen Bewertung, wie im Kassenbuch.
- **Buchung:** Ereignis `ValuationRecorded` (aus dem reservierten Namen wird ein Entstehungs-Ereignis in
  `LedgerEventBody`), Actor `DepotFetch` (neu), Herkunft Bewertung, Datum der Tag des Kurszeitpunkts, Payee
  „Bewertung“, Betrag mit Vorzeichen. Im Budget-Konto mit der Kategorie der Art `ReadyToAssign`, auch bei einem
  Rückgang (negativer Zufluss, Zu verteilen darf ins Minus); außerhalb ohne Kategorie. Kein Flag.
- **Payload** (Schema-Version 1): Konto, Marktwert, Kontostand davor, Ausgleich (`Full` oder `PriceEffectOnly`),
  Abrufzeitpunkt, Stichtag, je gezählter Position ISIN, Name, Stück, Kurs mit Art (Stück oder Prozent) und Währung,
  Kurszeitpunkt, Positionswert.
- **Ändern:** Betrag, Datum und Konto fest; Memo und Kategorie änderbar; löschbar (Roman 2026-12-21: wie eine
  importierte Buchung). Eine gelöschte Bewertung zählt weder für den Takt noch als Basis, die nächste gleicht aus.
- **Hinweis „Kauf oder Verkauf nicht zugeordnet“:** die Regel (Stückzahl der Basis weicht ab, kein passender Übertrag
  seit der Basis) steht rein in `Ledger` als eine Funktion, die Bewertung und später die Depot-Ansicht nutzen. Eine
  Lesesicht oder Anzeige baut diese Task nicht, das kommt mit ledger-qj7tk.

Regeln rein (Zeit, Zone, Bestand, Bewertungen und Überträge als Parameter), am besten neben `depotAccountBalances` in
`Ledger.Depot`. Keine Änderung an Bankstand, Bankvergleich, Client oder `src/Shared` nötig, außer ein neuer Actor oder
eine neue Herkunft muss in einer geteilten Sicht erscheinen (dann Fixtures in `scripts/*.test.mjs` im selben Schritt).

## Acceptance criteria
- [ ] Reine Tests der Betragsregel im Budget-Konto: gleiche Stückzahl (Ausgleich auf den Marktwert); Kauf ohne
      Übertrag (nur Kurseffekt, Ausgleich `PriceEffectOnly`); Kauf mit Übertrag hinein nach der Basis (Ausgleich auf den
      Marktwert); Verkauf mit Gewinn und Übertrag hinaus (Ausgleich auf den Marktwert samt realisiertem Gewinn); Kauf
      ohne Übertrag, im Folgemonat wieder nur Kurseffekt auf die Stückzahl der Basis (nicht der Kauf als Gewinn);
      Übertrag in falscher Richtung zählt nicht; Rückgang ergibt einen negativen Betrag; ohne Basis und ohne Übertrag
      kein Eintrag.
- [ ] Reine Tests außerhalb des Budgets: Kauf ohne Übertrag gleicht auf den Marktwert aus, ohne Hinweis; erste
      Bewertung bucht den ganzen Marktwert.
- [ ] Reine Tests des Takts: zweiter Bestand im selben Monat nach einer Bewertung (kein Eintrag); Kurszeitpunkt noch im
      Vormonat der letzten Bewertung oder gleich (kein Eintrag); erster Bestand mit Kurszeitpunkt im neuen Monat
      (Eintrag, Datum = Tag des Kurszeitpunkts in Berliner Zeit); 0 Cent (kein Eintrag) und der nächste Bestand im
      selben Monat mit Betrag (Eintrag); gelöschte Bewertung zählt nicht.
- [ ] Reiner Test: ein Papier mit der Marke „neu“ zählt weder in Marktwert noch in Stückzahl; ein Konto nur mit neuen
      Papieren bekommt keine Bewertung.
- [ ] Handler-Test über `recordDepotHoldings` (In-Memory-DB): erster Bestand mit eingeordneten Papieren schreibt je
      Konto eine Bewertung mit Actor `DepotFetch`, Payload wie oben; ein zweiter Lauf am selben Tag schreibt nichts
      Neues.
- [ ] Eine Bewertung im Budget-Konto erhöht Zu verteilen des Monats um ihren Betrag (Rückgang senkt es), getestet über
      die Lesesicht, aus der die Kette Zuflüsse liest; eine Bewertung auf einem Konto außerhalb des Budgets ändert
      Zu verteilen nicht und zählt nicht ins Unkategorisierte.
- [ ] Die Befehle lehnen bei einer Bewertungsbuchung das Ändern von Betrag, Datum und Konto ab; Memo, Kategorie und
      Löschen gehen (Handler-Tests).
- [ ] Die Historie der Buchung nennt Bewertung, je Papier Kurs und Kurszeitpunkt, und bei `PriceEffectOnly` „nur
      Kursänderung, Kauf oder Verkauf nicht zugeordnet“.
- [ ] Replay-Test grün (die Projektion aus den Ereignissen ergibt dieselbe Buchung).
- [ ] Keine echten Bestände, ISINs, WKN, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (ISINs mit
      Land XX und gültiger Prüfziffer oder erkennbar erfunden).
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten) mit den Nachträgen 2026-12-20 und 2026-12-21, Spike `ledger-d3p7v`.

Verfeinert am 2026-12-21 mit Roman, nach einem Blick in eine Lesekopie der Produktion (nur im Scratchpad, nichts
davon im Repo): das Kassenbuch-Konto Tagesgeld ING weicht vom Bankstand genau um den Einstand des Geldmarkt-ETF ab;
die Aktienkäufe ins Direkt-Depot stehen schon als Ausgaben mit Kategorie „Depot“ auf dem Tagesgeld ING. Alle Papiere
des ING-Depots tragen heute die Marke „neu“ und liegen im Auffangkonto, ein Budget-Konto „Geldmarkt-ETF“ gibt es noch
nicht. Mit der Regel „neu zählt nicht“ bewertet BB nach dem Deploy also nichts, bis Roman die Papiere in der
Depot-Ansicht einordnet (ledger-qj7tk). Reihenfolge danach: ledger-qj7tk, Papiere einordnen, ledger-tfcyr.

Für den Worker:
- `ValuationRecorded` steht heute als `ReservedDecisionEventName` in `src/Server/Ledger/Events.fs` ohne Payload;
  der Name wird ein Fall von `LedgerEventBody`, der reservierte Typ entfällt. Actor-DU in derselben Datei.
- Historien-Sätze: `historyLinesOf` in `src/Server/Ledger/QueryHandlers.fs`.
- Der Bestand liegt in `depot_snapshots` und `depot_positions` (`Ledger.Persistence.saveDepotSnapshot`), die
  Zuordnung mit Marke in `ledger_depot_securities`.
- Wert je Stück aus dem Positionswert statt aus dem Kurs, damit Kurse in Prozent ohne Sonderfall gehen.
- README-Delta der ledger-README: **Bewertung**, *KontoBewertet*, *KontoBewerten*, `ValuationRecorded` unter den
  Ereignissen, *DepotbestandBeobachten* (schreibt jetzt eine Buchung), **Depotbestand** („Keine Buchung“ fällt weg).
  Die reine Regel des Hinweises ruft die Bewertung auf; eine Lesesicht und die Anzeige kommen mit ledger-qj7tk.
