---
id: factsheets-mww7f
title: "Skizze Steckbriefe: Übersicht mit Karten und Eingangskorb, Steckbrief mit Panel zum Bearbeiten, fünfter Ort in der Navigation, bei 412 px und am PC, zur Freigabe durch Roman"
status: done
type: spike
context: factsheets
created: 2026-12-14
completed:
depends_on: [design-system-001-styleguide]
blocks: [factsheets-rxszj]
tags: [steckbrief, skizze, frontend, navigation]
related_adrs: [0116, 0115, 0087]
related_research: []
prior_art: []
---

## Why
Die Steckbriefe sind eine neue Seite und der fünfte Ort der Navigation (ADR 0116). Skizzen sind die Vorlage für Form
und Inhalt einer Seite (CLAUDE.md „Skizzen“), und die Seite (factsheets-rxszj) wird erst verfeinert, wenn die Skizze
freigegeben ist. Roman hat als Bild im Kopf Wallos: Karten mit Betrag und Rhythmus, ein Klick zeigt die Details.

## What
Eine Skizze als claude.ai-Artifact. Der Conductor baut sie in der Sitzung (Worker können keine Artifacts erstellen).
Ausgedachte Anbieter und Nummern, keine echten Verträge (das Repo ist öffentlich, die Skizzen-Dateien landen im
Scratchpad und später als Pfade in Tasks).

Ansichten, je bei 412 px (Touch) und am PC:
- **Übersicht:** Karten je Steckbrief mit Kachel (Anfangsbuchstabe des Anbieters, kein Logo-Bild), Anbieter, Kategorie,
  Betrag und Rhythmus aus dem Target, Zustand (läuft, gekündigt, beendet) und dem nächsten Termin („Kündigung bis …“).
  Filter nach Art (Versicherung, Abo, sonstiger Vertrag, frei). Beendete Steckbriefe ruhiger oder eingeklappt.
- **Sammeltopf:** eine Kategorie mit mehreren Steckbriefen. Der Betrag der Kategorie steht als gemeinsamer Betrag
  gekennzeichnet, nicht je Karte als eigener.
- **Eingangskorb** „Kategorien ohne Steckbrief“: wo er steht, wie man von dort einen Steckbrief anlegt.
- **Steckbrief:** Details und Bearbeiten nach dem Muster Panel statt Dialog (ADR 0087): ab 1024 px Panel rechts, darunter
  BottomSheet. Felder: Art, Zustand, Anbieter, Kunden- oder Vertragsnummer, „läuft bis“, „verlängert sich um“,
  Kündigungsfrist, Portal-Link, Kündigungslink, Notiz, „läuft auf“. Dazu die berechneten Termine und die Sprünge zur
  Kategorie im Budget und zu den Buchungen.
- **Navigation mit fünf Orten:** Leiste unten am Handy (rund 82 px je Spalte), Rail und Seitenleiste am PC, mit Symbol
  und Beschriftung. „Steckbriefe“ ist lang, die Skizze zeigt, ob es passt oder ein kürzeres Wort braucht.
- **Personen** („läuft auf“): wo die kleine Liste in den Einstellungen gepflegt wird.
- **Leerer Zustand:** noch kein Steckbrief, der Eingangskorb ist dann der Einstieg.

Offene Punkte, die die Skizze beantwortet oder als Option zeigt: Karte als neue DS-Variante oder ein vorhandener
Baustein (nur, wenn er gleich aussieht), Sortierung der Übersicht (nach Termin oder nach Kategoriegruppe), Route.

Spike-Regel (ADR 0065): Zeigt sich mitten in der Exploration, dass eine Lösung für einen Teil schon klar und billig ist,
wird sie festgehalten und die Exploration für diesen Teil beendet (record it and stop).

## Acceptance criteria
- [ ] Skizze als claude.ai-Artifact mit den Ansichten Übersicht, Sammeltopf, Eingangskorb, Steckbrief (lesen und
      bearbeiten), leerer Zustand und Navigation mit fünf Orten, je bei 412 px mit Touch bedienbar und am PC.
- [ ] Abgleich mit BB heute in der Skizze: Leiste unten, Rail und Seitenleiste mit vier Orten neben dem Entwurf mit
      fünf (Screenshot von BB daneben), und der Inspektor der Budget-Seite mit der Stelle für den Link zum Steckbrief.
      Keine Funktion der Navigation geht stillschweigend verloren.
