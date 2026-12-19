module LedgerBookingCaptureTests

// Buchung im Kassenbuch erfassen (ledger-at63w).
//
// Gruppen:
//  * Validierung an der API-Grenze (rein): dieselben Regeln wie Quick Add, dazu Konto und Ziel;
//  * Konto und Ziel gegen den Bestand (`resolveLedgerBookingAccounts`, rein);
//  * der Befehl `addLedgerBooking` gegen In-Memory-SQLite mit injizierten Werkzeugen, die nie
//    YNAB erreichen und ihre Aufrufe aufzeichnen (Vorbild `LedgerTransferTests`);
//  * "Erneut senden" eines Übertrags über das echte `Server.Api.entryPushFor`;
//  * "Rückgängig" (`discardCapturedBooking`): YNAB zuerst, dann `EntryDiscardedInBb`;
//  * die Vorbelegung: Konto, heute im Berliner Kalender, Zuletzt-Chips, Kategorie zum Payee.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers
open Server.YnabClient
open WithoutYnabFixture

let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }
let private now = DateTime(2026, 11, 8, 10, 0, 0, DateTimeKind.Utc)
let private today = DateTime(2026, 11, 8)

let private food : CategoryRef =
    { CategoryId = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-00000000ab01"); CategoryName = "Lebensmittel" }

/// Konten je Testfall in `ledger_accounts` samt Übertrags-Payee (ledger-a7k4t: Konto und Ziel prüft BB gegen das
/// Kassenbuch): Bar (wählbar), Tagesgeld (wählbar, Ziel), das Import-Konto (Girokonto), ein geschlossenes und ein
/// BB-eigenes Konto.
type private Accounts = {
    Bar: LedgerAccountId
    BarYnab: YnabAccountId
    Tagesgeld: LedgerAccountId
    TagesgeldYnab: YnabAccountId
    Import: LedgerAccountId
    ImportYnab: YnabAccountId
    Closed: LedgerAccountId
    ClosedYnab: YnabAccountId
    BbOwned: LedgerAccountId
    Ledger: LedgerAccount list
}

let private freshAccounts () : Accounts =
    let ynab () = YnabAccountId (Guid.NewGuid())
    let ledger () = LedgerAccountId (Guid.NewGuid())
    let barY, tagY, impY, closedY = ynab (), ynab (), ynab (), ynab ()
    let bar, tag, imp, closed, own = ledger (), ledger (), ledger (), ledger (), ledger ()
    let account id name link isClosed : LedgerAccount =
        { Id = id; Name = name; Kind = BankAccount; BudgetAxis = InBudget; Link = link; Closed = isClosed }
    let ledgerAccounts = [
        account bar "Bar" (YnabMirrored barY) false, Some "payee-bar"
        account tag "Tagesgeld ING" (YnabMirrored tagY) false, Some "payee-tagesgeld"
        account imp "Girokonto" (YnabMirrored impY) false, Some "payee-giro"
        account closed "Altes Konto" (YnabMirrored closedY) true, Some "payee-alt"
        account own "Sparschwein" BbOwned false, None
    ]
    for a, payee in ledgerAccounts do
        saveMirroredAccount a payee None |> Async.RunSynchronously
    {
        Bar = bar
        BarYnab = barY
        Tagesgeld = tag
        TagesgeldYnab = tagY
        Import = imp
        ImportYnab = impY
        Closed = closed
        ClosedYnab = closedY
        BbOwned = own
        Ledger = List.map fst ledgerAccounts
    }

let private guidOf (LedgerAccountId id) = id

let private request (account: LedgerAccountId) : LedgerBookingRequest = {
    AccountId = guidOf account
    Amount = 8.60m
    IsOutflow = true
    PayeeName = "Bäckerei Lange"
    Target = Some (BookOnCategory food.CategoryId)
    Date = today
    Memo = Some "Brötchen"
}

/// Die Werkzeuge des Befehls: zeichnen Pushs auf und liefern feste Ergebnisse.
type private BookingProbe(accounts: Accounts, pushResult: YnabResult<string>) =
    member val Pushes : (YnabAccountId * string option * ManualTransactionRequest) list = [] with get, set
    member val Mirrors = 0 with get, set
    member val CategoryResult : Result<CategoryRef, string> = Ok food with get, set
    /// YNABs Payee-Liste (Rückfall für ein Ziel ohne gespeicherte Übertrags-Payee); scheitert, bis ein Test sie setzt.
    member val PayeesResult : YnabResult<YnabPayee list> = Error (YnabError.NetworkError "keine Payees im Test") with get, set
    member val PayeeCalls = 0 with get, set
    member this.Tools : LedgerBookingTools =
        { LedgerAccounts = fun () -> async.Return accounts.Ledger
          ImportAccount = fun () -> async.Return (Some accounts.ImportYnab)
          TransferAccounts = loadTransferAccounts
          FetchPayees =
            Some (fun () ->
                async {
                    this.PayeeCalls <- this.PayeeCalls + 1
                    return this.PayeesResult
                })
          ResolveCategory = fun _ -> async.Return this.CategoryResult
          Push =
            Some (fun account transferPayee request ->
                async {
                    this.Pushes <- this.Pushes @ [ account, transferPayee, request ]
                    return pushResult
                })
          TriggerMirror = fun () -> this.Mirrors <- this.Mirrors + 1 }

let private eventsOf (entryId: EntryId) : RecordedLedgerEvent list =
    loadEventsForEntry entryId |> Async.RunSynchronously

let private entryOf (entryId: EntryId) : Entry = loadEntry entryId |> Async.RunSynchronously |> Option.get

let private book (probe: BookingProbe) (entryId: EntryId) (req: LedgerBookingRequest) =
    addLedgerBooking now entryId probe.Tools req |> Async.RunSynchronously

/// Ein Spiegel-Lauf vor „Erneut senden“, der nichts verknüpft (ledger-ay81j).
let private mirrorFindsNothing () : Async<Result<MirrorRunSummary, string>> =
    async.Return (Ok { NewEntries = 0; ChangedEntries = 0; DeletedEntries = 0; ServerKnowledge = 0L })

let private setup () =
    global.Persistence.initializeDatabase ()
    initializeLedgerSchema ()

// ============================================
// Validierung an der API-Grenze
// ============================================

let private errorsOf (req: LedgerBookingRequest) : string list =
    match Server.Validation.validateLedgerBooking today req with
    | Ok _ -> []
    | Error errors -> errors

[<Tests>]
let validationTests =
    let valid = request (LedgerAccountId (Guid.NewGuid()))
    testList "Buchung erfassen: Prüfung an der API-Grenze (ledger-at63w)" [
        testCase "eine vollständige Buchung ist gültig" <| fun () ->
            Expect.isEmpty (errorsOf valid) "keine Fehler"

        testCase "ohne Konto: konkrete Meldung" <| fun () ->
            Expect.contains (errorsOf { valid with AccountId = Guid.Empty }) Server.Validation.bookingAccountMissingText "Konto"

        testCase "ein Ziel ohne Id: konkrete Meldung" <| fun () ->
            Expect.contains
                (errorsOf { valid with Target = Some (BookAsTransfer (YnabAccountId Guid.Empty)) })
                Server.Validation.bookingTargetMissingText
                "Zielkonto"
            Expect.contains
                (errorsOf { valid with Target = Some (BookOnCategory (YnabCategoryId Guid.Empty)) })
                Server.Validation.bookingTargetMissingText
                "Kategorie"

        // Dieselben Regeln wie Quick Add (Doktrin Punkt 4): jeder Fall mit der Meldung von
        // `validateManualTransaction`.
        testCase "Betrag 0 wird abgelehnt wie bei Quick Add" <| fun () ->
            Expect.contains (errorsOf { valid with Amount = 0m }) Server.Validation.AmountNotPositiveText "Betrag 0"

        testCase "ein negativer Betrag wird abgelehnt, die Richtung kommt aus Ausgabe oder Einnahme" <| fun () ->
            Expect.contains (errorsOf { valid with Amount = -5m }) Server.Validation.AmountNotPositiveText "negativ"

        testCase "ein unvernünftig großer Betrag wird abgelehnt" <| fun () ->
            Expect.contains (errorsOf { valid with Amount = 1_000_001m }) Server.Validation.AmountTooLargeText "zu groß"

        testCase "ein Payee über 200 Zeichen wird abgelehnt" <| fun () ->
            Expect.contains
                (errorsOf { valid with PayeeName = String('x', 201) })
                "Payee muss zwischen 1 und 200 Zeichen lang sein"
                "Payee zu lang"

        testCase "ein Datum in der Zukunft wird abgelehnt" <| fun () ->
            Expect.contains (errorsOf { valid with Date = today.AddDays 1.0 }) Server.Validation.DateInFutureText "Zukunft"

        testCase "ein Datum mehr als fünf Jahre zurück wird abgelehnt" <| fun () ->
            Expect.contains (errorsOf { valid with Date = today.AddYears(-5).AddDays(-1.0) }) Server.Validation.DateTooOldText "zu alt"

        testCase "ein Memo über 500 Zeichen wird abgelehnt" <| fun () ->
            Expect.contains
                (errorsOf { valid with Memo = Some (String('m', 501)) })
                "Memo muss zwischen 0 und 500 Zeichen lang sein"
                "Memo zu lang"

        testCase "alle Fehler werden gesammelt" <| fun () ->
            Expect.equal (errorsOf { valid with AccountId = Guid.Empty; Amount = 0m }).Length 2 "zwei Fehler"

        testCase "ein leerer Payee ist erlaubt" <| fun () ->
            Expect.isEmpty (errorsOf { valid with PayeeName = "" }) "ohne Payee"
    ]

[<Tests>]
let resolveTests =
    // Konten ohne Datenbank: nur die reine Prüfung.
    let ynab () = YnabAccountId (Guid.NewGuid())
    let barY, tagY, impY = ynab (), ynab (), ynab ()
    let bar = LedgerAccountId (Guid.NewGuid())
    let ledgerAccounts : LedgerAccount list =
        [ { Id = bar; Name = "Bar"; Kind = BankAccount; BudgetAxis = InBudget; Link = YnabMirrored barY; Closed = false } ]
    let budget : TransferAccount list =
        [ { Id = barY; Name = "Bar"; OnBudget = true; Closed = false; TransferPayeeId = Some "p-bar" }
          { Id = tagY; Name = "Tagesgeld"; OnBudget = true; Closed = false; TransferPayeeId = None }
          { Id = impY; Name = "Giro"; OnBudget = true; Closed = false; TransferPayeeId = Some "p-giro" } ]
    let resolve target =
        Server.Validation.resolveLedgerBookingAccounts false ledgerAccounts budget (Some impY) { request bar with Target = target }
    testList "Buchung erfassen: Konto und Ziel gegen den Bestand (ledger-at63w)" [
        // ynab-sync-hvgyk: Wortlaut ohne YNAB.
        testCase "ein Konto nur in BB: mit YNAB-Ziel „nicht mit YNAB verbunden“, ohne Ziel ein Satz ohne YNAB" <| fun () ->
            let own = LedgerAccountId (Guid.NewGuid())
            let accounts = { Id = own; Name = "Sparschwein"; Kind = BankAccount; BudgetAxis = InBudget; Link = BbOwned; Closed = false } :: ledgerAccounts
            let resolveOwn onlyInBb =
                Server.Validation.resolveLedgerBookingAccounts onlyInBb accounts budget (Some impY) { request own with Target = None }
            Expect.equal (resolveOwn false) (Error "Das Konto ist nicht mit YNAB verbunden.") "mit YNAB-Ziel wie bisher"
            Expect.equal (resolveOwn true) (Error "Auf einem Konto, das nur in BB steht, erfasst BB noch nicht.") "ohne YNAB-Ziel"

        testCase "ein Ziel-Konto ohne Übertrags-Payee wird abgelehnt" <| fun () ->
            Expect.equal (resolve (Some (BookAsTransfer tagY))) (Error Server.Validation.transferNoPayeeText) "ohne Payee"

        testCase "ein unbekanntes Ziel-Konto wird abgelehnt" <| fun () ->
            Expect.equal (resolve (Some (BookAsTransfer (ynab ())))) (Error Server.Validation.transferTargetNotBudgetText) "unbekannt"

        testCase "eine Kategorie als Ziel liefert das Konto ohne Übertrag" <| fun () ->
            match resolve (Some (BookOnCategory food.CategoryId)) with
            | Ok (account, None) -> Expect.equal account.YnabAccountId barY "YNAB-Konto"
            | other -> failtest $"Konto ohne Übertrag erwartet: {other}"

        testCase "das Import-Konto als Ziel eines Übertrags ist erlaubt" <| fun () ->
            match resolve (Some (BookAsTransfer impY)) with
            | Ok (_, Some transfer) -> Expect.equal transfer.TransferPayeeId "p-giro" "Übertrags-Payee"
            | other -> failtest $"Übertrag erwartet: {other}"
    ]

// ============================================
// Befehl addLedgerBooking
// ============================================

[<Tests>]
let commandTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Buchung erfassen: Befehl (ledger-at63w)" [
        testCase "eine Ausgabe auf Bar schreibt CashExpenseAdded mit UserInBb und pusht mit der festen import_id" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let probe = BookingProbe(accounts, Ok "ynab-at63w-1")
            let entryId = newEntryId ()
            let result = book probe entryId (request accounts.Bar)

            Expect.equal result (Ok { EntryId = (let (EntryId g) = entryId in g); AccountName = "Bar"; PushFailure = None }) "angelegt"
            let events = eventsOf entryId
            Expect.equal (events |> List.map (fun r -> r.EventType)) [ "CashExpenseAdded"; "EntryLinkedToYnab" ] "Ereignisse"
            Expect.isTrue (events |> List.forall (fun r -> r.Event.Actor = UserInBb)) "Actor UserInBb"
            match events.Head.Event.Body with
            | CashExpenseAdded p ->
                Expect.equal p.AccountId accounts.Bar "gewähltes Konto"
                Expect.equal p.Amount (eur -8.60m) "Ausgabe negativ im Kassenbuch"
                Expect.equal p.Category (Some food) "Kategorie mit Namen"
                // ledger-ay81j: in BB erfasst, ohne import_id.
                Expect.isNone p.ImportId "keine import_id im Ereignis"
            | other -> failtest $"CashExpenseAdded erwartet: {other}"
            match probe.Pushes with
            | [ account, transferPayee, req ] ->
                Expect.equal account accounts.BarYnab "YNAB-Konto von Bar"
                Expect.isNone transferPayee "kein Übertrag"
                Expect.equal req.CategoryId (Some food.CategoryId) "Kategorie im Push"
                Expect.equal (req.Amount, req.IsOutflow) (8.60m, true) "Betrag ohne Vorzeichen, Ausgabe"
            | other -> failtest $"genau ein Push erwartet: {other}"
            Expect.equal probe.Mirrors 1 "Spiegel nach dem Push angestoßen"

        testCase "eine Einnahme steht positiv im Kassenbuch" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let probe = BookingProbe(accounts, Ok "ynab-at63w-2")
            let entryId = newEntryId ()
            book probe entryId { request accounts.Tagesgeld with IsOutflow = false; Amount = 50m } |> ignore
            Expect.equal (entryOf entryId).Amount (eur 50m) "Einnahme positiv"
            Expect.equal (entryOf entryId).AccountId accounts.Tagesgeld "Konto"

        testCase "ein Konto als Ziel bucht einen Übertrag: payee_id ist die Übertrags-Payee, keine category_id" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let probe = BookingProbe(accounts, Ok "ynab-at63w-3")
            let entryId = newEntryId ()
            book probe entryId { request accounts.Bar with Target = Some (BookAsTransfer accounts.TagesgeldYnab) } |> ignore

            let events = eventsOf entryId
            Expect.equal
                (events |> List.map (fun r -> r.EventType))
                [ "CashExpenseAdded"; "EntryTransferTargetSetInBb"; "EntryLinkedToYnab" ]
                "Übertrag vor dem Push im Log"
            let entry = entryOf entryId
            Expect.equal entry.TransferAccountId (Some accounts.Tagesgeld) "Übertrags-Ziel als Kassenbuch-Konto (ADR 0118)"
            Expect.isNone entry.Category "ohne Kategorie"
            Expect.equal entry.Payee (Some "Transfer : Tagesgeld ING") "Payee wie YNAB ihn nennt"
            Expect.equal entry.PayeeBeforeTransfer (Some "Bäckerei Lange") "Payee davor bleibt"
            match probe.Pushes with
            // Den Rumpf mit payee_id und ohne category_id prüft `jsonBodyTests` in QuickAddTests.fs.
            | [ account, transferPayee, req ] ->
                Expect.equal account accounts.BarYnab "YNAB-Konto der Buchung"
                Expect.equal transferPayee (Some "payee-tagesgeld") "Übertrags-Payee"
                Expect.isNone req.CategoryId "keine Kategorie im Request"
            | other -> failtest $"genau ein Push erwartet: {other}"
            Expect.equal probe.PayeeCalls 0 "mit gespeicherter Übertrags-Payee fragt BB YNAB nicht"

        testCase "kennt YNAB die import_id schon (409), ist die Buchung angekommen: kein Grund, kein Fehlschlag" <| fun () ->
            // ledger-xqqnv: wie „Erneut senden“; der Spiegel verknüpft über die import_id.
            setup ()
            let accounts = freshAccounts ()
            let probe = BookingProbe(accounts, Error ImportIdAlreadyInYnab)
            let entryId = newEntryId ()
            match book probe entryId (request accounts.Bar) with
            | Ok created -> Expect.isNone created.PushFailure "kein Grund, der Toast sagt „Buchung angelegt“"
            | Error e -> failtest $"Buchung erwartet: {e}"
            Expect.equal (eventsOf entryId |> List.map (fun r -> r.EventType)) [ "CashExpenseAdded" ] "kein EntryPushToYnabFailed"
            Expect.equal probe.Mirrors 1 "der Spiegel wird angestoßen"

        testCase "ein gescheiterter Push lässt die Buchung stehen und nennt den Grund" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let probe = BookingProbe(accounts, Error (YnabError.NetworkError "weg"))
            let entryId = newEntryId ()
            match book probe entryId (request accounts.Bar) with
            | Ok created -> Expect.isSome created.PushFailure "Grund gemeldet"
            | Error e -> failtest $"Buchung erwartet: {e}"
            Expect.equal
                (eventsOf entryId |> List.map (fun r -> r.EventType))
                [ "CashExpenseAdded"; "EntryPushToYnabFailed" ]
                "Noch nicht in YNAB"
            Expect.isFalse (entryOf entryId).LinkedToYnab "nicht verknüpft"

        // Jede Ablehnung ohne Ereignis und ohne Push, mit dem Satz aus Validation.fs.
        for label, change, expected in
            [ "das Import-Konto", (fun (a: Accounts) (r: LedgerBookingRequest) -> { r with AccountId = guidOf a.Import }), Server.Validation.bookingImportAccountText
              "ein geschlossenes Konto", (fun a r -> { r with AccountId = guidOf a.Closed }), Server.Validation.bookingAccountClosedText
              "ein unbekanntes Konto", (fun _ r -> { r with AccountId = Guid.NewGuid() }), Server.Validation.bookingAccountUnknownText
              "ein BB-eigenes Konto", (fun a r -> { r with AccountId = guidOf a.BbOwned }), Server.Validation.bookingAccountNotInYnabText
              "ein Übertrag auf das eigene Konto", (fun a r -> { r with Target = Some (BookAsTransfer a.BarYnab) }), Server.Validation.transferOwnAccountText
              "ein Übertrag auf ein geschlossenes Konto", (fun a r -> { r with Target = Some (BookAsTransfer a.ClosedYnab) }), Server.Validation.transferTargetNotBudgetText
              "ein Übertrag auf ein unbekanntes Konto", (fun _ r -> { r with Target = Some (BookAsTransfer (YnabAccountId (Guid.NewGuid()))) }), Server.Validation.transferTargetNotBudgetText ] do
            testCase $"Ablehnung ohne Ereignis und ohne Push: {label}" <| fun () ->
                setup ()
                let accounts = freshAccounts ()
                let probe = BookingProbe(accounts, Ok "nie")
                let entryId = newEntryId ()
                let result = book probe entryId (change accounts (request accounts.Bar))
                Expect.equal result (Error expected) "konkrete Meldung"
                Expect.isEmpty (eventsOf entryId) "kein Ereignis"
                Expect.isEmpty probe.Pushes "kein Push"
                Expect.equal probe.PayeeCalls 0 "abgelehnt, bevor YNAB gefragt wird"

        // Review ledger-a7k4t (A6): Ein Ziel, dessen Übertrags-Payee der Spiegel noch nicht geschrieben hat (zwischen
        // Deploy und erstem Spiegel-Lauf), lehnte BB mit „Für das Zielkonto gibt es in YNAB keinen Übertrags-Payee“ ab,
        // obwohl YNAB sie kennt. Jetzt holt BB sie einmal aus YNABs Payee-Liste.
        testCase "ein Ziel ohne gespeicherte Übertrags-Payee: liefert YNAB sie, bucht BB den Übertrag mit ihr" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let target, targetPayee = YnabAccountId (Guid.NewGuid()), Guid.NewGuid()
            let targetLedger = LedgerAccountId (Guid.NewGuid())
            let targetAccount =
                { Id = targetLedger; Name = "Ohne Payee erfunden"; Kind = BankAccount; BudgetAxis = InBudget; Link = YnabMirrored target; Closed = false }
            saveMirroredAccount targetAccount None None |> Async.RunSynchronously
            // Kassenbuch-Konten und Übertrags-Ziele kommen in der Produktion aus derselben Tabelle.
            let probe = BookingProbe({ accounts with Ledger = accounts.Ledger @ [ targetAccount ] }, Ok "ynab-a7k4t-fallback")
            probe.PayeesResult <-
                Ok [ { Id = YnabPayeeId (Guid.NewGuid()); Name = "Transfer : Tagesgeld ING"; TransferAccountId = Some accounts.TagesgeldYnab }
                     { Id = YnabPayeeId targetPayee; Name = "Transfer : Ohne Payee erfunden"; TransferAccountId = Some target } ]
            let entryId = newEntryId ()
            match book probe entryId { request accounts.Bar with Target = Some (BookAsTransfer target) } with
            | Ok _ -> ()
            | Error e -> failtest $"Buchung erwartet: {e}"
            Expect.equal probe.PayeeCalls 1 "YNABs Payee-Liste genau einmal"
            Expect.equal (entryOf entryId).TransferAccountId (Some targetLedger) "Übertrag im Kassenbuch"
            match probe.Pushes with
            | [ _, transferPayee, _ ] -> Expect.equal transferPayee (Some (string targetPayee)) "die Übertrags-Payee aus YNAB"
            | other -> failtest $"genau ein Push erwartet: {other}"

        testCase "ein Ziel ohne gespeicherte Übertrags-Payee: scheitert YNAB oder kennt sie nicht, lehnt BB mit dem heutigen Satz ab" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let target = YnabAccountId (Guid.NewGuid())
            saveMirroredAccount
                { Id = LedgerAccountId (Guid.NewGuid()); Name = "Ohne Payee erfunden"; Kind = BankAccount; BudgetAxis = InBudget; Link = YnabMirrored target; Closed = false }
                None
                None
            |> Async.RunSynchronously
            for label, payees in [ "YNAB scheitert", Error (YnabError.NetworkError "weg"); "YNAB kennt sie nicht", Ok [] ] do
                let probe = BookingProbe(accounts, Ok "nie")
                probe.PayeesResult <- payees
                let entryId = newEntryId ()
                Expect.equal
                    (book probe entryId { request accounts.Bar with Target = Some (BookAsTransfer target) })
                    (Error Server.Validation.transferNoPayeeText)
                    $"{label}: der heutige Satz"
                Expect.equal probe.PayeeCalls 1 $"{label}: einmal gefragt"
                Expect.isEmpty (eventsOf entryId) $"{label}: kein Ereignis"
                Expect.isEmpty probe.Pushes $"{label}: kein Push"

        testCase "Ablehnung ohne Ereignis und ohne Push: Kategorie unbekannt" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let probe = BookingProbe(accounts, Ok "nie")
            probe.CategoryResult <- Error Ledger.QueryHandlers.categoryUnknownText
            let entryId = newEntryId ()
            Expect.equal (book probe entryId (request accounts.Bar)) (Error Ledger.QueryHandlers.categoryUnknownText) "Satz"
            Expect.isEmpty (eventsOf entryId) "kein Ereignis"
            Expect.isEmpty probe.Pushes "kein Push"

        testCase "API-Adapter: ungültige Eingabe wird ohne YNAB und ohne Ereignis abgelehnt" <| fun () ->
            setup ()
            let entryId = newEntryId ()
            let ports : Server.Api.LedgerBookingPorts = {
                Setting = fun key -> async.Return (if key = Server.YnabTarget.WithoutYnabSettingKey then None else Some "x")
                LoadYnabCategories = fun _ _ -> failwith "kein YNAB"
                LoadYnabPayees = fun _ _ -> failwith "kein YNAB"
                Push = fun _ _ _ _ _ -> failwith "kein YNAB"
                Delete = fun _ _ _ -> failwith "kein YNAB"
                NewEntryId = fun () -> entryId
                TriggerMirror = ignore
            }
            let result =
                Server.Api.addLedgerBookingWith ports today now { request (LedgerAccountId (Guid.NewGuid())) with Amount = 0m }
                |> Async.RunSynchronously
            Expect.equal result (Error Server.Validation.AmountNotPositiveText) "Satz aus Validation.fs"
            Expect.isEmpty (eventsOf entryId) "kein Ereignis"

        // Bestandsreview ledger 2026-12-05, Gruppe G3 (ledger-nt03p): die Sätze kamen englisch und mit Komma
        // verbunden über „Buchung anlegen“. Jetzt deutsch, getrennt durch ein Leerzeichen wie bei
        // `setEntrySplitsWithAmount`.
        testCase "API-Adapter: zwei Fehler stehen deutsch, durch ein Leerzeichen getrennt, ohne Ereignis" <| fun () ->
            setup ()
            let entryId = newEntryId ()
            let ports : Server.Api.LedgerBookingPorts = {
                Setting = fun key -> async.Return (if key = Server.YnabTarget.WithoutYnabSettingKey then None else Some "x")
                LoadYnabCategories = fun _ _ -> failwith "kein YNAB"
                LoadYnabPayees = fun _ _ -> failwith "kein YNAB"
                Push = fun _ _ _ _ _ -> failwith "kein YNAB"
                Delete = fun _ _ _ -> failwith "kein YNAB"
                NewEntryId = fun () -> entryId
                TriggerMirror = ignore
            }
            let result =
                Server.Api.addLedgerBookingWith
                    ports
                    today
                    now
                    { request (LedgerAccountId (Guid.NewGuid())) with Amount = 1_000_000.01m; Date = today.AddDays 1.0 }
                |> Async.RunSynchronously
            Expect.equal result (Error "Der Betrag ist zu groß. Das Datum liegt in der Zukunft.") "beide Sätze"
            Expect.isEmpty (eventsOf entryId) "kein Ereignis"

        testCase "API-Adapter: der Push geht mit Token, Budget, Konto und Übertrags-Payee hinaus" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = newEntryId ()
            let calls = ResizeArray()
            let settings =
                Map [ "ynab_token", "tok"; "ynab_default_budget_id", "bud"
                      Ledger.QueryHandlers.importAccountSettingKey, (let (YnabAccountId g) = accounts.ImportYnab in string g) ]
            let ports : Server.Api.LedgerBookingPorts = {
                Setting = fun key -> async.Return (Map.tryFind key settings)
                LoadYnabCategories = fun _ _ -> failwith "nicht gebraucht"
                LoadYnabPayees = fun _ _ -> failwith "nicht gebraucht"
                Push =
                    fun transferPayee token budget account _ ->
                        async {
                            calls.Add $"push {transferPayee} {token} {budget} {account}"
                            return Ok "ynab-at63w-api"
                        }
                Delete = fun _ _ _ -> failwith "nicht gebraucht"
                NewEntryId = fun () -> entryId
                TriggerMirror = ignore
            }
            let result =
                Server.Api.addLedgerBookingWith
                    ports today now { request accounts.Bar with Target = Some (BookAsTransfer accounts.TagesgeldYnab) }
                |> Async.RunSynchronously
            Expect.isOk result "angelegt"
            let budget = YnabBudgetId "bud"
            let payee = Some "payee-tagesgeld"
            Expect.equal
                (List.ofSeq calls)
                [ $"push {payee} tok {budget} {accounts.BarYnab}" ]
                "nur der Push, die Übertrags-Payee aus ledger_accounts"
            // Das Import-Konto aus den Settings wird abgelehnt.
            let refused =
                Server.Api.addLedgerBookingWith ports today now (request accounts.Import) |> Async.RunSynchronously
            Expect.equal refused (Error Server.Validation.bookingImportAccountText) "Import-Konto aus den Settings"

        // ledger-a7k4t (ADR 0111 Punkt 11): Konto und Ziel kommen aus `ledger_accounts`. Jeder YNAB-Port scheitert; vorher
        // lehnte BB ohne Kontenliste von YNAB jede Buchung ab („Die Konten konnten nicht geladen werden“).
        testCase "API-Adapter: mit scheiterndem YNAB steht ein Übertrag auf ein offenes Konto im Kassenbuch, geschlossen und unbekannt lehnt BB ab" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let ynabCalls = ResizeArray<string>()
            let failing what = async { ynabCalls.Add what; return Error (YnabError.NetworkError "YNAB nicht erreichbar") }
            let entryId = newEntryId ()
            let ports : Server.Api.LedgerBookingPorts = {
                Setting = fun key -> async.Return (Map.tryFind key (Map [ "ynab_token", "tok"; "ynab_default_budget_id", "bud" ]))
                LoadYnabCategories = fun _ _ -> failing "Kategorien"
                LoadYnabPayees = fun _ _ -> failing "Payees"
                Push = fun _ _ _ _ _ -> failing "Push"
                Delete = fun _ _ _ -> failing "Löschen"
                NewEntryId = fun () -> entryId
                TriggerMirror = ignore
            }
            let transferTo target = { request accounts.Bar with Target = Some (BookAsTransfer target) }
            let book target = Server.Api.addLedgerBookingWith ports today now (transferTo target) |> Async.RunSynchronously

            match book accounts.TagesgeldYnab with
            | Ok created -> Expect.isSome created.PushFailure "der Push scheitert wie heute"
            | Error e -> failtest $"Buchung erwartet: {e}"
            Expect.equal
                (eventsOf entryId |> List.map (fun r -> r.EventType))
                [ "CashExpenseAdded"; "EntryTransferTargetSetInBb"; "EntryPushToYnabFailed" ]
                "im Kassenbuch, noch nicht in YNAB"
            Expect.equal (List.ofSeq ynabCalls) [ "Push" ] "YNAB nur für den Push gefragt"
            Expect.equal (book accounts.ClosedYnab) (Error Server.Validation.transferTargetNotBudgetText) "geschlossen"
            Expect.equal (book (YnabAccountId (Guid.NewGuid()))) (Error Server.Validation.transferTargetNotBudgetText) "unbekannt"
            Expect.equal (List.ofSeq ynabCalls) [ "Push" ] "die Ablehnungen fragen YNAB nicht"
    ]

