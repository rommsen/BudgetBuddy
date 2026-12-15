---
id: factsheets-aa7y2
title: "„Keiner nötig“ im Server: Kategorien aus dem Eingangskorb nehmen und zurückholen, Lesemodell ohne sie plus Liste der ausgeblendeten"
status: doing
type: feature
context: factsheets
created: 2026-12-15
completed:
depends_on: [factsheets-bzan0]
blocks: [factsheets-rxszj]
tags: [steckbrief, backend, eingangskorb]
related_adrs: [0116, 0083]
related_research: []
prior_art: [factsheets-bzan0]
---

## Why
Von rund 150 Kategorien braucht die Mehrheit nie einen Steckbrief (Essen, Friseur). Ohne Ausweg stünden sie für
immer im Eingangskorb „Kategorien ohne Steckbrief“. Roman hat am 2026-12-15 in der Skizze factsheets-mww7f entschieden:
je Kategorie „Keiner nötig“.

## What
Im Kontext `factsheets`, als Zustand (ADR 0083, kein Ereignis), nach dem Muster von factsheets-bzan0:

- Neue Tabelle für die Markierung „kein Steckbrief nötig“ je Kategorie (Kategorie-Id, Zeitpunkt der Markierung).
- Zwei Endpoints in `FactsheetApi`: Kategorie als „Keiner nötig“ markieren und die Markierung aufheben. Markieren geht
  nur an einer Kategorie, an der man auch einen Steckbrief anheften dürfte (`anchorCategoryIds`). Zweimal markieren
  und eine nicht markierte Kategorie aufheben sind ohne Fehler (idempotent).
- Lesemodell (`getFactsheetOverview`): Markierte Kategorien fehlen in „Kategorien ohne Steckbrief“. Dazu eine eigene
  Liste der markierten Kategorien (Id, Name, Gruppe), damit die Seite sie zeigen und zurückholen kann.
- Wird an einer markierten Kategorie ein Steckbrief angelegt, entfällt die Markierung im selben Schreibvorgang.
- Validierung an der API-Grenze (`src/Server/Validation.fs`), konkrete Meldungen.

## Acceptance criteria
- [ ] Eine markierte Kategorie fehlt in „Kategorien ohne Steckbrief“ und steht in der Liste der markierten; nach dem
      Aufheben steht sie wieder im Eingangskorb. Test über `FactsheetApi` auf eigener In-Memory-DB.
- [ ] Markieren einer unbekannten oder nicht anheftbaren Kategorie wird mit konkreter Meldung abgelehnt.
- [ ] Zweimal markieren und Aufheben ohne Markierung enden ohne Fehler, der Zustand stimmt danach.
- [ ] Ein Steckbrief an einer markierten Kategorie hebt die Markierung auf (Test liest danach beide Listen).
- [ ] Kein Eintrag in `events`, keine Schreibzugriffe auf Tabellen von `budgeting` oder `ledger` (Zeilenzahl vorher
      und nachher gleich, wie in factsheets-bzan0).
- [ ] Je neuem Endpoint eine Zeile in `src/Tests/RemotingEndpointNegativeTests.fs`.
- [ ] README_DELTA nennt in jedem Satz über die neuen Endpoints „ohne Aufrufer in der Produktion, angeschlossen erst
      mit factsheets-rxszj“; `npm run check:readme-delta` endet mit Exit 0.
- [ ] Tests und Fixtures enthalten nur ausgedachte Daten.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Entscheidung Roman 2026-12-15 (Skizze factsheets-mww7f, Notiz n2): „Keiner nötig ist gut.“
- Wo die Seite die ausgeblendeten Kategorien zeigt und zurückholt, legt factsheets-rxszj fest.
- Neue Optionsfelder in Row-Typen brauchen einen registrierten `OptionHandler`, Row-Typen `[<CLIMutable>]`.
- Neues Pflichtfeld im Lesemodell (`src/Shared/Factsheets.fs`): Bis factsheets-rxszj kennt kein Client und keine
  Fixture den Record, später bräche es Fixtures erst zur Laufzeit.
