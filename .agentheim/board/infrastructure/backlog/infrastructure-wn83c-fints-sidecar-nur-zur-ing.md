---
id: infrastructure-wn83c
title: "Der FinTS-Sidecar erreicht ausgehend nur fints.ing.de:443: Netz `fints` ohne Route nach außen, Weg nur über einen eigenen Egress-Proxy im Compose"
status: backlog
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
