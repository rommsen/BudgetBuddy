---
id: banking-import-qyasr
title: "Netz „Bei der ING geändert?“: eine neue ING-Buchung mit Tag und Betrag einer verschwundenen wartet als unsicheres Duplikat, jeder Abruf zählt verschwundene Schlüssel"
status: doing
type: feature
context: banking-import
created: 2026-11-22
completed:
depends_on: [banking-import-pf5n2]
blocks: []
tags: [fints, ing, money, duplicates, server]
related_adrs: [0102, 0093]
related_research: []
prior_art: [banking-import-d0fey]
---

## Why
Teil von banking-import-r28hx (ING per FinTS). ADR 0102 Punkt 4: Ändert die ING Text, Gegenseite oder Valuta einer schon
gebuchten Buchung, entsteht ein neuer Schlüssel und BB hielte sie für neu. Das YNAB-Netz fängt die erste Fassung meist;
dieses Netz prüft zusätzlich gegen das Kassenbuch, rein und ohne YNAB. Die Zahl der verschwundenen Schlüssel zeigt, ob die
ING Texte ändert. Weil YNABs ING-Verbindung ohne Probezeit wegfällt, ist dieses Netz das einzige Signal dafür.

## What
- Reine Funktion (in `src/Server/Ing/IngImport.fs` oder eigener reiner Datei):
  `changedAtIng (checkDays: DateRange) (booked: IngBookedEntry list) (fetchedKeys: Set<string>) (fresh: SyncTransaction list)
  : { Holds: Map<TransactionId, EntryHeldAsPossibleDuplicatePayload>; VanishedKeys: int }`.
- Lesesicht `IngBookedEntry = { EntryId; ImportId; BookingDate; Amount; Payee; YnabTransactionId: string option }`: die
  ING-Buchungen eines Kassenbuch-Kontos im Fenster, Buchungstag und Betrag aus `EntryImportedFromIng` (nicht aus dem heutigen
  Stand, Roman oder YNAB können sie geändert haben). Eine Abfrage je Konto, kein N+1.
- Prüfbereich: Tage ab `max(Stichtag, ältester Tag des Fensters + 1)` bis heute.
- Verschwunden ist ein Schlüssel einer Buchung im Prüfbereich, der im Abruf fehlt; gezählt werden alle, auch gelöschte,
  verworfene und wartende.
- Treffer: jede verschwundene Buchung außer einer in YNAB zusammengelegten. Je verschwundene höchstens eine neue Buchung mit
  gleichem Buchungstag und Betrag, gepaart in fester Reihenfolge (Buchungstag, dann Schlüssel).
- Vorrang vor dem YNAB-Treffer: `MatchEntryId = Some`, `MatchYnabTransactionId` = YNAB-Id der alten oder leer.
- Grund: „Bei der ING geändert? Die ING liefert die Buchung vom <dd.MM.yyyy> über <Betrag> (<Payee>) nicht mehr, diese hier
  hat denselben Tag und Betrag.“
- `FetchCounts.VanishedKeys` (Shared) und Spalte `vanished_key_count` in `sync_sessions` bzw. `sync_session_banks`, dazu eine
  Log-Zeile mit der Zahl. Nicht im Ergebnissatz (die Wartenden zählt schon `Held`).

## Acceptance criteria
- [ ] 1. GIVEN eine gebuchte ING-Buchung am 10.11. über -12,30 € mit Schlüssel A WHEN der Abruf A nicht mehr, aber B mit
      gleichem Tag und Betrag und anderem Text liefert THEN wartet B als unsicheres Duplikat mit der alten als Treffer und dem
      Grund-Satz, `VanishedKeys = 1`.
- [ ] 2. GIVEN die verschwundene Buchung liegt am ältesten Tag des Fensters THEN kein Treffer und keine Zählung (Teilabschnitt
      bei 3010). GIVEN sie liegt vor dem Stichtag THEN ebenso.
- [ ] 3. GIVEN zwei verschwundene und eine neue Buchung mit gleichem Tag und Betrag THEN wartet die neue genau einmal, gepaart
      nach der festen Reihenfolge; `VanishedKeys = 2`.
- [ ] 4. GIVEN eine verschwundene, in YNAB zusammengelegte Buchung THEN kein Treffer, aber gezählt. GIVEN eine verschwundene
      gelöschte oder verworfene Buchung THEN gezählt, Treffer erlaubt.
- [ ] 5. GIVEN Roman hat Betrag oder Datum der alten Buchung in BB geändert THEN zählt für den Vergleich der Stand aus
      `EntryImportedFromIng` (Test mit geändertem Betrag).
- [ ] 6. GIVEN kein Schlüssel verschwunden THEN keine Änderung am Plan gegenüber banking-import-pf5n2 (intakt-Szenario).
- [ ] 7. Die Lesesicht liest ein Konto mit einer Abfrage (Test zählt die Aufrufe des Ports oder prüft die Abfrage mit `IN`).
- [ ] 8. Fable.Remoting: `FetchCounts.VanishedKeys` ist ein neues Pflichtfeld; alle Fixtures mit `FetchCounts` ziehen im
      selben Schritt mit, `npm run test:scripts` grün. Die Spalte wird auf einer bestehenden Datenbank ergänzt, alte Zeilen
      lesen sich mit 0.
- [ ] 9. README `banking-import`: **Invariante geändert bei der ING**, `FetchCounts` in **Sync-Sitzung**; geprüft mit
      `npm run check:readme-delta`.
- [ ] 10. `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
- Hängt am ING-Abruf, blockiert ihn aber nicht; soll in derselben Auslieferung kommen.
- Wo `vanished_key_count` steht, hängt an banking-import-t7adz (eine Zeile je Lauf oder je Bank). Landet t7adz zuerst, in
  `sync_session_banks`, sonst in `sync_sessions`.
- Zeigt sich oft ein verschwundener Schlüssel, wird die Feldliste in einer neuen Version verengt (eigenes ADR, ADR 0102 Punkt 4).
