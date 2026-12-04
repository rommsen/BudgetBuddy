---
id: ledger-w3n8d
title: Kassenbuch liefert je Monat die Summe unkategorisierter Buchungen und je Monatsende die Summe aller Kontosalden
status: done
type: feature
context: ledger
created: 2026-12-04
completed:
depends_on: []
blocks: [budgeting-f9m2x, budgeting-j5v7a]
tags: [etappe-4, ohne-ynab, konten, kontrollsumme]
related_adrs: [0016, 0106, 0107]
related_research: []
prior_art: []
---

## Why
Etappe 4 Punkt 1 (ADR 0106): BB rechnet Vortrag und Zu verteilen selbst, bevor YNAB am 2. Februar 2027 endet. Zu
verteilen braucht die unkategorisierten Buchungen eines Monats: Roman kategorisiert manche Buchung erst im
Folgemonat, und die Monatsüberträge müssen trotzdem stimmen (Roman, 2026-12-04). Die Kontrollsumme (ADR 0107
Punkt 2) braucht die Summe der Kontosalden zum Monatsende. Beides liefert das Kassenbuch heute nicht.

## What
Zwei neue Abfragen im Kassenbuch, je eine Abfrage für alle angefragten Monate (kein N+1):

1. je Monat die Netto-Summe unkategorisierter Buchungen und unkategorisierter Split-Zeilen, ohne Überträge und ohne
   in YNAB gelöschte Buchungen,
2. je Monatsende die Summe der Salden aller Konten.

In Romans Budget liegt jedes Konto im Budget (Roman, 2026-12-04). Die Abfragen unterscheiden deshalb nicht zwischen
Budget- und Tracking-Konten, eine Spalte `on_budget` gibt es nicht.

## Acceptance criteria
- [ ] GIVEN eine unkategorisierte Buchung von −10 und ein Übertrag zwischen zwei Konten im selben Monat, WHEN die
      Summe gelesen wird, THEN ist sie −10 (Abfrage-Test, In-Memory-SQLite).
- [ ] Ein Split mit einer `Uncategorized`-Zeile zählt mit ihrem Anteil. Eine in YNAB gelöschte Buchung zählt nicht.
- [ ] GIVEN eine unkategorisierte Buchung im Oktober, WHEN sie im November eine Kategorie bekommt, THEN ist die
      unkategorisierte Summe des Oktobers danach 0 und die Aktivität der Kategorie im Oktober
      (`getMonthlyActivityByCategory`) um den Betrag verändert.
- [ ] Ein Monat ohne unkategorisierte Buchung liefert 0 und fehlt nicht.
- [ ] Der Saldo zum Monatsende zählt Buchungen bis einschließlich des letzten Tags, keine späteren.
- [ ] Je Abfrage ein SQL-Aufruf für alle angefragten Monate (Test prüft die Anzahl oder den Zugriffsplan).
- [ ] Alle Zahlen, Namen und Konten in Tests sind erfunden.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
- Deploy-Ziel 12.12.2026, zusammen mit budgeting-r6c4t (Kette und Ein-Schritt-Rücktest).
- Die Abfragen haben in dieser Task noch keinen Aufrufer in der Produktion. Angeschlossen werden sie mit
  budgeting-f9m2x (Ketten-Rücktest und Kontrollsumme) und budgeting-j5v7a (Anker). Das README-Delta sagt das
  ausdrücklich.
- Kommt je ein Konto außerhalb des Budgets dazu, braucht das Kassenbuch die Eigenschaft dann (Nachtrag ADR 0107).
  Der Dateiname der Task trägt noch den ersten Zuschnitt.
- Roman hat den Schnitt am 2026-12-04 bestätigt.

## Outcome

Zwei Monatsabfragen im Kassenbuch, beide noch ohne Aufrufer in der Produktion (Anschluss mit budgeting-f9m2x und budgeting-j5v7a):

- `Ledger.QueryHandlers.getUncategorizedByMonth` (über `getUncategorizedByMonthWith`): je angefragtem Monat (Schlüssel Monatserster, aufsteigend, fehlender Monat mit 0) die Netto-Summe der unkategorisierten Anteile. Den Anteil einer Buchung bestimmt die reine Funktion `Ledger.Domain.uncategorizedShare`: ohne Split die ganze Buchung, wenn sie weder Kategorie noch Übertrag hat (`category_id`, `transfer_account_id`, `transfer_entry_id` leer), mit Split die Summe der `Uncategorized`-Zeilen. Geladen wird in einer SQL-Abfrage `Ledger.Persistence.loadUncategorizedCandidates` vom ersten Tag des ersten bis zum letzten Tag des letzten Monats (ohne gelöschte, Kandidaten ohne Kategorie und Übertrag oder mit Split; das Split-JSON liest SQL nach ADR 0013 Punkt 8 nicht).
- `Ledger.QueryHandlers.getAccountBalancesAtMonthEnds` (über `getAccountBalancesAtMonthEndsWith`): je Monat die Summe aller nicht gelöschten Buchungen aller Konten bis einschließlich des letzten Tags. Eine SQL-Abfrage `Ledger.Persistence.loadDatedAmountsUntil` (Tag und Betrag bis zum letzten Tag des letzten Monats), summiert in F# (`balancesAtMonthEnds`, ADR 0017: kein SQL-`SUM`). Keine Spalte `on_budget` (ADR 0107, Nachtrag).

Merkmal der Daten (Dev-Datenbank, nur Zählung): YNAB-Buchungen ohne Kategorie kommen mit leerer `category_id`, keine mit Kategoriename „Uncategorized“; Split-Elternbuchungen tragen die Kategorie „Split“, zählen deshalb nur über ihre Zeilen.

Tests: `src/Tests/LedgerMonthSumsTests.fs` (In-Memory-SQLite, Jahre 2043/2044 nur für diese Liste, alle Werte erfunden): unkategorisiert −10 neben Übertrag ergibt −10 und leerer Monat 0; Split-Zeile mit Anteil, gelöschte Buchung fehlt, Erstattung mindert; im November kategorisierte Oktober-Buchung: Unkategorisiertes Oktober danach 0 und `getMonthlyActivityByCategory` Oktober −25; Saldo zählt 31.1. und 29.2., nicht 1.3. und nicht gelöschte (geprüft über Monatsdifferenzen, da die geteilte DB Buchungen anderer Tests enthält); je Abfrage genau ein Ladeaufruf über alle Monate, ohne Monat kein Ladeaufruf. Live-Ports: `getUncategorizedByMonth` und `getAccountBalancesAtMonthEnds` sind die einzigen Anschlussstellen, beide durch die SQLite-Tests per Verhalten belegt.

`./verify.sh`: VERIFY: PASS (dotnet 6090 grün, node 434 grün). README-Delta mit `npm run check:readme-delta -- --bc ledger` geprüft, Exit 0, „Ganz nachlesen: keine Einträge“.
