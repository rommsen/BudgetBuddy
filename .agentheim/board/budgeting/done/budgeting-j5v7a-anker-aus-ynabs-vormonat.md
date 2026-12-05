---
id: budgeting-j5v7a
title: "Anker: BB hält YNABs Vormonat täglich als Ereignis BudgetAnchoredFromYnab fest und führt spätere Änderungen an alten Buchungen über Bezugssummen nach"
status: done
type: feature
context: budgeting
created: 2026-12-04
completed:
depends_on: [ledger-w3n8d, budgeting-r6c4t, budgeting-t6w3b, budgeting-f9m2x]
blocks: [budgeting-q2h9k]
tags: [etappe-4, ohne-ynab, vortrag, zu-verteilen, anker, ereignis]
related_adrs: [0083, 0084, 0106, 0107]
related_research: [ynab-zu-verteilen-ueber-monatsgrenzen-2026-12-05]
prior_art: [budgeting-dgrp7, budgeting-dkjc5]
---

## Why
Nach dem 2. Februar 2027 gibt es keinen YNAB-Wert mehr (ADR 0106). Der Startwert der eigenen Rechnung muss vorher als
Geld-Ereignis in `events` liegen (ADR 0083, ADR 0107 Punkt 4). Ein Anker kurz hinter dem laufenden Monat sorgt dafür,
dass Lücken im Kassenbuch aus früheren Jahren nicht in die Rechnung danach wirken.

Roman kategorisiert manche Buchung erst im Folgemonat, und die Monatsüberträge müssen trotzdem stimmen (Roman,
2026-12-04). Ein Anker friert aber den Stand zum Lesezeitpunkt ein. Deshalb trägt er Bezugssummen, und BB führt jede
spätere Änderung an Buchungen und Zuweisungen bis zum Ankermonat nach. Solange YNAB läuft, lässt sich genau das am
Monatswechsel gegen YNAB prüfen.

YNABs gemeldetes Zu verteilen eines abgeschlossenen Monats ist gedeckelt und taugt nicht als Startwert (Probe
budgeting-t6w3b). Der Anker trägt deshalb den Stand am Monatsende C(A), zurückgerechnet aus YNABs letztem Monat L.

## What
- Ereignis `BudgetAnchoredFromYnab` im Stream `budgeting:anchor:<YYYY-MM>` (neuer Fall in `BudgetStream`, Codec in
  `Events.fs`). Inhalt:
  - Monat A, Zeitpunkt des Lesens, die Id der Inflow-Kategorie,
  - `EndOfMonthToBeBudgeted`: C(A), der Stand am Monatsende (Milliunits),
  - die Rückrechnung als fünf Werte, aus denen C(A) allein nachprüfbar ist: der letzte YNAB-Monat L, YNABs
    `to_be_budgeted` von L, die Summe der Zuflüsse von A+1 bis L, die Summe Zugewiesen von A+1 bis L und die Summe der
    Überziehungen von A bis L−1. Es gilt C(A) = gemeldet(L) − Zuflüsse + Zugewiesen − Überziehungen,
  - je Kategorie außer `internal` (auch ausgeblendete und gelöschte): Id, Name, YNABs Verfügbar mit Vorzeichen,
  - YNABs Wert für Unkategorisiertes im Ankermonat (die interne Kategorie, mit Vorzeichen),
  - Bezugssummen zum Lesezeitpunkt aus BBs Daten: je Kategorie die Summe der Kassenbuch-Aktivität und die Summe des
    Solls aller Monate bis einschließlich des Ankermonats, dazu die Summe der Zuflüsse und die Summe des
    Unkategorisierten bis dahin.
  YNABs gemeldeter Wert von A gehört nicht hinein: Niemand liest ihn, der laufende Vergleich (budgeting-q2h9k) misst
  gegen den frischen YNAB-Stand des gezeigten Monats.