// ============================================
// Erneut senden eines erfassten Übertrags
// ============================================

[<Tests>]
let retryTransferTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Buchung erfassen: Erneut senden eines Übertrags (ledger-at63w)" [
        testCase "Erneut senden schickt den Übertrag wieder mit der Übertrags-Payee und ohne Kategorie" <| fun () ->
            // Ohne die Übertrags-Payee legte "Erneut senden" in YNAB einen Payee "Transfer : …" an,
            // ohne Geld auf das Zielkonto zu buchen.
            setup ()
            let accounts = freshAccounts ()
            let probe = BookingProbe(accounts, Error (YnabError.NetworkError "weg"))
            let entryId = newEntryId ()
            book probe entryId { request accounts.Bar with Target = Some (BookAsTransfer accounts.TagesgeldYnab) } |> ignore

            let sent = ResizeArray()
            let create importId _ transferPayee _ _ account (req: ManualTransactionRequest) =
                async {
                    sent.Add((importId, transferPayee, account, req.CategoryId))
                    return Ok "ynab-retry"
                }
            let settings = Map [ "ynab_token", "tok"; "ynab_default_budget_id", "bud" ]
            let push = Server.Api.entryPushFor create (Server.YnabTarget.resolveWith (fun k -> async.Return (Map.tryFind k settings)) |> Async.RunSynchronously)
            let result = retryPushToYnab now loadEntryOrigin mirrorFindsNothing push ignore entryId |> Async.RunSynchronously
            Expect.equal result (Ok PushToYnabSent) "gesendet"
            Expect.equal
                (List.ofSeq sent)
                [ None, Some "payee-tagesgeld", accounts.BarYnab, None ]
                "Übertrags-Payee, keine Kategorie"

        testCase "Erneut senden einer Buchung mit Kategorie sendet keine Übertrags-Payee" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let probe = BookingProbe(accounts, Error (YnabError.NetworkError "weg"))
            let entryId = newEntryId ()
            book probe entryId (request accounts.Bar) |> ignore
            let sent = ResizeArray()
            let create _ _ transferPayee _ _ _ (req: ManualTransactionRequest) =
                async {
                    sent.Add((transferPayee, req.CategoryId))
                    return Ok "ynab-retry-2"
                }
            let settings = Map [ "ynab_token", "tok"; "ynab_default_budget_id", "bud" ]
            let push = Server.Api.entryPushFor create (Server.YnabTarget.resolveWith (fun k -> async.Return (Map.tryFind k settings)) |> Async.RunSynchronously)
            retryPushToYnab now loadEntryOrigin mirrorFindsNothing push ignore entryId |> Async.RunSynchronously |> ignore
            Expect.equal (List.ofSeq sent) [ None, Some food.CategoryId ] "mit Kategorie"
    ]

