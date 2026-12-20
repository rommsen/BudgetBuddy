---
id: ledger-pjqs6
title: "Split-Übertragszeile auf Kassenbuch-Konto-Id: Diskriminator ledgerTransfer, alte Form transfer per Upcaster, Umschlüsselung der Split-JSON und des Split-Index, Split-Editor wählt aus der neuen Sicht „Übertragsziele“"
status: backlog
type: refactor
context: ledger
created: 2026-12-19
completed:
depends_on: [ledger-bvrw9, ledger-cmd1j]
blocks: []
tags: [kassenbuch, split, uebertrag, migration, upcaster, backend, frontend]
related_adrs: [0119, 0118, 0117, 0013, 0113]
related_research: []
prior_art: [ledger-fb961, ledger-r1w23]
---

## Why
Die Split-Zeile ist der letzte Ort im Kassenbuch, der ein Übertragsziel als YNAB-Konto-Id trägt (ADR 0118 Punkt 6).
Erst danach kann `ledger-fb961` BB-eigene Konten als Ziel zulassen.

## What
Schritt 2 von 4 aus ADR 0118 (Schritt 1 `ledger-bvrw9` erledigt, Schritt 3 `ledger-fb961`, Schritt 4 `ledger-zhcmq`).
Stand nach dem YNAB-Rückbau (ADR 0119, `ledger-cmd1j`): kein Spiegel, kein Push, `ObservedSplitTransfer` und
`linkSplitTransferCounterparts` gibt es nicht mehr.

- `SplitTarget.ToTransfer` (`src/Shared/Domain.fs`) trägt die Kassenbuch-Konto-Id (in Shared als `Guid` wie
  `LedgerEntryView.TransferAccountId`, oder ein eigener Shared-Typ; der Worker entscheidet) und den Namen.
- Codec (`Ledger.Events.Codec.encodeSplitTarget`/`decodeSplitTarget`): schreibt `kind = "ledgerTransfer"` mit der
  Kassenbuch-Id; liest `transfer` (YNAB-Id) über die Abbildung `resolveYnabAccount`, wie die Upcaster aus
  `ledger-bvrw9` (Decoder bleibt rein, Abbildung als Parameter). Fehlt eine Abbildung, scheitert das Laden laut
  (ADR 0118 Punkt 4). Betroffen sind alle Payloads mit `splits`, `oldSplits`, `newSplits` und `baselineSplits`.
- Einmalige Umschlüsselung des Zustands: JSON-Spalte `ledger_entries.splits` und die `BaselineSplits` im gespeicherten
  `CategorizationWriteBackFailure` (nur Replay seit `ledger-cmd1j`, muss aber lesbar bleiben); danach
  `rebuildSplitIndexes`, damit `ledger_entry_split_transfers` die Kassenbuch-Id trägt (`splitTransferAccountIds`).
- `Domain.splitTransferLines` und die Prüfung der Split-Übertragszeilen im Befehl (`CommandHandlers`, heute über
  `Validation.checkTransferTargetInLedger` mit YNAB-Id) arbeiten mit der Kassenbuch-Id. Ein `BbOwned`-Konto als Ziel
  einer Split-Zeile bleibt bis `ledger-fb961` abgelehnt.
- Neue Lesesicht „Übertragsziele“ (neuer Remoting-Endpunkt, Entscheidung Roman 2026-12-20): aus `ledger_accounts`,
  offen und im Budget, je Eintrag Kassenbuch-Id, Name und Stand; vorerst nur die gespiegelten Konten in der heutigen
  Reihenfolge (eingefrorene `ynab_position`, Konten ohne Stelle nach Name, wie `budgetAccountsOf`). Sichtbar ändert
  sich nichts. Der Split-Editor (`SplitEditor.fs`, `State.fs`) wählt sein Ziel daraus. Detail-Picker und
  „Neue Buchung“ bleiben bis `ledger-fb961` auf `getBudgetAccounts`; `getBudgetAccounts` bleibt für die
  ING-Kontenauswahl.
