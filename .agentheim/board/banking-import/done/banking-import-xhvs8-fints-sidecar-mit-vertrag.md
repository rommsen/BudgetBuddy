---
id: banking-import-xhvs8
title: "FinTS-Sidecar `fints-sidecar/` mit python-fints 5.0.1, Endpunkte /v1/accounts, /v1/statements, /health und Vertrag als Beispiel-JSON, getestet ohne echte Bank"
status: done
type: feature
context: banking-import
created: 2026-11-22
completed:
depends_on: []
blocks: [infrastructure-kdrft, banking-import-jjwms]
tags: [fints, ing, sidecar, python, security]
related_adrs: [0102]
related_research: [ing-fints-anbindung-2026-11-06]
prior_art: [banking-import-y7m4r, banking-import-r28hx]
---

## Why
Teil von banking-import-r28hx (ING per FinTS). ADR 0102 Punkt 1 und 2: der FinTS-Dialog läuft in einem eigenen Container
mit python-fints, zustandslos, das Bankziel fest im Sidecar, die Produktnummer nur dort. Der Sidecar bleibt so dünn, dass er
kaum Logik trägt; der Vertrag wird in BB über Decoder-Tests an denselben Beispieldateien geprüft.

## What
Verzeichnis `fints-sidecar/`:
- `app.py`: HTTP-Rahmen mit `ThreadingHTTPServer` aus der Standardbibliothek, Bankaufrufe hinter einem `threading.Lock`
  (ein langer `/v1/statements`-Aufruf blockiert `/health` nicht). Keine weitere Abhängigkeit außer python-fints.
- `contract.py` (rein): Anfrage prüfen (400), Antwort bauen. Rückmeldungen als Liste aus Code und Text, Dialog- und
  Auftragsebene getrennt; CAMT-Dokumente unverändert als Base64; feste Fehlersätze.
- `bank.py`: dünner Adapter auf python-fints. URL `https://fints.ing.de/fints/` und BLZ als Konstanten, nie aus der
  Anfrage. Produktnummer aus `FINTS_PRODUCT_ID`. `app.py` bekommt eine Fabrik, Tests setzen eine Fake-Bank ein.
- `logsetup.py`: eine Zeile je Anfrage mit Pfad, Status, Dauer, Rückmelde-Codes und Zählungen. Logger `fints`, `urllib3`
  und `requests` fest auf WARNING.
- `requirements.in` (`fints==5.0.1`) und `requirements.lock` mit `pip-compile --generate-hashes`.
- `Dockerfile`: Basis `python:3.12-slim` per Digest, `pip install --require-hashes --no-deps -r requirements.lock`, Nutzer
  ohne Root, Stufe `test` mit `python -m unittest discover -s tests`, danach die Laufzeitstufe ohne Tests, `HEALTHCHECK`
  über `python -c` mit `urllib.request`.
- `tests/` mit `unittest`, `contract/` mit Beispiel-JSON (nur erfundene Daten, Test-IBANs wie `DE02120300000000202051`):
  `accounts-ok.json`, `statements-ok.json`, `statements-3010-mit-daten.json`, `login-rejected-9942.json`,
  `login-rejected-9xxx.json`, `error-502.json`, `error-400.json`.
- `README.md` (kurz): Lockfile neu erzeugen, Tests laufen lassen.
- `package.json`: `npm run test:fints-sidecar` (`docker build --target test fints-sidecar/`) und `npm run dev:fints`
  (baut das Image und startet es mit `docker run --rm -p 127.0.0.1:5091:8080 -e FINTS_PRODUCT_ID`, nur diese Variable,
  nie `--env-file .env`). Nicht in `dev:all`.

Endpunkte (ADR 0102 Punkt 2): `POST /v1/accounts` (Kennung, PIN; zurück Konten aus der UPD mit IBAN, Kontonummer,
Produktbezeichnung, erlaubten Geschäftsvorfällen, dazu Rückmeldungen), `POST /v1/statements` (Kennung, PIN, IBAN, von,
bis; zurück CAMT.052-Dokumente per HKCAZ camt.052.001.02 und Rückmeldungen, Blättern über 3040 erledigt python-fints),
`GET /health` ohne Bankkontakt. HTTP 200, wenn die Bank geantwortet hat (auch bei Ablehnung), 502, wenn die ING nicht
erreichbar war, 400 bei ungültiger Anfrage. Ein Aufruf ist genau ein Anmeldeversuch, der Sidecar wiederholt nie.

