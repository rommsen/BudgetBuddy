---
id: budgeting-vksa6
title: "Budget-Seite hält den Monat beim Ortswechsel: Rückkehr aus Kassenbuch, Übersicht oder Einstellungen zeigt den geladenen Monat sofort und liest still nach"
status: done
type: feature
context: budgeting
created: 2026-11-20
completed:
depends_on: [budgeting-m5pqn, budgeting-ffjk9]
blocks: []
tags: [budget-seite, client, performance]
related_adrs: [0101]
related_research: []
prior_art: [budgeting-r7t3k, budgeting-ffjk9]
---

## Why
Teil 4 von 4 nach ADR 0101 (Ursprung budgeting-m5pqn, Roman 2026-11-20: „Die Seite muss instant da sein.“). Heute setzt
jedes normale Betreten (`FreshEntry`, `Inspector.enterPage`, `Month.beginLoad`) `Month = Loading`, auch wenn der Monat
schon im Model liegt. Dann steht eine Ladeanzeige da, selbst wenn der Server sofort antwortet.

## What
- Bei `FreshEntry` (`PageEntered` in `Components/Budget/State.fs`) bleibt ein geladener Monat stehen, wenn er der zu
  zeigende Monat ist (laufender Monat). Statt `beginLoad` nimmt das Betreten dann den Weg des stillen Nachlesens
  (`rereadMonth`, `QuietReread`), wie heute schon bei `KeptPage`. Nach der Antwort startet das Nachziehen aus YNAB wie
  nach jedem Lesen (`startYnabSync`, `syncBudgetMonth`, seit budgeting-ffjk9).
- Der Rahmen (`frameCmd`) und die Prüfung für die Leiste Monatserster (`rereadMonthStartCheck`) laufen beim Betreten
  wie heute.
- Der Rest von `enterPage` (Suche, Filter, Auswahl, Tab zurücksetzen) bleibt.
- Ein anderer Monat wird wie heute geladen (`Loading`).
- Ein Eintrag aus „Zu tun“ (`EntryAction`) wirkt wie heute erst nach einem frisch gelesenen Monat
  (`Freshness = MonthRead`), also nach der Antwort des stillen Nachlesens, nicht auf dem stehenden alten Stand.

## Acceptance criteria
- [ ] Client-`update` unter .NET: `PageEntered` mit geladenem laufendem Monat lässt `Month` auf `Success` mit
      unveränderten Gruppen und schickt ein stilles Nachlesen; mit geladenem anderem Monat (etwa Dezember gewählt,
      dann verlassen) wird der laufende Monat neu geladen (`Loading`).
- [ ] Client-`update`: Nach der Antwort des stillen Nachlesens beim Betreten startet das Nachziehen
      (`syncBudgetMonth`) für den gelesenen Monat, genau einmal.
- [ ] Client-`update`: Ein Eintrag aus „Zu tun“ (etwa `BalanceFromOverview`) bei geladenem laufendem Monat öffnet erst
      nach der Antwort des stillen Nachlesens, nicht vorher; scheitert das Nachlesen, verfällt er wie heute.
- [ ] Client-`update`: Aufzählung aller Reihenfolgen von `PageEntered`, `PageLeft`, `SelectMonth` und Antworten des
      stillen Nachlesens und des Nachziehens (Doktrin Punkt 20): keine Reihenfolge zeigt eine Antwort für einen
      verlassenen Monat.
- [ ] Scheitert das stille Nachlesen beim Betreten, bleibt der alte Stand stehen und der Hinweis „Beträge nicht neu
      gelesen“ erscheint wie nach einem gescheiterten Nachlesen sonst.
- [ ] Bestehende `[flow]`-Tests der Budget-Seite mit Ladezustand angepasst, kein neuer Browser-Test (Doktrin
      Punkt 1, unter .NET prüfbar).
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.
- [ ] Seitenwechsel Kassenbuch → Budget am Handy wirkt sofort, ohne Ladeanzeige. [human-eye]

## Notes
- Verfeinert am 2026-12-05: budgeting-ffjk9 (Nachziehen beim Öffnen) ist seit dem 21.11. gebaut. Das Betreten mit
  stehendem Monat nutzt deshalb den vorhandenen Weg `rereadMonth` mit `QuietReread`, der das Nachziehen nach der
  Antwort schon startet. Neu dazu: das Verhalten des Eintrags aus „Zu tun“ und der Fall des gescheiterten Nachlesens.
- Nur Client (`src/Client/Components/Budget/State.fs`, `Inspector.fs`, `Month.fs`, Tests). Kein Servercode.
- Hängt an budgeting-m5pqn (schneller Lesepfad, erledigt).
- Prior art: budgeting-r7t3k (Rückkehr aus dem Kassenbuch).

## Outcome

