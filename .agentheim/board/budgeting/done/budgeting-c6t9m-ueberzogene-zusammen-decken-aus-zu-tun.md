---
id: budgeting-c6t9m
title: "„Zu tun“ auf der Übersicht bietet an, alle überzogenen Kategorien zusammen zu decken, zusätzlich zu den einzelnen"
status: done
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

## Outcome

„Zu tun“ zeigt direkt vor den einzelnen Einträgen „2 Kategorien sind im Minus“ mit „22,54 € aus Zu verteilen decken“, rote Marke, als erster Eintrag mit dem Knopf „Zusammen decken“. Der Tipp öffnet auf der Budget-Seite im laufenden Monat die vorhandene Erklärung zur Überziehung (am Handy das Sheet, am PC das Popover). Gedeckt wird erst mit dem Knopf dort.

**Code**
- `src/Client/Components/Overview/Types.fs`: `TodoCoverAll`. Bedingung aus `Overspent.coverPlan` mit mindestens zwei Zeilen, Text aus `coverButtonText`, keine zweite Rechnung. `Overview/View.fs` ist unverändert.
- `src/Client/State.fs`: `OpenOverviewTodo` führt über `EnterWithAction CoverAllFromOverview` ins Budget, wie `TodoBalance`.
- `src/Client/Components/Budget/State.fs`: `takeEntryAction` öffnet nach dem frisch gelesenen Monat die Erklärung und schließt den Inspektor wie bei „Minus ausgleichen“.

**Verhalten beim frischen Lesen**
- Noch überzogen, Zu verteilen reicht nicht mehr: Die Erklärung öffnet mit Titel, Satz und Ursachen, ohne den Knopf zum Decken. Auch die Nachricht „decken“ schickt dann nichts.
- Im laufenden Monat nichts mehr überzogen: Sie bleibt zu, `Explanation` ist `None`. Das gilt auch, wenn nur noch ein Abzug aus dem Vormonat dasteht (entschieden in der Umsetzung: der Tipp meint die Überziehung im laufenden Monat).

**Tests** (11 neue)
- `OverviewTodoTests.fs`, 6: Reihenfolge und Texte mit den Zahlen der Task; ab zwei Kategorien; genau die Summe steht, ein Cent weniger fehlt; Marke und Knopf; nach dem Decken fehlen Sammeleintrag und einzelne Einträge beim nächsten Betreten; Weg durch das Root-`update`, wenn das Budget den Dezember zeigte oder auf eine Rückkehr dorthin wartet.
- `BudgetPageEntryClientTests.fs`, 5: wartet auf die Antwort des stillen Nachlesens (Rahmen davor oder danach); aus einem anderen Monat; Lesen, Laden oder Rahmen gescheitert und Seite verlassen, danach springt nichts auf; nichts mehr überzogen; Zu verteilen reicht nicht mehr.
- Kein `assignMany`: Beide Wege prüfen nach dem Tipp und nach dem frischen Lesen, dass kein Aufruf entsteht (`CoverCalls` 0, `CoverPending` `None`, leerer Cmd). Erst „decken“ in der Erklärung schickt genau einen. In den Aufnahmen im Browser ging ebenfalls kein `assignMany` hinaus.
- Rot vor der Umsetzung (nur die neuen Fälle angelegt, ohne Wirkung): die Tests zu Bedingung, Reihenfolge, Öffnen und fehlendem Knopf. Von Anfang an grün, weil dort nichts passieren darf: „nichts mehr überzogen“; ebenso der Test zu Marke und Knopf, weil beides mit den neuen Fällen kam. Der Test zum Verfallen war zuerst wegen eines Fehlers im Test rot (Reihenfolge der Kategorien verglichen), nach dessen Korrektur grün. Für diese drei gibt es keine eigene Gegenprobe.

**Gate:** `VERIFY: PASS` (dotnet 7424, node 590), Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-c6t9m.gate.log`. Danach keine Datei im Worktree geändert. Sweeps nicht gelaufen, sie stehen am Endstand noch aus. Kein Sweep-Zustand geändert: `budgetMonth` in `scripts/layout-states.mjs` hat nur eine Kategorie im Minus, der Eintrag erscheint dort nicht.

**Bilder** (erfundene Daten, nach dem Gate aufgenommen) in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-c6t9m-shots/`: `uebersicht-412.png`, `uebersicht-1440.png`, `erklaerung-412.png`, `erklaerung-1440.png`.

**README:** budgeting im Block `README_DELTA`, ledger als `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-c6t9m.delta-ledger.iter-1.json`. Beide `check:readme-delta` Exit 0, „Ganz nachlesen: keine Einträge“, keine Handänderungen, kein `--keep`.

**Für die Prüfliste:** Texte „2 Kategorien sind im Minus“ und „Zusammen decken“; die Grenze „ab zwei“; Erklärung ohne Knopf, wenn Zu verteilen beim frischen Lesen nicht mehr reicht.
