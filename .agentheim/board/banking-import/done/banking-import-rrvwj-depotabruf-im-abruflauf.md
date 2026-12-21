---
id: banking-import-rrvwj
title: "Depotabruf im Abruflauf: nach den ING-Konten je gewähltem Depot `/v1/holdings`, Depotbestand je Tag an das Kassenbuch, unbekannte Papiere ins Auffangkonto, Summe der Positionswerte als Bankstand der Depot-Konten"
status: done
type: feature
context: banking-import
created: 2026-12-18
completed:
depends_on: [banking-import-vypb5, banking-import-g8j9q, ledger-zjh7n, banking-import-h6qw5]
blocks: []
tags: [abruf, ing, depot, bankstand, backend]
related_adrs: [0117, 0016, 0102, 0103, 0114]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Bestand und Kurse kommen nur beim Abruf, der Verlauf entsteht aus den Tagesbeständen (ADR 0117 Punkt 4 und 6). Ohne
diesen Schritt bleiben die Depots aus banking-import-h6qw5 leer und der Bankvergleich zeigt sie nicht.

## What
**Abruf (banking-import)**
- `FintsSidecarClient.fetchHoldingsWith endpoint userId pin depotNumber` (neu, Muster `fetchStatementsWith`) ruft
  `POST /v1/holdings`; das Urteil fällt `judgeHoldings`, gelesen wird mit `Mt535.readParts` (beides aus
  banking-import-g8j9q).
- Im ING-Lauf (`runIngFetchWith`) nach den Importkonten je Depot aus `ing_depots` (Settings aus banking-import-h6qw5)
  ein Aufruf, unter derselben Anmeldesperre (`LoginGate`) und mit denselben Zugangsdaten. Reihenfolge ADR 0103: Konten,
  Depots, dann Comdirect.
- Das Depot wird nur gefragt, wenn die Anmeldung im selben Lauf belegt gelungen ist (ein Konto bekam ein beurteiltes
  Ergebnis). Lehnt die ING die Anmeldung bei einem Konto ab, bleibt jedes Depot `NotAsked`. Hat die ING kein
  Importkonto, ist das erste Depot der erste Aufruf; lehnt die ING dort die Anmeldung ab, greift die Sperre wie bei einem
  Konto (`IngLoginBlock`), die übrigen Depots bleiben `NotAsked`.
- Scheitert ein Depot (Ablehnung im Auftrag, unbekanntes Depot, Zeitüberschreitung, unlesbares MT535), gelten die Konten;
  das Problem steht im `BankFetch` der ING als fester Satz ohne Inhalt. `IngDepotNotFound` (kein 9xxx im Auftrag) und
  `IngOrderRejected` (9xxx im Auftrag, auch mit `depotFound: false`, Vertragsdatei `holdings-abgelehnt.json`) haben
  verschiedene Sätze.
- Liefert `Mt535.consistencyLogLine` einen Satz, schreibt der Lauf ihn ins Server-Log. Sonst steht kein Bestand im Log
  (keine ISIN, Stückzahl, kein Wert, keine Depotnummer).
- `ingIsSetUpWith` gilt mit Kennung, PIN und mindestens einem Importkonto oder einem gewählten Depot.

**Übergabe an das Kassenbuch (ledger)**
- Befehl „Depotbestand beobachten“ (Muster `recordBankBalance`) mit Depot-Id, Abrufzeitpunkt und den gelesenen
  Positionen (ISIN, WKN, Name, Stück, Kurs, Kurszeitpunkt, Wert, Einstandskurs) samt Stichtag und Gesamtwert.
- Ablauf im Befehl, unter der Schreib-Sperre: erst `recordDepotSecurities` (unbekannte ISIN ins Auffangkonto mit Marke
  „neu“, ledger-zjh7n), dann der **Depotbestand** in `depot_snapshots` und `depot_positions` (Zustand, ADR 0083; UNIQUE
  Depot und Kalendertag Europe/Berlin des Abrufs, der jüngste Lauf des Tages ersetzt den Tag, alle Tage bleiben für den
  Verlauf), dann je Konto des Depots die Summe der Positionswerte seiner ISINs als **Bankstand** (Datum der Stichtag).
  Ein Konto des Depots ohne Position im Bestand bekommt Bankstand 0.
