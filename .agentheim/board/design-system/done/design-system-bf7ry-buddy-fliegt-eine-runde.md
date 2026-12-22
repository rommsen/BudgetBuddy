---
id: design-system-bf7ry
title: Buddy fliegt eine Runde, wenn der Zeiger auf seinem Kopf ruht und beim ersten Laden nach einem Deploy (nur am PC)
status: done
type: feature
context: design-system
created: 2026-12-22
completed:
depends_on: [design-system-001]
blocks: []
tags: [design-system, marke, motion]
related_adrs: [0057, 0087, 0120]
related_research: []
prior_art: [design-system-x1abn, design-system-f7pe3]
---

## Why
Roman, 2026-12-22: ein kleines Gadget. Buddy soll aus seiner Ecke kommen, größer werden, einmal weich über den
Bildschirm fliegen und wieder in der Ecke verschwinden. Auslöser: nach einem Deploy und wenn der Mauszeiger länger auf
dem Roboter liegt.

## What
Buddy klettert aus der Kachel in der Seitenleiste (`Navigation.brandMark`, ab 1024 px), fliegt eine Route und landet
wieder in der Kachel. Vorlage ist die Skizze `design/skizzen/design-system-bf7ry/flug.html` mit drei Routen (Runde, Nah
vorbei, Looping), der Ansicht „Auf der Stelle“ und drei Tempi. Das Feld unten rechts gehört nur zur Skizze.

Buddy ist unterwegs selbst aktiv (Roman, 2026-12-22: „wenn er selber ein bisschen aktiv Dinger tun würde“). Er blinzelt,
schaut in Flugrichtung, der freie Arm schwingt nach. Dazu je Route: winken, zwinkern, die Münze werfen und fangen
(Runde), winken und zwinkern (Nah vorbei), beide Arme hoch (Looping).

Buddy ist eine 3D-Figur (Roman, 2026-12-22: „als 3D-Figur, sodass er sich auch umdreht, wenn er zurückfliegt“). Er
schaut in Flugrichtung, fliegt mit dem Rücken zum Betrachter zurück und dreht sich vor der Kachel fertig um. Die Münze
steigt beim Wurf senkrecht und nach außen, weg vom Kopf, und überschlägt sich.

Technik der Skizze: WebGL 2 ohne Bibliothek, rund 200 Zeilen im Skript der Skizze. Jedes Teil ist ein aufgeblasener
Umriss (`TEILE` im Skript), von vorn mit den Farben aus `buddy-figur-2048.jpeg` bezogen (`buddy-teile.webp`), die dunkle
Kontur ist eine etwas größere Hülle. Dazu `buddy-flamme.webp`. Beide Bilder zusammen rund 165 KB. `teile.mjs` neben der
Skizze erzeugt `buddy-teile.webp` und `TEILE` neu. Neu gestaltet sind die Rückseiten von Kopf (Lüftungsschlitze) und
Rumpf (Klappe mit Leuchte), in keinem Entwurf gab es sie.

**Version des Servers:** `scripts/deploy-build.sh` gibt dem Bau von `budgetbuddy:latest` den Zeitpunkt (UTC) als Build-Argument
mit, das Dockerfile legt ihn als `BB_VERSION` in der letzten Stufe ab. Jeder Deploy hat damit eine neue Version, ein
Neustart des Containers behält sie. Der Server gibt sie über einen eigenen Lesezugriff heraus, ohne Secrets. Lokal fehlt
sie, dann gibt es keinen Flug nach einem Deploy.

**Freigegeben (Roman, 2026-12-22):** Skizze samt 3D-Form und neuer Rückseite, „Runde“ beim Halten, „Nah vorbei“ nach jedem
Deploy, Tempo „Normal“, Ausnahme von den Markenregeln. Looping, „Auf der Stelle“, die anderen Tempi, der Messwert und
das Feld unten rechts bleiben nur in der Skizze.

## Acceptance criteria
- [ ] Ruht der Mauszeiger 1 Sekunde auf der Kachel, startet die „Runde“ im Tempo „Normal“, vorher zittert der Kopf wie in
      der Skizze. Geht der Zeiger vorher weg oder klickt Roman, gibt es keinen Flug, der Klick führt wie heute zur
      Übersicht. Für einen zweiten Flug muss der Zeiger die Kachel verlassen und neu ruhen.
