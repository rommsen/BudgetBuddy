---
id: ynab-sync-f21nv
title: "Umschalten auf „ohne YNAB“ in den Einstellungen: Rückfrage ohne Rückweg, letzter Spiegel-Lauf, in YNAB ausgeblendete Kategorien deaktivieren, bei Fehlschlag Ausweg ohne letzten Lauf (Etappe 4 Punkt 7, Teil 2)"
status: backlog
type: feature
context: ynab-sync
created: 2026-12-11
completed:
depends_on: [ynab-sync-t62zr]
blocks: [ynab-sync-hvgyk]
tags: [etappe-4, ohne-ynab, schalter, client, server]
related_adrs: [0106, 0112, 0083]
related_research: []
prior_art: []
---

## Why
Etappe 4 Punkt 7. `ynab-sync-t62zr` baut die Entscheidung „ohne YNAB“ und hängt jede YNAB-Stelle daran, setzt sie aber
nirgends. Diese Task gibt Roman den einen Knopf dafür. Es gibt keinen Rückweg (Roman, 2026-12-10).

Entscheidungen Roman (2026-12-11):
- Ort: Einstellungen, in der Karte „YNAB Verbindung“, mit Rückfrage, die sagt, dass es keinen Rückweg gibt.
- Scheitert der letzte Spiegel-Lauf, wird nicht umgeschaltet; die Rückfrage zeigt den Grund und bietet „Ohne letzten
  Abruf umschalten“ an (nach dem 2. Februar ist YNAB sicher nicht mehr erreichbar).
- In YNAB ausgeblendete Kategorien werden beim Umschalten in BB deaktiviert (Fahrplan Etappe 4 Punkt 2).
- Der Token bleibt gespeichert, bis der Rückbau ihn entfernt.

## What
- Befehl `leaveYnab` (Server, Weg nach `rules/semantic-messaging.md`):
  1. Ist „ohne YNAB“ schon gesetzt: nichts tun, Ergebnis „schon ohne YNAB seit <Datum>“.
  2. Sonst ein letzter Spiegel-Lauf (`mirrorYnabBudget` mit Ziel, Buchungen ab dem letzten `server_knowledge`,
     Kategorien voll). Scheitert er, wird nichts gesetzt und nichts deaktiviert; das Ergebnis trägt den Grund.
  3. Nach dem Lauf: jede Kategorie und Gruppe mit `HiddenInYnab` (nicht `DeletedInYnab`) in BB deaktivieren, über
     den bestehenden Weg der Seite Kategorien. Lehnt `deactivationCheck` ab (Geld in der Kategorie), bleibt sie aktiv
     und steht mit Name und Grund im Ergebnis.
  4. „ohne YNAB“ mit dem Zeitpunkt setzen. Zwei Aufrufe gleichzeitig ergeben einen Lauf (Sperre wie
     `CategoryCommandGuard`).
- Variante `leaveYnab` ohne letzten Lauf: überspringt Schritt 2 und 3, setzt nur den Schalter. Nur aus der Rückfrage
  nach einem gescheiterten Lauf erreichbar.
- Einstellungen, Karte „YNAB Verbindung“: unten ein Knopf „Ohne YNAB weiter“ (`Button.DangerOutline`). Er öffnet im
  Fluss der Karte eine Rückfrage `BottomSheet.confirmDanger` wie „Bank trennen?“ der Karte Comdirect (Styleguide,
  Entscheidung Roman 2026-12-03), am Handy und am PC:
  - Titel „Ohne YNAB weiter?“, Text: „BB holt ein letztes Mal alles aus YNAB, deaktiviert die in YNAB ausgeblendeten
    Kategorien und schreibt danach nichts mehr nach YNAB. Das lässt sich nicht zurücknehmen.“
  - Roter Knopf „Ohne YNAB weiter“ mit `IsBusy`, solange der Lauf geht.
  - Scheitert der Lauf: die Rückfrage bleibt offen, der Grund steht darin (`Feedback.rowFailure`, kein Toast,
    `rules/task-ui-vorgaben.md`), der rote Knopf heißt jetzt „Ohne letzten Abruf umschalten“.
  - Gelingt es: die Karte zeigt „Ohne YNAB seit <Datum>“ und, falls Kategorien aktiv blieben, deren Namen mit Grund.