Die Budget-Seite hält den Monat beim Betreten (ADR 0101, Teil 4 von 4). `./verify.sh`: `VERIFY: PASS` im ersten Lauf (dotnet 6246 grün, 17 opt-in übersprungen, node 461 grün), kein Flake.

**Was gebaut ist** (nur Client)
- `Month.enterMonth` (`src/Client/Components/Budget/Month.fs`): beim Weg `FreshEntry` bleibt ein geladener Monat stehen, wenn er der zu zeigende (laufende) ist, und wird über `rereadMonth` still gelesen (`QuietReread`, Antwort über `Reloaded`). Sonst `beginLoad` mit `Loading` wie bisher. `PageEntered` in `State.fs` schickt dann stilles Lesen, Rahmen (`frameCmd`) und Prüfung der Leiste (`rereadMonthStartCheck`); der Rest von `enterPage` (Suche, Filter, Auswahl, Tab) ist unverändert.
- `Month.applyFrameLoaded`: steht ein geladener Monat und rückt der Rahmen den gezeigten Monat nicht weiter, bleibt der Monat stehen (Gruppen nach der Reihenfolge des neuen Rahmens) und es folgt kein zweites Lesen; ein Rahmenfehler setzt dabei nur `StaleMonths`. Ohne diese Änderung hätte die Antwort auf den Rahmen den Monat sofort wieder auf `Loading` gesetzt. Rückt der Rahmen den Monat (neuer Monat zwischen Verlassen und Betreten), gilt der alte Weg mit `Loading`, die späte Antwort des alten Monats wird über die Generation verworfen.
- `FrameLoaded` in `State.fs`: der Eintrag aus „Zu tun“ verfällt nur noch, wenn ohne Rahmen kein Monat kommt (`Month = Failure`). Vorher verfiel er bei jedem `loadMonth = false`, das hätte ihn beim stehenden Monat vor der Antwort gelöscht.
- Das Nachziehen nach der Antwort ist der vorhandene Weg aus budgeting-ffjk9 (`Reloaded` → `startYnabSync` → `syncBudgetMonth`), keine Änderung dort.

**Tests** (`src/Tests/BudgetPageEntryClientTests.fs`, 9 neu, Client-`update` unter .NET)
- Kriterium 1: „Der geladene laufende Monat bleibt beim Betreten stehen und wird still neu gelesen“ (Month gleich, Generation +1, 3 Cmds, `enterMonth` ergibt `Some QuietReread`, nach `FrameLoaded` weder `Loading` noch Cmd). „Ist ein anderer Monat geladen, kommt der laufende Monat mit Ladeanzeige“ (Dezember gewählt, gelesen, verlassen). Dazu „Bringt der Rahmen beim Betreten einen neuen laufenden Monat, wird er mit Ladeanzeige gelesen“ und „Scheitert der Rahmen beim Betreten, bleibt der Monat und der Hinweis nennt die Monate“.
- Kriterium 2: „Nach der Antwort des stillen Nachlesens zieht die Seite den gelesenen Monat genau einmal nach“, für beide Reihenfolgen von Rahmen und Antwort: Cmd-Zahlen `[0; 1]` bzw. `[1; 0]`, die Antwort „geändert“ des Nachziehens für den November mit dieser Generation tauscht den Monat.
- Kriterium 3: „Minus ausgleichen öffnet erst nach der Antwort des stillen Nachlesens“ (beide Reihenfolgen von Rahmen und Antwort; der stehende Stand hat schon ein Minus, das Sheet öffnet trotzdem erst nach der Antwort) und „Scheitert das stille Nachlesen, verfällt der Eintrag“.
- Kriterium 4 (Doktrin Punkt 20): „Alle Folgen bis Tiefe 8: keine zeigt eine Antwort für einen verlassenen Monat“. Erzeugt werden alle Folgen bis Länge 8 aus „Seite da“, „Seite weg“, „November“, „Dezember“, „Rahmen“, für jedes offene Lesen (höchstens drei) „Gelesen“, „Still gelesen“, „Nachlesen gescheitert“ und für jedes beantwortete Lesen (höchstens zwei) „Sync geändert“, „Sync gescheitert“; Start ist der verlassene November. Gleiche Zustände mit gleicher oder größerer Resttiefe werden nicht noch einmal betreten (wie `moveWays` und die Aufzählung aus ffjk9). Geprüft wurden 237830 Schritte. Das Orakel führt den angesteuerten Monat und das zuletzt gestartete Lesen selbst aus den Nachrichten; aus dem Modell liest es nur die Generation, die ein gestartetes Lesen trägt. Es prüft: die Seite steuert den richtigen Monat an; jede Antwort (Lesen und Nachziehen), die nicht zum letzten Lesen des angesteuerten Monats gehört, ändert `Month` nicht (108636 Fälle); die gültige zeigt genau ihren Inhalt (24236 Lesen, 1660 Nachziehen); Betreten mit laufendem Monat lässt `Month` stehen (11604), mit anderem Monat `Loading` (1536); gescheitertes stilles Nachlesen lässt den Stand und setzt `StaleAmounts` (5441).
- Kriterium 5: „Scheitert das stille Nachlesen beim Betreten, bleibt der alte Stand und der Hinweis erscheint“ (Text „Beträge nicht neu gelesen, sie können veraltet sein.“ aus `staleHint`, kein Toast, kein Nachziehen).
- Angepasst: `BudgetPageTests.fs` „Ein neuer Seitenaufruf beginnt beim laufenden Monat ohne Auswahl im Tab Geld“ hatte den laufenden Oktober geladen und einen gewählten September; jetzt ist der September geladen, so prüft der Test weiter den Weg mit `Loading`.
- Kriterium 6 (`[flow]`-Tests): keiner der Browser-Tests musste angepasst werden, alle 461 node-Tests sind grün; kein neuer Browser-Test.
- Gegenproben, je lokal eingebaut, gelaufen und zurückgedreht:
  - M1 `enterMonth` behält nie (immer `beginLoad`): rot sind die Tests zu Kriterium 1, 2, 3, 5, „Scheitert der Rahmen …“ und die Aufzählung (6 Tests).
  - M2 `applyFrameLoaded` ohne Behalten bei `Ok`: rot Kriterium 1, 2, 3 (Minus ausgleichen), 5 (4 Tests).
  - M3 `enterMonth` behält auch einen anderen Monat: rot „Ist ein anderer Monat geladen …“, die Aufzählung und der angepasste Test in `BudgetPageTests`.
  - M4 `FrameLoaded` verwirft den Eintrag wie vorher bei `loadMonth = false`: rot „Minus ausgleichen öffnet erst nach der Antwort …“.
  - M5 Rahmenfehler ohne Behalten: rot „Scheitert der Rahmen beim Betreten …“.
  - M6 `enterMonth` liest laut (`FullReread`): rot „Der geladene laufende Monat bleibt …“.
  - M7 Behalten auch, wenn der Rahmen den Monat weiterrückt: überlebte zuerst; dafür kam „Bringt der Rahmen beim Betreten einen neuen laufenden Monat …“ dazu, danach rot.
  - M8 `applyLoaded` ohne Generationsprüfung: rot die Aufzählung (und 5 weitere).
  - M9 Nachziehen ohne Generationsprüfung (`syncCounts`): überlebte meine erste Aufzählung, weil das Orakel überholte Antworten desselben Monats duldete; das Orakel ist seitdem strenger, danach rot (neben der Aufzählung aus ffjk9).
  Die Aussage „kein Überlebender“ gilt nur für M1 bis M9.

