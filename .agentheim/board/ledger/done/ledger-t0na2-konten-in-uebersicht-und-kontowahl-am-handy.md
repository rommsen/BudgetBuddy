---
id: ledger-t0na2
title: "Konten in Übersicht und Kontowahl am Handy: Summe passt nicht zur Liste, Hinweise fehlen"
status: done
type: bug
context: ledger
created: 2026-12-22
completed:
depends_on: [design-system-001-styleguide, ledger-etfe2]
blocks: []
tags: [client, uebersicht, kassenbuch, handy, bestandsreview]
related_adrs: [0114, 0117]
related_research: []
prior_art: [ledger-qj7tk, ledger-j7ke3, ledger-d9z3n]
---

## Why
Gruppe G4 aus dem Bestandsreview ledger vom 2026-12-22 (Bericht: `.agentheim/knowledge/reviews/2026-12-22-ledger.md`). In der Übersicht nennt der Kopf „Konten“ die Summe der Konten im Budget, darunter stehen aber alle Konten samt Depot. Hinweise wie „weicht ab“ gibt es nur in der Seitenleiste am PC.

## What
Entscheidung Roman, 2026-12-22: Kontowahl und Übersicht zeigen die Hinweise, ohne eigene Skizze. Vorlage ist die Seitenleiste (`Navigation.SidebarAccountGroups`, `src/Client/View.fs:43`).

### 1. Übersicht, Block „Konten“ (`src/Client/Components/Overview/View.fs:233`)
Gebaut aus `buildAccountGroups`: Kopf „Budget“ mit Summe und den Konten im Budget, darunter Kopf „Vermögen“ mit eigener Summe und den Konten außerhalb. Ohne Konto außerhalb bleibt der Block wie heute mit dem Kopf „Konten“.

### 2. Kontowahl unter 1024 px (`src/Client/Components/Ledger/View.fs:3838`)
Der Kopf „Vermögen“ trägt die Summe `WealthTotal`. „Alle im Budget“ behält seine Zeile mit Summe.

### 3. Hinweise
Beide Orte zeigen unter dem Kontonamen denselben Hinweis wie die Seitenleiste, aus derselben Funktion `sidebarAccountHint`, mit denselben Worten und Farben („weicht ab“, „neues Papier“, „nicht zugeordnet“). `Money.accountChoiceRow` bekommt dafür einen optionalen Hinweis. Bankvergleich und Depot-Ansichten laden heute erst mit dem Kassenbuch: Die Übersicht lädt sie beim Betreten mit, sonst fehlten die Hinweise nach dem Start der App.

