---
id: banking-import-xhvs8
title: "FinTS-Sidecar `fints-sidecar/` mit python-fints 5.0.1, Endpunkte /v1/accounts, /v1/statements, /health und Vertrag als Beispiel-JSON, getestet ohne echte Bank"
status: doing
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
