---
id: infrastructure-v8f6m
title: "Deploy blockiert: Docker-Bau scheitert im postinstall von vite-plugin-fable 0.2.1 mit SDK 10.0.404. Umstieg auf vite-plugin-fable 0.6.1 mit Vite 8, Fable 5 und Feliz 3"
status: done
type: bug
context: infrastructure
created: 2026-12-05
completed:
depends_on: []
blocks: []
tags: [deploy, docker, fable, vite, build]
related_adrs: ["0010", "0057", "0108"]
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

## Outcome

Der Client baut mit vite-plugin-fable 0.6.1 (Fable.Compiler 5.21, fable-library-js 2.9.0), Vite 8.4.1 und Feliz 3.4.0.
Die Frontend-Stufe des Dockerfiles steht auf `mcr.microsoft.com/dotnet/sdk:10.0-alpine` (dotnet 10.0.404, Node
24.22.3 aus apk) und installiert mit `npm ci --ignore-scripts`. Der Docker-Bau geht durch. Gate: `./verify.sh` →
`VERIFY: PASS (dotnet 6132 grün, node 447 grün, …)` auf dem Endstand (zweiter Lauf nach den letzten Änderungen an
`scripts/screenshot-route.mjs`, `.gitignore`, `.dockerignore`; kein Expecto-Abbruch).

**Wichtig vor dem nächsten Worktree:** Nach dem Integrieren im Haupt-Repo `npm ci` ausführen. Worktrees nutzen das
`node_modules` des Haupt-Repos per Symlink (`scripts/worktree-prep.sh`); mit dem alten Stand (Vite 7, Plugin 0.2.1)
übersetzt der alte Compiler den Feliz-3-Code nicht.

### Zwei Brüche, die die Task nicht vorhersah (ADR 0108)
1. **Leere App:** Feliz.Router 4.0.0 (keine neuere Version) ist gegen Feliz 2 gebaut. Fable 5 machte aus seiner
   Komponente `React.router` ohne Meldung `throw 1` (Konsolenfehler „1“, alle Browser-Tests rot). Ersatz:
   `src/Client/UrlRouter.fs` (gleiche Ereignisse, gleiche Meldung beim Einhängen), eingebunden in `src/Client/View.fs`.
2. **Remoting kaputt:** Fable.SimpleJson 3.24.0 hält im neuen Kompilat Listen und Optionen für Unions; Anfragen mit
   Liste warfen „Cannot find case undefined in union type“, `None` ging als `"None"` an den Server (500). Behoben
   durch das Vite-Plugin `scripts/simplejson-list-fix.mjs` (in `vite.config.js`). Ohne diesen Patch ist das Bündel
   nicht auslieferbar; die Entscheidung steht in ADR 0108 mit den verworfenen Alternativen.

### Je Kriterium
- **package.json/Lock:** vite 7.2.2 → 8.4.1, vite-plugin-fable 0.2.1 → 0.6.1, @tailwindcss/vite, tailwindcss,
  @tailwindcss/node 4.1.17 → 4.3.5 (4.1.17 erlaubt Vite 8 nicht). vite-plugin-pwa bleibt 1.3.0 (erlaubt Vite 8).
  `npm ls vite` ohne `invalid`, `npm ls` ohne Fehler.
- **vite.config.js:** Option `babel` weg, `fable({ fsproj: … })`, dazu `simpleJsonListFix()`. `git diff vite.config.js`
  zeigt nur Import, Plugin-Liste und Kommentar; der Block `VitePWA({...})` ist unverändert.
- **Dockerfile Frontend-Stufe:** `FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine`, `apk add nodejs npm`, kein
  `apk add dotnet10-sdk`, kein frühes Kopieren der fsproj, kein `dotnet restore`, keine postinstall-Kommentare.
  `RUN node scripts/check-node-engine.mjs` prüft gegen `engines.node` von Vite (`^20.19.0 || >=22.12.0`), Ausgabe im
  Bau: „Node 24.22.3 erfüllt engines.node von Vite“. `scripts/simplejson-list-fix.mjs` wird mitkopiert (von
  `vite.config.js` eingebunden).
