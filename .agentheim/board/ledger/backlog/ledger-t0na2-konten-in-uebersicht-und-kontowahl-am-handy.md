---
id: ledger-t0na2
title: "Konten in Übersicht und Kontowahl am Handy: Summe passt nicht zur Liste, Hinweise fehlen"
status: backlog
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
