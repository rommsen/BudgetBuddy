---
id: infrastructure-kdrft
title: "Sidecar `budgetbuddy-fints` im Compose-Stack mit eigenem Netz `fints`, Deploy baut beide Images über ein Skript im Repo"
status: done
type: chore
context: infrastructure
created: 2026-11-22
completed:
depends_on: [banking-import-xhvs8]
blocks: [infrastructure-wn83c]
tags: [fints, ing, deploy, compose, security, owner-run]
related_adrs: [0102, 0066]
related_research: []
prior_art: [ledger-b0b7q]
---

## Why
Teil von banking-import-r28hx (ING per FinTS). ADR 0102 Punkt 2 und 5: der Sidecar hängt nur in einem eigenen Netz
`fints` mit der App, `bb-bot` erreicht ihn nicht, kein veröffentlichter Port, die Produktnummer geht nur an den Sidecar.
Heute baut der Post-receive-Hook auf dem Host genau ein Image; der Hook liegt nur dort (Heredoc in
`scripts/setup-deploy-remote.sh`).

## What
- `compose.yaml`:
  - `budgetbuddy-app`: `networks: [default, fints]`, Umgebung `FINTS_SIDECAR_URL=http://budgetbuddy-fints:8080`.
  - Neuer Dienst `budgetbuddy-fints`: `image: budgetbuddy-fints:latest`, `container_name: budgetbuddy-fints`,
    `restart: unless-stopped`, `networks: [fints]`, `read_only: true`, `cap_drop: [ALL]`,
    `security_opt: [no-new-privileges:true]`, `FINTS_PRODUCT_ID=${FINTS_PRODUCT_ID:-}` (ohne `:?`, damit ein fehlender Wert
    nur den Sidecar verweigern lässt, nicht den ganzen Stack).
  - `networks: { fints: {} }`.
  - Der Kommentar „do not define a network of our own“ wird: das Standardnetz `budgetbuddy_default` nicht umbenennen oder
    ersetzen; `fints` ist ein Zusatznetz nur für App und Sidecar. Dazu ein Satz, dass `tailscale-budgetbuddy` über
    `network_mode: service:` im Netz `fints` mitsitzt und nur 443 auf 5081 weiterreicht.
- Neu `scripts/deploy-build.sh`: baut `budgetbuddy:latest` und `budgetbuddy-fints:latest` (`fints-sidecar/`) mit `set -e`
  vor `compose up`, prüft danach die Health beider Container.
- `scripts/setup-deploy-remote.sh`: der Hook ruft nach dem Checkout `$BUILD_DIR/scripts/deploy-build.sh`. Danach wandern
  Änderungen am Deploy mit dem Repo.
- `.env.example`: `FINTS_SIDECAR_URL` kommentiert (lokal `http://127.0.0.1:5091`). `FINTS_PRODUCT_ID` bleibt leerer Platzhalter.
- Ohne `FINTS_SIDECAR_URL` ist die ING im Server abgeschaltet (das Verhalten dazu liegt in banking-import-jjwms).

## Acceptance criteria
- [ ] 1. `docker compose config` auf die neue `compose.yaml` zeigt: `budgetbuddy-fints` nur im Netz `fints`,
      `budgetbuddy-app` in `default` und `fints`, kein `ports:` am Sidecar, `FINTS_PRODUCT_ID` nur am Sidecar und
      `FINTS_SIDECAR_URL` nur an der App. Ausgabe (ohne Werte) im Outcome.
- [ ] 2. Ein Wächter in `scripts/*.test.mjs` liest `compose.yaml` und wird rot, wenn `FINTS_PRODUCT_ID` an einem anderen
      Dienst als `budgetbuddy-fints` steht, wenn der Sidecar `budgetbuddy_default`/`default` bekommt oder einen Port
      veröffentlicht; mit eingebautem Gegenbeweis (Test-Doktrin Punkt 7, repo-weite Netz-Invariante).