- **npm ci --ignore-scripts:** Pakete mit Installationsskript im Lock: `@playwright/browser-*` (Browser-Download),
  `fsevents` (nur macOS), `esbuild` unter `tsx` (nicht im Bau benutzt). Keins wird für `npm run build` gebraucht,
  deshalb läuft keins ausdrücklich.
- **Docker-Bau:** `docker build --platform linux/amd64 -t budgetbuddy:v8f6m-probe .` → Exit 0 (alle Stufen).
  `dotnet --version` in der Frontend-Stufe: 10.0.404. Container mit leerem DATA_DIR und Zufallsschlüssel, ohne
  Zugangsdaten: `/` → 200, `/sw.js` → 200, `#/settings` im Browser bereit ohne Seitenfehler, alle `/api`-Aufrufe 200
  (darunter `getLedgerEntriesPage` mit Listen und Optionen). Container gestoppt und entfernt; das Image
  `budgetbuddy:v8f6m-probe` steht noch lokal.
- **verify.sh:** `VERIFY: PASS`, dotnet 6132 (vorher 6132), node 447 (vorher 434, +13 neu). Kein Test gelöscht oder
  abgeschwächt. `scripts/pwa-update.test.mjs` brauchte keine Anpassung.
- **Wächter `scripts/client-build-ohne-installskripte.test.mjs`** (7 Tests, Kommentar zu FS0243 und Deploy vom
  2026-12-05): (a) Paket ohne preinstall/install/postinstall, ohne `.fsproj`, ohne `Directory.Build.props`; (b) Dockerfile
  mit `npm ci --ignore-scripts`, ohne `npm install`, ohne `apk add dotnet10-sdk`; dazu Node-Prüfung vor dem Bau und die
  Regeln von `satisfiesEngine`. Gegenprobe: Wächter mit dem echten Paket vite-plugin-fable 0.2.1 (`npm pack`) und
  `git show HEAD:Dockerfile` in einem temporären Repo-Abbild ausgeführt → 3 rot (Paket: postinstall,
  Directory.Build.props, Fable.Daemon.fsproj; Dockerfile: kein npm ci, npm install, dotnet10-sdk; Node-Prüfung fehlt).
- **Client.fsproj:** Feliz 2.9.0 → 3.4.0; Fable.Core 4.3.0 → 4.5.0 (Grund: Feliz 3.4.0 verlangt Fable.Core ≥ 4.5.0,
  sonst NU1605). Übrige Pakete unverändert. `dotnet build src/Client/Client.fsproj --no-incremental`: dieselben 4
  Warnungen FS0046 (`checked` in Budget/State.fs) wie vorher, keine NU1605/NU1608. Neu im Vite-Bau (nicht in
  `dotnet build`): Fable-Hinweise, dass die React-Komponenten `view` (DateField) und `memoBlock` (ReviewCard) nicht
  in PascalCase heißen (Feliz.CompilerPlugins 3.2).
- **Umbenennungen und Aufräumen:** per Skript `React.fragment` → `React.Fragment` (31 Stellen), `React.keyedFragment`
  → `React.KeyedFragment` (38), `React.createDisposable` → `FsReact.createDisposable` (14 Stellen, der Weg aus Feliz 3;
  die 442 Compilerfehler der Probe zählten Folgefehler mit). Keine Typerweiterung, kein eigener Helfer. Neuer
  Browser-Test in `scripts/budget-page.test.mjs`: „[tastatur] PC: nach dem Verlassen des Budgets hängt sein
  Tasten-Handler nicht mehr am Dokument, beim Zurückkehren genau einmal“ (zählt `keydown`-Handler am Dokument über
  das DevTools-Protokoll). Gegenprobe: mit `FsReact.createDisposable ignore` in `PageKeys.OnDocument` gebaut → rot
  („nach dem Verlassen weniger Handler: 1 statt 1“).
