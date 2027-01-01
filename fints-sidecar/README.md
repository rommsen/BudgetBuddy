# FinTS-Sidecar

Eigener Container für den FinTS-Dialog mit der ING (ADR 0102) und der Consorsbank (ADR 0126). python-fints 5.0.1, sonst
nur die Python-Standardbibliothek. Zustandslos: ein Aufruf ist ein Dialog und genau ein Anmeldeversuch, der Sidecar
wiederholt nie. Eine Anfrage wählt die Bank nur über den Schlüssel `bank`. Die Ziele stehen fest im Code:

| `bank` | Ziel | BLZ | Verfahren | Endpunkte |
| --- | --- | --- | --- | --- |
| `ing` (`bank.py`) | `https://fints.ing.de/fints/` | 50010517 | Einschritt 999, ohne TAN | alle drei |
| `consors` (`consors.py`) | `https://brokerage-hbci.consorsbank.de/hbci` | 76030080 | 901, TAN aus der Consorsbank-App | `/v1/accounts`, `/v1/holdings` |

BB fragt die ING (`src/Server/Ing/`) und Consors (`src/Server/Consors/ConsorsDepot.fs`) an; Zugangsdaten für Consors
lassen sich in BB erst mit banking-import-nqgt0 (Karte in den Einstellungen) eintragen. Die Produktnummer kommt nur aus
`FINTS_PRODUCT_ID`; fehlt sie, antworten die Bank-Endpunkte mit 503 und `/health` meldet „Produktnummer fehlt.“.

## Netz

Im Stack (`compose.yaml`) hängt der Sidecar nur im Netz `fints`, das `internal: true` ist und keine Route nach außen
hat. Die Banken erreicht er nur über den Egress-Proxy `budgetbuddy-fints-egress` (`fints-egress/`, tinyproxy), den er
über `HTTPS_PROXY` findet; `NO_PROXY=localhost,127.0.0.1` hält den Healthcheck vom Proxy fern. Der Proxy lässt nur
CONNECT zu `fints.ing.de:443` und `brokerage-hbci.consorsbank.de:443` durch und lehnt alles andere ab, auch einfaches
HTTP. TLS bleibt Ende zu Ende, das Zertifikat der Bank prüft der Sidecar. Nach jedem Deploy prüft
`scripts/fints-egress-probe.sh` den Weg im laufenden Stack. Lokal mit `npm run dev:fints` gibt es keinen Proxy.

## Endpunkte

| Pfad | Anfrage | Antwort |
| --- | --- | --- |
| `POST /v1/accounts` | `bank`, `userId`, `pin`, bei Consors optional `tan` | Konten aus der UPD und Rückmeldungen |
| `POST /v1/statements` | `userId`, `pin`, `iban`, `from`, `to` (ISO-Datum); kein `bank`, Umsätze gibt es nur bei der ING | CAMT.052-Dokumente (camt.052.001.02, Base64, unverändert), Rückmeldungen und, falls die Bank ihn liefert, der Saldo |
| `POST /v1/holdings` | `bank`, `userId`, `pin`, `depotNumber`, bei Consors optional `tan` | Depotbestand aus HKWPD als rohes MT535 (Base64, unverändert, ein Teil je HIWPD-Segment), `depotFound` und Rückmeldungen |
| `GET /health` | | 200 `{"status":"ok"}` oder 503 ohne Produktnummer, nie Bankkontakt |

Rückmeldungen stehen in `dialog` (Nachrichten des Dialogs selbst) und `order` (Nachrichten mit Geschäftsvorfällen,
etwa 3010 und 3997). Jede Dialog-Rückmeldung trägt `stage`:

| `stage` | Nachricht | 9xxx bedeutet |
| --- | --- | --- |
| `sync` | Dialogaufbau mit Synchronisierung; damit beginnt jeder Aufruf, weil der Sidecar keine Kundensystem-ID speichert | abgelehnte Anmeldung |
| `init` | Aufbau des Arbeitsdialogs | abgelehnte Anmeldung |
| `tan` | die TAN zum Login, nur Consors | mit `tanRequired` abgelehnte TAN, sonst abgelehnte Anmeldung |
| `end` | Dialogende | Ende abgelehnt; die Daten davor gehen mit zurück |

Das Urteil fällt in BB.

## TAN bei Consors

Die Consorsbank verlangt beim Login manchmal eine TAN (0030). Der Sidecar hält dafür keinen Dialog offen: ohne `tan` in
der Anfrage beendet er ihn und antwortet mit `tanRequired`. Der nächste Aufruf bringt die TAN mit, meldet sich neu an,
schickt sie auf die 0030 und liest im selben Dialog Konten oder Bestand. Je Aufruf geht höchstens eine TAN raus. Verlangt
die Bank keine (3076), bleibt eine mitgeschickte `tan` ungenutzt. Ob eine TAN gilt, die vor dem Login erzeugt wurde, ist
nicht belegt (ADR 0126 Punkt 2).

