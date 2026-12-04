---
id: ledger-w3n8d
title: Kassenbuch merkt je Konto, ob es ein Budget-Konto ist, und liefert je Monat die unkategorisierte Summe und die Salden der Budget-Konten
status: backlog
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
Etappe 4 Punkt 1 (ADR 0106): BB rechnet Vortrag und Zu verteilen selbst, bevor YNAB am 2. Februar 2027 endet. Die
Kontrollsumme (ADR 0107 Punkt 2) braucht die Salden der Budget-Konten, und Zu verteilen braucht die unkategorisierten
Buchungen. Ob ein Konto ein Budget-Konto ist, kennt BB heute nur live aus YNAB (`YnabAccount.OnBudget`), die Tabelle
`ledger_accounts` hält es nicht. Nach dem Termin ist es ein Stammdatum von BB.

## What
- Spalte `on_budget INTEGER` (nullable) in `ledger_accounts`, wiederholbar über die Schema-Initialisierung.
- Der Spiegel setzt sie, wo er die Konten nachzieht. Weil das Delta nur geänderte Konten liefert, liest der Spiegel
  die Konten einmal ganz, solange ein gespiegeltes Konto keinen Wert trägt.
- Lesen ohne stillen Standardwert: unbekannt bleibt unbekannt.
- Zwei neue Abfragen im Kassenbuch, je eine Abfrage für alle angefragten Monate (kein N+1):
  1. je Monat die Netto-Summe unkategorisierter Buchungen und Split-Zeilen auf Budget-Konten, ohne Überträge zwischen
     zwei Budget-Konten und ohne in YNAB gelöschte Buchungen,
  2. je Monatsende die Summe der Salden aller Budget-Konten.

## Acceptance criteria
- [ ] GIVEN ein gespiegeltes Konto mit `on_budget` falsch und eines mit wahr, WHEN der Spiegel läuft, THEN steht die
      Spalte entsprechend (Handler-Test, In-Memory-SQLite, Port statt YNAB).
- [ ] GIVEN bestehende gespiegelte Konten ohne Wert und ein Konten-Delta ohne Einträge, WHEN der Spiegel läuft, THEN
      tragen danach alle gespiegelten Konten einen Wert. Tragen alle einen Wert, liest der Spiegel die Konten nicht
      zusätzlich ganz (Test zählt die Aufrufe).
- [ ] GIVEN ein Konto ohne Wert in `on_budget`, WHEN die Salden gelesen werden, THEN ist das Ergebnis „unbekannt“ mit
      der Konto-Id, und das Konto wird nie mitgezählt.
- [ ] GIVEN eine unkategorisierte Buchung von −10 auf einem Budget-Konto, ein Übertrag zwischen zwei Budget-Konten und
      eine unkategorisierte Buchung auf einem Tracking-Konto im selben Monat, WHEN die Summe gelesen wird, THEN ist
      sie −10.
- [ ] Ein Split mit einer `Uncategorized`-Zeile zählt mit ihrem Anteil. Eine in YNAB gelöschte Buchung zählt nicht.
- [ ] Der Saldo zum Monatsende zählt Buchungen bis einschließlich des letzten Tags, keine späteren.
- [ ] Das Schema läuft zweimal auf derselben Datenbank ohne Fehler.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
- Deploy-Ziel 12.12.2026, zusammen mit budgeting-r6c4t (Kette und Ein-Schritt-Rücktest).
- Wechselt ein Konto im Lauf der Zeit zwischen Budget und Tracking, bildet diese Stufe das nicht ab (ADR 0107
  Punkt 2).
- Heute liest `Ledger.QueryHandlers` die Tracking-Konten live aus YNAB (`on_budget` falsch). Diese Aufrufer bleiben
  in dieser Task unberührt, sie ziehen mit Etappe 4 Punkt 2 (Stammdaten in BB) um.
- Das Repo ist öffentlich: alle Zahlen, Namen und Konten in Tests erfunden.
- Die Task wartet im Backlog auf Romans Blick auf den Schnitt (ADR 0107).
