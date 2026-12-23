---
id: budgeting-wnkgj
title: "Budget-Ansichten angleichen: Breite am PC, Köpfe, gewählte Zeile, Suche"
status: done
type: feature
context: budgeting
created: 2026-11-11
completed:
depends_on: [design-system-cz7w7]
blocks: []
tags: [frontend, budget]
related_adrs: [0087]
related_research: []
prior_art: []
---

## Why
Von der alten Task (Budget-Seite angleichen, Teil D) ist fast alles gebaut (budgeting-ht88a, -h2brj, -yarty, -c9z7h, -xq9zb, -me13q, -px4n7, -hv4t8) oder mit YNAB entfallen. Der Prototyp Version 17 ist durch die Skizzen „Auge führen“ und „Budget-Kopf“ abgelöst. Hier steht der Rest.

## What
1. Historie und Targets prüfen laufen am PC über die volle Breite, Kategorien hat 860 px. Künftig überall 860 px, linksbündig wie Kategorien heute (`max-w-[860px]` in `CategoriesView.fs`), als ein Token statt dreimal derselben Klasse. §7.15 nennt die Zahl noch nicht und bekommt sie.
2. Gewählte Zeile in Budget-Tabelle und Targets prüfen über `ListRoles.selectedRow` (Vorbild `Rules/View.fs`).
3. Kopf der Unterseiten Historie und Kategorien über `PageHeader.top`, Panelköpfe über `Detail.sheetHead`, „Abbrechen“ im Panel als `Button.Outline` (`CategoriesView.fs`, `TargetCheckView.fs`). Targets prüfen nutzt `PageHeader.top` schon.
4. Suche der Budget-Seite über `Input.searchField` mit Lupe.
5. Feld „Name“ unter Kategorien bei Ablehnung mit rotem Rand und `aria-invalid` (`State` und `AriaInvalid` von `Input.text`). Der Satz unter dem Feld bleibt.
6. Platzhalter in Zeilenform statt „Lade Budget ...“ und „Lade Vorschau ...“ (`View.fs`, `TargetsView.fs`), in der Form der Liste, die folgt, ohne Sprung beim Laden.
7. Wörter: „Ohne Empfänger“ (`InspectorView.fs`) wird „ohne Payee“, „Im Minus“ auf der Übersicht (`Overview/View.fs`) wird „Überzogen“ wie der Filter, den es öffnet.

