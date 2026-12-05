---
id: infrastructure-v8f6m
title: "Deploy blockiert: Docker-Bau scheitert im postinstall von vite-plugin-fable 0.2.1 mit SDK 10.0.404. Umstieg auf vite-plugin-fable 0.6.1 mit Vite 8, Fable 5 und Feliz 3"
status: backlog
type: bug
context: infrastructure
created: 2026-12-05
completed:
depends_on: []
blocks: []
tags: [deploy, docker, fable, vite, build]
related_adrs: ["0010", "0057"]
related_research: []
prior_art: [infrastructure-r72gd, infrastructure-shsvf]
---

## Why
`git push deploy` am 2026-12-05 scheitert im Docker-Bau, Stufe `frontend-build`, Schritt `RUN npm install`:
`FSC : error FS0243: Unrecognized option: '--strict-indentation+'` in
`/app/node_modules/vite-plugin-fable/Fable.Daemon/Fable.Daemon.fsproj`. `scripts/deploy-build.sh` bricht vor
`compose up` ab, die Produktion läuft auf dem alten Stand weiter (docker-host main = 99b65c5b). Solange das so ist,
kommt nichts mehr in die Produktion, auch nicht Etappe 4 Punkt 1 (Termin 31.12.2026).

Ursache: Das Image holt das SDK ohne feste Version (`apk add dotnet10-sdk`, Dockerfile Zeile 8), inzwischen
10.0.404. Dessen F#-Compiler kennt `--strict-indentation` nicht mehr (`fsc.dll --help` in 10.0.404 ohne die Option,
in 10.0.403 mit). vite-plugin-fable 0.2.1 setzt die Option in seinem `Directory.Build.props` (`OtherFlags`) und baut
im `postinstall` per `dotnet publish` den Fable.Daemon. Das trifft auch Romans Mac, sobald dort SDK 10.0.404 landet
(heute 10.0.403).

Verworfen: Frontend-Stufe auf `mcr.microsoft.com/dotnet/sdk:10.0-alpine` (gleiches 10.0.404, gleicher Fehler). Ein
Microsoft-Alpine-Image mit Tag 10.0.403 gibt es nicht. Festlegen auf 10.0.403 per `dotnet-install.sh` wäre ein
Notbehelf.

## What
vite-plugin-fable 0.2.1 auf 0.6.1 (2026-10-23). Ab 0.3.0 liefert das Paket den Compiler vorgebaut in `bin/`, hat
kein `postinstall` und kein `Directory.Build.props` mehr. Voraussetzungen laut README: .NET-10-SDK im PATH (MSBuild
liest die fsproj) und Vite 8 als Peer-Dependency. Alle Versionen ab 0.3.0 verlangen Vite 8, einen Zwischenschritt
mit Vite 7 gibt es nicht.

### Befund der Probe (Conductor, 2026-12-05, Kopie von `src/Client` und `src/Shared` im Scratchpad, SDK 10.0.403)
- 0.6.1 bringt Fable.Compiler 5.21.0 und Fable.Core 5.0.0 mit, dazu `@fable-org/fable-library-js` 2.9.0. Bisher:
  Fable.Compiler 5.0.0-alpha.13, fable-library-js 2.0.0-beta.3.
- Die Option `babel` gibt es nicht mehr (Optionen in `dist/types.d.ts`: `fsproj`, `jsx`, `noReflection`, `temporal`,
  `exclude`, `debug`, `fableModulesDiagnostics`, `serverGC`, `configuration`). In `vite.config.js` bleibt
  `fable({ fsproj: './src/Client/Client.fsproj' })`.
- Mit Feliz 2.9.0 startet der Compiler nicht: `Method not found: 'Void Fable.AST.Fable.Ident..ctor(...)'`.
  Feliz.CompilerPlugins 2.2.0 (kommt mit Feliz 2.9.0) ist gegen eine ältere Fable.AST gebaut. Feliz muss auf 3.x
  (aktuell 3.4.0, Feliz.CompilerPlugins 3.2.0, Fable.AST 5.0.0-rc.3, Fable.Core ab 4.5.0).