## Acceptance criteria
- [ ] 1. GIVEN die Fake-Bank liefert zwei Konten WHEN `POST /v1/accounts` THEN entspricht die Antwort Feld für Feld
      `contract/accounts-ok.json` (Test vergleicht die erzeugte Antwort mit der Datei).
- [ ] 2. GIVEN die Fake-Bank liefert CAMT mit 3010 und 3997 neben Daten WHEN `POST /v1/statements` THEN HTTP 200 mit den
      Dokumenten unverändert (Base64 rund zurück gleich) und beiden Codes in der Auftragsebene, wie
      `contract/statements-3010-mit-daten.json`.
- [ ] 3. GIVEN die Fake-Bank lehnt den Dialogaufbau mit 9942 und 9800 ab WHEN `POST /v1/accounts` oder `/v1/statements`
      THEN HTTP 200 mit beiden Codes in der Dialogebene, ohne Daten, und die Fake-Bank wurde genau einmal angemeldet.
- [ ] 4. GIVEN die Fake-Bank wirft einen Verbindungsfehler WHEN ein Endpunkt aufgerufen wird THEN HTTP 502 mit festem Satz
      ohne Ausnahmetext. GIVEN fehlende PIN, PIN unter 5 oder über 64 Zeichen, IBAN fehlt, von nach bis WHEN aufgerufen THEN
      HTTP 400 ohne Bankkontakt.
- [ ] 5. GIVEN `FINTS_PRODUCT_ID` fehlt WHEN der Sidecar startet THEN bedient er keine Bank-Endpunkte (503 mit festem Satz)
      und `/health` meldet „Produktnummer fehlt“ ohne Wert; die Standardnummer von python-fints wird nie benutzt (Test setzt
      eine Fake-Fabrik, die bei fehlender Nummer gerufen würde, und prüft, dass sie nicht gerufen wird).
- [ ] 6. GIVEN Testwerte für Kennung, PIN, Produktnummer, IBAN und ein Stück CAMT-Text WHEN alle Endpunkte samt Ablehnung,
      400 und 502 laufen THEN steht keiner der Werte in einem Log-Record (eigener Handler fängt alle Records) und in keinem
      Fehlerrumpf. Ein zweiter Test prüft WARNING für `fints`, `urllib3` und `requests`.
- [ ] 7. Eine Anfrage mit Feldern für URL oder BLZ wird abgelehnt (400) oder ignoriert; das Ziel bleibt die Konstante
      (Test über die Fake-Fabrik, die URL und BLZ mitbekommt).
- [ ] 8. `npm run test:fints-sidecar` läuft grün; ein absichtlich roter Test bricht `docker build` ab (einmal gezeigt, im
      Outcome genannt).
- [ ] 9. Kein echter Wert (Produktnummer, Kennung, PIN, echte IBAN, echte Buchung) im Repo. `.env.example` behält leere
      Platzhalter.
- [ ] 10. `./verify.sh` zeigt `VERIFY: PASS` (der Sidecar läuft dort nicht, ADR 0102 Negative).

## Notes
- Auf dem Entwicklungsrechner laufen Docker 29 und Python 3.9 (zu alt für 3.12-Code); deshalb laufen Tests und
  Entwicklung im Container.
- Ob python-fints 5.0.1 unter 3.12 läuft, prüft der Worker beim Lockfile; sonst 3.11.
- Die Decoder-Tests in BB über dieselben `contract/`-Dateien gehören zu banking-import-jjwms.
- Saldo (HKSAL) und Depot (HKWPD) sind nicht Teil dieser Arbeit.

## Outcome

Erledigt 2026-12-02. Der FinTS-Sidecar liegt in `fints-sidecar/` (ADR 0102 Punkt 1 und 2).

