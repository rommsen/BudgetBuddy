---
id: ledger-t7ghn
title: "Kassenbuch: Reste von YNAB und Code, den nur Tests rufen, streichen"
status: backlog
type: refactor
context: ledger
created: 2026-12-22
completed:
depends_on: []
blocks: [ledger-etfe2, ledger-h5d5q, ledger-p507t]
tags: [kassenbuch, rueckbau, bestandsreview]
related_adrs: [0119, 0066]
related_research: []
prior_art: [ledger-cmd1j, ledger-wy10y]
---

## Why
Gruppe G5 aus dem Bestandsreview ledger vom 2026-12-22 (Bericht: `.agentheim/knowledge/reviews/2026-12-22-ledger.md`). Der Server meldet seit ADR 0119 (YNAB aus dem Code) nie mehr einen Sendeausgang außer „nicht gesendet“. Der Client trägt trotzdem je Befehl einen Zweig, der nie läuft. Die Task kommt zuerst, weil die drei anderen am Kassenbuch-Client danach kleiner werden.

## What
### 1. Sendeausgänge
Aus `src/Shared/Domain.fs` entfallen die Typen `ReviewMarkWriteBack`, `PushToYnabWriteBack`, `FlagWriteBack`, `MemoWriteBack`, `PayeeWriteBack`, `AmountWriteBack` und `CategoryWriteBack`, ihre Felder in den Antworten und `LedgerBookingCreated.PushFailure`. „Ist neu“ (`confirmEntryIsNew`) antwortet mit `unit`. Im Client entfallen die Zweige zu `…SendFailed` und `PushToYnabFailed` samt den Helfern und Texten, die nur sie nutzen (`LastNotInYnab`, `reviewFieldNotInYnab`, `notInYnabDetailNote`, `restoredNotInYnabNoteFor`, der Parameter `sendFailure`).

### 2. Ohne Aufrufer in der Produktion
Samt ihren Tests entfallen: Endpunkt und Abfrage `getLedgerEntriesForAccount`, Nachricht `RemoveSearch`, `reviewMarkActionFor`, `SplitEditor.isBalanced`, `buildCashbackSplit`, `Shared.Domain.ledgerBalance`, `Api.importTargetWith`, `Validation.splitErrorText`, `validateTargetRetry`, `parseApplicationId`. Vor dem Löschen je Name die Suche nach Aufrufern wiederholen.

### Nicht Teil dieser Task
- Decoder, Ereignistypen und Historientexte gespeicherter YNAB-Ereignisse bleiben.
- `pushed_to_ynab` und `push_error` in Bobs Antwort bleiben (Vertrag, ADR 0066 Bot-Schnittstelle).
- Die alten Fehlschlag-Felder an der Buchung (`…WriteBackFailure`) bleiben, die Frage dazu ist offen (Kann-Sammlung ledger).

## Acceptance criteria
- [ ] Keiner der unter 1 genannten Typen und keiner ihrer Fälle kommt noch in `src/` vor (Suche im Outcome), außer in Ereignissen und Decodern.
- [ ] Keiner der unter 2 genannten Namen kommt noch in `src/` vor.
- [ ] Prüfte ein gelöschter Test eine Regel, die in der Produktion gilt, liegt sie jetzt am Produktionsweg: Import-Konto über `liveImportTargetWith`, Währung ohne Buchungen und exakte Dezimalsumme über `ledgerBalancesByAccount` oder `sumMoney`. Der Outcome nennt je gelöschtem Test den Ersatz oder „keine Regel“.
- [ ] Gespeicherte YNAB-Ereignisse bleiben lesbar, die Tests dazu sind unverändert grün.
- [ ] Sichtbares Verhalten bleibt gleich: Die Texte der Bestätigungen und „Rückgängig“ ändern sich nicht.
- [ ] Fixtures in `scripts/*.mjs` sind im selben Schritt angepasst.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`; die ledger-README beschreibt den neuen Stand (`npm run check:readme-delta`).

## Notes
Verfeinert am 2026-12-22. Zeilennummern gelten für Stand 457cb440.
Remoting: Ein noch offener alter Client kann die Antworten nach dem Deploy nicht lesen, bis er neu lädt. Beim Deploy nennen.
