---
id: infrastructure-r3k7w
title: "Remoting-Rundreise gegen den echten Server für Liste in der Anfrage, Map, Set, Result und int64 im Fable-5-Kompilat"
status: backlog
type: chore
context: infrastructure
created: 2026-12-05
completed:
depends_on: []
blocks: []
tags: [fable, remoting, tests]
related_adrs: ["0108"]
related_research: []
prior_art: [infrastructure-v8f6m]
---

## Why
Mit infrastructure-v8f6m läuft der Client auf Fable 5.21 und fable-library-js 2.9.0. Fable.SimpleJson 3.24.0 hielt
dort Liste und Option für Unions, ein Patch im Bau (`scripts/simplejson-list-fix.mjs`, ADR 0108) behebt das.
`scripts/remoting-roundtrip.test.mjs` belegt gegen den echten Server nur Record, Option, `decimal` und `DateTime` in
der Anfrage und Listen in der Antwort. Der Verifier nennt als nicht belegt: Liste in der Anfrage, `Map`, `Set`,
`Result` und `int64`. Ein Fehler dort verfälscht Daten oder lässt Befehle scheitern (Splits, Sammelzuweisung
`assignMany`, Kategorie-Zuordnungen). Die übrigen Browser-Tests laufen gegen Fixtures, nicht gegen den Server.

## What
Den Rundreise-Test um die Typformen erweitern, die die Verträge in `src/Shared/Api.fs` wirklich benutzen, jeweils
mit einem Befehl oder einer Abfrage, die diese Form trägt, gegen den echten Server mit leerem temporären `DATA_DIR`.

## Acceptance criteria
- [ ] Liste der Typformen aus `src/Shared` (Anfrage und Antwort getrennt) im Outcome: `list`, `option`, `Map`, `Set`,
      `Result`, `int64`, Tupel, verschachtelte Formen wie `list option`.
- [ ] Je benutzter Form mindestens ein Aufruf gegen den echten Server, der den Wert hin oder zurück trägt und im
      Client oder in der Datenbank nachprüft. Nicht benutzte Formen stehen als „nicht benutzt“ im Outcome.
- [ ] Mindestens ein schreibender Befehl mit Liste in der Anfrage (etwa Split oder `assignMany`) ist dabei; geprüft
      wird das Ergebnis in der Datenbank.
- [ ] Gegenprobe: ohne `simpleJsonListFix()` in `vite.config.js` sind die Fälle mit Liste und Option rot.
- [ ] Kein Aufruf an YNAB oder Comdirect, keine echte Datenbank.

## Notes
Vor dem ersten Deploy nach infrastructure-v8f6m bauen (Empfehlung Conductor): bis dahin stützt sich die Aussage
„alle `/api`-Aufrufe gehen“ auf die Docker-Probe im Outcome von infrastructure-v8f6m mit leerer Datenbank.
