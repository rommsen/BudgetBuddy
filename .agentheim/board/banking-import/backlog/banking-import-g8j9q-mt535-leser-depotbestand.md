---
id: banking-import-g8j9q
title: "MT535 lesen: Depotbestand (Positionen mit ISIN, Stückzahl, Kurs, Kurszeitpunkt, Wert, Einstand) aus dem rohen Dokument der Bank"
status: backlog
type: feature
context: banking-import
created: 2026-12-18
completed:
depends_on: [banking-import-vypb5]
blocks: []
tags: [mt535, depot, parser, backend]
related_adrs: [0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
BB liest die Dokumente der Bank selbst (Anticorruption Layer, ADR 0102 Punkt 3, ADR 0117 Punkt 4).

## What
Reiner F#-Leser. Er liest den Stichtag (`:98C::STAT`), je `FIN`-Block ISIN, WKN und Name (Latin1) aus `:35B:`, Stückzahl `:93B::AGGR//UNIT`, Kurs `:90B::MRKT` oder `:90A:`, Handelsplatz `:94B::PRIC`, Kurszeitpunkt `:98C::PRIC` (ersatzweise `:98A`), Positionswert `:19A::HOLD` und Einstandskurs aus `:70E::HOLD` (zweite Zeile mit führendem Kennzeichen vor dem Kurs), dazu den Gesamtwert `:19A::HOLP`. Ergebnis ist ein `DepotHoldings`.

## Acceptance criteria
- [ ] Expecto-Tests mit synthetischen MT535: erfundene ISIN mit gültiger Prüfziffer, Bruchstücke, `:90A:`, ohne `:98C::PRIC`, Umlaute, zwei Teile.
- [ ] Fehlen ISIN oder Stückzahl, ist das ganze Dokument unlesbar, mit festem Satz ohne Inhalt.
- [ ] Weicht die Summe der Positionswerte vom Gesamtwert ab, steht nur eine Log-Zeile ohne Werte.
- [ ] Der Decoder ist an den Kontraktdateien aus `banking-import-vypb5` geprüft.
- [ ] Das Format von `:70E::HOLD` ist im Test mit einem anonymisierten Beispiel festgehalten.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).