- [ ] Nach jedem Deploy, auch einem reinen Server-Deploy, fliegt Buddy beim Laden genau einmal „Nah vorbei“: Die Version
      des Servers weicht von der zuletzt gemerkten ab (`localStorage`). Ohne gemerkte Version (erster Besuch), ohne
      Version vom Server oder bei einem Fehler beim Lesen gibt es keinen Flug und keine Meldung.
- [ ] Gemerkt wird die Version nach der Landung (beim ersten Besuch sofort). Lädt die PWA nach dem Deploy noch einmal neu
      (ADR 0057), fliegt Buddy nach dem Neuladen, nicht davor: Solange ein neuer Service Worker wartet, startet nichts.
- [ ] Der Zeitstempel kommt beim Bauen ins Image: `scripts/deploy-build.sh` übergibt ihn, ein Neustart ohne Deploy ändert
      ihn nicht.
- [ ] Während des Flugs bleibt BB bedienbar: Die Bühne nimmt keine Klicks an und ist für Screenreader verborgen, ein
      zweiter Auslöser startet nichts.
- [ ] Mit `prefers-reduced-motion: reduce`, unter 1024 px und ohne WebGL 2 gibt es keinen Flug und keinen Fehler.
- [ ] Nach der Landung ist die Bühne unsichtbar, der Kopf steht wieder in der Kachel, es läuft kein `requestAnimationFrame`.
- [ ] Zeichner und Bilder (`buddy-teile.webp`, `buddy-flamme.webp`, `TEILE`) lädt der Client erst beim Halten oder vor dem Flug
      nach einem Deploy, als eigenes JS-Modul außerhalb des App-Bündels. Die Bilder stehen nicht im Precache.
- [ ] Der Knopf der Marke hat keinen `title` mehr (der Tooltip läge beim Halten über dem Kopf), `aria-label` bleibt.
- [ ] `standards/frontend/brand/README.md` und der Kommentar an `Navigation.brandMark` nennen die Ausnahme für den Flug
      (ganze Figur, freigestellt, 3D-Form, neue Rückseiten, Schattierung). Styleguide §6 hat einen Eintrag für diese
      eine Ausnahme von „subtil, schnell“ mit Auslösern, Wann und Wann nicht, das Inventar nennt `Navigation.buddyFlight`.
- [ ] `teile.mjs` liegt unter `scripts/` neben `brand-icons.mjs` und schreibt Bild und `TEILE` für die App, die Marken-README
      nennt den Aufruf.
- [ ] Der Flug ruckelt nicht: Aufbau wie in der Skizze (Ausschnitt in fester Fläche von 1600 × 1280 px, kein Hochladen von
      Bildern im Flug, Funken in WebGL, geglättete Uhr mit Start nach vier ruhigen Bildern, Spline mit stetiger
      Beschleunigung). In Firefox und Chrome gegen eine leere Seite unter gleicher Last gemessen, Werte im OUTCOME.
- [ ] `npm run skizze:vergleich -- design-system-bf7ry`: für `buddy-*` keine Unterschiede. Abweichungen nur `skizze-*` (Regler)
      und die Seite Reports dahinter, beide gehören nicht zu dieser Task.
- [ ] Auf dem Rückflug zeigt Buddy den Rücken, bei der Landung schaut er wieder nach vorn. Die Münze berührt beim Wurf
      den Kopf nicht. [human-eye]
- [ ] Flug, Winken, Zwinkern und Münzwurf wirken weich und sehen aus wie in der Skizze, ohne sichtbare Naht oder
      dunkle Striche. [human-eye]

## Notes
- Skizze zum Ansehen: https://claude.ai/artifact/B3aJ1PpSwdFowJRqdotNpP. Aus dem Repo per `file://` geöffnet sperrt der
  Browser die Bilder für WebGL, dafür `npm run skizze:artifact -- design-system-bf7ry flug`.
- Der Zeichner aus `flug.html` wird das JS-Modul, F# startet ihn nur (Route, Kachel). Ob geflogen wird, entscheidet eine
  reine Funktion wie `Pwa.decide`, ohne Browser testbar.