- Mit Feliz 3.4.0: 442 Compilerfehler in fünf Arten. `React.keyedFragment` heißt `React.KeyedFragment` (165),
  `React.fragment` heißt `React.Fragment` (162), `React.createDisposable` gibt es nicht mehr (70), dadurch findet
  der Compiler bei `React.useEffect` (40) und `React.useLayoutEffect` (5) keine eindeutige Überladung.
- Nach den beiden Umbenennungen und einem Ersatz für `createDisposable` (in der Probe eine Typerweiterung, die ein
  `IDisposable` baut) läuft `npx vite build` durch: 0 Fehler, rund 40 s, PWA erzeugt `sw.js` mit 27 Einträgen im
  Precache. Bundle `index-*.js` 2 178 841 Byte (vorher 2 244 919), CSS 129 504 (vorher 128 698).
- Der Bau lief ohne vorheriges `dotnet restore` (keine `obj`-Verzeichnisse in der Kopie).
- Nicht geprüft: Verhalten im Browser, `dotnet build` (Tests.fsproj referenziert Client.fsproj, Feliz 3 muss auch
  unter .NET kompilieren), Dev-Server mit HMR, Docker-Bau.
- vite-plugin-pwa 1.3.0 und @tailwindcss/vite 4.3.5 erlauben Vite 8 laut peerDependencies. @tailwindcss/vite 4.1.17
  (im Lock) erlaubt es nicht, das Paket muss mit hoch.

### Was mitzieht
- `package.json`: `vite` auf ^8, `vite-plugin-fable` auf ^0.6.1, `@tailwindcss/vite` (mit `tailwindcss` und
  `@tailwindcss/node`) auf eine Version, die Vite 8 erlaubt. `package-lock.json` neu.
- `src/Client/Client.fsproj`: Feliz 3.x. Die übrigen Pakete (Fable.Core 4.3.0, Fable.Elmish 4.2.0,
  Fable.Elmish.React 4.0.0, Fable.Elmish.HMR 7.0.0, Fable.Elmish.Debugger 4.1.0, Feliz.Router 4.0.0,
  Fable.Remoting.Client 7.32.0) nur anheben, wenn Bau oder Laufzeit es verlangen. Jede Anhebung steht mit Grund im
  Outcome.
- Client-Code: die Umbenennungen und der Ersatz für `React.createDisposable` an 70 Stellen.
- `vite.config.js`: Option `babel` weg. PWA-Konfiguration unverändert (ADR 0010, ADR 0057).
- `Dockerfile`: Kommentare zum postinstall und das frühe Kopieren der fsproj-Dateien prüfen, das SDK bleibt nötig.
- `.claude/rules/fable-pitfalls.md`: jede dort genannte Falle am neuen Kompilat nachprüfen (sprintf `%.2f`,
  Formatangaben in interpolierten Strings, `Math.Round` auf decimal) und den Text anpassen, wo sich das Verhalten
  geändert hat. Wächter bleiben, auch wenn eine Falle weg ist, bis Roman anders entscheidet.
- BC-README infrastructure und CLAUDE.md, wo sie Versionen oder den Ablauf nennen.

## Acceptance criteria
Bau und Deploy-Weg
- [ ] `package.json` und `package-lock.json`: `vite` ^8, `vite-plugin-fable` ^0.6.1, `@tailwindcss/vite` in einer
      Version, die Vite 8 laut peerDependencies erlaubt. `npm ls vite` meldet kein `invalid`. vite-plugin-pwa bleibt
      auf 1.x, solange nichts dagegen spricht (ein Wechsel auf 2.0.0 steht mit Grund im Outcome).
- [ ] `vite.config.js` ohne die Option `babel`. Der Block `VitePWA({...})` ist bis auf Kommentare byteweise
      unverändert (`git diff` im Outcome).