// ============================================
// Rückgängig: discardCapturedBooking
// ============================================

/// Löscht in YNAB über die Probe: zeichnet die Id auf und liefert das feste Ergebnis.
let private deleteVia (deletes: ResizeArray<string>) (result: YnabResult<unit>) =
    fun (ynabId: string) -> async { deletes.Add ynabId; return result }

/// Eine importierte Buchung, die als vielleicht doppelt wartet (ADR 0093 Punkt 2), wie `seedHeld`
/// in `LedgerDuplicateDecisionTests`.
let private seedHeld (account: LedgerAccountId) : EntryId =
    let entryId = newEntryId ()
    let reference = $"vfr4h-{Guid.NewGuid():N}"
    appendAndApply [
        { EntryId = entryId; OccurredAt = now; Actor = ComdirectImport
          Body =
            EntryImportedFromComdirect {
                AccountId = account; ImportId = $"BB:{reference}"; ComdirectReference = reference
                Date = today; Amount = eur -50m; Payee = Some "Markt"; Memo = None
                Cleared = Uncleared; Approved = false; FlagColor = None; FlagName = None } }
        { EntryId = entryId; OccurredAt = now; Actor = ComdirectImport
          Body =
            EntryHeldAsPossibleDuplicate {
                Reason = "In YNAB steht eine Buchung mit gleichem Betrag."
                MatchYnabTransactionId = $"ynab-treffer-{Guid.NewGuid():N}"
                MatchEntryId = None
                Match = { Date = today; Amount = eur -50m; Payee = Some "Markt"; CategoryName = None } } }
    ]
    |> Async.RunSynchronously
    entryId