- [ ] 3. Lokal mit einem Projekt-Namen `budgetbuddy` gestartet: das Netz `budgetbuddy_default` existiert weiter; ein
      Container im Netz `budgetbuddy_default` (Ersatz für `bb-bot`) erreicht `budgetbuddy-app:5081`, aber nicht
      `budgetbuddy-fints:8080` (Namensauflösung oder Verbindung scheitert). Befehle und Ergebnis im Outcome.
- [ ] 4. `scripts/deploy-build.sh` bricht bei einem fehlgeschlagenen Build eines der beiden Images vor `compose up` ab
      (gezeigt mit einem absichtlich kaputten Sidecar-Dockerfile, danach zurück).
- [ ] 5. `owner-run`: Roman erneuert den Hook auf dem Host einmal (Setup-Skript oder Hook-Teil), setzt `FINTS_PRODUCT_ID`
      in der `.env` des Hosts, deployt, und `docker ps` zeigt beide Container `healthy`; `/health` des Sidecars meldet keine
      fehlende Produktnummer. Der Worker schreibt die Schritte als Liste ins Outcome, Roman hakt ab.
- [ ] 6. Nach `docker compose down` und `up -d` findet `bb-bot` das Netz (Satz im Kommentar der `compose.yaml` bleibt
      richtig), geprüft im owner-run-Schritt.
- [ ] 7. `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
- Ausgehend erreicht der Sidecar per Compose jedes Ziel; ADR 0102 Punkt 2 sagt „nur die ING“. Heute schützt nur die feste
  URL im Code. Die Egress-Regel auf dem Host ist eine eigene Task (infrastructure-wn83c, Roman 2026-11-22).
- Rollback-Hinweis für den Deploy: Sobald ein `EntryImportedFromIng` geschrieben ist (ledger-jebte), kann ein älteres
  Image das Kassenbuch nicht mehr lesen (unbekannter Actor wird `failwith`). Das steht in der Deploy-Doku dieser Task.
- Optional ein kleines Infra-ADR „Deploy-Hook ruft `scripts/deploy-build.sh` aus dem Repo“, wenn der Worker es für nötig hält.

## Outcome

Erledigt 2026-12-02. Der FinTS-Sidecar steht im Compose-Stack (ADR 0102 Punkt 2 und 5), der Deploy baut beide Images über ein Skript im Repo.

**Dateien**
- `compose.yaml`: `budgetbuddy-app` mit `networks: [default, fints]` und `FINTS_SIDECAR_URL=http://budgetbuddy-fints:8080`; neuer Dienst `budgetbuddy-fints` (`image: budgetbuddy-fints:latest`, `container_name`, `restart: unless-stopped`, `networks: [fints]`, `read_only: true`, `cap_drop: [ALL]`, `security_opt: [no-new-privileges:true]`, `FINTS_PRODUCT_ID=${FINTS_PRODUCT_ID:-}`); `networks: { fints: {} }`. Kopfkommentar auf Deutsch neu: das Standardnetz `budgetbuddy_default` nicht umbenennen oder ersetzen, `fints` ist ein Zusatznetz nur für App und Sidecar, `tailscale-budgetbuddy` sitzt über `network_mode: service:` mit im Netz `fints` und reicht nur 443 auf 5081 weiter. Der Satz zu `bb-bot` nach `docker compose down` bleibt inhaltlich gleich.
- `scripts/deploy-build.sh` (neu): `set -euo pipefail`, baut erst `budgetbuddy-fints:latest` aus `fints-sidecar/` (der schnellere Build, mit Teststufe), dann `budgetbuddy:latest`, kopiert `compose.yaml` ins Stack-Verzeichnis, `docker compose up -d`, wartet höchstens `DEPLOY_HEALTH_TIMEOUT` (Vorgabe 120 s) auf `healthy` bei beiden Containern, sonst Exit 1 mit Containername und Status. Der Kopf dokumentiert den Rückweg: nach dem ersten `EntryImportedFromIng` kann ein älteres Image das Kassenbuch nicht lesen (`actorFromColumns` liefert `Error "Unbekannter Actor: IngImport"`, `src/Server/Ledger/Persistence.fs` macht daraus `failwith`), Reparatur dann nur nach vorn.
- `scripts/setup-deploy-remote.sh`: der Hook ruft nach dem Checkout `bash "$BUILD_DIR/scripts/deploy-build.sh" "$BUILD_DIR" "$STACK_DIR"` (per `bash`, damit kein Ausführungsbit nötig ist); Build, Kopie, `compose up` und Health-Prüfung im Hook entfallen.
- `scripts/deploy.sh`: Kopfkommentar beschreibt den neuen Ablauf.
- `.env.example`: `# FINTS_SIDECAR_URL=http://127.0.0.1:5091` kommentiert, mit Hinweis auf `npm run dev:fints`; `FINTS_PRODUCT_ID` bleibt leerer Platzhalter.

