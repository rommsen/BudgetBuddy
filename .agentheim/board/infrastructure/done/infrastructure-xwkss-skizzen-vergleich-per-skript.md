---
id: infrastructure-xwkss
title: Vergleich Skizze gegen BB per Skript, je data-testid und Breite Klassen und berechnete Stile, für Worker und Verifier
status: done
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

## Outcome

Skizze und BB lassen sich jetzt per Skript vergleichen: `npm run skizze:vergleich -- <task-id> [<ansicht>]`.

- **Skript:** `scripts/skizze-vergleich.mjs`. Je Ansicht rendert es die Skizze (`file://`, mit frisch gebautem `design/skizzen/skizze.css`) und den Zustand aus `design/skizzen/<task-id>/vergleich.mjs` bei den Breiten aus `.claude/rules/skizze-abgleich.md` (Viewport und Touch wie im Sweep, `settle` aus `layout-invariants.mjs`, vorher `document.fonts.ready`). Gemessen wird je `data-testid`: Klassen (Menge), Schriftfamilie, Größe, Gewicht, Farbe, Höhe, Innenabstand, Rand je Seite, Radius, Hintergrund, erste nicht transparente Fläche eines Vorfahren und Sichtbarkeit. Ausgabe je Unterschied eine Zeile, etwa `liste @ 412 px, [data-testid="v-groesse"] (span): Schriftgröße: Skizze 14px, BB 20px`. Exit 0/1/2 wie in der Task.
- **vergleich.mjs:** default-Export Ansicht → Zustand: ein BB-Zustand im Format von `layout-states.mjs` (`route`, `mock`, `open`; am einfachsten `...stateNamed("…")`) oder eine Testseite (`seite`). Optional `wurzel` (Selektor, unter dem in BB gemessen wird, damit Navigation und Seitenleiste nicht als „nur in BB“ zählen) und `ausnahmen` (nur die Höhe, mit Grund, sonst Exit 2). `wurzel` und `seite` gehen über den Wortlaut der Task hinaus; der Verifier hält beide für begründet.
- **BB-Seite:** BB-Zustände laufen gegen das gebaute Bundle (`BB_GUARD_DIST` oder ein eigener `vite build` in ein Temp-Verzeichnis), API gemockt wie im Layout-Sweep. Mit dem Vite-Dev-Server lief der Zustand `budget` in die Zeitgrenze. Probelauf Beispiel-Markup gegen `stateNamed("budget")` mit `wurzel: "main"`: Exit 1, 348 Unterschiede, rund 40 s samt Build (vom Verifier nachgestellt).
- **Beispiel:** `design/skizzen/beispiel/vergleich.mjs` vergleicht die Beispiel-Skizze mit der Testseite `scripts/fixtures/skizze-vergleich/beispiel-liste.html` (gleiches Markup); `npm run skizze:vergleich -- beispiel` endet mit Exit 0.
- **Abweichendes Paar:** `scripts/fixtures/skizze-vergleich/abweichend/`: andere Klasse, Schriftgröße über eine ungeschichtete `<style>`-Regel bei gleichen Klassen, gleiche Klassen ohne Fläche dahinter. Alle drei werden an jeder der neun Breiten gemeldet, Exit 1, 45 Zeilen.
- **Tests:** `scripts/skizze-vergleich.test.mjs` (14, ohne Browser, im Gate); `scripts/skizze-vergleich-invariants.test.mjs` (2, `[layout]`, in `npm run test:sweeps`); `gate-scope.mjs` führt die neue Sweep-Datei.
- **Einsatz:** `.claude/rules/skizze-abgleich.md`, Abschnitt „Vergleich per Skript“, und CLAUDE.md, Abschnitt „Ablauf“: Worker endet mit Exit 0 oder nennt jeden Unterschied als Abweichung aus der Task, der Verifier lässt den Vergleich laufen, Kriterium „`npm run skizze:vergleich -- <task-id>` endet mit Exit 0, Abweichungen nur die genannten“, nicht im Gate. Die Task-Vorlage des Agentheim-Plugins liegt außerhalb des Repos, deshalb steht das Kriterium in CLAUDE.md und der Regel.
- **Läufe:** `./verify.sh`: `VERIFY: PASS` (dotnet 7623, node 519); `npm run test:sweeps`: 61 von 61. Beides vom Verifier bestätigt.
- **Kann-Sammlung:** zwei Zeilen in infrastructure-hgbey (Testseite von Hand synchron halten; Fläche dahinter folgt DOM-Vorfahren statt Stapelung).