- Ein Anker-Lauf im Dienst aus budgeting-r6c4t (`ReferenceWorker`, eigene Funktion neben `referenceStep`), höchstens
  einmal je Kalendertag Europe/Berlin, reines Lesen ohne Echo und ohne Übernahme. A ist der Vormonat des laufenden
  Monats. Ablauf:
  1. `FetchMonths` (Port aus budgeting-f9m2x), L ist der späteste Monat. Liegt L mehr als zwölf Monate hinter dem
     laufenden, kein Anker, Log-Zeile mit Grund und dem Satz, dass kein Anker entstand.
  2. `FetchMonth` für L, dann für jeden Monat von A bis L−1, am Ende für L erneut, je mit dem Abstand
     `fetchSpacing`. Weicht die zweite Lesung von L von der ersten ab (`sameYnabMonth`), hat sich YNAB während des
     Laufs geändert: kein Anker, Log-Zeile, nächster Versuch bei der nächsten Prüfung. Jede Zuweisung und jede
     Änderung einer Überziehung zwischen A und L ändert C(L) und damit YNABs Wert für L.
  3. C(A) mit `endOfMonthToBeBudgeted` (budgeting-f9m2x) über die Monate A bis L. Ist C(A) nicht gerechnet (etwa
     keine eindeutige Inflow-Kategorie in einem Monat zwischen A+1 und L), kein Anker, Log-Zeile mit Grund.
  4. Anhängen, wenn für A noch kein Anker da ist oder C(A), ein Verfügbar je Kategorie oder der Wert für
     Unkategorisiertes vom jüngsten Anker des Monats abweicht. Ändern sich nur L, gemeldet(L) oder die Summen der
     Rückrechnung bei gleichem C(A), entsteht kein Anker; die fünf Werte im jüngsten Anker beschreiben dann den
     Lesezeitpunkt dieses Ankers, nicht den letzten Lauf. Es gilt der jüngste Anker des jüngsten Monats.
  5. Trägt L Zugewiesen, Aktivität oder ein negatives Verfügbar, eine Log-Zeile ohne Betrag, die den Fall nennt
     („letzter YNAB-Monat trägt Zugewiesen, Lesart ungeprüft“); der Anker wird trotzdem geschrieben.
  Aufrufe je Lauf: `GET /months`, L zweimal und die Monate A bis L−1, im Normalfall (L = laufender + 1) fünf,
  höchstens 16. Der Dienst merkt sich den Berliner Tag des letzten vollständigen Anker-Laufs im Speicher der Schleife;
  nach einem Neustart läuft er am selben Tag höchstens einmal mehr. Ein Lauf mit YNAB-Fehler oder geänderter zweiter
  Lesung zählt nicht als vollständig und wird bei der nächsten Prüfung (`checkInterval`) wiederholt, nach 429 und 401
  mit der Wartezeit aus `nextDelay`.
- Die Kontrollsumme hängt nicht am Anker. Sie ist aus dem Kassenbuch abgeleitet und damit Zustand; für Monat A zeigt
  sie die Zeile `control-sum` des Ketten-Rücktests (budgeting-f9m2x), im laufenden Betrieb die Kette ab dem Anker
  (budgeting-q2h9k). So bleibt der Anker-Lauf ein reiner YNAB-Leser, und ein Fehler im Kassenbuch verzögert keinen
  Anker.
- Reine Funktion `balanceOfAnchor` in `Domain.fs`: der Startwert der Kette (`MonthBalance` des Monats A) aus dem Anker
  und den heutigen Summen bis zum Ankermonat. `EndOfMonthToBeBudgeted` ist C(A) aus dem Anker. Die Differenz zwischen heutiger
  Summe und Bezugssumme wird nachgeführt:
  - Verfügbar je Kategorie um die Differenz bei Aktivität und Soll,
  - Unkategorisiertes um seine Differenz,
  - Zu verteilen um die Differenz bei den Zuflüssen, abzüglich der Differenz beim Soll über alle Kategorien.
- Das Laden der heutigen Summen (Soll, Aktivität, Zuflüsse aus dem Kassenbuch, Unkategorisiertes aus der Abfrage von
  ledger-w3n8d) als Port in `QueryHandlers.fs`.
- Die Faltung des Monats, die Listen der Ereignisse aus YNAB und die Historie ignorieren den neuen Fall.

## Acceptance criteria
- [ ] GIVEN kein Anker für den November, WHEN der Lauf den November liest, THEN entsteht genau ein
      `BudgetAnchoredFromYnab` mit allen nicht-internen Kategorien (auch ausgeblendete und gelöschte), C(A), den fünf
      Werten der Rückrechnung, Inflow-Id, dem Wert für Unkategorisiertes und den Bezugssummen (Handler-Test,
      In-Memory-SQLite, Ports statt YNAB).
