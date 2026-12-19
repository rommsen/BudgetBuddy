---
id: banking-import-rrvwj
title: "Depotabruf im Abruflauf: nach den ING-Konten je gewähltem Depot HKWPD, Depotbestand je Tag an das Kassenbuch, Summe der Positionswerte als Bankstand der Depot-Konten"
status: backlog
type: feature
context: banking-import
created: 2026-12-18
completed:
depends_on: [banking-import-vypb5, banking-import-g8j9q, ledger-zjh7n, banking-import-h6qw5]
blocks: []
tags: [abruf, ing, depot, bankstand, backend]
related_adrs: [0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Bestand und Kurse kommen beim Abruf, der Verlauf entsteht aus den Tagesbeständen (ADR 0117 Punkt 4).

## What
Nach den ING-Konten je gewähltem Depot ein Aufruf `/v1/holdings`, nur nach einer im Lauf belegt gelungenen Anmeldung, sonst `NotAsked`. Lesen über `banking-import-g8j9q`, Übergabe per Befehl „Depotbestand beobachten“. `ledger` speichert `depot_snapshots` und `depot_positions` (UNIQUE Depot und Tag Europe/Berlin, der jüngste Lauf ersetzt den Tag) und schreibt je Depot-Konto die Summe seiner Positionswerte als Bankstand. Das Ergebnis steht im `BankFetch` der ING.

## Acceptance criteria
- [ ] Tests mit Ports ohne Netz: Erfolg, Ablehnung beim Konto (Depot nicht gefragt), Depot scheitert (Konten gelten), zweiter Lauf am selben Tag ersetzt den Tagesbestand.
- [ ] Der Bankvergleich zeigt die Depot-Konten.
- [ ] Live nur hinter `RUN_INTEGRATION_TESTS`.
- [ ] Kein Bestand im Log.
- [ ] `depotFound=false` mit einem 9xxx in `order` ist eine Ablehnung der Bank, kein unbekanntes Depot: BB meldet beides verschieden (Review-Fund zu banking-import-vypb5, Vertragsdatei `holdings-abgelehnt.json`).
- [ ] Das Urteil über die Antwort fällt `FintsSidecarClient.judgeHoldings`, gelesen wird mit `Mt535.readParts` (beides aus banking-import-g8j9q); `IngDepotNotFound` und `IngOrderRejected` erscheinen im Lauf verschieden.
- [ ] Liefert `Mt535.consistencyLogLine` einen Satz, schreibt der Lauf ihn ins Log (der Leser ist rein und loggt selbst nicht; Verifier-Hinweis zu banking-import-g8j9q).
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).
