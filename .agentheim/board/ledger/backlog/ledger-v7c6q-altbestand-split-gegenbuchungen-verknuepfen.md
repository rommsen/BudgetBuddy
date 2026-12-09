---
id: ledger-v7c6q
title: "Altbestand der Split-Gegenbuchungen einmal verknüpfen, solange der Spiegel läuft, damit alte Splits mit Übertragszeile nach dem Schalter änderbar bleiben"
status: backlog
type: feature
context: ledger
created: 2026-12-09
completed:
depends_on: []
blocks: []
tags: [etappe-4, uebertrag, gegenbuchung, split, altbestand, spiegel, server]
related_adrs: ["0113", "0112"]
related_research: []
prior_art: []
---

## Why
Beim Verfeinern von ledger-s2f8v (Übertragszeilen im Split ohne YNAB-Ziel) zeigte die Dev-Datenbank (Stand 2026-11-08):
von 198 Splits mit Übertragszeile ist bei 1 die Gegenbuchung verknüpft (`SplitTransferCounterparts`). Bei 197 steht eine
passende Gegenbuchung im Kassenbuch, BB kennt sie aber nicht als Gegenbuchung. Ohne YNAB-Ziel lehnen Split ändern,
Löschen, Verwerfen und Wiederherstellen an solchen Splits ab (ledger-s2f8v). Roman hat am 2026-12-09 entschieden: den
Altbestand einmal verknüpfen, solange der Spiegel noch läuft, damit alte Splits sich danach wie neue verhalten.

## What
- Für jede Buchung mit Übertragszeile im Split, deren Gegenbuchung BB nicht kennt, die Verknüpfung über den vorhandenen
  Weg herstellen (`linkSplitTransferCounterparts` in `src/Server/Ledger/CommandHandlers.fs`, heute Nachlauf des Spiegels
  bei der Beobachtung einer Buchung).
- Läuft mit YNAB-Ziel, vor dem Schalter „ohne YNAB“ (Etappe 4 Punkt 7).

## Acceptance criteria
- [ ] Noch zu schärfen beim Verfeinern: Auslöser (einmaliger Lauf beim Start, Befehl oder Teil eines Spiegel-Laufs),
      Umgang mit Splits, deren Gegenbuchung in YNAB nicht mehr existiert, Ergebnis als Zahl je Lauf.

## Notes
- Braucht Verfeinern: wie `linkSplitTransferCounterparts` die Gegenbuchung findet (YNAB-Subtransaction mit
  `transfer_transaction_id`) und ob ein Lauf über alle Alt-Splits YNAB-Aufrufe in einer Menge braucht, die das Rate Limit
  berührt.
- Nebenbefund aus ledger-s2f8v: `ledger_entry_split_transfers` hat den Primärschlüssel `(entry_id, transfer_account_id)`;
  zwei Übertragszeilen auf dasselbe Konto (9 Fälle in den Dev-Daten) ergeben dort nur eine Zeile. Nicht als Quelle für die
  Zuordnung nehmen.
- Möglicherweise verwandt: die 200 € im Ketten-Rücktest (Übertrag vom 09.11. auf „Bar“, dessen Gegenbuchung ein Split ist).
