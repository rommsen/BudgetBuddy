---
id: ledger-zhcmq
title: "Kontenwahl für Überträge zeigt offene BB-eigene Konten im Budget: neue Lesesicht aus den Kassenbuch-Konten für Detail-Picker, Split-Editor und Neue Buchung, gespiegelte Konten in unveränderter Reihenfolge"
status: backlog
type: feature
context: ledger
created: 2026-12-19
completed:
depends_on: [ledger-fb961, design-system-001-styleguide]
blocks: []
tags: [kassenbuch, uebertrag, kontenwahl, frontend]
related_adrs: [0119, 0118, 0117, 0013, 0113]
related_research: []
prior_art: [ledger-fb961, ledger-r1w23]
---

## Why
Damit `ledger-tfcyr` (Glattziehen) den Übertrag vom Extra-Konto ins Geldmarkt-ETF-Konto über die Oberfläche buchen kann (ADR 0118 Punkt 8).

## What
- Neue Abfrage „Übertragsziele“ aus `ledger_accounts`, gefiltert auf offen und im Budget. `getBudgetAccounts` bleibt für die ING-Kontenauswahl.
- BB-eigene Konten stehen hinter den gespiegelten, nach Name sortiert; Zeilen weiter als „→ Name“ im Abschnitt „Übertrag auf Konto“.
- Keine Skizze: die Liste bleibt flach, Abschnitt und Zeilenform gleich, es kommen nur Zeilen mit vorhandener Darstellung hinten dazu (Orchestrator 2026-12-19).
- Konten außerhalb des Budgets gehören nicht hierher (Übertrag mit Kategorie, Roman 2026-12-19: später entscheiden, offene Frage in `ledger-zjh7n`).

## Acceptance criteria
- [ ] Ein offenes `BbOwned`-Konto im Budget steht in Detail-Picker, Split-Editor und „Neue Buchung“; geschlossene Konten und Konten außerhalb des Budgets fehlen (Client-Test unter .NET, ein Browser-Test `[flow:…]`).
- [ ] Reihenfolge der gespiegelten Konten unverändert (Regressionstest).
- [ ] Die Wahl eines `BbOwned`-Ziels in der UI erzeugt die Gegenbuchung dort.
- [ ] Fixtures mitgezogen (`layout-states.mjs`, betroffene Ledger-Fixtures, neuer Remoting-Endpunkt gemockt).
- [ ] Ein Punkt (a) in der Prüfliste (Handy 412 px und PC, Picker mit Depot-Konto). [human-eye]
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0118 (Übertragsziel ist die Kassenbuch-Konto-Id), ADR 0117. Keine echten Daten in Code, Tests, Fixtures oder Doku (Repo öffentlich). Zählung Produktion 2026-12-19: kein Übertragsziel ohne Konto im Zustand.

### Nach dem YNAB-Rückbau (ADR 0119)
„Reihenfolge der gespiegelten Konten unverändert“ heißt dann: eingefrorene `ynab_position`, BB-eigene Konten dahinter nach Name. Der Rückgabetyp `YnabAccount` von `getBudgetAccounts` bleibt als Namensrest (ADR 0119 Punkt 7).
