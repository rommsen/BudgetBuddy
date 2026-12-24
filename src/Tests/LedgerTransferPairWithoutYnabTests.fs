module LedgerTransferPairWithoutYnabTests

// Übertrag ohne YNAB-Ziel (ledger-n2c7d, ADR 0112 Punkt 4, ADR 0113): BB führt beide Seiten allein. Übertrag setzen,
// Ziel wechseln, Aufheben, Betrag ändern, „Neue Buchung“ als Übertrag, Verwerfen und Löschen schreiben die Ereignisse
// beider Seiten in einem Anhängen, ohne YNAB-Aufruf, ohne Fehlschlag, ohne Spiegel-Auslöser. Wiederherstellen holt die
// mit weggenommene andere Seite im selben Anhängen zurück (ledger-w4r8t).
//
// Befehle gegen In-Memory-SQLite (Gruppe `TestGroups.InMemoryDb`). Seit ledger-cmd1j gibt es nur noch den Weg ohne Ziel,
// die Befehle haben keinen YNAB-Port mehr. Die Konten stehen in `ledger_accounts` ohne Übertrags-Payee: ohne Ziel braucht
// BB keine.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Server.Users
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers

let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }
let private at = DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc)
let private day = DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc)

/// Eigene Kategorie-Id, sonst nirgends in `src/Tests` (geteilte In-Memory-DB).
let private catN : CategoryRef =
    { CategoryId = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000a2c71"); CategoryName = "Haushalt ohne YNAB" }

let private run (a: Async<'a>) : 'a = Async.RunSynchronously a

let private unwrap (r: Result<'a, string>) : 'a =
    match r with
    | Ok v -> v
    | Error e -> failtest $"Befehl sollte gelingen, war: {e}"

/// Die Konten eines Testfalls: A (Giro), B (Bar), C (Tagesgeld) offen, D geschlossen; alle ohne Übertrags-Payee. Dazu
/// ein BB-eigenes Konto im Budget (Depot) und eines außerhalb (ledger-fb961).
type private Accounts = {
    A: YnabAccountId
    B: YnabAccountId
    C: YnabAccountId
    Closed: YnabAccountId
    LedgerA: LedgerAccountId
    LedgerB: LedgerAccountId
    LedgerC: LedgerAccountId
    LedgerClosed: LedgerAccountId
    LedgerDepot: LedgerAccountId
    LedgerOutsideDepot: LedgerAccountId
    NameA: string
    NameB: string
    NameC: string
    NameDepot: string
}

let private freshAccounts () : Accounts =
    let suffix = Guid.NewGuid().ToString("N").Substring(0, 6)
    let ynab () = YnabAccountId (Guid.NewGuid())
    let ledger () = LedgerAccountId (Guid.NewGuid())
    let a, b, c, closed = ynab (), ynab (), ynab (), ynab ()
    let la, lb, lc = ledger (), ledger (), ledger ()
    let save id acc name isClosed =
        saveMirroredAccount { Id = id; Name = name; Kind = BankAccount; BudgetAxis = InBudget; Link = YnabMirrored acc; Closed = isClosed } None None
        |> run
    save la a $"Giro {suffix}" false
    save lb b $"Bar {suffix}" false
    save lc c $"Tagesgeld {suffix}" false
    let lclosed, depot, outsideDepot = ledger (), ledger (), ledger ()
    save lclosed closed $"Altes Konto {suffix}" true
    let saveOwned id name axis =
        saveMirroredAccount { Id = id; Name = name; Kind = BankAccount; BudgetAxis = axis; Link = BbOwned; Closed = false } None None
        |> run
    saveOwned depot $"Depot {suffix}" InBudget
    saveOwned outsideDepot $"Vermögen {suffix}" OutsideBudget
    { A = a; B = b; C = c; Closed = closed; LedgerA = la; LedgerB = lb; LedgerC = lc; LedgerClosed = lclosed
      LedgerDepot = depot; LedgerOutsideDepot = outsideDepot
      NameA = $"Giro {suffix}"; NameB = $"Bar {suffix}"; NameC = $"Tagesgeld {suffix}"; NameDepot = $"Depot {suffix}" }

let private seedCategories () =
    upsertCategories [ { Id = catN.CategoryId; Name = catN.CategoryName; GroupName = "Alltag"; Available = None } ]
    |> run

/// Eine normale Buchung in A, aus YNAB gespiegelt: Payee, Kategorie, Memo, −50.
let private seedObserved (accounts: Accounts) : EntryId =
    let id = newEntryId ()
    appendAndApply [
        { EntryId = id; OccurredAt = at; Actor = YnabMirror
          Body =
            EntryObservedInYnab {
                AccountId = accounts.LedgerA; YnabTransactionId = $"ynab-n2c7d-{Guid.NewGuid()}"; ImportId = None; Date = day
                Amount = eur -50m; Payee = Some "Automat"; Memo = Some "Bargeld"; Category = Some catN; Splits = []
                Cleared = Cleared; TransferAccountId = None; TransferYnabTransactionId = None; Approved = true
                FlagColor = None; FlagName = None } }
    ]
    |> run
    id

let private entryOf (entryId: EntryId) : Entry = loadEntry entryId |> run |> Option.get

/// Eine aus YNAB gespiegelte Buchung mit frei gewählten Zeilen und Übertrags-Ziel. Liefert Id und YNAB-Id.
let private observedIn
    (account: LedgerAccountId)
    (amount: decimal)
    (splits: TransactionSplit list)
    (transferAccount: LedgerAccountId option)
    : EntryId * string =
    let id = newEntryId ()
    let ynabId = $"ynab-n2c7d-{Guid.NewGuid()}"
    appendAndApply [
        { EntryId = id; OccurredAt = at; Actor = YnabMirror
          Body =
            EntryObservedInYnab {
                AccountId = account; YnabTransactionId = ynabId; ImportId = None; Date = day
                Amount = eur amount; Payee = Some "Markt"; Memo = None; Category = None; Splits = splits
                Cleared = Cleared; TransferAccountId = transferAccount; TransferYnabTransactionId = None
                Approved = true; FlagColor = None; FlagName = None } }
    ]
    |> run
    id, ynabId

/// Eine Aufteilung in A mit einer Übertragszeile nach B (−7) und deren Gegenbuchung in B, vom Spiegel verknüpft.
/// Liefert Aufteilung und Gegenbuchung der Zeile.
let private seedSplitLine (accounts: Accounts) : EntryId * EntryId =
    let split, splitYnab =
        observedIn accounts.LedgerA -50m
            [ { Target = ToCategory (catN.CategoryId, catN.CategoryName); Amount = eur -43m; Memo = None }
              { Target = ToTransfer (accounts.LedgerB, accounts.NameB); Amount = eur -7m; Memo = None } ]
            None
    let line, lineYnab = observedIn accounts.LedgerB 7m [] (Some accounts.LedgerA)
    appendAndApply [
        { EntryId = line; OccurredAt = at; Actor = YnabMirror
          Body = EntryTransferCounterpartObservedInYnab { CounterpartEntryId = split; CounterpartYnabTransactionId = splitYnab } }
        { EntryId = split; OccurredAt = at; Actor = YnabMirror
          Body =
            EntrySplitTransferCounterpartObservedInYnab {
                YnabSubtransactionId = $"sub-n2c7d-{Guid.NewGuid()}"; CounterpartEntryId = line
                CounterpartYnabTransactionId = lineYnab; SplitAmount = eur -7m } }
    ]
    |> run
    split, line


let private eventTypesOf (entryId: EntryId) : string list =
    loadEventsForEntry entryId |> run |> List.map (fun r -> r.EventType)

let private lastBody (entryId: EntryId) : LedgerEventBody =
    (loadEventsForEntry entryId |> run |> List.last).Event.Body

let private liveIn (account: LedgerAccountId) : Entry list =
    loadEntriesForAccount account |> run |> List.filter (fun e -> e.Removal.IsNone)

let private balanceOf (account: LedgerAccountId) : decimal = liveIn account |> List.sumBy (fun e -> e.Amount.Amount)

/// Kein Fehlschlag und kein Sende-Ereignis an der Buchung. Dass kein YNAB-Aufruf geschieht, ist Bauweise: die Befehle
/// haben seit ledger-cmd1j keinen YNAB-Port mehr.
let private noFailure (label: string) (entryId: EntryId) =
    let entry = entryOf entryId
    Expect.isNone entry.CategorizationWriteBackFailure $"{label}: kein Kategorie-Fehlschlag"
    Expect.isNone entry.AmountWriteBackFailure $"{label}: kein Betrags-Fehlschlag"
    Expect.isFalse
        (eventTypesOf entryId |> List.exists (fun t -> t.EndsWith "WriteBackFailed" || t.EndsWith "SentToYnab"))
        $"{label}: kein Fehlschlag- und kein Sende-Ereignis"

/// Übertrag setzen ohne YNAB-Ziel.
let private setTargetWithout (entryId: EntryId) (target: LedgerAccountId) =
    setEntryTransfer (romanAt at) entryId target |> run

let private clearWithout (entryId: EntryId) =
    setEntryCategory (romanAt at) entryId (Some catN.CategoryId) |> run

let private deleteWithout (entryId: EntryId) =
    deleteEntry (romanAt at) entryId |> run

let private discardWithout (entryId: EntryId) =
    discardCapturedBooking (romanAt at) loadEntryOrigin entryId |> run

/// Die Werkzeuge von „Neue Buchung“: Übertrags-Ziele prüft BB gegen `LedgerAccounts`.
let private bookingToolsWithout : LedgerBookingTools = {
    LedgerAccounts = fun () -> loadAccounts ()
    ImportAccount = fun () -> async.Return None
    ResolveCategory = fun _ -> async.Return (Ok catN)
}

let private transferRequest (from: LedgerAccountId) (target: LedgerAccountId) : LedgerBookingRequest = {
    EntryId = None
    AccountId = (let (LedgerAccountId g) = from in g)
    Amount = 40m
    IsOutflow = true
    PayeeName = "Geldautomat"
    Target = Some (BookAsTransfer target)
    Date = day
    Memo = Some "Bargeld holen"
}

/// Ein Paar: Übertrag von A nach B ohne Ziel an einer gespiegelten Buchung gesetzt. Liefert Quelle und Gegenbuchung.
let private seedPair (accounts: Accounts) : EntryId * EntryId =
    let x = seedObserved accounts
    setTargetWithout x accounts.LedgerB |> unwrap |> ignore
    x, (entryOf x).TransferEntryId |> Option.get

/// Zwei Überträge nach B, deren andere Seite BB nicht kennt: ein Alt-Übertrag aus YNAB (Gegenbuchung nie verknüpft)
/// und eine wie vor ledger-g6x1m erfasste Buchung ohne Gegenbuchung in BB. Liefert beide.
let private seedUnknownPartner (accounts: Accounts) : EntryId * EntryId =
    let targetSet =
        EntryTransferTargetSetInBb {
            OldCategory = None; OldPayee = Some "Automat"; OldTransferAccountId = None
            NewTransferAccountId = accounts.LedgerB; NewTransferAccountName = accounts.NameB
            TransferPayeeId = Some "payee-alt"; NewPayee = Some $"Transfer : {accounts.NameB}"; CounterpartEntryId = None }
    let old = seedObserved accounts
    appendAndApply [ { EntryId = old; OccurredAt = at; Actor = romanInBb; Body = targetSet } ] |> run
    let captured = newEntryId ()
    appendAndApply [
        { EntryId = captured; OccurredAt = at; Actor = romanInBb
          Body =
            CashExpenseAdded {
                AccountId = accounts.LedgerA; Date = day; Amount = eur -10m; Payee = Some "Automat"; Memo = None
                Category = None; Cleared = Uncleared; Approved = false; ImportId = None } }
        { EntryId = captured; OccurredAt = at; Actor = romanInBb; Body = targetSet }
    ]
    |> run
    old, captured

/// Ein Übertrag aus YNAB von A nach B, beide Seiten vom Spiegel verknüpft (BB führt sie als Partner). Liefert beide.
let private seedYnabPair (accounts: Accounts) : EntryId * EntryId =
    let x, xYnab = observedIn accounts.LedgerA -50m [] (Some accounts.LedgerB)
    let y, yYnab = observedIn accounts.LedgerB 50m [] (Some accounts.LedgerA)
    appendAndApply [
        { EntryId = x; OccurredAt = at; Actor = YnabMirror
          Body = EntryTransferCounterpartObservedInYnab { CounterpartEntryId = y; CounterpartYnabTransactionId = yYnab } }
        { EntryId = y; OccurredAt = at; Actor = YnabMirror
          Body = EntryTransferCounterpartObservedInYnab { CounterpartEntryId = x; CounterpartYnabTransactionId = xYnab } }
    ]
    |> run
    x, y

/// Wiederherstellen ohne YNAB-Ziel.
let private restoreWithout (entryId: EntryId) =
    restoreDeletedEntry (romanAt at) entryId |> run

/// Satz und Betrag der letzten Historien-Zeile einer Buchung.
let private lastHistory (entryId: EntryId) : string * Money option =
    let line = loadEventsForEntry entryId |> run |> List.last |> Ledger.QueryHandlers.ReadModel.toHistoryLine Map.empty false
    line.Description, line.Amount

/// Lehnt ab mit genau diesem Satz. Dass kein Ereignis entsteht, prüft der Testfall an den Buchungen.
let private expectRefused (label: string) (expected: string) (result: Result<'a, string>) =
    Expect.equal (result |> Result.map ignore) (Error expected) label

[<Tests>]
let withoutTargetPairTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            seedCategories ()
            body ())

    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`); jeder Fall legt eigene Konten und Buchungen mit eindeutigen
    // Ids an.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Übertrag ohne YNAB-Ziel (ledger-n2c7d)" [

        testCase "Übertrag setzen: beide Seiten in einem Schritt, ohne Übertrags-Payee, ohne Fehlschlag, ohne Spiegel" <| fun () ->
            let accounts = freshAccounts ()
            let observed = seedObserved accounts
            let captured = newEntryId ()
            addLedgerBooking (romanAt at) captured (bookingToolsWithout)
                { transferRequest accounts.LedgerA accounts.LedgerB with Target = Some (BookOnCategory catN.CategoryId) }
            |> run |> ignore
            for x, label in [ observed, "gespiegelt"; captured, "in BB erfasst, nicht verknüpft" ] do
                let amount = (entryOf x).Amount.Amount
                let beforeA, beforeB = balanceOf accounts.LedgerA, balanceOf accounts.LedgerB
                let outcome = setTargetWithout x accounts.LedgerB |> unwrap
                Expect.equal outcome.Change CategoryChanged $"{label}: geändert"
                let y = (entryOf x).TransferEntryId |> Option.get
                match lastBody x with
                | EntryTransferTargetSetInBb p ->
                    Expect.equal p.TransferPayeeId None $"{label}: ohne Übertrags-Payee"
                    Expect.equal p.CounterpartEntryId (Some y) $"{label}: zeigt auf die Gegenbuchung"
                    Expect.equal p.NewPayee (Some $"Transfer : {accounts.NameB}") $"{label}: Payee Transfer"
                | other -> failtest $"{label}: {other}"
                Expect.equal (eventTypesOf y) [ "TransferCounterpartAddedInBb" ] $"{label}: Gegenbuchung angelegt"
                let counterpart = entryOf y
                Expect.equal counterpart.AccountId accounts.LedgerB $"{label}: im Konto des Ziels"
                Expect.equal counterpart.Amount.Amount -amount $"{label}: Gegenbetrag"
                Expect.equal counterpart.TransferEntryId (Some x) $"{label}: gegenseitig"
                Expect.equal (balanceOf accounts.LedgerA) beforeA $"{label}: Saldo A unverändert"
                Expect.equal (balanceOf accounts.LedgerB) (beforeB - amount) $"{label}: Saldo B sofort"
                noFailure label x
                noFailure label y

        testCase "Ziel wechseln an jeder Seite: die andere Seite zieht im selben Schritt ins neue Konto; gleiches Ziel ändert nichts" <| fun () ->
            let accounts = freshAccounts ()
            let x, y = seedPair accounts
            let unchanged = setTargetWithout x accounts.LedgerB |> unwrap
            Expect.equal unchanged.Change CategoryUnchanged "gleiches Ziel: unverändert"
            Expect.equal (eventTypesOf y) [ "TransferCounterpartAddedInBb" ] "gleiches Ziel: kein Ereignis"
            // An der Quelle: B → C, die Gegenbuchung zieht nach C.
            let outcome = setTargetWithout x accounts.LedgerC |> unwrap
            Expect.equal (entryOf y).AccountId accounts.LedgerC "an der Quelle: Gegenbuchung in C"
            Expect.equal (eventTypesOf y |> List.last) "TransferCounterpartMovedInBb" "an der Quelle: verschoben"
            Expect.equal (entryOf x).TransferEntryId (Some y) "dieselbe Gegenbuchung"
            Expect.equal (balanceOf accounts.LedgerB, balanceOf accounts.LedgerC) (0m, 50m) "Salden B und C"
            // An der Gegenbuchung (in C, Ziel A): Ziel B, die Quelle zieht von A nach B.
            setTargetWithout y accounts.LedgerB |> unwrap |> ignore
            Expect.equal (entryOf x).AccountId accounts.LedgerB "an der Gegenbuchung: Quelle in B"
            Expect.equal (entryOf y).TransferAccountId (Some accounts.LedgerB) "an der Gegenbuchung: Ziel B"
            Expect.equal (entryOf y).TransferEntryId (Some x) "dieselbe Quelle"
            Expect.equal
                (balanceOf accounts.LedgerA, balanceOf accounts.LedgerB, balanceOf accounts.LedgerC)
                (0m, -50m, 50m)
                "Salden A, B, C"
            noFailure "Quelle" x
            noFailure "Gegenbuchung" y

        // ledger-fb961: ein BB-eigenes Konto im Budget ist Übertragsziel; die Gegenbuchung steht dort.
        testCase "Übertrag setzen auf ein BB-eigenes Konto: Gegenbuchung im BB-eigenen Konto, Antwort und Sicht mit Kassenbuch-Id" <| fun () ->
            let accounts = freshAccounts ()
            let x = seedObserved accounts
            let outcome = setTargetWithout x accounts.LedgerDepot |> unwrap
            Expect.equal outcome.Change CategoryChanged "gesetzt"
            let source = entryOf x
            Expect.equal source.TransferAccountId (Some accounts.LedgerDepot) "Ziel: das BB-eigene Konto"
            Expect.equal source.Payee (Some $"Transfer : {accounts.NameDepot}") "Payee nach dem Ziel"
            let y = source.TransferEntryId |> Option.get
            let counterpart = entryOf y
            Expect.equal counterpart.AccountId accounts.LedgerDepot "Gegenbuchung im Depot"
            Expect.equal counterpart.TransferAccountId (Some accounts.LedgerA) "Gegenbuchung zeigt auf die Quelle"
            Expect.equal counterpart.TransferEntryId (Some x) "Paar verknüpft"
            Expect.equal (balanceOf accounts.LedgerDepot) 50m "Saldo im Depot"
            // Review-Fund aus ledger-bvrw9: die Sicht verlor ein Ziel ohne YNAB-Konto-Id an der Remoting-Grenze.
            let view = Ledger.QueryHandlers.getLedgerEntry (let (EntryId g) = x in g) |> run |> Option.get
            Expect.equal view.TransferAccountId (Some accounts.LedgerDepot) "Detailsicht trägt die Kassenbuch-Id"
            // Ziel wechseln vom BB-eigenen Konto weg: Rückgängig bekommt das alte Ziel als Kassenbuch-Id.
            let back = setTargetWithout x accounts.LedgerB |> unwrap
            Expect.equal back.PreviousTransferAccountId (Some accounts.LedgerDepot) "vorher das BB-eigene Konto"
            noFailure "Quelle" x
            noFailure "Gegenbuchung" y

        testCase "Ziel wechseln gespiegelt, BB-eigen, gespiegelt: das Paar bleibt konsistent, keine gelöschte Gegenbuchung bleibt zurück" <| fun () ->
            let accounts = freshAccounts ()
            let x, y = seedPair accounts
            let expectPair (label: string) (target: LedgerAccountId) =
                let source, counterpart = entryOf x, entryOf y
                Expect.equal source.TransferAccountId (Some target) $"{label}: Ziel der Quelle"
                Expect.equal source.TransferEntryId (Some y) $"{label}: dieselbe Gegenbuchung"
                Expect.equal counterpart.AccountId target $"{label}: Gegenbuchung im Ziel"
                Expect.equal counterpart.TransferAccountId (Some accounts.LedgerA) $"{label}: Gegenbuchung zeigt auf A"
                Expect.equal counterpart.TransferEntryId (Some x) $"{label}: Gegenbuchung zeigt auf die Quelle"
                Expect.isNone counterpart.Removal $"{label}: Gegenbuchung lebt"
                let pointingAtSource =
                    [ accounts.LedgerB; accounts.LedgerC; accounts.LedgerDepot ]
                    |> List.collect (fun a -> loadEntriesForAccount a |> run)
                    |> List.filter (fun e -> e.TransferEntryId = Some x)
                Expect.equal (pointingAtSource |> List.map (fun e -> e.Id)) [ y ] $"{label}: genau eine Gegenbuchung, keine gelöschte"
                Expect.equal
                    (balanceOf accounts.LedgerB + balanceOf accounts.LedgerC + balanceOf accounts.LedgerDepot)
                    50m
                    $"{label}: Gegenbetrag einmal"
            expectPair "gespiegelt B" accounts.LedgerB
            setTargetWithout x accounts.LedgerDepot |> unwrap |> ignore
            expectPair "BB-eigen" accounts.LedgerDepot
            setTargetWithout x accounts.LedgerC |> unwrap |> ignore
            expectPair "gespiegelt C" accounts.LedgerC
            Expect.equal (balanceOf accounts.LedgerDepot) 0m "Depot wieder leer"
            noFailure "Quelle" x
            noFailure "Gegenbuchung" y

        testCase "Aufheben an jeder Seite: die andere Seite fällt im selben Schritt weg; ohne Payee davor „ohne Payee“" <| fun () ->
            let accounts = freshAccounts ()
            let x1, y1 = seedPair accounts
            let outcome = clearWithout x1 |> unwrap
            Expect.equal outcome.PreviousTransferAccountId (Some accounts.LedgerB) "vorher B"
            let source = entryOf x1
            Expect.equal source.Category (Some catN) "Quelle mit Kategorie"
            Expect.equal source.Payee (Some "Automat") "Payee von vor dem Übertrag"
            Expect.isNone source.TransferAccountId "kein Übertrag mehr"
            Expect.isTrue (entryOf y1).Removal.IsSome "Gegenbuchung weggenommen"
            match lastBody y1 with
            | TransferCounterpartRemovedInBb p -> Expect.equal p.Reason TransferCleared "Wegnehmen-Ereignis mit Grund"
            | other -> failtest $"{other}"
            let x2, y2 = seedPair accounts
            clearWithout y2 |> unwrap |> ignore
            let counterpart = entryOf y2
            Expect.equal counterpart.Category (Some catN) "Gegenbuchung mit Kategorie"
            Expect.isNone counterpart.Payee "ohne Payee davor: „ohne Payee“"
            Expect.isTrue (entryOf x2).Removal.IsSome "Quelle weggenommen"
            Expect.equal (balanceOf accounts.LedgerA, balanceOf accounts.LedgerB) (-50m, 50m) "Salden: je eine Seite bleibt"
            for id in [ x1; y1; x2; y2 ] do noFailure "Aufheben" id

        testCase "Betrag ändern an jeder Seite: die andere Seite folgt im selben Schritt, ohne Senden" <| fun () ->
            let accounts = freshAccounts ()
            let x, y = seedPair accounts
            let outcome = setEntryAmount (romanAt at) x -70m |> run |> unwrap
            Expect.equal outcome.AmountChange AmountChanged "geändert"
            Expect.equal outcome.CounterpartEntryId (Some (let (EntryId g) = y in g)) "Gegenbuchung nachgezogen"
            Expect.equal (entryOf y).Amount (eur 70m) "Gegenbuchung +70"
            setEntryAmount (romanAt at) y 30m |> run |> unwrap |> ignore
            Expect.equal (entryOf x).Amount (eur -30m) "an der Gegenbuchung: Quelle −30"
            Expect.equal (balanceOf accounts.LedgerA, balanceOf accounts.LedgerB) (-30m, 30m) "Salden"
            noFailure "Quelle" x
            noFailure "Gegenbuchung" y

        testCase "Betrag unverändert an einem Übertrag: unverändert, an keiner Seite ein Ereignis" <| fun () ->
            let accounts = freshAccounts ()
            let x, y = seedPair accounts
            let before = eventTypesOf x, eventTypesOf y
            let outcome = setEntryAmount (romanAt at) x -50m |> run |> unwrap
            Expect.equal outcome.AmountChange AmountUnchanged "unverändert"
            Expect.equal (eventTypesOf x, eventTypesOf y) before "kein Ereignis"

        // Dieselben Sperren wie im Lesepfad (`amountNotChangeableReason` ohne Ziel), mit Partner.
        testCase "Betrag eines Übertrags mit abgeglichener Quelle, abgeglichener oder gelöschter Gegenseite: Satz des Lesepfads, kein Ereignis" <| fun () ->
            let accounts = freshAccounts ()
            for label, onSource, body, expected in
                [ "Quelle abgeglichen", true,
                  EntryClearedStateChangeObservedInYnab { OldCleared = Cleared; NewCleared = Reconciled }, amountReconciledReason
                  "Gegenseite abgeglichen", false,
                  EntryClearedStateChangeObservedInYnab { OldCleared = Uncleared; NewCleared = Reconciled }, amountReconciledReason
                  "Gegenseite gelöscht", false, EntryDeletionObservedInYnab, (amountRemovedReason RemovedDeleted) ] do
                let x, y = seedPair accounts
                appendAndApply [ { EntryId = (if onSource then x else y); OccurredAt = at; Actor = YnabMirror; Body = body } ] |> run
                let before = eventTypesOf x, eventTypesOf y
                let (EntryId xGuid) = x
                let view = Ledger.QueryHandlers.getLedgerEntry xGuid |> run |> Option.get
                Expect.equal view.AmountLockReason (Some expected) $"{label}: Lesepfad"
                expectRefused label expected (setEntryAmount (romanAt at) x -70m |> run)
                Expect.equal (eventTypesOf x, eventTypesOf y) before $"{label}: kein Ereignis"

        testCase "Neue Buchung als Übertrag: beide Seiten in einem Schritt, kein Push, kein Spiegel" <| fun () ->
            let accounts = freshAccounts ()
            let x = newEntryId ()
            let created = addLedgerBooking (romanAt at) x (bookingToolsWithout) (transferRequest accounts.LedgerA accounts.LedgerB) |> run |> unwrap
            Expect.equal created.AccountName accounts.NameA "Konto"
            Expect.equal (eventTypesOf x) [ "CashExpenseAdded"; "EntryTransferTargetSetInBb" ] "Erfassen und Übertrag"
            match lastBody x with
            | EntryTransferTargetSetInBb p -> Expect.isNone p.TransferPayeeId "ohne Übertrags-Payee"
            | other -> failtest $"{other}"
            let y = (entryOf x).TransferEntryId |> Option.get
            Expect.equal (entryOf y).TransferEntryId (Some x) "gegenseitig"
            Expect.equal (entryOf y).Memo (Some "Bargeld holen") "Memo der Quelle"
            Expect.equal (entryOf y).TransferAccountId (Some accounts.LedgerA) "Gegenbuchung zeigt aufs Konto der Quelle"
            Expect.equal (entryOf y).Payee (Some $"Transfer : {accounts.NameA}") "Gegenbuchung mit Payee der Quelle"
            Expect.equal (balanceOf accounts.LedgerA, balanceOf accounts.LedgerB) (-40m, 40m) "Salden sofort"
            noFailure "Quelle" x
            noFailure "Gegenbuchung" y

        testCase "Aufheben an einer per Neue Buchung erfassten Quelle: sie trägt wieder den erfassten Payee" <| fun () ->
            let accounts = freshAccounts ()
            let x = newEntryId ()
            addLedgerBooking (romanAt at) x (bookingToolsWithout) (transferRequest accounts.LedgerA accounts.LedgerB) |> run |> unwrap |> ignore
            let y = (entryOf x).TransferEntryId |> Option.get
            clearWithout x |> unwrap |> ignore
            Expect.equal (entryOf x).Payee (Some "Geldautomat") "erfasster Payee"
            Expect.isTrue (entryOf y).Removal.IsSome "Gegenbuchung weggenommen"

        testCase "Neue Buchung als Übertrag vom Import-Konto lehnt ab, kein Ereignis, keine Gegenbuchung" <| fun () ->
            let accounts = freshAccounts ()
            let x = newEntryId ()
            let tools = { bookingToolsWithout with ImportAccount = fun () -> async.Return (Some accounts.A) }
            expectRefused
                "Import-Konto"
                Server.Validation.bookingImportAccountText
                (addLedgerBooking (romanAt at) x tools (transferRequest accounts.LedgerA accounts.LedgerB) |> run)
            Expect.isEmpty (eventTypesOf x) "kein Ereignis"
            Expect.equal (liveIn accounts.LedgerB) [] "keine Gegenbuchung"

        testCase "Verwerfen nimmt die Gegenbuchung mit; an der Gegenbuchung gibt es kein Verwerfen" <| fun () ->
            let accounts = freshAccounts ()
            let x = newEntryId ()
            addLedgerBooking (romanAt at) x (bookingToolsWithout) (transferRequest accounts.LedgerA accounts.LedgerB) |> run |> unwrap |> ignore
            let y = (entryOf x).TransferEntryId |> Option.get
            expectRefused "an der Gegenbuchung" discardNotCapturedText (discardWithout y)
            Expect.equal (discardWithout x) (Ok ()) "verworfen"
            Expect.equal (lastBody x) (EntryDiscardedInBb { YnabTransactionId = None }) "ohne YNAB-Id"
            match lastBody y with
            | TransferCounterpartRemovedInBb p -> Expect.equal p.Reason PartnerDiscarded "Grund"
            | other -> failtest $"{other}"
            Expect.equal (balanceOf accounts.LedgerA, balanceOf accounts.LedgerB) (0m, 0m) "Salden"
            noFailure "Quelle" x
            noFailure "Gegenbuchung" y

        testCase "Löschen an jeder Seite nimmt die andere im selben Schritt mit" <| fun () ->
            let accounts = freshAccounts ()
            let x1, y1 = seedPair accounts
            let x2, y2 = seedPair accounts
            Expect.equal (deleteWithout x1) (Ok ()) "an der Quelle"
            Expect.equal (deleteWithout y2) (Ok ()) "an der Gegenbuchung"
            for deleted, removed, label in [ x1, y1, "Quelle"; y2, x2, "Gegenbuchung" ] do
                match lastBody deleted with
                | EntryDeletedInBb p -> Expect.isNone p.YnabTransactionId $"{label}: ohne YNAB-Id"
                | other -> failtest $"{label}: {other}"
                match lastBody removed with
                | TransferCounterpartRemovedInBb p -> Expect.equal p.Reason PartnerDeleted $"{label}: andere Seite mitgenommen"
                | other -> failtest $"{label}: {other}"
            Expect.equal (balanceOf accounts.LedgerA, balanceOf accounts.LedgerB) (0m, 0m) "Salden"

        // Wartemarke (Roman, 2026-12-09): `AwaitsCounterpartLink` bleibt gesetzt, ohne Ziel ohne sichtbare Folge.
        testCase "eine von BB angelegte Gegenbuchung: Memo, Prüfvermerk, Betrag und Löschen gehen" <| fun () ->
            let accounts = freshAccounts ()
            let x, y = seedPair accounts
            let (EntryId yGuid) = y
            Expect.isTrue (entryOf y).AwaitsCounterpartLink "die Wartemarke bleibt gesetzt"
            let view = Ledger.QueryHandlers.getLedgerEntry yGuid |> run |> Option.get
            Expect.isNone view.AmountLockReason "Betrag nicht gesperrt"
            let memo = setEntryMemo (romanAt at) y "Kasse" |> run |> unwrap
            Expect.equal memo.MemoChange MemoChanged "Memo geändert"
            Expect.equal (entryOf x).Memo (Some "Kasse") "Memo an der Quelle nachgeführt"
            let mark = setReviewMark (romanAt at) y Reviewed |> run
            Expect.isOk mark "Prüfvermerk"
            Expect.isFalse (needsReview (entryOf y)) "geprüft"
            setEntryAmount (romanAt at) y 20m |> run |> unwrap |> ignore
            Expect.equal (entryOf x).Amount (eur -20m) "Betrag an der Quelle nachgeführt"
            noFailure "Gegenbuchung" y
            Expect.equal (deleteWithout y) (Ok ()) "Löschen"
            Expect.isTrue (entryOf x).Removal.IsSome "Quelle mitgenommen"

        testCase "Übertrag setzen auf ein unbekanntes, ein geschlossenes, ein Konto außerhalb und das eigene Konto: fester Satz, kein Ereignis" <| fun () ->
            let accounts = freshAccounts ()
            let x = seedObserved accounts
            let before = eventTypesOf x
            for target, expected, label in
                [ LedgerAccountId (Guid.NewGuid()), Server.Validation.transferTargetNotBudgetText, "unbekannt"
                  accounts.LedgerClosed, Server.Validation.transferTargetNotBudgetText, "geschlossen"
                  accounts.LedgerOutsideDepot, Server.Validation.transferTargetNotBudgetText, "BB-eigen außerhalb des Budgets"
                  accounts.LedgerA, Server.Validation.transferOwnAccountText, "eigenes Konto" ] do
                expectRefused $"Setzen, {label}" expected (setTargetWithout x target)
                Expect.equal (eventTypesOf x) before $"Setzen, {label}: kein Ereignis"
                let booked = newEntryId ()
                expectRefused
                    $"Neue Buchung, {label}"
                    expected
                    (addLedgerBooking (romanAt at) booked (bookingToolsWithout) (transferRequest accounts.LedgerA target) |> run)
                Expect.isEmpty (eventTypesOf booked) $"Neue Buchung, {label}: kein Ereignis"
            Expect.equal (liveIn accounts.LedgerB) [] "keine Gegenbuchung"

        // Review ledger-fb961: geprüft wurde nur das Ziel, eine Buchung auf einem Konto außerhalb des Budgets wurde zum
        // Übertrag ins Budget. Kein Übertrag über die Grenze (Roman 2026-12-20).
        testCase "Übertrag setzen an einer Buchung auf einem Konto außerhalb des Budgets: fester Satz, kein Ereignis" <| fun () ->
            let accounts = freshAccounts ()
            let opening = newEntryId ()
            addLedgerBooking (romanAt at) opening bookingToolsWithout { transferRequest accounts.LedgerOutsideDepot accounts.LedgerA with Target = None }
            |> run
            |> unwrap
            |> ignore
            let before = eventTypesOf opening
            expectRefused "Setzen" Server.Validation.transferAccountNotBudgetText (setTargetWithout opening accounts.LedgerA)
            Expect.equal (eventTypesOf opening) before "kein Ereignis"
            Expect.equal (liveIn accounts.LedgerA) [] "keine Gegenbuchung"

        testCase "kennt BB die andere Seite nicht, lehnen Ziel wechseln, Aufheben, Betrag, Löschen und Verwerfen ohne Ereignis ab" <| fun () ->
            let accounts = freshAccounts ()
            let old, captured = seedUnknownPartner accounts
            let sentence = transferPartnerUnknownReason
            let refusedWithoutEvent (label: string) (expected: string) (entryId: EntryId) (call: unit -> Result<'a, string>) =
                let before = eventTypesOf entryId
                expectRefused label expected (call ())
                Expect.equal (eventTypesOf entryId) before $"{label}: kein Ereignis"
            refusedWithoutEvent "Ziel wechseln" sentence old (fun () -> setTargetWithout old accounts.LedgerC)
            refusedWithoutEvent "Aufheben" sentence old (fun () -> clearWithout old)
            refusedWithoutEvent "Betrag" amountTransferUnlinkedReason old (fun () -> setEntryAmount (romanAt at) old -20m |> run)
            refusedWithoutEvent "Löschen" sentence old (fun () -> deleteWithout old)
            refusedWithoutEvent "Verwerfen" sentence captured (fun () -> discardWithout captured)

        // Review ledger-n2c7d: das gleiche Ziel lehnte ohne bekannte andere Seite mit `transferPartnerUnknownReason` ab,
        // obwohl nichts zu ändern war. Der Weg mit Ziel antwortet dort `CategoryUnchanged`.
        testCase "kennt BB die andere Seite nicht, bleibt das gleiche Ziel unverändert, ohne Ereignis" <| fun () ->
            let accounts = freshAccounts ()
            let old, _ = seedUnknownPartner accounts
            let before = eventTypesOf old
            let outcome = setTargetWithout old accounts.LedgerB |> unwrap
            Expect.equal outcome.Change CategoryUnchanged "unverändert"
            Expect.equal (eventTypesOf old) before "kein Ereignis"

        // Review ledger-xbgv2 (Roman, 2026-12-13): Aufheben ohne YNAB-Ziel löste die Verbindung, sobald die andere Seite
        // ein Bankimport war, auch an BBs eigener Gegenbuchung. Lösen gilt nur, wenn beide Seiten Bankimporte sind
        // (`LedgerCounterpartTakeoverTests`); an der Gegenbuchung aus BB lehnt Aufheben weiter mit R1 ab, ohne Ereignis,
        // die Salden bleiben.
        testCase "R1: Ziel wechseln und Aufheben an der Gegenbuchung eines Bankimports lehnen ab, das gleiche Ziel bleibt unverändert, Löschen nimmt den Import mit" <| fun () ->
            let accounts = freshAccounts ()
            let importId = $"comdirect-n2c7d-{Guid.NewGuid()}"
            let x = newEntryId ()
            appendAndApply [
                { EntryId = x; OccurredAt = at; Actor = ComdirectImport
                  Body =
                    EntryImportedFromComdirect {
                        AccountId = accounts.LedgerA; ImportId = importId; ComdirectReference = $"ref-{Guid.NewGuid()}"
                        Date = day; Amount = eur -80m; Payee = Some "Geldautomat"; Memo = None; Cleared = Cleared
                        Approved = true; FlagColor = None; FlagName = None } }
            ]
            |> run
            setTargetWithout x accounts.LedgerB |> unwrap |> ignore
            let y = (entryOf x).TransferEntryId |> Option.get
            let before = eventTypesOf x @ eventTypesOf y
            let balancesBefore = balanceOf accounts.LedgerA, balanceOf accounts.LedgerB
            let same = setTargetWithout y accounts.LedgerA |> unwrap
            Expect.equal same.Change CategoryUnchanged "gleiches Ziel: unverändert, nicht R1"
            expectRefused "Ziel wechseln" transferPartnerBankImportReason (setTargetWithout y accounts.LedgerC)
            expectRefused "Aufheben" transferPartnerBankImportReason (clearWithout y)
            Expect.equal (eventTypesOf x @ eventTypesOf y) before "kein Ereignis"
            Expect.equal (balanceOf accounts.LedgerA, balanceOf accounts.LedgerB) balancesBefore "Salden unverändert"
            // An der Quelle (dem Import selbst) wandert nur die Gegenbuchung.
            setTargetWithout x accounts.LedgerC |> unwrap |> ignore
            Expect.equal (entryOf y).AccountId accounts.LedgerC "an der Quelle wandert die Gegenbuchung"
            Expect.equal (deleteWithout y) (Ok ()) "Löschen an der Gegenbuchung"
            Expect.isTrue (entryOf x).Removal.IsSome "der Import ist mitgenommen (F3)"

        // Review ledger-n2c7d: an der Gegenbuchung einer Übertragszeile meldeten Ziel wechseln und Aufheben
        // `transferPartnerUnknownReason`, obwohl BB die Aufteilung kennt. Wie Löschen und Verwerfen unterscheiden sie
        // den Fall jetzt und nennen die Aufteilung.
        testCase "Übertragszeile im Split: Ziel wechseln und Aufheben an der Gegenbuchung der Zeile nennen die Aufteilung" <| fun () ->
            let accounts = freshAccounts ()
            let split, line = seedSplitLine accounts
            let before = eventTypesOf split @ eventTypesOf line
            expectRefused "Ziel wechseln" splitCounterpartTransferReason (setTargetWithout line accounts.LedgerC)
            expectRefused "Aufheben" splitCounterpartTransferReason (clearWithout line)
            Expect.equal (eventTypesOf split @ eventTypesOf line) before "kein Ereignis"

        // Review ledger-n2c7d: `isWholeTransfer` schließt aufgeteilte Buchungen nicht aus. Eine Aufteilung, die noch
        // auf eine Gegenbuchung zeigt (YNAB hat einen Übertrag aufgeteilt, der Verweis blieb), lief ohne Ziel in den
        // Zweig für ganze Überträge und bekam `amountTransferUnlinkedReason`. Ihr Betrag geht über die Aufteilung.
        testCase "eine Aufteilung mit Verweis auf eine Gegenbuchung: der Betrag geht über die Aufteilung, kein Ereignis" <| fun () ->
            let accounts = freshAccounts ()
            let split, splitYnab =
                observedIn accounts.LedgerA -50m
                    [ { Target = ToCategory (catN.CategoryId, catN.CategoryName); Amount = eur -43m; Memo = None }
                      { Target = ToCategory (catN.CategoryId, catN.CategoryName); Amount = eur -7m; Memo = None } ]
                    None
            let other, otherYnab = observedIn accounts.LedgerB 50m [] (Some accounts.LedgerA)
            appendAndApply [
                { EntryId = split; OccurredAt = at; Actor = YnabMirror
                  Body = EntryTransferCounterpartObservedInYnab { CounterpartEntryId = other; CounterpartYnabTransactionId = otherYnab } }
                { EntryId = other; OccurredAt = at; Actor = YnabMirror
                  Body = EntryTransferCounterpartObservedInYnab { CounterpartEntryId = split; CounterpartYnabTransactionId = splitYnab } }
            ]
            |> run
            let before = eventTypesOf split @ eventTypesOf other
            expectRefused "Betrag" amountSplitRouteReason (setEntryAmount (romanAt at) split -60m |> run)
            Expect.equal (eventTypesOf split @ eventTypesOf other) before "kein Ereignis"

        testCase "Wiederherstellen an der gelöschten Seite holt die andere Seite im selben Schritt zurück, an der Quelle und an der Gegenbuchung" <| fun () ->
            let accounts = freshAccounts ()
            let x1, y1 = seedPair accounts
            let x2, y2 = seedPair accounts
            let before = [ x1; y1; x2; y2 ] |> List.map (fun id -> entryOf id, linksForEntry id |> run)
            deleteWithout x1 |> unwrap
            deleteWithout y2 |> unwrap
            Expect.equal (restoreWithout x1) (Ok ()) "an der Quelle"
            Expect.equal (restoreWithout y2) (Ok ()) "an der Gegenbuchung"
            for restored, other, label in [ x1, y1, "Quelle"; y2, x2, "Gegenbuchung" ] do
                Expect.equal
                    (lastBody restored)
                    (EntryRestoredInBb { OldYnabTransactionId = None; NewYnabTransactionId = None; NewImportId = None })
                    $"{label}: ohne YNAB-Ids"
                Expect.equal (lastBody other) (TransferCounterpartRestoredInBb { PartnerEntryId = restored }) $"{label}: andere Seite zurückgeholt"
                Expect.equal (lastHistory restored) ("In BB wiederhergestellt", None) $"{label}: Historie der Seite"
                Expect.equal
                    (lastHistory other)
                    ("In BB zurückgeholt: die andere Seite des Übertrags ist wiederhergestellt", None)
                    $"{label}: Historie der anderen Seite, ohne Betrag"
                noFailure label restored
                noFailure label other
            let after = [ x1; y1; x2; y2 ] |> List.map (fun id -> entryOf id, linksForEntry id |> run)
            Expect.equal after before "beide Paare wie vor dem Löschen, mit Verknüpfungen"
            Expect.equal (balanceOf accounts.LedgerA, balanceOf accounts.LedgerB) (-100m, 100m) "Salden"

        testCase "Wiederherstellen an der Gegenbuchung eines Bankimports holt den Import mit Bank-Referenz, import_id, Payee und Prüfvermerk zurück" <| fun () ->
            let accounts = freshAccounts ()
            let x = newEntryId ()
            appendAndApply [
                { EntryId = x; OccurredAt = at; Actor = ComdirectImport
                  Body =
                    EntryImportedFromComdirect {
                        AccountId = accounts.LedgerA; ImportId = $"comdirect-w4r8t-{Guid.NewGuid()}"; ComdirectReference = $"ref-{Guid.NewGuid()}"
                        Date = day; Amount = eur -80m; Payee = Some "Geldautomat"; Memo = None; Cleared = Uncleared
                        Approved = false; FlagColor = None; FlagName = None } }
            ]
            |> run
            setTargetWithout x accounts.LedgerB |> unwrap |> ignore
            setReviewMark (romanAt at) x Reviewed |> run |> unwrap |> ignore
            let y = (entryOf x).TransferEntryId |> Option.get
            let before = entryOf x, linksForEntry x |> run
            deleteWithout y |> unwrap
            Expect.isTrue (entryOf x).Removal.IsSome "der Import ist mitgenommen"
            Expect.equal (restoreWithout y) (Ok ()) "Wiederherstellen"
            Expect.equal (entryOf x, linksForEntry x |> run) before "Import wie vor dem Löschen"
            Expect.isTrue (isBankImport (linksForEntry x |> run)) "Bank-Referenz"
            Expect.isFalse (needsReview (entryOf x)) "Prüfvermerk"
            Expect.equal (balanceOf accounts.LedgerA, balanceOf accounts.LedgerB) (-80m, 80m) "Salden"
            noFailure "Import" x

        testCase "nach dem Wiederherstellen ist das Paar wieder ein Paar: Betrag, Ziel wechseln, Löschen und erneutes Wiederherstellen" <| fun () ->
            let accounts = freshAccounts ()
            let x, y = seedPair accounts
            deleteWithout x |> unwrap
            restoreWithout x |> unwrap
            setEntryAmount (romanAt at) x -70m |> run |> unwrap |> ignore
            Expect.equal (entryOf y).Amount (eur 70m) "Betrag an der Quelle: Gegenbuchung folgt"
            setEntryAmount (romanAt at) y 30m |> run |> unwrap |> ignore
            Expect.equal (entryOf x).Amount (eur -30m) "Betrag an der Gegenbuchung: Quelle folgt"
            setTargetWithout x accounts.LedgerC |> unwrap |> ignore
            Expect.equal (entryOf y).AccountId accounts.LedgerC "Ziel an der Quelle: Gegenbuchung zieht nach C"
            setTargetWithout y accounts.LedgerB |> unwrap |> ignore
            Expect.equal (entryOf x).AccountId accounts.LedgerB "Ziel an der Gegenbuchung: Quelle zieht nach B"
            deleteWithout y |> unwrap
            Expect.isTrue (entryOf x).Removal.IsSome "Löschen an der Gegenbuchung nimmt die Quelle mit"
            Expect.equal (restoreWithout y) (Ok ()) "erneut zurückgeholt"
            Expect.isFalse ((entryOf x).Removal.IsSome || (entryOf y).Removal.IsSome) "beide stehen wieder da"
            Expect.equal (balanceOf accounts.LedgerB, balanceOf accounts.LedgerC) (-30m, 30m) "Salden B und C"

        testCase "ein mit YNAB-Ziel gelöschter Übertrag kommt ohne Ziel an beiden Seiten zurück, die alten Verknüpfungen bleiben die aktuellen" <| fun () ->
            let accounts = freshAccounts ()
            // Altbestand aus der Zeit mit YNAB-Ziel: die eine Seite in BB gelöscht (mit YNAB-Id), die andere vom Spiegel.
            let x, y = seedYnabPair accounts
            let links = [ x; y ] |> List.map (fun id -> linksForEntry id |> run)
            appendAndApply [
                { EntryId = x; OccurredAt = at; Actor = romanInBb
                  Body = EntryDeletedInBb { deletedInBbPayloadOf (entryOf x) None with YnabTransactionId = Some "ynab-alt" } }
                { EntryId = y; OccurredAt = at; Actor = YnabMirror; Body = EntryDeletionObservedInYnab } ]
            |> run
            Expect.isTrue ((entryOf x).Removal.IsSome && (entryOf y).Removal.IsSome) "beide gelöscht"
            Expect.equal (restoreWithout x) (Ok ()) "Wiederherstellen"
            Expect.equal (lastBody y) (TransferCounterpartRestoredInBb { PartnerEntryId = x }) "andere Seite zurückgeholt"
            Expect.isFalse ((entryOf x).Removal.IsSome || (entryOf y).Removal.IsSome) "beide stehen wieder da"
            Expect.equal ([ x; y ] |> List.map (fun id -> linksForEntry id |> run)) links "Verknüpfungen unverändert, nichts abgelöst"

        testCase "lebt die andere Seite, schreibt Wiederherstellen nur an der gelöschten Seite, danach zwei lebende Buchungen" <| fun () ->
            let accounts = freshAccounts ()
            let x, y = seedPair accounts
            appendAndApply [
                { EntryId = x; OccurredAt = at; Actor = romanInBb; Body = EntryDeletedInBb (deletedInBbPayloadOf (entryOf x) None) } ]
            |> run
            let otherBefore = eventTypesOf y
            Expect.equal (restoreWithout x) (Ok ()) "Wiederherstellen"
            Expect.equal (eventTypesOf y) otherBefore "kein Ereignis an der lebenden Seite"
            Expect.equal
                (liveIn accounts.LedgerA @ liveIn accounts.LedgerB |> List.map (fun e -> e.Id) |> List.sort)
                (List.sort [ x; y ])
                "genau zwei lebende Buchungen"

        testCase "kennt BB die andere Seite nicht, lehnt Wiederherstellen ohne Ereignis ab und die Buchung bleibt gelöscht" <| fun () ->
            let accounts = freshAccounts ()
            let old, captured = seedUnknownPartner accounts
            for entryId, label in [ old, "Alt-Übertrag"; captured, "erfasst ohne Gegenbuchung" ] do
                appendAndApply [
                    { EntryId = entryId; OccurredAt = at; Actor = romanInBb
                      Body = EntryDeletedInBb (deletedInBbPayloadOf (entryOf entryId) None) } ]
                |> run
                let before = eventTypesOf entryId
                expectRefused label transferPartnerUnknownReason (restoreWithout entryId)
                Expect.equal (eventTypesOf entryId) before $"{label}: kein Ereignis"
                Expect.isTrue (entryOf entryId).Removal.IsSome $"{label}: bleibt gelöscht"

        testCase "ist die andere Seite zusammengelegt oder zurückgehalten, lehnt Wiederherstellen ohne Ereignis ab" <| fun () ->
            let accounts = freshAccounts ()
            for label, body, expected in
                [ "zusammengelegt",
                  (fun () -> EntryMergedIntoOtherObservedInYnab {
                      SurvivorEntryId = newEntryId (); SurvivorYnabTransactionId = "ynab-w4r8t-bleibt"
                      AbsorbedYnabTransactionId = "ynab-w4r8t-weg"; SurvivorPayee = None; SurvivorDate = day }),
                  entryRestoreMergedText
                  "zurückgehalten",
                  (fun () -> EntryHeldAsPossibleDuplicate {
                      Reason = "In YNAB steht eine Buchung mit gleichem Betrag."; MatchYnabTransactionId = "ynab-w4r8t-match"
                      MatchEntryId = None; Match = { Date = day; Amount = eur 50m; Payee = None; CategoryName = None } }),
                  possibleDuplicateLockedText ] do
                // Die Sperre gilt auch, wenn die andere Seite lebt (Review ledger-w4r8t): sonst würde ein Paar mit
                // gesperrter anderer Seite still wieder vollständig.
                for otherDeleted in [ true; false ] do
                    let label = if otherDeleted then $"{label}, andere Seite gelöscht" else $"{label}, andere Seite lebt"
                    let x, y = seedPair accounts
                    if otherDeleted then
                        deleteWithout x |> unwrap
                    else
                        appendAndApply [
                            { EntryId = x; OccurredAt = at; Actor = romanInBb
                              Body = EntryDeletedInBb (deletedInBbPayloadOf (entryOf x) None) } ]
                        |> run
                    appendAndApply [ { EntryId = y; OccurredAt = at; Actor = YnabMirror; Body = body () } ] |> run
                    let before = eventTypesOf x @ eventTypesOf y
                    let otherBefore = entryOf y
                    expectRefused label expected (restoreWithout x)
                    Expect.equal (eventTypesOf x @ eventTypesOf y) before $"{label}: kein Ereignis"
                    Expect.isTrue (entryOf x).Removal.IsSome $"{label}: die Buchung bleibt gelöscht"
                    Expect.equal (entryOf y) otherBefore $"{label}: die andere Seite bleibt, wie sie war"

        testCase "an der mit weggenommenen Seite lehnt Wiederherstellen ab, sie ist nicht in BB gelöscht" <| fun () ->
            let accounts = freshAccounts ()
            let x, y = seedPair accounts
            deleteWithout x |> unwrap
            let before = eventTypesOf x @ eventTypesOf y
            expectRefused "mit weggenommen" entryRestoreNotDeletedInBbText (restoreWithout y)
            Expect.equal (eventTypesOf x @ eventTypesOf y) before "kein Ereignis"
    ]

// ============================================
// Aufheben und dasselbe Ziel wieder setzen (ledger-w2gaw)
// ============================================

let private later (minutes: float) : Decision = romanAt (at.AddMinutes minutes)

/// Hebt den Übertrag an `id` zur Minute `minute` auf.
let private clearAt (minute: float) (id: EntryId) = setEntryCategory (later minute) id (Some catN.CategoryId) |> run |> unwrap |> ignore

/// Setzt den Übertrag an `id` zur Minute `minute` auf `target`.
let private setAt (minute: float) (id: EntryId) (target: LedgerAccountId) = setEntryTransfer (later minute) id target |> run |> unwrap |> ignore

let private replayedOf (id: EntryId) : Entry = CounterpartTakeoverFixture.replayedOf id

/// Beide Buchungen leben und verweisen aufeinander.
let private expectPair (x: EntryId) (y: EntryId) =
    Expect.equal (wholeTransferPartner (entryOf x) (Some (entryOf y)) |> Option.map (fun e -> e.Id)) (Some y) "Quelle → Gegenbuchung"
    Expect.equal (wholeTransferPartner (entryOf y) (Some (entryOf x)) |> Option.map (fun e -> e.Id)) (Some x) "Gegenbuchung → Quelle"
    for id in [ x; y ] do
        Expect.isNone (entryOf id).Removal "lebt"
        Expect.equal (replayedOf id) (entryOf id) "Replay = Zustand"

[<Tests>]
let clearAndSetAgainTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            seedCategories ()
            body ())

    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`); jeder Fall legt eigene Konten und Buchungen mit eindeutigen
    // Ids an.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Übertrag aufheben und wieder setzen" [

        // Bug ledger-w2gaw: „Rückgängig“ nach dem Aufheben legte eine neue Gegenbuchung an, Frage, Prüfvermerk und eigenes
        // Memo der alten fehlten.
        testCase "dasselbe Ziel holt die weggenommene andere Seite mit Frage, Prüfvermerk und Memo zurück, an jeder Seite" <| fun () ->
            for actAtCounterpart in [ false; true ] do
                let accounts = freshAccounts ()
                let x, y = seedPair accounts
                let acting, other, target = if actAtCounterpart then y, x, accounts.LedgerA else x, y, accounts.LedgerB
                Expect.isOk (askUser (later 1.0) knownUsers Guid.NewGuid other lenaUserId |> run) "gefragt"
                Expect.isOk (setReviewMark (later 2.0) other Reviewed |> run) "geprüft"
                setEntryMemo (later 3.0) other "Eigenes Memo" |> run |> ignore
                let otherBefore, balancesBefore = entryOf other, (balanceOf accounts.LedgerA, balanceOf accounts.LedgerB)
                clearAt 4.0 acting
                setAt 5.0 acting target
                Expect.equal (entryOf other) otherBefore "die andere Seite wie vor dem Aufheben"
                Expect.isSome otherBefore.OpenQuestion "mit offener Frage"
                Expect.equal (eventTypesOf other |> List.last) "TransferCounterpartRestoredInBb" "zurückgeholt"
                Expect.equal ((liveIn accounts.LedgerA).Length, (liveIn accounts.LedgerB).Length) (1, 1) "keine zweite Buchung"
                Expect.equal (balanceOf accounts.LedgerA, balanceOf accounts.LedgerB) balancesBefore "Salden wie davor"
                expectPair x y

        testCase "ohne Frage und Prüfvermerk kommt dieselbe Gegenbuchung zurück, auch beim zweiten Mal" <| fun () ->
            let accounts = freshAccounts ()
            let x, y = seedPair accounts
            for round in [ 1.0; 2.0 ] do
                clearAt (round * 10.0) x
                setAt (round * 10.0 + 1.0) x accounts.LedgerB
                expectPair x y
            Expect.equal
                (eventTypesOf y)
                [ "TransferCounterpartAddedInBb"
                  "TransferCounterpartRemovedInBb"; "TransferCounterpartRestoredInBb"
                  "TransferCounterpartRemovedInBb"; "TransferCounterpartRestoredInBb" ]
                "nur Wegnehmen und Zurückholen"
            Expect.equal (balanceOf accounts.LedgerB) 50m "zählt einmal"

        testCase "hat sich der Betrag geändert, legt BB eine neue Gegenbuchung an und die alte bleibt weggenommen" <| fun () ->
            let accounts = freshAccounts ()
            let x, y = seedPair accounts
            clearAt 1.0 x
            setEntryAmount (later 2.0) x -70m |> run |> unwrap |> ignore
            setAt 3.0 x accounts.LedgerB
            let fresh = (entryOf x).TransferEntryId.Value
            Expect.notEqual fresh y "eine neue"
            Expect.isSome (entryOf y).Removal "die alte bleibt weg"
            Expect.equal (balanceOf accounts.LedgerB) 70m "nur die neue zählt"
            expectPair x fresh

        testCase "ein seit dem Aufheben geändertes Memo der Buchung folgt an die zurückgeholte Seite" <| fun () ->
            let accounts = freshAccounts ()
            let x, y = seedPair accounts
            clearAt 1.0 x
            setEntryMemo (later 2.0) x "Neu" |> run |> ignore
            setAt 3.0 x accounts.LedgerB
            Expect.equal (entryOf y).Memo (Some "Neu") "folgt"
            expectPair x y

        testCase "steht im Zielkonto eine passende echte Buchung, verbindet BB diese, die weggenommene bleibt weg" <| fun () ->
            let accounts = freshAccounts ()
            let x, y = seedPair accounts
            clearAt 1.0 x
            let real, _ = observedIn accounts.LedgerB 50m [] None
            setAt 2.0 x accounts.LedgerB
            expectPair x real
            Expect.isSome (entryOf y).Removal "bleibt weg"
            Expect.equal (balanceOf accounts.LedgerB) 50m "zählt einmal"

        testCase "anderes Ziel, dann zurück: die mitgezogene Gegenbuchung bleibt die eine, die alte lebt nicht auf" <| fun () ->
            let accounts = freshAccounts ()
            let x, y = seedPair accounts
            clearAt 1.0 x
            setAt 2.0 x accounts.LedgerC
            let moved = (entryOf x).TransferEntryId.Value
            Expect.notEqual moved y "im anderen Konto eine neue"
            setAt 3.0 x accounts.LedgerB
            expectPair x moved
            Expect.isSome (entryOf y).Removal "die alte bleibt weg"
            // Zwei weggenommene Seiten im selben Konto: die zuletzt weggenommene kommt zurück.
            clearAt 4.0 x
            setAt 5.0 x accounts.LedgerB
            expectPair x moved
            Expect.isSome (entryOf y).Removal "die ältere bleibt weg"
            Expect.equal (balanceOf accounts.LedgerB, balanceOf accounts.LedgerC) (50m, 0m) "zählt einmal"

        testCase "nur die unveränderte, durch das Aufheben an dieser Buchung weggenommene Seite kommt zurück" <| fun () ->
            let accounts = freshAccounts ()
            let x, y = seedPair accounts
            clearAt 1.0 x
            let bodiesOf id = loadEventsForEntry id |> run |> List.map (fun r -> r.Event)
            let side, sideEvents, removed, events = entryOf x, bodiesOf x, entryOf y, bodiesOf y
            let revived side sideEvents entry events =
                revivableCounterpart side sideEvents accounts.LedgerB [ entry, events ] |> Option.map (fun r -> r.Entry.Id)
            let withReason reason =
                events
                |> List.map (fun e ->
                    match e.Body with
                    | TransferCounterpartRemovedInBb p -> { e with Body = TransferCounterpartRemovedInBb { p with Reason = reason } }
                    | _ -> e)
            Expect.equal (revived side sideEvents removed events) (Some y) "unverändert"
            let memo = { List.last events with Body = EntryMemoChangedInBb { OldMemo = None; NewMemo = Some "x" } }
            Expect.isNone (revived side sideEvents removed (events @ [ memo ])) "weiteres Ereignis an der weggenommenen Seite"
            for reason in [ PartnerDeleted; PartnerDiscarded; ReplacedByImport ] do
                Expect.isNone (revived side sideEvents removed (withReason reason)) $"{reason}"
            let withoutClearing = sideEvents |> List.filter (fun e -> match e.Body with EntryTransferTargetClearedInBb _ -> false | _ -> true)
            Expect.isNone (revived side withoutClearing removed events) "als Zeile einer Aufteilung weggefallen, nicht durch Aufheben"
            Expect.isNone (revived { side with Amount = eur -51m } sideEvents removed events) "anderer Betrag"
            Expect.isNone (revived { side with AccountId = accounts.LedgerC } sideEvents removed events) "Buchung in einem anderen Konto"
            Expect.isNone (revived side sideEvents { removed with AccountId = accounts.LedgerC } events) "nicht im Zielkonto"
            Expect.isNone (revived side sideEvents { removed with TransferEntryId = Some (newEntryId ()) } events) "andere Partnerseite"
    ]