## Acceptance criteria
- [ ] Regressionstest, vor dem Fix rot: Mit einem Konto außerhalb des Budgets ergibt die Summe unter jedem Kopf der Übersicht genau die Konten darunter.
- [ ] Ohne Konto außerhalb sieht der Block aus wie heute. Test.
- [ ] Die Kontowahl zeigt am Kopf „Vermögen“ die Summe der Konten außerhalb. Beim Laden und nach einem Fehler zeigen beide Köpfe dasselbe wie die Kontozeilen (Platzhalter, „nicht lesbar“).
- [ ] Der Hinweis eines Kontos ist in Seitenleiste, Kontowahl und Übersicht derselbe. „Alle im Budget“ trägt nie einen. Test.
- [ ] Die Übersicht zeigt „weicht ab“, ohne dass das Kassenbuch vorher offen war. Regressionstest, vor dem Fix rot. Scheitert das Laden der Hinweise, bleiben Konten und Stände stehen.
- [ ] Bei 320 und 412 px bleiben Betrag und Hinweis lesbar, ein langer Kontoname kürzt, die Zeile ist mindestens 48 px hoch. Geprüft über einen erweiterten Zustand in `scripts/layout-states.mjs`, ohne neuen Zustand.
- [ ] Der Styleguide nennt den Hinweis bei `Money.accountChoiceRow`, `/styleguide` zeigt ihn.
- [ ] Screenshots von Übersicht und Kontowahl bei 412 px im Outcome, daneben die Seitenleiste.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`; die ledger-README beschreibt den neuen Stand (`npm run check:readme-delta`). Dazu einmal die Sweeps.

## Notes
Verfeinert am 2026-12-22. Zeilennummern gelten für Stand 457cb440.
Nach dem Bau ein Punkt für die Prüfliste: Übersicht und Kontowahl am Handy, mit einem Konto, das abweicht. Abweichung vom üblichen Ablauf: keine Skizze (Entscheidung Roman).

## Outcome

- **Übersicht:** Der Block „Konten“ kommt aus `buildAccountGroups` (`Components.Overview.View.accountsGroups`): „Budget“ und „Vermögen“, je mit der Summe genau der Konten darunter. Ohne Konto außerhalb des Budgets bleibt der eine Kopf „Konten“.
- **Kontowahl:** Der Kopf „Vermögen“ trägt `WealthTotal`, gedämpft wie in der Seitenleiste. Beim Laden steht der Platzhalter, nach einem Fehler der Strich, wie in den Kontozeilen.
- **Hinweise:** Seitenleiste, Kontowahl und Übersicht fragen `Ledger.State.accountHint` (ruft `sidebarAccountHint`) und zeichnen mit `Money.accountHint`. `Money.accountChoiceRow` hat dafür den Parameter `hint`; in „Neue Buchung“ bleibt er leer.
- **Laden:** Betreten, Vordergrund mit altem Stand und „Erneut laden“ der Übersicht schicken `LoadBankComparison`; nach „Abrufen“ gab es das schon. Die Depot-Ansichten brauchen die Wertpapierkonten: Kennt das Kassenbuch die Konten noch nicht, startet die Antwort der Übersicht sie (`startDepotViews`). Seitenleiste und Übersicht lesen die Kontoart aus den Konten der Übersicht, sonst hätte ein Depot vor dem ersten Öffnen des Kassenbuchs fälschlich „weicht ab“ getragen.

**Rot vor dem Fix:** „Summe unter „Konten“. expected 70402.47, actual 52252.07“; „der Bankvergleich lädt. expected Loading, actual NotAsked“; „Budget und Vermögen. expected 2, actual 1“.

**Tests:** sieben neue in `src/Tests/LedgerDepotViewClientTests.fs` (Liste „Konten der Übersicht: Gruppen und Hinweise“). Zwei bestehende in `LedgerChangeFollowUpsTests.fs` erwarten im Vordergrund jetzt zusätzlich `LoadBankComparison`. Die Klickverdrahtung von „Erneut laden“ in `src/Client/View.fs` hat keinen eigenen Test.

**Layout:** kein neuer Zustand. `uebersicht` läuft jetzt auch bei 320 px und trägt alle drei Hinweise, `kassenbuch-detail` zeigt bei 320 und 411 px das Sheet „Konto“ (412 px zeigt dort weiter das Detail). Gezielt gemessen: `uebersicht` 320, 412, 1440 und `kassenbuch-detail` 320, 411 ohne Verletzung. Die übrigen Breiten von `kassenbuch-detail` und der ganze Sweep liefen hier nicht. Zeilen 48 px (Übersicht) und 56 px (Kontowahl), mit und ohne Hinweis.
- Neue Ausnahme in `uebersicht` bei 320 px, Invariante 9: Der Satz in „Zu tun“ bricht dort um, Konten und „Angepinnt“ rutschen beim Laden 20 px. Das liegt nicht an den Hinweisen.
- Mitgefixt, weil der erweiterte Zustand es meldete: Der Fokusring der Kontozeilen wurde vom Rahmen der Karte abgeschnitten, er liegt jetzt innen (`.account-choice-row` in `styles.css`).

**Screenshots** (erfundene Daten, angesehen) in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-t0na2-shots/`: `uebersicht-412.png`, `kontowahl-412.png`, `seitenleiste-pc.png`, dazu `uebersicht-320.png`, `kontowahl-320.png`, `styleguide-kontozeile.png`.

**Gate:** `VERIFY: PASS`, Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-t0na2.gate.log`, danach keine Datei geändert. Zwei frühere Starte des Gates liefen versehentlich nebeneinander; ich habe beide abgebrochen und das Gate allein neu gestartet. Die Sweeps laufen beim Conductor auf dem Endstand.

**README:** Delta für ledger unten, für banking-import (Satz zu „weicht ab“) in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-t0na2.delta-banking-import.iter-1.json`; beide mit Exit 0 geprüft. Ganz nachgelesen: SplitSetzen passt, PapierEinordnen passt, EntryMergedIntoOtherObservedInYnab passt, CashExpenseAdded passt.

Kann: Startet die App auf einer anderen Seite als Übersicht oder Kassenbuch, fehlen die Hinweise in der Seitenleiste wie bisher, bis eine der beiden offen war.