- Kein Ereignis, keine Buchung: die Bewertungsbuchung kommt mit ledger-nwd34.
- Zeitzone und Uhr kommen als Parameter.

## Acceptance criteria
- [ ] Tests mit Ports ohne Netz: Erfolg (Bestand gespeichert, Bankstand je Konto); Anmeldung beim Konto abgelehnt
      (Depot `NotAsked`, kein Aufruf an `/v1/holdings`); Depot scheitert (Konten gebucht, Problem im `BankFetch`); nur
      Depot ohne Importkonto (Depot ist der erste Aufruf); Anmeldung beim Depot abgelehnt (Sperre gesetzt).
- [ ] `IngDepotNotFound` und `IngOrderRejected` erscheinen im Lauf mit verschiedenen Sätzen; `depotFound: false` mit
      9xxx im Auftrag ist eine Ablehnung (Vertragsdatei `holdings-abgelehnt.json`).
- [ ] Kassenbuch, Handler-Tests mit In-Memory-DB: zweiter Lauf am selben Tag ersetzt den Tagesbestand, ein Lauf am
      nächsten Tag legt einen zweiten an; unbekannte ISIN landet im Auffangkonto mit Marke „neu“ und zählt zu dessen
      Bankstand; Bankstand je Konto ist die Summe seiner Positionswerte; Konto ohne Position bekommt 0; Tagesgrenze nach
      Europe/Berlin (Abruf kurz nach Mitternacht).
- [ ] Der Bankvergleich (`getBankComparison`) zeigt die Depot-Konten mit ihrem Bankstand.
- [ ] Liefert `Mt535.consistencyLogLine` einen Satz, steht er im Log; ein Test prüft, dass das Log sonst keine ISIN,
      Stückzahl, keinen Wert und keine Depotnummer enthält.
- [ ] `ingIsSetUpWith`: mit Depot und ohne Importkonto eingerichtet (Test), ohne beides nicht.
- [ ] Live nur hinter `RUN_INTEGRATION_TESTS` (`src/Tests/NetworkCallGuardTests.fs` bleibt grün).
- [ ] README_DELTA für banking-import und ledger, `npm run check:readme-delta` je mit Exit 0; die Sätze „ohne Aufrufer
      bis banking-import-rrvwj“ aus ledger-zjh7n und banking-import-g8j9q sind nachgezogen.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten) mit Nachträgen, ADR 0103 (Abruflauf), ADR 0114 Punkt 1 (Depot-Konten
mit Bankstand), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures
oder Doku (Repo öffentlich); die Fixtures nehmen die erfundenen ISINs aus `fints-sidecar/contract/holdings-ok.json`.

Verfeinert 2026-12-20 abends gegen `main` (e5f81bfd). Gegenüber der ersten Fassung: `ingIsSetUpWith` kommt aus
banking-import-h6qw5 hierher (erst mit dem Abruf hat ein Depot ohne Importkonto eine Wirkung); der Fall „nur Depot,
kein Importkonto“ ist festgelegt; unbekannte Papiere gehen vor dem Bankstand durch `recordDepotSecurities`; ein Konto
ohne Position bekommt Bankstand 0. Backend only, keine sichtbare Änderung außer den Depot-Konten im Bankvergleich
(vorhandene Ansicht), deshalb keine Skizze.

Abhängigkeit banking-import-h6qw5 liefert `ing_depots` und das eingerichtete Depot; solange h6qw5 nicht gebaut ist,
startet `work` diese Task nicht.

## Outcome

Depotabruf im Abruflauf gebaut, nur Server, ohne Änderung an `src/Shared` (keine Fixtures betroffen).

