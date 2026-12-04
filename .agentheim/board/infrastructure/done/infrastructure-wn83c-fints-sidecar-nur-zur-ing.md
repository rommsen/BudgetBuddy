---
id: infrastructure-wn83c
title: "Der FinTS-Sidecar erreicht ausgehend nur fints.ing.de:443: Netz `fints` ohne Route nach außen, Weg nur über einen eigenen Egress-Proxy im Compose"
status: done
type: chore
context: infrastructure
created: 2026-11-22
completed:
depends_on: [infrastructure-kdrft]
blocks: []
tags: [fints, ing, netz, sicherheit]
related_adrs: [0102]
related_research: []
prior_art: [infrastructure-kdrft]
---

## Why
ADR 0102 Punkt 2 sagt, der Sidecar spricht ausgehend nur mit der ING. Heute ist das Netz `fints` ein normales
Bridge-Netz mit NAT, der Sidecar erreicht jedes Ziel im Internet. Schutz gibt allein die feste URL `ING_URL` in
`fints-sidecar/bank.py`. Eine Lücke in python-fints oder einer Abhängigkeit könnte Zugangsdaten oder TAN-Antworten an ein
fremdes Ziel schicken. Roman (2026-11-22) will dafür eine eigene Task.

## What
Entschieden mit Roman am 2026-12-04 (Nachtrag 2026-12-04 zu ADR 0102): Die Sperre liegt im Compose, nicht auf dem Host.

- Netz `fints` wird `internal: true`. Wer nur darin hängt, hat keine Route nach außen. Die App erreicht den Sidecar
  weiter über `fints`, ihren eigenen Weg nach außen hat sie über `default`.
- Neuer Dienst `budgetbuddy-fints-egress`: ein CONNECT-Proxy, der nur `fints.ing.de` auf Port 443 durchlässt. Er hängt in
  `fints` und in einem neuen Netz `fints-egress` (normales Bridge-Netz, nur für ihn). Er hängt nicht in `default`, damit
  `bb-bot` ihn nicht erreicht.
- Der Sidecar bekommt `HTTPS_PROXY=http://budgetbuddy-fints-egress:<port>` und `NO_PROXY=localhost,127.0.0.1`.
  `requests.Session` (Basis von `_TimeoutSession` in `bank.py`) beachtet `HTTPS_PROXY`. TLS geht durch den Tunnel, das
  Zertifikat der ING prüft weiter der Sidecar.
- Image wie der Sidecar im Repo gebaut (Vorschlag: Verzeichnis `fints-egress/`, Alpine per Digest, tinyproxy aus apk mit
  fester Version). Kann tinyproxy einfaches HTTP (ohne CONNECT) an `fints.ing.de` nicht ablehnen, nimmt der Worker Squid
  (`http_access deny !CONNECT`) und nennt den Grund im OUTCOME.
- `scripts/deploy-build.sh` baut `budgetbuddy-fints-egress:latest` und wartet auch auf dessen Health.

## Acceptance criteria
- [ ] `compose.yaml`: Netz `fints` hat `internal: true`; Netz `fints-egress` ohne `internal`, ohne `name:` und ohne
      `external:`; `budgetbuddy-fints` hängt nur in `fints`; `budgetbuddy-fints-egress` hängt genau in `fints` und
      `fints-egress`; kein anderer Dienst hängt in `fints-egress`; der Egress-Dienst veröffentlicht keinen Port und trägt
      `read_only: true`, `cap_drop: [ALL]`, `security_opt: [no-new-privileges:true]` (wie der Sidecar; braucht der Proxy
      ein beschreibbares Verzeichnis, dann `tmpfs`, nicht `read_only: false`).
- [ ] `budgetbuddy-fints` hat in `environment` `HTTPS_PROXY` auf den Egress-Dienst und `NO_PROXY=localhost,127.0.0.1`.
- [ ] `scripts/compose-fints-network.test.mjs` prüft alle Punkte der beiden Kriterien oben, je mit Gegenbeweis (eine
      Variante von `compose.yaml`, in der der Punkt verletzt ist, lässt den Test rot werden).