## Acceptance criteria
- [ ] Bei 1440 und 1920 px sind Historie, Targets prüfen und Kategorien höchstens 860 px breit, neben einem Panel wie heute.
- [ ] Am Handy (412 px) ändert sich an der Breite nichts.
- [ ] Die gewählte Zeile sieht in Budget-Tabelle, Targets prüfen und Regeln gleich aus, auch beim Darüberfahren.
- [ ] Köpfe, „Abbrechen“ und Suche wie in What 3 und 4. Tastenwege und Fokus wie vorher (Tasten-Sweep).
- [ ] Ein abgelehnter Name trägt `aria-invalid` und roten Rand, nach der nächsten Eingabe nicht mehr.
- [ ] „Lade Budget“, „Lade Vorschau“, „Ohne Empfänger“ und „Im Minus“ stehen in keinem sichtbaren Text mehr.
- [ ] Screenshots vorher und nachher bei 412, 1440 und 1920 px im Outcome, für die Prüfliste.
- [ ] „<Betrag> anwenden“ bleibt neutral.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`, Sweeps einmal am Endstand.

## Notes
Verfeinert am 2026-12-23, Fundstellen am Code geprüft. Keine neue Skizze: Alle Teile gibt es schon auf anderen Seiten. Nach design-system-cz7w7, beide ändern `PageHeader`, Tokens und Styleguide.

Entschieden (Roman, 2026-12-23, nach Empfehlung des Conductors):
- **w07:** Historie und Targets prüfen am PC auf 860 px begrenzen, wie Kategorien heute.
- **w08:** „<Betrag> anwenden“ im Dialog „Targets anwenden“ bleibt neutral wie in der später freigegebenen Skizze zu budgeting-z3we7 (2026-12-01). Das ersetzt die Antwort vom 2026-11-18.

## Verifier note (iteration 1)
FAIL: In Targets prüfen blieb vom Kategorienamen bei 1024 px (Liste 744 px) fast nichts übrig, weil die Spalte Ø eine Mindestbreite bekommen hat und die vier Spalten schon ab 720 px standen. Vom Conductor behoben: vier Spalten erst ab 840 px, darunter die gestapelte Zeile, dazu 1024 px und eine Prüfung auf Name und Ø im Layout-Zustand `targets-pruefen` (vorher rot). Styleguide-Eintrag `sheetHead` nachgezogen.

## Verifier note (iteration 2)
FAIL: Der Satz „gestapelte Zeilen (Targets prüfen, unter 720 px)“ in der README von design-system war nach der Nachbesserung falsch. Vom Conductor nachgezogen (840 px), am Code nichts offen.

## Outcome

**Breite:** `PageWidths.subPage` (`max-w-[860px]`) in `Tokens.fs`, benutzt von Historie, Targets prüfen und Kategorien. Gemessen bei 1440 und 1920 px je 860 px, linksbündig. Neben dem Panel wie vorher: 712 px bei 1440, 1104 px bei 1920. Zwischen 903 und 1023 px gilt die Grenze jetzt auch. §7.15 nennt die Zahl.

**Gewählte Zeile:** `ListRoles.selectedRow` in Budget-Tabelle, Budget-Zeilen (`Button.selectableRow`) und Targets prüfen. Fläche und Kante im Browser gemessen: in Budget, Targets prüfen und Regeln identisch, auch beim Darüberfahren.

**Köpfe, Abbrechen, Suche:**
- Historie und Kategorien über `PageHeader.top`, beide Panels über `Detail.sheetHead` (Unterzeile jetzt optional, Schließen beim Speichern gesperrt).
- „Abbrechen“ ist `Button.Outline`, bei Kategorien auch im Sheet, weil Panel und Sheet dieselben Knöpfe nutzen (Styleguide §5).
- Die Suche ist `Input.searchFieldClearable`, eine Variante von `searchField` mit Lupe und „Suche leeren“. `searchField` selbst hätte „Suche leeren“ verloren, und Esc hätte das Feld geleert (`type=search`).

**Name unter Kategorien:** roter Rand und `aria-invalid` nach einer Ablehnung, bis zur nächsten Eingabe (`nameErrorOf`). Fehlt nur die Antwort, bleibt der Satz gelb und das Feld normal.

**Platzhalter beim Laden** (Messung mit verzögerter Antwort, Lage vorher und nachher):

| Ansicht | alter Stand | jetzt |
|---|---|---|
| Liste bei 412 px | 194 px Sprung | 0 px (Chips, Gruppe, Zeile 1 und 2) |
| Liste bei 1024, 1280 und 1440 px | 96 px Sprung | 0 px |
| Kopfknöpfe | 40 bis 134 px zur Seite | 0 px |
| Dialog Targets anwenden, 412 und 1440 px | 356 und 142 px Sprung | 0 px (Rahmen, Zeilen, Summe, Knöpfe) |

Die Vorschau kennt ihre Zeilenzahl aus dem geladenen Monat. Es bleiben Sprünge, die vorher nicht bekannt sind:
- der Knopf zur Überziehung unter 1440 px
- „Verteilen“ im Block am Handy (rund 6 px, aus den Klassen gerechnet)
- der Hinweis „nicht neu gelesen“
- eine Leiste Monatserster, die umbricht (48 px bei 390 px, als Ausnahme benannt) oder doch nicht steht
- höhere Tabellenzeilen, wenn der Status in eine zweite Zeile rutscht (45 statt 39 px bei 1440 px)

**Wörter:** „ohne Payee“ und „Überzogen“. „Lade Budget“, „Lade Vorschau“, „Ohne Empfänger“ und „Im Minus“ stehen in keinem sichtbaren Text mehr. „<Name> ist im Minus“ und „Zu verteilen ist im Minus“ in „Zu tun“ bleiben (klein geschrieben, laut Auftrag nicht Teil der Task). „<Betrag> anwenden“ und „Anwenden“ sind unverändert neutral.

**Zusätzlich, nicht in der Task:** Auf 860 px lief „Ø 1.050 € im Monat“ in Targets prüfen unter den Knopf „übernehmen“. Die Spalte Ø hat jetzt mindestens 10,5 rem, dafür kürzen lange Kategorienamen dort früher. Vier Spalten stehen erst ab 840 px Listenbreite (vorher 720 px), schmaler steht die gestapelte Zeile wie am Handy, etwa bei 1024 px (Nachbesserung nach dem Verifier). Der Layout-Sweep meldet eine solche Überlappung nicht, gefunden am Bild.

**Prüfung:**
- Gate: `VERIFY: PASS`, Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-wnkgj.gate.log`. Danach nur die Nachbesserung, mit gezielten Tests geprüft.
- Sweeps nicht gestartet, sie stehen am Endstand noch aus. Einzeln grün: 14 Layout-Zustände bei allen ihren Breiten und die Tastenregeln für Budget, Kategorien, Targets prüfen und Regeln (11 Läufe).
- Drei neue .NET-Tests (`nameErrorOf`, `monthStartExpected`, `expectedPreviewLines`), zusammen mit dem Code geschrieben, nicht vorher rot gesehen.
- Sweep erweitert ohne neuen Zustand: `budget-kopf-minus` (dazu 1440 px) und `budget-targets-anwenden` mit verzögerter Antwort, `kategorien-bearbeiten` mit abgelehntem Namen. Alle drei sind gegen den alten Build rot. Neu in `layout-invariants.mjs`: `deferred.holds` für Behälter, die stehen bleiben müssen.
- `scripts/budget-page.test.mjs`: Esc lässt die Suche stehen; die Prüfung auf „Lade Budget“ sucht jetzt den Platzhalter.

**Bilder:** `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-wnkgj-shots/`, `vorher-` und `nachher-` bei 412, 1440 und 1920 px für `historie`, `targets-pruefen`, `targets-pruefen-panel`, `kategorien`, `kategorien-panel`, `budget-gewaehlt`, `uebersicht`. Nur nachher: `kategorien-abgelehnt`, `platzhalter-budget`, `platzhalter-vorschau` (412 und 1440). Am Handy zeigt `budget-gewaehlt` keine gewählte Zeile, weil das Schließen des Sheets abwählt. Alle Daten sind erfunden.

**README:** budgeting-Delta im Block, dazu Handänderungen in `.worktrees/.results/budgeting-wnkgj.hand-budgeting.md`. design-system-Delta in `.worktrees/.results/budgeting-wnkgj.delta-design-system.iter-1.json`. Beide Prüfungen Exit 0, „ganz nachlesen“ ohne Einträge. Die ledger-README nennt die Beschriftung auf der Übersicht nicht, kein Delta.

**Kann-Sammlung budgeting:** Der Platzhalter von Targets prüfen hat niedrigere Zeilen als die Liste, wenn dort Texte umbrechen.