/// Eine im Kassenbuch erfasste, mit YNAB verknüpfte Buchung auf Bar.
let private captured (accounts: Accounts) (ynabId: string) : EntryId =
    let entryId = newEntryId ()
    book (BookingProbe(accounts, Ok ynabId)) entryId (request accounts.Bar) |> ignore
    entryId

[<Tests>]
let discardTests =
    let discardCounting (deletes: ResizeArray<string>) (triggers: int ref) (result: YnabResult<unit>) (entryId: EntryId) =
        discardCapturedBooking now loadEntryOrigin (Some (deleteVia deletes result)) (fun () -> triggers.Value <- triggers.Value + 1) entryId
        |> Async.RunSynchronously
    let discardWith (deletes: ResizeArray<string>) (result: YnabResult<unit>) (entryId: EntryId) =
        discardCounting deletes (ref 0) result entryId
    /// Lehnt ab: der erwartete Satz, kein DELETE, kein Ereignis, kein Auslöser.
    let expectRefused (expected: string) (entryId: EntryId) =
        let before = eventsOf entryId |> List.length
        let deletes = ResizeArray()
        let triggers = ref 0
        Expect.equal (discardCounting deletes triggers (Ok ()) entryId) (Error expected) "der Satz"
        Expect.isEmpty deletes "kein DELETE"
        Expect.equal (eventsOf entryId |> List.length) before "kein Ereignis"
        Expect.equal triggers.Value 0 "kein Spiegel-Auslöser"
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Buchung erfassen: Rückgängig (ledger-at63w)" [
        testCase "Rückgängig löscht zuerst in YNAB und verwirft die Buchung danach im Kassenbuch" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = newEntryId ()
            book (BookingProbe(accounts, Ok "ynab-discard-1")) entryId (request accounts.Bar) |> ignore
            let deletes = ResizeArray()
            Expect.equal (discardWith deletes (Ok ()) entryId) (Ok ()) "verworfen"
            Expect.equal (List.ofSeq deletes) [ "ynab-discard-1" ] "DELETE mit der YNAB-Id"
            let last = eventsOf entryId |> List.last
            Expect.equal last.Event.Body (EntryDiscardedInBb { YnabTransactionId = Some "ynab-discard-1" }) "Ereignis"
            Expect.equal last.Event.Actor UserInBb "Actor"
            Expect.isTrue (entryOf entryId).Removal.IsSome "gilt als gelöscht"

        testCase "scheitert das Löschen in YNAB, bleibt die Buchung ohne Ereignis stehen" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = newEntryId ()
            book (BookingProbe(accounts, Ok "ynab-discard-2")) entryId (request accounts.Bar) |> ignore
            let before = eventsOf entryId |> List.length
            match discardWith (ResizeArray()) (Error (YnabError.NetworkError "weg")) entryId with
            | Error _ -> ()
            | Ok () -> failtest "Fehler erwartet"
            Expect.equal (eventsOf entryId |> List.length) before "kein Ereignis"
            Expect.isFalse (entryOf entryId).Removal.IsSome "steht noch"

        testCase "eine nicht verknüpfte Buchung lässt sich nicht verwerfen, YNAB wird nicht gefragt" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = newEntryId ()
            book (BookingProbe(accounts, Error (YnabError.NetworkError "weg"))) entryId (request accounts.Bar) |> ignore
            let deletes = ResizeArray()
            Expect.equal (discardWith deletes (Ok ()) entryId) (Error discardNotLinkedText) "abgelehnt"
            Expect.isEmpty deletes "kein DELETE"

        testCase "eine über Quick Add entstandene Buchung lässt sich so nicht verwerfen" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = newEntryId ()
            let input : CashExpenseInput =
                { AccountId = accounts.Bar; Date = today; Amount = eur -3m; Payee = Some "Kiosk"; Memo = None; Category = None }
            addCashExpense QuickAdd now entryId (Some (fun () -> async.Return (Ok "ynab-qa"))) ignore input
            |> Async.RunSynchronously |> ignore
            let deletes = ResizeArray()
            Expect.equal (discardWith deletes (Ok ()) entryId) (Error discardNotCapturedText) "abgelehnt"
            Expect.isEmpty deletes "kein DELETE"

        testCase "eine schon verworfene Buchung wird nicht ein zweites Mal gelöscht" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = newEntryId ()
            book (BookingProbe(accounts, Ok "ynab-discard-3")) entryId (request accounts.Bar) |> ignore
            discardWith (ResizeArray()) (Ok ()) entryId |> ignore
            let deletes = ResizeArray()
            Expect.equal (discardWith deletes (Ok ()) entryId) (Error (removedRefusalText RemovedDiscarded)) "abgelehnt"
            Expect.isEmpty deletes "kein zweites DELETE"

        testCase "eine abgeglichene erfasste Buchung lässt sich nicht verwerfen" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = captured accounts "ynab-discard-reconciled"
            appendAndApply [
                { EntryId = entryId; OccurredAt = now; Actor = YnabMirror
                  Body = EntryClearedStateChangeObservedInYnab { OldCleared = Uncleared; NewCleared = Reconciled } }
            ]
            |> Async.RunSynchronously
            Expect.equal (entryOf entryId).Cleared Reconciled "abgeglichen"
            Expect.isTrue (entryOf entryId).LinkedToYnab "verknüpft"
            expectRefused discardReconciledText entryId

        testCase "eine vom Spiegel als in YNAB gelöscht beobachtete erfasste Buchung lässt sich nicht verwerfen" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = captured accounts "ynab-discard-observed"
            appendAndApply [ { EntryId = entryId; OccurredAt = now; Actor = YnabMirror; Body = EntryDeletionObservedInYnab } ]
            |> Async.RunSynchronously
            expectRefused (removedRefusalText RemovedInYnab) entryId

        testCase "eine wartende Buchung lässt sich nicht verwerfen: Wartesperre" <| fun () ->
            // ledger-vfr4h (ADR 0093 Punkt 6): vorher kam "Nur eine in BB erfasste Buchung" statt des
            // Satzes der Wartesperre.
            setup ()
            let accounts = freshAccounts ()
            expectRefused possibleDuplicateLockedText (seedHeld accounts.Bar)

        testCase "der Spiegel wird genau einmal nach dem Verwerfen angestoßen" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = captured accounts "ynab-discard-trigger"
            let triggers = ref 0
            Expect.equal (discardCounting (ResizeArray()) triggers (Ok ()) entryId) (Ok ()) "verworfen"
            Expect.equal triggers.Value 1 "ein Auslöser"

        testCase "nach keiner Ablehnung und keinem gescheiterten DELETE wird der Spiegel angestoßen" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let refusals : (string * (unit -> EntryId) * string) list = [
                "unbekannt", newEntryId, "Buchung nicht gefunden"
                "gelöscht",
                (fun () ->
                    let id = captured accounts "ynab-discard-t-deleted"
                    discardWith (ResizeArray()) (Ok ()) id |> ignore
                    id),
                removedRefusalText RemovedDiscarded
                "nicht erfasst",
                (fun () ->
                    let id = newEntryId ()
                    let input : CashExpenseInput =
                        { AccountId = accounts.Bar; Date = today; Amount = eur -3m; Payee = Some "Kiosk"; Memo = None; Category = None }
                    addCashExpense QuickAdd now id (Some (fun () -> async.Return (Ok "ynab-discard-t-qa"))) ignore input
                    |> Async.RunSynchronously |> ignore
                    id),
                discardNotCapturedText
                "abgeglichen",
                (fun () ->
                    let id = captured accounts "ynab-discard-t-reconciled"
                    appendAndApply [
                        { EntryId = id; OccurredAt = now; Actor = YnabMirror
                          Body = EntryClearedStateChangeObservedInYnab { OldCleared = Uncleared; NewCleared = Reconciled } }
                    ]
                    |> Async.RunSynchronously
                    id),
                discardReconciledText
                "nicht verknüpft",
                (fun () ->
                    let id = newEntryId ()
                    book (BookingProbe(accounts, Error (YnabError.NetworkError "weg"))) id (request accounts.Bar) |> ignore
                    id),
                discardNotLinkedText
                "wartend", (fun () -> seedHeld accounts.Bar), possibleDuplicateLockedText
            ]
            for name, arrange, expected in refusals do
                let triggers = ref 0
                Expect.equal (discardCounting (ResizeArray()) triggers (Ok ()) (arrange ())) (Error expected) name
                Expect.equal triggers.Value 0 $"kein Auslöser ({name})"
            let failed = captured accounts "ynab-discard-t-failed"
            let triggers = ref 0
            match discardCounting (ResizeArray()) triggers (Error (YnabError.NetworkError "weg")) failed with
            | Error _ -> ()
            | Ok () -> failtest "Fehler erwartet"
            Expect.equal triggers.Value 0 "kein Auslöser nach gescheitertem DELETE"
    ]

