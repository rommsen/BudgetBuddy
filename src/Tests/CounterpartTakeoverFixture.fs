/// Gemeinsame Testdaten für „Der Import ersetzt die Gegenbuchung eines Übertrags“ (ledger-xbgv2): ein Übertrag ohne
/// YNAB-Ziel, wie `setEntryTransfer` ihn schreibt. Nur in Listen der Gruppe `TestGroups.InMemoryDb` benutzen.
module CounterpartTakeoverFixture

open System
open Shared.Domain
open Ledger.Events
open Ledger.Domain

let private run (work: Async<'T>) = Async.RunSynchronously work

/// Ein Übertrag aus dem Konto der Partnerseite ins Zielkonto: die Partnerseite (ein ING-Import, in BB zum Übertrag
/// gemacht) und BBs Gegenbuchung im Zielkonto.
type SeededPair = {
    Partner: EntryId
    Counterpart: EntryId
}

/// Legt ein Kassenbuch-Konto mit YNAB-Konto und Namen an, damit Historie und Übertrags-Ziel einen Namen finden.
let saveAccount (id: LedgerAccountId) (ynab: YnabAccountId) (name: string) : unit =
    Ledger.Persistence.initializeLedgerSchema ()
    Ledger.Persistence.saveMirroredAccount { Id = id; Name = name; Kind = BankAccount; BudgetAxis = InBudget; Link = YnabMirrored ynab; Closed = false } None None
    |> run

/// Schreibt den Übertrag in einem Anhängen: Entstehung der Partnerseite als ING-Import über `amount` am `day`, dann
/// `EntryTransferTargetSetInBb` und `TransferCounterpartAddedInBb` (Gegenbetrag) im Zielkonto, so wie
/// `setTransferWithoutYnab` sie plant.
let seedPair
    (partnerAccount: LedgerAccountId)
    (partnerYnab: YnabAccountId)
    (partnerName: string)
    (targetAccount: LedgerAccountId)
    (targetYnab: YnabAccountId)
    (targetName: string)
    (day: DateTime)
    (amount: decimal)
    : SeededPair =
    Ledger.Persistence.initializeLedgerSchema ()
    let at = DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc)
    let partner = newEntryId ()
    let counterpart = newEntryId ()
    let creation =
        { EntryId = partner
          OccurredAt = at
          Actor = IngImport
          Body =
            EntryImportedFromIng {
                AccountId = partnerAccount
                ImportId = $"ING:xbgv2-{Guid.NewGuid():N}"
                Date = day
                Amount = { Amount = amount; Currency = "EUR" }
                Payee = Some "Max Beispiel"
                Memo = Some "Umbuchung"
                Cleared = Uncleared
                Approved = false } }
    let setTarget =
        { EntryId = partner
          OccurredAt = at
          Actor = romanInBb
          Body =
            EntryTransferTargetSetInBb {
                OldCategory = None
                OldPayee = Some "Max Beispiel"
                OldTransferAccountId = None
                NewTransferAccountId = targetAccount
                NewTransferAccountName = targetName
                TransferPayeeId = None
                NewPayee = Some (transferPayeeOf targetName)
                CounterpartEntryId = Some counterpart } }
    let partnerEntry = replay [ creation; setTarget ] |> Option.get
    let added = transferPairEvents (romanAt at) partnerEntry None (CounterpartAdded (counterpart, targetAccount, Some partnerAccount, partnerName))
    Ledger.Persistence.appendAndApply ([ creation; setTarget ] @ added) |> run
    { Partner = partner; Counterpart = counterpart }

/// Ein Comdirect-Umsatz über `amount` am `date`, wie `pushBankImports` ihn bekommt; er darf eine Gegenbuchung ersetzen.
let importCandidate (reference: string) (amount: decimal) (date: DateTime) : Ledger.CommandHandlers.ImportCandidate =
    let importId = $"BB:{reference}"
    { Prepared =
        { TransactionId = TransactionId reference
          ImportId = importId
          PayeeName = "Max Beispiel (Regel)"
          Memo = "Umbuchung Ref: x" }
      Origin = FromComdirect reference
      Date = date
      Amount = { Amount = amount; Currency = "EUR" }
      Payee = Some "Max Beispiel (Regel)"
      RawPayee = Some "Max Beispiel"
      Memo = Some "Umbuchung Ref: x"
      ReviewSteps = []
      Hold = None
      MayReplaceCounterpart = true }

