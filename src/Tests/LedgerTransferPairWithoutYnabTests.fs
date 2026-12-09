module LedgerTransferPairWithoutYnabTests

// Übertrag ohne YNAB-Ziel (ledger-n2c7d, ADR 0112 Punkt 4, ADR 0113): BB führt beide Seiten allein. Übertrag setzen,
// Ziel wechseln, Aufheben, Betrag ändern, „Neue Buchung“ als Übertrag, Verwerfen und Löschen schreiben die Ereignisse
// beider Seiten in einem Anhängen, ohne YNAB-Aufruf, ohne Fehlschlag, ohne Spiegel-Auslöser. Wiederherstellen holt die
// mit weggenommene andere Seite im selben Anhängen zurück (ledger-w4r8t).
//
// Befehle gegen In-Memory-SQLite (Gruppe `TestGroups.InMemoryDb`). Ohne Ziel bekommen die Befehle `None` statt der
// YNAB-Werkzeuge; wo ein Werkzeug-Record nötig ist („Neue Buchung“), wirft jedes YNAB-Feld. Die Konten stehen in
// `ledger_accounts` ohne Übertrags-Payee: ohne Ziel braucht BB keine.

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

/// Die Konten eines Testfalls: A (Giro), B (Bar), C (Tagesgeld) offen, D geschlossen; alle ohne Übertrags-Payee.
type private Accounts = {
    A: YnabAccountId
    B: YnabAccountId
    C: YnabAccountId
    Closed: YnabAccountId
    LedgerA: LedgerAccountId
    LedgerB: LedgerAccountId
    LedgerC: LedgerAccountId
    NameA: string
    NameB: string
    NameC: string
}

let private freshAccounts () : Accounts =
    let suffix = Guid.NewGuid().ToString("N").Substring(0, 6)
    let ynab () = YnabAccountId (Guid.NewGuid())
    let ledger () = LedgerAccountId (Guid.NewGuid())
    let a, b, c, closed = ynab (), ynab (), ynab (), ynab ()
    let la, lb, lc = ledger (), ledger (), ledger ()
    let save id acc name isClosed =
        saveMirroredAccount { Id = id; Name = name; Kind = BankAccount; Link = YnabMirrored acc; Closed = isClosed } None None
        |> run
    save la a $"Giro {suffix}" false
    save lb b $"Bar {suffix}" false
    save lc c $"Tagesgeld {suffix}" false
    save (ledger ()) closed $"Altes Konto {suffix}" true
    { A = a; B = b; C = c; Closed = closed; LedgerA = la; LedgerB = lb; LedgerC = lc
      NameA = $"Giro {suffix}"; NameB = $"Bar {suffix}"; NameC = $"Tagesgeld {suffix}" }

let private seedCategories () =
    upsertCategories [ { Id = catN.CategoryId; Name = catN.CategoryName; GroupName = "Alltag"; Available = None; Hidden = false } ]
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
    (transferAccount: YnabAccountId option)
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
              { Target = ToTransfer (accounts.B, accounts.NameB); Amount = eur -7m; Memo = None } ]
            None
    let line, lineYnab = observedIn accounts.LedgerB 7m [] (Some accounts.A)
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
    loadEntriesForAccount account |> run |> List.filter (fun e -> not e.DeletedInYnab)

let private balanceOf (account: LedgerAccountId) : decimal = liveIn account |> List.sumBy (fun e -> e.Amount.Amount)

/// Kein Fehlschlag und kein Sende-Ereignis an der Buchung. Dass ohne Ziel kein YNAB-Aufruf geschieht, ist hier Bauweise
/// (die Befehle bekommen keine Werkzeuge); beobachtbar ist es nur im Adapter-Test (`portsWithoutTarget` in
/// `LedgerBookingCaptureTests`).
let private noFailure (label: string) (entryId: EntryId) =
    let entry = entryOf entryId
    Expect.isNone entry.CategorizationWriteBackFailure $"{label}: kein Kategorie-Fehlschlag"
    Expect.isNone entry.AmountWriteBackFailure $"{label}: kein Betrags-Fehlschlag"
    Expect.isFalse
        (eventTypesOf entryId |> List.exists (fun t -> t.EndsWith "WriteBackFailed" || t.EndsWith "SentToYnab"))
        $"{label}: kein Fehlschlag- und kein Sende-Ereignis"

/// Übertrag setzen ohne YNAB-Ziel; `triggers` zählt Spiegel-Anstöße.
let private setTargetWithout (triggers: int ref) (entryId: EntryId) (target: YnabAccountId) =
    setEntryTransfer at None (fun () -> triggers.Value <- triggers.Value + 1) entryId target |> run

let private clearWithout (entryId: EntryId) =
    setEntryCategory at None None entryId (Some catN.CategoryId) |> run

let private deleteWithout (triggers: int ref) (entryId: EntryId) =
    deleteEntry at None (fun () -> triggers.Value <- triggers.Value + 1) entryId |> run

let private discardWithout (triggers: int ref) (entryId: EntryId) =
    discardCapturedBooking at loadEntryOrigin None (fun () -> triggers.Value <- triggers.Value + 1) entryId |> run

