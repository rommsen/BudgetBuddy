---
id: ledger-be7st
title: "Depot-Ansicht, Server: Lesesicht je Wertpapierkonto aus dem jüngsten Depotbestand, Kauf-Kandidat zu „nicht zugeordnet“ und Endpoint „Papier einordnen“"
status: done
type: feature
context: ledger
created: 2026-12-21
completed: 2026-12-21
depends_on: [banking-import-rrvwj, ledger-zjh7n, ledger-nwd34]
blocks: [ledger-qj7tk]
tags: [kassenbuch, depot, server, api]
related_adrs: [0117]
related_research: [depots-neben-budget-2026-12-18]
prior_art: [ledger-zjh7n, ledger-nwd34]
---

## Why
Die Depot-Ansicht (ledger-qj7tk) braucht Daten und einen Weg, „Papier einordnen“ auszulösen. Heute gibt es dafür keinen
Endpoint: `classifySecurity` und `loadDepotSnapshots` haben keinen Aufrufer in der Produktion, `unassignedTrade` liest nur
die Bewertung. Abgetrennt aus ledger-qj7tk beim Verfeinern am 2026-12-21, damit Server und Oberfläche je für sich prüfbar
sind.

## What
Eine Remoting-Lesesicht je Wertpapierkonto, der Kauf-Kandidat zum Befund „Kauf oder Verkauf nicht zugeordnet“ und ein
Endpoint für „Papier einordnen“. Keine Oberfläche; die baut ledger-qj7tk.

## Acceptance criteria
- [ ] Remoting-Lesesicht der Depot-Ansicht je Wertpapierkonto aus dem jüngsten Depotbestand des Depots, gefiltert auf die ISINs des Kontos (ein frisch eingeordnetes Papier erscheint sofort im neuen Konto, ohne neuen Abruf): je Position Name, WKN, ISIN, Stück, Kurs (je Stück oder in Prozent) mit Kurszeit, Wert, Einstand, Gewinn/Verlust absolut und in Prozent, Marke „neu“; dazu Summen, Datum der letzten nicht gelöschten Bewertung, Kurswert gegenüber Stand, Abruf mit den letzten vier Ziffern der Depotnummer (nie die ganze Nummer), und bei einem Konto im Budget der Befund „Kauf oder Verkauf nicht zugeordnet“ (`Ledger.Depot.unassignedTrade`, Papier, Stückdifferenz, Datum der Basis oder keins, Kauf-Kandidat oder keiner). `loadDepotSnapshots` hat damit seinen Aufrufer. Endpoint-Test über die Remoting-Pipeline.
- [ ] Einstand = Stück × Einstandskurs (`HoldingPosition.CostPrice`), bei Kurs in Prozent Nennwert × Einstandskurs / 100. Fehlt der Einstandskurs, zeigen Einstand und Gewinn/Verlust „–“ und die Summe lässt die Position dort aus.
- [ ] Endpoint „Papier einordnen“ ruft `Ledger.CommandHandlers.classifySecurity` (Validierung `validateSecurityClassification` an der API-Grenze, alle Fehler gesammelt); eine Ablehnung kommt als Liste konkreter Meldungen zurück. Endpoint-Test: „Vermögen“ nimmt die Marke weg, „Neues Konto“ legt ein Budget-Konto an, das danach in der Kontenliste (mit Budget-Achse) und in der Lesesicht mit seiner Position steht.
- [ ] Die Fable.Remoting-Fixtures in `scripts/*.test.mjs` sind im selben Schritt nachgezogen (neue Pflichtfelder, neue Endpoints).
- [ ] **Kauf-Kandidat** (rein, Server, Expecto): BB sucht seit der Basis-Bewertung (ohne Basis: alle Buchungen) auf Konten im Budget außer dem Depot-Konto selbst eine nicht gelöschte Buchung ohne Übertrag und ohne Split, deren Betrag in Gegenrichtung zu Stückdifferenz × aktuellem Wert je Stück passt, mit höchstens 2 % Abstand. Genau ein Treffer: die Lesesicht liefert Buchung und Konto, sonst keinen Kandidaten. Tests: ein Treffer, zwei Treffer, keiner, Treffer knapp über 2 %, Buchung mit Übertrag zählt nicht, Buchung vor der Basis zählt nicht.
- [ ] README ledger: „Papier einordnen“ und das Lesen des Depotbestands haben ihren Aufrufer (Endpoint), Sätze ohne Oberfläche sagen „angezeigt erst mit ledger-qj7tk“; „Kauf oder Verkauf nicht zugeordnet“ nennt Lesesicht und Kauf-Kandidat.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117, ledger-zjh7n (Papier einordnen), ledger-nwd34 (Bewertung, `Ledger.Depot.unassignedTrade`).
Entscheidung Roman 2026-12-21: „Zur Buchung ›“ nur bei genau einem Kandidaten, Toleranz 2 %. Keine echten Bestände,
ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich), ISINs in Tests mit Land XX und
gültiger Prüfziffer.