- **Kein Verhalten geändert:** alle 9 `[fable]`-Tests und `interpolation-format-guard.test.mjs` grün. Bildvergleich
  altes Bündel (HEAD, mit dem alten Werkzeug neu gebaut, gleicher Hash `index-5AGfa817.js` wie in `dist/` des
  Haupt-Repos) gegen neues, statisch ausgeliefert, nach Ende der Animationen: `/`, `/ledger`, `/budget`,
  `/settings`, `/styleguide` (ganze Seite, 43 344 px hoch) bei 1440 und 390 px → 0 abweichende Pixel. Eine
  Kleinigkeit: `BottomSheet` setzt `inert` jetzt per `prop.inert true` statt `prop.custom ("inert", "true")`; das
  Attribut ist dasselbe, die React-Warnung zum String-Wert in der Konsole ist weg.
- **Fallen aus fable-pitfalls.md** (Probe-Projekt mit beiden Werkzeugständen, dazu `dotnet fsi` als Referenz):
  - `sprintf "%.2f"`: unverändert (2.675 → 2.67, 1.005 → 1.00, 0.125m → 0.13, 0.135m → 0.14, -0.125m → -0.13,
    1.255m → 1.26, alt, neu und .NET gleich).
  - Formatangaben in `$"…"`: geändert, so: `$"{3:D2}"` ergibt jetzt `03`, `{2026:D4}` `2026` (alt: `%P(D2)`, `%P(D4)`).
    Regeltext angepasst, Wächter bleibt.
  - `Math.Round` auf decimal: unverändert (`Math.Round(0.125m, 2, AwayFromZero)` → 0.12, `Math.Round(2.5m,
    AwayFromZero)` → 2.5, ohne Modus zur geraden Zahl). `roundHalfUp` bleibt.
  - `style.lineHeight 1.5`: unverändert, rendert in alt und neu `line-height:1.5` ohne Einheit.
  - Neu in der Regel: Abschnitt „Fable 5 und Pakete aus der Zeit vor Feliz 3“ (throw-1-Falle, SimpleJson-Patch).
- **Fable.Remoting gegen den echten Server:** neu `scripts/remoting-roundtrip.test.mjs` („[fable] Ein Remoting-Aufruf mit
  Record, Option, decimal und DateTime geht gegen den echten Server hin und zurück“). Server per `dotnet run` mit
  leerem temporären DATA_DIR, Konto und zwei Buchungen direkt in die Lesetabellen. Hin: `LedgerEntryPageQuery` mit
  `DateFrom`/`DateTo` (DateTime option) und `AmountMin` (decimal option); 12,34 findet die Buchung, 12,35 nicht.
  Zurück: Betrag `-12,34 €`, Datum `07.10.`, „ohne Kategorie“ (None), Memo „Brötchen“ (Some) im Detail. Rot mit dem
  neuen Bündel ohne SimpleJson-Patch, grün mit dem alten Bündel und mit dem neuen samt Patch.
- **PWA:** `pwa-update.test.mjs` grün. Gebautes `sw.js`: `skipWaiting` nur im `message`-Handler für `SKIP_WAITING`,
  kein Aufruf beim Installieren; `navigateFallbackDenylist:[/^\/api\//]`; einzige Route ist die NavigationRoute auf
  `/offline.html`, keine Laufzeit-Route (wie vorher). Precache 27 Einträge vorher und nachher.
- **Bündel:** `index-*.js` 2 244 919 → 2 179 451 Byte, CSS 128 698 → 130 683 Byte (Tailwind 4.3.5; Zahl vom Verifier am frischen Bau im Gate gemessen, der Worker nannte 132 438). Unter
  `maximumFileSizeToCacheInBytes` (4 MiB).
