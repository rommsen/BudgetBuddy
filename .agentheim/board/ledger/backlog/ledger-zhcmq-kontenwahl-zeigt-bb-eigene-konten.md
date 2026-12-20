---
id: ledger-zhcmq
title: "Kontenwahl für Überträge zeigt offene BB-eigene Konten im Budget: die Sicht „Übertragsziele“ nimmt sie hinter den gespiegelten Konten nach Name auf, sichtbar in Detail-Picker, Split-Editor und „Neue Buchung“"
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
Damit `ledger-tfcyr` (Glattziehen) den Übertrag vom Extra-Konto ins Geldmarkt-ETF-Konto über die Oberfläche buchen
kann (ADR 0118 Punkt 8).

## What
Schritt 4 von 4 aus ADR 0118. Die Sicht „Übertragsziele“ entsteht mit `ledger-pjqs6`, `ledger-fb961` hängt
Detail-Picker und „Neue Buchung“ daran und lässt `BbOwned` als Ziel zu. Hier kommen die BB-eigenen Konten in die Sicht.
- Die Sicht „Übertragsziele“ liefert zusätzlich die offenen `BbOwned`-Konten im Budget, hinter den gespiegelten, nach
  Name sortiert. Die gespiegelten behalten ihre Reihenfolge (eingefrorene `ynab_position`, Konten ohne Stelle nach
  Name).
- Zeilen weiter als „→ Name“ im Abschnitt „Übertrag auf Konto“, in Detail-Picker, Split-Editor und „Neue Buchung“.
- Keine Skizze: die Liste bleibt flach, Abschnitt und Zeilenform gleich, es kommen nur Zeilen mit vorhandener
  Darstellung hinten dazu (Orchestrator 2026-12-19).
- Konten außerhalb des Budgets gehören nicht hierher (Übertrag mit Kategorie, Roman 2026-12-19: später entscheiden,
  offene Frage in `ledger-zjh7n`).
- `getBudgetAccounts` bleibt unverändert für die ING-Kontenauswahl; sein Rückgabetyp `YnabAccount` bleibt als
  Namensrest (ADR 0119 Punkt 7).

## Acceptance criteria
- [ ] Ein offenes `BbOwned`-Konto im Budget steht in Detail-Picker, Split-Editor und „Neue Buchung“; geschlossene
      Konten und Konten außerhalb des Budgets fehlen (Client-Test unter .NET, ein Browser-Test `[flow:…]`).
- [ ] Reihenfolge der gespiegelten Konten unverändert, BB-eigene dahinter nach Name (Regressionstest der Sicht).
- [ ] Die Wahl eines `BbOwned`-Ziels in der UI erzeugt die Gegenbuchung dort.
- [ ] `getBudgetAccounts` liefert weiter keine BB-eigenen Konten (`settings-secrets.test.mjs` unverändert grün).
- [ ] Fixtures mitgezogen (`layout-states.mjs`, betroffene Ledger-Fixtures, die Sicht mit einem BB-eigenen Konto
      gemockt).
- [ ] Ein Punkt (a) in der Prüfliste (Handy 412 px und PC, Picker mit Depot-Konto). [human-eye]
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0118 (Übertragsziel ist die Kassenbuch-Konto-Id), ADR 0117, ADR 0119. Keine echten Daten in Code, Tests,
Fixtures oder Doku (Repo öffentlich). Zählung Produktion 2026-12-19: kein Übertragsziel ohne Konto im Zustand.

Verfeinert 2026-12-20 gegen `main` (728ae694): Rückbau-Notiz eingearbeitet. Nach Romans Entscheidung zu
`ledger-pjqs6` (2026-12-20) entsteht die Sicht dort; diese Task nimmt nur die BB-eigenen Konten auf.