// ============================================
// Ohne YNAB-Ziel (ledger-t8k2h, ADR 0112 Punkte 3 und 4)
// ============================================

/// Die Ports des API-Adapters ohne YNAB-Ziel: Token und Budget fehlen, jeder YNAB-Aufruf und der Spiegel werfen.
/// Nur das Import-Konto steht in den Settings.
let private portsWithoutTarget (accounts: Accounts) (entryId: EntryId) : Server.Api.LedgerBookingPorts =
    let settings = Map [ Ledger.QueryHandlers.importAccountSettingKey, (let (YnabAccountId g) = accounts.ImportYnab in string g) ]
    {
        Setting = fun key -> async.Return (Map.tryFind key settings)
        LoadYnabCategories = fun _ _ -> failwith "YNAB-Kategorien dürfen nicht geladen werden"
        LoadYnabPayees = fun _ _ -> failwith "YNAB-Payees dürfen nicht geladen werden"
        Push = fun _ _ _ _ _ -> failwith "kein Push ohne Ziel"
        Delete = fun _ _ _ -> failwith "kein DELETE ohne Ziel"
        NewEntryId = fun () -> entryId
        TriggerMirror = fun () -> failwith "kein Spiegel ohne Ziel"
    }

/// Eine Kategorie, die nur in BBs Kategorienliste steht (`ledger_categories`).
let private freshListedCategory (name: string) : CategoryRef =
    let category = { CategoryId = YnabCategoryId (Guid.NewGuid()); CategoryName = name }
    upsertCategories [ { Id = category.CategoryId; Name = name; GroupName = "Alltag"; Available = None; Hidden = false } ]
    |> Async.RunSynchronously
    category

[<Tests>]
let withoutTargetBookingTests =
    let withoutTarget (probe: BookingProbe) = { probe.Tools with Push = None; FetchPayees = None }
    let created (entryId: EntryId) name = Ok { EntryId = (let (EntryId g) = entryId in g); AccountName = name; PushFailure = None }
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Buchung erfassen ohne YNAB-Ziel (ledger-t8k2h)" [
        // ynab-sync-hvgyk: Wortlaut ohne YNAB.
        testCase "ohne YNAB-Ziel lehnt ein Konto nur in BB mit einem Satz ohne YNAB ab, auch als Übertrag" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let probe = BookingProbe(accounts, Ok "nie")
            let onOwn = { request accounts.Bar with AccountId = guidOf accounts.BbOwned }
            for label, req in [ "Kategorie", onOwn; "Übertrag", { onOwn with Target = Some (BookAsTransfer accounts.BarYnab) } ] do
                let entryId = newEntryId ()
                let result = addLedgerBooking now entryId (withoutTarget probe) req |> Async.RunSynchronously
                Expect.equal result (Error Server.Validation.bookingAccountBbOwnedText) label
                Expect.isEmpty (eventsOf entryId) $"{label}: kein Ereignis"

        testCase "ohne YNAB-Ziel steht eine Neue Buchung nur im Kassenbuch: kein Push, kein Fehlschlag, kein Spiegel" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let probe = BookingProbe(accounts, Ok "nie")
            let entryId = newEntryId ()
            let result = addLedgerBooking now entryId (withoutTarget probe) (request accounts.Bar) |> Async.RunSynchronously
            Expect.equal result (created entryId "Bar") "angelegt, PushFailure = None"
            Expect.equal (eventsOf entryId |> List.map (fun r -> r.EventType)) [ "CashExpenseAdded" ] "nur CashExpenseAdded"
            Expect.equal probe.Mirrors 0 "kein Spiegel"
            Expect.isEmpty probe.Pushes "kein Push"
            Expect.equal (entryOf entryId).Category (Some food) "im Kassenbuch mit Kategorie"

        // Ein Weg über ledger-t8k2h (Schreiben ohne Ziel) und ledger-w3r9d (Lesesicht „wartet auf YNAB“).
        testCase "ohne YNAB-Ziel: erfassen, Betrag und Payee ändern, löschen und wiederherstellen, danach wartet die Buchung nicht auf YNAB" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let probe = BookingProbe(accounts, Ok "nie")
            let entryId = newEntryId ()
            addLedgerBooking now entryId (withoutTarget probe) (request accounts.Bar) |> Async.RunSynchronously |> ignore
            Expect.isOk (setEntryAmount now None None entryId -7.50m |> Async.RunSynchronously) "Betrag"
            Expect.isOk (setEntryPayee now None entryId (Some "Bäcker Nord") |> Async.RunSynchronously) "Payee"
            Expect.isOk (deleteEntry now None ignore entryId |> Async.RunSynchronously) "Löschen"
            Expect.isOk (restoreDeletedEntry now None ignore entryId |> Async.RunSynchronously) "Wiederherstellen"
            Expect.isEmpty probe.Pushes "kein Push"
            Expect.equal probe.Mirrors 0 "kein Spiegel"
            let (EntryId guid) = entryId
            let view = Ledger.QueryHandlers.getLedgerEntry false false guid |> Async.RunSynchronously |> Option.get
            Expect.equal view.Amount.Amount -7.50m "Betrag in BB"
            Expect.equal view.Payee (Some "Bäcker Nord") "Payee in BB"
            Expect.isFalse view.AwaitsYnab "wartet nicht auf YNAB"
            Expect.isNone view.AmountLockReason "Betrag nicht gesperrt"
            let notInYnab = Ledger.QueryHandlers.getEntriesNotInYnab false |> Async.RunSynchronously
            Expect.isFalse (notInYnab |> List.exists (fun e -> e.EntryId = guid)) "nicht unter „Nicht in YNAB“"

        testCase "API-Adapter ohne YNAB-Ziel: die Buchung steht im Kassenbuch, keiner der werfenden YNAB-Ports läuft" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let listed = freshListedCategory "Nur in BB"
            let entryId = newEntryId ()
            let result =
                Server.Api.addLedgerBookingWith
                    (portsWithoutTarget accounts entryId)
                    today
                    now
                    { request accounts.Bar with Target = Some (BookOnCategory listed.CategoryId) }
                |> Async.RunSynchronously
            Expect.equal result (created entryId "Bar") "angelegt, PushFailure = None"
            Expect.equal (eventsOf entryId |> List.map (fun r -> r.EventType)) [ "CashExpenseAdded" ] "kein EntryPushToYnabFailed, kein EntryLinkedToYnab"
            Expect.equal (entryOf entryId).Category (Some listed) "mit dem Namen aus BBs Kategorienliste"
            Expect.isFalse (entryOf entryId).LinkedToYnab "nicht verknüpft"

        // ynab-sync-t62zr: mit Token und Budget und dem Schalter „ohne YNAB“ erfasst „Neue Buchung“ nur in BB. Push und
        // Spiegel-Auslöser werfen: ein Spiegel-Lauf (und damit ein Lauf-Status „fehlgeschlagen“, den nur der Lauf im
        // Hintergrund speichert) kann nicht starten.
        testCase "API-Adapter mit Token, Budget und „ohne YNAB“: die Buchung steht im Kassenbuch, kein Push, kein Spiegel-Lauf" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let listed = freshListedCategory "Nur in BB, ohne YNAB"
            let entryId = newEntryId ()
            let without = portsWithoutTarget accounts entryId
            let switchedOff =
                Map [ Server.YnabTarget.TokenSettingKey, "token-kuenstlich"
                      Server.YnabTarget.BudgetSettingKey, "budget-kuenstlich"
                      Server.YnabTarget.WithoutYnabSettingKey, "2027-01-20T08:00:00Z" ]
            let ports =
                { without with
                    Setting =
                        fun key ->
                            match Map.tryFind key switchedOff with
                            | Some value -> async.Return (Some value)
                            | None -> without.Setting key }
            let result =
                Server.Api.addLedgerBookingWith ports today now { request accounts.Bar with Target = Some (BookOnCategory listed.CategoryId) }
                |> Async.RunSynchronously
            Expect.equal result (created entryId "Bar") "angelegt, PushFailure = None"
            Expect.equal (eventsOf entryId |> List.map (fun r -> r.EventType)) [ "CashExpenseAdded" ] "kein EntryPushToYnabFailed, kein EntryLinkedToYnab"
            Expect.isFalse (entryOf entryId).LinkedToYnab "nicht verknüpft"

        testCase "API-Adapter ohne YNAB-Ziel: eine Kategorie, die BBs Liste nicht kennt, wird ohne YNAB abgelehnt" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = newEntryId ()
            let result =
                Server.Api.addLedgerBookingWith
                    (portsWithoutTarget accounts entryId)
                    today
                    now
                    { request accounts.Bar with Target = Some (BookOnCategory (YnabCategoryId (Guid.NewGuid()))) }
                |> Async.RunSynchronously
            Expect.equal result (Error "Die Kategorie gibt es nicht mehr.") "der Satz ohne YNAB-Bezug"
            Expect.isEmpty (eventsOf entryId) "kein Ereignis"

        testCase "API-Adapter mit YNAB-Ziel: fehlt die Kategorie in BBs Liste, fragt der Rückfall YNAB" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = newEntryId ()
            let fresh = { CategoryId = YnabCategoryId (Guid.NewGuid()); CategoryName = "Neu in YNAB" }
            let mutable categoryCalls = 0
            let ports =
                { portsWithoutTarget accounts entryId with
                    Setting =
                        fun key ->
                            async.Return (
                                Map.tryFind key (Map [ "ynab_token", "tok"; "ynab_default_budget_id", "bud"
                                                       Ledger.QueryHandlers.importAccountSettingKey, (let (YnabAccountId g) = accounts.ImportYnab in string g) ])
                            )
                    LoadYnabCategories =
                        fun _ _ ->
                            categoryCalls <- categoryCalls + 1
                            async.Return (Ok [ { Id = fresh.CategoryId; Name = fresh.CategoryName; GroupName = "Alltag"; Available = None; Hidden = false } ])
                    Push = fun _ _ _ _ _ -> async.Return (Ok "ynab-t8k2h-rueckfall")
                    TriggerMirror = ignore }
            let result =
                Server.Api.addLedgerBookingWith ports today now { request accounts.Bar with Target = Some (BookOnCategory fresh.CategoryId) }
                |> Async.RunSynchronously
            Expect.isOk result "angelegt"
            Expect.equal categoryCalls 1 "YNAB einmal gefragt"
            Expect.equal (entryOf entryId).Category (Some fresh) "Name von YNAB"

        // Seit ledger-n2c7d erfasst BB einen Übertrag ohne YNAB-Ziel mit Gegenbuchung (die Fälle des Befehls stehen in
        // LedgerTransferPairWithoutYnabTests). Hier der Anschluss: Push, Payee-Liste, Kategorien und Spiegel werfen.
        testCase "API-Adapter ohne YNAB-Ziel: Neue Buchung als Übertrag steht mit Gegenbuchung im Kassenbuch, ohne YNAB-Aufruf" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = newEntryId ()
            let transfer = { request accounts.Bar with Target = Some (BookAsTransfer accounts.TagesgeldYnab) }
            Expect.equal
                (Server.Api.addLedgerBookingWith (portsWithoutTarget accounts entryId) today now transfer |> Async.RunSynchronously)
                (created entryId "Bar")
                "angelegt, ohne Push-Fehler"
            let counterpart = (entryOf entryId).TransferEntryId |> Option.get
            Expect.equal (entryOf counterpart).AccountId accounts.Tagesgeld "Gegenbuchung im Konto des Ziels"
            Expect.equal (entryOf counterpart).Amount (eur 8.60m) "Gegenbetrag"
    ]

