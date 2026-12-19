module LedgerTransferPairTests

// Gegenbuchung eines Übertrags in BB, Kern mit YNAB-Ziel (ledger-g6x1m, ADR 0112 Punkt 5).
//
// Gruppen:
//  * reine Domäne: Codec (Version 1 von `EntryTransferTargetSetInBb` liest sich unverändert), `apply` der neuen
//    Ereignisse, die Planung `transferPairEvents` je Handlung und Seite;
//  * Befehle und Spiegel gegen In-Memory-SQLite (Gruppe `TestGroups.InMemoryDb`) und ein kleines Fake-YNAB, das sich
//    so verhält, wie der Probelauf ledger-q5p0v es belegt: PUT und POST mit Übertrags-Payee legen die andere Seite an,
//    ein Zielwechsel verschiebt sie mit derselben Id, das Memo wird an beiden Seiten geführt, Aufheben und DELETE nehmen
//    die andere Seite mit, gelöschte Datensätze tragen `transfer_transaction_id` uneinheitlich;
//  * die Aufzählung der Folgen von Handlungen an wahlweise einer der beiden Seiten mit Spiegel-Läufen dazwischen
//    (Abschnitt 6 des Modells), mit einem Orakel, das nur das Fake-YNAB kennt.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers
open Server.YnabObservations
open Server.YnabClient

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

let private seedCategories () =
    upsertCategories [ { Id = catK.CategoryId; Name = catK.CategoryName; GroupName = "Alltag"; Available = None; Hidden = false } ]
    |> run

// ============================================
// Fake-YNAB
// ============================================

/// Eine Buchung im Fake-YNAB.
type private FakeTx = {
    Id: string
    Account: YnabAccountId
    Date: DateTime
    Amount: decimal
    Payee: string option
    Memo: string option
    Category: CategoryRef option
    TransferAccount: YnabAccountId option
    TransferTx: string option
    Deleted: bool
    Cleared: ClearedState
    Approved: bool
    ImportId: string option
    Knowledge: int64
}

/// Ein kleines YNAB mit drei Konten und Delta-Abruf. Verhalten nach dem Probelauf ledger-q5p0v.
type private FakeYnab(accounts: (YnabAccountId * string) list) =
    let mutable txs : Map<string, FakeTx> = Map.empty
    let mutable order : string list = []
    let mutable knowledge = 0L
    let bump () =
        knowledge <- knowledge + 1L
        knowledge
    let nameOf (account: YnabAccountId) = accounts |> List.find (fun (a, _) -> a = account) |> snd
    let save (tx: FakeTx) =
        txs <- Map.add tx.Id { tx with Knowledge = bump () } txs
        if not (List.contains tx.Id order) then order <- order @ [ tx.Id ]
    let notFound = Error (YnabError.InvalidResponse "404 Transaction not found")

    /// Liefert der Abruf YNABs Gegenbuchung vor der Quelle?
    member val CounterpartsFirst = false with get, set
    member val BudgetId = YnabBudgetId $"budget-g6x1m-{Guid.NewGuid()}"
    member _.PayeeIdOf(account: YnabAccountId) = let (YnabAccountId g) = account in $"payee-{g}"
    member this.AccountOfPayee(payee: string) = accounts |> List.map fst |> List.find (fun a -> this.PayeeIdOf a = payee)
    member _.Tx(id: string) = Map.find id txs
    member _.All = txs |> Map.toList |> List.map snd
    member _.Live(account: YnabAccountId) = txs |> Map.toList |> List.map snd |> List.filter (fun t -> t.Account = account && not t.Deleted)
    /// Ändert eine Buchung von Hand (Abweichung in YNAB, F2).
    member _.Edit(id: string, change: FakeTx -> FakeTx) = save (change (Map.find id txs))

    member _.Create(account, amount: decimal, payee, memo, category, importId) : string =
        let id = $"ynab-g6x1m-{Guid.NewGuid()}"
        save
            { Id = id; Account = account; Date = day; Amount = amount; Payee = payee; Memo = memo; Category = category
              TransferAccount = None; TransferTx = None; Deleted = false; Cleared = Cleared; Approved = true
              ImportId = importId; Knowledge = 0L }
        id

    /// PUT mit Übertrags-Payee oder zurück auf eine Kategorie (Probelauf ledger-q5p0v).
    member this.Transfer(id: string, write: TransferWrite) : YnabResult<unit> =
        match Map.tryFind id txs with
        | None -> notFound
        | Some tx when tx.Deleted -> notFound
        | Some tx ->
            let partner = tx.TransferTx |> Option.bind (fun p -> Map.tryFind p txs) |> Option.filter (fun p -> not p.Deleted)
            match write with
            | MakeTransfer payeeId ->
                let target = this.AccountOfPayee payeeId
                match partner with
                | Some p ->
                    // Zielwechsel: die andere Seite zieht mit derselben Id ins neue Konto.
                    save { p with Account = target }
                    save { tx with TransferAccount = Some target; Payee = Some (transferPayeeOf (nameOf target)) }
                | None ->
                    let counterpartId = $"ynab-g6x1m-gegen-{Guid.NewGuid()}"
                    save
                        { tx with
                            Category = None
                            TransferAccount = Some target
                            TransferTx = Some counterpartId
                            Payee = Some (transferPayeeOf (nameOf target)) }
                    save
                        { Id = counterpartId; Account = target; Date = tx.Date; Amount = -tx.Amount
                          Payee = Some (transferPayeeOf (nameOf tx.Account)); Memo = tx.Memo; Category = None
                          TransferAccount = Some tx.Account; TransferTx = Some id; Deleted = false; Cleared = Uncleared
                          Approved = true; ImportId = None; Knowledge = 0L }
                Ok ()
            | BackToCategory (categoryId, payee) ->
                save
                    { tx with
                        Category = categoryId |> Option.map (fun c -> { catK with CategoryId = c })
                        Payee = payee
                        TransferAccount = None
                        TransferTx = None }
                // Die andere Seite ist danach gelöscht, ohne Payee und ohne Verweis.
                partner |> Option.iter (fun p -> save { p with Deleted = true; Payee = None; TransferTx = None })
                Ok ()

    /// DELETE: die direkt gelöschte Seite ohne Verweis, die mitgelöschte mit.
    member _.Delete(id: string) : YnabResult<unit> =
        match Map.tryFind id txs with
        | None -> notFound
        | Some tx when tx.Deleted -> notFound
        | Some tx ->
            let partner = tx.TransferTx |> Option.bind (fun p -> Map.tryFind p txs) |> Option.filter (fun p -> not p.Deleted)
            save { tx with Deleted = true; TransferTx = None }
            partner |> Option.iter (fun p -> save { p with Deleted = true })
            Ok ()

    /// Memo an einer Seite: YNAB führt es an der anderen nach.
    member _.SetMemo(id: string, memo: string option) : YnabResult<unit> =
        match Map.tryFind id txs with
        | None -> notFound
        | Some tx when tx.Deleted -> notFound
        | Some tx ->
            save { tx with Memo = memo }
            tx.TransferTx
            |> Option.bind (fun p -> Map.tryFind p txs)
            |> Option.filter (fun p -> not p.Deleted)
            |> Option.iter (fun p -> save { p with Memo = memo })
            Ok ()

    /// POST einer Neuen Buchung, mit Übertrags-Payee als Übertrag.
    member this.Post(account: YnabAccountId, transferPayee: string option, request: ManualTransactionRequest) : string =
        let amount = if request.IsOutflow then -request.Amount else request.Amount
        let payee = if String.IsNullOrEmpty request.PayeeName then None else Some request.PayeeName
        let id = this.Create(account, amount, payee, request.Memo, None, None)
        // Eine erfasste Buchung sendet weder `cleared` noch `approved` (ADR 0032).
        this.Edit(id, fun t -> { t with Cleared = Uncleared; Approved = false })
        match transferPayee with
        | Some payeeId -> this.Transfer(id, MakeTransfer payeeId) |> ignore
        | None -> ()
        id

    member this.Observations(since: int64 option) : YnabObservation list =
        let changed =
            order
            |> List.map (fun id -> Map.find id txs)
            |> List.filter (fun t -> match since with Some k -> t.Knowledge > k | None -> true)
        let ordered =
            if this.CounterpartsFirst then
                (changed |> List.filter (fun t -> t.Id.StartsWith "ynab-g6x1m-gegen"))
                @ (changed |> List.filter (fun t -> not (t.Id.StartsWith "ynab-g6x1m-gegen")))
            else changed
        ordered
        |> List.map (fun t ->
            { YnabTransactionId = t.Id; AccountId = t.Account; ImportId = t.ImportId; Date = t.Date; Amount = eur t.Amount
              Payee = t.Payee; Memo = t.Memo; Category = t.Category; Splits = []; MatchedYnabTransactionId = None
              SplitTransfers = []; Cleared = t.Cleared; TransferAccountId = t.TransferAccount
              TransferYnabTransactionId = t.TransferTx; Deleted = t.Deleted; Approved = t.Approved
              FlagColor = None; FlagName = None })

    member this.Fetchers : MirrorFetchers = {
        emptyMirrorFetchers with
            FetchAccounts =
                fun _ ->
                    async.Return (
                        Ok {
                            Accounts =
                                accounts
                                |> List.map (fun (a, name) ->
                                    { AccountId = a; Name = name; Closed = false; Deleted = false; TransferPayeeId = Some (this.PayeeIdOf a) })
                            ServerKnowledge = knowledge })
            FetchTransactions = fun since -> async { return Ok { Observations = this.Observations since; ServerKnowledge = knowledge } }
    }

    member this.TransferTools : TransferWriteTools =
        { Push = fun id write -> async { return this.Transfer(id, write) }
          FetchPayees = fun () -> async { return Error (YnabError.NetworkError "keine Payees im Test") } }