- [ ] Startwert aus der Rückrechnung (Fall aus der Probe, erfundene Zahlen): GIVEN YNAB meldet für A 0, im laufenden Monat B
      wurden 200 zugewiesen, in B+1 140, und L = B+2 meldet −40, THEN trägt der Anker C(A) = 300. Mit einer Überziehung von −50
      im laufenden Monat und L = laufender + 1 trägt er ebenfalls das C(A) der Kette (Handler-Test).
- [ ] Lesart von L: Mit einer Überziehung im laufenden Monat trägt der Anker mit L = laufender + 1 und mit
      L = laufender + 2 (leerer Zwischenmonat, gleiche übrige Monate) dasselbe C(A) (Handler-Test).
- [ ] Die fünf Werte der Rückrechnung ergeben C(A): gemeldet(L) − Zuflüsse + Zugewiesen − Überziehungen = C(A)
      (Domain-Test an der Funktion, die das Ereignis baut).
- [ ] Gemischter Stand: GIVEN die zweite Lesung von L weicht von der ersten ab (Port liefert beim zweiten Aufruf ein
      anderes `to_be_budgeted`), THEN entsteht kein Ereignis, das Log nennt den Grund, und die nächste Prüfung am
      selben Tag läuft erneut (Handler-Test).
- [ ] GIVEN ein Anker für den November, WHEN derselbe Stand erneut gelesen wird, THEN entsteht kein zweites Ereignis.
      WHEN sich ein Verfügbar oder C(A) geändert hat, THEN entsteht ein neues Ereignis, und das Lesen des jüngsten
      Ankers liefert dieses. WHEN sich nur YNABs Wert für L durch eine Zuweisung in L geändert hat und C(A) gleich
      bleibt, THEN entsteht kein neues Ereignis.
- [ ] L mit Eingaben: GIVEN L trägt ein Zugewiesen, THEN nennt eine Log-Zeile ohne Betrag den Fall, und der Anker ist
      geschrieben.
- [ ] L mehr als zwölf Monate hinter dem laufenden: kein Ereignis, kein `FetchMonth`, Log-Zeile mit Grund. Fehlt die
      Inflow-Kategorie in einem Monat zwischen A+1 und L: kein Ereignis, Log-Zeile mit Grund.
- [ ] Die Bezugssummen stimmen mit dem Kassenbuch und dem Soll zum Lesezeitpunkt überein: GIVEN Buchungen und
      Zuweisungen in zwei Monaten bis zum Ankermonat und eine Buchung danach, THEN zählen nur die bis zum Monatsende
      des Ankermonats.
- [ ] Ohne Änderung seit dem Lesen liefert `balanceOfAnchor` genau die Werte aus dem Anker: Verfügbar je Kategorie,
      Unkategorisiertes und C(A) als Zu verteilen (Domain-Test).
- [ ] Nachträgliches Kategorisieren: GIVEN ein Anker für den Oktober mit Verfügbar(K) = 50 und Unkategorisiertem −10,
      WHEN die Buchung danach die Kategorie K bekommt, THEN liefert `balanceOfAnchor` Verfügbar(K) = 40 und
      Unkategorisiertes 0, und die Kette ergibt für den November Vortrag(K) = 40 und ein um 10 höheres Zu verteilen
      als mit dem unveränderten Anker (Domain-Test).
- [ ] Späte Buchung: GIVEN ein Anker für den Oktober, WHEN danach eine Buchung von −15 in K mit Datum im Oktober ins
      Kassenbuch kommt, THEN ist Verfügbar(K) im Startwert um 15 niedriger.
- [ ] Späte Zuweisung: GIVEN ein Anker für den Oktober, WHEN das Soll von K im Oktober danach um 20 steigt, THEN ist
      Verfügbar(K) im Startwert um 20 höher und Zu verteilen um 20 niedriger.
- [ ] Codec-Rundlauf des Ereignisses: Encode, Decode, gleich.
- [ ] Ein Anker ändert weder das Soll noch offene Rückschreibungen noch die Allgemeine Historie (Handler-Test über
      Faltung und `getBudgetHistory`).