- [ ] Die Proxy-Konfiguration im Repo erlaubt genau den Host `fints.ing.de` (Muster verankert, `fints.ing.de.evil.com`
      und `xfints.ing.de` passen nicht) und genau Port 443, alles andere ist abgelehnt (Default deny). Ein Test unter
      `scripts/` liest die Datei und prüft das, mit Gegenbeweis.
- [ ] `scripts/deploy-build.sh` baut `budgetbuddy-fints-egress:latest` vor `docker compose up`, und die Health-Schleife
      wartet auch auf `budgetbuddy-fints-egress`. `scripts/deploy-build.test.mjs` deckt beides ab (Build-Aufruf, ein
      `unhealthy` Egress-Container endet mit Exit 1).
- [ ] Neues Skript `scripts/fints-egress-probe.sh`, das `deploy-build.sh` nach der Health-Prüfung aufruft. Es führt im
      Container `budgetbuddy-fints` aus: (a) ohne Proxy direkt `https://example.org` scheitert (keine Route), (b) über den
      Proxy `https://example.org` scheitert (Proxy lehnt ab), (c) über den Proxy steht eine TLS-Verbindung zu
      `fints.ing.de:443` (nur Verbindungsaufbau, kein FinTS-Dialog, keine Zugangsdaten). Klappt (a) oder (b), endet der
      Deploy mit Exit 1 und dem Satz, welches Ziel erreichbar war. Scheitert nur (c), gibt es eine Warnung ohne Exit 1
      (die ING kann kurz weg sein). Die Probe nutzt Python aus dem Sidecar-Image, kein zusätzliches Werkzeug darin.
- [ ] Lokal mit Docker Desktop belegt: Stack aus `compose.yaml` (mit Dummy-`FINTS_PRODUCT_ID`) gestartet, Probe
      durchgelaufen, Ausgabe der drei Fälle im OUTCOME. Ein Aufruf an die ING mit Zugangsdaten passiert dabei nicht.
- [ ] Deploy auf einen bestehenden Stack (Netz `budgetbuddy_fints` existiert schon ohne `internal`): lokal nachgestellt
      mit dem alten `compose.yaml` von `main` hochfahren, dann `deploy-build.sh`-Ablauf mit dem neuen. Klappt das nicht
      ohne Handgriff (Compose meldet ein geändertes Netz), löst der Worker es im Repo (etwa neuer Netzname oder ein
      Schritt in `deploy-build.sh`, der nur dieses eine Netz neu anlegt) und nennt den Weg im OUTCOME. Ein Handgriff auf
      dem Host bleibt nicht übrig.
- [ ] Kommentar oben in `compose.yaml` (Abschnitt „Netz `fints`“) beschreibt den Egress-Weg; `fints-sidecar/README.md`
      nennt den Proxy; README-Delta für `infrastructure` beschreibt das heutige Verhalten.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Abgelehnt mit Roman (2026-12-04): Regel in `DOCKER-USER` per nftables/iptables auf dem Host. Arbeitet mit IP-Adressen
  (die ING kann sie wechseln), braucht root und eine eigene systemd-Pflege außerhalb des Repos; kdrft hat den Deploy
  gerade ohne sudo gemacht. Nur `internal: true` ohne Proxy sperrt auch die ING.
- Der normale Testlauf ruft nie die ING auf. Die Probe (c) läuft nur im Deploy und lokal von Hand, und sie baut nur eine
  TLS-Verbindung auf.
- `bb-bot` hängt an `budgetbuddy_default`. Das Netz `default` bleibt unverändert (Kommentar in `compose.yaml`).
- Der Healthcheck des Sidecars ruft `http://127.0.0.1:8080/health` über `urllib`. `NO_PROXY` hält ihn vom Proxy fern,
  auch wenn später jemand `HTTP_PROXY` setzt.

