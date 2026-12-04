---
id: infrastructure-kjbhs
title: "Wächter: kein sudo in Skripten und compose.yaml, weil docker-host kein sudo hat; setup-deploy-remote.sh ohne sudo-Fallbacks"
status: doing
type: chore
context: infrastructure
created: 2026-12-04
completed:
depends_on: []
blocks: []
tags: [deploy, waechter, learn]
related_adrs: []
related_research: []
prior_art: [infrastructure-kdrft]
---

## Why
Auf docker-host gibt es kein sudo, `/opt/repos` und `/opt/stacks` gehören dem Deploy-Nutzer. Trotzdem bekam Code, der
dort läuft, zweimal `sudo`: 9a55d706 (Post-receive-Hook kopierte `compose.yaml` mit sudo) und e1dea7ab
(`scripts/setup-deploy-remote.sh` legte das Bare-Repo an und verschob `compose.yaml` unbedingt mit sudo; Regressionstest
nachgeholt in e604d621). Kein Test und keine Regel kennt die Tatsache, der Fehler zeigte sich jedes Mal erst beim
owner-run auf dem Host. Die Fallbacks in `setup-deploy-remote.sh` rufen heute noch sudo, genau in dem Zweig, der auf dem
Host scheitern würde. Ort per `learn`, freigegeben von Roman am 2026-12-04.

## What
- Neuer Wächter `scripts/no-sudo.test.mjs` (repo-weite Invariante, Test-Doktrin Punkt 7 mit eingebautem Gegenbeweis):
  kein Aufruf von `sudo` in `scripts/*.sh`, in Skripten unter `scripts/` außer `*.test.mjs` und in `compose.yaml`.
  Kommentarzeilen zählen nicht. Ein Treffer nennt Datei und Zeile. Die Erkennung ist eine reine Funktion auf Text.
- `scripts/setup-deploy-remote.sh` ohne sudo: Bare-Repo per `test -d $BARE_REPO || git init --bare $BARE_REPO`,
  `compose.yaml` per `mkdir -p $STACK_DIR && cat … > $STACK_DIR/compose.yaml && rm …`. Der Kommentar nennt 9a55d706,
  e1dea7ab und den Wächter.
- `scripts/setup-deploy-remote.test.mjs`: der Stellvertreter `sudo` scheitert immer (wie auf dem Host); der Fall „Fehlt
  das Bare-Repo“ legt es ohne sudo an; der Fall „compose.yaml im Stack fehlt“ legt Verzeichnis und Datei ohne sudo an.

## Acceptance criteria
- [ ] `scripts/no-sudo.test.mjs` ist grün auf dem Stand nach dieser Task und meldet jeden Treffer mit `datei:zeile`.
- [ ] Gegenbeweis im selben Test: `sudo` am Zeilenanfang, nach `ssh "$REMOTE" "…` in Anführungszeichen, nach `&&`,
      nach `;` und in `$(sudo …)` wird gemeldet; `# sudo …` als Kommentar und ein Wort wie `pseudo` nicht.
- [ ] Gegenprobe belegt im OUTCOME: die alte Zeile von vor diesem Fix (`sudo mkdir -p $STACK_DIR && sudo mv …`) in
      `setup-deploy-remote.sh` eingesetzt macht den Wächter rot, danach wiederhergestellt.
- [ ] `setup-deploy-remote.sh` enthält kein `sudo` mehr außerhalb von Kommentaren.
- [ ] `scripts/setup-deploy-remote.test.mjs`: Mit scheiterndem sudo laufen „Bare-Repo fehlt“ und „compose.yaml im Stack
      fehlt“ mit Exit 0 durch, kein sudo-Aufruf; die bestehenden Fälle bleiben grün.
- [ ] README-Delta für `infrastructure` (Bullet **Deploy prüfen** oder ein eigener Bullet): docker-host hat kein sudo,
      Skripte rufen keins auf, geprüft von `scripts/no-sudo.test.mjs`. Vorher mit `npm run check:readme-delta` geprüft.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Muster für die Erkennung: ein Treffer ist `sudo` als eigenes Wort, gefolgt von Leerraum, außerhalb einer Zeile, die
  (nach Leerraum) mit `#` beginnt. Bei `.mjs` zählt `//` als Kommentar.
- Live-Dienste: kein Aufruf gegen docker-host, `ssh` und `scp` nur als Stellvertreter (Doktrin Punkt 12).
- Modelliert und direkt gestartet auf Romans Anweisung („modelliere und starte den gleich“, 2026-12-04).