- [ ] Der Lauf nimmt keine Monatssperre und ruft nie `observeMonth` auf.
- [ ] Aufrufe (Uhr als Parameter): Ein vollständiger Lauf ruft `FetchMonths` einmal, `FetchMonth` für L zweimal und
      je einmal für A bis L−1, im Normalfall fünf Aufrufe. Eine zweite Prüfung am selben Berliner Tag ruft YNAB nicht.
      Am nächsten Tag läuft er wieder. Nach einem Lauf mit 429 läuft er am selben Tag erneut, frühestens nach
      `nextDelay`.
- [ ] Der Live-Anschluss jedes Ports ist benannt und per Verhalten belegt (Test-Doktrin Punkt 3).
- [ ] Alle Zahlen und Namen in Tests sind erfunden.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.
- [ ] Nach dem Deploy: Der Conductor prüft am Log, dass der Anker für den November steht, und vergleicht C(A) mit der
      Zeile `control-sum` des Novembers aus dem Ketten-Rücktest (budgeting-f9m2x). Eine Abweichung nennt er Roman mit
      Grund. Das Ergebnis steht in den Notes. [human-eye]

## Notes
- Deploy-Ziel 22.12.2026. Der Anker für den November muss vor dem 1. Januar liegen, der für den Dezember entsteht am
  1. Januar, der für den Januar am 1. Februar, dem letzten Tag mit YNAB.
- **Stand nach der Probe budgeting-t6w3b** (Bericht `research/ynab-zu-verteilen-ueber-monatsgrenzen-2026-12-05.md`,
  Abschnitt „Der Stand am Monatsende C(A) für den Anker“, ADR 0107 Nachtrag 2026-12-05 zur Probe; Roman hat der
  Empfehlung zugestimmt): Der Anker trägt C(A), zurückgerechnet ab YNABs letztem Monat L. Das Zurückrechnen aus dem
  laufenden Monat fällt weg (traf in vier von zehn Ständen nicht). Die Kontrollsumme bleibt Selbstprüfung, weil sie an
  den Salden aus dem Kassenbuch seit Beginn hängt und jede alte Lücke erbt.
- Abweichung vom Bericht: Der Bericht rechnet mit drei Aufrufen je Tag (L aus den Zahlen von `GET /months`). Diese
  Task liest L per `GET /months/{L}`, weil `YnabClient.getMonths` nur die Monatsschlüssel dekodiert und die Zuflüsse
  aus der Inflow-Kategorie kommen, und liest L am Ende erneut, damit kein gemischter Stand zum Startwert wird; daher
  fünf im Normalfall. Das Kriterium „höchstens ein `FetchMonth` je Tag“ ist ersetzt. Die Grenze für L liegt bei
  laufender + 12, weil der Anker für den Januar am 1. Februar, dem letzten Tag mit YNAB, nicht ausfallen darf.
- Abweichung von der Anregung des Conductors: Die Kontrollsumme vergleicht nicht der Anker-Lauf, sondern wie bisher
  der Ketten-Rücktest und der laufende Vergleich (siehe What).
- Warum die fünf Werte der Rückrechnung im Ereignis stehen: Nach dem 1. Februar gibt es YNABs Monate nicht mehr. Mit
  den fünf Werten ist der Startwert des Geldes aus dem Ereignis allein nachvollziehbar (ADR 0083: das Ereignis trägt,
  was seine Folgen brauchen). Die Werte je Monat bleiben im Log und in der Referenz.
- Welcher Monat L ist und ob eine Überziehung in L in C(L) zählt: siehe Begriffe und Notes in budgeting-f9m2x. Kurz: Ist P der
  letzte Monat mit Eingaben, ist C ab P+1 gleich, und YNABs Fenster reicht immer bis mindestens P+1; beide Lesarten von
  L ergeben dasselbe C(A). Im Normalfall hat L keine Eingaben. Die Kriterien zu L decken beides ab.
- Die Funktion `endOfMonthToBeBudgeted`, das Feld `MonthBalance.EndOfMonthToBeBudgeted` und der Port `FetchMonths`
  kommen aus budgeting-f9m2x.
  Deshalb hängt diese Task seit dem 2026-12-05 an budgeting-f9m2x.
- Geschrieben wird der Anker ab dieser Task. `balanceOfAnchor` hat in dieser Task nur Tests als Aufrufer, gelesen
  wird der Anker in der Produktion erst vom laufenden Vergleich (budgeting-q2h9k) und später von der Umschaltung. Das
  README-Delta sagt das ausdrücklich (CLAUDE.md, Abschnitt README-Deltas: jeder Satz beschreibt, was der Code nach
  dieser Task in der Produktion tut).
