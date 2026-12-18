# FinTS-Sidecar

Eigener Container für den FinTS-Dialog mit der ING (ADR 0102). python-fints 5.0.1, sonst nur die
Python-Standardbibliothek. Zustandslos: ein Aufruf ist ein Dialog und genau ein Anmeldeversuch, der Sidecar wiederholt
nie. Bankziel (`https://fints.ing.de/fints/`, BLZ 50010517) steht fest in `bank.py`. Die Produktnummer kommt nur aus
`FINTS_PRODUCT_ID`; fehlt sie, antworten die Bank-Endpunkte mit 503 und `/health` meldet „Produktnummer fehlt.“.

## Netz

Im Stack (`compose.yaml`) hängt der Sidecar nur im Netz `fints`, das `internal: true` ist und keine Route nach außen
hat. Die ING erreicht er nur über den Egress-Proxy `budgetbuddy-fints-egress` (`fints-egress/`, tinyproxy), den er über
`HTTPS_PROXY` findet; `NO_PROXY=localhost,127.0.0.1` hält den Healthcheck vom Proxy fern. Der Proxy lässt nur CONNECT
zu `fints.ing.de:443` durch und lehnt alles andere ab, auch einfaches HTTP. TLS bleibt Ende zu Ende, das Zertifikat der
ING prüft der Sidecar. Nach jedem Deploy prüft `scripts/fints-egress-probe.sh` den Weg im laufenden Stack. Lokal mit
`npm run dev:fints` gibt es keinen Proxy.

## Endpunkte

| Pfad | Anfrage | Antwort |
| --- | --- | --- |
| `POST /v1/accounts` | `userId`, `pin` | Konten aus der UPD und Rückmeldungen |
| `POST /v1/statements` | `userId`, `pin`, `iban`, `from`, `to` (ISO-Datum) | CAMT.052-Dokumente (camt.052.001.02, Base64, unverändert), Rückmeldungen und, falls die Bank ihn liefert, der Saldo |
| `POST /v1/holdings` | `userId`, `pin`, `depotNumber` | Depotbestand aus HKWPD als rohes MT535 (Base64, unverändert, ein Teil je HIWPD-Segment), `depotFound` und Rückmeldungen |
| `GET /health` | | 200 `{"status":"ok"}` oder 503 ohne Produktnummer, nie Bankkontakt |

Rückmeldungen stehen in `dialog` (Nachrichten des Dialogs selbst) und `order` (Nachrichten mit Geschäftsvorfällen,
etwa 3010 und 3997). Jede Dialog-Rückmeldung trägt `stage`:

| `stage` | Nachricht | 9xxx bedeutet |
| --- | --- | --- |
| `sync` | Dialogaufbau mit Synchronisierung; damit beginnt jeder Aufruf, weil der Sidecar keine Kundensystem-ID speichert | abgelehnte Anmeldung |
| `init` | Aufbau des Arbeitsdialogs | abgelehnte Anmeldung |
| `end` | Dialogende | Ende abgelehnt; die Daten davor gehen mit zurück |

Das Urteil fällt in BB.

Saldo (ADR 0114): Nach den Auszügen fragt der Sidecar im selben Dialog per HKSAL den Saldo des Kontos, ohne zweite
Anmeldung. Liefert die Bank einen, steht er als `balance` in der Antwort: `amount` (Betrag mit Vorzeichen als Text,
etwa `"-87.65"`), `currency` und `date` (Buchungsdatum des Saldos, ISO). Bietet die Bank HKSAL nicht an, lehnt sie ab
oder verlangt sie eine TAN, fehlt `balance`, und die Auszüge gelten. Die Rückmeldungen auf HKSAL stehen nicht in
`order`, eine Ablehnung des Saldos ist keine Ablehnung des Umsatzabrufs. Bricht die Verbindung beim Saldoabruf und
scheitert deshalb auch das Dialogende, kommen die schon geholten Auszüge ohne `balance` zurück. Ohne Saldo steht im Log
eine Zeile mit dem Typ der Ausnahme und den Codes auf HKSAL, ohne Text und ohne Wert.

