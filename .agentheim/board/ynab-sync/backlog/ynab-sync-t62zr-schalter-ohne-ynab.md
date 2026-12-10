---
id: ynab-sync-t62zr
title: "Schalter „ohne YNAB“: eine Einstellung, alle YNAB-Stellen hören darauf, letzter Vollabruf, danach stehen Spiegel, Referenz und Übernahme still (Etappe 4 Punkt 7)"
status: backlog
type: feature
context: ynab-sync
created: 2026-12-10
completed:
depends_on: [budgeting-mz7gg, banking-import-m7b3z]
blocks: [ynab-sync-hvgyk]
tags: [etappe-4, ohne-ynab, schalter]
related_adrs: [0106, 0112]
related_research: []
prior_art: []
---

## Why
Etappe 4 Punkt 7. YNAB ist ab dem 2. Februar 2027 nicht mehr nutzbar. Heute gibt es keinen Schalter, und den Token
kann man in der Oberfläche nicht leeren (Settings/State.fs um 396). `YnabTarget.decide` gilt nur für die Schreibwege
des Kassenbuchs, der Kategorien und Bobs; Spiegel, Budget-Seite, Import, `entryPushWith` und `getBudgets` lesen Token
und Budget selbst und behandeln einen leeren Wert als gesetzt.

Roman (2026-12-10): umschalten, sobald alles gebaut ist; **kein Rückweg** in BB (YNAB bleibt bis zum 1. Februar nur
Nachschlagewerk, BB holt nichts nach). Sichtbare YNAB-Texte verschwinden mit dem Schalter (`ynab-sync-hvgyk`), der Code
wird danach ausgebaut (Zeile im Fahrplan).

## What
- Eine Einstellung „ohne YNAB“ mit Zeitpunkt, einmalig gesetzt. `YnabTarget` entscheidet daran (ohne YNAB: kein Ziel).
- Jede Stelle, die heute Token und Budget roh liest (Spiegel `mirrorYnabBudget`, `budgetApiWith`/`ynabSettingsWith`,
  `loadYnabTransactionsOfAccount`, `importTargetOfAccountWith`, `entryPushWith`, `getBudgets`, `testYnabConnection`),
  läuft über die eine Entscheidung.
- Vor dem Umschalten ein letzter Vollabruf des Spiegels; danach lösen weder Client (Öffnen des Kassenbuchs, PWA im
  Vordergrund) noch Push noch Bob einen Spiegel aus. `TakeoverWorker` und `ReferenceWorker` stehen still, ohne Log je
  15 min.
- Bob und der Abruf nehmen ihr Zielkonto aus `ledger_accounts` statt als YNAB-Konto-Id (`ynab_quickadd_account_id`,
  `ynab_default_account_id`).
- Der Client lädt die Kategorien für Regeln und Kassenbuch-Filter auch ohne YNAB-Budget (Client/State.fs um 529, 766,
  845, 910).

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Der Spiegel-Fall aus Etappe 4 Punkt 7 (BB-eigene Kategorien würden als in YNAB gelöscht markiert,
`CategoryList.rowsAfterFetch`) tritt ohne Rückweg nicht ein: mit aktivem Ziel geht jede neue Kategorie nach YNAB,
nach dem Schalter läuft kein Spiegel mehr. Beim Verfeinern bestätigen, dann keine eigene Task.
Export aus YNAB (ohne Targets und Notizen) macht Roman vor dem 2. Februar von Hand.
Wo der Schalter in den Einstellungen steht und ob er eine Bestätigung braucht, klärt die Verfeinerung.
