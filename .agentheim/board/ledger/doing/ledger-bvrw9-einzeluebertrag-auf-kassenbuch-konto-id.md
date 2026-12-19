---
id: ledger-bvrw9
title: "Einzelübertrag intern auf Kassenbuch-Konto-Id: neue Ereignisversionen, Upcaster für alte, einmalige Umschlüsselung von transfer_account_id, Platzhalter für verwaiste YNAB-Ziele, Spiegel schlüsselt beim Beobachten um"
status: doing
type: refactor
context: ledger
created: 2026-12-19
completed:
depends_on: []
blocks: []
tags: [kassenbuch, uebertrag, migration, upcaster, backend]
related_adrs: [0118, 0117, 0013, 0113]
related_research: []
prior_art: [ledger-fb961, ledger-r1w23]
---

## Why
`apply` kennt keine Abbildung, deshalb ziehen Zustand und Ereignisse gemeinsam um (ADR 0118). Grundlage für BB-eigene Übertragsziele.

## What
- `Entry.TransferAccountId` und alle Felder auf oberster Ebene der betroffenen Ereignisse (ohne Split-Zeile; Liste in ADR 0118 Context, im Code verifizieren) tragen `LedgerAccountId`. Neue Schema-Versionen, alte Decoder mit Parameter `resolveYnabAccount` (ADR 0118 Punkt 2), Abbildung einmal je Ladevorgang aus `ledger_accounts`.
- Einmalige Umschlüsselung der Spalte `transfer_account_id` samt Platzhalter-Konten (Punkt 4), idempotent hinter einer Marke.
- Der Spiegel schlüsselt das beobachtete YNAB-Ziel nach `syncAccounts` um.
- An der Remoting-Grenze bleibt in diesem Schritt die YNAB-Id: der Befehl übersetzt beim Eingang, `PreviousTransferAccountId` wird beim Ausgang zurückgerechnet; `BbOwned` weiter abgelehnt. Nicht sichtbar.

## Acceptance criteria
- [ ] Decoder-Tests: altes JSON je betroffenem Typ ergibt mit Abbildung die erwartete Kassenbuch-Id, ohne Abbildung `Error`.
- [ ] Replay-Test (`replayAll` gegen `loadAllEntries`) nach der Migration grün; Vorher-Nachher-Probe mit alten Ereignissen ergibt denselben fachlichen Zustand.
- [ ] Ein verwaistes YNAB-Ziel bekommt ein geschlossenes Platzhalter-Konto; ein zweiter Migrationslauf ändert nichts.
- [ ] Regressionstests gespiegelter Ziele (Übertrag setzen, Ziel wechseln, Gegenbuchung, Paar, Löschen, Rückgängig, Spiegel-Lauf) grün ohne fachliche Änderung.
- [ ] Keine Änderung an `scripts/*.test.mjs` nötig (Remoting-Vertrag bleibt).
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0118 (Übertragsziel ist die Kassenbuch-Konto-Id), ADR 0117. Keine echten Daten in Code, Tests, Fixtures oder Doku (Repo öffentlich). Zählung Produktion 2026-12-19: kein Übertragsziel ohne Konto im Zustand.