/// Drei Konten A, B, C mit eindeutigen Namen, im Fake und nach dem ersten Lauf in `ledger_accounts`.
type private Setup = {
    Fake: FakeYnab
    A: YnabAccountId
    B: YnabAccountId
    C: YnabAccountId
    Log: ResizeArray<string>
}

let private mirror (setup: Setup) : MirrorRunSummary =
    runMirrorWith setup.Log.Add at setup.Fake.Fetchers setup.Fake.BudgetId |> run |> unwrap

let private ledgerOf (account: YnabAccountId) : LedgerAccountId =
    (findAccountByYnabAccountId account |> run |> Option.get).Id

let private freshSetup () : Setup =
    let suffix = Guid.NewGuid().ToString("N").Substring(0, 6)
    let a, b, c = YnabAccountId (Guid.NewGuid()), YnabAccountId (Guid.NewGuid()), YnabAccountId (Guid.NewGuid())
    let fake = FakeYnab [ a, $"Giro {suffix}"; b, $"Bar {suffix}"; c, $"Tagesgeld {suffix}" ]
    let setup = { Fake = fake; A = a; B = b; C = c; Log = ResizeArray() }
    mirror setup |> ignore
    setup

let private nameOf (setup: Setup) (account: YnabAccountId) : string =
    (findAccountByYnabAccountId account |> run |> Option.get).Name

/// Eine normale Buchung in A, aus YNAB gespiegelt: Payee, Kategorie, Memo.
let private seedSource (setup: Setup) : EntryId * string =
    let ynabId = setup.Fake.Create(setup.A, -50m, Some $"Automat {Guid.NewGuid()}", Some "Bargeld", Some catK, None)
    mirror setup |> ignore
    findEntryByLink YnabSystem ynabId |> run |> Option.get, ynabId

let private entryOf (entryId: EntryId) : Entry = loadEntry entryId |> run |> Option.get

let private eventTypesOf (entryId: EntryId) : string list =
    loadEventsForEntry entryId |> run |> List.map (fun r -> r.EventType)

let private historyOf (entryId: EntryId) : string list =
    let (EntryId g) = entryId
    Ledger.QueryHandlers.getEntryHistory g |> run |> List.map (fun l -> l.Description)

let private liveIn (account: YnabAccountId) : Entry list =
    loadEntriesForAccount (ledgerOf account) |> run |> List.filter (fun e -> e.Removal.IsNone)

let private balanceOf (entries: Entry list) : decimal = entries |> List.sumBy (fun e -> e.Amount.Amount)

let private ynabIdOf (entryId: EntryId) : string option = linksForEntry entryId |> run |> currentYnabTransactionId

let private setTarget (setup: Setup) (entryId: EntryId) (target: YnabAccountId) =
    setEntryTransfer at (Some setup.Fake.TransferTools) ignore entryId target |> run

let private clear (setup: Setup) (entryId: EntryId) =
    setEntryCategory at (Some (fun _ _ -> async { return Ok () })) (Some setup.Fake.TransferTools) entryId (Some catK.CategoryId)
    |> run

let private delete (setup: Setup) (entryId: EntryId) =
    deleteEntry at (Some (fun id -> async { return setup.Fake.Delete id })) ignore entryId |> run

let private memoPush (setup: Setup) : MemoPush = fun id memo -> async { return setup.Fake.SetMemo(id, memo) }

let private setMemo (setup: Setup) (entryId: EntryId) (text: string) =
    setEntryMemo at (Some (memoPush setup)) entryId text |> run

