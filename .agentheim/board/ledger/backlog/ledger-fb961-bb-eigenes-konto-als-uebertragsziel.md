---
id: ledger-fb961
title: "Ein BB-eigenes Konto kann Übertragsziel sein: Befehle und Remoting des Einzelübertrags auf Kassenbuch-Konto-Id, Prüfung über die Id, Detail-Picker und „Neue Buchung“ wählen aus der Sicht „Übertragsziele“"
status: backlog
type: feature
context: ledger
created: 2026-12-18
completed:
depends_on: [ledger-pjqs6, ledger-cmd1j]
blocks: []
tags: [kassenbuch, uebertrag, bb-eigen, konto, backend, frontend]
related_adrs: [0119, 0118, 0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Käufe und das Glattziehen sind Überträge in BB-eigene Depot-Konten (ADR 0117 Punkt 8). Heute sucht
`Validation.checkTransferTargetInLedger` das Ziel über `YnabMirrored`, BB-eigene Konten haben keine YNAB-Id und können
deshalb kein Ziel sein.

## What
Schritt 3 von 4 aus ADR 0118 (Schritt 1 `ledger-bvrw9` erledigt, Schritt 2 `ledger-pjqs6`, Schritt 4 `ledger-zhcmq`).
Nach Schritt 1 und 2 tragen Zustand, Ereignisse und die Split-Zeile schon die Kassenbuch-Id, und die Sicht
„Übertragsziele“ gibt es. Hier ziehen Befehle und Remoting des Einzelübertrags nach, und `BbOwned` wird als Ziel
zulässig. Seit `ledger-cmd1j` gibt es keinen Push und keinen Zweig „mit YNAB-Ziel“ mehr (ADR 0119).

- `setEntryTransfer` (`src/Shared/Api.fs`), `BookAsTransfer`, `PreviousTransferAccountId` und
  `LedgerEntryView.TransferAccountId` tragen die Kassenbuch-Konto-Id.
- `checkTransferTargetInLedger` sucht über die Kassenbuch-Id und lässt `BbOwned` zu; Regeln bleiben: nicht das eigene
  Konto, Konto bekannt, offen. Die Split-Übertragszeile nimmt `BbOwned` ebenfalls an (in `ledger-pjqs6` noch
  abgelehnt).
- `resolveLedgerBookingAccounts`: das Ziel einer erfassten Buchung darf `BbOwned` sein. Das Konto der Buchung selbst
  bleibt auf `BbOwned` abgelehnt (`bookingAccountBbOwnedText`); Erfassen auf einem Depot-Konto ist nicht Teil dieser
  Task.
- Die Sicht trägt das Ziel direkt als Kassenbuch-Id: `ReadModel.withYnabTransferTarget`, `ynabAccountIdsOf` und
  `loadYnabAccountIds` entfallen; `bookingTemplateOf` (Zuletzt-Chips) trägt die Kassenbuch-Id. Import- und
  Quick-Add-Konto bleiben als YNAB-Id-Einstellung, aufgelöst über `ledger_accounts` (ADR 0119 Punkt 7).
- Detail-Picker und „Neue Buchung“ wählen ihr Ziel aus der Sicht „Übertragsziele“ aus `ledger-pjqs6`. Sichtbar ist die
  Liste unverändert, die BB-eigenen Konten nimmt erst `ledger-zhcmq` in die Sicht auf. Bis dahin ist ein
  `BbOwned`-Ziel nur über die API erreichbar.

## Acceptance criteria
- [ ] Übertrag setzen, Ziel wechseln und eine Split-Übertragszeile auf ein `BbOwned`-Konto erzeugen die Gegenbuchung
      dort (Handler-Test mit Ports).
- [ ] Ablehnung je Regel mit eigenem Fall: eigenes Konto, geschlossen, unbekannt; an der API-Grenze werden alle Fehler
      gesammelt.
- [ ] Der Wechsel gespiegelt, dann `BbOwned`, dann gespiegelt hält das Paar konsistent und lässt keine als gelöscht
      markierte Gegenbuchung zurück.
- [ ] Regressionstests gespiegelter Ziele grün; Rückgängig nach einem Zielwechsel stellt das alte Ziel per
      Kassenbuch-Id wieder her (Client-`update` unter .NET).
- [ ] Eine Buchung mit `BbOwned`-Ziel verliert ihr Ziel an der Remoting-Grenze nicht: Detailsicht und Zuletzt-Chip
      tragen die Kassenbuch-Id (heute setzen `withYnabTransferTarget` und `bookingTemplateOf` still `None`,
      Review-Fund aus `ledger-bvrw9`).
- [ ] Erfassen auf einem `BbOwned`-Konto selbst bleibt abgelehnt (Regressionstest).
- [ ] Fable.Remoting-Fixtures mitgezogen (alle, die `TransferAccountId` und `PreviousTransferAccountId` tragen);
      `settings-secrets.test.mjs` (ING-Kontenauswahl) unverändert grün.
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

### Verfeinert 2026-12-20 gegen `main` (728ae694)
Rückbau-Notiz eingearbeitet und am Code geprüft: der Titelteil „mit aktivem YNAB-Ziel abgelehnt“, der Punkt dazu
samt Kriterium und die Kriterien „wird nie gepusht“, „bekommt nie eine YNAB-Verknüpfung“, „gilt nie als offene
Erfassung“ sind entfallen; `transferAccountsOf` und `VAL.checkTransferTarget` gibt es nicht mehr. Neu nach Romans
Entscheidung zu `ledger-pjqs6` (2026-12-20): die Sicht „Übertragsziele“ entsteht dort, hier hängen Detail-Picker und
„Neue Buchung“ daran.