- `globPatterns` in `vite.config.js` enthält kein `webp`, die Bilder kommen also ohne Änderung nicht in den Precache.
- Neuer Lesezugriff: Laufzeitfallen zu Remoting-Fixtures und Giraffe `choose` in `CLAUDE.md` beachten.
- Die Flamme ist einmalig freigestellt (Transparenz aus dem Abstand zum Grund) und kommt als fertige Datei dazu.
- In Firefox kostet jedes Hochladen eines Canvas zur Grafikkarte bis 50 ms, deshalb setzt der Shader Augen und Mund.

## Outcome

Buddy fliegt am PC eine „Runde“, wenn der Mauszeiger 1 Sekunde auf der Kachel ruht, und nach jedem Deploy beim Laden einmal „Nah vorbei“.

Code
- `src/Client/DesignSystem/buddy/buddy-flug.mjs`: Zeichner aus `flug.html`, Formen, Routen, Zeiten und Shader unverändert übernommen. Weggelassen sind Looping, „Auf der Stelle“, die Tempi, der Messwert und das Feld der Skizze. Ergänzt: Ohne WebGL 2 lädt er keine Bilder, und hat die Grafikkarte die Fläche verworfen, fliegt er nicht. Daneben `buddy-teile.webp`, `buddy-flamme.webp`, `buddy-teile.json` (`TEILE`).
- `src/Client/DesignSystem/BuddyFlight.fs`: Halten, Zittern, Start, Nachladen des Moduls. `Navigation.buddyFlight` ist die Bühne, die Marke der Seitenleiste der Auslöser. Der Knopf hat keinen `title` mehr, `aria-label` bleibt.
- `src/Client/DeployFlight.fs`: reine Entscheidung `decide`, Merken in `localStorage` (`bb-server-version`). `Pwa.newWorkerPending` fragt den Browser nach einem neuen Service Worker und wartet dessen Installation ab.
- Version: `scripts/deploy-build.sh` (Build-Argument `BB_VERSION`, UTC), `Dockerfile` (ARG und ENV in der letzten Stufe hinter allen COPY- und RUN-Schritten), `ServerConfig.resolveServerVersion`, neuer Vertrag `ServerInfoApi.getServerVersion`. ADR 0120 (vorläufige Nummer). Ein echter Docker-Bau lief nicht, geprüft sind Skript und Dockerfile über den Stellvertreter für `docker` in `scripts/deploy-build.test.mjs`.
- `vite.config.js`: `globIgnores` für `assets/buddy-flug-*.js`. Im Bau ein eigenes Stück (31 KB, 13 KB gzip), weder Modul noch Bilder stehen im Precache.
- `scripts/teile.mjs` (`npm run brand:teile`): ein Lauf erzeugt `buddy-teile.webp` bytegleich zur Skizze, `buddy-teile.json` ist inhaltlich gleich `TEILE` in `flug.html`. Die Kopie neben der Skizze bleibt als Beleg.
- Doku: `standards/frontend/brand/README.md` (Abschnitt „Ausnahme: der Flug“), Styleguide §6 und Inventar Navigation, Kommentar an `Navigation.brandMark`.

Tests
- Expecto: `src/Tests/BuddyFlightTests.fs` (8), `ServerConfigTests.fs` (2), Zeile in `RemotingEndpointNegativeTests.fs`, Aufruf in `RemotingPipelineTests.fs`.
- Browser: `scripts/buddy-flug.test.mjs` mit `[flow:buddy-runde]`, `[flow:buddy-deploy]`, `[worker]` (neuer Service Worker kommt spät: genau ein Neuladen, davor kein Flug). Beide Flows stehen in `FLOWS`.
- Reihenfolge: Der Code stand vor den Tests, nicht umgekehrt. Rot gesehen sind nur die beiden Fälle der Gegenprobe und der Fehler am Kopf, die übrigen neuen Tests waren von Anfang an grün.
- Gegenprobe: ohne Prüfung „Zeiger noch da“ wird `[flow:buddy-runde]` rot, ohne Warten auf den Service Worker `[worker]`.
- `[flow:buddy-deploy]` fand einen Fehler aus der Übernahme: War bei der Landung kein Funke mehr da, blieb der Kopf in der Kachel unsichtbar. Behoben.
- Fixtures: `mockApp` in `scripts/layout-states.mjs` und `scripts/nach-ohne-ynab.test.mjs` kennen den neuen Aufruf.

Messung (1440 × 900, 120 Hz, M1 Pro, je 3 Läufe im Wechsel mit einer leeren Seite, Systemlast 7 bis 16; Median überall 8,3 ms; „zu spät“ heißt mehr als das 1,6-Fache des Medians)