Depotbestand (ADR 0117 Punkt 4): Ein Depot hat keine IBAN. Der Sidecar wählt es über die Kontonummer aus HISPA
(`get_sepa_accounts`, dort führt die ING ihre Depots) und fragt per HKWPD den Bestand ab, ohne TAN. Die Bank kann den
Bestand in mehreren Teilen mit Aufsetzpunkten (3040) schicken; `parts` enthält jeden Teil in der Reihenfolge des
Eintreffens, BB setzt sie zusammen und liest das MT535 selbst (dort steht der Kurszeitpunkt, `:98C::PRIC`, den
python-fints nicht übernimmt). Die Teile sammelt der Recorder beim Eintreffen jeder Antwort (`holdings_section` in
`bank.py`), über die öffentliche API `get_holdings`. Scheitert python-fints erst danach beim Dekodieren (es nimmt UTF-8,
MT535 ist Latin-1) oder im Miniparser, gelten die vollständig gesammelten Teile; im Log steht nur der Typ der Ausnahme
und die Zahl der Teile. Fehlt noch ein Teil, ist es `bank-dialog-failed`. Kennt die Bank die Depotnummer nicht, ist
`depotFound` `false` und `parts` leer. Dasselbe gilt, wenn die Bank vor dem Dialogende ablehnt (9xxx), auch nachdem
schon alle Teile da waren: `depotFound` `false` mit einer 9xxx in `order` (etwa 9210 auf HKWPD) oder bei `sync`/`init`
in `dialog` ist eine Ablehnung, kein unbekanntes Depot. Verlangt die Bank eine TAN, ist es `bank-dialog-failed`.

Status: 200, wenn die Bank geantwortet hat (auch bei Ablehnung); 400 bei ungültiger Anfrage (unbekannte Felder wie
`url` oder `blz` eingeschlossen); 404 bei unbekanntem Pfad; 500 bei einem Fehler im Sidecar; 502, wenn die ING nicht
erreichbar war (`bank-unreachable`), nach dem Senden nicht rechtzeitig antwortete (`bank-timeout`) oder der Dialog
ohne Ablehnung abbrach (`bank-dialog-failed`, nur Codes); 503 ohne Produktnummer. Ein Fehlerrumpf trägt nur Codes und
einen festen Satz.

Nach `bank-timeout` nicht automatisch wiederholen: ob die Anmeldung angekommen ist, ist offen, und jeder weitere
Versuch kann ein Fehlversuch sein, der die PIN sperrt (ADR 0102).

Zeitlimits: 10 Sekunden für den Verbindungsaufbau, 60 Sekunden je Lesevorgang (nicht für die ganze Anfrage).

## Vertrag

Die Dateien unter `contract/` sind Antwortrümpfe mit erfundenen Daten, eine je Antwortform. Die Tests hier
vergleichen die erzeugten Antworten damit; BB prüft seine Decoder an denselben Dateien.

| Datei | Endpunkt | Status |
| --- | --- | --- |
| `accounts-ok.json` | `/v1/accounts` | 200 |
| `statements-ok.json` | `/v1/statements` | 200 |
| `statements-3010-mit-daten.json` | `/v1/statements` | 200 |
| `statements-mit-saldo.json` | `/v1/statements` | 200 (mit `balance`) |
| `holdings-ok.json` | `/v1/holdings` | 200 (zwei Teile) |
| `holdings-depot-unbekannt.json` | `/v1/holdings` | 200 (`depotFound` `false`) |
| `holdings-abgelehnt.json` | `/v1/holdings` | 200 (9210 in `order`, `depotFound` `false`) |
| `holdings-login-rejected.json` | `/v1/holdings` | 200 (Ablehnung bei `sync`) |
| `holdings-timeout.json` | `/v1/holdings` | 502 `bank-timeout` |
| `login-rejected-9942.json` | `/v1/accounts` | 200 (Ablehnung bei `sync`) |
| `login-rejected-9xxx.json` | `/v1/statements` | 200 (Ablehnung bei `init`) |
| `error-400.json` | alle drei | 400 `invalid-request` |
| `error-404.json` | unbekannter Pfad | 404 `not-found` |
| `error-500.json` | alle drei | 500 `internal` |
| `error-502.json` | alle drei | 502 `bank-unreachable` |
| `error-502-timeout.json` | alle drei | 502 `bank-timeout` |
| `error-502-dialog.json` | alle drei | 502 `bank-dialog-failed` mit `codes` |
| `error-503.json` | alle drei | 503 `product-id-missing` |
| `health-ok.json` | `/health` | 200 |
| `health-503.json` | `/health` | 503 |

Problem-Codes in `error-400.json`: `body-not-json`, `body-not-object`, `body-too-large`, `body-length-invalid`,
`unknown-field`, `user-missing`, `user-invalid`, `pin-missing`, `pin-invalid`, `pin-too-short`, `pin-too-long`,
`iban-missing`, `iban-invalid`, `from-missing`, `from-invalid`, `to-missing`, `to-invalid`, `from-after-to`,
`depot-missing`, `depot-invalid`.

## Tests

```sh
npm run test:fints-sidecar
```

Die Tests laufen beim Bauen in der Stufe `test` (`python -m unittest`, ohne Netz per `RUN --network=none`); ein roter
Test bricht `docker build` ab. Auch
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