## Outcome

Server-Hälfte der Depot-Ansicht gebaut (ADR 0117 Punkt 5 und 7); die Oberfläche kommt mit ledger-qj7tk.

- **Lesesicht** `LedgerApi.getDepotAccountView: Guid -> Async<Result<DepotAccountView, string>>` (`src/Shared/Api.fs`, Typen `DepotAccountView`, `DepotPositionView`, `DepotPriceView`, `DepotTimeView`, `DepotFetchView`, `DepotUnassignedTradeView`, `DepotPurchaseCandidateView` in `src/Shared/Domain.fs`). Laden in `Ledger.QueryHandlers.getDepotAccountView` (Konto, Depot über `Ledger.Persistence.loadDepotIdOfAccount`, jüngster Bestand über `loadDepotSnapshots`, das damit seinen Aufrufer hat, Kontohistorie über `loadAccountHistory`, alle Buchungen nur bei einem Befund mit Wert je Stück); gerechnet rein in `Ledger.Depot.depotAccountView`. Positionen nach der heutigen Zuordnung (frisch eingeordnet steht sofort im neuen Konto), im Auffangkonto dazu ISINs ohne Zuordnung wie beim Bankstand. Ablehnungen: „Das Konto ist nicht bekannt.“, „Das Konto gehört zu keinem Depot.“.
- **Einstand** `Ledger.Depot.positionCost`: Stück × Einstandskurs, bei Kurs in Prozent Nennwert × Einstandskurs / 100, auf Cent. Ohne Einstandskurs `None` für Einstand und Gewinn/Verlust; Summe Einstand und Gewinn/Verlust nur über Positionen mit Einstand, Summe Wert über die mit Wert.
- **Befund** `Ledger.Depot.unassignedTradeGap` (nur im Budget): dieselbe Regel wie die Bewertung, dafür `unassignedTrade` in `unassignedQuantityChanges` (je ISIN die nicht gedeckte Stückdifferenz) und das Ja/Nein darüber zerlegt, Verhalten unverändert (Bewertungstests grün). Liefert Papier, Stückdifferenz, Tag der Basis oder keinen, Kauf-Kandidat oder keinen.
- **Kauf-Kandidat** `Ledger.Depot.purchaseCandidate` nach der Regel der Task, Toleranz `purchaseCandidateTolerance` = 2 %.
- **Papier einordnen** `LedgerApi.classifySecurity: SecurityClassificationInput -> Async<Result<SecurityClassifiedView, string list>>` (Wahl `ClassifyAsWealth` / `ClassifyIntoNewAccount name`, eigene Fallnamen, damit sie nicht mit `Ledger.Depot.KeepAsWealth` kollidieren), in `src/Server/Api.fs` auf `Ledger.CommandHandlers.classifySecurity` abgebildet, das `validateSecurityClassification` vor der Sperre ruft; Ablehnung als Liste aller Meldungen.
- Tests: `src/Tests/LedgerDepotViewTests.fs` (Einstand rein 3; Kauf-Kandidat rein 9: ein Treffer, zwei, keiner, genau 2 % und knapp darüber/darunter, Übertrag, vor der Basis und am Tag der Basis, ohne Basis, gelöscht/Split/Depot-Konto/außerhalb, Verkauf; Lesesicht rein 5; Endpoints über `Server.Api.ledgerApi` gegen die In-Memory-DB 4: „Vermögen“ nimmt die Marke weg, „Neues Konto“ steht mit Budget-Achse in `getLedgerAccounts` und mit seiner Position in der Lesesicht, Kandidat mit Buchung und Konto, gesammelte Ablehnung, unbekanntes Konto und Konto ohne Depot). `src/Tests/RemotingPipelineTests.fs`: „Papier einordnen und die Depot-Ansicht antworten über Api.webApp“ (JSON durch den echten Host, Position im neuen Konto, nur die letzten vier Ziffern, gesammelte Ablehnung). `src/Tests/RemotingEndpointNegativeTests.fs`: je eine Zeile für beide Endpoints.
- Fixtures: kein bestehender Record bekam ein Pflichtfeld, der Client ruft die neuen Endpoints noch nicht; keine Fixture in `scripts/*.test.mjs` betroffen (`test:scripts` lief voll, 539 grün).