**Kriterium 1** (`docker compose config` in einem Scratch-Verzeichnis ohne `.env`, nur Schlüssel ausgegeben):
```
budgetbuddy-app       | networks: ['default', 'fints'] | network_mode: None | ports: None | env keys: ASPNETCORE_ENVIRONMENT, ASPNETCORE_URLS, BOT_API_TOKEN, BOT_MAX_AMOUNT_EUR, BUDGETBUDDY_ENCRYPTION_KEY, DATA_DIR, FINTS_SIDECAR_URL
budgetbuddy-fints     | networks: ['fints'] | network_mode: None | ports: None | env keys: FINTS_PRODUCT_ID | read_only: True | cap_drop: ['ALL'] | security_opt: ['no-new-privileges:true']
tailscale-budgetbuddy | networks: [] | network_mode: service:budgetbuddy-app | ports: None | env keys: TS_AUTHKEY, TS_EXTRA_ARGS, TS_USERSPACE
networks: default -> budgetbuddy_default, fints -> budgetbuddy_fints
```

**Kriterium 2**: `scripts/compose-fints-network.test.mjs` (10 Tests) liest `compose.yaml` mit einem kleinen Leser für den Block `services:` (Listen mit `- ` und in eckigen Klammern, `environment` als Liste oder Abbildung, Netze mit Optionen) und meldet: `FINTS_PRODUCT_ID` an einem anderen Dienst als `budgetbuddy-fints`, `FINTS_SIDECAR_URL` an einem anderen als `budgetbuddy-app`, Sidecar in `default`/`budgetbuddy_default` oder ohne `networks:` (dann im Standardnetz), veröffentlichter Port, `network_mode` am Sidecar, ein Dienst mit `network_mode: service:budgetbuddy-fints`, App nicht in beiden Netzen. Gegenbeweise an einer Vorlage im selben Test, je Regel mindestens ein kaputter Fall. Vor der Änderung an `compose.yaml` war nur der Test auf die echte Datei rot (Dienst fehlt, App-Netze, Sidecar-URL), alle Gegenbeweise grün.

**Kriterium 3** (lokal, Docker 29, Projektname `budgetbuddy`, Scratch-Verzeichnis mit Kopie der `compose.yaml`, Testwert als Produktnummer, Tailscale nicht gestartet):
- `docker compose up -d budgetbuddy-app budgetbuddy-fints`: Netze `budgetbuddy_default` und `budgetbuddy_fints` angelegt, beide Container `healthy`.
- `docker run --rm --network budgetbuddy_default curlimages/curl -s -o /dev/null -w '%{http_code}' http://budgetbuddy-app:5081/` → `HTTP 200`.
- `docker run --rm --network budgetbuddy_default curlimages/curl -sS --max-time 10 http://budgetbuddy-fints:8080/health` → `curl: (6) Could not resolve host: budgetbuddy-fints`.
- Per IP des Sidecars aus `budgetbuddy_default`: `curl: (28) Connection timed out after 5007 milliseconds`.
- Aus der App: `docker exec budgetbuddy-app curl http://budgetbuddy-fints:8080/health` → `{"status": "ok"} HTTP 200`.
- `docker inspect budgetbuddy-fints`: Netze nur `budgetbuddy_fints`, `ReadonlyRootfs true`, `CapDrop [ALL]`, `no-new-privileges:true`, keine `PortBindings`. Der Sidecar läuft mit `read_only` ohne Schreibfehler.
- Danach `docker compose down` und `up -d` ohne Produktnummer: `budgetbuddy_default` und `budgetbuddy_fints` neu angelegt, App `healthy`, Sidecar `unhealthy`, `/health` aus der App `{"status": "error", "message": "Produktnummer fehlt."} HTTP 503`. Ein fehlender Wert legt also nur den Sidecar still. Zum Schluss `down` und lokales Sidecar-Image entfernt. Als App-Image diente das vorhandene lokale `budgetbuddy:latest` (amd64 unter Emulation), für die Netzprüfung reicht das. Hinweis: das vorher lokal verwaiste Netz `budgetbuddy_default` (ohne Container) ist nach dem `down` weg.