- [ ] Eingaben mit Touch bei 412 px geprüft: Der Wechsel zwischen zwei Feldern schließt die Tastatur nicht,
      Zahlenfelder („verlängert sich um“, Kündigungsfrist) ohne Vorzeichen.
- [ ] Jedes Element der Karte und des Panels ist einem DS-Baustein zugeordnet oder als neue DS-Variante benannt.
- [ ] Die Skizze enthält nur ausgedachte Anbieter, Nummern und Links.
- [ ] Roman hat die Skizze freigegeben (Notiz in dieser Task mit Datum und gewählten Optionen, darunter Beschriftung
      und Symbol des fünften Orts, Route, Sortierung). [human-eye]
- [ ] Nach der Freigabe: factsheets-rxszj und factsheets-zpdet sind mit jedem sichtbaren Element der Skizze als
      Kriterium verfeinert, die Dateien der Skizze und ein Screenshot je Ansicht liegen als Pfade in den Tasks.

## Notes
- Bestätigt von Roman am 2026-12-14: Laufzeit-Modell mit drei Feldern, alle Arten mit denselben Feldern, kein
  Logo-Bild, „läuft auf“ mit einer Person.
- Die Daten der Skizze passen zum Lesemodell aus factsheets-bzan0 (Steckbrief mit Kategorie, Target, Terminen).
- Vor der Freigabe gilt die Regel aus CLAUDE.md: Abgleich Funktion für Funktion, Touch bei 412 px.
- Roman, 2026-12-15: Die Karten bekommen am PC einen Hover-Effekt („die Karte wird ein bisschen dicker“). In der Skizze (https://claude.ai/artifact/6i7bi28thGbaACxkyKgtCW): vergrößern um 2,5 % mit Schatten, 150 ms `ease-out` (`Transitions.fast`), beim Klick kurz einsinken, mit `prefers-reduced-motion` ohne Bewegung, am Handy ohne Hover. Wird beim Verfeinern von factsheets-rxszj ein Kriterium und eine neue Regel für Karten in Styleguide §6.
- Roman, 2026-12-15, Antworten auf die drei Fragen der Skizze: Der fünfte Ort heißt „Steckbrief“ (12 px wie die übrigen, Symbol Ausweis, Route `#/steckbriefe`, Kopf der Seite „Steckbriefe“). Eingangskorb mit „Keiner nötig“ je Kategorie (Server: factsheets-aa7y2). Kein Zähler in der Navigation. Sortierung standardmäßig nach Kategoriegruppe, umschaltbar auf „nächste Kündigung“. Hover in der Skizze selbst auf „anheben“ gestellt (3 px, Schatten).

## Outcome

Skizze vom Conductor gebaut und am 2026-12-15 von Roman freigegeben: https://claude.ai/artifact/6i7bi28thGbaACxkyKgtCW.
Artboards: Steckbriefe am PC (klickbar: Karte, Bearbeiten, Filter, Sortierung, Eingangskorb), Steckbriefe am Handy,
Steckbrief am Handy (BottomSheet), Bearbeiten am Handy, Navigation (Screenshots von BB heute neben fünf Orten),
Budget-Inspektor mit Sprung, Personen in den Einstellungen. Dateien und Screenshots je Ansicht unter
`/private/tmp/claude-501/s/523154514984/scratchpad/skizze-steckbriefe/` (lokal gerendert mit
`/private/tmp/claude-501/s/523154514984/scratchpad/render-dc.mjs`, der Browser war bei claude.ai nicht angemeldet).

Entscheidungen Romans: fünfter Ort „Steckbrief“ (12 px, Symbol Ausweis, Route `#/steckbriefe`), Eingangskorb mit
„Keiner nötig“ (Server factsheets-aa7y2), kein Zähler, Sortierung nach Kategorie mit Umschalter „nächste Kündigung“,
Hover „anheben“, die Punkte der orangen Notiz freigegeben. Abgleich mit BB heute: keine Funktion fällt weg.

Verfeinert daraus: factsheets-rxszj (Seite), factsheets-zpdet (Verzahnung), neu design-system-hcexn (Karte, Sammeltopf,
Hover) und factsheets-pqk6h (Personen in den Einstellungen). Offene Punkte der Kriterien: keine; das Kriterium
„Eingaben mit Touch geprüft“ ist in der Skizze beschrieben (48 px, inputmode, enterkeyhint) und wird in
factsheets-rxszj am echten Gerät geprüft.