/// Trägt der Abruf die andere Seite des Paars als Umsatz ein? Liefert den Import, der BBs Gegenbuchung ersetzt.
let replaceByImport (now: DateTime) (pair: SeededPair) : EntryId =
    let counterpart = Ledger.Persistence.loadEntry pair.Counterpart |> run |> Option.get
    let reference = $"w2gaw-{Guid.NewGuid():N}"
    Ledger.CommandHandlers.pushBankImports now counterpart.AccountId [ importCandidate reference counterpart.Amount.Amount counterpart.Date ]
    |> run
    |> ignore
    Ledger.Persistence.findEntryByLink ImportIdSystem $"BB:{reference}" |> run |> Option.get

/// Der Stand einer Buchung, nur aus ihren Ereignissen neu aufgebaut.
let replayedOf (entryId: EntryId) : Entry =
    Ledger.Persistence.loadEventsForEntry entryId |> run |> List.map (fun r -> r.Event) |> replay |> Option.get

/// Der gespeicherte Stand einer Buchung.
let entryOf (entryId: EntryId) : Entry = Ledger.Persistence.loadEntry entryId |> run |> Option.get

/// Die Typnamen der Ereignisse einer Buchung, in ihrer Reihenfolge.
let eventTypesOf (entryId: EntryId) : string list =
    Ledger.Persistence.loadEventsForEntry entryId |> run |> List.map (fun r -> r.EventType)

/// Die Summe der lebenden Buchungen eines Kontos.
let balanceOf (account: LedgerAccountId) : decimal =
    Ledger.Persistence.loadEntriesForAccount account
    |> run
    |> List.filter (fun e -> e.Removal.IsNone)
    |> List.sumBy (fun e -> e.Amount.Amount)

/// Die Prüfung aus dem ersten Kriterium: nach dem Abruf die drei Ereignisse und kein `EntryHeldAsPossibleDuplicate`,
/// Import und Partnerseite gegenseitig ganze Partner, BBs Gegenbuchung weggenommen, Saldo des Zielkontos unverändert.
let expectReplaced (pair: SeededPair) (imported: EntryId) (targetAccount: LedgerAccountId) (balanceBefore: decimal) : unit =
    let types = eventTypesOf imported
    Expecto.Expect.contains types "EntryTookOverTransferCounterpartOnImport" "am Import: als andere Seite übernommen"
    Expecto.Expect.isFalse (List.contains "EntryHeldAsPossibleDuplicate" types) "kein „doppelt?“"
    Expecto.Expect.equal (eventTypesOf pair.Counterpart |> List.last) "TransferCounterpartRemovedInBb" "an der Gegenbuchung: weggenommen"
    Expecto.Expect.equal (eventTypesOf pair.Partner |> List.last) "TransferCounterpartReplacedOnImport" "an der Partnerseite: umgehängt"
    let import, partner, counterpart = entryOf imported, entryOf pair.Partner, entryOf pair.Counterpart
    Expecto.Expect.equal ((wholeTransferPartner import (Some partner)) |> Option.map (fun e -> e.Id)) (Some pair.Partner) "Import → Partnerseite"
    Expecto.Expect.equal ((wholeTransferPartner partner (Some import)) |> Option.map (fun e -> e.Id)) (Some imported) "Partnerseite → Import"
    Expecto.Expect.equal counterpart.Removal (Some (CounterpartRemovedInBb ReplacedByImport)) "Gegenbuchung ersetzt"
    Expecto.Expect.equal (balanceOf targetAccount) balanceBefore "Saldo des Zielkontos wie vor dem Abruf"