„TAN nötig“ ist eine Antwort der Bank, kein Fehler, also HTTP 200. In dieser Reihenfolge gelesen ist jede Antwort
eindeutig:

| Fall | Merkmal |
| --- | --- |
| TAN nötig | `tanRequired` ist `true`, keine 9xxx bei `tan` |
| TAN abgelehnt, es braucht eine andere | `tanRequired` ist `true`, dazu eine 9xxx bei `tan` |
| PIN abgelehnt | kein `tanRequired`, 9942 bei `sync`, `init` oder `tan` |
| Anmeldung anders abgelehnt | kein `tanRequired`, eine andere 9xxx bei `sync`, `init` oder `tan` |
| Erfolg | kein `tanRequired`, keine 9xxx in `dialog` außer bei `end`; die Daten stehen in den Feldern des Endpunkts, eine 9xxx in `order` lehnt nur den Auftrag ab |

`tanRequired` steht nur da, wenn es `true` ist. Eine solche Antwort hat keine Datenfelder (`accounts`, `depotFound`,
`parts`), damit niemand sie für eine leere Kontenliste oder ein unbekanntes Depot hält. Als abgelehnte TAN zählt jede 9xxx
auf die TAN, bei der python-fints den Dialog nicht selbst abbricht. Das tut es bei den Codes für eine falsche PIN (etwa
9942) und bei 9010, beides ist dann eine abgelehnte Anmeldung. Der Code 9941 stammt aus der Literatur; was die
Consorsbank auf eine falsche TAN antwortet, ist nicht gemessen.

Eine 9xxx auf das Ende der Synchronisierung (`end`) lehnt den Login nicht ab. Scheitert der Aufruf trotzdem, bevor Daten da
sind, ist er ein Fehler (502) und nie eine leere Kontenliste. Bricht umgekehrt die Verbindung erst beim Dialogende ab, gehen
die Daten mit zurück, und im Log steht der Typ der Ausnahme: ein Fehler kostete eine neue TAN.

Eine Freigabe in der App (3955) hat die Bank nie verlangt. Käme sie, wartet der Sidecar nicht darauf: ohne `tan` ist es
`tanRequired`, mit `tan` ein abgebrochener Dialog (`bank-dialog-failed` mit 3955 unter den Codes), und die TAN geht nicht
raus.

Vor dem Login holt der Sidecar in einem anonymen Dialog die Bankparameter, ohne Kennung und PIN, weil python-fints das
Verfahren 901 nur daraus kennt. Seine Rückmeldungen stehen nicht in der Antwort. Scheitert er, ist es `bank-unreachable`
(auch nach einem Zeitlimit, denn eine Anmeldung gab es noch nicht) oder `bank-dialog-failed`, nie eine abgelehnte
Anmeldung. Danach synchronisiert der Sidecar wie bei der ING; die Kundensystem-ID gilt nur für den Aufruf und steht in
keiner Antwort.

`consors.py` gleicht aus, was in python-fints 5.0.1 nicht passt: PIN:2 auch im Signaturkopf (HNSHK), die 0030 zählt an
jedem Segment der Antwort (die Bank meldet sie an HKIDN), und das Depot kommt aus der UPD statt aus HISPA, wo ihm das
SEPA-Kennzeichen fehlt. Ein Depot hat bei Consors keine IBAN (`iban` ist `null`) und ist nur an HKWPD in `operations` zu
erkennen. HKWPD geht in Version 6 ohne HKTAN raus. Der Weg der ING ändert sich dadurch nicht, `tests/test_ing_wire.py`
vergleicht jede Nachricht an sie mit einer Aufzeichnung von vorher.

## Saldo und Depotbestand

Saldo (ADR 0114): Nach den Auszügen fragt der Sidecar im selben Dialog per HKSAL den Saldo des Kontos, ohne zweite
Anmeldung. Liefert die Bank einen, steht er als `balance` in der Antwort: `amount` (Betrag mit Vorzeichen als Text,
etwa `"-87.65"`), `currency` und `date` (Buchungsdatum des Saldos, ISO). Bietet die Bank HKSAL nicht an, lehnt sie ab
oder verlangt sie eine TAN, fehlt `balance`, und die Auszüge gelten. Die Rückmeldungen auf HKSAL stehen nicht in
`order`, eine Ablehnung des Saldos ist keine Ablehnung des Umsatzabrufs. Bricht die Verbindung beim Saldoabruf und
scheitert deshalb auch das Dialogende, kommen die schon geholten Auszüge ohne `balance` zurück. Ohne Saldo steht im Log
eine Zeile mit dem Typ der Ausnahme und den Codes auf HKSAL, ohne Text und ohne Wert.