| Browser | leere Seite | Runde | Nah vorbei |
|---|---|---|---|
| Chromium 141, ohne Fenster, Metal | 0 bis 2 von rund 1130 zu spät, längste Pause 12 bis 21 ms | 0 bis 1 von rund 1170, 12 bis 17 ms | 0 von rund 1050, 9 bis 12 ms |
| Firefox 139 (Playwright), ohne Fenster, Grafikkarte aktiv | 3 bis 8 von rund 1125 zu spät, längste Pause 17 bis 51 ms | 5 bis 11 von rund 1170, 17 bis 26 ms | 8 von 9 Läufen: 1 bis 9 von rund 1050, 17 bis 58 ms |

Ein Lauf „Nah vorbei“ in Firefox war deutlich schlechter: 112 von 905 zu spät, längste Pause 80 ms. In sechs Wiederholungen kam das nicht wieder, die Ursache ist nicht geklärt (die Systemlast lag kurz danach bei 15,7). Gemessen ist mit den Browsern von Playwright ohne Fenster, nicht mit den installierten Chrome und Firefox.

Skizzenvergleich: `npm run skizze:vergleich -- design-system-bf7ry` endet mit Exit 1, für `buddy-*` ohne Unterschied. Die 180 gemeldeten Zeilen (9 Breiten):
- Regler, nur in der Skizze: `skizze-regler`, `skizze-start`, `skizze-deploy`, `skizze-messung`, `skizze-ruhe`, `skizze-ohne-3d`, dazu die Hülle `skizze-seite`.
- Seite Reports dahinter, nur in BB: `report-categories`, `report-earlier`, `report-later`, `report-fold`, `report-groups-toggle`, `report-note`, `report-period`, `report-row`, `report-table`. Nur in der Skizze: `report-unveraendert`, `sidebar-account-group` (Kontengruppe „Vermögen“ in der Seitenleiste, der BB-Zustand hat kein Depot). `reports-page`: Klasse `md:gap-[18px]` nur in BB, Höhe 6 bis 8 px größer.

Bilder für Roman [human-eye], aus der gebauten App, unter `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-bf7ry-shots/`: `runde-1-start.png`, `runde-2-winken.png`, `runde-3-zwinkern.png`, `runde-4-muenzwurf.png`, `runde-5-rueckflug-ruecken.png`, `runde-6-landung.png`, `runde-7-gelandet.png`, `nah-1-winken-zwinkern.png`, `nah-2-rueckflug-ruecken.png`, Bildfolgen `uebersicht-runde-app.png`, `uebersicht-runde-skizze.png`, `uebersicht-nah-app.png`. Auf den Bildern zeigt er auf dem Rückflug den Rücken, und die Münze steigt neben dem Kopf. Bilder und Messung stammen aus dem Bau vor zwei letzten Änderungen am Client (Kopf nach der Landung, Klassen der Bühne direkt am Element), die am Flug nichts ändern. Das Zittern beim Halten ist nicht im Bild.

README: Delta für design-system im Block, Delta für infrastructure in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-bf7ry.delta-infrastructure.iter-1.json` (PWA, Deploy prüfen, Fehler über die Grenze, neu: Version des Servers). `check:readme-delta` für beide Exit 0, „Ganz nachlesen: keine Einträge“. Keine Handänderungen.

Gate: `VERIFY: PASS` (dotnet 6895 grün, node 550 grün), Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-bf7ry.gate.log`, danach keine Datei geändert. Es brauchte mehr als einen Lauf: Der erste war rot (Klassen-Wächter, feste Wartezeiten im neuen Browser-Test, fehlende Antwort in `nach-ohne-ynab`), ein zweiter wurde für eine Korrektur an `vergleich.mjs` abgebrochen, lief aber weiter und blockierte den Bau des dritten. Der vierte lief durch. Die Sweeps liefen nicht, sie stehen für den Endstand noch aus.

Kann-Sammlung (design-system)
- Wird das Fenster während eines Flugs unter 1024 px verkleinert, fliegt Buddy zu Ende und landet an der alten Stelle.
- Liegt der Zeiger genau am Rand der Kachel, kann das Zittern sie unter ihm wegdrehen, das Halten beginnt dann neu (wie in der Skizze).