## Outcome

Das Netz `fints` ist `internal: true`. Der Sidecar erreicht die Welt nur über den neuen Dienst `budgetbuddy-fints-egress`
(`fints-egress/`: Alpine 3.22 per Digest, `tinyproxy=1.11.2-r0`, Port 8888, läuft als Nutzer `tinyproxy`, `read_only`,
`cap_drop: [ALL]`, `no-new-privileges`, kein tmpfs nötig, Healthcheck `nc -z 127.0.0.1 8888`). Der Proxy hängt in `fints`
und `fints-egress`, nicht in `default`. Der Sidecar hat `HTTPS_PROXY=http://budgetbuddy-fints-egress:8888` und
`NO_PROXY=localhost,127.0.0.1`.

**tinyproxy statt Squid:** tinyproxy lehnt einfaches HTTP an `fints.ing.de` ab. Mit `FilterURLs On` prüft er bei CONNECT
den Text `host:port`, bei einfachem HTTP die ganze URL `http://...`; das verankerte Muster `^fints\.ing\.de:443$` mit
`FilterDefaultDeny Yes` trifft also nur CONNECT zu fints.ing.de:443. Lokal mit rohen Anfragen gegen das gebaute Image
belegt: `CONNECT fints.ing.de:443` 200; `CONNECT example.org:443`, `xfints.ing.de:443`, `fints.ing.de.evil.com:443`
403 Filtered; `CONNECT fints.ing.de:80` 403 Access violation (`ConnectPort 443`); `GET http://fints.ing.de/`,
`GET http://fints.ing.de:443/`, `GET /` mit `Host: fints.ing.de:443` 403 Filtered.

Dateien:
- `compose.yaml`: Netze, Proxy-Dienst, Proxy-Variablen am Sidecar, Kommentar „Egress des Sidecars“ unter „Netz `fints`“.
- `scripts/compose-fints-network.test.mjs`: liest jetzt auch `read_only`, `cap_drop`, `security_opt`, Werte von
  Umgebungsvariablen und Netzoptionen. Neue Prüfungen mit Gegenbeweis für jeden Punkt der beiden ersten Kriterien.
- `scripts/fints-egress-config.test.mjs`: prüft `tinyproxy.conf` und `filter` (nur erlaubte Direktiven, Default deny,
  URL-Filter, `ConnectPort 443`, Muster verankert, nur Zeichen, die in JS und ERE gleich wirken), mit Gegenbeweisen
  (unverankert, `.` statt `\.`, `:[0-9]+`, zweites Muster, `Upstream`, `ReversePath` und andere).
- `scripts/fints-egress-probe.sh` plus `scripts/fints-egress-probe.test.mjs` (Stellvertreter `docker`): (a) direkt,
  (b) fremd über den Proxy, (c) TLS-Aufbau zu fints.ing.de:443 über `http.client` mit `set_tunnel` und `connect()`, ohne
  Anfrage. (a) oder (b) erreicht: Exit 1 mit Satz; nur (c) gescheitert: Warnung, Exit 0; Probe läuft nicht: Exit 1.
- `scripts/deploy-build.sh` plus `scripts/deploy-build.test.mjs`: baut `budgetbuddy-fints-egress:latest` vor
  `compose up`, wartet auf drei Container, ruft die Probe; neue Tests für Build-Fehler, `unhealthy` Proxy (Exit 1), Probe
  nach der Health und Exit 1 der Probe. Die Fälle der Probe selbst stehen nur in ihrem eigenen Test.
- `fints-sidecar/README.md`: Abschnitt „Netz“ mit dem Proxy.

