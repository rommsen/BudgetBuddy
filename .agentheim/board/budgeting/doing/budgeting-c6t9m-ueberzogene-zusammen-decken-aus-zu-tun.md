---
id: budgeting-c6t9m
title: "„Zu tun“ auf der Übersicht bietet an, alle überzogenen Kategorien zusammen zu decken, zusätzlich zu den einzelnen"
status: doing
type: feature
context: budgeting
created: 2026-12-23
completed:
depends_on: [design-system-001-styleguide, budgeting-v7e3k]
blocks: []
tags: [budget, uebersicht, zu-tun, client]
related_adrs: []
related_research: []
prior_art: [budgeting-hv4t8, budgeting-q8m4z]
---

## Why
Sind mehrere Kategorien im Minus, muss Roman auf der Übersicht jede einzeln ausgleichen. Auf der Budget-Seite geht es mit einem Knopf („22,54 € aus Zu verteilen decken“ in der Erklärung zur Überziehung). Roman, 2026-12-23: Das soll es auf der Übersicht auch geben, zusätzlich zu den einzelnen Einträgen.

## What
Ein neuer Eintrag in „Zu tun“ steht direkt vor den Einträgen „<Name> ist im Minus“ und öffnet auf der Budget-Seite die vorhandene Erklärung mit dem Knopf zum Decken.

- **Bedingung:** mindestens zwei Kategorien im Minus und `Overspent.coverPlan` liefert für den laufenden Monat einen Plan (Zu verteilen deckt die ganze Summe). Reicht Zu verteilen nicht, fehlt der Eintrag, weil dort auch der Knopf fehlt.
- **Text:** Zeile 1 „2 Kategorien sind im Minus“, Zeile 2 „22,54 € aus Zu verteilen decken“ (`coverButtonText`). Marke rot wie bei den einzelnen, gleicher Zeilenaufbau wie jeder andere Eintrag. Steht er oben, heißt der Hauptknopf „Zusammen decken“.
- **Ziel:** neuer Fall in `TodoTarget` und `EntryAction`, auf demselben Weg wie `TodoBalance` und `BalanceFromOverview` (`OpenOverviewTodo` in `src/Client/State.fs`, `takeEntryAction` in `Budget/State.fs`). Nach dem frisch gelesenen Monat ist die Erklärung offen: am Handy das Sheet, am PC das Popover.
- Der Tipp auf der Übersicht bucht nichts. Gedeckt wird erst mit dem Knopf in der Erklärung.
- Die einzelnen Einträge bleiben unverändert.

## Acceptance criteria
- [ ] GIVEN Lotto −6,40 € und Geschenke −16,14 €, Zu verteilen 172,54 € THEN steht „2 Kategorien sind im Minus“ mit „22,54 € aus Zu verteilen decken“ direkt vor den beiden einzelnen Einträgen.
- [ ] Bei nur einer Kategorie im Minus fehlt der Eintrag. Er fehlt auch, wenn Zu verteilen kleiner als die Summe ist; bei genau der Summe steht er da.
- [ ] Ein Tipp führt zur Budget-Seite im laufenden Monat mit offener Erklärung und Knopf „22,54 € aus Zu verteilen decken“, auch wenn die Seite vorher einen anderen Monat zeigte. Es geht dabei kein `assignMany` hinaus.
- [ ] Scheitert das Lesen des Monats, verfällt der Eintrag wie die anderen und springt später nicht von selbst auf.
- [ ] Ist beim frischen Lesen nichts mehr überzogen, bleibt die Erklärung zu und `Explanation` ist `None`.
- [ ] Nach dem Decken fehlen auf der Übersicht der Sammeleintrag und die einzelnen Einträge.
- [ ] Tests in `src/Tests/OverviewTodoTests.fs` (Bedingung, Reihenfolge, Texte) und `BudgetPageEntryClientTests.fs` (Weg in die Erklärung). Screenshots der Übersicht und der geöffneten Erklärung bei 412 px und 1440 px.
- [ ] README von ledger („Zu tun (Übersicht)“) und von budgeting sind nachgezogen, je ein Delta.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`, Sweeps einmal am Endstand.

## Notes
- Texte und die Grenze „ab zwei“ sind beim Erfassen festgelegt, nicht von Roman. Nach dem Bau je ein Punkt in der Prüfliste.
- Eigene Skizze entfällt: der Eintrag nutzt die vorhandene Zeile, die Erklärung ist unverändert.
- Wartet auf budgeting-v7e3k (Ablehnung im offenen Sheet) und damit auf infrastructure-wk8wp (deutsche Fehlertexte), alle ändern `Budget/State.fs`.