- Abruf (`src/Server/Ing/FintsSidecarClient.fs`): `fetchHoldingsWith endpoint userId pin depotNumber` ruft `POST /v1/holdings`, Urteil `judgeHoldings`.
- Lauf (`src/Server/Ing/IngImport.fs`): `runIngFetchWith` liest die gewählten Depots (`IngSettings.readChosenDepotIdsWith`, neu; Depotnummer über `IngSettingsPorts.LoadDepots`) und fragt sie nach den Konten unter demselben `IngLoginGate` (`fetchAccountsThenDepots`, gemeinsame Schleife `fetchInTurn`). Ein Depot wird nur gefragt, wenn der Kontenteil ohne `StopRun` durchlief und ein Konto die Anmeldung belegt (`Step.LoginProven`, `provesLogin`); ohne Importkonto ist das erste Depot der erste Aufruf, Ablehnung setzt die Sperre über `recordLoginRejectionWith` mit `/v1/holdings`. Neue Typen `IngDepotFailure`, `IngDepotOutcome`, `IngFetchRan` trägt jetzt Konten und Depots; feste Sätze in `ingDepotFailureText` („Depotbestand nicht abgerufen: …“ mit dem Satz aus `sidecarErrorText`, `IngDepotNotFound` und `IngOrderRejected` verschieden), `ingBankOutcomeOf` hängt die Depot-Sätze an. `consistencyLogLine` geht ins Log, sonst nur feste Sätze und Zahlen. `observationOf` (rein) übersetzt `Mt535.DepotHoldings` ohne Handelsplatz. `ingIsSetUpWith` gilt mit Importkonto oder gewähltem Depot. Neuer Port `IngImportPorts.RecordDepotHoldings`, im Server `Ledger.CommandHandlers.recordDepotHoldings liveBerlinZone.Value` (`src/Server/Api.fs`, Strukturwächter `ingFetchRunWiringGuardTests` erweitert, Gegenbeweise: Port ersetzt, Zone UTC).
- Kassenbuch: `Ledger.Depot` (rein) mit `HoldingPosition`, `DepotHoldingsObservation`, `depotDayOf`, `holdingTimeToUtc`, `depotAccountsOf`, `depotAccountBalances`; `CommandHandlers.recordDepotHoldings` unter der Schreib-Sperre: Zuordnung wie `recordDepotSecurities` (dafür intern `recordDepotSecuritiesUnguarded`, die Sperre ist nicht wiedereintrittsfähig), dann `Persistence.saveDepotSnapshot` (Tabellen `depot_snapshots` und `depot_positions` wie in der Task benannt, Schlüssel Depot und Berliner Tag, Bestand und Bankstände in einer Transaktion), `Persistence.loadDepotSnapshots` (heute nur Tests).
- Eigene Festlegungen (Task offen): nach einem unklaren Kontofehler (`StopRun`) wird kein Depot gefragt, auch wenn ein früheres Konto die Anmeldung belegt hat (Leitlinie „kein zweiter Versuch nach Unklarheit“); hat eine Position keinen Wert oder eine andere Währung, bekommt ihr Konto keinen neuen Bankstand (der alte bleibt); der Zeitpunkt des Bankstands ist der Stichtag in Berliner Zeit nach UTC, ohne Stichtag der Abrufzeitpunkt; eine Id aus `ing_depots`, die das Kassenbuch nicht kennt, wird mit Logzeile übersprungen.
- Tests (22 neu): `src/Tests/IngImportTests.fs` Liste „ING-Abruf: Depotbestand nach den Konten“ (11, echter Kassenbuch-Befehl auf In-Memory-DB, gefälschter Dienst mit den Vertragsdateien): Erfolg mit Bestand und Bankstand 1545,96 am Auffangkonto, Log ohne ISIN/Stück/Wert/Depotnummer, Summenabweichung im Log, Anmeldung beim Konto abgelehnt, Konto-Timeout, ING nicht erreicht (je Depot `NotAsked`, kein `/v1/holdings`), Depot scheitert (Konto gebucht, Problem im `BankRan`), unlesbares MT535 und nächstes Depot, nur Depot als erster Aufruf, Ablehnung beim Depot (Sperre, zweites nicht gefragt), unbekannt gegen abgelehnt (`holdings-abgelehnt.json`), `ingIsSetUpWith`. `src/Tests/LedgerDepotHoldingsTests.fs` (neu, 11): rein Tagesgrenze, Stichtag, Summe je Konto, Konto ohne Position 0, Position ohne Wert; Befehl: Bestand wie übergeben, unbekannte ISIN mit Marke „neu“ zählt zum Auffangkonto, Konto ohne Position 0, Ersetzen am selben Tag und zweiter Tag, Abruf 00:10 Berlin, `getBankComparison` zeigt beide Depot-Konten, unbekanntes Depot. Bestehende Tests auf `IngFetchRan (konten, depots)` und den neuen Port umgestellt.
- Gegenprobe (lokal, zurückgedreht): `askDepots = true` macht 3 Lauf-Tests rot, `depotDayOf` ohne Zeitzone 2 Ledger-Tests.
- `./verify.sh`: VERIFY: PASS (dotnet 6628 grün, node 465 grün). Erster Lauf rot nur im Wächter infra-sdad8 (Schema-Init im Helfer `chooseDepots`), in die `testCase`-Closure verschoben.
- README_DELTA (banking-import, auch als Datei `.worktrees/.results/banking-import-rrvwj.delta-banking-import.iter-1.json`): `npm run check:readme-delta -- --bc banking-import --delta <Datei>` Exit 0; ersetzt **ING-Abruf**, **Depotbestand im FinTS-Sidecar**, **MT535-Leser**, **Depot wählen**, **Invariante ein Lauf, alle Banken**, neu **Depotabruf**; die Sätze „ohne Aufrufer … bis banking-import-rrvwj“ aus banking-import-vypb5, banking-import-g8j9q und banking-import-h6qw5 sind nachgezogen. Ganz nachlesen: keine Einträge.
- Weiteres Delta (BC ledger): `.worktrees/.results/banking-import-rrvwj.delta-ledger.iter-1.json` mit Handänderungen `.worktrees/.results/banking-import-rrvwj.hand-ledger.iter-1.md`; `npm run check:readme-delta -- --bc ledger --delta <Delta> --hand <Hand>` Exit 0 (Prüfung 8 für ledger-qj7tk erfüllt). Ersetzt Actor **Depotbestand aus `banking-import`**, **Bankstand**, **Zuordnung eines Papiers** (Sätze aus ledger-d3p7v und ledger-zjh7n), neu **Depotbestand** und *DepotbestandBeobachten* unter `## Key commands`. Ganz nachlesen: keine Einträge. Suche nach „rrvwj“ in allen READMEs und der Context-Map: Treffer nur in banking-import und ledger, beide im Delta.
- Handänderungen in der ledger-README (gilt nur für `--bc ledger`; `## Key commands` *PapiereAusDemAbrufZuordnen* und `## Relationships` **Downstream of (Depotbestand):**, dessen Anker „Downstream of“ zweimal vorkommt):
- ALT: Ohne Aufrufer in der Produktion bis banking-import-rrvwj.
  NEU: Aufrufer ist „Depotbestand beobachten“ (`recordDepotHoldings`, banking-import-rrvwj), das dieselbe Zuordnung unter seiner Schreib-Sperre ausführt; einzeln rufen `recordDepotSecurities` nur Tests.
