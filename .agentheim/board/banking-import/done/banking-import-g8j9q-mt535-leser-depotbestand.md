---
id: banking-import-g8j9q
title: "MT535 lesen: Depotbestand (Positionen mit ISIN, Stückzahl, Kurs, Kurszeitpunkt, Wert, Einstand) aus dem rohen Dokument der Bank"
status: done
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

## Outcome

Reiner F#-Leser für MT535 nach dem Muster des CAMT-Lesers (ADR 0117 Punkt 4 und 7, ADR 0102 Punkt 3), dazu das Urteil
über die Antwort von `/v1/holdings`. Beides hat noch keinen Aufrufer in der Produktion, der Anschluss kommt mit
banking-import-rrvwj.

- `src/Server/Ing/Mt535.fs` (neu): `readParts : byte[] list -> Result<DepotHoldings, Mt535ReadError>` liest jeden Teil
  als Latin-1, teilt in Felder (Folgezeilen gehören zum vorigen Feld) und Blöcke der obersten Ebene (`GENL`, `FIN`,
  `ADDINFO`); Felder in Unterblöcken eines `FIN` (`SUBBAL`, `FIA`) bleiben ungelesen. `DepotHoldings` = Stichtag
  (`:98C::STAT`, ersatzweise `:98A::STAT`), Positionen, Gesamtwert (`:19A::HOLP`). `DepotPosition` = ISIN (Format und
  Prüfziffer nach Luhn geprüft), WKN, Name (Zeilen von `:35B:` mit Leerzeichen verbunden), Stückzahl
  (`:93B::AGGR//UNIT`), Kurs (`PriceAmount` aus `:90B::MRKT`, `PricePercent` aus `:90A::MRKT`), Handelsplatz
  (`:94B::PRIC`), Kurszeitpunkt (`PricedAt` aus `:98C::PRIC`, `PricedOn` aus `:98A::PRIC`), Wert (`:19A::HOLD`),
  Einstandskurs (zweite Zeile von `:70E::HOLD`: Kennziffer, Kurs, `+`, Währung; eine andere Form lässt ihn leer).
  Fehlt ISIN oder Stückzahl, ist die ISIN ungültig, ist ein gelesenes Feld unlesbar, ist ein Block offen oder fehlt
  `GENL`, ist der ganze Abruf unlesbar mit festem Satz aus `describeError` (ohne Inhalt, bei unlesbarem Feld nur das
  Kennzeichen). `consistencyLogLine` liefert bei abweichender Summe der Positionswerte einen festen Satz ohne Werte.
- `src/Server/Ing/FintsSidecarClient.fs`: `judgeHoldings` (Teile aus Base64, 9xxx im Auftrag bleibt
  `IngOrderRejected`, nur ohne Ablehnung `depotFound: false` als neuer Fall `IngDepotNotFound` mit eigenem Satz).
- `src/Server/Ing/IngImport.fs`: `IngDepotNotFound` in `continuationAfter` als `Continue` (Depot beurteilt heißt
  Anmeldung gelungen); nötig, weil der Match ohne Platzhalter ist. Heute erreicht kein Weg diesen Fall.
- `src/Tests/IngMt535Tests.fs` (neu, 17 Tests): alle Felder, Bruchstücke, `:90A:`, ohne `:98C::PRIC` (`:98A` und
  ganz ohne), Umlaute aus Latin-1, ohne WKN-Zeile, zwei Teile, ohne Teile, SUBBAL ignoriert, Format von `:70E::HOLD`
  mit anonymisiertem Beispiel (`2150,271504+EUR`), fehlende ISIN, falsche Prüfziffer, fehlende Stückzahl (auch nur
  `FAMT`), unlesbarer Wert, offener Block, kein MT535, Summenabweichung mit Logzeile ohne Ziffern.
- `src/Tests/FintsSidecarContractTests.fs`: die fünf `holdings-*.json` haben ein echtes Urteil (Tabelle
  `judgedByHoldings` für depot-unbekannt, abgelehnt, login-rejected, timeout; `holdings-ok.json` per `judgeHoldings`
  und `Mt535.readParts` zum vollständigen erwarteten `DepotHoldings`), dazu ein Teil, der kein Base64 ist. Der
  Kommentar „Urteil kommt mit banking-import-g8j9q“ ist weg.

Gegenprobe (lokal, danach zurückgedreht): Unterblock-Felder mitlesen, Kennziffer in `:70E:` nicht abziehen,
Prüfziffer immer gültig, Summenvergleich immer gleich: je Mutation wird ein Test rot (5 rote Tests).

Entschieden, weil die Task es offen ließ: `:93B::AGGR//FAMT` (Nennwert, Anleihen) zählt nicht als Stückzahl und macht
den Abruf unlesbar, wie die Task es für fehlende Stückzahl verlangt; Prüfziffer der ISIN wird geprüft.

`./verify.sh`: erster Lauf rot nur in `scripts/remoting-roundtrip.test.mjs` (Teardown-Rennen im `before`-Hook:
„route.fetch: Target page, context or browser has been closed“, unhandledRejection nach Testende; der Diff berührt
keine Client- oder Skriptpfade, die Datei allein läuft grün). Zweiter Lauf: `VERIFY: PASS` (dotnet 7771 grün, node
465 grün). Kandidat für die Kann-Sammlung infrastructure: `await page.unrouteAll({ behavior: 'ignoreErrors' })` im
Abbau von `scripts/remoting-roundtrip.test.mjs`.

README_DELTA geprüft mit `npm run check:readme-delta -- --bc banking-import --delta <datei> --unwired
banking-import-g8j9q`: Exit 0, „Ganz nachlesen: keine Einträge“.