[<Tests>]
let withoutTargetDiscardTests =
    let discardWithoutTarget (triggers: int ref) (entryId: EntryId) =
        discardCapturedBooking now loadEntryOrigin None (fun () -> triggers.Value <- triggers.Value + 1) entryId
        |> Async.RunSynchronously
    let expectRefused (expected: string) (label: string) (entryId: EntryId) =
        let before = eventsOf entryId |> List.length
        let triggers = ref 0
        Expect.equal (discardWithoutTarget triggers entryId) (Error expected) label
        Expect.equal (eventsOf entryId |> List.length) before $"{label}: kein Ereignis"
        Expect.equal triggers.Value 0 $"{label}: kein Spiegel"
    let withoutTarget (probe: BookingProbe) = { probe.Tools with Push = None; FetchPayees = None }
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Buchung erfassen: Rückgängig ohne YNAB-Ziel (ledger-t8k2h)" [
        for label, arrange in
            [ "verknüpft", (fun (accounts: Accounts) -> captured accounts $"ynab-t8k2h-{Guid.NewGuid()}")
              "nicht verknüpft, ohne Ziel erfasst",
              (fun accounts ->
                  let id = newEntryId ()
                  addLedgerBooking now id (withoutTarget (BookingProbe(accounts, Ok "nie"))) (request accounts.Bar)
                  |> Async.RunSynchronously |> ignore
                  id) ] do
            testCase $"ohne YNAB-Ziel verwirft Rückgängig nur in BB ({label})" <| fun () ->
                setup ()
                let accounts = freshAccounts ()
                let entryId = arrange accounts
                let triggers = ref 0
                Expect.equal (discardWithoutTarget triggers entryId) (Ok ()) "verworfen"
                let last = eventsOf entryId |> List.last
                Expect.equal last.Event.Body (EntryDiscardedInBb { YnabTransactionId = None }) "ohne YNAB-Id"
                Expect.equal last.Event.Actor UserInBb "Actor"
                Expect.isTrue (entryOf entryId).Removal.IsSome "gilt als gelöscht"
                Expect.equal triggers.Value 0 "kein Spiegel"

        testCase "API-Adapter ohne YNAB-Ziel: Rückgängig gelingt, DELETE und Spiegel werfen und laufen nicht" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = captured accounts "ynab-t8k2h-adapter"
            let (EntryId id) = entryId
            Expect.equal
                (Server.Api.discardCapturedBookingWith (portsWithoutTarget accounts (newEntryId ())) now id |> Async.RunSynchronously)
                (Ok ())
                "verworfen"
            Expect.equal (eventsOf entryId |> List.last).Event.Body (EntryDiscardedInBb { YnabTransactionId = None }) "ohne YNAB-Id"

        // Einen ganzen Übertrag verwirft BB ohne Ziel seit ledger-n2c7d samt Gegenbuchung (LedgerTransferPairWithoutYnabTests);
        // eine Übertragszeile im Split seit ledger-s2f8v samt Gegenbuchung (LedgerSplitTransferWithoutYnabTests). Hier hat
        // YNAB die Aufteilung angelegt, BB kennt die Gegenbuchung der Zeile nicht: Rückgängig lehnt weiter ab.
        testCase "ohne YNAB-Ziel lehnt Rückgängig eine Aufteilung mit Übertragszeile ohne bekannte Gegenbuchung ab" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let split = captured accounts $"ynab-t8k2h-{Guid.NewGuid()}"
            appendAndApply [
                { EntryId = split; OccurredAt = now; Actor = YnabMirror
                  Body =
                    EntryCategorizationChangeObservedInYnab {
                        OldCategory = Some food; NewCategory = None; OldSplits = []
                        NewSplits = [
                            { Target = ToCategory (food.CategoryId, food.CategoryName); Amount = eur -4.60m; Memo = None }
                            { Target = ToTransfer (accounts.TagesgeldYnab, "Tagesgeld ING"); Amount = eur -4m; Memo = None } ] } }
            ]
            |> Async.RunSynchronously
            expectRefused "BB kennt die Gegenbuchung dieser Übertragszeile nicht." "Übertragszeile im Split" split

        testCase "ohne YNAB-Ziel bleiben abgeglichen, schon gelöscht, wartend und offener Ersatz gesperrt" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let reconciled = captured accounts $"ynab-t8k2h-{Guid.NewGuid()}"
            appendAndApply [
                { EntryId = reconciled; OccurredAt = now; Actor = YnabMirror
                  Body = EntryClearedStateChangeObservedInYnab { OldCleared = Uncleared; NewCleared = Reconciled } }
            ]
            |> Async.RunSynchronously
            expectRefused discardReconciledText "abgeglichen" reconciled
            let deleted = captured accounts $"ynab-t8k2h-{Guid.NewGuid()}"
            appendAndApply [ { EntryId = deleted; OccurredAt = now; Actor = YnabMirror; Body = EntryDeletionObservedInYnab } ]
            |> Async.RunSynchronously
            expectRefused (removedRefusalText RemovedInYnab) "schon gelöscht" deleted
            expectRefused possibleDuplicateLockedText "wartend" (seedHeld accounts.Bar)
            let oldId = $"ynab-t8k2h-{Guid.NewGuid()}"
            let replacing = captured accounts oldId
            appendAndApply [
                { EntryId = replacing; OccurredAt = now; Actor = UserInBb
                  Body = EntryReplacementSentToYnab { OldYnabTransactionId = oldId; NewImportId = $"BB:t8k2h-{Guid.NewGuid():N}:r1" } }
            ]
            |> Async.RunSynchronously
            // Ohne Ziel bewirken „Erneut senden“ und der Spiegel nichts, der Satz sagt das.
            expectRefused "Der Ersatz ist in YNAB noch nicht bestätigt. Das geht erst wieder mit YNAB." "offener Ersatz" replacing
            // ynab-sync-hvgyk: nach dem Umschalten auf „ohne YNAB“ ein Satz ohne YNAB.
            withWithoutYnab (fun () ->
                expectRefused
                    "Die Aufteilung ist nicht abgeschlossen. Verwerfen, Löschen und Wiederherstellen gehen deshalb nicht."
                    "offener Ersatz, nach dem Umschalten"
                    replacing)
    ]

// ============================================
// Rückgängig unter der Schreib-Sperre (ADR 0055 Punkt 6, ledger-vfr4h)
// ============================================
//
// Ohne Sperre sähe ein Spiegel-Lauf zwischen DELETE und `EntryDiscardedInBb` die Löschung in YNAB
// und schriebe `EntryDeletionObservedInYnab` (Actor `YnabMirror`) statt des BB-Ereignisses.

[<Tests>]
let discardWriteGuardTests =
    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), dazu die prozessweite Schreib-Sperre: jeder Fall hält
    // einen Spiegel-Lauf fest, und Listen, die über alle Buchungen zählen, sähen seine Buchungen.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Buchung erfassen: Rückgängig, Schreib-Sperre" [
        testCase "Rückgängig während eines Spiegel-Laufs ruft DELETE und schreibt EntryDiscardedInBb erst nach dem Lauf" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = captured accounts "ynab-discard-guard"
            let before = eventsOf entryId |> List.map (fun r -> r.EventType)
            let deletes = ResizeArray()
            let result =
                LedgerWriteGuardProbe.commandWaitsForMirror
                    (fun () ->
                        Expect.equal (eventsOf entryId |> List.map (fun r -> r.EventType)) before "noch kein Ereignis während des Laufs"
                        Expect.isEmpty deletes "noch kein DELETE")
                    (discardCapturedBooking now loadEntryOrigin (Some (deleteVia deletes (Ok ()))) ignore entryId)
            Expect.equal result (Ok ()) "verworfen"
            Expect.equal (List.ofSeq deletes) [ "ynab-discard-guard" ] "ein DELETE nach dem Lauf"
            Expect.equal
                (eventsOf entryId |> List.map (fun r -> r.EventType))
                (before @ [ "EntryDiscardedInBb" ])
                "ein Ereignis nach dem Lauf"

        testCase "der Spiegel-Auslöser nach Rückgängig läuft erst nach Freigabe der Sperre" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = captured accounts "ynab-discard-sync"
            let trigger = LedgerWriteGuardProbe.SyncMirrorTrigger(2000)
            LedgerWriteGuardProbe.serialized (fun () ->
                let run =
                    Async.StartAsTask(discardCapturedBooking now loadEntryOrigin (Some (deleteVia (ResizeArray()) (Ok ()))) trigger.Trigger entryId)
                Expect.isTrue (run.Wait 10000) "Befehl beendet"
                Expect.equal run.Result (Ok ()) "verworfen")
            Expect.equal trigger.FinishedInTime (Some true) "der Lauf des Auslösers endet in der Frist, die Sperre ist schon frei"
    ]

