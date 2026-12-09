---
id: ledger-bvw57
title: "Lesesicht Bankvergleich: je Konto mit Bankstand der von der Bank bestätigte Saldo, „noch nicht bei der Bank“, Bankstand mit Zeitpunkt und Differenz"
status: backlog
type: feature
context: ledger
created: 2026-12-09
completed:
depends_on: [banking-import-xg30v]
blocks: [ledger-j7ke3]
tags: [etappe-4, abgleich, bankstand, lesesicht, server]
related_adrs: ["0114", "0083", "0050", "0032"]
related_research: []
prior_art: [ledger-b1xwe]
---

## Why
Etappe 4 Punkt 5 (ADR 0114 Punkt 3). Der Vergleich soll nur dann eine Differenz zeigen, wenn die Bank etwas anderes hat.
Importe kommen in BB als `Uncleared` und zählen trotzdem als von der Bank bestätigt.

## What
- Neue Abfrage, Vorschlag `getBankComparison` (*Bankvergleich*), eigener Remoting-Endpoint statt eines Pflichtfelds in
  `LedgerAccountBalanceView` (sonst brechen die Fixtures in `scripts/*.test.mjs`).
- Je Kassenbuch-Konto mit Bankstand: bestätigter Saldo, „noch nicht bei der Bank“, Bankstand, Zeitpunkt des Bankstands,
  Differenz (Bankstand minus bestätigter Saldo). Konten ohne Bankstand fehlen.
- Bestätigt ist eine zählende Buchung (dieselbe Auswahl wie `ledgerBalancesByAccount`), die eine Verknüpfung `comdirect`,
  `ing` oder `importid` trägt oder `Cleared`/`Reconciled` ist. Die Rechnung ist eine reine Funktion in `Shared.Domain` oder
  `Ledger.Domain`, ein Lesezugriff ohne N+1.
- Prüfen beim Bau: steht `importid` in der Produktion nur an Buchungen aus einem Bankimport? Wenn nicht, die Regel auf
  `comdirect` und `ing` plus `Cleared`/`Reconciled` beschränken und im Outcome begründen.

## Acceptance criteria
- [ ] Bestätigt plus „noch nicht bei der Bank“ ergibt den Kontostand aus `getLedgerAccountBalances` (Property- oder
      Tabellentest über gemischte Buchungen).
- [ ] Eine importierte, ungeprüfte Buchung zählt als bestätigt; eine erfasste, ungeprüfte als noch nicht bei der Bank; eine
      erfasste, geprüfte als bestätigt; eine gelöschte zählt nirgends (Domain-Test je Fall).
- [ ] Die Differenz ist Bankstand minus bestätigter Saldo, Konten ohne Bankstand fehlen (Handler-Test).
- [ ] Zeile in `RemotingEndpointNegativeTests.fs`; Pipeline-Test unverändert grün.
- [ ] README-Delta sagt, dass die Abfrage bis ledger-j7ke3 ohne Aufrufer im Client ist.

## Notes
- Hängt nur an banking-import-xg30v (Tabelle und Befehl). banking-import-hgnck bringt weitere Konten, ändert die Abfrage
  nicht.