Entscheidungen im Rahmen der Task:
- „seit der Basis-Bewertung“ heißt beim Kauf-Kandidaten Buchungsdatum ab dem Tag der Basis (einschließlich), weil ein Kauf am Bewertungstag nach dem Kurszeitpunkt sonst nie gefunden würde.
- Ohne aktuellen Wert je Stück (Papier ganz verkauft, Position ohne Wert) gibt es keinen Kandidaten.
- Bei mehreren Papieren mit Befund (im Budget-Konto nach Nachtrag 2026-12-19 nicht vorgesehen) nennt die Sicht das erste nach ISIN.
- Kurswert, Kurszeitpunkt und Kursänderung zählen wie die Bewertung nur Papiere ohne Marke „neu“; so ist „Kurswert gegenüber Stand“ der Betrag, den die nächste volle Bewertung bucht.
- Zusätzlich zur Task liefert die Sicht `PriceChangeSinceValuation` (Kurseffekt seit der letzten Bewertung auf die Stückzahl der Basis), den ledger-qj7tk für die Zeile „Davon Kursänderung, erwartet“ in `Card.bankDeviation` braucht, sowie `DepotId` (für „Papier einordnen“) und `CostPrice` je Position („<Betrag> je Stück“ im Detail).
- Depotnummern mit vier oder weniger Zeichen zeigen kein Ende (nie die ganze Nummer).

README ledger: Delta oben (Zuordnung eines Papiers, Depotbestand, Kauf oder Verkauf nicht zugeordnet ersetzt; Depot-Ansicht, Einstand, Kauf-Kandidat neu). `npm run check:readme-delta -- --bc ledger --delta <README_DELTA> --hand <dieses OUTCOME>` endet mit Exit 0. Ganz nachlesen: `## Key commands: PapierEinordnen` nachgezogen (Handänderung unten). Kein anderer BC nennt die Begriffe.

Handänderungen ledger:
- ALT: das Konto steht danach in der Sicht **Übertragsziele**. Ohne Aufrufer in der Produktion bis ledger-qj7tk.
  NEU: das Konto steht danach in der Sicht **Übertragsziele**. Aufrufer ist der Endpoint `LedgerApi.classifySecurity` (ledger-be7st, Eingabe `SecurityClassificationInput` mit `ClassifyAsWealth` oder `ClassifyIntoNewAccount`, Ablehnung als Liste aller Meldungen), angezeigt erst mit ledger-qj7tk.

Gate: `./verify.sh` im Worktree endet mit `VERIFY: PASS` (dotnet 6698 grün, node 539 grün).
