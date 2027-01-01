---
id: banking-import-ckk0h
title: "Karten ING und Consors: gelb statt „Eingerichtet“, solange nichts zum Abrufen gewählt ist"
status: backlog
type: feature
context: banking-import
created: 2027-01-01
completed:
depends_on: []
blocks: []
tags: [ing, consors, einstellungen, frontend]
related_adrs: [0126]
related_research: []
prior_art: [banking-import-nqgt0, banking-import-n4z2a, banking-import-kqj13]
---

## Why
Die Köpfe der Karten ING und Consors sagen grün „Eingerichtet“, sobald Kennung und Passwort gesetzt sind. Ohne gewähltes Konto oder Depot ruft BB
nichts ab, und das Sheet „Abrufen“ zeigt „übersprungen, nicht eingerichtet“. Entscheidung Roman (Prüfliste `w31-nqgt0-status`, 2027-01-01): beide
Karten gelb, bis etwas gewählt ist.

## What
Ein weiterer Fall in `IngStatus` und `ConsorsStatus` (`src/Client/Components/Settings/Types.fs`) zwischen „Nicht eingerichtet“ und „Eingerichtet“, in
beiden Karten mit demselben Wort. Vorschlag „Nichts gewählt“, Roman bestätigt ihn vor dem Bau.

## Acceptance criteria
- [ ] ING mit Kennung und Passwort, ohne Importkonto und ohne Depot: gelb (Wort und Punkt) mit dem neuen Wort. Ein Importkonto oder ein Depot reicht
      für „Eingerichtet“.
- [ ] Consors mit Kennung und Passwort, ohne Depot: gelb mit demselben Wort. Mit Depot „Eingerichtet“.
- [ ] „Gesperrt“ und bei Consors „TAN nötig“ gehen weiter vor, ohne Kennung oder Passwort bleibt „Nicht eingerichtet“.
- [ ] Nach „Depot speichern“ und „Konten speichern“ wechselt der Kopf ohne Neuladen, auch zurück zu Gelb beim Abwählen.
- [ ] „Zu tun“ bekommt keinen neuen Eintrag (`consorsTodo` in `src/Client/Components/Overview/Types.fs`).
- [ ] Die Bedingung ist dieselbe wie beim Untertitel des Sheets „Abrufen“ (`src/Client/Components/Fetch/Types.fs`), nicht ein zweites Mal
      formuliert, wenn es ohne Umweg geht.
- [ ] README banking-import (Karte ING, Karte Consors, **Stand der Bankverbindung**) nachgezogen.
- [ ] [human-eye] Ein Punkt in der Prüfliste mit Bild beider Karten bei 412 px und am PC.

## Notes
- Abweichung von den Skizzen banking-import-nqgt0 und banking-import-h6qw5: Zeigt eine Ansicht „Eingerichtet“ ohne Auswahl, gilt diese Task. Keine neue
  Skizze, die Farbe und der Baustein (`statusPill`) gibt es schon.
- `scripts/consors-tan.test.mjs` wartet auf „Eingerichtet“, prüfen, ob dort schon ein Depot gewählt ist.
