# FinTS-Sidecar

Eigener Container für den FinTS-Dialog mit der ING (ADR 0102). python-fints 5.0.1, sonst nur die
Python-Standardbibliothek. Zustandslos: ein Aufruf ist ein Dialog und genau ein Anmeldeversuch, der Sidecar wiederholt
nie. Bankziel (`https://fints.ing.de/fints/`, BLZ 50010517) steht fest in `bank.py`. Die Produktnummer kommt nur aus
`FINTS_PRODUCT_ID`; fehlt sie, antworten die Bank-Endpunkte mit 503 und `/health` meldet „Produktnummer fehlt.“.

## Endpunkte

| Pfad | Anfrage | Antwort |
| --- | --- | --- |
| `POST /v1/accounts` | `userId`, `pin` | Konten aus der UPD und Rückmeldungen |
| `POST /v1/statements` | `userId`, `pin`, `iban`, `from`, `to` (ISO-Datum) | CAMT.052-Dokumente (camt.052.001.02, Base64, unverändert) und Rückmeldungen |
| `GET /health` | | 200 `{"status":"ok"}` oder 503 ohne Produktnummer, nie Bankkontakt |

Rückmeldungen stehen in `dialog` (Nachrichten des Dialogs selbst: Aufbau, Synchronisierung, Ende, hier steht eine
abgelehnte Anmeldung) und `order` (Nachrichten mit Geschäftsvorfällen, etwa 3010 und 3997). Das Urteil fällt in BB.

Status: 200, wenn die Bank geantwortet hat (auch bei Ablehnung); 400 bei ungültiger Anfrage (unbekannte Felder wie
`url` oder `blz` eingeschlossen); 502, wenn die ING nicht erreichbar war (`bank-unreachable`) oder der Dialog ohne
Ablehnung abbrach (`bank-dialog-failed`, nur Codes); 503 ohne Produktnummer. Ein Fehlerrumpf trägt nur Codes und einen
festen Satz.

## Vertrag

Die Dateien unter `contract/` sind Antwortrümpfe mit erfundenen Daten. Die Tests hier vergleichen die erzeugten
Antworten damit; BB prüft seine Decoder an denselben Dateien.

| Datei | Endpunkt | Status |
| --- | --- | --- |
| `accounts-ok.json` | `/v1/accounts` | 200 |
| `statements-ok.json` | `/v1/statements` | 200 |
| `statements-3010-mit-daten.json` | `/v1/statements` | 200 |
| `login-rejected-9942.json` | `/v1/accounts` | 200 |
| `login-rejected-9xxx.json` | `/v1/statements` | 200 |
| `error-502.json` | beide | 502 |
| `error-400.json` | beide | 400 |

## Tests

```sh
npm run test:fints-sidecar
```

Die Tests laufen beim Bauen in der Stufe `test` (`python -m unittest`); ein roter Test bricht `docker build` ab. Auch
das Laufzeit-Image baut die Teststufe mit. `./verify.sh` startet den Sidecar nicht.

Lokal starten (Port 5091, nur die Produktnummer aus der Umgebung):

```sh
FINTS_PRODUCT_ID=... npm run dev:fints
```

## Lockfile neu erzeugen

Nach einer Änderung an `requirements.in`, im Verzeichnis `fints-sidecar/`:

```sh
docker run --rm -v "$PWD:/w" -w /w python:3.12-slim sh -c \
  "pip install -q pip-tools && pip-compile --generate-hashes --strip-extras --allow-unsafe -o requirements.lock requirements.in"
```

Danach den Digest im `Dockerfile` prüfen und die Tests laufen lassen.