- Annahme beim Nachführen: Die Differenz wird im Ankermonat angesetzt. Betrifft eine späte Änderung einen früheren
  Monat und lag die Kategorie dazwischen im Minus, weicht das von YNABs Neurechnung ab. Solange YNAB läuft, ersetzt
  der tägliche Lauf den Anker ohnehin.
- Unkategorisiertes am Monatsende: geklärt durch die Probe budgeting-n4k8s (ADR 0107, Nachtrag 2026-12-04).
- Eigener Stream statt Monats-Stream: Der Anker soll weder an der Sperre je Monat noch an der Faltung des Solls
  hängen (ADR 0107, Alternatives).
- Roman hat den Schnitt am 2026-12-04 bestätigt.
- **Befund aus dem ersten Lauf des Ein-Schritt-Rücktests in der Produktion (2026-12-05, budgeting-r6c4t):** YNAB meldet
  `to_be_budgeted` für jeden abgeschlossenen Monat als 0, nur der laufende Monat trägt einen Wert (Einzelheiten in
  budgeting-f9m2x und budgeting-t6w3b). Der Anker liest den Vormonat, also einen abgeschlossenen Monat. YNABs
  gemeldeter Wert wäre damit 0, obwohl am Monatsende Geld bereitlag. Deshalb trägt der Anker C(A).
- Entschieden (Roman, 2026-12-05): Der Anker wird auch dann geschrieben, wenn die Kontrollsumme für den Ankermonat
  abweicht, auch am 1. Februar 2027 für den Januar. Der Anker hängt nur an YNABs Zahlen. Die Abweichung steht in der
  Zeile `control-sum` und im Log und wird vor der Umschaltung erklärt.
- Entschieden (Roman, 2026-12-05): budgeting-f9m2x wird nicht geteilt, diese Task läuft danach.

## Outcome

Gebaut: der Anker aus YNABs Vormonat als Ereignis, der tägliche Anker-Lauf im Dienst „YNAB-Referenz“, die Bezugssummen und `balanceOfAnchor`.

