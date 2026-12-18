---
id: ledger-fb961
title: "Ein BB-eigenes Konto kann Übertragsziel sein: Zielschlüssel von Übertrag, Split-Übertragszeile und Gegenbuchung wird die Kassenbuch-Konto-Id"
status: backlog
type: feature
context: ledger
created: 2026-12-18
completed:
depends_on: []
blocks: []
tags: [kassenbuch, uebertrag, bb-eigen, konto, backend]
related_adrs: [0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Käufe und das Glattziehen sind Überträge in BB-eigene Depot-Konten. Heute sucht `Validation.checkTransferTargetInLedger` das Ziel über `YnabMirrored`, Erfassen auf `BbOwned` lehnt `resolveLedgerBookingAccounts` ab (ADR 0117 Punkt 8).

## What
Der Zielschlüssel von Übertrag, Split-Übertragszeile, `TransferCounterpartAddedInBb` und `TransferCounterpartMovedInBb` wird die Kassenbuch-Konto-Id. BB-eigene offene Konten stehen in der Kontenwahl für Überträge.

## Acceptance criteria
- [ ] Übertrag setzen, Ziel wechseln und eine Split-Übertragszeile auf ein `BbOwned`-Konto erzeugen die Gegenbuchung dort.
- [ ] Gespiegelte Ziele verhalten sich wie bisher (Regressionstests).
- [ ] Replay-Test grün, gespeicherte Ereignisse alter Versionen bleiben lesbar.
- [ ] Fixtures in `scripts/*.test.mjs` im selben Schritt mitgezogen.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).

## Worker note

Offen ist das Modell hinter dem Zielschlüssel. (1) Entry.TransferAccountId und die Split-Zeile ToTransfer tragen heute YNABs transfer_account_id; Umzug auf LedgerAccountId braucht Upcaster oder Datenmigration, Umschlüsseln im Spiegel, rund 80 Testdateien. (2) Alternative: ein Übertragsschlüssel je Konto (YNAB-Id bei gespiegelten, Kassenbuch-Konto-Id bei BB-eigenen) in den bestehenden Feldern, ohne Migration; widerspricht dem Wortlaut von ADR 0117 Punkt 8, braucht Nachtrag. (3) Offen: Kontenwahl im Client (getBudgetAccounts, Split-Editor, PreviousTransferAccountId) auf Kassenbuch-Konten, und was bei aktivem YNAB-Ziel mit BB-eigenem Ziel gilt. Mit Roman entscheiden; bei (1) in Schritte teilen.

## Entscheidung Roman (2026-12-18, nach dem Bounce)
- Zielschlüssel: überall die Kassenbuch-Konto-Id (Variante 1 aus dem Worker note), in Schritten. Beim Verfeinern
  teilen in: Zustand und Migration (alte Ereignisse mit YNAB-Id, Upcaster oder Datenmigration klärt der Architect),
  Befehle und Ereignisse, Kontenwahl im Client.
- Kontenwahl für Überträge (auch Split-Editor, Rückgängig) aus den Kassenbuch-Konten. Bei aktivem YNAB-Ziel geht ein
  Übertrag auf ein BB-eigenes Konto in BB durch; YNAB sieht nur die Seite auf dem gespiegelten Konto als normale
  Buchung (BB-eigene Konten werden nie gepusht, ADR 0016).
