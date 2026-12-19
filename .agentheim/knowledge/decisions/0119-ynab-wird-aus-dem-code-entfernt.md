---
id: ADR-0119
title: YNAB wird aus dem Code entfernt; gespeicherte YNAB-Ereignisse und YNAB-Tabellen bleiben als Historie lesbar
scope: global
status: proposed
date: 2026-12-19
supersedes: [0014, 0018, 0021, 0090, 0091, 0112]
superseded_by: []
amends: [0006, 0012, 0016, 0019, 0056, 0065, 0072, 0084, 0088, 0093, 0101, 0106, 0107, 0110, 0111, 0113, 0118]
related_tasks: [ynab-sync-km6rx, banking-import-h71zn, ledger-cmd1j, budgeting-tehy1, ynab-sync-h9s8f, ledger-pjqs6, ledger-fb961, ledger-zhcmq]
related_adrs: [0013, 0066, 0068, 0106, 0112, 0114, 0118]
related_research: []
---
# ADR-0119: YNAB wird aus dem Code entfernt

Status `proposed`: Romans Grundsatzentscheidung steht (2026-12-19), offen sind die Fragen unten. Mit den Antworten
wird der Status `accepted`, und die abgelösten ADRs bekommen `superseded_by`.

## Context
- Seit dem 2026-12-14 ist der Schalter „Ohne YNAB weiter“ gesetzt (ADR 0112), ohne Rückweg. `YnabTarget.explain` gibt
  seitdem nie ein Ziel (`src/Server/YnabTarget.fs:49`); jeder Weg mit YNAB-Ziel ist in der Produktion tot, die Wege ohne
  Ziel laufen allein.
- Roman (2026-12-19): YNAB wird ausgebaut, bevor die nächsten Schritte von ADR 0118 kommen; er geht nicht zu YNAB zurück.
  Das Abo endet am 2027-02-01 (ADR 0106).
- Der tote Code ist groß (`YnabClient.fs` 2815 Zeilen, rund 980 YNAB-Stellen in `Ledger/CommandHandlers.fs`, viele
  Testfälle nur für den YNAB-Weg) und zwingt neue Tasks zu Zweigen „mit YNAB-Ziel“ und Übersetzungen an der YNAB-Grenze
  (ledger-pjqs6, ledger-fb961).
- Der Import baut auch ohne YNAB über YNAB-Code (`Ynab.prepareTransactions`, `BankImport.fs:393`): diese Teile ziehen um,
  sie werden nicht gelöscht.
- ADR 0013 Punkt 7: gespeicherte Ereignisse werden nicht umgeschrieben.

## Decision
1. Spiegel, Push, Rückschreibung, „Erneut senden“, „wartet auf YNAB“, Übernahme, YNAB-Referenz, Targets nach YNAB, der
   Schalter „ohne YNAB“ und der YNAB-Client werden entfernt. Die Wege ohne YNAB-Ziel sind die einzigen Wege; ihr
   Verhalten ändert sich nicht.
2. Ereignisse mit YNAB-Herkunft oder YNAB-Rückschreibung bleiben dekodier- und anwendbar und werden nie mehr geschrieben
   (Liste im README des jeweiligen Kontexts). Herkunft „YNAB-Spiegel“ und „Roman in YNAB“ bleibt in der Historie lesbar.
3. Tabellen und Spalten mit YNAB-Daten bleiben. Weiter gelesen werden der Budget-Stand bis zum Ankermonat, das
   Monatsfenster, der Anker und `ledger_accounts.ynab_account_id` (Abbildung für den Upcaster aus ADR 0118, Auflösung
   der Konto-Einstellungen). Was niemand mehr liest, bleibt ungenutzt stehen; gedroppt wird nichts.
4. Token und Budget-Id von YNAB werden aus den Einstellungen gelöscht, `without_ynab_since` nach dem Ausbau ebenfalls.
5. Bobs Vertrag bleibt: `pushed_to_ynab` ist immer `false`, `push_error` immer `null` (ADR 0066, ADR 0068 unverändert).
6. Die Sperren durch YNABs `Reconciled` bleiben (ADR 0114).
7. Typ- und Tabellennamen mit `Ynab` werden nicht umbenannt; das ist ein späterer, eigener Schritt.
8. Der Kontext `ynab-sync` ist stillgelegt.
9. Fünf Tasks, nacheinander: ynab-sync-km6rx (Einstellungen und Client), banking-import-h71zn (Import), ledger-cmd1j
   (Kassenbuch), budgeting-tehy1 (Budget), ynab-sync-h9s8f (Code löschen, Doku). ledger-pjqs6 und ledger-fb961 folgen
   danach, ohne Übersetzung an einer YNAB-Grenze.

## Offene Fragen (Roman)
- Alte Fehlschläge aus der Zeit vor dem 14.12. (`*_write_back_failure`, `push_failure_reason`, `pending_replacement`,
  `awaits_counterpart_link`, offene Budget-Rückschreibungen) und Lücken im Budget-Stand bis zum Ankermonat: vor
  ledger-cmd1j und budgeting-tehy1 lesend in der Produktion zählen oder ohne Zählung ausblenden.
- ADR 0106 Punkt 5 (am 1. Februar beobachten, letzter voller Spiegel-Lauf): streichen. Vorschlag des Conductors, weil
  YNAB seit dem 14.12. keine Buchungen mehr bekommt.
- Notizen aus YNAB (Kategorien, Konten, Monate): Sicherung von Hand bis zum 1. Februar oder einmaliges Skript außerhalb
  des Repos vor ynab-sync-h9s8f.

## Consequences
### Positive
- Neue Fähigkeiten brauchen keinen Zweig „mit YNAB-Ziel“ mehr; ledger-pjqs6 und ledger-fb961 verlieren die Übersetzung
  an der YNAB-Grenze (ADR 0118 Punkt 1 und 7 werden einfacher).
- Kein Secret von YNAB liegt mehr in der Datenbank; zwei leere Hintergrunddienste und ein Rücktest bei jedem Start
  entfallen.
### Negative
- Kein Weg mehr, Daten per API aus YNAB zu holen. Was BB bis zum 14.12. nicht gespiegelt hat, bleibt draußen.
- Namen wie `YnabCategoryId` und `ynab_month_snapshot` bleiben vorerst und bezeichnen BB-Daten.
- Fünf Tasks fassen `Api.fs`, `Ledger/CommandHandlers.fs` und viele Fixtures an; sie laufen nacheinander.

## Alternatives considered
- Den Code bis zum 2. Februar stehen lassen: kostet jede Task bis dahin Zweige, die nie laufen.
- Spalten und Tabellen droppen: braucht eine Migration mit Backup und bringt nichts; der Stand bis zum Anker wird gelesen.
- Gleichzeitig umbenennen: fasst jeden Vertrag und jede Fixture an, ohne fachlichen Gewinn.

## References
- Bestandsaufnahme des Orchestrators vom 2026-12-19 (Fundstellen in den fünf Tasks).
