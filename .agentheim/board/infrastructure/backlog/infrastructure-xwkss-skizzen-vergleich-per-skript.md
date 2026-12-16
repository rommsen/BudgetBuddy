---
id: infrastructure-xwkss
title: Vergleich Skizze gegen BB per Skript, je data-testid und Breite Klassen und berechnete Stile, für Worker und Verifier
status: backlog
type: feature
context: infrastructure
created: 2026-12-16
completed:
depends_on: [infrastructure-wva2t]
blocks: []
tags: [skizze, werkzeug, ablauf]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Mit infrastructure-wva2t nutzen Skizze und BB dasselbe CSS und dieselben `data-testid`. Damit lässt sich der Abgleich
mechanisch prüfen: Worker und Verifier lassen ein Skript laufen, statt Maße selbst zu messen oder aus dem F#-Code zu
lesen (die Ursache der FAILs bei budgeting-hv4t8 und factsheets-rxszj).

## What
**Zustände je Skizze.** Der Worker der UI-Task legt `design/skizzen/<task-id>/vergleich.mjs` an. Die Datei nennt je
Ansicht der Skizze den BB-Zustand im Format von `scripts/layout-states.mjs` (`route`, `mock(page)`, `open(page, …)`),
mit den vorhandenen Fixtures. Sie zählt nicht zu `MAX_LAYOUT_STATES` und läuft nicht im Sweep.

**Skript.** `npm run skizze:vergleich -- <task-id> [<ansicht>]` rendert je Ansicht die Skizze und den BB-Zustand im
Browser, an den Breiten aus `.claude/rules/skizze-abgleich.md` (390, 412, 768, 900, 1023, 1024, 1280, 1439, 1440 px).
Je `data-testid` vergleicht es:
- die Klassenliste (gleiche Menge, Reihenfolge egal),
- die berechneten Stile: Schriftfamilie, Größe, Gewicht, Farbe, Höhe, Innenabstand, Rand, Radius, Hintergrund und die
  erste nicht transparente Fläche dahinter,
- ob das Element an dieser Breite sichtbar ist.

Kommt eine `data-testid` mehrfach vor (Zeilen einer Liste), werden die Vorkommen paarweise bis zur kleineren Anzahl
verglichen. Texte und Anzahlen vergleicht das Skript nicht, weil die Daten verschieden sind. Höhen und Breiten, die vom
Inhalt abhängen, nimmt es aus, wenn `vergleich.mjs` sie für eine `data-testid` ausdrücklich ausnimmt (mit Grund).
Eine `data-testid`, die nur auf einer Seite vorkommt, ist ein Unterschied.

Ausgabe: je Ansicht, Breite und `data-testid` die Unterschiede, mit Tag des gemessenen Elements. Exit 0 ohne
Unterschiede, 1 mit Unterschieden, 2, wenn das Skript nicht urteilen kann (Skizze oder `vergleich.mjs` fehlt, Server
startet nicht).

**Einsatz.** `.claude/rules/skizze-abgleich.md` und CLAUDE.md (Abschnitt „Ablauf“) sagen: Bei einer Task mit Skizze im
Repo endet der Worker erst mit Exit 0 des Vergleichs oder nennt jeden Unterschied im OUTCOME als Abweichung aus der
Task. Der Verifier lässt den Vergleich laufen. Die Task-Vorlage bekommt das Kriterium „`npm run skizze:vergleich --
<task-id>` endet mit Exit 0, Abweichungen nur die genannten“. Im Gate läuft der Vergleich nicht (Romans Entscheidung:
die Skizze bleibt als Beleg, der Vergleich gilt nur während der Task).

## Acceptance criteria
- [ ] Für die Beispiel-Skizze aus infrastructure-wva2t gibt es eine Testseite mit gleichem Markup; der Vergleich endet
      mit Exit 0.
- [ ] Ein Test mit absichtlich abweichendem Paar (andere Klasse, andere Schriftgröße über eine ungeschichtete Regel,
      gleiche Klasse auf anderer Fläche) meldet jeden der drei Unterschiede mit `data-testid` und Breite und endet mit
      Exit 1.
- [ ] Die Vergleichslogik (Klassen, Stile, Paarung mehrfacher `data-testid`, Ausnahmen) ist eine reine Funktion mit
      Tests ohne Browser im Gate; der Test mit Browser hat eine Kennung nach CLAUDE.md und läuft in
      `npm run test:sweeps`.
- [ ] Fehlt die Skizze oder `vergleich.mjs`, endet das Skript mit Exit 2 und nennt den fehlenden Pfad.
- [ ] `.claude/rules/skizze-abgleich.md` und CLAUDE.md beschreiben den Einsatz wie unter „Einsatz“.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Teil der Ablösung von infrastructure-wqkpe (verworfen). Wiederverwendbar aus dem Bestand: `measure` und `settle` aus
`scripts/layout-invariants.mjs`, Server-Start wie in den Sweeps.
