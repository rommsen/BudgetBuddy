---
id: ledger-w4r8t
title: "Gelöschten Übertrag ohne YNAB-Ziel wiederherstellen: die mit weggenommene Seite kommt zurück"
status: backlog
type: feature
context: ledger
created: 2026-12-09
completed:
depends_on: [ledger-n2c7d]
blocks: []
tags: [etappe-4, ohne-ynab, uebertrag, gegenbuchung, wiederherstellen, server]
related_adrs: ["0112", "0113", "0092"]
related_research: ["ledger-gegenbuchung-in-bb-taktisches-modell-2026-12-07"]
prior_art: [ledger-g6x1m, ledger-t8k2h, ledger-n2c7d]
---

## Why
Etappe 4 Punkt 4 (ADR 0112). Löscht Roman eine Seite eines Übertrags, nimmt BB die andere mit (ledger-g6x1m, F3).
Ohne YNAB-Ziel lehnt „Rückgängig“ danach ab (`restoreTransferWithoutYnabReason`). Abgeteilt aus ledger-n2c7d am
2026-12-09, weil nur dieser Weg ein neues Ereignis braucht. Übernommen aus ledger-r8b3k (R2).

## What
- Wiederherstellen ohne Ziel holt die mit weggenommene andere Seite zurück: `EntryRestoredInBb` in neuer Version mit
  `CounterpartEntryId`, ältere Versionen lesen sich unverändert; ein neues Ereignis `TransferCounterpartRestoredInBb`
  bringt dieselbe Buchung zurück, mit Bank-Referenz, `import_id`, Payee und Prüfvermerk. Beide in einem Anhängen, ohne
  YNAB-Aufruf, ohne Spiegel-Auslöser.
- `restoreTransferWithoutYnabReason` entfällt für ganze Überträge.
- Mit YNAB-Ziel bleibt Wiederherstellen beim Stand nach ledger-g6x1m (am Code geprüft am 2026-12-09):
  `restoreRequestOf` schickt den POST mit dem Ziel, YNAB legt die andere Seite neu an, der Spiegel bringt sie als neue
  Buchung, die mit weggenommene Seite bleibt in BB gelöscht, die Bank-Referenz eines Imports geht dabei verloren
  (hingenommen bis zum Schalter, Roman 2026-12-08).
- Bauweise wie ledger-n2c7d: eigener Zweig ohne Ziel, der Zweig mit Ziel wird nicht umgebaut. Das neue Ereignis und das
  neue Feld tragen keinen YNAB-Begriff.
- Übertragszeilen im Split lehnen beim Wiederherstellen weiter ab (ledger-s2f8v).

## Acceptance criteria
- [ ] GIVEN kein YNAB-Ziel, eine Seite eines Übertrags wurde gelöscht und die andere mit weggenommen, WHEN Roman
      „Rückgängig“ wählt, THEN stehen beide Seiten wieder da, die andere mit Bank-Referenz, `import_id`, Payee und
      Prüfvermerk; die Salden beider Konten stimmen; die Historie beider Buchungen nennt das Zurückholen.
- [ ] GIVEN ein Übertrag, der vor ledger-g6x1m gelöscht wurde (keine mit weggenommene Seite in BB bekannt), THEN
      verhält sich Wiederherstellen ohne Ziel wie bei einer Buchung ohne Übertrag oder lehnt mit festem Satz ab; die
      Wahl steht mit Grund im Outcome.
- [ ] GIVEN die mit weggenommene Seite wurde inzwischen anders verändert (etwa selbst wiederhergestellt oder vom
      Spiegel beobachtet), THEN entsteht keine doppelte Buchung; der Fall hat einen Test.
- [ ] Ereignisse der alten Version von `EntryRestoredInBb` lesen sich unverändert (Rundlauf-Test je Version).
- [ ] Mit YNAB-Ziel ändert sich nichts (bestehende Tests nur im Aufbau geändert).
- [ ] README ledger nachgezogen, jeder Satz zum Fall ohne Ziel mit „ohne Aufrufer in der Produktion bis Etappe 4
      Punkt 7“. Nachtrag in ADR 0113.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Abgeteilt aus ledger-n2c7d am 2026-12-09 (Roman). Vor dem Promoten am Ergebnis von ledger-n2c7d nachsehen.
- „Rückgängig“ gibt es nur an der Seite mit `EntryDeletedInBb` (`pendingDeletionIn`); an der mit weggenommenen Seite
  lehnt `restoreDeletedEntry` mit `entryRestoreNotDeletedInBbText` ab. Das bleibt so.
- Modell: `.agentheim/knowledge/research/ledger-gegenbuchung-in-bb-taktisches-modell-2026-12-07.md` (R2, Szenarien).
