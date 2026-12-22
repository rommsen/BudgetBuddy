---
id: ledger-k4d2r
title: "„Alle im Budget“: Liste und Monatssummen nur aus Konten im Budget"
status: backlog
type: feature
context: ledger
created: 2026-12-21
completed:
depends_on: [ledger-qj7tk, ledger-hhgab]
blocks: []
tags: [kassenbuch, depot]
related_adrs: [0117]
related_research: []
prior_art: [ledger-qj7tk]
---

## Why
Seit ledger-qj7tk heißt die Gesamtsicht „Alle im Budget“, und ihr Stand summiert nur die Konten im Budget. Die
Buchungsliste, die Trefferzahl und die Kacheln „Eingänge/Ausgaben im <Monat>“ dieser Sicht kommen aber weiter aus allen
Konten (`AccountId = None`), auch aus dem Direkt-Depot außerhalb des Budgets. Name und Inhalt passen nicht zusammen.

## What
Entscheidung Roman 2026-12-21: „Alle im Budget“ listet und summiert nur Buchungen auf Konten im Budget. Konten
außerhalb erreicht Roman einzeln unter „Vermögen“ in der Seitenleiste. Eine eigene Sicht „Alle Konten“ gibt es nicht.

Die Seitenanfrage (`LedgerEntryPageQuery`) und die Monatsanfrage (`LedgerMonthFlowQuery`) bekommen einen
ausdrücklichen Umfang „nur im Budget“. Ein fehlendes Konto bedeutet nicht still „nur im Budget“: Übersicht
(`src/Client/Components/Overview/State.fs`) und Reports (`src/Client/Components/Reports/State.fs`) fragen ebenfalls
ohne Konto ab und behalten ihr Verhalten. Ein alter Client ohne das Feld (Null) gilt als „alle Konten“ wie heute (Muster
`AmountDirection.orDefault`). Der Filter gilt in `entryFilterOfPageQuery`, also gleich für Liste, Payee-Vorschläge und
die Auflösung einer Auswahl `AllExcept` im Stapel-Befehl (ledger-nhwrt): alle drei meinen dieselben Treffer.

Der Filter „Ohne Kategorie“ und seine Anzahl zählen heute auch Buchungen auf Konten außerhalb des Budgets
(`withoutCategoryClause` und `countWithoutCategoryEntries` in `src/Server/Ledger/Persistence.fs`, `rowMatchesFilters` im
Client). Seit ledger-hhgab zeigen diese Zeilen „außerhalb des Budgets“, jede Bewertung des Depots bliebe trotzdem ein
Treffer. Solche Buchungen sind kein offener Fall (ADR 0117), also nehmen Filter und Anzahl sie überall aus, auch am
einzelnen Konto außerhalb.

Nicht Teil dieser Task: Zähler und Warteschlange „zu prüfen“ (`NeedsReviewCount`, `getReviewQueue`) und die Übersicht.

## Acceptance criteria
- [ ] `LedgerEntryPageQuery` und `LedgerMonthFlowQuery` tragen den Umfang „nur Konten im Budget“; Null von einem alten
      Client gilt als alle Konten. Fable.Remoting-Fixtures in `scripts/*.test.mjs` im selben Schritt mitgezogen.
- [ ] Server: mit dem Umfang liefern `getLedgerEntriesPage` (Buchungen und Trefferzahl), `getLedgerPayeeSuggestions`
      und `getLedgerMonthFlow` nur Buchungen auf Konten im Budget; ein Konto ohne Zeile in `ledger_accounts` zählt wie
      eines im Budget (README **Konto**). Tests über die Persistenz mit einem Konto im Budget und einem außerhalb.
- [ ] Eine Auswahl `AllExcept` in „Alle im Budget“ löst im Stapel-Befehl nur Buchungen auf Konten im Budget auf; Test.
- [ ] Der Client setzt den Umfang in der Gesamtsicht „Alle im Budget“ für Liste, Nachladen, Payee-Vorschläge und die
      Kacheln „Eingänge/Ausgaben“; mit gewähltem Konto (auch außerhalb) gilt wie heute nur dieses Konto. Test der
      Anfrage im Client (reine Funktion).
- [ ] Der Filter „Ohne Kategorie“ und seine Anzahl enthalten keine Buchung auf einem Konto außerhalb des Budgets, auf dem
      Server und in `rowMatchesFilters` gleich; Regressionstest vor dem Fix rot. Buchungen im Budget bleiben Treffer.
- [ ] Übersicht und Reports schicken den Umfang nicht und zeigen dieselben Zahlen wie vorher (Ausnahme:
      „ohne Kategorie“ ohne Buchungen auf Konten außerhalb); bestehende Tests grün.
- [ ] README ledger: die Bullets zur Gesamtsicht und zum Monatsfluss beschreiben Liste, Trefferzahl und Summen nur aus
      Konten im Budget.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Folgt ledger-hhgab, weil beide `View.fs`, `State.fs` und die README ledger ändern. Unbewertete oder neue Buchungen
außerhalb (Bewertungen des Depots) bleiben über das Konto unter „Vermögen“ sichtbar.
