---
id: banking-import-rrvwj
title: "Depotabruf im Abruflauf: nach den ING-Konten je gewähltem Depot `/v1/holdings`, Depotbestand je Tag an das Kassenbuch, unbekannte Papiere ins Auffangkonto, Summe der Positionswerte als Bankstand der Depot-Konten"
status: backlog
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
