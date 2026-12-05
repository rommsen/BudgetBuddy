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
Noch offen, nach der Verfeinerung mit Roman.

## Notes
- Offene Entscheidungen für die Verfeinerung: Zuschnitt (eine Task oder Deploy zuerst mit Notbehelf entsperren),
  Bezug des SDK im Dockerfile, Art des Regressionstests.
- Das Paket 0.6.1 liegt entpackt im Scratchpad der Sitzung (nicht dauerhaft). Optionen stehen in
  `node_modules/vite-plugin-fable/dist/types.d.ts`, sobald es installiert ist.
- Lokal reproduziert (Roman): `docker build --platform linux/amd64 --target frontend-build .`, unter Emulation
  langsam (npm install rund 2 min, der volle Bau über 10 min). Im Hintergrund starten, Wächter dazu.
- Deploy nur auf Romans ausdrückliche Anweisung. Nach dem Deploy läuft der Dienst „YNAB-Referenz“ aus
  budgeting-r6c4t an, danach die Liste des Ein-Schritt-Rücktests mit Roman durchgehen.
