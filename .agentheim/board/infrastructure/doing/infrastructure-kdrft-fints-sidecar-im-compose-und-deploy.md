---
id: infrastructure-kdrft
title: "Sidecar `budgetbuddy-fints` im Compose-Stack mit eigenem Netz `fints`, Deploy baut beide Images über ein Skript im Repo"
status: doing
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
