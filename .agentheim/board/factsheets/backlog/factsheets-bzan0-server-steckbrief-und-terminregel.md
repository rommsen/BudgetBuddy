---
id: factsheets-bzan0
title: "Steckbriefe im Server: Tabelle und Endpoints zum Anlegen, Bearbeiten und Löschen mit Validierung, Personenliste für „läuft auf“, Terminrechnung als reine Regel in Shared, Lesemodell mit Kategorie, Target und Eingangskorb"
status: backlog
type: feature
context: factsheets
created: 2026-12-14
completed:
depends_on: []
blocks: [factsheets-rxszj]
tags: [steckbrief, backend, shared, kuendigungstermin, personen]
related_adrs: [0116, 0111, 0083]
related_research: []
prior_art: []
---

## Why
Roman will an einem Ort sehen, welche Verträge er hat und wann er kündigen kann (Vision, Revision 2026-12-14). Diese
Task baut alles ohne Oberfläche: den Steckbrief als Zustand, die Regel für den Kündigungstermin und das Lesemodell,
aus dem die Seite (factsheets-rxszj) gespeist wird. Sie braucht die Skizze nicht.

## What
Neuer Kontext `factsheets` (ADR 0116): Typen und Regel in `src/Shared/Factsheets.fs`, Server unter
`src/Server/Factsheets/`, ein eigener Remoting-Vertrag (`FactsheetApi`). Der Kontext liest BBs Kategorienliste und die
Targets aus `budgeting` und schreibt dort nichts. Keine Ereignisse (ADR 0083): Ein Steckbrief ist Zustand.

### Steckbrief
- Gehört zu genau einer Kategorie (Kategorie-Id aus BBs Kategorienliste). Eine Kategorie kann mehrere tragen.
- **Art:** Versicherung, Abo, sonstiger Vertrag, frei. In dieser Version haben alle Arten dieselben Felder.
- **Zustand:** läuft, gekündigt, beendet. Von Hand gesetzt, Vorgabe beim Anlegen ist läuft.
- **Felder:** Anbieter, Kunden- oder Vertragsnummer, „läuft bis“ (Datum), „verlängert sich um“ (Monate), Kündigungsfrist
  (Zahl und Einheit Tage, Wochen oder Monate), Portal-Link, Kündigungslink, Notiz, „läuft auf“ (eine Person). Alle
  außer Art und Kategorie dürfen fehlen. Bei den vertragsartigen ist der Anbieter Pflicht, bei frei nicht.
- Anlegen, Bearbeiten (ganzer Steckbrief, kein Feld-Patch) und Löschen. Gespeichert werden Anlage- und
  Änderungszeitpunkt.

### Personen
- Eine kleine Liste (Name, Reihenfolge) im Kontext `factsheets`: anlegen, umbenennen, löschen. Löschen geht nur, wenn
  kein Steckbrief auf die Person zeigt, sonst eine Ablehnung mit der Zahl der Steckbriefe.
- Kein Zusammenhang mit Nutzern (Vision, Begriffe „Person“ und „Nutzer“).

### Terminregel (rein, in `Shared.Factsheets`, das heutige Datum als Parameter)
Eingabe: heute, „läuft bis“, „verlängert sich um“, Kündigungsfrist. Ergebnis: das Ende der laufenden Periode und der
letzte Tag für die Kündigung, oder eine der Antworten ohne Termin.
- **Mit „läuft bis“ und Verlängerung:** Stichtag ist „läuft bis“ minus Frist. Liegt er vor heute, zählt die nächste
  Periode („läuft bis“ plus n mal Verlängerung, das kleinste n, dessen Stichtag heute oder später ist). Gerechnet wird
  immer vom gespeicherten Datum aus mit n mal der Verlängerung, nicht Schritt für Schritt, damit der Tag am Monatsende
  nicht wandert (31.01. plus ein Monat ist der letzte Tag im Februar, plus zwei Monate wieder der 31.03.).
- **Mit „läuft bis“ ohne Verlängerung:** Der Vertrag endet von selbst. Ergebnis „endet am“, kein Kündigungstermin.
  Liegt das Datum vor heute: „abgelaufen am“.
- **Ohne „läuft bis“, mit Frist:** jederzeit kündbar, frühestes Ende ist heute plus Frist.
- **Ohne „läuft bis“ und ohne Frist:** kein Termin.
- **Ohne Frist, mit „läuft bis“ und Verlängerung:** Stichtag ist das Ende der Periode selbst.
- Der Stichtag heute zählt noch als kündbar.
- Die Regel gilt für den Zustand läuft. Bei gekündigt ist „läuft bis“ das Ende („endet am“), bei beendet gibt es
  keinen Termin. Das gespeicherte „läuft bis“ wird von der Regel nie verändert.

### Lesemodell
Ein Endpoint für die Seite: alle Steckbriefe mit Name und Gruppe der Kategorie, dem Target der Kategorie (Betrag,
Rhythmus und der Monatswert über die vorhandene `monthlyValue`), dem Namen der Person, dem Ergebnis der Terminregel
für heute (Europe/Berlin) und der Zahl der Steckbriefe an derselben Kategorie (für den Sammeltopf). Dazu die Liste
„Kategorien ohne Steckbrief“: aktive Kategorien aus BBs Kategorienliste ohne Steckbrief, deaktivierte fehlen.
Steckbriefe einer deaktivierten Kategorie bleiben lesbar und tragen das Merkmal deaktiviert.