/// Das Orakel (Abschnitt 6 des Modells), unabhängig vom getesteten Code: je Konto sind Zahl und Saldo der lebenden
/// Buchungen in BB gleich dem Fake-YNAB, und jede lebende BB-Buchung ist mit genau einer lebenden YNAB-Buchung desselben
/// Kontos verknüpft, keine YNAB-Buchung mit zweien.
let private expectMatchesYnab (setup: Setup) (label: string) =
    let mutable seen = Set.empty
    for account in [ setup.A; setup.B; setup.C ] do
        let bb = liveIn account
        let ynab = setup.Fake.Live account
        Expect.equal bb.Length ynab.Length $"{label}: Zahl der lebenden Buchungen in {nameOf setup account}"
        Expect.equal (balanceOf bb) (ynab |> List.sumBy (fun t -> t.Amount)) $"{label}: Saldo {nameOf setup account}"
        let liveIds = ynab |> List.map (fun t -> t.Id) |> Set.ofList
        for e in bb do
            match ynabIdOf e.Id with
            | Some id ->
                Expect.isTrue (liveIds.Contains id) $"{label}: BB-Buchung in {nameOf setup account} ist mit einer lebenden YNAB-Buchung dort verknüpft"
                Expect.isFalse (seen.Contains id) $"{label}: YNAB-Buchung {id} mit zwei BB-Buchungen verknüpft"
                seen <- seen.Add id
            | None -> failtest $"{label}: BB-Buchung in {nameOf setup account} ohne YNAB-Verknüpfung"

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
            let bar = Ledger.Events.LedgerAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000000b2")
            let resolve (YnabAccountId g) = if g = Guid.Parse "0195c000-0000-7000-8000-0000000000b1" then Some bar else None
            match decodePayload resolve "EntryTransferTargetSetInBb" 1 v1 with
            | Ok (EntryTransferTargetSetInBb p as body) ->
                Expect.equal p.TransferPayeeId (Some "payee-bar") "Übertrags-Payee"
                Expect.isNone p.CounterpartEntryId "keine andere Seite in BB"
                let source = sourceEntry ()
                let after = apply (Some source) { EntryId = source.Id; OccurredAt = at; Actor = UserInBb; Body = body }
                Expect.isNone after.TransferEntryId "wie vor ledger-g6x1m: ohne Gegenbuchung, bis der Spiegel YNABs verknüpft"
                Expect.equal after.TransferAccountId (Some bar) "Ziel als Kassenbuch-Konto"
                Expect.equal after.PayeeBeforeTransfer (Some "Automat") "Payee davor"
            | other -> failtest $"{other}"

        testCase "Version 2 und die neuen Ereignisse kommen unverändert aus dem Log zurück" <| fun () ->
            let bodies = [
                yield EntryTransferTargetSetInBb {
                    OldCategory = None; OldPayee = None; OldTransferAccountId = None
                    NewTransferAccountId = Ledger.Events.LedgerAccountId (Guid.NewGuid()); NewTransferAccountName = "Bar"
                    TransferPayeeId = Some "payee"; NewPayee = Some "Transfer : Bar"; CounterpartEntryId = Some (newEntryId ()) }
                yield EntryTransferTargetSetInBb {
                    OldCategory = None; OldPayee = None; OldTransferAccountId = None
                    NewTransferAccountId = Ledger.Events.LedgerAccountId (Guid.NewGuid()); NewTransferAccountName = "Bar"
                    TransferPayeeId = None; NewPayee = None; CounterpartEntryId = None }
                yield TransferCounterpartAddedInBb {
                    AccountId = LedgerAccountId (Guid.NewGuid()); PartnerEntryId = newEntryId ()
                    PartnerAccountId = Some (Ledger.Events.LedgerAccountId (Guid.NewGuid())); PartnerAccountName = "Giro"; Date = day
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
            let giroYnab = LedgerAccountId (Guid.NewGuid())
            let events = transferPairEvents at source None (CounterpartAdded (counterpartId, target, Some giroYnab, "Giro"))
            Expect.equal (events |> List.map (fun e -> e.EntryId, e.Actor)) [ counterpartId, UserInBb ] "ein Ereignis an der neuen Seite"
            let y = replay events |> Option.get
            Expect.equal y.AccountId target "Konto des Ziels"
            Expect.equal y.Amount (eur 50m) "Gegenbetrag"
            Expect.equal y.Date day "Datum der Seite"
            Expect.equal y.Payee (Some "Transfer : Giro") "Payee"
            Expect.equal y.Memo (Some "Bargeld") "Memo der Seite"
            Expect.isTrue (needsReview y) "ungeprüft"
            Expect.equal y.TransferEntryId (Some source.Id) "zeigt auf die Seite"
            Expect.equal y.TransferAccountId (Some giroYnab) "Gegenkonto"
            Expect.isTrue y.AwaitsCounterpartLink "wartet auf YNABs Gegenbuchung"
            Expect.isFalse y.LinkedToYnab "nicht verknüpft"
            let linked = apply (Some y) { EntryId = y.Id; OccurredAt = at; Actor = YnabMirror; Body = EntryLinkedToYnab { YnabTransactionId = "x" } }
            Expect.isFalse linked.AwaitsCounterpartLink "die Verknüpfung beendet das Warten"

        testCase "Planung an beiden Seiten gleich: verschieben, wegnehmen, Memo; ohne Änderung kein Ereignis" <| fun () ->
            let x0 = sourceEntry ()
            let yId = newEntryId ()
            let y0 =
                transferPairEvents at x0 None (CounterpartAdded (yId, LedgerAccountId (Guid.NewGuid()), None, "Giro"))
                |> replay |> Option.get
            let x = { x0 with TransferEntryId = Some yId; Category = None }
            let newAccount = LedgerAccountId (Guid.NewGuid())
            for side, other, label in [ x, y0, "an der Quelle"; y0, x, "an der Gegenbuchung" ] do
                match transferPairEvents at side (Some other) (CounterpartMoved (newAccount, "Tagesgeld")) with
                | [ e ] ->
                    Expect.equal e.EntryId other.Id $"{label}: Ereignis an der anderen Seite"
                    Expect.equal (apply (Some other) e).AccountId newAccount $"{label}: andere Seite im neuen Konto"
                | other -> failtest $"{label}: {other}"
                Expect.isEmpty (transferPairEvents at side (Some other) (CounterpartMoved (other.AccountId, "gleich"))) $"{label}: gleiches Konto"
                for reason in [ PartnerDeleted; PartnerDiscarded; TransferCleared ] do
                    match transferPairEvents at side (Some other) (CounterpartRemoved reason) with
                    | [ e ] ->
                        Expect.equal e.EntryId other.Id $"{label}: {reason} an der anderen Seite"
                        Expect.isTrue (apply (Some other) e).Removal.IsSome $"{label}: {reason} weggenommen"
                    | other -> failtest $"{label}: {other}"
                Expect.isEmpty (transferPairEvents at side None (CounterpartRemoved PartnerDeleted)) $"{label}: ohne andere Seite nichts"
                match transferPairEvents at side (Some other) (MemoFollowed (Some "neu")) with
                | [ e ] -> Expect.equal (apply (Some other) e).Memo (Some "neu") $"{label}: Memo an der anderen Seite"
                | other -> failtest $"{label}: {other}"
                Expect.isEmpty (transferPairEvents at side (Some other) (MemoFollowed other.Memo)) $"{label}: gleiches Memo"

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

[<Tests>]
let pairCommandTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            seedCategories ()
            body ())

    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`); jeder Fall legt eigene Konten mit eindeutigen Namen und ein
    // eigenes Budget an, der Spiegel-Lauf schreibt dessen `server_knowledge` und den Lauf-Status.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Gegenbuchung in BB: Befehle und Spiegel (ledger-g6x1m)" [

        testCase "Übertrag im Detail setzen: die Gegenbuchung steht sofort im Zielkonto, nach dem Lauf genau eine, verknüpft" <| fun () ->
            let setup = freshSetup ()
            let x, xYnab = seedSource setup
            let mutable mirrorTriggered = 0
            let outcome =
                setEntryTransfer at (Some setup.Fake.TransferTools) (fun () -> mirrorTriggered <- mirrorTriggered + 1) x setup.B
                |> run |> unwrap
            Expect.equal outcome.WriteBack CategorySent "gesendet"
            Expect.equal mirrorTriggered 1 "F4: der Spiegel ist angestoßen"
            let inB = liveIn setup.B
            Expect.equal inB.Length 1 "sofort eine Buchung in B"
            let y = inB.Head
            Expect.equal y.Amount (eur 50m) "Gegenbetrag"
            Expect.equal y.Date day "Datum der Quelle"
            Expect.equal y.Payee (Some $"Transfer : {nameOf setup setup.A}") "Payee Transfer : A"
            Expect.equal y.Memo (Some "Bargeld") "Memo der Quelle"
            Expect.isTrue (needsReview y) "ungeprüft"
            Expect.equal (entryOf x).TransferEntryId (Some y.Id) "Quelle zeigt auf die Gegenbuchung"
            Expect.equal y.TransferEntryId (Some x) "Gegenbuchung zeigt auf die Quelle"
            Expect.equal (balanceOf (liveIn setup.A)) -50m "Saldo A"
            Expect.equal (balanceOf inB) 50m "Saldo B"
            Expect.equal (eventTypesOf y.Id) [ "TransferCounterpartAddedInBb" ] "entstanden als Gegenbuchung aus BB"
            Expect.contains (historyOf y.Id) $"In BB als Gegenbuchung angelegt: Übertrag mit {nameOf setup setup.A}" "Historie nennt das Anlegen"
            let summary = mirror setup
            Expect.equal summary.NewEntries 0 "keine zweite Buchung"
            let yYnab = (setup.Fake.Tx xYnab).TransferTx |> Option.get
            Expect.equal (ynabIdOf y.Id) (Some yYnab) "mit YNABs Gegenbuchung verknüpft"
            Expect.equal (eventTypesOf y.Id) [ "TransferCounterpartAddedInBb"; "EntryLinkedToYnab" ] "nur die Verknüpfung, YNABs Stand gleicht BBs"
            expectMatchesYnab setup "nach dem Lauf"
            let before = eventTypesOf y.Id @ eventTypesOf x
            mirror setup |> ignore
            Expect.equal (eventTypesOf y.Id @ eventTypesOf x) before "zweiter Lauf: keine Ereignisse"

        testCase "F4: kein Anstoß bei gescheitertem PUT und bei unverändertem Ziel" <| fun () ->
            let setup = freshSetup ()
            let x, _ = seedSource setup
            let mutable triggered = 0
            let failing = { setup.Fake.TransferTools with Push = fun _ _ -> async { return Error (YnabError.NetworkError "weg") } }
            setEntryTransfer at (Some failing) (fun () -> triggered <- triggered + 1) x setup.B |> run |> unwrap |> ignore
            Expect.equal triggered 0 "gescheitert: kein Anstoß"
            let ok = setup.Fake.TransferTools
            setEntryTransfer at (Some ok) (fun () -> triggered <- triggered + 1) x setup.B |> run |> unwrap |> ignore
            Expect.equal triggered 0 "dasselbe Ziel: kein Ereignis, kein Anstoß"

        // ledger-g4d0b: das Verbinden mit einer vorhandenen Buchung gibt es nur ohne YNAB-Ziel (YNABs API legt beim Setzen
        // stets eine neue Gegenbuchung an).
        testCase "mit YNAB-Ziel verbindet BB nie, auch wenn im Zielkonto eine passende Buchung steht" <| fun () ->
            let setup = freshSetup ()
            let x, _ = seedSource setup
            let fitting = setup.Fake.Create(setup.B, 50m, Some "Bank Eingang", None, None, None)
            mirror setup |> ignore
            let fittingId = findEntryByLink YnabSystem fitting |> run |> Option.get
            let before = eventTypesOf fittingId
            let outcome = setTarget setup x setup.B |> unwrap
            Expect.isNone outcome.LinkedCounterpartDate "nicht verbunden"
            let counterpart = (entryOf x).TransferEntryId |> Option.get
            Expect.notEqual counterpart fittingId "zeigt auf eine neue Gegenbuchung"
            Expect.equal (eventTypesOf counterpart) [ "TransferCounterpartAddedInBb" ] "neu angelegt"
            Expect.equal (eventTypesOf fittingId) before "die passende Buchung bleibt unberührt"
            Expect.equal (liveIn setup.B).Length 2 "zwei Buchungen in B"

        // Regressionstest (Review nach ledger-g6x1m): Ohne Payee an der Quelle hielt „Erneut senden“ den Fehlschlag für
        // einen Kategorie-Fehlschlag und schickte `category_id = null`; YNAB legte keine Gegenbuchung an, die in BB wartete
        // für immer, der Saldo von B war falsch. Mit Payee deckt der Fall den Zustand der Gegenbuchung nach gescheitertem PUT.
        testCase "scheitert der PUT beim Setzen, wartet die Gegenbuchung; nach Erneut senden und dem Lauf genau eine, verknüpft" <| fun () ->
            for withPayee in [ true; false ] do
                let label = if withPayee then "mit Payee" else "ohne Payee"
                let setup = freshSetup ()
                let payee = if withPayee then Some $"Automat {Guid.NewGuid()}" else None
                let xYnab = setup.Fake.Create(setup.A, -50m, payee, Some "Bargeld", Some catK, None)
                mirror setup |> ignore
                let x = findEntryByLink YnabSystem xYnab |> run |> Option.get
                let failing = { setup.Fake.TransferTools with Push = fun _ _ -> async { return Error (YnabError.NetworkError "weg") } }
                match (setEntryTransfer at (Some failing) ignore x setup.B |> run |> unwrap).WriteBack with
                | CategorySendFailed _ -> ()
                | other -> failtest $"{label}: erwartet Fehlschlag, war {other}"
                let y = (entryOf x).TransferEntryId |> Option.get
                Expect.equal (liveIn setup.B |> List.map (fun e -> e.Id)) [ y ] $"{label}: die Gegenbuchung steht in B"
                Expect.isTrue (entryOf y).AwaitsCounterpartLink $"{label}: sie wartet auf YNABs"
                Expect.isEmpty (setup.Fake.Live setup.B) $"{label}: YNAB hat keine Gegenbuchung"
                mirror setup |> ignore
                Expect.isTrue (entryOf y).AwaitsCounterpartLink $"{label}: der Lauf ändert daran nichts"
                let categoryPush : CategoryPush =
                    fun id category ->
                        async {
                            setup.Fake.Edit(id, fun t -> { t with Category = category |> Option.map (fun c -> { catK with CategoryId = c }) })
                            return Ok ()
                        }
                let error = YnabError.NetworkError "kein Split im Test"
                let noSplit : SplitWriteTools =
                    { IsTrackingAccount = fun _ -> async { return Error error }
                      PutCategory = fun _ _ -> async { return Error error }
                      PutSplits = fun _ _ -> async { return Error error }
                      Delete = fun _ -> async { return Error error }
                      Create = fun _ -> async { return Error error }
                      TriggerMirror = ignore }
                let retried =
                    retryCategorizationOrSplitWriteBack at (Some categoryPush) (Some noSplit) (Some setup.Fake.TransferTools) x
                    |> run |> unwrap
                Expect.equal retried CategorySent $"{label}: gesendet"
                Expect.isSome (setup.Fake.Tx xYnab).TransferTx $"{label}: YNAB hat den Übertrag"
                mirror setup |> ignore
                Expect.equal (liveIn setup.B |> List.map (fun e -> e.Id)) [ y ] $"{label}: genau eine in B"
                Expect.equal (ynabIdOf y) (setup.Fake.Tx xYnab).TransferTx $"{label}: mit YNABs Gegenbuchung verknüpft"
                expectMatchesYnab setup label

        testCase "Neue Buchung als Übertrag: Gegenbuchung sofort; Lauf mit Gegenbuchung vor der Quelle und verlorener POST-Antwort ergibt eine" <| fun () ->
            for lostAnswer in [ false; true ] do
                let setup = freshSetup ()
                setup.Fake.CounterpartsFirst <- true
                let mutable posted = None
                let tools : LedgerBookingTools = {
                    LedgerAccounts = loadAccounts
                    ImportAccount = fun () -> async { return None }
                    TransferAccounts = loadTransferAccounts
                    FetchPayees = Some (fun () -> async { return Error (YnabError.NetworkError "keine") })
                    ResolveCategory = fun _ -> async { return Error "keine Kategorie im Test" }
                    Push =
                        Some (fun account payee request ->
                            async {
                                let id = setup.Fake.Post(account, payee, request)
                                posted <- Some id
                                return if lostAnswer then Error (YnabError.NetworkError "Antwort verloren") else Ok id
                            })
                    TriggerMirror = ignore }
                let request : LedgerBookingRequest = {
                    AccountId = (let (LedgerAccountId g) = ledgerOf setup.A in g)
                    Amount = 20m; IsOutflow = true; PayeeName = $"Abhebung {Guid.NewGuid()}"
                    Target = Some (BookAsTransfer setup.B); Date = day; Memo = Some "Automat" }
                let created = addLedgerBooking at (newEntryId ()) tools request |> run |> unwrap
                let label = if lostAnswer then "Antwort verloren" else "Antwort da"
                let x = EntryId created.EntryId
                let inB = liveIn setup.B
                Expect.equal inB.Length 1 $"{label}: sofort eine Buchung in B"
                Expect.equal inB.Head.Amount (eur 20m) $"{label}: Gegenbetrag"
                Expect.equal inB.Head.Memo (Some "Automat") $"{label}: Memo"
                Expect.equal inB.Head.Payee (Some $"Transfer : {nameOf setup setup.A}") $"{label}: Payee Transfer : A"
                Expect.equal inB.Head.Date day $"{label}: Datum der Quelle"
                Expect.isTrue (needsReview inB.Head) $"{label}: ungeprüft"
                Expect.equal (entryOf x).TransferEntryId (Some inB.Head.Id) $"{label}: verknüpft"
                Expect.equal (eventTypesOf x) ([ "CashExpenseAdded"; "EntryTransferTargetSetInBb" ] @ (if lostAnswer then [ "EntryPushToYnabFailed" ] else [ "EntryLinkedToYnab" ])) $"{label}: Quelle"
                mirror setup |> ignore
                Expect.equal (ynabIdOf x) posted $"{label}: Quelle verknüpft"
                expectMatchesYnab setup label

        testCase "YNABs Gegenbuchung weicht in Betrag und Datum ab: trotzdem verknüpft, YNABs Stand als Beobachtung, Log nennt es" <| fun () ->
            let setup = freshSetup ()
            let x, xYnab = seedSource setup
            setTarget setup x setup.B |> unwrap |> ignore
            let y = (entryOf x).TransferEntryId |> Option.get
            let yYnab = (setup.Fake.Tx xYnab).TransferTx |> Option.get
            setup.Fake.Edit(yYnab, fun t -> { t with Amount = 49m; Date = day.AddDays 1.0 })
            mirror setup |> ignore
            Expect.equal (ynabIdOf y) (Some yYnab) "verknüpft"
            Expect.equal (entryOf y).Amount (eur 49m) "YNABs Betrag gilt"
            Expect.equal (entryOf y).Date (day.AddDays 1.0) "YNABs Datum gilt"
            Expect.contains (eventTypesOf y) "EntryDetailsChangeObservedInYnab" "Beobachtung in der Historie"
            Expect.isTrue (setup.Log |> Seq.exists (fun l -> l.Contains "mit Abweichung" && l.Contains yYnab)) "Log-Zeile"
            Expect.hasLength (liveIn setup.B) 1 "keine Dublette"

        testCase "Löschen an jeder Seite nimmt die andere im selben Schritt weg; nach dem Lauf keine Dublette, keine verwaiste" <| fun () ->
            for atCounterpart in [ false; true ] do
                let setup = freshSetup ()
                let x, _ = seedSource setup
                setTarget setup x setup.B |> unwrap |> ignore
                mirror setup |> ignore
                let y = (entryOf x).TransferEntryId |> Option.get
                let actor, other = if atCounterpart then y, x else x, y
                let label = if atCounterpart then "an der Gegenbuchung" else "an der Quelle"
                let actorYnab = ynabIdOf actor |> Option.get
                let mutable deletes = []
                deleteEntry at (Some (fun id -> async { deletes <- deletes @ [ id ]; return setup.Fake.Delete id })) ignore actor
                |> run |> unwrap
                Expect.equal deletes [ actorYnab ] $"{label}: genau ein DELETE an der handelnden Seite"
                Expect.isTrue (entryOf other).Removal.IsSome $"{label}: andere Seite weggenommen"
                Expect.equal (eventTypesOf other |> List.last) "TransferCounterpartRemovedInBb" $"{label}: Ereignis"
                Expect.contains (historyOf other) "In BB weggenommen: die andere Seite des Übertrags ist gelöscht" $"{label}: Historie"
                mirror setup |> ignore
                expectMatchesYnab setup label

        testCase "Löschen, bevor YNABs Gegenbuchung verknüpft ist: der Lauf legt sie nicht neu an" <| fun () ->
            let setup = freshSetup ()
            let x, _ = seedSource setup
            setTarget setup x setup.B |> unwrap |> ignore
            delete setup x |> unwrap
            mirror setup |> ignore
            Expect.isEmpty (liveIn setup.B) "B leer"
            expectMatchesYnab setup "gelöscht vor dem Lauf"

        testCase "Verwerfen einer erfassten Buchung mit Übertrag nimmt die Gegenbuchung mit" <| fun () ->
            let setup = freshSetup ()
            let tools : LedgerBookingTools = {
                LedgerAccounts = loadAccounts
                ImportAccount = fun () -> async { return None }
                TransferAccounts = loadTransferAccounts
                FetchPayees = Some (fun () -> async { return Error (YnabError.NetworkError "keine") })
                ResolveCategory = fun _ -> async { return Error "keine" }
                Push = Some (fun account payee request -> async { return Ok (setup.Fake.Post(account, payee, request)) })
                TriggerMirror = ignore }
            let request : LedgerBookingRequest = {
                AccountId = (let (LedgerAccountId g) = ledgerOf setup.A in g)
                Amount = 30m; IsOutflow = true; PayeeName = $"Abhebung {Guid.NewGuid()}"
                Target = Some (BookAsTransfer setup.C); Date = day; Memo = None }
            let x = EntryId (addLedgerBooking at (newEntryId ()) tools request |> run |> unwrap).EntryId
            let y = (entryOf x).TransferEntryId |> Option.get
            discardCapturedBooking at loadEntryOrigin (Some (fun id -> async { return setup.Fake.Delete id })) ignore x |> run |> unwrap
            Expect.isTrue (entryOf y).Removal.IsSome "Gegenbuchung weggenommen"
            Expect.contains (historyOf y) "In BB weggenommen: die andere Seite des Übertrags ist verworfen" "Historie"
            mirror setup |> ignore
            expectMatchesYnab setup "verworfen"

        testCase "Ziel wechseln an jeder Seite: die andere Seite steht im selben Schritt im neuen Konto, dieselbe Buchung, verknüpft" <| fun () ->
            for atCounterpart in [ false; true ] do
                let setup = freshSetup ()
                let x, _ = seedSource setup
                setTarget setup x setup.B |> unwrap |> ignore
                mirror setup |> ignore
                let y = (entryOf x).TransferEntryId |> Option.get
                let actor, other = if atCounterpart then y, x else x, y
                let otherYnab = ynabIdOf other
                let label = if atCounterpart then "an der Gegenbuchung" else "an der Quelle"
                let mutable pushed = []
                let tools = { setup.Fake.TransferTools with Push = fun id write -> pushed <- pushed @ [ id, write ]; setup.Fake.TransferTools.Push id write }
                setEntryTransfer at (Some tools) ignore actor setup.C |> run |> unwrap |> ignore
                Expect.equal pushed [ ynabIdOf actor |> Option.get, MakeTransfer (setup.Fake.PayeeIdOf setup.C) ] $"{label}: genau ein PUT an der handelnden Seite"
                Expect.equal (entryOf other).AccountId (ledgerOf setup.C) $"{label}: andere Seite in C"
                Expect.isFalse (entryOf other).Removal.IsSome $"{label}: nicht weggenommen"
                Expect.equal (ynabIdOf other) otherYnab $"{label}: dieselbe Verknüpfung"
                Expect.equal (entryOf actor).TransferEntryId (Some other) $"{label}: Paar bleibt"
                Expect.contains (historyOf other) $"In BB verschoben nach {nameOf setup setup.C}: Ziel an der anderen Seite gewechselt" $"{label}: Historie"
                let summary = mirror setup
                Expect.equal summary.NewEntries 0 $"{label}: keine neue Buchung"
                expectMatchesYnab setup label

        testCase "Memo an jeder Seite: die andere trägt es im selben Schritt, der Lauf schreibt dazu nichts" <| fun () ->
            for atCounterpart in [ false; true ] do
                let setup = freshSetup ()
                let x, _ = seedSource setup
                setTarget setup x setup.B |> unwrap |> ignore
                mirror setup |> ignore
                let y = (entryOf x).TransferEntryId |> Option.get
                let actor, other = if atCounterpart then y, x else x, y
                let label = if atCounterpart then "an der Gegenbuchung" else "an der Quelle"
                let mutable pushed = []
                let push : MemoPush = fun id memo -> pushed <- pushed @ [ id, memo ]; memoPush setup id memo
                setEntryMemo at (Some push) actor "Taschengeld" |> run |> unwrap |> ignore
                Expect.equal pushed [ ynabIdOf actor |> Option.get, Some "Taschengeld" ] $"{label}: genau ein Aufruf an der handelnden Seite"
                Expect.equal (entryOf other).Memo (Some "Taschengeld") $"{label}: andere Seite trägt das Memo"
                let before = eventTypesOf x @ eventTypesOf y
                mirror setup |> ignore
                Expect.equal (eventTypesOf x @ eventTypesOf y) before $"{label}: kein Ereignis vom Lauf"

        testCase "Aufheben an der Gegenbuchung ohne Payee davor: normale Buchung „ohne Payee“, die Quelle ist weggenommen" <| fun () ->
            let setup = freshSetup ()
            let x, _ = seedSource setup
            setTarget setup x setup.B |> unwrap |> ignore
            mirror setup |> ignore
            let y = (entryOf x).TransferEntryId |> Option.get
            let yYnab = ynabIdOf y |> Option.get
            let mutable pushed = []
            let tools = { setup.Fake.TransferTools with Push = fun id write -> pushed <- pushed @ [ id, write ]; setup.Fake.TransferTools.Push id write }
            setEntryCategory at (Some (fun _ _ -> async { return Ok () })) (Some tools) y (Some catK.CategoryId) |> run |> unwrap |> ignore
            Expect.equal pushed [ yYnab, BackToCategory (Some catK.CategoryId, None) ] "PUT mit Kategorie und Payee null"
            let yEntry = entryOf y
            Expect.isNone yEntry.Payee "ohne Payee"
            Expect.equal yEntry.Category (Some catK) "gewählte Kategorie"
            Expect.isNone yEntry.TransferAccountId "kein Übertrag mehr"
            Expect.isTrue (entryOf x).Removal.IsSome "die Quelle ist weggenommen"
            Expect.contains (historyOf x) "In BB weggenommen: der Übertrag ist an der anderen Seite aufgehoben" "Historie"
            mirror setup |> ignore
            expectMatchesYnab setup "aufgehoben"

        testCase "Aufheben an der Quelle mit Payee davor: Payee zurück, die Gegenbuchung ist weggenommen" <| fun () ->
            let setup = freshSetup ()
            let x, xYnab = seedSource setup
            let payee = (entryOf x).Payee
            setTarget setup x setup.B |> unwrap |> ignore
            let y = (entryOf x).TransferEntryId |> Option.get
            let mutable pushed = []
            let tools = { setup.Fake.TransferTools with Push = fun id write -> pushed <- pushed @ [ id, write ]; setup.Fake.TransferTools.Push id write }
            setEntryCategory at (Some (fun _ _ -> async { return Ok () })) (Some tools) x (Some catK.CategoryId) |> run |> unwrap |> ignore
            Expect.equal pushed [ xYnab, BackToCategory (Some catK.CategoryId, payee) ] "PUT mit Kategorie und dem Payee davor"
            Expect.equal (entryOf x).Payee payee "Payee davor"
            Expect.isTrue (entryOf y).Removal.IsSome "Gegenbuchung weggenommen, schon vor dem Verknüpfen"
            Expect.contains (historyOf y) "In BB weggenommen: der Übertrag ist an der anderen Seite aufgehoben" "Historie"
            mirror setup |> ignore
            expectMatchesYnab setup "aufgehoben vor dem Lauf"

        testCase "R1: Ziel wechseln und Aufheben an der Gegenbuchung eines Bankimports lehnen ohne Ereignis und Aufruf ab, Löschen geht" <| fun () ->
            let setup = freshSetup ()
            let importId = $"comdirect-g6x1m-{Guid.NewGuid()}"
            let xYnab = setup.Fake.Create(setup.A, -80m, Some "Geldautomat", None, None, Some importId)
            let x = newEntryId ()
            appendAndApply [
                { EntryId = x; OccurredAt = at; Actor = ComdirectImport
                  Body =
                    EntryImportedFromComdirect {
                        AccountId = ledgerOf setup.A; ImportId = importId; ComdirectReference = $"ref-{Guid.NewGuid()}"
                        Date = day; Amount = eur -80m; Payee = Some "Geldautomat"; Memo = None; Cleared = Cleared
                        Approved = true; FlagColor = None; FlagName = None } }
                { EntryId = x; OccurredAt = at; Actor = ComdirectImport; Body = EntryLinkedToYnab { YnabTransactionId = xYnab } }
            ]
            |> run
            setTarget setup x setup.B |> unwrap |> ignore
            mirror setup |> ignore
            let y = (entryOf x).TransferEntryId |> Option.get
            let mutable calls = 0
            let counting = { setup.Fake.TransferTools with Push = fun id w -> calls <- calls + 1; setup.Fake.TransferTools.Push id w }
            let before = eventTypesOf x @ eventTypesOf y
            let refusal = "Die andere Seite ist ein Bankimport. Ziel und Kategorie bitte dort ändern."
            Expect.equal (setEntryTransfer at (Some counting) ignore y setup.C |> run |> Result.map ignore) (Error refusal) "Ziel wechseln abgelehnt"
            Expect.equal
                (setEntryCategory at (Some (fun _ _ -> async { return Ok () })) (Some counting) y (Some catK.CategoryId) |> run |> Result.map ignore)
                (Error refusal)
                "Aufheben abgelehnt"
            Expect.equal calls 0 "kein YNAB-Aufruf"
            Expect.equal (eventTypesOf x @ eventTypesOf y) before "kein Ereignis"
            // Ziel wechseln an der Quelle (dem Import selbst) geht: wandern würde nur die Gegenbuchung.
            setTarget setup x setup.C |> unwrap |> ignore
            Expect.equal (entryOf y).AccountId (ledgerOf setup.C) "an der Quelle wandert die Gegenbuchung"
            delete setup y |> unwrap
            Expect.isTrue (entryOf x).Removal.IsSome "Löschen an der Gegenbuchung nimmt den Import mit (F3)"
            mirror setup |> ignore
            expectMatchesYnab setup "R1"

        testCase "eine wartende Gegenbuchung: kein Erneut senden, nicht in „Buchung nicht in YNAB“, retryPushToYnab lehnt ohne Push ab" <| fun () ->
            let setup = freshSetup ()
            let x, _ = seedSource setup
            setTarget setup x setup.B |> unwrap |> ignore
            let y = (entryOf x).TransferEntryId |> Option.get
            let (EntryId yGuid) = y
            let view = Ledger.QueryHandlers.getLedgerEntry true false yGuid |> run |> Option.get
            Expect.isFalse view.AwaitsYnab "keine Marke „nicht in YNAB“, kein Erneut senden"
            let notInYnab = Ledger.QueryHandlers.getEntriesNotInYnab true |> run
            Expect.isFalse (notInYnab |> List.exists (fun e -> e.EntryId = yGuid)) "nicht in „Buchung nicht in YNAB“ und „Zu tun“"
            let mutable pushes = 0
            let mutable mirrorRuns = 0
            let result =
                retryPushToYnab
                    at
                    loadEntryOrigin
                    (fun () -> async { mirrorRuns <- mirrorRuns + 1; return Error "nicht im Test" })
                    (fun _ -> async { pushes <- pushes + 1; return Ok "nie" })
                    ignore
                    y
                |> run
            Expect.equal result (Error retryCounterpartAwaitsText) "abgelehnt"
            Expect.equal pushes 0 "kein Push"
            Expect.equal mirrorRuns 0 "kein Lauf"
            Expect.equal (eventTypesOf y) [ "TransferCounterpartAddedInBb" ] "kein Ereignis"

        testCase "ein vor dieser Task gesetzter Übertrag (Version 1, Gegenbuchung vom Spiegel) bleibt bis zur nächsten Handlung unverändert" <| fun () ->
            let setup = freshSetup ()
            let x, xYnab = seedSource setup
            // So setzte BB einen Übertrag vor ledger-g6x1m: nur das Ereignis an der Quelle, Version 1, dann der PUT.
            let v1 =
                $"""{{"oldCategory":null,"oldPayee":"Automat","oldTransferAccountId":null,"newTransferAccountId":"{(let (YnabAccountId g) = setup.B in g)}","newTransferAccountName":"{nameOf setup setup.B}","transferPayeeId":"{setup.Fake.PayeeIdOf setup.B}","newPayee":"Transfer : {nameOf setup setup.B}"}}"""
            let resolve (y: YnabAccountId) = if y = setup.B then Some (ledgerOf setup.B) else None
            let body = decodePayload resolve "EntryTransferTargetSetInBb" 1 v1 |> function Ok b -> b | Error e -> failtest e
            appendAndApply [ { EntryId = x; OccurredAt = at; Actor = UserInBb; Body = body } ] |> run
            setup.Fake.Transfer(xYnab, MakeTransfer (setup.Fake.PayeeIdOf setup.B)) |> ignore
            Expect.isEmpty (liveIn setup.B) "vor dem Lauf keine Gegenbuchung, wie heute"
            let summary = mirror setup
            Expect.equal summary.NewEntries 1 "der Spiegel bringt YNABs Gegenbuchung wie heute"
            let y = (entryOf x).TransferEntryId |> Option.get
            Expect.equal (eventTypesOf y |> List.head) "EntryObservedInYnab" "Gegenbuchung vom Spiegel"
            expectMatchesYnab setup "Alt-Übertrag"
            // Die nächste Handlung führt die andere Seite nach wie bei einem neuen Paar.
            delete setup x |> unwrap
            Expect.isTrue (entryOf y).Removal.IsSome "beim Löschen weggenommen"
            mirror setup |> ignore
            expectMatchesYnab setup "Alt-Übertrag gelöscht"

        testCase "zwei Beobachtungen zeigen auf dieselbe Quelle: die erste wird verknüpft, die zweite neu angelegt, mit Log-Zeile" <| fun () ->
            let setup = freshSetup ()
            let x, xYnab = seedSource setup
            setTarget setup x setup.B |> unwrap |> ignore
            let y = (entryOf x).TransferEntryId |> Option.get
            let first = (setup.Fake.Tx xYnab).TransferTx |> Option.get
            // Eine zweite Buchung in B, die (fehlerhaft) ebenfalls auf die Quelle zeigt.
            let second = setup.Fake.Create(setup.B, 50m, Some "Transfer : zweite", None, None, None)
            setup.Fake.Edit(second, fun t -> { t with TransferAccount = Some setup.A; TransferTx = Some xYnab; Cleared = Uncleared })
            mirror setup |> ignore
            Expect.equal (ynabIdOf y) (Some first) "die erste gewinnt"
            Expect.isTrue (setup.Log |> Seq.exists (fun l -> l.Contains "schon verknüpft" && l.Contains second)) "Log-Zeile"
            Expect.hasLength (liveIn setup.B) 2 "die zweite ist neu angelegt"
    ]

// ============================================
// Aufzählung der Reihenfolgen (Abschnitt 6, Test 11 des Modells)
// ============================================

type private Side =
    | Origin
    | Other

type private Act =
    | SetTarget of Side
    | Clear of Side
    | Delete of Side
    | Memo of Side
    | Mirror

let private actName (act: Act) =
    match act with
    | SetTarget s -> $"Ziel({s})"
    | Clear s -> $"Aufheben({s})"
    | Delete s -> $"Löschen({s})"
    | Memo s -> $"Memo({s})"
    | Mirror -> "Spiegel"

/// Führt eine Handlung aus. Abgelehnte Befehle zählen mit (sie dürfen nichts ändern); eine Seite, die BB nicht mehr
/// kennt, überspringt die Handlung. Liefert, ob der Befehl angenommen wurde (`None` beim Spiegel und beim Überspringen).
let private perform (setup: Setup) (x: EntryId) (label: string) (act: Act) : bool option =
    let sideOf (side: Side) =
        match side with
        | Origin -> Some x
        | Other -> (entryOf x).TransferEntryId
    let accepted (result: Result<'a, string>) = Result.isOk result
    match act with
    | Mirror ->
        mirror setup |> ignore
        expectMatchesYnab setup label
        None
    | SetTarget side ->
        sideOf side
        |> Option.map (fun id ->
            let e = entryOf id
            let ownYnab = [ setup.A; setup.B; setup.C ] |> List.find (fun a -> ledgerOf a = e.AccountId)
            let target =
                [ setup.A; setup.B; setup.C ]
                |> List.find (fun a -> a <> ownYnab && Some (ledgerOf a) <> e.TransferAccountId)
            setTarget setup id target |> accepted)
    | Clear side -> sideOf side |> Option.map (fun id -> clear setup id |> accepted)
    | Delete side -> sideOf side |> Option.map (fun id -> delete setup id |> accepted)
    | Memo side -> sideOf side |> Option.map (fun id -> setMemo setup id $"Memo {Guid.NewGuid()}" |> accepted)

[<Tests>]
let pairSequenceTests =
    let acts = [
        Mirror
        SetTarget Origin
        SetTarget Other
        Clear Origin
        Clear Other
        Delete Origin
        Delete Other
        Memo Other
    ]
    let sequences = [
        for a in acts do
            [ a ]
            for b in acts do
                [ a; b ]
                for c in acts do
                    if a = Mirror || b = Mirror || c = Mirror then [ a; b; c ]
    ]
    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`); jede Folge hat eigene Konten und ein eigenes Budget.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Gegenbuchung in BB: Folgen von Handlungen an beiden Seiten (ledger-g6x1m)" [
        testCase "jede Folge bis Länge drei endet mit BB gleich dem Fake-YNAB je Konto" <| fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            seedCategories ()
            // Unabhängiges Urteil neben dem Orakel: ein Befehl, der immer ablehnte, ließe BB und das Fake gleich. Deshalb
            // muss jede Handlung in der Aufzählung mindestens einmal angenommen werden.
            let mutable acceptedCount : Map<string, int> = Map.empty
            for start in [ "Detail"; "Neue Buchung" ] do
                for sequence in sequences do
                    let label = $"""{start}: {sequence |> List.map actName |> String.concat " → "}"""
                    let setup = freshSetup ()
                    let x =
                        match start with
                        | "Detail" ->
                            let x, _ = seedSource setup
                            setTarget setup x setup.B |> unwrap |> ignore
                            x
                        | _ ->
                            let tools : LedgerBookingTools = {
                                LedgerAccounts = loadAccounts
                                ImportAccount = fun () -> async { return None }
                                TransferAccounts = loadTransferAccounts
                                FetchPayees = Some (fun () -> async { return Error (YnabError.NetworkError "keine") })
                                ResolveCategory = fun _ -> async { return Error "keine" }
                                Push = Some (fun account payee request -> async { return Ok (setup.Fake.Post(account, payee, request)) })
                                TriggerMirror = ignore }
                            let request : LedgerBookingRequest = {
                                AccountId = (let (LedgerAccountId g) = ledgerOf setup.A in g)
                                Amount = 40m; IsOutflow = true; PayeeName = $"Abhebung {Guid.NewGuid()}"
                                Target = Some (BookAsTransfer setup.B); Date = day; Memo = None }
                            EntryId (addLedgerBooking at (newEntryId ()) tools request |> run |> unwrap).EntryId
                    for act in sequence do
                        match perform setup x label act with
                        | Some true ->
                            acceptedCount <- acceptedCount |> Map.change (actName act) (fun n -> Some ((defaultArg n 0) + 1))
                        | _ -> ()
                    perform setup x $"{label} → Spiegel" Mirror |> ignore
            for act in acts |> List.filter (fun a -> a <> Mirror) do
                Expect.isGreaterThan (acceptedCount |> Map.tryFind (actName act) |> Option.defaultValue 0) 0 $"{actName act} mindestens einmal angenommen"
    ]