**Kriterium 4**: Verhalten in `scripts/deploy-build.test.mjs` (5 Tests, Stellvertreter `docker` vorn im PATH): Build des Sidecars oder der App scheitert → Exit ungleich 0, kein `compose`-Aufruf, keine Kopie; Erfolg → beide Builds vor `compose up -d`, Exit 0; Sidecar oder App nicht healthy → Exit 1 mit Containername. Gegenprobe: ohne `-e` in `set -euo pipefail` werden die beiden Abbruch-Tests rot. Zusätzlich echt gezeigt: Kopie von `fints-sidecar/` mit `RUN false  # absichtlich kaputt` in der Laufzeitstufe, `bash scripts/deploy-build.sh <scratch-build> <scratch-stack>` → `ERROR: failed to build`, Exit 1, weder „Baue budgetbuddy:latest“ noch `compose` im Log, Stack-Verzeichnis leer, laufende Container unverändert. Die Kopie ist gelöscht, das echte Dockerfile wurde nicht angefasst.

**Kriterium 5 und 6 (owner-run, Roman hakt ab)**:
1. Auf dem Entwicklungsrechner: `./scripts/setup-deploy-remote.sh` einmal laufen lassen (erneuert den Hook; legt das Bare-Repo nur an, wenn es fehlt, `git init --bare` auf einem bestehenden ist harmlos, und kopiert die neue `compose.yaml` ins Stack-Verzeichnis).
2. Auf docker-host in `/opt/stacks/budgetbuddy/.env` `FINTS_PRODUCT_ID=<eigene Nummer>` eintragen.
3. Datenbank sichern: `/opt/stacks/budgetbuddy/data/budgetbuddy.db` nach `~/backups/`.
4. Deployen: `scripts/deploy.sh` (oder `git push deploy main`). Die Hook-Ausgabe endet mit „Deploy erfolgreich, beide Container healthy.“
5. `docker ps` zeigt `budgetbuddy-app` und `budgetbuddy-fints` mit `(healthy)`.
6. `docker exec budgetbuddy-app curl -s http://budgetbuddy-fints:8080/health` meldet `{"status": "ok"}`, nicht „Produktnummer fehlt.“
7. `docker network inspect budgetbuddy_default` listet `bb-bot` (der Proxy hängt weiter dran), `budgetbuddy-fints` steht dort nicht.
8. Kriterium 6: einmal `docker compose down` und `docker compose up -d` in `/opt/stacks/budgetbuddy`, dann `bb-bot` neu starten; `/bot/` antwortet wieder über den Proxy und `docker network inspect budgetbuddy_default` listet `bb-bot`.

**Kriterium 7**: `./verify.sh` im Worktree: `VERIFY: PASS (dotnet 5898 grün, node 376 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`.

Kein ADR: die Entscheidung „Hook ruft `scripts/deploy-build.sh` aus dem Repo“ steht im Task-Text und im README-Bullet „Deploy prüfen“. Keine README eines anderen BC betroffen.
