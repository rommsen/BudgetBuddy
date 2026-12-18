---
id: ledger-r1w23
title: "Budget-Achse am Konto (im Budget oder außerhalb) und Kontoart Wertpapierkonto ohne „mit Budget-Geld“"
status: done
type: feature
context: ledger
created: 2026-12-18
completed:
depends_on: []
blocks: []
tags: [kassenbuch, konto, budget-achse, backend]
related_adrs: [0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Das Konto „Direkt-Depot“ liegt außerhalb des Budgets. Heute ist `OnBudget = true` fest verdrahtet (ADR 0117 Punkt 1).

## What
Feld „im Budget“ am Konto (Zustand); alle bestehenden Konten bleiben im Budget. Die Kontoart heißt `SecuritiesAccount` ohne „mit Budget-Geld“. Lesesichten tragen die Achse.

## Acceptance criteria
- [ ] Die Migration setzt alle bestehenden Konten auf „im Budget“.
- [ ] Kontostände und Bankvergleich sind unverändert (Regressionstest).
- [ ] Ein Konto außerhalb des Budgets erscheint in `getMonthlyActivityByCategory` nicht.
- [ ] Fixtures in `scripts/*.test.mjs` im selben Schritt mitgezogen, falls ein Record aus `src/Shared/` ein Pflichtfeld bekommt.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).

## Verifier note (iteration 1)
**REASONS:**
- Prüfung 5 (README-Abgleich): Die Ausnahme `--keep "wealth"` beruht auf einem falschen Grund. ADR 0117 (accepted) hat `wealth` schon gestrichen (Entscheidung Punkt 1: „Der Seed `wealth` entfällt“, verworfene Alternativen: „Eigener Context `wealth`“). Nach dem Delta widerspricht sich die ledger-README: der neue Konto-Bullet sagt „Depots als Vermögen werden dann Wertpapierkonten außerhalb des Budgets im Kassenbuch“, Zeile 465 sagt weiter „**Upstream of (künftig):** `wealth`, Reports, `budgeting`“. Ohne `--keep` endet `npm run check:readme-delta -- --bc ledger --delta <delta> --hand <outcome>` mit Exit 1 (Prüfung 7).
- Alles andere geprüft und in Ordnung: `./verify.sh` VERIFY: PASS (dotnet 7744, node 542), Kriterien abgedeckt, Fixtures vollständig, Dapper und Migration in Ordnung, Spiegel behält die Achse, kein `.agentheim/`-Pfad im Diff. ledger-k4v9p rechtfertigt ein eigenes Ticket (verfälscht Geld, sobald ein Konto außerhalb existiert).

**SUGGESTED_FIX:** `--keep "wealth"` streichen und im OUTCOME ein zweites Handänderungs-Paar ergänzen: ALT die Zeile „**Upstream of (künftig):** `wealth`, Reports, `budgeting`. An `budgeting` liefert …“ (genau wie in der README), NEU dieselbe Zeile ohne `wealth`, mit Verweis auf ADR 0117 Punkt 1. Danach muss `check:readme-delta` ohne `--keep` mit Exit 0 enden. Nur der RESULT-Block ändert sich; nach CLAUDE.md gilt das VERIFY: PASS weiter, wenn `git diff --quiet 07f7ac5c HEAD` mit Exit 0 endet. Den Seed `wealth` in der context-map zieht der Conductor außerhalb dieser Task nach (ledger-d3p7v).

**ITERATION_HINT:** likely-fixable

## Outcome

Das Konto im Kassenbuch hat jetzt eine Budget-Achse (ADR 0117 Punkt 1). Sie ist Zustand, kein Ereignis (ADR 0083).