**Lokal mit Docker Desktop (Compose 2.40.3) belegt**, Stack im Scratchpad, `FINTS_PRODUCT_ID` als Dummy, vorhandenes
`budgetbuddy:latest` (App-Build per PATH-Stellvertreter übersprungen, sonst der echte `deploy-build.sh`):
1. Alter Stand: `compose.yaml` von `main` hochgefahren, Netz `budgetbuddy_fints` `internal=false`. Die Probe gegen diesen
   Stand: „(a) ohne Proxy zu https://example.org: erreicht“, FEHLER, Exit 1 (Gegenbeweis der Probe).
2. `deploy-build.sh` mit dem neuen Stand: Compose meldete „Network budgetbuddy_fints Removed / Created“ und legte es ohne
   Handgriff als internal neu an. Ausgabe der Probe:
   - (a) ohne Proxy zu https://example.org: gescheitert (gaierror: [Errno -3] Temporary failure in name resolution)
   - (b) über den Proxy zu https://example.org: gescheitert (OSError: Tunnel connection failed: 403 Filtered)
   - (c) über den Proxy zu fints.ing.de:443 (nur TLS-Aufbau): erreicht
   - „Egress des Sidecars: nur fints.ing.de:443.“, „Deploy erfolgreich.“, Exit 0.
   Kein FinTS-Dialog, keine Zugangsdaten.
3. Zusätzlich geprüft: `budgetbuddy-app` erreicht `http://budgetbuddy-fints:8080/health` (`{"status": "ok"}`); ein
   Container nur in `budgetbuddy_default` erreicht `budgetbuddy-fints-egress:8888` nicht (Name nicht auflösbar).
   Zweiter Deploy auf den neuen Stand: Exit 0, kein Tailscale-Neustart.

**Beim Nachstellen gefunden und im Repo gelöst:** Compose stoppt für das neue Netz die App und startet sie nur neu, wenn
ihr Image gleich bleibt. Das ist bei diesem Deploy der Fall, weil die Task keine Datei aus dem App-Image ändert.
`tailscale_budgetbuddy` (per `network_mode: service:budgetbuddy-app`) blieb dann im alten, leeren Netz-Namensraum:
`wget http://127.0.0.1:5081/` aus dem Tailscale-Container ergab „Connection refused“, BB wäre über Tailscale nicht
erreichbar gewesen. `deploy-build.sh` vergleicht nach `compose up` die `StartedAt`-Zeiten und startet
`tailscale-budgetbuddy` neu, wenn die App später anlief (Docker kürzt Nullen der Nanosekunden, deshalb Vergleich ohne
`Z`). Im zweiten Durchlauf von altem Stand zum neuen: Neustart ausgelöst, danach „tailscale-erreicht-app“. Tests mit
Gegenprobe: Ohne den Neustart wird der Test „lief die App nach tailscale an …“ rot, mit `Z` im Vergleich werden zwei
Tests rot. Der Tailscale-Container startet dabei einmal neu (kurz nicht erreichbar).

Offen, nicht prüfbar ohne Host: welche Compose-Version auf docker-host läuft. Legt eine ältere Version das Netz nicht
neu an, schlägt Probe (a) an und der Deploy endet mit Exit 1 und dem Satz zum erreichten Ziel. Das ist dann ein sichtbarer
Fehler, keine stille Lücke.

Aufgeräumt: Stack per `docker compose down -v`, Images `budgetbuddy-fints:latest`, `budgetbuddy-fints-egress:latest`,
das Probe-Image und `alpine:3.22` entfernt. `budgetbuddy:latest` blieb unverändert. Fremde Container nicht angefasst.

README-Delta geprüft mit `npm run check:readme-delta -- --bc infrastructure --delta <datei>`: Exit 0, „Ganz nachlesen:
keine Einträge“. Gate: `./verify.sh` mit `VERIFY: PASS` (dotnet 6078 grün, node 426 grün).

Kann-Sammlung infrastructure (Zeile): Der Python-Teil der Probe ist nur im lokalen Docker-Lauf belegt, nicht im Gate,
weil ein Test dafür example.org oder die ING aufrufen müsste.