- `src/Server/Budgeting/Domain.fs`: Typen `BudgetAnchor`, `AnchoredCategory`, `AnchorDerivation` und `AnchorTotals`. Dazu `anchorOf` (C(A) über `endOfMonthToBeBudgeted`, die fünf Werte der Rückrechnung, Kategorien außer `internal`, Unkategorisiertes), `anchorChanged`, `balanceOfAnchor` und `previousMonthKey`. Der Payload-Typ liegt in `Domain.fs`, weil `Domain.fs` vor `Events.fs` kompiliert und `balanceOfAnchor` ihn liest. `Events.fs` führt ihn als Alias.
- `src/Server/Budgeting/Events.fs`: `AnchorStream` (`budgeting:anchor:<YYYY-MM>`), der Fall `BudgetAnchoredFromYnab` (Actor `YnabMirror`, Schema 1) mit Codec und `EventTypes.anchored`. `Assignments.applyEvent` ignoriert den Fall.
- `src/Server/Budgeting/Persistence.fs`: `appendAnchorOn/With`, `queryLatestAnchorOfMonthOn` und `loadLatestAnchorOfMonthWith` (für den Vergleich im Lauf), `queryLatestAnchorOn` und `loadLatestAnchorWith` (der jüngste Anker des jüngsten Monats, ohne Aufrufer in der Produktion bis budgeting-q2h9k), `loadMonthEventsUntilWith` (übernommene Monate bis A).
- `src/Server/Budgeting/QueryHandlers.fs`: `anchorTotalsWith` als Port für die Summen bis zum Ankermonat (Soll aus der Faltung, Kassenbuch-Aktivität ab der ersten Buchung, Zuflüsse, Unkategorisiertes). Neues Feld `LedgerInputPort.FirstEntryDate`, live `Ledger.Persistence.loadFirstEntryDate` in `Api.liveLedgerInputPort`.
- `src/Server/Budgeting/ReferenceWorker.fs`: `AnchorPort` (Feld `Anchor` im `ReferencePort`, gebaut in `referencePortWith`), `anchorStep`, `AnchorOutcome`, `anchorRunComplete`, `anchorDelayAfter` und `anchorLogLine`. `runWith` führt den Anker-Lauf nach dem Lauf der Referenz aus und merkt sich den Berliner Tag des letzten vollständigen Laufs. Gewartet wird das Kürzere aus beiden Wartezeiten.
- Tests: `src/Tests/BudgetAnchorTests.fs` mit 21 Fällen, je Kriterium mindestens einer. Domain: fünf Werte, `balanceOfAnchor` ohne Änderung, nachträgliches Kategorisieren mit Kette, späte Buchung, späte Zuweisung, Codec-Rundlauf. Handler mit In-Memory-SQLite, Fake-YNAB und Fake-Kassenbuch: erster Anker, C(A) = 300, Lesart von L mit Überziehung, gemischter Stand, kein zweiter Anker und neuer Anker, L mit Zugewiesen, L zu weit, fehlende Inflow-Kategorie, Bezugssummen-Abgrenzung, Faltung und Historie unverändert ohne YNAB-Stand, Aufrufe je Tag, 429. In `BudgetBalanceChainTests.fs` schaltet `portOf` den Anker-Lauf über fehlende Settings ab, damit die Tests der Referenz ihre Aufrufzahlen behalten. `StructureGuardTests.fs`: Wächter und Gegenbeweis für `FirstEntryDate`.
- Live-Anschluss (Test-Doktrin Punkt 3): `referencePortWith` baut `Anchor` aus den Live-Fassungen (`loadLatestAnchorOfMonthWith`, `appendAnchorWith`, `anchorTotalsWith` mit `loadMonthEventsUntilWith`), und die Lauf-Tests laufen über `referencePortWith`. `Api.liveReferencePort` und `Program.fs` sind unverändert und weiter bewacht. `liveLedgerInputPort.FirstEntryDate` deckt der Wächter `findMissingApiWirings` mit Mutante ab.
- Gegenproben (von Hand, danach zurückgesetzt): Ohne die Tagessperre in `runWith` wird „ein vollständiger Lauf ruft fünf Mal …“ rot. Ohne beide Abgrenzungen der Monate in `anchorTotalsWith` wird „die Bezugssummen zählen … nicht danach“ rot. Allein die Monatsliste bis A zu verlängern bleibt grün, weil `total` zusätzlich auf Tage bis zum Monatsende filtert.
- Gate: `./verify.sh` ergab `VERIFY: PASS` (dotnet 6198 grün, node 458 grün), ohne Wiederholung.
- README-Delta mit `npm run check:readme-delta -- --bc budgeting` geprüft: Exit 0, „Ganz nachlesen: keine Einträge“.

Vom Worker entschieden (Nachtrag-Vorschläge für die Prüfliste, Punkt b):
1. Scheitert der Lauf der Referenz an YNAB (auch 429, 401 oder fehlende Settings), läuft der Anker in dieser Prüfung nicht. Vorher: in der Task offen. Nachher: der nächste Versuch kommt mit der nächsten Prüfung. Grund: nach 429 nicht sofort weitere Aufrufe.
2. Kein Anker wegen L zu weit hinten, nicht gerechnetem C(A) oder L ≤ A zählt als vollständiger Lauf: am selben Tag kein neuer Versuch. Die Task sagte nur für YNAB-Fehler und gemischten Stand, dass der Lauf nicht vollständig ist.
3. Kennt YNAB einen der Monate A bis L−1 nicht (404), gilt das als YNAB-Fehler: nicht vollständig, neuer Versuch bei der nächsten Prüfung.
4. Die Bezugssummen fragen außer den Kategorien des Ankers auch die ab, die das Kassenbuch kennt, und die aus dem Soll. So zählt auch eine Kategorie ohne Wert im Anker. `balanceOfAnchor` setzt für sie nur die Differenz an.
5. Der Startwert aus `balanceOfAnchor` hat einen leeren Vortrag. `stepMonth` braucht vom Vormonat nur Verfügbar und den Stand am Monatsende.

Kann-Sammlung:
- `anchorTotalsWith` lädt beim Anhängen alle Kassenbuch-Buchungen ab der ersten Buchung. Das passiert höchstens einmal am Tag, die Last ist aber nicht gemessen.
- Ist der Anker unverändert, steht täglich die Log-Zeile „YNAB-Anker für … unverändert“ im Log. Sie könnte entfallen.
