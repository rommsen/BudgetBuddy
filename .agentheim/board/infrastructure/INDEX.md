# infrastructure — Index

Catalog of everything in this bounded context: tasks by status, ADRs scoped to this BC,
research touching this BC, and concept synthesis pages.

> Updated by: `model` (tasks), `work` (BC-scoped ADRs, concept page links), `research` (BC-scoped reports).

---

## Tasks by status

<!-- task-counts:start -->
- **Backlog:** 6
- **Todo:** 0
- **Doing:** 0
- **Done:** 66
<!-- task-counts:end -->

### Todo
<!-- todo-list:start -->
<!-- todo-list:end -->

### Doing
<!-- doing-list:start -->
<!-- doing-list:end -->

### Done (current-month entries live; older months archived verbatim under `done-archive/` — kept for prior-art search, ADR-0039 convention)
<!-- done-list:start -->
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
- **infrastructure-q8f3n** — "Gate ohne Flakes: Ledger-Replay mit fremden Perf-Buchungen, AC14-Zeittest, Design-System-Export und regeln-panel werden deterministisch" (bug) — `done/infrastructure-q8f3n-gate-flakes.md`
- **infrastructure-x7p2e** — "Expecto wieder schnell: testSequenced nur bei geteiltem Zustand, lange Aufzählungen teilen, Ziel höchstens 30 s" (chore) — `done/infrastructure-x7p2e-expecto-laufzeit.md`
- **infrastructure-ewasy** — README-Delta-Gate meldet alten Wortlaut, der nach einem replace anderswo in der README stehen bleibt (chore) — `done/infrastructure-ewasy-readme-delta-alter-wortlaut.md`
- **infrastructure-jc1y1** — "Die 61 [layout]-Tests aufräumen: Designwert-Assertions löschen, Invarianten dem Sweep überlassen, Verhaltens-Assertions in passende Tests oder nach .NET verschieben" (chore) — `done/infrastructure-jc1y1-layouttests-aufraeumen.md`
- **infrastructure-nx14s** — "Layout-Invarianten als ein generischer Sweep über alle Routen und Breiten statt als Designwerte je Komponente, mit Doktrin-Regel für Layout-Regressionen" (chore) — `done/infrastructure-nx14s-layout-invarianten-sweep.md`
- **infrastructure-vp308** — "Fehler über die Grenze: kein Stacktrace an den Client, kein YNAB-Rohtext an Client, Bob und in events" (bug) — `done/infrastructure-vp308-fehler-ueber-die-grenze-ohne-stacktrace-und-ynab-rohtext.md`
- **infrastructure-k84s2** — "Geldanzeige und Vorbelegung runden halbe Cent kaufmännisch über roundHalfUp" (bug) — `done/infrastructure-k84s2-geldanzeige-rundet-halbe-cent-kaufmaennisch.md`
- **infrastructure-w7d2c** — "YnabClient.createTransactions hat keinen Aufrufer mehr und fliegt raus" (chore) — `done/infrastructure-w7d2c-ynabclient-createtransactions-hat-keinen-aufrufer-mehr-und-f.md`
- **infrastructure-e4vq7** — "Gemeinsame Ereignistabelle `events`: Schema, append-only-Trigger, `UNIQUE(stream_id, stream_version)`, Befehls-Id, generisches Anhängen und Laden; Tests belegen Konflikt bei gleicher Stream-Version, Rollback und das Verhalten von `BeginTransaction`" (feature) — `done/infrastructure-e4vq7-gemeinsame-ereignistabelle-events-schema-append-only-trigger.md`
- **infrastructure-c7f53** — "Event Sourcing für die Kernkontexte ledger und budgeting mit gemeinsamem Ereignis-Umschlag; Reports als Read Models darauf, alles andere bleibt Zustand" (decision) — `done/infrastructure-c7f53-event-sourcing-fuer-kernkontexte.md`
- **infrastructure-d1dwb** — "Gate startet Expecto direkt über die Tests.dll statt über dotnet test: 14 statt 168 Sekunden" (chore) — `done/infrastructure-d1dwb-expecto-direkt-im-gate.md`
- **infrastructure-shsvf** — "Gate übersetzt den Client einmal: test:scripts und der Design-System-Export nutzen das Bundle aus npm run build" (chore) — `done/infrastructure-shsvf-fable-einmal-bauen-im-gate.md`
- **infrastructure-b3t9k** — "Browser-Tests nach Begründung statt fester Obergrenze: Kennung im Testnamen, Flows in fester Liste, je Flow höchstens ein Happy Path, die Zahl wird nur gemeldet" (chore) — `done/infrastructure-b3t9k-browser-tests-nach-begruendung.md`
- **infrastructure-t5m2b** — "Browser-Tests auf das reduzieren, was nur der Browser prüfen kann, Logik wandert in MVU-Tests" (chore) — `done/infrastructure-t5m2b-browser-waechter-durchsicht.md`
- **infrastructure-h4q8v** — "Wächter ledger-read-retry: mögliches Lastrennen bei abortWindowMs 200" (bug) — `done/infrastructure-h4q8v-w-chter-ledger-read-retry-m-gliches-lastrennen-bei-abortwind.md`
- **infrastructure-p747v** — "Serverzeit: Quick Add, Import und YNAB-Abfragen rechnen mit dem Berliner Kalendertag statt mit DateTime.Today" (bug) — `done/infrastructure-p747v-kalendertag-berlin-statt-serverzeit.md`
<!-- done-list:end -->

### Backlog
<!-- backlog-list:start -->
- **infrastructure-k7t3q** — Skizzen dürfen die Arbitrary-Schriftgrößen der Typografie-Skala aus Tokens.fs tragen (feature) — `backlog/infrastructure-k7t3q-skizzen-schriftgroessen-aus-tokens.md`
- **infrastructure-xwkss** — Vergleich Skizze gegen BB per Skript, je data-testid und Breite Klassen und berechnete Stile, für Worker und Verifier (feature) — `backlog/infrastructure-xwkss-skizzen-vergleich-per-skript.md`
- **infrastructure-p4wa4** — README-Delta-Gate, Liste „ganz nachlesen“ über die ganze README (chore) — `backlog/infrastructure-p4wa4-readme-nachlesen-ganze-readme.md`
- **infrastructure-hgbey** — "Kann-Sammlung infrastructure" (chore) — `backlog/infrastructure-hgbey-kann-sammlung-infrastructure.md`
- **infrastructure-phadg** — "Altlasten nach der Test-Doktrin: nachgebaute Tests und Quelltext-Tests auf View-Verdrahtung ersetzen" (chore) — `backlog/infrastructure-phadg-altlasten-test-doktrin.md`
- **infrastructure-jsys4** — "Web-Push-Kanal mit Abo in den Einstellungen, zuerst auf echten Geräten bewiesen" (feature) — `backlog/infrastructure-jsys4-web-push-kanal.md`
<!-- backlog-list:end -->


## Pointers

- Knowledge half (ADRs / research / concepts / BC README) for this BC: `../../knowledge/contexts/infrastructure/INDEX.md`
