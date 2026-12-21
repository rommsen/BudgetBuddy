---
id: ledger-nwd34
title: "Bewertungsbuchung einmal im Monat: der Kontostand der Depot-Konten folgt dem Marktwert, im Budget wirkt sie wie Zinsen, ein nicht zugeordneter Kauf bucht nur den Kurseffekt"
status: done
type: feature
context: ledger
created: 2026-12-18
completed: 2026-12-21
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

## Verifier note (iteration 1)

REASONS:
- Kriterium „Die Befehle lehnen bei einer Bewertungsbuchung das Ändern von Betrag, Datum und Konto ab“ nicht erfüllt: die Sperre (`refuseValuationAmount`, `src/Server/Ledger/CommandHandlers.fs:1666`) greift nur, wenn `setEntryAmount`/`setEntrySplitsWithAmount` direkt die Bewertung trifft. Über den Übertragspartner geht es: `setEntryTransfer` lehnt eine Bewertung nicht ab (Roman kann sie zum Übertrag machen, BB legt Gegenbuchung C an); ein späteres `setEntryAmount` auf C läuft über `transferAmount` (CommandHandlers.fs ~2383), das nur `amountNotChangeableReason entry loaded` prüft (Herkunft des Partners egal) und `EntryAmountChangedInBb` auf die Bewertung schreibt. Lesesicht genauso: `withAmountLock`/`amountLockReasonFor` zeigt den Betrag von C als änderbar.
- Gleicher Geldweg ohne Zutun an der Bewertung: `Ledger.Persistence.loadTransferLinkCandidates` und `Ledger.Domain.transferLinkFor` (Domain.fs ~1426) schließen Bewertungen nicht aus. Setzt Roman einen Übertrag Tagesgeld → ETF-Budget-Konto mit genau entgegengesetztem Betrag innerhalb von 4 Tagen ums Bewertungsdatum, verbindet BB die Bewertung als andere Seite statt eine Gegenbuchung anzulegen: die Kategorie fällt weg (Zufluss nach „Zu verteilen“ verschwindet), der echte Kauf wird nie aufs Depot-Konto gebucht, und `accountHistory` zählt die Bewertung künftig als Übertrag hinein.
- README_DELTA-Satz „**Ändern:** Betrag, Datum und Konto stehen fest“ stimmt deshalb heute in der Produktion nicht.
- Sonst alles geprüft: `./verify.sh` PASS (dotnet 6660 grün, 4 übersprungen; node 539), `check:readme-delta` Exit 0, reine Tests decken die Regeln mit echten Asserts, Handler-Test mit Payload/Replay/zweitem Lauf/Zu verteilen, ISINs erfunden, keine `.agentheim/`-Pfade, kein anderer BC betroffen.

SUGGESTED_FIX: Partnerweg schließen: entweder `setEntryTransfer` auf einer Bewertung ablehnen, oder `transferAmount`/`setEntrySplitsWithAmount` lehnen ab, wenn der Partner eine Bewertung ist (Sperrgrund auch am Partner); außerdem Bewertungen aus `loadTransferLinkCandidates`/`transferLinkFor` ausschließen. Handler-Tests, die vor dem Fix rot sind: Betrag eines Übertrags mit Bewertung als Partner ändern wird abgelehnt; ein Übertrag mit exakt entgegengesetztem Betrag verbindet keine Bewertung.

ITERATION_HINT: likely-fixable

## Outcome

„Depotbestand beobachten“ (`Ledger.CommandHandlers.recordDepotHoldings`) schreibt nach dem Ablegen des Bestands unter derselben Schreib-Sperre je Konto des Depots die fällige **Bewertungsbuchung** (`ValuationRecorded`, Actor `DepotFetch`, Herkunft *Bewertung*). Die Regeln stehen rein in `Ledger.Depot` (`countedPositions`, `accountPricedAt`, `valuationDue`, `baseValuation`, `unassignedTrade`, `valueAccount`, `accountHistory`); der Handler lädt je Konto Buchungen und Ereignisse mit ihrer Stelle in der Ereignisreihenfolge (`Ledger.Persistence.loadAccountHistory`) und „Zu verteilen“ aus BBs Kategorienliste (`readyToAssignCategoryOf`).

