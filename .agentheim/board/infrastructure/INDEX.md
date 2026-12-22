# infrastructure — Index

Catalog of everything in this bounded context: tasks by status, ADRs scoped to this BC,
research touching this BC, and concept synthesis pages.

> Updated by: `model` (tasks), `work` (BC-scoped ADRs, concept page links), `research` (BC-scoped reports).

---

## Tasks by status

<!-- task-counts:start -->
- **Backlog:** 7
- **Todo:** 0
- **Doing:** 1
- **Done:** 71
<!-- task-counts:end -->

### Todo
<!-- todo-list:start -->
<!-- todo-list:end -->

### Doing
<!-- doing-list:start -->
- **infrastructure-dt2ta** — "Nutzer anlegen und den Urheber durch alle Befehle führen" (feature) — `doing/infrastructure-dt2ta-nutzer-und-urheber.md`
<!-- doing-list:end -->

### Done (current-month entries live; older months archived verbatim under `done-archive/` — kept for prior-art search, ADR-0039 convention)
<!-- done-list:start -->
- **infrastructure-wjwqv** — "`IsSome` plus `.Value` und ausgelagerte Guards im Client durch Pattern Matching ersetzen" (chore) — `done/infrastructure-wjwqv-partielle-zugriffe-client.md`
- **infrastructure-hmg3f** — Partielle Zugriffe im Server durch Pattern Matching ersetzen, wo der Guard nicht am Zugriff steht (chore) — `done/infrastructure-hmg3f-partielle-zugriffe-server.md`
- **infrastructure-gc8t7** — Rule für partielle Zugriffe, auf die review-backend und review-frontend verweisen, damit Worker sie vermeiden und Reviews sie melden (chore) — `done/infrastructure-gc8t7-review-agents-partielle-zugriffe.md`
- **infrastructure-k7t3q** — Skizzen dürfen die Arbitrary-Schriftgrößen der Typografie-Skala aus Tokens.fs tragen (feature) — `done/infrastructure-k7t3q-skizzen-schriftgroessen-aus-tokens.md`
- **infrastructure-xwkss** — Vergleich Skizze gegen BB per Skript, je data-testid und Breite Klassen und berechnete Stile, für Worker und Verifier (feature) — `done/infrastructure-xwkss-skizzen-vergleich-per-skript.md`
- **infrastructure-wva2t** — Skizzen als HTML mit BBs gebautem CSS im Repo, damit der Worker sie nur noch nach Feliz überträgt und der Abgleich per Skript läuft (feature) — `done/infrastructure-wva2t-skizzen-als-html-mit-bb-css.md`
- **infrastructure-yr83a** — "Firefox-Worker bricht nach Proxy-Neustart POST-Anfragen ab, nur Abmelden hilft" (bug) — `done/infrastructure-yr83a-firefox-worker-bricht-post-nach-proxy-neustart-ab.md`
- **infrastructure-w7x9j** — "check:readme-delta prüft Handänderungen und meldet Sätze zu einer noch nicht angeschlossenen Fähigkeit ohne Hinweis „ohne Aufrufer“" (feature) — `done/infrastructure-w7x9j-readme-delta-check-handaenderungen-ohne-aufrufer.md`
- **infrastructure-b2d9t** — "Browser-Tests im Gate ausdünnen: es bleibt, was nur der Browser zeigen kann oder ein täglicher Ablauf ist" (chore) — `done/infrastructure-b2d9t-browser-tests-ausduennen.md`
- **infrastructure-s4w7k** — "Zustandsliste des Layout-Sweeps auf rund ein Drittel zusammenstreichen: je Lage ein Zustand, Varianten fallen weg" (chore) — `done/infrastructure-s4w7k-zustandsliste-des-sweeps-zusammenstreichen.md`
- **infrastructure-mshaf** — "Gate ohne Sweeps: Layout- und Tasten-Sweep samt Gegenbeweisen laufen nur noch auf Aufruf und vor dem Deploy, Browser-Tests nur bei Client-Änderungen, zwei Stränge statt vier, Obergrenze für die Zustandsliste" (chore) — `done/infrastructure-mshaf-gate-schneller-und-stabil.md`
- **infrastructure-r3k7w** — "Remoting-Rundreise gegen den echten Server für Liste in der Anfrage, Map, Set, Result und int64 im Fable-5-Kompilat" (chore) — `done/infrastructure-r3k7w-remoting-rundreise-weitere-typformen.md`
- **infrastructure-v8f6m** — "Deploy blockiert: Docker-Bau scheitert im postinstall von vite-plugin-fable 0.2.1 mit SDK 10.0.404. Umstieg auf vite-plugin-fable 0.6.1 mit Vite 8, Fable 5 und Feliz 3" (bug) — `done/infrastructure-v8f6m-client-bau-ohne-plugin-postinstall.md`
- **infrastructure-g4wy8** — "Spike: Warum brechen Anfragen zwischen Browser und Tailscale-Proxy mit Http error (0) ab?" (spike) — `done/infrastructure-g4wy8-verbindungsabbrueche-ursache.md`
- **infrastructure-kjbhs** — "Wächter: kein sudo in Skripten und compose.yaml, weil docker-host kein sudo hat; setup-deploy-remote.sh ohne sudo-Fallbacks" (chore) — `done/infrastructure-kjbhs-kein-sudo-auf-docker-host.md`
- **infrastructure-wn83c** — "Der FinTS-Sidecar erreicht ausgehend nur fints.ing.de:443: Netz `fints` ohne Route nach außen, Weg nur über einen eigenen Egress-Proxy im Compose" (chore) — `done/infrastructure-wn83c-fints-sidecar-nur-zur-ing.md`
- **infrastructure-h4q8n** — "Expecto-Lauf bleibt unter hoher Last ohne Ausgabe stehen" (bug) — `done/infrastructure-h4q8n-expecto-lauf-bleibt-unter-hoher-last-ohne-ausgabe-stehen.md`
- **infrastructure-rm6zb** — "Wächter gegen Formatangaben in interpolierten Strings unter src/Client und src/Shared" (chore) — `done/infrastructure-rm6zb-waechter-formatangaben-interpolierte-strings.md`
- **infrastructure-kdrft** — "Sidecar `budgetbuddy-fints` im Compose-Stack mit eigenem Netz `fints`, Deploy baut beide Images über ein Skript im Repo" (chore) — `done/infrastructure-kdrft-fints-sidecar-im-compose-und-deploy.md`
<!-- done-list:end -->

