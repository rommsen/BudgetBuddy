---
id: ledger-fb961
title: "Ein BB-eigenes Konto kann Übertragsziel sein: Befehle und Remoting auf Kassenbuch-Konto-Id, Prüfung über die Id, Gegenbuchung auf BbOwned ohne Push, mit aktivem YNAB-Ziel abgelehnt"
status: backlog
type: feature
context: ledger
created: 2026-12-18
completed:
depends_on: [ledger-pjqs6, ledger-cmd1j]
blocks: []
tags: [kassenbuch, uebertrag, bb-eigen, konto, backend]
related_adrs: [0119, 0118, 0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Käufe und das Glattziehen sind Überträge in BB-eigene Depot-Konten. Heute sucht `Validation.checkTransferTargetInLedger` das Ziel über `YnabMirrored`, Erfassen auf `BbOwned` lehnt `resolveLedgerBookingAccounts` ab (ADR 0117 Punkt 8).

## What
Schritt 3 von 4 aus ADR 0118 (Schnitt mit Roman 2026-12-19; Schritt 1 `ledger-bvrw9`, Schritt 2 `ledger-pjqs6`,
Schritt 4 `ledger-zhcmq`). Nach Schritt 1 und 2 tragen Zustand und Ereignisse schon die Kassenbuch-Id; hier ziehen
Befehle und Remoting nach, und `BbOwned` wird zulässig.
- `setEntryTransfer`, `BookAsTransfer`, `PreviousTransferAccountId` und `LedgerEntryView.TransferAccountId` auf
  `LedgerAccountId`.
- `checkTransferTargetInLedger` sucht über die Id; `resolveLedgerBookingAccounts` und `transferAccountsOf` lassen
  `BbOwned` zu.
- Eine Gegenbuchung auf `BbOwned` bekommt nie eine YNAB-Verknüpfung, wird nie gepusht und gilt nie als offene
  Erfassung.
- Mit aktivem YNAB-Ziel lehnt BB einen Übertrag auf ein `BbOwned`-Konto ab (ADR 0118 Punkt 7; YNAB ist aus, Roman
  2026-12-19). Keine YNAB-Projektion.
- Die Kontenwahl im Client wechselt nur die Quelle; sichtbar ist die Liste unverändert (BB-eigene Konten zeigt erst
  `ledger-zhcmq`).

## Acceptance criteria
- [ ] Übertrag setzen, Ziel wechseln und eine Split-Übertragszeile auf ein `BbOwned`-Konto erzeugen ohne YNAB-Ziel die
      Gegenbuchung dort; diese Seite wird nie gepusht (Handler-Test mit Ports).
- [ ] Mit aktivem YNAB-Ziel wird ein Übertrag auf ein `BbOwned`-Konto mit eigener Meldung abgelehnt.
- [ ] Ablehnung je Regel mit eigenem Fall: eigenes Konto, geschlossen, unbekannt; Fehler gesammelt.
- [ ] Der Wechsel gespiegelt, dann `BbOwned`, dann gespiegelt hält das Paar konsistent und lässt keine als gelöscht
      markierte Gegenbuchung zurück.
- [ ] Regressionstests gespiegelter Ziele grün; Rückgängig nach einem Zielwechsel stellt das alte Ziel per
      Kassenbuch-Id wieder her (Client-`update` unter .NET).
- [ ] Fable.Remoting-Fixtures mitgezogen (alle, die `TransferAccountId` und `PreviousTransferAccountId` tragen);
      `settings-secrets.test.mjs` (ING-Kontenauswahl) unverändert grün.
- [ ] Ein Ziel ohne YNAB-Id an der Grenze: `ReadModel.withYnabTransferTarget` und `bookingTemplateOf` setzen heute still `None` (seit ledger-bvrw9 nicht erreichbar, Review-Fund). Mit `BbOwned`-Zielen trägt die Remoting-Grenze die Kassenbuch-Id, die Zeile verliert ihr Ziel nicht.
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

## Neuer Zuschnitt (2026-12-19)
Romans Dreiteilung (Zustand und Migration, Befehle und Ereignisse, Kontenwahl) ging nicht, weil `apply` rein ist und
keine Abbildung kennt; Zustand und Ereignisse ziehen gemeinsam um (Schritt 1 und 2). Roman hat den Schnitt in vier
Schritte am 2026-12-19 freigegeben, ADR 0118. Korrektur am alten What-Text: `TransferCounterpartMovedInBb` trägt schon
die Kassenbuch-Id.

### Nach dem YNAB-Rückbau (ADR 0119, vor dem Bau einarbeiten)
Mit ledger-cmd1j (Kassenbuch ohne YNAB) entfallen: im Titel „mit aktivem YNAB-Ziel abgelehnt“, im What der Punkt zur Ablehnung mit YNAB-Ziel samt Kriterium, die Kriterien „wird nie gepusht“, „bekommt nie eine YNAB-Verknüpfung“, „gilt nie als offene Erfassung“. Der Zweig „mit Ziel“ in `setEntryTransfer`, `transferAccountsOf` und `VAL.checkTransferTarget` gibt es dann nicht mehr; nur `checkTransferTargetInLedger` wird auf die Id umgestellt. `ynabAccountIdsOf` und `loadYnabAccountIds` entfallen, die Sicht trägt direkt die Kassenbuch-Id. Import- und Quick-Add-Konto bleiben als YNAB-Id-Einstellung, aufgelöst über `ledger_accounts`.