- Ist „ohne YNAB“ gesetzt, zeigt die Karte nur noch diesen Stand ohne Knopf. Alles andere an YNAB-Texten der Seite
  räumt `ynab-sync-hvgyk` ab.
- Neuer Endpoint (`leaveYnab`) und das neue Feld in `AppSettingsView` (Zeitpunkt „ohne YNAB“, optional): Pipeline-,
  Negativtabelle und Playwright-Fixtures im selben Schritt (CLAUDE.md, Laufzeitfallen).

## Acceptance criteria
- [ ] GIVEN ein YNAB-Ziel und ein Spiegel-Port, der gelingt, und zwei in YNAB ausgeblendete Kategorien (eine leer, eine
      mit Geld), WHEN `leaveYnab` läuft, THEN ist der Spiegel genau einmal gelaufen, die leere Kategorie ist deaktiviert,
      die mit Geld nicht und steht mit Grund im Ergebnis, und „ohne YNAB“ ist mit dem Zeitpunkt der injizierten Uhr
      gesetzt.
- [ ] GIVEN ein Spiegel-Port, der scheitert, WHEN `leaveYnab` läuft, THEN ist nichts gesetzt und nichts deaktiviert,
      und das Ergebnis trägt den Grund.
- [ ] GIVEN ein Spiegel-Port, der wirft, WHEN `leaveYnab` ohne letzten Lauf läuft, THEN ist „ohne YNAB“ gesetzt, kein
      Spiegel gelaufen und nichts deaktiviert.
- [ ] GIVEN „ohne YNAB“ schon gesetzt, WHEN `leaveYnab` erneut läuft (beide Varianten), THEN bleibt der erste
      Zeitpunkt, kein Spiegel läuft.
- [ ] GIVEN zwei gleichzeitige Aufrufe, THEN läuft der Spiegel einmal und der Zeitpunkt wird einmal gesetzt.
- [ ] `getSettings` liefert den Zeitpunkt, aber weiter keinen Token (`SettingsSecretsTests`).
- [ ] Client-`update` unter .NET, als Aufzählung der Reihenfolgen (Doktrin Punkt 20): Knopf, Rückfrage, Abbrechen,
      Bestätigen, Lauf scheitert, „Ohne letzten Abruf umschalten“, Erfolg; der rote Knopf ist während des Laufs
      gesperrt, ein zweiter Klick schickt nichts.
- [ ] `[flow:ohne-ynab]` in `FLOWS`: Einstellungen, „Ohne YNAB weiter“, bestätigen, die Karte zeigt „Ohne YNAB seit …“
      (API gemockt). Ein Zustand für die offene Rückfrage in der Karte im Layout-Sweep nur, wenn „Bank trennen?“ die
      Lage nicht schon zeigt; sonst wird jener Zustand erweitert (Doktrin Punkt 5).
- [ ] Fokus und Tasten der Rückfrage wie `BottomSheet.confirmDanger` (Abbrechen hat beim Öffnen den Fokus, Escape
      bricht ab, `ReturnFocus`), belegt durch den Tasten-Sweep.
- [ ] Die Karte mit offener Rückfrage und nach dem Umschalten ist bei 412 px und am PC lesbar, nichts springt. [human-eye]
- [ ] README ynab-sync beschreibt das Umschalten; die Sätze aus `ynab-sync-t62zr` „ohne Aufrufer bis
      ynab-sync-f21nv“ werden zu heutigem Verhalten.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`; `npm run test:sweeps` grün im Verifier (sichtbare UI-Änderung).

## Notes
- Keine Skizze: der Aufbau folgt einem vorhandenen Muster („Bank trennen?“ in der Karte Comdirect). Ob die Prüfliste
  einen Punkt bekommt, entscheidet der Conductor nach dem Bau (Sichtprüfung nach CLAUDE.md, Prüfliste (a)).
- Der Knopf wird erst gedrückt, wenn alles für Punkt 7 gebaut ist (`ynab-sync-hvgyk` eingeschlossen). Das steht im
  Fahrplan, nicht im Code.
- „Ohne YNAB“ ist Zustand, kein Ereignis (ADR 0083: es geht nicht um Geld). Das Deaktivieren der Kategorien läuft über
  den bestehenden Weg und schreibt, was dieser heute schreibt.