Depotbestand (ADR 0117 Punkt 4): Die Anfrage nennt das Depot per Depotnummer. Bei der ING wählt der Sidecar es über die
Kontonummer aus HISPA (`get_sepa_accounts`, dort führt sie ihre Depots), bei Consors aus der UPD. Den Bestand fragt er
per HKWPD ab, ohne eigene TAN. Die Bank kann ihn in mehreren Teilen mit Aufsetzpunkten (3040) schicken; `parts` enthält
jeden Teil in der Reihenfolge des Eintreffens, BB setzt sie zusammen und liest das MT535 selbst (dort steht der
Kurszeitpunkt, `:98C::PRIC`, den python-fints nicht übernimmt). Die Teile sammelt der Recorder beim Eintreffen jeder
Antwort (`holdings_section` in `bank.py`), über die öffentliche API `get_holdings`. Scheitert python-fints erst danach
beim Dekodieren (es nimmt UTF-8, MT535 ist Latin-1) oder im Miniparser, gelten die vollständig gesammelten Teile; im
Log steht nur der Typ der Ausnahme und die Zahl der Teile. Fehlt noch ein Teil, ist es `bank-dialog-failed`. Kennt die
Bank die Depotnummer nicht, ist `depotFound` `false` und `parts` leer. Dasselbe gilt, wenn die Bank vor dem Dialogende
ablehnt (9xxx), auch nachdem schon alle Teile da waren: `depotFound` `false` mit einer 9xxx in `order` (etwa 9210 auf
HKWPD) oder bei `sync`/`init` in `dialog` ist eine Ablehnung, kein unbekanntes Depot. Schickt die Bank ohne Ablehnung kein
einziges Dokument, ist `depotFound` `true` und `parts` leer; BB liest das bei beiden Banken als nicht geliefert, nie als
leeres Depot. Verlangt die Bank zum Abruf selbst eine TAN, ist es `bank-dialog-failed`.

## Status und Fehler

Status: 200, wenn die Bank geantwortet hat (auch bei Ablehnung und `tanRequired`); 400 bei ungültiger Anfrage (unbekannte
Felder wie `url` oder `blz` eingeschlossen, `tan` für die ING ebenso); 404 bei unbekanntem Pfad; 500 bei einem Fehler im
Sidecar; 502, wenn die Bank nicht erreichbar war (`bank-unreachable`), nach dem Senden nicht rechtzeitig antwortete
(`bank-timeout`) oder der Dialog ohne Ablehnung abbrach (`bank-dialog-failed`, nur Codes); 503 ohne Produktnummer. Ein
Fehlerrumpf trägt nur Codes und einen festen Satz.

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
| `holdings-ohne-dokument.json` | `/v1/holdings` | 200 (`depotFound` `true`, `parts` leer) |
| `holdings-abgelehnt.json` | `/v1/holdings` | 200 (9210 in `order`, `depotFound` `false`) |
| `holdings-login-rejected.json` | `/v1/holdings` | 200 (Ablehnung bei `sync`) |
| `holdings-timeout.json` | `/v1/holdings` | 502 `bank-timeout` |
| `login-rejected-9942.json` | `/v1/accounts` | 200 (Ablehnung bei `sync`) |
| `login-rejected-9xxx.json` | `/v1/statements` | 200 (Ablehnung bei `init`) |
| `consors-accounts-ok.json` | `/v1/accounts` | 200 (Consors, mit TAN angemeldet, Depot ohne IBAN) |
| `consors-tan-noetig.json` | `/v1/accounts`, `/v1/holdings` | 200 (`tanRequired`) |
| `consors-tan-abgelehnt.json` | `/v1/accounts`, `/v1/holdings` | 200 (`tanRequired`, 9941 bei `tan`) |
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
`unknown-field`, `bank-missing`, `bank-unknown`, `tan-invalid` (keine 4 bis 9 Ziffern), `user-missing`, `user-invalid`, `pin-missing`, `pin-invalid`, `pin-too-short`, `pin-too-long`,
`iban-missing`, `iban-invalid`, `from-missing`, `from-invalid`, `to-missing`, `to-invalid`, `from-after-to`,
`depot-missing`, `depot-invalid`.

## Tests

```sh
npm run test:fints-sidecar
```

Die Tests laufen beim Bauen in der Stufe `test` (`python -m unittest`, ohne Netz per `RUN --network=none`); ein roter
Test bricht `docker build` ab. Auch
das Laufzeit-Image baut die Teststufe mit. `./verify.sh` startet den Sidecar nicht.

`tests/wire.py` stellt beide Banken auf der Leitung nach: python-fints läuft echt, nur die HTTP-Verbindung ist ersetzt.
Kein Test ruft eine Bank an.

Lokal starten (Port 5091, nur die Produktnummer aus der Umgebung):

```sh
FINTS_PRODUCT_ID=... npm run dev:fints
```

## Lockfile neu erzeugen

Nach einer Änderung an `requirements.in`, im Verzeichnis `fints-sidecar/`:

```sh
docker run --rm -v "$PWD:/w" -w /w python:3.15-slim sh -c \
  "pip install -q pip-tools && pip-compile --generate-hashes --strip-extras --allow-unsafe -o requirements.lock requirements.in"
```

Danach den Digest im `Dockerfile` prüfen und die Tests laufen lassen.