// ============================================
// Vorbelegung
// ============================================

let private entryWith (account: Guid) (payee: string) (amount: decimal) (category: CategoryRef option) : Entry =
    { Id = newEntryId ()
      AccountId = LedgerAccountId account
      Date = today
      Amount = eur amount
      Payee = Some payee
      Memo = None
      Category = category
      Splits = []
      Cleared = Uncleared
      TransferEntryId = None
      TransferAccountId = None
      SplitTransferCounterparts = Map.empty
      Removal = None
      Approved = false
      FlagColor = None
      FlagName = None
      ReviewMarkWriteBackFailure = None
      CategorizationWriteBackFailure = None
      FlagWriteBackFailure = None
      MemoWriteBackFailure = None
      AmountWriteBackFailure = None
      PayeeWriteBackFailure = None
      LinkedToYnab = true
      PushToYnabFailure = None
      PayeeBeforeTransfer = None
      PossibleDuplicate = None; PendingReplacement = None; MergedIntoEntryId = None; AwaitsCounterpartLink = false }

[<Tests>]
let defaultsTests =
    let bar = Guid.NewGuid()
    let tag = Guid.NewGuid()
    let imp = Guid.NewGuid()
    testList "Buchung erfassen: Vorbelegung (ledger-at63w)" [
        testCase "das Konto kommt aus dem Kassenbuch-Filter, auch vor dem Quick-Add-Konto" <| fun () ->
            Expect.equal (defaultBookingAccount (Some tag) (Some bar) (Some bar) [ bar; tag ]) (Some tag) "Filter"

        // ledger-ea70s: ohne Filter (Alle Konten, Übersicht) das Quick-Add-Konto, wenn es buchbar ist.
        testCase "ohne Filter gilt das Quick-Add-Konto vor dem zuletzt genutzten" <| fun () ->
            Expect.equal (defaultBookingAccount None (Some bar) (Some tag) [ bar; tag ]) (Some bar) "Quick-Add-Konto"
            Expect.equal (defaultBookingAccount (Some imp) (Some bar) (Some tag) [ bar; tag ]) (Some bar) "Filter auf dem Import-Konto"

        testCase "ohne Quick-Add-Konto oder ohne buchbares gilt das zuletzt genutzte" <| fun () ->
            Expect.equal (defaultBookingAccount None None (Some bar) [ bar; tag ]) (Some bar) "nicht eingestellt"
            Expect.equal (defaultBookingAccount None (Some imp) (Some bar) [ bar; tag ]) (Some bar) "Quick-Add-Konto nicht buchbar"
            Expect.equal (defaultBookingAccount (Some imp) None (Some bar) [ bar; tag ]) (Some bar) "Filter auf dem Import-Konto"

        testCase "das Import-Konto wird nie vorbelegt" <| fun () ->
            Expect.equal (defaultBookingAccount (Some imp) (Some imp) (Some imp) [ bar; tag ]) None "nie das Import-Konto"

        testCase "wählbar sind offene Budget-Konten mit YNAB ohne das Import-Konto" <| fun () ->
            let y () = YnabAccountId (Guid.NewGuid())
            let barY, impY, trackY, closedY = y (), y (), y (), y ()
            let view id name ynab closed : LedgerAccountView =
                { Id = id; Name = name; Kind = LedgerBankAccount; OnBudget = true; YnabAccountId = ynab; Closed = closed }
            let closedId, trackId, ownId = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            let accounts =
                [ view bar "Bar" (Some barY) false
                  view imp "Giro" (Some impY) false
                  view trackId "Depot" (Some trackY) false
                  view closedId "Alt" (Some closedY) true
                  view ownId "Eigen" None false ]
            let budget : YnabAccount list =
                [ { Id = barY; Name = "Bar"; Balance = eur 0m; OnBudget = true; Closed = false }
                  { Id = impY; Name = "Giro"; Balance = eur 0m; OnBudget = true; Closed = false }
                  { Id = trackY; Name = "Depot"; Balance = eur 0m; OnBudget = false; Closed = false }
                  { Id = closedY; Name = "Alt"; Balance = eur 0m; OnBudget = true; Closed = false } ]
            Expect.equal (bookingAccounts accounts budget (Some imp) |> List.map (fun a -> a.Id)) [ bar ] "nur Bar"

        testCase "die Zuletzt-Chips: je Konto neueste zuerst, ohne Doppelte" <| fun () ->
            let newestFirst =
                [ entryWith bar "Bäckerei Lange" -8.60m (Some food)
                  entryWith bar "bäckerei lange " -8.60m (Some food)
                  { entryWith bar "Tankstelle" -60m None with Removal = Some DeletionObservedInYnab }
                  entryWith bar "Tankstelle" -60m None
                  entryWith bar "Kiosk" -2m None
                  entryWith tag "Wochenmarkt" -23m None ]
            let captured = [ entryWith tag "Wochenmarkt" -23m None ]
            let defaults = Ledger.QueryHandlers.bookingDefaultsOf today (Some imp) (Some tag) Map.empty captured newestFirst
            Expect.equal
                (defaults.Recent |> List.map (fun t -> t.Payee, t.Amount, t.IsOutflow))
                [ "Bäckerei Lange", 8.60m, true; "Tankstelle", 60m, true; "Kiosk", 2m, true; "Wochenmarkt", 23m, true ]
                "je Konto ohne Doppelte"
            Expect.equal defaults.Recent.Head.Target (Some (BookOnCategory food.CategoryId)) "Kategorie im Chip"
            // ledger-sre0f: das zuletzt genutzte Konto kommt weiter aus den in BB erfassten Buchungen.
            Expect.equal defaults.LastUsedAccountId (Some tag) "zuletzt genutztes Konto"
            Expect.equal defaults.ImportAccountId (Some imp) "Import-Konto"
            Expect.equal defaults.QuickAddAccountId (Some tag) "Quick-Add-Konto"

        testCase "ein Übertrag im Chip trägt das Zielkonto und den Payee davor" <| fun () ->
            // ADR 0118: im Kassenbuch das Kassenbuch-Konto, im Chip bis ledger-fb961 seine YNAB-Konto-Id.
            let target = YnabAccountId (Guid.NewGuid())
            let targetLedger = Ledger.Events.LedgerAccountId (Guid.NewGuid())
            let transfer =
                { entryWith bar "Transfer : Tagesgeld" -100m None with
                    TransferAccountId = Some targetLedger
                    PayeeBeforeTransfer = Some "Sparen" }
            let defaults =
                Ledger.QueryHandlers.bookingDefaultsOf today None None (Map [ targetLedger, target ]) [] [ transfer ]
            Expect.equal
                (defaults.Recent |> List.map (fun t -> t.Payee, t.Target))
                [ "Sparen", Some (BookAsTransfer target) ]
                "Zielkonto"

        testCase "heute ist der Berliner Kalendertag, nicht der UTC-Tag" <| fun () ->
            initializeLedgerSchema ()
            let zone = TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin"
            let lateUtc = DateTime(2026, 11, 7, 23, 30, 0, DateTimeKind.Utc)
            let defaults =
                Ledger.QueryHandlers.getLedgerBookingDefaultsWith (fun _ -> async.Return None) zone lateUtc
                |> Async.RunSynchronously
            Expect.equal defaults.Today (DateTime(2026, 11, 8)) "schon der 8. in Berlin"
            Expect.isNone defaults.ImportAccountId "ohne Einstellung kein Import-Konto"
            Expect.isNone defaults.QuickAddAccountId "ohne Einstellung kein Quick-Add-Konto"

        // ledger-ea70s: die Vorbelegung nennt das Kassenbuch-Konto zum Quick-Add-Konto aus den Settings.
        testCase "das Quick-Add-Konto aus den Settings wird zum gespiegelten Kassenbuch-Konto" <| fun () ->
            initializeLedgerSchema ()
            let accounts = freshAccounts ()
            let (YnabAccountId barY) = accounts.BarYnab
            let setting key =
                async.Return (if key = Ledger.QueryHandlers.quickAddAccountSettingKey then Some (string barY) else None)
            let zone = TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin"
            let defaults =
                Ledger.QueryHandlers.getLedgerBookingDefaultsWith setting zone (DateTime(2026, 11, 7, 10, 0, 0, DateTimeKind.Utc))
                |> Async.RunSynchronously
            let (LedgerAccountId bar) = accounts.Bar
            Expect.equal defaults.QuickAddAccountId (Some bar) "Bar"

        testCase "ein Quick-Add-Konto ohne Spiegel im Kassenbuch belegt nichts vor" <| fun () ->
            initializeLedgerSchema ()
            let setting key =
                async.Return (if key = Ledger.QueryHandlers.quickAddAccountSettingKey then Some (string (Guid.NewGuid())) else None)
            let zone = TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin"
            let defaults =
                Ledger.QueryHandlers.getLedgerBookingDefaultsWith setting zone (DateTime(2026, 11, 7, 10, 0, 0, DateTimeKind.Utc))
                |> Async.RunSynchronously
            Expect.isNone defaults.QuickAddAccountId "nicht gespiegelt"
    ]

// ============================================
// Zuletzt-Chips je Konto (ledger-sre0f)
// ============================================

let private template (account: Guid) (payee: string) (amount: decimal) (memo: string option) : LedgerBookingTemplate =
    { AccountId = account; Payee = payee; Target = None; Amount = amount; IsOutflow = true; Memo = memo }

/// Eine Buchung, wie der Spiegel sie aus YNAB sieht (also auch eine, die Lena in YNAB angelegt hat).
let private seedMirrored (account: LedgerAccountId) (date: DateTime) (payee: string) (amount: decimal) (splits: TransactionSplit list) : EntryId =
    let entryId = newEntryId ()
    let payload : EntryObservedInYnabPayload = {
        AccountId = account
        YnabTransactionId = $"ynab-sre0f-{Guid.NewGuid()}"
        ImportId = None
        Date = date
        Amount = eur amount
        Payee = Some payee
        Memo = Some $"Memo {payee}"
        Category = (if List.isEmpty splits then Some food else None)
        Splits = splits
        Cleared = Cleared
        TransferAccountId = None
        TransferYnabTransactionId = None
        Approved = true
        FlagColor = None
        FlagName = None
    }
    appendAndApply [ { EntryId = entryId; OccurredAt = now; Actor = YnabMirror; Body = EntryObservedInYnab payload } ]
    |> Async.RunSynchronously
    entryId

/// Eine Barbuchung mit dem angegebenen Actor (Bob über `/bot/`, Roman über "Neue Buchung").
let private seedCash (actor: Actor) (account: LedgerAccountId) (date: DateTime) (payee: string) (amount: decimal) : EntryId =
    let entryId = newEntryId ()
    let input : CashExpenseInput =
        { AccountId = account; Date = date; Amount = eur amount; Payee = Some payee; Memo = None; Category = Some food }
    addCashExpense actor now entryId (Some (fun () -> async.Return (Ok $"y-{Guid.NewGuid()}"))) ignore input
    |> Async.RunSynchronously
    |> ignore
    entryId

