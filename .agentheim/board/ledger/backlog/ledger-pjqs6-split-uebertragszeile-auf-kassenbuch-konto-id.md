---
id: ledger-pjqs6
title: "Split-Übertragszeile auf Kassenbuch-Konto-Id: neuer Diskriminator ledgerTransfer, alte Form transfer per Upcaster, Umschlüsselung der Split-JSON und des Split-Index, eigener YNAB-Split-Typ für banking-import"
status: backlog
type: refactor
context: ledger
created: 2026-12-19
completed:
depends_on: [ledger-bvrw9, ledger-cmd1j]
blocks: []
tags: [kassenbuch, split, uebertrag, migration, upcaster, backend]
related_adrs: [0119, 0118, 0117, 0013, 0113]
related_research: []
prior_art: [ledger-fb961, ledger-r1w23]
---

## Why
Ohne diesen Schritt bleibt die Split-Zeile der letzte Ort mit YNAB-Schlüssel im Kassenbuch (ADR 0118 Punkt 6).

## What
- `SplitTarget.ToTransfer` (src/Shared) trägt `LedgerAccountId`; der Codec schreibt `ledgerTransfer` und liest `transfer` über den Resolver.
- Umschlüsselung der JSON-Spalten `splits` und `categorization_write_back_failure`, danach Split-Index neu bauen.
- Der Push rechnet für Split-Payees zurück, solange YNAB-Code existiert.
- `banking-import` bekommt einen eigenen Split-Typ mit YNAB-Id (`SyncTransaction.Splits`, `ReviewStep`, `sync_transactions.review_steps` inhaltlich gleich).

## Acceptance criteria
- [ ] Altes Split-JSON mit `transfer` ergibt mit Abbildung `ToTransfer` mit Kassenbuch-Id, ohne Abbildung `Error`.
- [ ] Replay-Test grün; Split-Index nach der Migration gleich dem Index nach dem Neuaufbau.
- [ ] Split-Push mit Übertragszeile auf ein gespiegeltes Konto sendet denselben YNAB-Payload wie vorher (Regressionstest).
- [ ] Alte `review_steps` in `banking-import` bleiben lesbar.
- [ ] Fable.Remoting-Fixtures im selben Schritt mitgezogen (`ledger-split-editor.test.mjs`, `ledger-split-cashback.test.mjs`, `nach-ohne-ynab.test.mjs`, `ledger-capture-fixture.mjs`, `layout-states.mjs`, weitere per grep).
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0118 (Übertragsziel ist die Kassenbuch-Konto-Id), ADR 0117. Keine echten Daten in Code, Tests, Fixtures oder Doku (Repo öffentlich). Zählung Produktion 2026-12-19: kein Übertragsziel ohne Konto im Zustand.

### Nach dem YNAB-Rückbau (ADR 0119, vor dem Bau einarbeiten)
Mit ledger-cmd1j (Kassenbuch ohne YNAB) entfallen: im What der Satz „Der Push rechnet für Split-Payees zurück, solange YNAB-Code existiert“, das Kriterium „Split-Push mit Übertragszeile auf ein gespiegeltes Konto sendet denselben YNAB-Payload wie vorher“, das Umschlüsseln im Spiegel (`ObservedSplitTransfer`, `linkSplitTransferCounterparts`). „Eigener Split-Typ mit YNAB-Id für banking-import“ wird zu „alte `review_steps` bleiben lesbar“. Es bleiben Diskriminator `ledgerTransfer`, Upcaster für `transfer`, Umschlüsselung von `splits` und `categorization_write_back_failure`, Split-Index, Replay-Test, `DO.splitTransferLines` auf `LedgerAccountId`.
