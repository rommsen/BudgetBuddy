---
id: ADR-0108
title: Client-Bau mit vite-plugin-fable 0.6.1, Fable 5 und Feliz 3, ohne Installationsskripte
scope: infrastructure
status: accepted
date: 2026-12-05
related_tasks: [infrastructure-v8f6m]
related_adrs: ["0010", "0057"]
---

# ADR-0108: Client-Bau mit vite-plugin-fable 0.6.1, Fable 5 und Feliz 3, ohne Installationsskripte

## Context

Der Deploy vom 2026-12-05 brach im Docker-Bau ab: vite-plugin-fable 0.2.1 baute im `postinstall` seinen Fable.Daemon
mit dem SDK aus `apk add dotnet10-sdk` (inzwischen 10.0.404), dessen F#-Compiler die Option `--strict-indentation+`
aus dem `Directory.Build.props` des Pakets nicht mehr kennt (FS0243). Ab vite-plugin-fable 0.3.0 kommt der Compiler
vorgebaut (Fable.Compiler 5.21, fable-library-js 2.9.0), Voraussetzung sind Vite 8 und Feliz 3.

Beim Umstieg zeigten sich zwei Brüche, die weder `dotnet build` noch der Fable-Compiler melden:

1. Feliz.Router 4.0.0 (die letzte Version) ist gegen Feliz 2 gebaut. Seine Komponente `React.router` ruft per
   `inline` `React.useCallbackRef`, `React.createDisposable` und `React.fragment` auf. Fable 5 übersetzt diese
   Aufrufe ohne Fehler zu `throw 1`; die App blieb leer.
2. Seit fable-library-js 2.3.0 meldet die Reflection `list` und `option` wie unter .NET als Union. Fable.SimpleJson
   3.24.0 (die letzte Version, von Fable.Remoting.Client genutzt) prüft Union vor Liste und Option: eine Liste wirft
   beim Serialisieren, `None` geht als `"None"` an den Server (500). Jede Remoting-Anfrage mit Liste oder Option
   scheiterte.

## Decision

- Frontend-Stufe des `Dockerfile` auf `mcr.microsoft.com/dotnet/sdk:10.0-alpine` wie die Backend-Stufe, Node per
  `apk`. Installation mit `npm ci --ignore-scripts`; kein Paket braucht ein Installationsskript für `npm run build`.
  `scripts/check-node-engine.mjs` bricht den Bau ab, wenn Node `engines.node` von Vite nicht erfüllt.
- `src/Client/UrlRouter.fs` ersetzt die Komponente `React.router`: dieselben Ereignisse (`popstate` und das
  Ereignis von `Router.navigate`), dieselbe Meldung beim Einhängen. Die reinen Funktionen von Feliz.Router
  (`Router.navigate`, `Router.currentUrl`, `Route.*`) bleiben in Gebrauch.
- `scripts/simplejson-list-fix.mjs` ist ein Vite-Plugin, das im übersetzten Modul `TypeInfo.Converter` von
  Fable.SimpleJson am Anfang des aktiven Musters `UnionType` Liste und Option ausnimmt. Findet es die Stelle nicht
  oder kommt das Modul im Bau nicht vorbei, bricht der Bau ab.
- Effekte räumen über `FsReact.createDisposable` auf (Feliz 3), `React.fragment`/`React.keyedFragment` heißen
  `React.Fragment`/`React.KeyedFragment`.

## Alternativen

- SDK im Image auf 10.0.403 festlegen (`dotnet-install.sh`): von Roman als Notbehelf verworfen.
- Ältere vite-plugin-fable-Version: alle ab 0.3.0 nutzen fable-library-js ab 2.5.1, haben also denselben
  SimpleJson-Bruch und verlangen ebenfalls Vite 8.
- Fable.SimpleJson und Fable.Remoting.Client als Quelltext ins Repo holen und dort ändern: deutlich mehr fremder Code
  im Repo für dieselbe Zeile. Der Patch im Bau ist eng, laut bei Änderungen und wird mit einer SimpleJson-Version,
  die Liste und Option vor Union prüft, gelöscht.
- fable-library-js per `overrides` auf unter 2.3.0 zwingen: der Compiler 5.21 erzeugt Code für 2.9.0, das Risiko
  stiller Fehler ist größer als der Patch.

## Consequences

- `scripts/remoting-roundtrip.test.mjs` schickt aus dem echten Kompilat einen Record mit Option, `decimal` und
  `DateTime` an den echten Server und prüft die Antwort im Client. Er ist rot ohne den SimpleJson-Patch und grün mit
  dem alten Kompilat.
- Nach jedem Paketwechsel `grep -c "throw 1" dist/public/assets/index-*.js` prüfen (heute 1: der ungenutzte
  `Router.router`), siehe `.claude/rules/fable-pitfalls.md`.
- Nach dem Integrieren braucht `node_modules` im Haupt-Repo ein `npm ci`, weil Worktrees es per Symlink nutzen.