- [ ] Dockerfile, Stufe `frontend-build`: Basis `mcr.microsoft.com/dotnet/sdk:10.0-alpine` wie die Backend-Stufe,
      Node per `apk`. Ein Schritt im Dockerfile bricht den Bau ab, wenn die Node-Hauptversion kleiner ist als die,
      die Vite 8 verlangt (`engines` von Vite). Kein `apk add dotnet10-sdk` mehr. Kommentare zum postinstall sind
      weg, das frühe Kopieren der fsproj-Dateien nur noch, wenn es einen Grund hat (steht dann im Kommentar).
- [ ] Das Dockerfile installiert mit `npm ci --ignore-scripts`. Braucht ein anderes Paket sein Installationsskript
      für `npm run build`, läuft genau dieses Skript ausdrücklich im Dockerfile, mit Paketname und Grund im
      Kommentar und im Outcome.
- [ ] `docker build --platform linux/amd64 .` baut alle Stufen durch, mit einem SDK ab 10.0.404 in der
      Frontend-Stufe (`dotnet --version` aus dem Image im Outcome). Im Hintergrund starten, mit Wächter nach
      spätestens 20 Minuten (CLAUDE.md, Abschnitt Gate). Das gebaute Image startet lokal und liefert `/` mit 200
      samt `sw.js` aus (ohne echte Zugangsdaten, mit leerem Datenverzeichnis).
- [ ] `./verify.sh` zeigt `VERIFY: PASS`. Zahl der Tests nicht kleiner als vorher (dotnet 6132, node 434) plus die
      neuen. Kein bestehender Test gelöscht oder abgeschwächt, um grün zu werden. Ein Test, der wegen des neuen
      Kompilats angepasst werden muss, steht mit Grund im Outcome.

Regressionstest (Test-Doktrin Punkt 8)
- [ ] Neuer Wächter `scripts/client-build-ohne-installskripte.test.mjs` (läuft in `npm run test:scripts`), mit
      Kommentar zum Bug (FS0243 im postinstall, Deploy vom 2026-12-05):
      (a) `node_modules/vite-plugin-fable/package.json` hat weder `preinstall`, `install` noch `postinstall`,
      und im Paket liegt keine `.fsproj` und kein `Directory.Build.props`;
      (b) das Dockerfile installiert in der Frontend-Stufe mit `npm ci --ignore-scripts` und enthält kein
      `apk add dotnet10-sdk`.
      Gegenprobe im Outcome: gegen den Stand vor der Task (vite-plugin-fable 0.2.1, altes Dockerfile) ist der
      Wächter rot.

Kompilat und Verhalten
- [ ] `src/Client/Client.fsproj`: Feliz 3.x. Jede weitere angehobene Paketversion steht mit Grund im Outcome.
      `dotnet build` ohne neue Warnungen aus NuGet (NU1605, NU1608) und ohne neue Compiler-Warnungen im
      Client außer denen, die das Outcome einzeln nennt.
- [ ] `React.fragment` und `React.keyedFragment` sind umbenannt. `React.createDisposable` ist an allen 70 Stellen
      durch den Weg ersetzt, den Feliz 3 vorsieht (Aufräumfunktion oder `IDisposable` aus `useEffect`). Eine eigene
      Hilfsfunktion im DS ist erlaubt, wenn sie an einer Stelle liegt und einen Test hat; eine Typerweiterung auf
      `Feliz.React` mit dem alten Namen nicht. Jeder Effekt räumt weiter auf: für mindestens einen Baustein mit
      Listener am Dokument (`PageKeys.OnDocument`) belegt ein bestehender oder neuer Browser-Test, dass nach dem
      Abbau kein Handler mehr feuert.
- [ ] Kein Verhalten der App geändert. Alle Browser-Tests mit Kennung `[fable]` sind unverändert grün, ebenso
      `scripts/interpolation-format-guard.test.mjs`.
- [ ] Jede Falle aus `.claude/rules/fable-pitfalls.md`, die das Kompilat betrifft (sprintf `%.2f`, Formatangaben
      in `$"…"`, `Math.Round` auf decimal mit und ohne `MidpointRounding`, `style.lineHeight`), ist am neuen
      Kompilat nachgeprüft, Ergebnis je Falle im Outcome („unverändert“ oder „geändert, so: …“). Der Text der
      Regel ist angepasst, wo sich etwas geändert hat. Wächter und `roundHalfUp` bleiben in jedem Fall.