- `app.py`: `ThreadingHTTPServer`, Bankaufrufe hinter einem `threading.Lock`; `build_server(product_id, bank_factory)` ruft die Fabrik immer mit `bank.ING_URL` und `bank.ING_BLZ`, es gibt keinen Parameter und kein Anfragefeld dafür. Die Standardausgaben von `http.server` (Anfragezeile, Tracebacks) sind abgeschaltet.
- `contract.py` (rein): Prüfung der Anfrage mit Problem-Codes (`pin-too-short`, `iban-missing`, `from-after-to`, `unknown-field` ...), Antworten und feste Fehlersätze. Unbekannte Felder (etwa `url`, `blz`) ergeben 400, ihre Namen gehen nicht zurück.
- `bank.py`: Adapter auf python-fints. `RecordingPinTanClient` sammelt die Rückmeldungen jeder Bankantwort, bevor python-fints sie auswertet (die Bibliothek wirft bei 9942 schon dabei). Ebene `dialog` heißt Nachrichten des Dialogs selbst (`internal_send=True`: Aufbau, Synchronisierung, Ende), `order` heißt Geschäftsvorfälle. Verbindungsfehler werden `BankUnreachable` (502), eine Ablehnung mit 9xxx eine 200-Antwort ohne Daten, jeder andere Abbruch `BankDialogFailed` mit nur den Codes (502). Fragt nur camt.052.001.02 an und gibt nur gebuchte Dokumente zurück; für eine IBAN, die nicht in den SEPA-Konten steht, kommt `accountFound: false`. Zeitlimit 60 s je HTTP-Anfrage, damit eine hängende Verbindung die Sperre nicht dauerhaft hält.
- `logsetup.py`: eine Zeile je Anfrage (`path`, `status`, `duration_ms`, `codes`, Zählungen), Pfad ohne Query, unbekannte Pfade als `unknown`; `fints`, `urllib3`, `requests` fest auf WARNING.
- `requirements.in` (`fints==5.0.1`) und `requirements.lock` per `pip-compile --generate-hashes` unter Python 3.12; python-fints 5.0.1 läuft unter 3.12, 3.11 war nicht nötig.
- `Dockerfile`: `python:3.12-slim` per Digest, `pip install --require-hashes --no-deps`, Nutzer `fints` (uid 10001), Stufe `test` mit `python -m unittest discover`, Laufzeitstufe ohne Tests, die über eine Marke von der Teststufe abhängt (auch das Produktions-Image baut also nur mit grünen Tests), `HEALTHCHECK` per `python -c` und `urllib.request`. Am Laufzeit-Image von Hand geprüft: ohne Produktnummer `/health` 503 „Produktnummer fehlt.“ und `/v1/accounts` 503, mit Testwert `/health` 200.
- Vertrag: `contract/accounts-ok.json`, `statements-ok.json`, `statements-3010-mit-daten.json`, `login-rejected-9942.json` (Form `/v1/accounts`), `login-rejected-9xxx.json` (Form `/v1/statements`), `error-502.json`, `error-400.json`; Tabelle Datei, Endpunkt, Status in `fints-sidecar/README.md`. Nur erfundene Werte, Test-IBANs `DE02120300000000202051` und `DE02100100109307118603`.
- `package.json`: `test:fints-sidecar` (`docker build --target test fints-sidecar/`) und `dev:fints` (Port 127.0.0.1:5091, nur `-e FINTS_PRODUCT_ID`), nicht in `dev:all`. `.env.example` unverändert (Platzhalter auskommentiert ohne Werte).
- Tests (37, `fints-sidecar/tests/`): Kriterium 1 bis 4 und 7 in `test_endpoints.py` (Vergleich mit den Vertragsdateien, Base64 rund zurück, eine Anmeldung bei Ablehnung, 502 und 400 ohne Bankkontakt, Fabrik bekommt die Konstanten, `/health` antwortet während eines blockierten Abrufs, Bankaufrufe nacheinander), Kriterium 5 in `test_product_id.py` (Fake-Fabrik wird ohne Nummer nie gerufen, `FintsBank` verweigert ohne Nummer), Kriterium 6 in `test_logging.py` (Handler am Wurzel-Logger auf DEBUG, eine Fake-Bank schreibt alle Geheimnisse auf `fints`/`urllib3`/`requests`, kein Wert in Log-Records oder Fehlerrümpfen; zweiter Test für WARNING), Adapter ohne Netz in `test_bank.py`.
- Kriterium 8: `npm run test:fints-sidecar` grün. Absichtlich rot gezeigt: `assertEqual(peak[0], 2)` im Test `test_bank_calls_run_one_after_another` ließ `docker build` mit „FAILED (failures=1)“ und Exit 1 abbrechen, danach zurückgesetzt.
- Kriterium 10: `./verify.sh` mit `VERIFY: PASS` (dotnet 5716 grün, node 360 grün).
- Zu wissen: python-fints öffnet bei einem frischen Client vor dem eigentlichen Dialog einen Synchronisierungsdialog (`_ensure_system_id`). Ein erfolgreicher Aufruf sind also zwei Dialoge bei der Bank; nach einer Ablehnung sperrt python-fints die PIN, ein zweiter Versuch mit derselben PIN geht nicht hinaus. So lief auch die Sonde aus banking-import-y7m4r.
