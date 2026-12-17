---
id: factsheets-kc3gf
title: "Unterlagen-Link am Steckbrief: eigenes Feld für den Weg zu den Dokumenten (Paperless), neben Portal-Link und Kündigungslink"
status: done
type: feature
context: factsheets
created: 2026-12-16
completed:
depends_on: []
blocks: []
tags: [factsheets, steckbrief, link]
related_adrs: [0116]
related_research: []
prior_art: [factsheets-bzan0, factsheets-rxszj]
---

## Why
Roman legt die Unterlagen zu seinen Verträgen in Paperless ab, je Anbieter als Korrespondent. Beim Nachschlagen
(Versicherungsschein, Beitragsrechnung, Kündigungsbestätigung) will er vom Steckbrief direkt dorthin springen. Heute
gibt es nur Portal-Link und Kündigungslink. Der erste mit Claude befüllte Steckbrief (2026-12-16, über `saveFactsheet`)
trägt den Paperless-Link deshalb in der Notiz, wo er nicht als Knopf erscheint.

## What
Ein drittes Link-Feld **Unterlagen-Link**, in allem gebaut wie Portal-Link und Kündigungslink. Der Name ist allgemein
(Roman, 2026-12-17), damit auch eine andere Ablage passt; der Wert ist eine freie Adresse, keine aus Basisadresse und
Korrespondenten-Id abgeleitete (Roman, 2026-12-17). Keine Skizze: die beiden vorhandenen Link-Felder sind die Vorlage
(Roman, 2026-12-17).

Beispiel für den Inhalt (erfunden): `https://paperless.example/documents?correspondent__id__in=16`.

Identifier: `DocumentsUrl` in `Factsheet` und `FactsheetSave`, Spalte `documents_url`, Feld-Id im Formular
`DocumentsField`, `data-testid` `documents` analog zu `portal` und `cancellation`.

## Acceptance criteria
- [ ] `Factsheet` und `FactsheetSave` (`src/Shared/Factsheets.fs`) tragen `DocumentsUrl: string option`, `newFactsheetSave`
      setzt `None`.
- [ ] `saveFactsheet` speichert den Wert, `getFactsheetOverview` liefert ihn zurück; leer ist erlaubt, Leerraum wird wie bei
      den anderen Links getrimmt.
- [ ] `validateFactsheet` prüft ihn mit denselben Regeln wie Portal- und Kündigungslink (absolute `http`/`https`-Adresse,
      höchstens `FactsheetUrlMaxLength` Zeichen), mit zwei eigenen Sätzen in `Shared.Factsheets`:
      „Der Unterlagen-Link muss eine vollständige Adresse mit http:// oder https:// sein.“ und
      „Der Unterlagen-Link hat höchstens 2000 Zeichen.“ (aus `FactsheetUrlMaxLength` gebildet). Tests für dieselben
      Fälle wie beim Portal-Link (Test-Doktrin Punkt 4).
- [ ] Bestehende Datenbanken: `documents_url TEXT` kommt per `ALTER TABLE factsheets ADD COLUMN`, wiederholbar (Muster
      „duplicate column name“ in `src/Server/Persistence.fs`), neue Datenbanken bekommen die Spalte im `CREATE TABLE`.
      Ein Test legt die Tabelle im alten Schema mit einem Steckbrief an, ruft `createSchemaOn` und liest den Steckbrief
      mit leerem Unterlagen-Link.
- [ ] Formular der Seite Steckbriefe: Feld „Unterlagen-Link“ direkt unter „Kündigungslink“, gleicher Aufbau
      (`textField … (Some "url")`); die Vorabprüfung im Client meldet dieselben Sätze am Feld (`fieldOfError` ordnet beide
      Sätze `DocumentsField` zu), nie als Toast (`.claude/rules/task-ui-vorgaben.md`). Test unter .NET für Abbildung und
      Fehlerzuordnung.
- [ ] Detail am PC: Zeile „Unterlagen“ nach „Kündigen“ mit `linkField`, ohne Wert „–“ wie die anderen.
- [ ] Detail am Handy: drei Knöpfe „Portal“, „Kündigen“, „Unterlagen“ nebeneinander (`grid-cols-3` statt `grid-cols-2`
      in `linkButtons`), ohne Wert „Unterlagen: –“ wie die anderen. Passt das bei 390 px nicht ohne Abschneiden (Sweep,
      Invariante 4), steht „Unterlagen“ als eigene volle Zeile unter den beiden anderen; die Wahl steht im OUTCOME.
- [ ] Bestehender Layout-Zustand der Seite Steckbriefe (`scripts/layout-states.mjs`, factsheets-rxszj) zeigt das Detail
      mit gefülltem und leerem Unterlagen-Link am Handy; kein neuer Zustand. `npm run test:sweeps` grün.
