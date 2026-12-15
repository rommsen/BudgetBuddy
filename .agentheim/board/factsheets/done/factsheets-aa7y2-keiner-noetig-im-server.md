---
id: factsheets-aa7y2
title: "„Keiner nötig“ im Server: Kategorien aus dem Eingangskorb nehmen und zurückholen, Lesemodell ohne sie plus Liste der ausgeblendeten"
status: done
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

## Outcome

Gebaut ist „Keiner nötig“ im Server (ADR 0116, Zustand nach ADR 0083 Abschnitt 8, kein Ereignis), ohne Aufrufer in der Produktion, angeschlossen erst mit factsheets-rxszj. Nur das Anlegen der neuen Tabelle beim Start läuft schon (über `createSchemaOn`, aufgerufen in `Program.fs`).

- **Tabelle:** `factsheet_not_needed` (`category_id` als Primärschlüssel, `marked_at`) in `src/Server/Factsheets/Persistence.fs`, dazu `loadNoFactsheetNeededOn`, `markNoFactsheetNeededOn` (`INSERT OR IGNORE`, der erste Zeitpunkt bleibt), `unmarkNoFactsheetNeededOn` und `unmarkNoFactsheetNeededInTransaction`. Kein Row-Typ und kein neuer Optionstyp, also kein neuer `OptionHandler`.
- **Vertrag:** `FactsheetApi.markNoFactsheetNeeded: Guid -> Async<Result<unit, string list>>` und `FactsheetApi.unmarkNoFactsheetNeeded: Guid -> Async<Result<unit, string>>` (`src/Shared/Api.fs`), angeschlossen in `factsheetApiWith` (`src/Server/Api.fs`). Die Handler `markNoFactsheetNeededWith` und `unmarkNoFactsheetNeededWith` liegen in `src/Server/Factsheets/CommandHandlers.fs` und laufen über `writeWith`.
- **Validierung:** `validateNoFactsheetNeeded` in `src/Server/Validation.fs`. Eine anheftbare Kategorie (`anchorCategoryIds`) ist Ok. Steht die Kategorie in BBs Liste, ist aber nicht anheftbar, kommt `FactsheetCategoryNotAnchorableText` („Diese Kategorie bekommt keinen Steckbrief (intern, „Zuweisen“ oder in YNAB gelöscht).“), sonst `FactsheetCategoryUnknownText`.
- **Lesemodell:** neues Pflichtfeld `NoFactsheetNeeded: CategoryWithoutFactsheet list` in `FactsheetOverview` (`src/Shared/Factsheets.fs`). `overviewOf` teilt die bisherigen Kandidaten des Eingangskorbs in markierte und übrige (`src/Server/Factsheets/QueryHandlers.fs`, `OverviewSource.NoFactsheetNeeded`). Weder Client noch eine Fixture in `scripts/` kennen den Record, deshalb sind keine Fixtures nachzuziehen (grep ohne Treffer außerhalb von `src/Server`, `src/Shared` und `src/Tests`).
- **Steckbrief speichern:** `saveFactsheetWith` löscht die Markierung der Kategorie des Steckbriefs in derselben Transaktion, nur wenn das Speichern gelingt. Ein abgelehnter Steckbrief lässt sie stehen.
- **Tests:** in `src/Tests/FactsheetTests.fs` ein neuer Fall zur Validierung pur und die neue Liste „„Keiner nötig“ über FactsheetApi (factsheets-aa7y2)“ mit 5 Fällen auf eigener In-Memory-DB: Markieren und Zurückholen mit beiden Listen, Ablehnung von unbekannter und in YNAB gelöschter Kategorie (nichts gespeichert), Idempotenz, Steckbrief hebt die Markierung auf (ein abgelehnter nicht), unveränderte Zeilenzahl in `events` und in den Tabellen von `budgeting` und `ledger`. Dazu 2 Zeilen in `src/Tests/RemotingEndpointNegativeTests.fs`. Gegenprobe: ohne das Aufheben beim Speichern und ohne die Aufteilung im Lesemodell schlagen 3 der 5 Fälle fehl.
- `./verify.sh`: VERIFY: PASS (dotnet 7487 grün, node 469 grün).

Vom Worker entschieden, weil die Task es offen ließ (Kandidaten für die Prüfliste, Punkt b):
- In „Keiner nötig“ stehen nur Kategorien, die sonst im Eingangskorb stünden (Seite Kategorien, nicht deaktiviert, ohne Steckbrief). Eine markierte und dann deaktivierte Kategorie steht in keiner der beiden Listen und kommt beim Aktivieren in „Keiner nötig“ zurück.
- Markieren an einer Kategorie, die schon einen Steckbrief hat, ist erlaubt. Die Markierung bleibt dann stehen, und nach dem Löschen des letzten Steckbriefs steht die Kategorie in „Keiner nötig“, nicht im Eingangskorb.
- Auch das Bearbeiten eines Steckbriefs, das ihn an eine markierte Kategorie umhängt, hebt deren Markierung auf (gleicher Schreibweg wie Anlegen).
- Aufheben an einer unbekannten Kategorie ist Ok, ohne Prüfung gegen BBs Liste (idempotent, schreibt nichts).

Handänderungen:
- ALT: Im Vertrag `FactsheetApi` (factsheets-bzan0), ohne Aufrufer in der Produktion, angeschlossen erst mit factsheets-rxszj: `saveFactsheet` (anlegen ohne Id oder als Ganzes bearbeiten), `deleteFactsheet`, `addPerson`, `renamePerson`, `removePerson`.
  NEU: Im Vertrag `FactsheetApi` (factsheets-bzan0 und factsheets-aa7y2), ohne Aufrufer in der Produktion, angeschlossen erst mit factsheets-rxszj: `saveFactsheet` (anlegen ohne Id oder als Ganzes bearbeiten), `deleteFactsheet`, `addPerson`, `renamePerson`, `removePerson`, `markNoFactsheetNeeded` und `unmarkNoFactsheetNeeded`.

README-Gate: `npm run check:readme-delta -- --bc factsheets --delta <delta> --hand <outcome>` endet mit Exit 0. Prüfung 8 lief für factsheets-rxszj, factsheets-bzan0 und factsheets-aa7y2. „Ganz nachlesen“: keine Einträge. Ein Append unter `## Key commands` lehnt das Gate ab (Fließtext ohne Bullet), deshalb steht die Änderung dort als Handänderung.

Kann-Sammlung factsheets: keine neuen Zeilen.