- ALT: übergibt den Bestand per Befehl (ADR 0117 Punkt 4), erst ab banking-import-rrvwj.
  NEU: übergibt den Bestand per Befehl „Depotbestand beobachten“ (ADR 0117 Punkt 4, banking-import-rrvwj).
- Kann-Sammlung banking-import: `ingNotConfiguredText` („ING-Zugangsdaten oder Importkonten fehlen.“) nennt die Depots nicht.
- Kann-Sammlung ledger: bleibt der Bankstand eines Depot-Kontos wegen einer Position ohne Wert stehen, gibt es keine Logzeile; die neuen Tabellen heißen nach der Task `depot_snapshots`/`depot_positions` ohne das Präfix `ledger_` der übrigen Kassenbuch-Tabellen.
- Sichtbar: keine neue Ansicht; die Depot-Konten erscheinen mit Bankstand im vorhandenen Bankvergleich, sobald ein Lauf mit gewähltem Depot gelaufen ist.
- Conductor vor dem Integrieren: Satz im ledger-Delta (Bankstand) nach Hinweis des Verifiers korrigiert: den alten Bankstand lassen eine Position ohne Wert oder Positionen in verschiedenen Währungen stehen (Code: `depotAccountBalances`); eine Fremdwährung allein ergibt einen Bankstand in dieser Währung. `check:readme-delta` danach für beide BCs Exit 0.
- Verifier: PASS in Iteration 1 (`./verify.sh` VERIFY: PASS, dotnet 6628, node 465).