- [ ] Fixtures ziehen das neue Feld mit (`scripts/factsheet-fixture.mjs` und jede Stelle in `scripts/*.mjs`, die einen
      Steckbrief baut; CLAUDE.md „Laufzeitfallen“, Fable.Remoting). Erfundene Adressen, keine echten (README,
      Security-Hinweis).
- [ ] README `factsheets`: Feldliste des Steckbriefs nennt den Unterlagen-Link.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Nach dem Deploy zieht der Conductor den Link im Domcura-Steckbrief aus der Notiz ins neue Feld um (über
  `saveFactsheet` gegen die Produktion, auf Romans Auftrag; die Daten stehen nicht im Repo).
- Sichtbare Änderung: nach dem work-Lauf ein Punkt in der Prüfliste (Formularfeld, Knopf am Handy bei 412 px, Zeile am PC).

## Outcome

Der Steckbrief hat den Unterlagen-Link als drittes Link-Feld, gebaut wie Portal-Link und Kündigungslink.

- Shared (`src/Shared/Factsheets.fs`): `DocumentsUrl: string option` in `Factsheet` und `FactsheetSave`, `newFactsheetSave`
  setzt `None`. Neue Sätze `FactsheetDocumentsUrlInvalidText` („Der Unterlagen-Link muss eine vollständige Adresse mit
  http:// oder https:// sein.“) und `FactsheetDocumentsUrlTooLongText` (aus `FactsheetUrlMaxLength`).
- Server: `normalizeFactsheetSave` trimmt den Wert, `validateFactsheet` prüft ihn mit `urlErrors` wie die anderen Links
  (`src/Server/Validation.fs`). Spalte `documents_url TEXT` im `CREATE TABLE` und per wiederholbarem
  `ALTER TABLE factsheets ADD COLUMN` (Muster „duplicate column name“) in `createSchemaOn`, gelesen und geschrieben in
  Insert, Update und beiden Abfragen (`src/Server/Factsheets/Persistence.fs`).
- Client (`src/Client/Components/Factsheets/Types.fs`, `View.fs`): Feld `DocumentsField`, `SetDocumentsUrl`, Abbildung in
  `formOf`/`formToSave`, Vorabprüfung mit denselben Sätzen, `fieldOfError` ordnet beide `DocumentsField` zu (Meldung am
  Feld, kein Toast). Formularfeld „Unterlagen-Link“ (`textField … "documents" … (Some "url")`) direkt unter
  „Kündigungslink“. Detail am PC: Zeile „Unterlagen“ nach „Kündigen“ mit `linkField`. Detail am Handy: drei Knöpfe
  „Portal“, „Kündigen“, „Unterlagen“ in `grid-cols-3`; ohne Wert „Unterlagen: –“.
- Wahl am Handy: die dreispaltige Variante. Sie passt bei 390 px ohne Abschneiden auch mit dem längsten Text
  „Unterlagen: –“ (`npm run test:sweeps` grün, 62 von 62), die Rückfallvariante mit eigener Zeile war nicht nötig.
- Tests (`src/Tests/FactsheetTests.fs`): Links-Test und Höchstlängen-Test um den Unterlagen-Link erweitert (dieselben
  ungültigen Adressen wie beim Portal-Link, Grenze 2000/2001), Normalisierung mit Rand, Rundlauf über `FactsheetApi` mit
  gefülltem und leerem Wert. Neu: „eine Datenbank von vor dem Unterlagen-Link bekommt die Spalte, ihr Steckbrief kommt
  ohne Unterlagen-Link zurück“ (altes Schema mit Steckbrief, `createSchemaOn` zweimal, Lesen mit `DocumentsUrl = None`).
  `src/Tests/FactsheetsPageTests.fs`: Fehlerzuordnung beider Sätze, „Alle Fehler auf einmal“ mit ungültigem
  Unterlagen-Link, Formular-Rundlauf mit gefülltem Wert, Grenzabgleich Formular/Server (2000, 2001, ohne Schema).
  Die übrigen Testdateien ziehen nur das neue Feld in ihren Records mit.
- Fixtures: `scripts/factsheet-fixture.mjs` trägt `DocumentsUrl` je Steckbrief, „Lindwurm Versicherung“ mit der erfundenen
  Adresse `https://paperless.example/documents?correspondent__id__in=16`. Neue Option `documents: false` an
  `mockFactsheets`. `scripts/layout-states.mjs`: Fixture der Einstellungen mit `DocumentsUrl: null`. Der bestehende Zustand
  `steckbriefe-gewaehlt` läuft zusätzlich bei 390 px und zeigt dort den Steckbrief ohne Unterlagen-Link
  („Unterlagen: –“), bei 412 px und am PC mit Link. Kein neuer Zustand, nur eine Breite mehr an einem bestehenden.
- Gate: `./verify.sh` endet mit `VERIFY: PASS` (dotnet 7654 grün, node 530 grün). `npm run test:sweeps` grün (62 Tests).
  README-Delta mit `npm run check:readme-delta -- --bc factsheets` geprüft, Exit 0, „Ganz nachlesen: keine Einträge“.