- „Barabhebung“ (`SplitEditor.cashbackTarget`) findet das Quick-Add-Konto heute über dessen YNAB-Id
  (`quickAddAccountId`). Die Einstellung bleibt eine YNAB-Id (ADR 0119 Punkt 7); die Sicht oder der Server muss das
  Quick-Add-Konto weiter erkennbar machen, ohne dass die Split-Zeile die YNAB-Id trägt.
- `buildCashbackSplit` (`src/Shared/Domain.fs`) hat nur Aufrufer in Tests; seine Signatur zieht mit.
- Entfallen gegenüber dem alten Zuschnitt: Rückrechnung für den Push, Regressionstest des YNAB-Payloads, eigener
  Split-Typ für `banking-import`. `sync_transactions.review_steps` wird weder gelesen noch geschrieben (nur das
  `CREATE TABLE` steht noch in `src/Server/Persistence.fs`), und Regeln liefern nie Splits (`RulesEngine`:
  `Splits = None`); die Review-Spur aus dem Import geht nur im Speicher in die Entstehungs-Ereignisse.

## Acceptance criteria
- [ ] Altes Split-JSON mit `kind = "transfer"` ergibt mit Abbildung `ToTransfer` mit der Kassenbuch-Id, ohne
      Abbildung `Error` (Codec-Test je Payload-Feld `splits`, `oldSplits`/`newSplits`, `baselineSplits`).
- [ ] Neu geschriebene Split-Zeilen tragen `kind = "ledgerTransfer"`; Hin und zurück ergibt denselben Wert.
- [ ] Replay-Test grün: der Zustand nach der Umschlüsselung gleicht dem Zustand aus dem Replay der Ereignisse; der
      Split-Index nach der Migration gleicht dem Index nach `rebuildSplitIndexes`.
- [ ] Die Umschlüsselung läuft genau einmal und ist auf einer schon umgeschlüsselten Datenbank ohne Wirkung.
- [ ] Split speichern mit Übertragszeile auf ein gespiegeltes Konto erzeugt wie bisher die Gegenbuchung dort
      (Regressionstest, Handler mit Ports); Ziel `BbOwned` wird abgelehnt, ebenso eigenes Konto, geschlossen,
      unbekannt, je mit eigenem Fall.
- [ ] Die Sicht „Übertragsziele“ liefert die offenen gespiegelten Konten im Budget in derselben Reihenfolge wie
      `getBudgetAccounts` (Regressionstest gegen dieselben Daten); geschlossene Konten und Konten außerhalb des Budgets
      fehlen.
- [ ] Split-Editor unter .NET (Client-`update`): Zeile auf Übertrag stellen, „Barabhebung“ wählt das Quick-Add-Konto
      wie vorher, Speichern sendet die Kassenbuch-Id.
- [ ] Fable.Remoting-Fixtures im selben Schritt mitgezogen, der neue Endpunkt gemockt (`ledger-split-editor.test.mjs`,
      `ledger-split-cashback.test.mjs`, `nach-ohne-ynab.test.mjs`, `ledger-capture-fixture.mjs`, `layout-states.mjs`,
      weitere per `grep -l ToTransfer\|"transfer" scripts`).
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0118 (Übertragsziel ist die Kassenbuch-Konto-Id), ADR 0117, ADR 0119. Keine echten Daten in Code, Tests,
Fixtures oder Doku (Repo öffentlich). Zählung Produktion 2026-12-19: 2 Ziele in der Split-Tabelle, keines ohne
Eintrag in `ledger_accounts.ynab_account_id`.

Verfeinert 2026-12-20 gegen `main` (728ae694): die Rückbau-Notiz eingearbeitet und am Code geprüft. Schnitt der
Kontenquelle von Roman entschieden: die Sicht „Übertragsziele“ entsteht hier, `ledger-fb961` hängt Detail-Picker und
„Neue Buchung“ daran, `ledger-zhcmq` nimmt die BB-eigenen Konten in die Sicht auf.