Dateien:
- `src/Server/Ledger/Events.fs`: `ValuationRecorded` ist ein Fall von `LedgerEventBody` (Schema-Version 1, Payload `ValuationRecordedPayload` mit Konto, Datum, Betrag, Kategorie, Marktwert, Kontostand davor, Ausgleich `Full`/`PriceEffectOnly`, Kurszeitpunkt des Kontos, Abrufzeitpunkt, Stichtag und je Position ISIN, Name, Stück, Kurs mit Art und Währung, Kurszeitpunkt, Positionswert); `ReservedDecisionEventName` entfällt; Actor `DepotFetch`; in `categorySettingEventTypes`.
- `src/Server/Ledger/Domain.fs`: Entstehungs-Ereignis in `apply` (Payee „Bewertung“, ohne Memo und Flag, `Cleared`, geprüft, Kategorie aus der Payload).
- `src/Server/Ledger/Depot.fs`: Bewertungsregeln; `DepotHoldingsRecorded.Valuations`.
- `src/Server/Ledger/Persistence.fs`: `loadAccountHistory`; `loadTransferLinkCandidates` lässt Bewertungen aus (erstes Ereignis `ValuationRecorded`).
- `src/Server/Ledger/CommandHandlers.fs`: `valueDepotAccounts`, `readyToAssignCategoryOf`; `setEntryAmount` und `setEntrySplitsWithAmount` lehnen eine Bewertung ab (`amountValuationReason`), `amountLockReasonFor` für den Lesepfad; `setEntryTransfer` an einer Bewertung und `setEntrySplits`/`setEntrySplitsWithAmount` mit Übertragszeile an einer Bewertung lehnen ab (`valuationTransferReason`, `isValuationOrigin`).
- `src/Server/Ledger/QueryHandlers.fs`: Herkunft `ValuedFromDepot`, Historien-Satz und Betrag der Historie, Sperrgrund des Betrags in der Sicht.
- `src/Shared/Domain.fs`: `LedgerOrigin.ValuedFromDepot` („Bewertung“); `src/Client/Components/Ledger/View.fs`: Kürzel „BEWERTUNG“ in der Historie. Kein neues Pflichtfeld in einem Record, keine Fixture betroffen.
- Tests: `src/Tests/LedgerValuationTests.fs` (rein: Betrag im Budget-Konto, außerhalb, Takt, Marke „neu“, Historie; Handler gegen die In-Memory-DB: erste Bewertung je Konto mit Payload und Replay, zweiter Lauf schreibt nichts, Zu verteilen und Unkategorisiertes über die Lesesichten der Kette, Befehle auf einer Bewertung; Regressionstests aus der Verifier-Notiz von Iteration 1: Übertrag und Übertragszeile an einer Bewertung abgelehnt, ein Übertrag mit genau dem Gegenbetrag verbindet keine Bewertung und legt eine Gegenbuchung an).

Entscheidungen im Rahmen der Task:
- Datum und Konto ändert heute kein Befehl des Kassenbuchs; gesperrt wird deshalb nur der Betrag (beide Wege). Payee und Aufteilung ohne Betragsänderung und ohne Übertragszeile bleiben wie bei einer importierten Buchung offen.
- Ereigniszeitpunkt der Bewertung ist der Abrufzeitpunkt des Bestands (der Befehl hat keine eigene Uhr).
- Fehlt „Zu verteilen“ in der Kategorienliste oder ist sie nicht lesbar, bekommt ein Budget-Konto keine Bewertung (Zeile im Server-Log), statt unkategorisiert zu buchen.
- Beim Kurseffekt trägt eine ISIN der Basis, die im Bestand fehlt, nichts bei; der Betrag wird kaufmännisch auf Cent gerundet.
- Ein Übertrag gilt als gesetzt mit dem jüngsten Ereignis, das ihn formt (`Ledger.Depot.setsTransfer`), und zählt nur, solange die Buchung heute ein Übertrag und nicht gelöscht ist.
- Eine Bewertung ist geprüft und ausgeglichen (`Cleared`), damit sie nicht in „zu prüfen“ steht.