### Backlog
<!-- backlog-list:start -->
- **infrastructure-hndrc** — "„Wer bist du?“ je Gerät, Nutzer in den Einstellungen, Name in der Historie" (feature) — `backlog/infrastructure-hndrc-wer-bist-du-und-nutzer-in-den-einstellungen.md`
- **infrastructure-h9xj7** — "readme-delta-check findet Bezeichner, die der Code-Diff löscht, in allen READMEs: Prüfung 9 mit --removed-from <ref>" (feature) — `backlog/infrastructure-h9xj7-readme-gate-geloeschte-bezeichner.md`
- **infrastructure-p8pt8** — "check:readme-delta Prüfung 9: Begriffe, die der Diff aus src entfernt, in der README melden" (chore) — `backlog/infrastructure-p8pt8-readme-delta-pruefung-entfernte-begriffe.md`
- **infrastructure-p4wa4** — README-Delta-Gate, Liste „ganz nachlesen“ über die ganze README (chore) — `backlog/infrastructure-p4wa4-readme-nachlesen-ganze-readme.md`
- **infrastructure-hgbey** — "Kann-Sammlung infrastructure" (chore) — `backlog/infrastructure-hgbey-kann-sammlung-infrastructure.md`
- **infrastructure-phadg** — "Altlasten nach der Test-Doktrin: nachgebaute Tests und Quelltext-Tests auf View-Verdrahtung ersetzen" (chore) — `backlog/infrastructure-phadg-altlasten-test-doktrin.md`
- **infrastructure-jsys4** — "Web-Push-Kanal mit Abo in den Einstellungen, zuerst auf echten Geräten bewiesen" (feature) — `backlog/infrastructure-jsys4-web-push-kanal.md`
<!-- backlog-list:end -->


## Pointers

- Knowledge half (ADRs / research / concepts / BC README) for this BC: `../../knowledge/contexts/infrastructure/INDEX.md`
