module LedgerTransferPairTests

// Gegenbuchung eines Übertrags in BB (ledger-g6x1m, ADR 0112 Punkt 5), reine Domäne: Codec (Version 1 von
// `EntryTransferTargetSetInBb` liest sich unverändert), `apply` der neuen Ereignisse, die Planung `transferPairEvents`
// je Handlung und Seite. Die Befehle mit YNAB-Ziel samt Spiegel-Läufen und Fake-YNAB sind mit dem Spiegel entfallen
// (ledger-wy10y, ADR 0119); die Befehle ohne Ziel prüft `LedgerTransferPairWithoutYnabTests`.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers

let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }
let private at = DateTime(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc)
let private day = DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc)

/// Eigene Kategorie-Id, sonst nirgends in `src/Tests`: die In-Memory-DB ist geteilt, eine gleiche Id mit anderem Namen
/// (vorher die von `food` in LedgerBookingCaptureTests) überschriebe den Namen.
let private catK : CategoryRef =
    { CategoryId = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000067e1"); CategoryName = "Haushalt Paar" }

let private unwrap (r: Result<'a, string>) : 'a =
    match r with
    | Ok v -> v
    | Error e -> failtest $"Befehl sollte gelingen, war: {e}"

let private run (a: Async<'a>) : 'a = Async.RunSynchronously a

// ============================================
// Domäne
// ============================================

let private sourceEntry () : Entry =
    let id = newEntryId ()
    apply None {
        EntryId = id; OccurredAt = at; Actor = YnabMirror
        Body =
            EntryObservedInYnab {
                AccountId = LedgerAccountId (Guid.NewGuid()); YnabTransactionId = "ynab-rein"; ImportId = None; Date = day
                Amount = eur -50m; Payee = Some "Automat"; Memo = Some "Bargeld"; Category = Some catK; Splits = []
                Cleared = Cleared; TransferAccountId = None; TransferYnabTransactionId = None; Approved = true
                FlagColor = None; FlagName = None } }

[<Tests>]
let pairDomainTests =
    testList "Gegenbuchung in BB: Domäne (ledger-g6x1m)" [

        // Replay-Test mit echtem Version-1-Literal: so steht ein vor ledger-g6x1m gesetzter Übertrag im Log.
        testCase "Version 1 von EntryTransferTargetSetInBb liest sich unverändert, ohne andere Seite in BB" <| fun () ->
            let v1 =
                """{"oldCategory":{"categoryId":"0195c000-0000-7000-8000-0000000067e1","categoryName":"Haushalt Paar"},"oldPayee":"Automat","oldTransferAccountId":null,"newTransferAccountId":"0195c000-0000-7000-8000-0000000000b1","newTransferAccountName":"Bar","transferPayeeId":"payee-bar","newPayee":"Transfer : Bar"}"""
            // ADR 0118: das YNAB-Ziel der Version 1 löst der Decoder übers Kassenbuch-Konto auf.
            let bar = Shared.Domain.LedgerAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000000b2")
            let resolve (YnabAccountId g) = if g = Guid.Parse "0195c000-0000-7000-8000-0000000000b1" then Some bar else None
            match decodePayload resolve "EntryTransferTargetSetInBb" 1 v1 with
            | Ok (EntryTransferTargetSetInBb p as body) ->
                Expect.equal p.TransferPayeeId (Some "payee-bar") "Übertrags-Payee"
                Expect.isNone p.CounterpartEntryId "keine andere Seite in BB"
                let source = sourceEntry ()
                let after = apply (Some source) { EntryId = source.Id; OccurredAt = at; Actor = romanInBb; Body = body }
                Expect.isNone after.TransferEntryId "wie vor ledger-g6x1m: ohne Gegenbuchung, bis der Spiegel YNABs verknüpft"
                Expect.equal after.TransferAccountId (Some bar) "Ziel als Kassenbuch-Konto"
                Expect.equal after.PayeeBeforeTransfer (Some "Automat") "Payee davor"
            | other -> failtest $"{other}"

        testCase "Version 2 und die neuen Ereignisse kommen unverändert aus dem Log zurück" <| fun () ->
            let bodies = [
                yield EntryTransferTargetSetInBb {
                    OldCategory = None; OldPayee = None; OldTransferAccountId = None
                    NewTransferAccountId = Shared.Domain.LedgerAccountId (Guid.NewGuid()); NewTransferAccountName = "Bar"
                    TransferPayeeId = Some "payee"; NewPayee = Some "Transfer : Bar"; CounterpartEntryId = Some (newEntryId ()) }
                yield EntryTransferTargetSetInBb {
                    OldCategory = None; OldPayee = None; OldTransferAccountId = None
                    NewTransferAccountId = Shared.Domain.LedgerAccountId (Guid.NewGuid()); NewTransferAccountName = "Bar"
                    TransferPayeeId = None; NewPayee = None; CounterpartEntryId = None }
                yield TransferCounterpartAddedInBb {
                    AccountId = LedgerAccountId (Guid.NewGuid()); PartnerEntryId = newEntryId ()
                    PartnerAccountId = Some (Shared.Domain.LedgerAccountId (Guid.NewGuid())); PartnerAccountName = "Giro"; Date = day
                    Amount = eur 50m; Payee = Some "Transfer : Giro"; Memo = None; Cleared = Uncleared; Approved = true }
                for reason in [ PartnerDeleted; PartnerDiscarded; TransferCleared ] do
                    yield
                        TransferCounterpartRemovedInBb { PartnerEntryId = newEntryId (); Reason = reason; Amount = eur 50m; Date = day }
                yield TransferCounterpartMovedInBb {
                    PartnerEntryId = newEntryId (); OldAccountId = LedgerAccountId (Guid.NewGuid())
                    NewAccountId = LedgerAccountId (Guid.NewGuid()); NewAccountName = "Tagesgeld" }
                yield TransferCounterpartRestoredInBb { PartnerEntryId = newEntryId () }
            ]
            for body in bodies do
                let decoded = decodePayload noYnabAccountResolution (eventTypeName body) (schemaVersion body) (encodePayload body)
                Expect.equal decoded (Ok body) $"{eventTypeName body}"
            // Der gespeicherte Name und die Version des jüngsten Ereignisses (ledger-w4r8t) stehen fest: ein Umbenennen
            // ließe alte Zeilen im Log unlesbar.
            let restored = TransferCounterpartRestoredInBb { PartnerEntryId = newEntryId () }
            Expect.equal (decodePayload noYnabAccountResolution "TransferCounterpartRestoredInBb" 1 (encodePayload restored)) (Ok restored) "gespeicherter Name"

        testCase "Übertrag gesetzt: die Gegenbuchung hat Gegenbetrag, Datum und Memo der Seite, Payee Transfer, ungeprüft, wartet" <| fun () ->
            let source = sourceEntry ()
            let counterpartId = newEntryId ()
            let target = LedgerAccountId (Guid.NewGuid())
            let giro = LedgerAccountId (Guid.NewGuid())
            let events = transferPairEvents (romanAt at) source None (CounterpartAdded (counterpartId, target, Some giro, "Giro"))
            Expect.equal (events |> List.map (fun e -> e.EntryId, e.Actor)) [ counterpartId, romanInBb ] "ein Ereignis an der neuen Seite"
            let y = replay events |> Option.get
            Expect.equal y.AccountId target "Konto des Ziels"
            Expect.equal y.Amount (eur 50m) "Gegenbetrag"
            Expect.equal y.Date day "Datum der Seite"
            Expect.equal y.Payee (Some "Transfer : Giro") "Payee"
            Expect.equal y.Memo (Some "Bargeld") "Memo der Seite"
            Expect.isTrue (needsReview y) "ungeprüft"
            Expect.equal y.TransferEntryId (Some source.Id) "zeigt auf die Seite"
            Expect.equal y.TransferAccountId (Some giro) "Gegenkonto"
            Expect.isTrue y.AwaitsCounterpartLink "wartet auf YNABs Gegenbuchung"
            Expect.isFalse y.LinkedToYnab "nicht verknüpft"
            let linked = apply (Some y) { EntryId = y.Id; OccurredAt = at; Actor = YnabMirror; Body = EntryLinkedToYnab { YnabTransactionId = "x" } }
            Expect.isFalse linked.AwaitsCounterpartLink "die Verknüpfung beendet das Warten"

        testCase "Planung an beiden Seiten gleich: verschieben, wegnehmen, Memo; ohne Änderung kein Ereignis" <| fun () ->
            let x0 = sourceEntry ()
            let yId = newEntryId ()
            let y0 =
                transferPairEvents (romanAt at) x0 None (CounterpartAdded (yId, LedgerAccountId (Guid.NewGuid()), None, "Giro"))
                |> replay |> Option.get
            let x = { x0 with TransferEntryId = Some yId; Category = None }
            let newAccount = LedgerAccountId (Guid.NewGuid())
            for side, other, label in [ x, y0, "an der Quelle"; y0, x, "an der Gegenbuchung" ] do
                match transferPairEvents (romanAt at) side (Some other) (CounterpartMoved (newAccount, "Tagesgeld")) with
                | [ e ] ->
                    Expect.equal e.EntryId other.Id $"{label}: Ereignis an der anderen Seite"
                    Expect.equal (apply (Some other) e).AccountId newAccount $"{label}: andere Seite im neuen Konto"
                | other -> failtest $"{label}: {other}"
                Expect.isEmpty (transferPairEvents (romanAt at) side (Some other) (CounterpartMoved (other.AccountId, "gleich"))) $"{label}: gleiches Konto"
                for reason in [ PartnerDeleted; PartnerDiscarded; TransferCleared ] do
                    match transferPairEvents (romanAt at) side (Some other) (CounterpartRemoved reason) with
                    | [ e ] ->
                        Expect.equal e.EntryId other.Id $"{label}: {reason} an der anderen Seite"
                        Expect.isTrue (apply (Some other) e).Removal.IsSome $"{label}: {reason} weggenommen"
                    | other -> failtest $"{label}: {other}"
                Expect.isEmpty (transferPairEvents (romanAt at) side None (CounterpartRemoved PartnerDeleted)) $"{label}: ohne andere Seite nichts"
                match transferPairEvents (romanAt at) side (Some other) (MemoFollowed (Some "neu")) with
                | [ e ] -> Expect.equal (apply (Some other) e).Memo (Some "neu") $"{label}: Memo an der anderen Seite"
                | other -> failtest $"{label}: {other}"
                Expect.isEmpty (transferPairEvents (romanAt at) side (Some other) (MemoFollowed other.Memo)) $"{label}: gleiches Memo"

        testCase "Partner ist nur die gegenseitig verknüpfte, ungeteilte, lebende andere Seite" <| fun () ->
            let x0 = sourceEntry ()
            let y = { sourceEntry () with TransferEntryId = Some x0.Id }
            let x = { x0 with TransferEntryId = Some y.Id }
            Expect.equal (wholeTransferPartner x (Some y)) (Some y) "gegenseitig"
            Expect.isNone (wholeTransferPartner x (Some { y with TransferEntryId = None })) "einseitig"
            Expect.isNone (wholeTransferPartner x (Some { y with Removal = Some DeletionObservedInYnab })) "gelöscht"
            let lines = [ { Target = ToCategory (catK.CategoryId, catK.CategoryName); Amount = eur -20m; Memo = None }
                          { Target = ToCategory (catK.CategoryId, catK.CategoryName); Amount = eur -30m; Memo = None } ]
            Expect.isNone (wholeTransferPartner { x with Splits = lines } (Some y)) "Gegenbuchung einer Split-Zeile ist kein Partner"

        // R1 gilt für beide Banken: der Befehlstest deckt Comdirect, hier die ING.
        testCase "Bankimport ist eine Buchung mit Comdirect- oder ING-Verknüpfung, eine nur mit YNAB verknüpfte nicht" <| fun () ->
            let id = newEntryId ()
            let link system value = { EntryId = id; System = system; Value = value }
            Expect.isTrue (isBankImport [ link YnabSystem "ynab-1"; link IngSystem "ing-ref" ]) "ING"
            Expect.isTrue (isBankImport [ link ComdirectSystem "comdirect-ref" ]) "Comdirect"
            Expect.isFalse (isBankImport [ link YnabSystem "ynab-1"; link ImportIdSystem "YNAB:1" ]) "nur YNAB"
    ]

// ============================================
// Befehle und Spiegel gegen das Fake-YNAB
// ============================================