- Domäne: `type BudgetAxis = InBudget | OutsideBudget` und das Feld `BudgetAxis` an `LedgerAccount` in `src/Server/Ledger/Domain.fs`. Der Kommentar an `AccountKind` sagt jetzt: Bankkonto, Bar, Wertpapierkonto, keine Art „mit Budget-Geld“. Der Name `SecuritiesAccount` war schon richtig, an Persistenz und Sicht hat sich dabei nichts geändert. Der Spiegel (`CommandHandlers.fs`) legt neue Konten mit `InBudget` an.
- Persistenz (`src/Server/Ledger/Persistence.fs`): Spalte `on_budget INTEGER NOT NULL DEFAULT 1` in `ledger_accounts`. Bei bestehenden Tabellen kommt sie per `ALTER TABLE` dazu, der Standardwert 1 setzt jedes bestehende Konto auf „im Budget“. `saveMirroredAccount` schreibt die Spalte, `rowToAccount` liest sie.
- Lesesichten: `Shared.Domain.LedgerAccountView` hat ein neues Pflichtfeld `OnBudget: bool`, gefüllt in `ReadModel.toAccountView`. `ReadModel.budgetAccountsOf` (`getBudgetAccounts`) nimmt `OnBudget` jetzt aus der Achse, vorher stand dort fest `true`. `transferAccountsOf` (Übertragsziele) bleibt bei `OnBudget = true`, weil die Arbeit an den Übertragszielen bei ledger-fb961 und budgeting-wbvzn liegt.
- `getMonthlyActivityByCategory` (`src/Server/Ledger/QueryHandlers.fs`) lädt die Konten und lässt Buchungen auf Konten mit `OutsideBudget` weg. Ein Konto ohne Zeile in `ledger_accounts` zählt weiter mit.
- Tests: `src/Tests/LedgerBudgetAxisTests.fs`, 6 Fälle: Migration einer alten Tabelle, Rundlauf beider Achsen, Regression für Kontostand und Bankvergleich (außerhalb gleich wie im Budget), Aktivität je Kategorie ohne das Konto außerhalb (vor dem Fix rot mit -534 statt -34), Kontosicht und Kontenwahl tragen die Achse. Die 79 bestehenden `LedgerAccount`-Konstruktionen und 18 `LedgerAccountView`-Konstruktionen in den Tests sind mechanisch um `BudgetAxis = InBudget` bzw. `OnBudget = true` ergänzt.
- Fixtures: `OnBudget: true` steht jetzt an allen `LedgerAccountView`-Fixtures in `scripts/layout-states.mjs`, `scripts/ledger-capture-fixture.mjs`, `scripts/ledger-filter-bar.mjs` und `scripts/ledger-status-column.mjs`.
- Ein Konto außerhalb des Budgets legt in der Produktion noch niemand an. Das kommt erst mit ledger-zjh7n.
- Gate: `./verify.sh` endet mit `VERIFY: PASS` (dotnet 7744 grün, node 542 grün).
- README-Delta-Gate: `npm run check:readme-delta -- --bc ledger --delta <delta> --hand <outcome>` endet ohne `--keep` mit Exit 0 (2 Handänderungen angewendet). „Ganz nachlesen“ nennt keine Einträge. Iteration 2 nach dem Verifier-Hinweis: ADR 0117 Punkt 1 hat den Context `wealth` schon gestrichen, deshalb nimmt die zweite Handänderung ihn aus „Upstream of (künftig)“. Code, Tests und Fixtures sind gegenüber Iteration 1 unverändert (`git diff --quiet 07f7ac5c HEAD` endet mit Exit 0, Worktree sauber), das `VERIFY: PASS` aus Iteration 1 gilt weiter.
- Hinweis zum Merge mit ledger-fb961: Legen dessen neue Tests `LedgerAccount`-Records an, fehlt dort nach dem Merge das Feld `BudgetAxis = InBudget`. Das ist ein Compile-Fehler ohne Textkonflikt.

Handänderungen:
- ALT: Jedes Konto gilt als Budget-Konto (`OnBudget` wahr, ADR 0107 Nachtrag Punkt 2), ein BB-eigenes Konto fehlt (es hat keine YNAB-Konto-Id).
  NEU: `OnBudget` kommt seit ledger-r1w23 aus der Budget-Achse des Kontos (ADR 0117 Punkt 1); weil der Spiegel jedes Konto im Budget anlegt, ist es heute für jedes Konto wahr. Ein BB-eigenes Konto fehlt (es hat keine YNAB-Konto-Id). Die Übertragsziele (`loadTransferAccounts`, `transferAccountsOf`) setzen `OnBudget` weiter fest auf wahr.
- ALT: **Upstream of (künftig):** `wealth`, Reports, `budgeting`. An `budgeting` liefert das Kassenbuch schon heute `getCategoryMonthEntries` (Buchungen und Split-Anteile einer Kategorie im Monat, budgeting-m1bce).
  NEU: **Upstream of (künftig):** Reports, `budgeting` (ohne eigenen Context für Vermögen: Depots als Vermögen werden Wertpapierkonten außerhalb des Budgets im Kassenbuch, ADR 0117 Punkt 1). An `budgeting` liefert das Kassenbuch schon heute `getCategoryMonthEntries` (Buchungen und Split-Anteile einer Kategorie im Monat, budgeting-m1bce).