- **Dev-Ablauf:** `npm run dev:all` mit eigenem leeren DATA_DIR: „VITE v8.4.1 ready“, Server auf 5081. Playwright gegen
  5181 lädt `/`, `/ledger`, `/budget`, `/settings`, `/styleguide` ohne Konsolenfehler. Änderung am Untertitel in
  `Components/Styleguide/View.fs` erscheint nach rund 2 s ohne Neuladen (Marker auf `window` bleibt), danach
  zurückgenommen (Datei gleich dem Original). Nach dem HMR-Update meldet die Konsole „createRoot() … already been
  passed“ und dreimal „The input string was not in a correct format“; mit dem alten Werkzeug genauso (geprüft, dazu
  dort 20 Key-Warnungen beim Laden, die jetzt fehlen). `npm run dev:restart -- --stop`: „Beendet, Ports 5081 5181 sind
  frei.“ `npm run screenshot:route -- '#/settings'` und `'#/styleguide'`: je zwei Bilder geschrieben.
  `npm run export:design-system`: „Fertig: …/dist/design-system“.
  Zwei Anpassungen in `scripts/screenshot-route.mjs`, damit das so bleibt: `--bypass-lock` (Vite 8 verweigert sonst
  einen zweiten Dev-Server neben `npm run dev`) und ein Vorwärmen über `/App.fs?import` (Plugin 0.6.1 übersetzt
  erst bei der ersten Modul-Anfrage, kalt rund 30 s, die Aufnahme hat 30 s Zeitlimit).
- **Frischer Checkout:** `scripts/worktree-prep.sh <neuer-worktree> --dry-run` → Symlink auf `node_modules`, `.env`
  kopieren, nichts verändert. Erster `npm run build` im Worktree nach Löschen von `obj`, `bin` und `fable_modules`
  in `src/Client` und `src/Shared`, ohne `dotnet restore`: gebaut in 36 s. Fable 5.21 legt in `fable_modules` keine
  eigene `.gitignore` mehr an; deshalb `fable_modules/` in `.gitignore` und `**/fable_modules/` in `.dockerignore`.
- **Doku:** BC-README (README_DELTA: Stack, Deployment, neuer Eintrag zum Client-Bau, Formatangaben-Wächter). CLAUDE.md
  nennt weder Versionen noch den SDK-Bezug und bleibt unverändert. `npm run check:readme-delta -- --bc infrastructure`
  → Exit 0, „Ganz nachlesen: keine Einträge“.

### Für die Kann-Sammlung
- Kassenbuch ohne YNAB-Token und mit veraltetem oder fehlendem Spiegel-Lauf ruft `mirrorYnabBudget` und
  `getLastMirrorRun` ohne Pause im Wechsel auf (rund 800 Aufrufe in 18 s), auch mit dem alten Kompilat. Betrifft nur
  eine leere Datenbank.
- Konsolenfehler nach einem HMR-Update (createRoot doppelt, „input string was not in a correct format“), schon vor
  dieser Task.
- `.claude/rules/fable-pitfalls.md` behauptet für `style.lineHeight 1.5` „1.5px“ und für `sprintf "%.2f"` eine andere
  Rundung als .NET; beides war mit keinem der beiden Compiler nachstellbar. Text nicht geändert (Kriterium: nur wo sich
  etwas geändert hat).
- `grep -c "throw 1"` auf dem Bündel könnte ein Wächter in `test:scripts` werden.
- `scripts/simplejson-list-fix.mjs` löschen, sobald Fable.SimpleJson Liste und Option vor Union prüft.
- Fable meldet `view` (DateField) und `memoBlock` (ReviewCard) als React-Komponenten in camelCase.

### Verifier (Iteration 1, PASS)
Eigener Gate-Lauf im Worktree: `VERIFY: PASS` (dotnet 6132, node 447). Nicht gegen den echten Server belegt: Serialisierung von `Map`, `Set`, `Result`, `int64` und von Listen in der Anfrage; dafür gibt es infrastructure-r3k7w. Im Bündel genau ein `throw 1` (das ungenutzte `Router.router` aus Feliz.Router). Das Probe-Image entstand vor den letzten drei kleinen Änderungen (`scripts/screenshot-route.mjs`, `.gitignore`, `.dockerignore`).