Iteration 2 (Verifier-Notiz Iteration 1, Partnerweg zum Geld der Bewertung):
- `setEntryTransfer` lehnt eine Bewertung ab, vor allen anderen Prüfungen, mit „Bewertung aus dem Depotbestand, sie lässt sich nicht zum Übertrag machen“ (`valuationTransferReason`). Dieselbe Ablehnung gilt in `changeSplits` (also `setEntrySplits` und `setEntrySplitsWithAmount`), wenn die neuen Zeilen eine Übertragszeile tragen: sonst entstünde eine Gegenbuchung, und ein Teil der Bewertung verlöre „Zu verteilen“.
- `Ledger.Persistence.loadTransferLinkCandidates` filtert Buchungen, deren erstes Ereignis `ValuationRecorded` ist. Die Ausnahme steht in der Persistenz und nicht in `Ledger.Domain.transferLinkFor`, weil die Kandidaten dort schon die Art des ersten Ereignisses tragen; `transferLinkFor` und `TransferLinkCandidate` bleiben unverändert.
- Punkt 3 des Auftrags (Sperre in `transferAmount` und Sperrgrund am Partner) entfällt: nach diesen beiden Sperren kann eine Bewertung nicht mehr Seite eines Übertrags werden. Die Ereignisse, die eine Buchung zur Übertragsseite machen, sind `EntryTransferTargetSetInBb` (nur `setEntryTransfer`, gesperrt), `TransferCounterpartLinkedInBb` (nur über `transferLinkFor` aus den Kandidaten, gesperrt), `TransferCounterpartAddedInBb` und `EntryTookOverTransferCounterpartOnImport` (legen eine neue Buchung an bzw. treffen einen Bankimport, nie eine Bewertung), `TransferCounterpartReplacedOnImport` (nur an einer Buchung, die schon Übertragsseite ist), `CounterpartTakeoverRevokedInBb` (stellt einen früheren Stand eines solchen Paars her) und `EntryTransferObservedInYnab`/`EntrySplitTransferCounterpartObservedInYnab` (YNAB-Spiegel, seit ADR 0119 ohne neue Ereignisse, und eine Bewertung entsteht nur in BB). Übertragszeilen an einer Bewertung sind gesperrt.
- Regressionstests (Handler, In-Memory-DB, `src/Tests/LedgerValuationTests.fs`), vor dem Fix rot gesehen: „Eine Bewertung lässt sich nicht zum Übertrag machen, auch nicht über eine Übertragszeile“ (vor dem Fix `Ok ()` statt der Ablehnung am Übertrag; mit der Sperre nur in `setEntryTransfer` blieb er an der Übertragszeile mit `Ok ()` rot, erst die Sperre in `changeSplits` macht ihn grün), „Ein Übertrag mit genau dem Gegenbetrag verbindet keine Bewertung, BB legt eine Gegenbuchung an“ (vor dem Fix `OtherSideEntryId = Some …`, die Bewertung wurde verbunden).

Ganz nachlesen: `## Key commands: KontoBewerten` nachgezogen, `## Ereignisse: ValuationRecorded` nachgezogen, `## Key commands: ÜbertragSetzen` nachgezogen, **Übertrag in BB setzen** (Auswahl der passenden Buchung) nachgezogen (Handänderungen unten).

Handänderungen ledger:
- ALT: - *KontoBewertet* — Bewertungs-Buchung für ein Wertpapierkonto erzeugt.
  NEU: - *KontoBewertet* — Bewertungsbuchung für ein Konto eines Depots geschrieben (`ValuationRecorded`, ledger-nwd34).
- ALT: - *KontoBewerten* — Bewertungsbuchung aus dem Depotbestand schreiben, einmal im Monat (ADR 0117 Punkt 5); den Befehl gibt es erst mit ledger-nwd34.
  NEU: - *KontoBewerten* (ledger-nwd34, ADR 0117 Punkt 5) — Bewertungsbuchung aus dem Depotbestand schreiben, einmal im Monat je Konto des Depots (`Ledger.Depot.valueAccount`); kein eigener Befehl, „Depotbestand beobachten“ führt es nach dem Ablegen des Bestands aus (`valueDepotAccounts`).
- ALT: *Order-ID-Abgleich* (`Shared.Domain.originLabel`)
  NEU: *Order-ID-Abgleich*, *Bewertung* (`Shared.Domain.originLabel`)
