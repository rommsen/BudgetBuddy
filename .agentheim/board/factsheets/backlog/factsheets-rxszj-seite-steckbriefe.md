---
id: factsheets-rxszj
title: "Seite Steckbriefe als fünfter Ort: Karten mit Filter nach Art, Eingangskorb „Kategorien ohne Steckbrief“, Panel zum Anlegen und Bearbeiten, Personen in den Einstellungen, nach der freigegebenen Skizze"
status: backlog
type: feature
context: factsheets
created: 2026-12-14
completed:
depends_on: [design-system-001-styleguide, factsheets-mww7f, factsheets-bzan0, factsheets-aa7y2]
blocks: [factsheets-zpdet]
tags: [steckbrief, frontend, navigation, client, skizze]
related_adrs: [0116, 0115, 0087]
related_research: []
prior_art: []
---

## Why
Mit dieser Task wird die Übersicht der Steckbriefe benutzbar: Roman sieht seine Verträge als Karten, legt aus dem
Eingangskorb neue an und liest den nächsten Kündigungstermin ab (Vision, Revision 2026-12-14).

## What
Die Skizze aus factsheets-mww7f ist die Vorlage für Form und Inhalt. Diese Task wird nach der Freigabe verfeinert:
Jedes sichtbare Element der Skizze wird ein Kriterium, jede Abweichung steht mit Grund hier. Bis dahin gilt der Umriss:

- **Fünfter Ort** in Leiste unten, Rail und Seitenleiste (`Types.Place`, `Navigation`, Route, `UrlRouter`), Symbol und
  Beschriftung nach der Skizze. Styleguide §7.4 heißt danach „Fünf Orte und Navigation“ und nennt ADR 0116.
- **Übersicht:** Karten aus dem Lesemodell von factsheets-bzan0, Kachel mit dem Anfangsbuchstaben des Anbieters (kein
  Logo-Bild), Betrag und Rhythmus aus dem Target, Zustand, nächster Termin. Filter nach Art. Im Sammeltopf steht der
  Betrag als gemeinsamer Betrag der Kategorie. Die Karte ist eine neue DS-Variante mit Demo auf `/styleguide`, falls
  kein vorhandener Baustein gleich aussieht.
- **Eingangskorb** „Kategorien ohne Steckbrief“, von dort Anlegen mit vorbelegter Kategorie.
- **Panel** zum Lesen, Anlegen, Bearbeiten und Löschen (Panel statt Dialog, ADR 0087), mit den Meldungen der
  Validierung am Feld. Links öffnen in einem neuen Tab mit `rel="noopener noreferrer"`.
- **Personen** für „läuft auf“ in den Einstellungen pflegen.
- **Leerer Zustand** und Lade- und Fehlerzustand über `RemoteData`.

Nicht Teil: die Sprünge zur Kategorie und zu den Buchungen (factsheets-zpdet), Erinnerungen, Logos.

## Acceptance criteria
Vorläufig, bis die Skizze freigegeben ist:
- [ ] Seite neben der Skizze verglichen bei 412 px und am PC, Abweichungen nur die in dieser Task genannten
      (Screenshot-Vergleich im Outcome).
- [ ] Der fünfte Ort ist in Leiste unten, Rail und Seitenleiste erreichbar, der aktive Ort trägt
      `aria-current="page"`, die vier bisherigen Orte bleiben erreichbar. Bei 412 px ist keine Beschriftung
      abgeschnitten.
- [ ] Ein Steckbrief lässt sich aus dem Eingangskorb anlegen, bearbeiten und löschen. Danach zeigt die Übersicht den
      neuen Stand ohne Neuladen, die Kategorie fehlt im Eingangskorb oder steht wieder dort.
- [ ] Der Filter nach Art zeigt nur Karten der gewählten Art, ohne Zähler mit 0.
- [ ] Eine Kategorie mit zwei Steckbriefen zeigt den Betrag einmal als gemeinsamen Betrag, nicht je Karte.
- [ ] Fehler der Validierung stehen am Feld, alle auf einmal. Die Eingaben bleiben erhalten.
- [ ] Eingaben mit Touch bei 412 px: Der Wechsel zwischen zwei Feldern schließt die Tastatur nicht, Zahlenfelder ohne
      Vorzeichen.
- [ ] Browser-Test mit eigener Kennung `[flow:steckbrief]` (in `FLOWS` eingetragen) für Anlegen aus dem Eingangskorb
      bis zur Karte. Die Zustände der Seite stehen in `scripts/layout-states.mjs` innerhalb von `MAX_LAYOUT_STATES`.
- [ ] Styleguide §7.4 und das Komponenten-Inventar sind nachgezogen. `guard:classes` und `guard:tokens` grün.
- [ ] `npm run test:sweeps` grün (sichtbare UI-Änderung), `./verify.sh` endet mit `VERIFY: PASS`.
- [ ] Fixtures der Browser-Tests enthalten nur ausgedachte Anbieter, Nummern und Links.
- [ ] Die Seite wirkt als Teil von BB und die Karten sind auf einen Blick lesbar. [human-eye]

## Notes
- Nicht nach `todo`, bevor factsheets-mww7f freigegeben und diese Task daraus verfeinert ist.
- Die Leiste unten hat mit fünf Orten rund 82 px je Spalte bei 412 px (ADR 0116, Negative).
- Nach dem Bau: ein Punkt in der Prüfliste je sichtbarer Änderung (Route, Gerät, was zu sehen sein soll).
- Fable.Remoting: neue Pflichtfelder in Records aus `src/Shared/` brechen Fixtures erst zur Laufzeit, im selben
  Schritt mitziehen.
- Aus dem Review von factsheets-bzan0 (2026-12-15): `RunsUntil` wird im Server nur mit `.Date` normalisiert, ohne festen `Kind`. Ein Test, der ein im Client gewähltes Datum (31.01.) als Rundlauf bis in die Spalte `runs_until` prüft, fängt eine Verschiebung um einen Tag durch die Zeitzone.