**Vom Worker entschieden**
- Der Rahmen beim Betreten nutzt weiter `frameCmd`/`FrameLoaded` (Kriterium „wie heute“), `applyFrameLoaded` lässt einen stehenden Monat aber stehen, wenn der Rahmen den gezeigten Monat nicht weiterrückt. Vorher: jede Antwort auf den Rahmen setzte `Loading` und las den Monat. Nachher: nur noch, wenn kein Monat geladen ist oder der Rahmen den gezeigten Monat ändert. Grund: sonst stünde die Ladeanzeige gleich nach der Rahmenantwort wieder da. Die Alternative `FrameRefreshed` hätte einen gescheiterten Rahmen beim Betreten still verschluckt; mit `FrameLoaded` bleibt der Hinweis „Monate nicht neu gelesen“ wie heute.
- Ein neuer laufender Monat aus dem Rahmen (Monatswechsel zwischen Verlassen und Betreten) kommt mit `Loading`, wie „Ein anderer Monat wird wie heute geladen“.

**README-Delta**: `replace` **Veralteter Monat** (Betreten als weiterer Anlass), `append` **Betreten der Seite**. `npm run check:readme-delta -- --bc budgeting --delta /private/tmp/claude-501/s/801060468797/scratchpad/vksa6-readme-delta.json`: Exit 0, „Ganz nachlesen: keine Einträge“, kein `--keep`.

**Sichtprüfung** [human-eye]: Route `#/budget` am Handy (412 px). Bedingung: Budget einmal öffnen und laden lassen, dann über die Navigation ins Kassenbuch (oder Übersicht, Einstellungen) und zurück zu Budget. Zu sehen sein soll: die Liste des laufenden Monats steht sofort da, ohne Ladeanzeige und ohne Flackern; einen Moment später ändern sich Beträge höchstens still. Gegenprobe: im Budget einen anderen Monat wählen, Seite wechseln, zurück: dann kurz die Ladeanzeige und der laufende Monat.

**Kann-Sammlung budgeting**
- Kommt `FrameLoaded` während eines Monatswechsels (Monat gewählt, Antwort steht aus), bleibt die alte Liste jetzt bis zur Antwort des Wechsels stehen statt `Loading`; das ist gewollt, hat aber keinen eigenen Test außerhalb der Aufzählung.