- ALT: *Roman in BB*, *YNAB-Spiegel* (bis ledger-wy10y; dahinter ING-Import,
  NEU: *Roman in BB*, *Bewertung* (Bewertungsbuchung aus dem Depotbestand, ledger-nwd34), *YNAB-Spiegel* (bis ledger-wy10y; dahinter ING-Import,
- ALT: So zeigt der **Bankvergleich** die Konten eines Depots. Keine Buchung: die Bewertungsbuchung kommt mit ledger-nwd34.
  NEU: So zeigt der **Bankvergleich** die Konten eines Depots. Aus dem Depotbestand schreibt „Depotbestand beobachten“ danach die **Bewertung** (ledger-nwd34); Papiere mit der Marke „neu“ zählen dort nicht, im Bankstand schon.
- ALT: Kein Ereignis, keine Buchung. Ein unbekanntes Depot meldet „Das Depot ist nicht bekannt.“, nichts wird geschrieben.
  NEU: Danach, unter derselben Sperre, je Konto des Depots *KontoBewerten* (ledger-nwd34): eine fällige **Bewertung** wird als `ValuationRecorded` geschrieben, `DepotHoldingsRecorded.Valuations` nennt sie. Ein unbekanntes Depot meldet „Das Depot ist nicht bekannt.“, nichts wird geschrieben.
- ALT: `CashExpenseAdded`, `TransferCounterpartAddedInBb` (ledger-g6x1m). Ein zweites Entstehungs-Ereignis auf
  NEU: `CashExpenseAdded`, `TransferCounterpartAddedInBb` (ledger-g6x1m), `ValuationRecorded` (ledger-nwd34). Ein zweites Entstehungs-Ereignis auf
- ALT: | Bob | OrderIdMatch of orderId: string`.
  NEU: | Bob | OrderIdMatch of orderId: string | DepotFetch`. `DepotFetch` (ledger-nwd34) ist der Urheber der Bewertungsbuchung aus „Depotbestand beobachten“, Anzeigename „Bewertung“ (`Shared.Domain.originLabel ValuedFromDepot`), additiv ohne Schema-Änderung.
- ALT: - `ValuationRecorded`: weiterhin reserviert, ohne Payload (Bewertung des
  NEU: - `ValuationRecorded` (ledger-nwd34, ADR 0117 Punkt 5): Bewertungsbuchung aus dem Depotbestand, Entstehungs-Ereignis, Schema-Version 1, Actor `DepotFetch`. Payload: Konto, Datum, Betrag, Kategorie (im Budget-Konto „Zu verteilen“, sonst keine), Marktwert, Kontostand davor, Ausgleich (`Full` oder `PriceEffectOnly`), Kurszeitpunkt des Kontos (UTC), Abrufzeitpunkt, Stichtag und je gezählter Position ISIN, Name, Stück, Kurs mit Art (Stück oder Prozent) und Währung, Kurszeitpunkt, Positionswert. `apply` legt die Buchung mit Payee „Bewertung“ an, ohne Memo und Flag, geprüft und ausgeglichen. Historien-Satz „Bewertung: Marktwert <Betrag>, Kontostand davor <Betrag>; <Name> (<ISIN>): <Stück> Stück, Kurs <Kurs> vom <Kurszeitpunkt>“, bei `PriceEffectOnly` dazu „nur Kursänderung, Kauf oder Verkauf nicht zugeordnet“ (Bewertung des
- ALT: keine Wartemarke „doppelt?“, nicht die Buchung selbst; bei mehreren
  NEU: keine Wartemarke „doppelt?“, keine Bewertung (ledger-nwd34, schon `loadTransferLinkCandidates` lässt sie aus), nicht die Buchung selbst; bei mehreren
- ALT: eine unbekannte, wartende oder gelöschte Buchung und eine Split-Buchung (wie `setEntryCategory`).
  NEU: eine unbekannte, wartende oder gelöschte Buchung, eine Bewertung („Bewertung aus dem Depotbestand, sie lässt sich nicht zum Übertrag machen“, ledger-nwd34) und eine Split-Buchung (wie `setEntryCategory`).

Gate: `./verify.sh` im Worktree endet mit `VERIFY: PASS` (Iteration 2: dotnet 6662 grün, node 539 grün). `npm run check:readme-delta -- --bc ledger --delta <README_DELTA> --hand <dieses OUTCOME>` endet mit Exit 0. Kein anderer BC betroffen (keine weitere README nennt die Bewertung oder ledger-nwd34). Hinweis: vor `./verify.sh` lief `scripts/dev-restart.sh --stop`, das beendet lokale Dev-Server auf 5081/5181, falls welche liefen.

Vorschlag für die Kann-Sammlung ledger: Datum und Konto einer Bewertung sind nur deshalb fest, weil es keinen Befehl dafür gibt; kommt einer dazu, braucht er dieselbe Sperre wie `setEntryAmount` (`isValuationOrigin`).