### Validierung (`src/Server/Validation.fs`, alle Fehler sammeln und konkret melden)
- Kategorie existiert in BBs Kategorienliste. Person existiert, wenn gesetzt.
- Portal-Link und Kündigungslink sind absolute `http`- oder `https`-Adressen. Alles andere wird abgelehnt
  (`javascript:` und `data:` dürfen nie als Link in die Oberfläche kommen).
- „Verlängert sich um“ 1 bis 120 Monate, Frist größer 0 und höchstens 24 Monate, 730 Tage oder 104 Wochen.
- Längen: Anbieter und Nummer höchstens 200 Zeichen, Links 2000, Notiz 4000, Name einer Person 1 bis 80, eindeutig.

## Acceptance criteria
- [ ] Anlegen, Bearbeiten und Löschen eines Steckbriefs über den Remoting-Vertrag, belegt durch Tests gegen die
      Speicher-Datenbank der Tests (`USE_MEMORY_DB`): Ein angelegter Steckbrief kommt mit allen Feldern unverändert
      aus dem Lesemodell zurück, auch mit jedem optionalen Feld leer.
- [ ] Zwei Steckbriefe an derselben Kategorie sind möglich, das Lesemodell meldet für beide die Zahl 2.
- [ ] Terminregel als reine Funktion ohne Uhr, mit Tests je Fall aus „Terminregel“: Stichtag in der Zukunft, Stichtag
      heute, Stichtag gestern mit Verlängerung (rollt in die nächste Periode), mehrere verpasste Perioden, ohne
      Verlängerung, abgelaufen, ohne „läuft bis“ mit Frist, ohne beides, Monatsende (31.01. mit Verlängerung um einen
      Monat über mehrere Perioden), Schaltjahr (29.02.), Frist in Tagen, Wochen und Monaten.
- [ ] Eigenschaftstest: Für jedes Datum und jede gültige Verlängerung liegt der Stichtag der Regel heute oder später,
      und der Stichtag der Periode davor liegt vor heute.
- [ ] Zustand gekündigt liefert „endet am“ mit „läuft bis“, Zustand beendet keinen Termin.
- [ ] Validierung: Ein Steckbrief mit unbekannter Kategorie, einem Link mit `javascript:` und einer Frist von 0 wird
      mit drei konkreten Meldungen in einer Antwort abgelehnt, nichts ist gespeichert.
- [ ] Bei einer vertragsartigen Art ohne Anbieter kommt eine Ablehnung, bei frei nicht.
- [ ] Personen: anlegen, umbenennen, löschen. Löschen einer Person mit Steckbrief wird abgelehnt und nennt die Zahl.
- [ ] „Kategorien ohne Steckbrief“ enthält eine aktive Kategorie ohne Steckbrief, eine deaktivierte nicht, und eine
      Kategorie verschwindet aus der Liste, sobald sie einen Steckbrief hat.
- [ ] Betrag und Rhythmus im Lesemodell kommen aus dem Target der Kategorie. Eine Kategorie ohne Target liefert
      keinen Betrag. `factsheets` speichert keinen Betrag.
- [ ] Der Kontext schreibt nicht in Tabellen von `budgeting` oder `ledger` und hängt kein Ereignis an `events`
      (Test: Zahl der Ereignisse vor und nach Anlegen, Bearbeiten, Löschen gleich).
- [ ] Jeder neue Optionstyp in einem Row-Typ hat einen registrierten `OptionHandler` (heute fehlen `int` und
      `Guid`, falls gebraucht), jeder Row-Typ trägt `[<CLIMutable>]`. Ein Test liest einen Steckbrief mit leeren
      Optionsfeldern aus der Datenbank.
- [ ] Der neue Remoting-Vertrag ist in `Api.webApp` so eingehängt, dass fremde Pfade weiterlaufen (`skipPipeline`),
      belegt wie in `src/Tests/RemotingPipelineTests.fs`. Der Roundtrip-Wächter (`scripts/remoting-roundtrip.test.mjs`)
      kennt den neuen Vertrag, falls er Verträge aufzählt.
- [ ] Tests, Fixtures und Kommentare enthalten nur ausgedachte Anbieter, Nummern und Links.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Bestätigt von Roman am 2026-12-14: Laufzeit-Modell mit drei Feldern („läuft bis“, „verlängert sich um“,
  Kündigungsfrist), der Termin rollt nach einer verpassten Frist weiter. Alle Arten mit denselben Feldern.
- Entschieden beim Modeling: Die Personenliste gehört vorerst zu `factsheets` (einziger Leser). Steckbriefe werden
  gelöscht, nicht deaktiviert (ein Tippfehler soll weg können, für das Ende eines Vertrags gibt es den Zustand
  beendet). Kunden- und Vertragsnummern liegen unverschlüsselt wie Buchungen, `/api` ist nur über Tailscale
  erreichbar.
- Bis factsheets-rxszj hat der Vertrag keinen Aufrufer in der Produktion. Das README_DELTA sagt das ausdrücklich
  („ohne Aufrufer in der Produktion, angeschlossen erst mit factsheets-rxszj“).
- Offen und nicht Teil dieser Task: eigener Betrag je Steckbrief im Sammeltopf, Steckbriefe ohne Kategorie,
  Erinnerung per ntfy.
- Zeit und Zeitzone kommen als Parameter in die Regel (CLAUDE.md, Laufzeitfallen).
