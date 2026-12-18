---
id: banking-import-vypb5
title: "FinTS-Sidecar: Depotbestand per HKWPD als rohes MT535 über einen eigenen Endpunkt /v1/holdings"
status: done
type: feature
context: banking-import
created: 2026-12-18
completed:
depends_on: []
blocks: []
tags: [fints, sidecar, depot, hkwpd, mt535, backend]
related_adrs: [0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
BB braucht den Depotbestand samt Kurszeitpunkt. python-fints verliert den Kurszeitpunkt (`valuation_date` leer), er steht nur im rohen MT535 (`:98C::PRIC`). ADR 0117 Punkt 4.

## What
Endpunkt `POST /v1/holdings` im Sidecar (Kennung, PIN, Depotnummer). Antwort: `dialog`, `order`, `depotFound` und die MT535-Teile unverändert als Base64, über alle Aufsetzpunkte gesammelt. Fehler und Status wie `/v1/statements`. Vorab am Quelltext von python-fints 5.0.1 klären, wie das rohe HIWPD ohne private API abgegriffen wird und wie ein Depot ohne IBAN angesprochen wird (die Wegwerf-Sonde `depot.py` unter `<DATA_DIR>/fints-probe/sonden/` nutzt `_fetch_with_touchdowns`; das ist der Notbehelf, nicht das Ziel).

## Acceptance criteria
- [ ] Kontraktdateien `fints-sidecar/contract/holdings-*.json` für ok, Depot unbekannt, Ablehnung und Timeout, mit erfundenen Daten.
- [ ] `npm run test:fints-sidecar` grün, auch für „Miniparser wirft nach dem Sammeln“ und „zwei Teile“.
- [ ] Das Bankziel bleibt fest im Sidecar; unbekannte Felder im Rumpf ergeben 400.
- [ ] Kein Log enthält Bestand, ISIN, Depotnummer, Kennung oder PIN (Test).
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).

## Outcome

Der FinTS-Sidecar hat den Endpunkt `POST /v1/holdings` (ADR 0117 Punkt 4). Anfrage: `userId`, `pin`, `depotNumber`
(1 bis 30 Zeichen, Buchstaben und Ziffern); jedes andere Feld, auch `url`, `blz` oder `iban`, ergibt 400
`unknown-field`, das Bankziel bleibt fest in `bank.py`. Antwort: `dialog`, `order`, `depotFound` und `parts` (je
HIWPD-Segment ein MT535-Teil unverändert als Base64, über alle Aufsetzpunkte). Fehler und Status wie `/v1/statements`.

Vorab am Quelltext von python-fints 5.0.1 geklärt:
- `get_holdings(account)` holt alle Aufsetzpunkte über `_fetch_with_touchdowns`, dekodiert danach jedes HIWPD mit
  `.decode()` (UTF-8, MT535 ist aber Latin-1) und parst mit `MT535_Miniparser`. Jede Bankantwort läuft vorher durch
  `process_response_message`, das `RecordingPinTanClient` schon überschreibt. Dort sammelt der `FeedbackRecorder`
  innerhalb von `holdings_section` die rohen Bytes jedes HIWPD-Segments und merkt sich, ob die letzte Antwort noch
  einen Aufsetzpunkt (3040) trug. Damit braucht der Sidecar weder `_fetch_with_touchdowns` noch einen Monkeypatch;
  der private Notbehelf der Sonde entfällt.
- Wirft python-fints nach dem vollständigen Sammeln (Dekodieren, Miniparser), gelten die Teile, im Log steht nur Typ
  der Ausnahme und Zahl der Teile. Fehlt noch ein Teil, ist es `bank-dialog-failed`; Verbindungsfehler bleiben
  `bank-timeout` oder `bank-unreachable`; eine 9xxx auf HKWPD bleibt eine Ablehnung ohne Teile. Eine
  `NeedTANResponse` wird `bank-dialog-failed` mit den Codes.
- Ein Depot hat keine IBAN. `HKWPD` braucht ein `SEPAAccount` (`Account3.from_sepa_account` nutzt Kontonummer und BIC).
  Die ING führt ihre Depots in HISPA (die Sonde vom 2026-12-18 fand alle drei über `get_sepa_accounts`), deshalb
  wählt der Sidecar über `SEPAAccount.accountnumber == depotNumber`. Unbekannte Nummer: `depotFound: false`, kein HKWPD.

Dateien:
- `fints-sidecar/bank.py`: `FeedbackRecorder.holdings_section`, `_fetch_holdings`, `FintsBank.holdings`.
- `fints-sidecar/contract.py`: `HoldingsRequest`, `HoldingsResult`, `parse_holdings_request` (Problem-Codes
  `depot-missing`, `depot-invalid`), `holdings_response`.
- `fints-sidecar/app.py`: Pfad `/v1/holdings`, Log-Zählung `parts=<n>`.
- Vertragsdateien `fints-sidecar/contract/holdings-ok.json` (zwei Teile, 3040 und 0020),
  `holdings-depot-unbekannt.json`, `holdings-login-rejected.json`, `holdings-timeout.json` (502 `bank-timeout`), mit
  erfundenem MT535 (ISINs `XX0000000010` und `XX0000000028` mit gültiger Prüfziffer, Latin-1-Ä im Namen).
- `fints-sidecar/README.md` (Endpunkt, Depotbestand, Vertragstabelle, Problem-Codes), `logsetup.py` (Docstring).
- `src/Tests/FintsSidecarContractTests.fs`: die vier `holdings-*.json` stehen in `handledFiles` mit Kommentar, ihr
  Urteil kommt mit `banking-import-g8j9q` (sonst wäre der Wächter „jede Datei hat ein Urteil“ rot).

Tests (`npm run test:fints-sidecar`, 82 grün): `tests/test_bank.py` `HoldingsTests` (zwei Teile in Reihenfolge,
unbekanntes Depot, Miniparser und Dekodieren werfen nach dem Sammeln, fehlender Teil, Verbindungsfehler, abgelehntes
HKWPD, leeres Depot, TAN, Ablehnung beim Log-in und nur am Dialogende) und `HoldingsSectionTests` mit echten Segmenten
von python-fints (`HIWPD6`, `HIRMS2`); `test_endpoints.py` `HoldingsTests` gegen alle vier Vertragsdateien und
`BankTargetTests` für `/v1/holdings`; `test_contract.py` Problem-Codes; `test_logging.py` mit Depotnummer, ISINs und
Bestandswerten als verbotene Inhalte in jedem Log-Record und Fehlerrumpf. Gegenprobe: ohne die Prüfung „vollständig
gesammelt“ wird „fehlender Teil“ rot, ohne das Schlucken nach dem Sammeln wird „Miniparser wirft nach dem Sammeln“ rot.
`./verify.sh`: `VERIFY: PASS` (dotnet 7738, node 465).

Hinweis: Docker Desktop lief nicht und wurde für `npm run test:fints-sidecar` gestartet.