- [ ] Fable.Remoting: ein Browser-Test oder der vorhandene `[fable]`-Bestand belegt gegen den echten Server, dass
      ein Aufruf mit Record, Option, `decimal` und `DateTime` hin und zurück geht (Serialisierung über Reflection
      im neuen Kompilat). Fehlt ein solcher Test, kommt er dazu.
- [ ] PWA unverändert (ADR 0010, ADR 0057): `scripts/pwa-update.test.mjs` grün; im gebauten `sw.js` steht kein
      `skipWaiting`-Aufruf beim Installieren, `navigateFallbackDenylist` enthält `/api/`, es gibt keine
      Laufzeit-Route. Zahl der Precache-Einträge vorher und nachher im Outcome.
- [ ] Bundle-Größe vorher und nachher im Outcome (`index-*.js`, CSS; vorher 2 244 919 und 128 698 Byte). Das
      Bündel bleibt unter `maximumFileSizeToCacheInBytes`.

Dev-Ablauf
- [ ] `npm run dev` startet mit Vite 8, die App lädt unter Port 5181 gegen einen laufenden Server ohne Fehler in
      der Browser-Konsole. Eine Änderung an einer `.fs`-Datei (sichtbarer Text) erscheint ohne Neustart des
      Dev-Servers im Browser. Beleg per Playwright-Skript oder Protokoll im Outcome; die Änderung wird danach
      zurückgenommen.
- [ ] `npm run dev:all`, `npm run dev:restart` mit `--stop`, `npm run screenshot:route` und
      `npm run export:design-system` laufen (je ein Aufruf, Ergebnis im Outcome).
- [ ] Ein frischer Checkout baut ohne vorheriges `dotnet restore`: `scripts/worktree-prep.sh` und der erste
      `npm run build` in einem neuen Worktree gehen durch.

Doku
- [ ] BC-README infrastructure (Stack, Deployment) und CLAUDE.md nennen den neuen Stand, wo sie heute Versionen
      oder den Bezug des SDK nennen. Das README_DELTA beschreibt nur, was nach der Task gilt.

## Notes
- Entschieden (Roman, 2026-12-05): eine Task für den ganzen Umstieg, kein Notbehelf zum Entsperren. Frontend-Stufe
  auf dem Microsoft-Image wie die Backend-Stufe, Node per apk. Regressionstest als Wächter in `test:scripts` plus
  einmaliger Docker-Bau als Beleg (der Docker-Bau dauert unter Emulation über 10 Minuten und läuft nicht im Gate).
- Entschieden (Conductor): vite-plugin-pwa bleibt auf 1.x (erlaubt Vite 8, weniger bewegliche Teile). Die
  Typerweiterung aus der Probe ist kein Zielzustand.
- Keine sichtbare Änderung beabsichtigt, deshalb kein Punkt nach (a) für die Prüfliste. Fällt beim Bau doch eine
  sichtbare Abweichung auf, steht sie im Outcome und der Conductor legt einen Punkt an.
- Vite 8 bündelt mit Rolldown statt Rollup und esbuild. Meldet der Bau die Chunk-Größe oder `PLUGIN_TIMINGS`, ist
  das kein Fehler.
- Der Worker deployt nicht und pusht nicht.
- Das Paket 0.6.1 liegt entpackt im Scratchpad der Sitzung (nicht dauerhaft). Optionen stehen in
  `node_modules/vite-plugin-fable/dist/types.d.ts`, sobald es installiert ist.
- Lokal reproduziert (Roman): `docker build --platform linux/amd64 --target frontend-build .`, unter Emulation
  langsam (npm install rund 2 min, der volle Bau über 10 min). Im Hintergrund starten, Wächter dazu.
- Deploy nur auf Romans ausdrückliche Anweisung. Nach dem Deploy läuft der Dienst „YNAB-Referenz“ aus
  budgeting-r6c4t an, danach die Liste des Ein-Schritt-Rücktests mit Roman durchgehen.