/// Die Werkzeuge von „Neue Buchung“ ohne YNAB-Ziel: kein Push, keine Payee-Liste, keine Übertrags-Ziele mit Payee
/// (ohne Ziel prüft BB gegen `LedgerAccounts`), `TriggerMirror` zählt.
let private bookingToolsWithout (triggers: int ref) : LedgerBookingTools = {
    LedgerAccounts = fun () -> loadAccounts ()
    ImportAccount = fun () -> async.Return None
    TransferAccounts = fun () -> async.Return []
    FetchPayees = None
    ResolveCategory = fun _ -> async.Return (Ok catN)
    Push = None
    TriggerMirror = fun () -> triggers.Value <- triggers.Value + 1
}

let private transferRequest (from: LedgerAccountId) (target: YnabAccountId) : LedgerBookingRequest = {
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
    setTargetWithout (ref 0) x accounts.B |> unwrap |> ignore
    x, (entryOf x).TransferEntryId |> Option.get

/// Zwei Überträge nach B, deren andere Seite BB nicht kennt: ein Alt-Übertrag aus YNAB (Gegenbuchung nie verknüpft)
/// und eine wie vor ledger-g6x1m erfasste Buchung ohne Gegenbuchung in BB. Liefert beide.
let private seedUnknownPartner (accounts: Accounts) : EntryId * EntryId =
    let targetSet =
        EntryTransferTargetSetInBb {
            OldCategory = None; OldPayee = Some "Automat"; OldTransferAccountId = None
            NewTransferAccountId = accounts.B; NewTransferAccountName = accounts.NameB
            TransferPayeeId = Some "payee-alt"; NewPayee = Some $"Transfer : {accounts.NameB}"; CounterpartEntryId = None }
    let old = seedObserved accounts
    appendAndApply [ { EntryId = old; OccurredAt = at; Actor = UserInBb; Body = targetSet } ] |> run
    let captured = newEntryId ()
    appendAndApply [
        { EntryId = captured; OccurredAt = at; Actor = UserInBb
          Body =
            CashExpenseAdded {
                AccountId = accounts.LedgerA; Date = day; Amount = eur -10m; Payee = Some "Automat"; Memo = None
                Category = None; Cleared = Uncleared; Approved = false; ImportId = None } }
        { EntryId = captured; OccurredAt = at; Actor = UserInBb; Body = targetSet }
    ]
    |> run
    old, captured

/// Ein Übertrag aus YNAB von A nach B, beide Seiten vom Spiegel verknüpft (BB führt sie als Partner). Liefert beide.
let private seedYnabPair (accounts: Accounts) : EntryId * EntryId =
    let x, xYnab = observedIn accounts.LedgerA -50m [] (Some accounts.B)
    let y, yYnab = observedIn accounts.LedgerB 50m [] (Some accounts.A)
    appendAndApply [
        { EntryId = x; OccurredAt = at; Actor = YnabMirror
          Body = EntryTransferCounterpartObservedInYnab { CounterpartEntryId = y; CounterpartYnabTransactionId = yYnab } }
        { EntryId = y; OccurredAt = at; Actor = YnabMirror
          Body = EntryTransferCounterpartObservedInYnab { CounterpartEntryId = x; CounterpartYnabTransactionId = xYnab } }
    ]
    |> run
    x, y

/// Wiederherstellen ohne YNAB-Ziel; `triggers` zählt Spiegel-Anstöße.
let private restoreWithout (triggers: int ref) (entryId: EntryId) =
    restoreDeletedEntry at None (fun () -> triggers.Value <- triggers.Value + 1) entryId |> run

/// Satz und Betrag der letzten Historien-Zeile einer Buchung.
let private lastHistory (entryId: EntryId) : string * Money option =
    let line = loadEventsForEntry entryId |> run |> List.last |> Ledger.QueryHandlers.ReadModel.toHistoryLine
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
            addLedgerBooking at captured (bookingToolsWithout (ref 0))
                { transferRequest accounts.LedgerA accounts.B with Target = Some (BookOnCategory catN.CategoryId) }
            |> run |> ignore
            for x, label in [ observed, "gespiegelt"; captured, "in BB erfasst, nicht verknüpft" ] do
                let amount = (entryOf x).Amount.Amount
                let beforeA, beforeB = balanceOf accounts.LedgerA, balanceOf accounts.LedgerB
                let triggers = ref 0
                let outcome = setTargetWithout triggers x accounts.B |> unwrap
                Expect.equal outcome.Change CategoryChanged $"{label}: geändert"
                Expect.equal outcome.WriteBack CategoryNotSent $"{label}: nicht gesendet"
                Expect.equal triggers.Value 0 $"{label}: kein Spiegel"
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
            let triggers = ref 0
            let unchanged = setTargetWithout triggers x accounts.B |> unwrap
            Expect.equal unchanged.Change CategoryUnchanged "gleiches Ziel: unverändert"
            Expect.equal (eventTypesOf y) [ "TransferCounterpartAddedInBb" ] "gleiches Ziel: kein Ereignis"
            // An der Quelle: B → C, die Gegenbuchung zieht nach C.
            let outcome = setTargetWithout triggers x accounts.C |> unwrap
            Expect.equal outcome.WriteBack CategoryNotSent "an der Quelle: nicht gesendet"
            Expect.equal (entryOf y).AccountId accounts.LedgerC "an der Quelle: Gegenbuchung in C"
            Expect.equal (eventTypesOf y |> List.last) "TransferCounterpartMovedInBb" "an der Quelle: verschoben"
            Expect.equal (entryOf x).TransferEntryId (Some y) "dieselbe Gegenbuchung"
            Expect.equal (balanceOf accounts.LedgerB, balanceOf accounts.LedgerC) (0m, 50m) "Salden B und C"
            // An der Gegenbuchung (in C, Ziel A): Ziel B, die Quelle zieht von A nach B.
            setTargetWithout triggers y accounts.B |> unwrap |> ignore
            Expect.equal (entryOf x).AccountId accounts.LedgerB "an der Gegenbuchung: Quelle in B"
            Expect.equal (entryOf y).TransferAccountId (Some accounts.B) "an der Gegenbuchung: Ziel B"
            Expect.equal (entryOf y).TransferEntryId (Some x) "dieselbe Quelle"
            Expect.equal
                (balanceOf accounts.LedgerA, balanceOf accounts.LedgerB, balanceOf accounts.LedgerC)
                (0m, -50m, 50m)
                "Salden A, B, C"
            Expect.equal triggers.Value 0 "kein Spiegel"
            noFailure "Quelle" x
            noFailure "Gegenbuchung" y

        testCase "Aufheben an jeder Seite: die andere Seite fällt im selben Schritt weg; ohne Payee davor „ohne Payee“" <| fun () ->
            let accounts = freshAccounts ()
            let x1, y1 = seedPair accounts
            let outcome = clearWithout x1 |> unwrap
            Expect.equal outcome.WriteBack CategoryNotSent "an der Quelle: nicht gesendet"
            Expect.equal outcome.PreviousTransferAccountId (Some accounts.B) "vorher B"
            let source = entryOf x1
            Expect.equal source.Category (Some catN) "Quelle mit Kategorie"
            Expect.equal source.Payee (Some "Automat") "Payee von vor dem Übertrag"
            Expect.isNone source.TransferAccountId "kein Übertrag mehr"
            Expect.isTrue (entryOf y1).DeletedInYnab "Gegenbuchung weggenommen"
            match lastBody y1 with
            | TransferCounterpartRemovedInBb p -> Expect.equal p.Reason TransferCleared "Wegnehmen-Ereignis mit Grund"
            | other -> failtest $"{other}"
            let x2, y2 = seedPair accounts
            clearWithout y2 |> unwrap |> ignore
            let counterpart = entryOf y2
            Expect.equal counterpart.Category (Some catN) "Gegenbuchung mit Kategorie"
            Expect.isNone counterpart.Payee "ohne Payee davor: „ohne Payee“"
            Expect.isTrue (entryOf x2).DeletedInYnab "Quelle weggenommen"
            Expect.equal (balanceOf accounts.LedgerA, balanceOf accounts.LedgerB) (-50m, 50m) "Salden: je eine Seite bleibt"
            for id in [ x1; y1; x2; y2 ] do noFailure "Aufheben" id

        testCase "Betrag ändern an jeder Seite: die andere Seite folgt im selben Schritt, ohne Senden" <| fun () ->
            let accounts = freshAccounts ()
            let x, y = seedPair accounts
            let outcome = setEntryAmount at None None x -70m |> run |> unwrap
            Expect.equal outcome.AmountChange AmountChanged "geändert"
            Expect.equal outcome.AmountWriteBack AmountNotSent "nicht gesendet"
            Expect.equal outcome.CounterpartEntryId (Some (let (EntryId g) = y in g)) "Gegenbuchung nachgezogen"
            Expect.equal (entryOf y).Amount (eur 70m) "Gegenbuchung +70"
            setEntryAmount at None None y 30m |> run |> unwrap |> ignore
            Expect.equal (entryOf x).Amount (eur -30m) "an der Gegenbuchung: Quelle −30"
            Expect.equal (balanceOf accounts.LedgerA, balanceOf accounts.LedgerB) (-30m, 30m) "Salden"
            noFailure "Quelle" x
            noFailure "Gegenbuchung" y

        testCase "Betrag unverändert an einem Übertrag: unverändert, an keiner Seite ein Ereignis" <| fun () ->
            let accounts = freshAccounts ()
            let x, y = seedPair accounts
            let before = eventTypesOf x, eventTypesOf y
            let outcome = setEntryAmount at None None x -50m |> run |> unwrap
            Expect.equal outcome.AmountChange AmountUnchanged "unverändert"
            Expect.equal outcome.AmountWriteBack AmountNotSent "nicht gesendet"
            Expect.equal (eventTypesOf x, eventTypesOf y) before "kein Ereignis"

        // Dieselben Sperren wie im Lesepfad (`amountNotChangeableReason` ohne Ziel), mit Partner.
        testCase "Betrag eines Übertrags mit abgeglichener Quelle, abgeglichener oder gelöschter Gegenseite: Satz des Lesepfads, kein Ereignis" <| fun () ->
            let accounts = freshAccounts ()
            for label, onSource, body, expected in
                [ "Quelle abgeglichen", true,
                  EntryClearedStateChangeObservedInYnab { OldCleared = Cleared; NewCleared = Reconciled }, amountReconciledReason
                  "Gegenseite abgeglichen", false,
                  EntryClearedStateChangeObservedInYnab { OldCleared = Uncleared; NewCleared = Reconciled }, amountReconciledReason
                  "Gegenseite gelöscht", false, EntryDeletionObservedInYnab, amountDeletedReason ] do
                let x, y = seedPair accounts
                appendAndApply [ { EntryId = (if onSource then x else y); OccurredAt = at; Actor = YnabMirror; Body = body } ] |> run
                let before = eventTypesOf x, eventTypesOf y
                let (EntryId xGuid) = x
                let view = Ledger.QueryHandlers.getLedgerEntry false xGuid |> run |> Option.get
                Expect.equal view.AmountLockReason (Some expected) $"{label}: Lesepfad"
                expectRefused label expected (setEntryAmount at None None x -70m |> run)
                Expect.equal (eventTypesOf x, eventTypesOf y) before $"{label}: kein Ereignis"

        testCase "Neue Buchung als Übertrag: beide Seiten in einem Schritt, kein Push, kein Spiegel" <| fun () ->
            let accounts = freshAccounts ()
            let x = newEntryId ()
            let triggers = ref 0
            let created = addLedgerBooking at x (bookingToolsWithout triggers) (transferRequest accounts.LedgerA accounts.B) |> run |> unwrap
            Expect.isNone created.PushFailure "kein Push-Fehler"
            Expect.equal created.AccountName accounts.NameA "Konto"
            Expect.equal triggers.Value 0 "kein Spiegel"
            Expect.equal (eventTypesOf x) [ "CashExpenseAdded"; "EntryTransferTargetSetInBb" ] "Erfassen und Übertrag"
            match lastBody x with
            | EntryTransferTargetSetInBb p -> Expect.isNone p.TransferPayeeId "ohne Übertrags-Payee"
            | other -> failtest $"{other}"
            let y = (entryOf x).TransferEntryId |> Option.get
            Expect.equal (entryOf y).TransferEntryId (Some x) "gegenseitig"
            Expect.equal (entryOf y).Memo (Some "Bargeld holen") "Memo der Quelle"
            Expect.equal (entryOf y).TransferAccountId (Some accounts.A) "Gegenbuchung zeigt aufs Konto der Quelle"
            Expect.equal (entryOf y).Payee (Some $"Transfer : {accounts.NameA}") "Gegenbuchung mit Payee der Quelle"
            Expect.equal (balanceOf accounts.LedgerA, balanceOf accounts.LedgerB) (-40m, 40m) "Salden sofort"
            noFailure "Quelle" x
            noFailure "Gegenbuchung" y

        testCase "Aufheben an einer per Neue Buchung erfassten Quelle: sie trägt wieder den erfassten Payee" <| fun () ->
            let accounts = freshAccounts ()
            let x = newEntryId ()
            addLedgerBooking at x (bookingToolsWithout (ref 0)) (transferRequest accounts.LedgerA accounts.B) |> run |> unwrap |> ignore
            let y = (entryOf x).TransferEntryId |> Option.get
            clearWithout x |> unwrap |> ignore
            Expect.equal (entryOf x).Payee (Some "Geldautomat") "erfasster Payee"
            Expect.isTrue (entryOf y).DeletedInYnab "Gegenbuchung weggenommen"

        testCase "Neue Buchung als Übertrag vom Import-Konto lehnt ab, kein Ereignis, keine Gegenbuchung" <| fun () ->
            let accounts = freshAccounts ()
            let x = newEntryId ()
            let tools = { bookingToolsWithout (ref 0) with ImportAccount = fun () -> async.Return (Some accounts.A) }
            expectRefused
                "Import-Konto"
                Server.Validation.bookingImportAccountText
                (addLedgerBooking at x tools (transferRequest accounts.LedgerA accounts.B) |> run)
            Expect.isEmpty (eventTypesOf x) "kein Ereignis"
            Expect.equal (liveIn accounts.LedgerB) [] "keine Gegenbuchung"

        testCase "Verwerfen nimmt die Gegenbuchung mit; an der Gegenbuchung gibt es kein Verwerfen" <| fun () ->
            let accounts = freshAccounts ()
            let x = newEntryId ()
            addLedgerBooking at x (bookingToolsWithout (ref 0)) (transferRequest accounts.LedgerA accounts.B) |> run |> unwrap |> ignore
            let y = (entryOf x).TransferEntryId |> Option.get
            let triggers = ref 0
            expectRefused "an der Gegenbuchung" discardNotCapturedText (discardWithout triggers y)
            Expect.equal (discardWithout triggers x) (Ok ()) "verworfen"
            Expect.equal (lastBody x) (EntryDiscardedInBb { YnabTransactionId = None }) "ohne YNAB-Id"
            match lastBody y with
            | TransferCounterpartRemovedInBb p -> Expect.equal p.Reason PartnerDiscarded "Grund"
            | other -> failtest $"{other}"
            Expect.equal (balanceOf accounts.LedgerA, balanceOf accounts.LedgerB) (0m, 0m) "Salden"
            Expect.equal triggers.Value 0 "kein Spiegel"
            noFailure "Quelle" x
            noFailure "Gegenbuchung" y

        testCase "Löschen an jeder Seite nimmt die andere im selben Schritt mit" <| fun () ->
            let accounts = freshAccounts ()
            let x1, y1 = seedPair accounts
            let x2, y2 = seedPair accounts
            let triggers = ref 0
            Expect.equal (deleteWithout triggers x1) (Ok ()) "an der Quelle"
            Expect.equal (deleteWithout triggers y2) (Ok ()) "an der Gegenbuchung"
            for deleted, removed, label in [ x1, y1, "Quelle"; y2, x2, "Gegenbuchung" ] do
                match lastBody deleted with
                | EntryDeletedInBb p -> Expect.isNone p.YnabTransactionId $"{label}: ohne YNAB-Id"
                | other -> failtest $"{label}: {other}"
                match lastBody removed with
                | TransferCounterpartRemovedInBb p -> Expect.equal p.Reason PartnerDeleted $"{label}: andere Seite mitgenommen"
                | other -> failtest $"{label}: {other}"
            Expect.equal (balanceOf accounts.LedgerA, balanceOf accounts.LedgerB) (0m, 0m) "Salden"
            Expect.equal triggers.Value 0 "kein Spiegel"

        // Wartemarke (Roman, 2026-12-09): `AwaitsCounterpartLink` bleibt gesetzt, ohne Ziel ohne sichtbare Folge.
        testCase "eine von BB angelegte Gegenbuchung: kein Hinweis „nicht in YNAB“, Memo, Prüfvermerk, Betrag und Löschen gehen" <| fun () ->
            let accounts = freshAccounts ()
            let x, y = seedPair accounts
            let (EntryId yGuid) = y
            Expect.isTrue (entryOf y).AwaitsCounterpartLink "die Wartemarke bleibt gesetzt"
            let view = Ledger.QueryHandlers.getLedgerEntry false yGuid |> run |> Option.get
            Expect.isFalse view.AwaitsYnab "keine Marke „nicht in YNAB“"
            Expect.isNone view.AmountLockReason "Betrag nicht gesperrt"
            Expect.isFalse
                (Ledger.QueryHandlers.getEntriesNotInYnab false |> run |> List.exists (fun e -> e.EntryId = yGuid))
                "nicht in „Buchung nicht in YNAB“"
            let memo = setEntryMemo at None y "Kasse" |> run |> unwrap
            Expect.equal memo.MemoChange MemoChanged "Memo geändert"
            Expect.equal (entryOf x).Memo (Some "Kasse") "Memo an der Quelle nachgeführt"
            let mark = setReviewMark at None y Reviewed |> run
            Expect.isOk mark "Prüfvermerk"
            Expect.isFalse (needsReview (entryOf y)) "geprüft"
            setEntryAmount at None None y 20m |> run |> unwrap |> ignore
            Expect.equal (entryOf x).Amount (eur -20m) "Betrag an der Quelle nachgeführt"
            noFailure "Gegenbuchung" y
            Expect.equal (deleteWithout (ref 0) y) (Ok ()) "Löschen"
            Expect.isTrue (entryOf x).DeletedInYnab "Quelle mitgenommen"

        testCase "Übertrag setzen auf ein unbekanntes, ein geschlossenes und das eigene Konto: fester Satz, kein Ereignis" <| fun () ->
            let accounts = freshAccounts ()
            let x = seedObserved accounts
            let before = eventTypesOf x
            let triggers = ref 0
            for target, expected, label in
                [ YnabAccountId (Guid.NewGuid()), Server.Validation.transferTargetNotBudgetText, "unbekannt"
                  accounts.Closed, Server.Validation.transferTargetNotBudgetText, "geschlossen"
                  accounts.A, Server.Validation.transferOwnAccountText, "eigenes Konto" ] do
                expectRefused $"Setzen, {label}" expected (setTargetWithout triggers x target)
                Expect.equal (eventTypesOf x) before $"Setzen, {label}: kein Ereignis"
                let booked = newEntryId ()
                expectRefused
                    $"Neue Buchung, {label}"
                    expected
                    (addLedgerBooking at booked (bookingToolsWithout triggers) (transferRequest accounts.LedgerA target) |> run)
                Expect.isEmpty (eventTypesOf booked) $"Neue Buchung, {label}: kein Ereignis"
            Expect.equal (liveIn accounts.LedgerB) [] "keine Gegenbuchung"
            Expect.equal triggers.Value 0 "kein Spiegel"

        testCase "kennt BB die andere Seite nicht, lehnen Ziel wechseln, Aufheben, Betrag, Löschen und Verwerfen ohne Ereignis ab" <| fun () ->
            let accounts = freshAccounts ()
            let old, captured = seedUnknownPartner accounts
            let triggers = ref 0
            let sentence = transferPartnerUnknownReason
            let refusedWithoutEvent (label: string) (expected: string) (entryId: EntryId) (call: unit -> Result<'a, string>) =
                let before = eventTypesOf entryId
                expectRefused label expected (call ())
                Expect.equal (eventTypesOf entryId) before $"{label}: kein Ereignis"
            refusedWithoutEvent "Ziel wechseln" sentence old (fun () -> setTargetWithout triggers old accounts.C)
            refusedWithoutEvent "Aufheben" sentence old (fun () -> clearWithout old)
            refusedWithoutEvent "Betrag" amountTransferUnlinkedReason old (fun () -> setEntryAmount at None None old -20m |> run)
            refusedWithoutEvent "Löschen" sentence old (fun () -> deleteWithout triggers old)
            refusedWithoutEvent "Verwerfen" sentence captured (fun () -> discardWithout triggers captured)
            Expect.equal triggers.Value 0 "kein Spiegel"

        // Review ledger-n2c7d: das gleiche Ziel lehnte ohne bekannte andere Seite mit `transferPartnerUnknownReason` ab,
        // obwohl nichts zu ändern war. Der Weg mit Ziel antwortet dort `CategoryUnchanged`.
        testCase "kennt BB die andere Seite nicht, bleibt das gleiche Ziel unverändert, ohne Ereignis" <| fun () ->
            let accounts = freshAccounts ()
            let old, _ = seedUnknownPartner accounts
            let before = eventTypesOf old
            let outcome = setTargetWithout (ref 0) old accounts.B |> unwrap
            Expect.equal outcome.Change CategoryUnchanged "unverändert"
            Expect.equal (eventTypesOf old) before "kein Ereignis"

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
            setTargetWithout (ref 0) x accounts.B |> unwrap |> ignore
            let y = (entryOf x).TransferEntryId |> Option.get
            let before = eventTypesOf x @ eventTypesOf y
            let same = setTargetWithout (ref 0) y accounts.A |> unwrap
            Expect.equal same.Change CategoryUnchanged "gleiches Ziel: unverändert, nicht R1"
            expectRefused "Ziel wechseln" transferPartnerBankImportReason (setTargetWithout (ref 0) y accounts.C)
            expectRefused "Aufheben" transferPartnerBankImportReason (clearWithout y)
            Expect.equal (eventTypesOf x @ eventTypesOf y) before "kein Ereignis"
            // An der Quelle (dem Import selbst) wandert nur die Gegenbuchung.
            setTargetWithout (ref 0) x accounts.C |> unwrap |> ignore
            Expect.equal (entryOf y).AccountId accounts.LedgerC "an der Quelle wandert die Gegenbuchung"
            Expect.equal (deleteWithout (ref 0) y) (Ok ()) "Löschen an der Gegenbuchung"
            Expect.isTrue (entryOf x).DeletedInYnab "der Import ist mitgenommen (F3)"

        // Übertragszeilen im Split bleiben bis ledger-s2f8v gesperrt, auch an der Gegenbuchung einer Zeile: sie zeigt auf
        // die aufgeteilte Buchung, die BB nicht als Partner führt.
        testCase "Übertragszeile im Split: Löschen an der Aufteilung und an der Gegenbuchung der Zeile lehnt weiter ab" <| fun () ->
            let accounts = freshAccounts ()
            let split, line = seedSplitLine accounts
            let before = eventTypesOf split @ eventTypesOf line
            expectRefused "an der Aufteilung" deleteTransferWithoutYnabReason (deleteWithout (ref 0) split)
            expectRefused "an der Gegenbuchung der Zeile" deleteTransferWithoutYnabReason (deleteWithout (ref 0) line)
            expectRefused "Betrag an der Gegenbuchung der Zeile" amountSplitCounterpartReason (setEntryAmount at None None line 9m |> run)
            Expect.equal (eventTypesOf split @ eventTypesOf line) before "kein Ereignis"

        // Review ledger-n2c7d: an der Gegenbuchung einer Übertragszeile meldeten Ziel wechseln und Aufheben
        // `transferPartnerUnknownReason`, obwohl BB die Aufteilung kennt. Wie Löschen und Verwerfen unterscheiden sie
        // den Fall jetzt und nennen die Aufteilung.
        testCase "Übertragszeile im Split: Ziel wechseln und Aufheben an der Gegenbuchung der Zeile nennen die Aufteilung" <| fun () ->
            let accounts = freshAccounts ()
            let split, line = seedSplitLine accounts
            let before = eventTypesOf split @ eventTypesOf line
            expectRefused "Ziel wechseln" splitTransferWithoutYnabReason (setTargetWithout (ref 0) line accounts.C)
            expectRefused "Aufheben" splitTransferWithoutYnabReason (clearWithout line)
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
            let other, otherYnab = observedIn accounts.LedgerB 50m [] (Some accounts.A)
            appendAndApply [
                { EntryId = split; OccurredAt = at; Actor = YnabMirror
                  Body = EntryTransferCounterpartObservedInYnab { CounterpartEntryId = other; CounterpartYnabTransactionId = otherYnab } }
                { EntryId = other; OccurredAt = at; Actor = YnabMirror
                  Body = EntryTransferCounterpartObservedInYnab { CounterpartEntryId = split; CounterpartYnabTransactionId = splitYnab } }
            ]
            |> run
            let before = eventTypesOf split @ eventTypesOf other
            expectRefused "Betrag" amountSplitRouteReason (setEntryAmount at None None split -60m |> run)
            Expect.equal (eventTypesOf split @ eventTypesOf other) before "kein Ereignis"

        testCase "Wiederherstellen an der gelöschten Seite holt die andere Seite im selben Schritt zurück, an der Quelle und an der Gegenbuchung" <| fun () ->
            let accounts = freshAccounts ()
            let x1, y1 = seedPair accounts
            let x2, y2 = seedPair accounts
            let before = [ x1; y1; x2; y2 ] |> List.map (fun id -> entryOf id, linksForEntry id |> run)
            let triggers = ref 0
            deleteWithout triggers x1 |> unwrap
            deleteWithout triggers y2 |> unwrap
            Expect.equal (restoreWithout triggers x1) (Ok ()) "an der Quelle"
            Expect.equal (restoreWithout triggers y2) (Ok ()) "an der Gegenbuchung"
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
            Expect.equal triggers.Value 0 "kein Spiegel"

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
            setTargetWithout (ref 0) x accounts.B |> unwrap |> ignore
            setReviewMark at None x Reviewed |> run |> unwrap |> ignore
            let y = (entryOf x).TransferEntryId |> Option.get
            let before = entryOf x, linksForEntry x |> run
            let triggers = ref 0
            deleteWithout triggers y |> unwrap
            Expect.isTrue (entryOf x).DeletedInYnab "der Import ist mitgenommen"
            Expect.equal (restoreWithout triggers y) (Ok ()) "Wiederherstellen"
            Expect.equal (entryOf x, linksForEntry x |> run) before "Import wie vor dem Löschen"
            Expect.isTrue (isBankImport (linksForEntry x |> run)) "Bank-Referenz"
            Expect.isFalse (needsReview (entryOf x)) "Prüfvermerk"
            Expect.equal (balanceOf accounts.LedgerA, balanceOf accounts.LedgerB) (-80m, 80m) "Salden"
            Expect.equal triggers.Value 0 "kein Spiegel"
            noFailure "Import" x

        testCase "nach dem Wiederherstellen ist das Paar wieder ein Paar: Betrag, Ziel wechseln, Löschen und erneutes Wiederherstellen" <| fun () ->
            let accounts = freshAccounts ()
            let x, y = seedPair accounts
            let triggers = ref 0
            deleteWithout triggers x |> unwrap
            restoreWithout triggers x |> unwrap
            setEntryAmount at None None x -70m |> run |> unwrap |> ignore
            Expect.equal (entryOf y).Amount (eur 70m) "Betrag an der Quelle: Gegenbuchung folgt"
            setEntryAmount at None None y 30m |> run |> unwrap |> ignore
            Expect.equal (entryOf x).Amount (eur -30m) "Betrag an der Gegenbuchung: Quelle folgt"
            setTargetWithout triggers x accounts.C |> unwrap |> ignore
            Expect.equal (entryOf y).AccountId accounts.LedgerC "Ziel an der Quelle: Gegenbuchung zieht nach C"
            setTargetWithout triggers y accounts.B |> unwrap |> ignore
            Expect.equal (entryOf x).AccountId accounts.LedgerB "Ziel an der Gegenbuchung: Quelle zieht nach B"
            deleteWithout triggers y |> unwrap
            Expect.isTrue (entryOf x).DeletedInYnab "Löschen an der Gegenbuchung nimmt die Quelle mit"
            Expect.equal (restoreWithout triggers y) (Ok ()) "erneut zurückgeholt"
            Expect.isFalse ((entryOf x).DeletedInYnab || (entryOf y).DeletedInYnab) "beide stehen wieder da"
            Expect.equal (balanceOf accounts.LedgerB, balanceOf accounts.LedgerC) (-30m, 30m) "Salden B und C"
            Expect.equal triggers.Value 0 "kein Spiegel"

        testCase "ein mit YNAB-Ziel gelöschter Übertrag kommt ohne Ziel an beiden Seiten zurück, die alten Verknüpfungen bleiben die aktuellen" <| fun () ->
            let accounts = freshAccounts ()
            let deleteWithTarget (entryId: EntryId) =
                deleteEntry at (Some (fun _ -> async.Return (Ok ()))) ignore entryId |> run |> unwrap
            let observeDeletion (entryId: EntryId) =
                appendAndApply [
                    { EntryId = entryId; OccurredAt = at; Actor = UserInBb
                      Body = EntryDeletedInBb (deletedInBbPayloadOf (entryOf entryId) (Some "ynab-alt") None) } ]
                |> run
            for label, removeOther in
                [ "andere Seite mit weggenommen", (fun (x: EntryId) (_: EntryId) -> deleteWithTarget x)
                  "andere Seite vom Spiegel gelöscht",
                  (fun x y ->
                      observeDeletion x
                      appendAndApply [ { EntryId = y; OccurredAt = at; Actor = YnabMirror; Body = EntryDeletionObservedInYnab } ] |> run) ] do
                let x, y = seedYnabPair accounts
                let links = [ x; y ] |> List.map (fun id -> linksForEntry id |> run)
                removeOther x y
                Expect.isTrue ((entryOf x).DeletedInYnab && (entryOf y).DeletedInYnab) $"{label}: beide gelöscht"
                let triggers = ref 0
                Expect.equal (restoreWithout triggers x) (Ok ()) $"{label}: Wiederherstellen"
                Expect.equal (lastBody y) (TransferCounterpartRestoredInBb { PartnerEntryId = x }) $"{label}: andere Seite zurückgeholt"
                Expect.isFalse ((entryOf x).DeletedInYnab || (entryOf y).DeletedInYnab) $"{label}: beide stehen wieder da"
                Expect.equal ([ x; y ] |> List.map (fun id -> linksForEntry id |> run)) links $"{label}: Verknüpfungen unverändert, nichts abgelöst"
                Expect.equal triggers.Value 0 $"{label}: kein Spiegel"

        testCase "lebt die andere Seite, schreibt Wiederherstellen nur an der gelöschten Seite, danach zwei lebende Buchungen" <| fun () ->
            let accounts = freshAccounts ()
            let x, y = seedPair accounts
            appendAndApply [
                { EntryId = x; OccurredAt = at; Actor = UserInBb; Body = EntryDeletedInBb (deletedInBbPayloadOf (entryOf x) None None) } ]
            |> run
            let otherBefore = eventTypesOf y
            Expect.equal (restoreWithout (ref 0) x) (Ok ()) "Wiederherstellen"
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
                    { EntryId = entryId; OccurredAt = at; Actor = UserInBb
                      Body = EntryDeletedInBb (deletedInBbPayloadOf (entryOf entryId) None None) } ]
                |> run
                let before = eventTypesOf entryId
                let triggers = ref 0
                expectRefused label transferPartnerUnknownReason (restoreWithout triggers entryId)
                Expect.equal (eventTypesOf entryId) before $"{label}: kein Ereignis"
                Expect.isTrue (entryOf entryId).DeletedInYnab $"{label}: bleibt gelöscht"
                Expect.equal triggers.Value 0 $"{label}: kein Spiegel"

        testCase "ist die andere Seite zusammengelegt, zurückgehalten oder hat einen offenen Ersatz, lehnt Wiederherstellen ohne Ereignis ab" <| fun () ->
            let accounts = freshAccounts ()
            // Das Ereignis je Durchlauf neu bauen: die Ersatz-import_id darf nur an einer Buchung hängen.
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
                  possibleDuplicateLockedText
                  "offener Ersatz",
                  (fun () -> EntryReplacementSentToYnab { OldYnabTransactionId = "ynab-w4r8t-alt"; NewImportId = $"BB:w4r8t-{Guid.NewGuid():N}:r1" }),
                  replacementPendingWithoutYnabReason ] do
                // Die Sperre gilt auch, wenn die andere Seite lebt (Review ledger-w4r8t): sonst würde ein Paar mit
                // gesperrter anderer Seite still wieder vollständig.
                for otherDeleted in [ true; false ] do
                    let label = if otherDeleted then $"{label}, andere Seite gelöscht" else $"{label}, andere Seite lebt"
                    let x, y = seedPair accounts
                    if otherDeleted then
                        deleteWithout (ref 0) x |> unwrap
                    else
                        appendAndApply [
                            { EntryId = x; OccurredAt = at; Actor = UserInBb
                              Body = EntryDeletedInBb (deletedInBbPayloadOf (entryOf x) None None) } ]
                        |> run
                    appendAndApply [ { EntryId = y; OccurredAt = at; Actor = YnabMirror; Body = body () } ] |> run
                    let before = eventTypesOf x @ eventTypesOf y
                    let otherBefore = entryOf y
                    expectRefused label expected (restoreWithout (ref 0) x)
                    Expect.equal (eventTypesOf x @ eventTypesOf y) before $"{label}: kein Ereignis"
                    Expect.isTrue (entryOf x).DeletedInYnab $"{label}: die Buchung bleibt gelöscht"
                    Expect.equal (entryOf y) otherBefore $"{label}: die andere Seite bleibt, wie sie war"

        testCase "an der mit weggenommenen Seite lehnt Wiederherstellen ab, sie ist nicht in BB gelöscht" <| fun () ->
            let accounts = freshAccounts ()
            let x, y = seedPair accounts
            deleteWithout (ref 0) x |> unwrap
            let before = eventTypesOf x @ eventTypesOf y
            expectRefused "mit weggenommen" entryRestoreNotDeletedInBbText (restoreWithout (ref 0) y)
            Expect.equal (eventTypesOf x @ eventTypesOf y) before "kein Ereignis"

        // Übertragszeilen im Split bleiben bis ledger-s2f8v gesperrt: die Aufteilung, die Gegenseite einer Zeile und die
        // Gegenbuchung einer Zeile, mit YNAB-Ziel gelöscht.
        testCase "Übertragszeile im Split: Wiederherstellen an Aufteilung, Gegenseite und Gegenbuchung der Zeile lehnt weiter ab" <| fun () ->
            let accounts = freshAccounts ()
            let split, line = seedSplitLine accounts
            let counterSide, _ = observedIn accounts.LedgerC -10m [] None
            appendAndApply [
                { EntryId = counterSide; OccurredAt = at; Actor = YnabMirror
                  Body =
                    EntrySplitTransferCounterpartObservedInYnab {
                        YnabSubtransactionId = $"sub-w4r8t-{Guid.NewGuid()}"; CounterpartEntryId = newEntryId ()
                        CounterpartYnabTransactionId = $"ynab-w4r8t-{Guid.NewGuid()}"; SplitAmount = eur -10m } } ]
            |> run
            for entryId, label in [ split, "Aufteilung"; counterSide, "Gegenseite"; line, "Gegenbuchung der Zeile" ] do
                deleteEntry at (Some (fun _ -> async.Return (Ok ()))) ignore entryId |> run |> unwrap
                let before = eventTypesOf entryId
                expectRefused label restoreTransferWithoutYnabReason (restoreWithout (ref 0) entryId)
                Expect.equal (eventTypesOf entryId) before $"{label}: kein Ereignis"
                Expect.isTrue (entryOf entryId).DeletedInYnab $"{label}: bleibt gelöscht"
    ]
