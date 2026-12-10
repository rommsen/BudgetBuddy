---
id: banking-import-m7b3z
title: "Abruf bucht ohne YNAB-Ziel ohne Push: Comdirect und ING schreiben nur ins Kassenbuch, nichts zählt als nicht in YNAB"
status: backlog
type: feature
context: banking-import
created: 2026-12-06
completed:
depends_on: [ledger-t8k2h, banking-import-rw1j5]
blocks: [ynab-sync-t62zr]
tags: [etappe-4, ohne-ynab, import, server]
related_adrs: ["0112", "0110", "0093", "0021"]
related_research: []
prior_art: [banking-import-sw1zc]
---

## Why
Etappe 4 Punkt 4 (ADR 0112 Punkt 8). Nach `banking-import-rw1j5` prüft der Abruf Duplikate nur noch gegen das
Kassenbuch, pusht die neuen Buchungen aber weiter zu YNAB. Das Importziel verlangt Token und Budget
(`importTargetOfAccountWith`, `Api.fs` um 583); ohne YNAB scheitert der Push an jeder Buchung.

## What
- Ohne YNAB-Ziel (Entscheidung aus ledger-p4n7c) löst der Abruf sein Ziel ohne Token und Budget auf, bucht ins
  Kassenbuch und pusht nicht (`pushBankImports`, `CommandHandlers.fs` um 1625): kein Fehlschlag-Ereignis, kein
  Spiegel-Auslöser. Im Ergebnis des Abrufs zählt „nicht in YNAB“ 0.
- „Ist neu“ für ein unsicheres Duplikat (`confirmEntryIsNew`, um 1400) bucht ohne Ziel ohne Push.
- Mit YNAB-Ziel unverändert. Gilt für Comdirect und ING.

## Acceptance criteria
- [ ] GIVEN kein YNAB-Ziel und ein YNAB-Port, der wirft, WHEN ein Abruf mit neuen Umsätzen läuft (Comdirect und ING),
      THEN stehen die Buchungen im Kassenbuch, ohne Fehlschlag-Ereignis, ohne YNAB-Aufruf; das Ergebnis nennt die neuen
      Buchungen und keine „nicht in YNAB“.
- [ ] GIVEN kein YNAB-Ziel, WHEN „Ist neu“ bestätigt wird, THEN ist die Buchung gebucht, ohne Push.
- [ ] GIVEN ein YNAB-Ziel, THEN verhält sich der Abruf wie vor der Task.
- [ ] README banking-import beschreibt beide Fälle; der Fall ohne Ziel ist als ohne Aufrufer bis Punkt 7
      gekennzeichnet.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Angelegt am 2026-12-06, noch nicht verfeinert. Hängt an `banking-import-rw1j5` (Abruf prüft nur gegen das
  Kassenbuch, wartet auf die Durchsicht der Schattenprüfung im Januar), weil beide `Api.fs` (Import-Abschnitt) und
  `BankImport.fs` ändern. rw1j5 sagt selbst, dass der Push nicht sein Thema ist.
- Der Order-ID-Vorschlag liest heute YNAB und zieht mit rw1j5 um.
- Aus dem Review-Lauf über ledger-t8k2h und ledger-w3r9d (2026-12-07), beim Verfeinern als Kriterien aufnehmen:
  - „Ist neu“ ohne YNAB-Ziel: `confirmEntryIsNew` (`Ledger/CommandHandlers.fs` um 1406) pusht ohne Blick auf das Ziel,
    `entryPushWith` (`Api.fs` um 1072) liefert ohne Token einen Fehlschlag, und der Client meldet „Als neu übernommen.
    Noch nicht in YNAB: No YNAB token configured“ (im Durchgehen gelb `LastNotInYnab`). Ohne Ziel darf „Ist neu“ nicht
    pushen und keinen Fehlschlag melden. Eine gehaltene Buchung entsteht ohne Ziel erst mit dieser Task.
  - Texte der gehaltenen Buchung ohne Ziel prüfen: „Möglicherweise doppelt · noch nicht in YNAB“ (Karte im
    Durchgehen) und „Geht erst nach deiner Entscheidung nach YNAB.“ (Leiste im Detail) hängen an `PossibleDuplicate`
    und blieben in ledger-w3r9d unverändert.