let private recentDefaults (importYnab: YnabAccountId option) : LedgerBookingDefaults =
    let setting key =
        match importYnab with
        | Some (YnabAccountId id) when key = Ledger.QueryHandlers.importAccountSettingKey -> async.Return (Some (string id))
        | _ -> async.Return None
    let zone = TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin"
    Ledger.QueryHandlers.getLedgerBookingDefaultsWith setting zone now |> Async.RunSynchronously

let private payeesOf (account: LedgerAccountId) (defaults: LedgerBookingDefaults) : string list =
    defaults.Recent |> List.filter (fun t -> t.AccountId = guidOf account) |> List.map (fun t -> t.Payee)

[<Tests>]
let recentPerAccountPureTests =
    let bar = Guid.NewGuid()
    let tag = Guid.NewGuid()
    testList "Buchung erfassen: Zuletzt-Chips rein (ledger-sre0f)" [
        testCase "bei Doppelten mit verschiedenem Memo gilt das Memo der neuesten" <| fun () ->
            let recent =
                recentBookingTemplates
                    [ template bar "Anastasia" 20m (Some "Putzen Mai")
                      template bar "anastasia " 20m (Some "Putzen April")
                      template bar "Anastasia" 20m None ]
            Expect.equal (recent |> List.map (fun t -> t.Payee, t.Memo)) [ "Anastasia", Some "Putzen Mai" ] "eine Vorlage, neuestes Memo"

        testCase "höchstens fünf je Konto, die Konten behalten ihre Reihenfolge" <| fun () ->
            let many account prefix = [ for i in 1..7 -> template account $"{prefix} {i}" (decimal i) None ]
            let recent = recentBookingTemplates (many bar "Bar" @ many tag "Tag")
            Expect.equal
                (recent |> List.map (fun t -> t.Payee))
                ([ for i in 1..5 -> $"Bar {i}" ] @ [ for i in 1..5 -> $"Tag {i}" ])
                "je fünf"

        testCase "ein leeres Memo wird keins" <| fun () ->
            let entry = { entryWith bar "Kiosk" -2m None with Memo = Some "   " }
            Expect.equal (Ledger.QueryHandlers.bookingTemplateOf Map.empty entry |> Option.map (fun t -> t.Memo)) (Some None) "kein Memo"
            let withMemo = { entryWith bar "Kiosk" -2m None with Memo = Some "Zeitung" }
            Expect.equal (Ledger.QueryHandlers.bookingTemplateOf Map.empty withMemo |> Option.map (fun t -> t.Memo)) (Some (Some "Zeitung")) "Memo"
    ]

[<Tests>]
let recentPerAccountTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Buchung erfassen: Zuletzt-Chips aus dem Kassenbuch je Konto (ledger-sre0f)" [
        // Kaputt-Szenario: bisher kamen nur in BB erfasste Buchungen, Bob und der Spiegel fehlten.
        testCase "eine Bob-Buchung und eine gespiegelte Buchung erscheinen als Vorlage ihres Kontos" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            seedCash Bob accounts.Bar (today.AddDays -2.0) "Anastasia" -20m |> ignore
            seedMirrored accounts.Tagesgeld (today.AddDays -1.0) "Lenas Einkauf" -31m [] |> ignore
            let defaults = recentDefaults None
            Expect.equal (payeesOf accounts.Bar defaults) [ "Anastasia" ] "Bob auf Bar"
            Expect.equal (payeesOf accounts.Tagesgeld defaults) [ "Lenas Einkauf" ] "Spiegel auf Tagesgeld"
            let mirrored = defaults.Recent |> List.find (fun t -> t.AccountId = guidOf accounts.Tagesgeld)
            Expect.equal mirrored.Memo (Some "Memo Lenas Einkauf") "Memo der Buchung"

        testCase "zwei Konten mit je sieben Buchungen ergeben je fünf, neueste zuerst" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            // Bar: verschiedene Tage, in gemischter Reihenfolge verbucht.
            for day in [ 3; 7; 1; 5; 2; 6; 4 ] do
                seedMirrored accounts.Bar (today.AddDays (float -day)) $"Bar {day}" -(decimal day) [] |> ignore
            // Tagesgeld: alle am selben Tag, die zuletzt verbuchte zuerst.
            for i in 1..7 do
                seedCash UserInBb accounts.Tagesgeld today $"Tag {i}" -(decimal i) |> ignore
            let defaults = recentDefaults None
            Expect.equal (payeesOf accounts.Bar defaults) [ "Bar 1"; "Bar 2"; "Bar 3"; "Bar 4"; "Bar 5" ] "Datum absteigend"
            Expect.equal (payeesOf accounts.Tagesgeld defaults) [ "Tag 7"; "Tag 6"; "Tag 5"; "Tag 4"; "Tag 3" ] "zuletzt verbucht zuerst"

        testCase "gelöschte und aufgeteilte Buchungen erscheinen nicht" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let other : CategoryRef = { CategoryId = YnabCategoryId (Guid.NewGuid()); CategoryName = "Haushalt" }
            let split (cat: CategoryRef) amount : TransactionSplit =
                { Target = ToCategory (cat.CategoryId, cat.CategoryName); Amount = eur amount; Memo = None }
            seedMirrored accounts.Bar (today.AddDays -3.0) "Bleibt" -5m [] |> ignore
            seedMirrored accounts.Bar (today.AddDays -2.0) "Aufgeteilt" -30m [ split food -10m; split other -20m ] |> ignore
            let deleted = seedMirrored accounts.Bar (today.AddDays -1.0) "Gelöscht" -7m []
            appendAndApply [ { EntryId = deleted; OccurredAt = now; Actor = YnabMirror; Body = EntryDeletionObservedInYnab } ]
            |> Async.RunSynchronously
            Expect.equal (payeesOf accounts.Bar (recentDefaults None)) [ "Bleibt" ] "nur die normale Buchung"

        // Review nach ledger-sre0f: Die Abfrage selbst lässt gelöschte Buchungen weg, bevor sie je Konto
        // zählt. Sonst belegte eine gelöschte einen Platz im Rückblick und ein Konto mit vielen
        // gelöschten Buchungen bekäme zu wenige Chips. Der Filter in `bookingTemplateOf` sieht das nicht.
        testCase "die Abfrage zählt je Konto nur nicht gelöschte Buchungen und hält die Grenze" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            for day in [ 4; 3; 2 ] do
                seedMirrored accounts.Bar (today.AddDays (float -day)) $"Bar {day}" -(decimal day) [] |> ignore
            let deleted = seedMirrored accounts.Bar (today.AddDays -1.0) "Gelöscht" -1m []
            appendAndApply [ { EntryId = deleted; OccurredAt = now; Actor = YnabMirror; Body = EntryDeletionObservedInYnab } ]
            |> Async.RunSynchronously
            let entries = Ledger.Persistence.loadRecentEntriesPerAccount None 2 |> Async.RunSynchronously
            Expect.equal
                (entries |> List.filter (fun e -> e.AccountId = accounts.Bar) |> List.choose (fun e -> e.Payee))
                [ "Bar 2"; "Bar 3" ]
                "die zwei neuesten nicht gelöschten"

        testCase "das Import-Konto und ein geschlossenes Konto liefern keine Vorlagen" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            seedMirrored accounts.Import (today.AddDays -1.0) "Supermarkt" -12m [] |> ignore
            seedMirrored accounts.Closed (today.AddDays -1.0) "Alt" -3m [] |> ignore
            seedMirrored accounts.Bar (today.AddDays -1.0) "Kiosk" -2m [] |> ignore
            let defaults = recentDefaults (Some accounts.ImportYnab)
            Expect.isEmpty (payeesOf accounts.Import defaults) "Import-Konto"
            Expect.isEmpty (payeesOf accounts.Closed defaults) "geschlossenes Konto"
            Expect.equal (payeesOf accounts.Bar defaults) [ "Kiosk" ] "Bar"
    ]

[<Tests>]
let payeeCategoryTests =
    let rule (pattern: string) (category: YnabCategoryId) : Rule =
        { Id = RuleId (Guid.NewGuid())
          Name = "Regel"
          Pattern = pattern
          PatternType = Contains
          TargetField = TargetField.Payee
          CategoryId = category
          CategoryName = "Regel-Kategorie"
          PayeeOverride = None
          Priority = 1
          Enabled = true
          CreatedAt = now
          UpdatedAt = now }
    let ruleCategory = YnabCategoryId (Guid.NewGuid())
    let categoryFor last rules payee =
        Ledger.QueryHandlers.getBookingCategoryForPayeeWith (fun _ -> async.Return last) (fun () -> async.Return rules) payee
        |> Async.RunSynchronously
    let (YnabCategoryId foodId) = food.CategoryId
    testList "Buchung erfassen: Kategorie zum Payee (ledger-at63w)" [
        testCase "die letzte Kategorie dieses Payees geht vor der Regel" <| fun () ->
            Expect.equal (categoryFor (Some foodId) [ rule "Bäcker" ruleCategory ] "Bäckerei Lange") (Some food.CategoryId) "letzte Kategorie"

        testCase "ohne Kategorie in der Historie gilt die passende Regel" <| fun () ->
            Expect.equal (categoryFor None [ rule "Bäcker" ruleCategory ] "Bäckerei Lange") (Some ruleCategory) "Regel"

        testCase "ohne Historie und ohne passende Regel bleibt die Kategorie leer" <| fun () ->
            Expect.isNone (categoryFor None [ rule "Tankstelle" ruleCategory ] "Bäckerei Lange") "leer"

        testCase "eine abgeschaltete Regel zählt nicht" <| fun () ->
            Expect.isNone (categoryFor None [ { rule "Bäcker" ruleCategory with Enabled = false } ] "Bäckerei Lange") "leer"

        testCase "die letzte Kategorie ist die der jüngsten Buchung dieses Payees" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let payee = $"Payee-at63w-{Guid.NewGuid():N}"
            let other : CategoryRef = { CategoryId = YnabCategoryId (Guid.NewGuid()); CategoryName = "Alt" }
            let add (date: DateTime) (category: CategoryRef) =
                let input : CashExpenseInput =
                    { AccountId = accounts.Bar; Date = date; Amount = eur -1m; Payee = Some payee; Memo = None; Category = Some category }
                addCashExpense UserInBb now (newEntryId ()) (Some (fun () -> async.Return (Ok $"y-{Guid.NewGuid()}"))) ignore input
                |> Async.RunSynchronously |> ignore
            add (today.AddDays -1.0) food
            add (today.AddDays -10.0) other
            Expect.equal (loadLastPayeeCategory (payee.ToUpperInvariant()) |> Async.RunSynchronously) (Some foodId) "jüngste"
    ]
