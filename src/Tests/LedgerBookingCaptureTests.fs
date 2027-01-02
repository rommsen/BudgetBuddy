module LedgerBookingCaptureTests

// Buchung im Kassenbuch erfassen (ledger-at63w).
//
// Gruppen:
//  * Validierung an der API-Grenze (rein): dieselben Regeln wie Quick Add, dazu Konto und Ziel;
//  * Konto und Ziel gegen den Bestand (`resolveLedgerBookingAccounts`, rein);
//  * der Befehl `addLedgerBooking` gegen In-Memory-SQLite mit injizierten Werkzeugen (seit ledger-cmd1j ohne Push,
//    ADR 0119);
//  * "Rückgängig" (`discardCapturedBooking`): `EntryDiscardedInBb` ohne YNAB-Id;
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

let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }
// Der Wortlaut (ledger-nhaa2) nennt den Weg zu einer zweiten Buchung: ein neu geöffnetes Formular trägt eine neue Id.
let private alreadyRecorded = "Diese Buchung steht schon im Kassenbuch. Für eine weitere das Formular schließen und neu öffnen."
let private now = DateTime(2026, 11, 8, 10, 0, 0, DateTimeKind.Utc)
let private today = DateTime(2026, 11, 8)

let private food : CategoryRef =
    { CategoryId = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-00000000ab01"); CategoryName = "Lebensmittel" }

/// Konten je Testfall in `ledger_accounts` samt Übertrags-Payee (ledger-a7k4t: Konto und Ziel prüft BB gegen das
/// Kassenbuch): Bar (wählbar), Tagesgeld (wählbar, Ziel), das Import-Konto (Girokonto), ein geschlossenes, ein
/// BB-eigenes Konto im Budget (Sparschwein), ein BB-eigenes und ein gespiegeltes Konto außerhalb des Budgets
/// (ledger-fb961).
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
    /// BB-eigen, außerhalb des Budgets (etwa ein Depot als Vermögen, ADR 0117 Punkt 1).
    OutsideBbOwned: LedgerAccountId
    /// Gespiegelt, außerhalb des Budgets.
    OutsideMirrored: LedgerAccountId
    Ledger: LedgerAccount list
}

let private freshAccounts () : Accounts =
    let ynab () = YnabAccountId (Guid.NewGuid())
    let ledger () = LedgerAccountId (Guid.NewGuid())
    let barY, tagY, impY, closedY, outsideY = ynab (), ynab (), ynab (), ynab (), ynab ()
    let bar, tag, imp, closed, own = ledger (), ledger (), ledger (), ledger (), ledger ()
    let outsideOwn, outsideMirrored = ledger (), ledger ()
    let accountOn axis id name link isClosed : LedgerAccount =
        { Id = id; Name = name; Kind = BankAccount; BudgetAxis = axis; Link = link; Closed = isClosed }
    let account = accountOn InBudget
    let ledgerAccounts = [
        account bar "Bar" (YnabMirrored barY) false, Some "payee-bar"
        account tag "Tagesgeld ING" (YnabMirrored tagY) false, Some "payee-tagesgeld"
        account imp "Girokonto" (YnabMirrored impY) false, Some "payee-giro"
        account closed "Altes Konto" (YnabMirrored closedY) true, Some "payee-alt"
        account own "Sparschwein" BbOwned false, None
        accountOn OutsideBudget outsideOwn "Depot" BbOwned false, None
        accountOn OutsideBudget outsideMirrored "Bausparvertrag" (YnabMirrored outsideY) false, Some "payee-bauspar"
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
        OutsideBbOwned = outsideOwn
        OutsideMirrored = outsideMirrored
        Ledger = List.map fst ledgerAccounts
    }

let private guidOf (LedgerAccountId id) = id

let private request (account: LedgerAccountId) : LedgerBookingRequest = {
    EntryId = None
    AccountId = guidOf account
    Amount = 8.60m
    IsOutflow = true
    PayeeName = "Bäckerei Lange"
    Target = Some (BookOnCategory food.CategoryId)
    Date = today
    Memo = Some "Brötchen"
}

/// Die Werkzeuge des Befehls: die Konten des Falls, das Import-Konto und eine feste Kategorie-Auflösung.
let private toolsWith (accounts: Accounts) (category: Result<CategoryRef, string>) : LedgerBookingTools =
    { LedgerAccounts = fun () -> async.Return accounts.Ledger
      ImportAccount = fun () -> async.Return (Some accounts.ImportYnab)
      ResolveCategory = fun _ -> async.Return category }

let private toolsOf (accounts: Accounts) = toolsWith accounts (Ok food)

let private eventsOf (entryId: EntryId) : RecordedLedgerEvent list =
    loadEventsForEntry entryId |> Async.RunSynchronously

let private entryOf (entryId: EntryId) : Entry = loadEntry entryId |> Async.RunSynchronously |> Option.get

let private book (accounts: Accounts) (entryId: EntryId) (req: LedgerBookingRequest) =
    addLedgerBooking (romanAt now) entryId (toolsOf accounts) req |> Async.RunSynchronously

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

        testCase "eine leere Id der Buchung: konkrete Meldung" <| fun () ->
            Expect.equal (errorsOf { valid with EntryId = Some Guid.Empty }) [ Server.Validation.bookingIdEmptyText ] "Id"

        testCase "ein Ziel ohne Id: konkrete Meldung" <| fun () ->
            Expect.contains
                (errorsOf { valid with Target = Some (BookAsTransfer (LedgerAccountId Guid.Empty)) })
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
    let bar, giro = LedgerAccountId (Guid.NewGuid()), LedgerAccountId (Guid.NewGuid())
    let ledgerAccounts : LedgerAccount list =
        [ { Id = bar; Name = "Bar"; Kind = BankAccount; BudgetAxis = InBudget; Link = YnabMirrored barY; Closed = false }
          { Id = LedgerAccountId (Guid.NewGuid()); Name = "Tagesgeld"; Kind = BankAccount; BudgetAxis = InBudget; Link = YnabMirrored tagY; Closed = false }
          { Id = giro; Name = "Giro"; Kind = BankAccount; BudgetAxis = InBudget; Link = YnabMirrored impY; Closed = false } ]
    let resolve target =
        Server.Validation.resolveLedgerBookingAccounts ledgerAccounts (Some impY) { request bar with Target = target }
    testList "Buchung erfassen: Konto und Ziel gegen den Bestand (ledger-at63w)" [
        // ledger-fb961: die Sperre für BB-eigene Konten ist weg (ADR 0119, ADR 0117 Punkt 11).
        testCase "ein Konto nur in BB ist das Konto der Buchung" <| fun () ->
            let own = LedgerAccountId (Guid.NewGuid())
            let accounts = { Id = own; Name = "Sparschwein"; Kind = BankAccount; BudgetAxis = InBudget; Link = BbOwned; Closed = false } :: ledgerAccounts
            match Server.Validation.resolveLedgerBookingAccounts accounts (Some impY) { request own with Target = None } with
            | Ok (account, None) -> Expect.equal account { LedgerAccountId = own; Name = "Sparschwein" } "BB-eigenes Konto"
            | other -> failtest $"Konto ohne Übertrag erwartet: {other}"

        testCase "ein unbekanntes Ziel-Konto wird abgelehnt" <| fun () ->
            Expect.equal
                (resolve (Some (BookAsTransfer (LedgerAccountId (Guid.NewGuid())))))
                (Error [ Server.Validation.transferTargetNotBudgetText ])
                "unbekannt"

        testCase "eine Kategorie als Ziel liefert das Konto ohne Übertrag" <| fun () ->
            match resolve (Some (BookOnCategory food.CategoryId)) with
            | Ok (account, None) -> Expect.equal account.LedgerAccountId bar "Kassenbuch-Konto"
            | other -> failtest $"Konto ohne Übertrag erwartet: {other}"

        testCase "das Import-Konto als Ziel eines Übertrags ist erlaubt" <| fun () ->
            match resolve (Some (BookAsTransfer giro)) with
            | Ok (_, Some transfer) -> Expect.equal transfer.Name "Giro" "Kassenbuch-Konto des Ziels"
            | other -> failtest $"Übertrag erwartet: {other}"

        // ledger-fb961: Fehler am Konto und am Ziel kommen zusammen zurück.
        testCase "ein unbekanntes Konto mit unbekanntem Ziel meldet beide Fehler" <| fun () ->
            Expect.equal
                (Server.Validation.resolveLedgerBookingAccounts
                    ledgerAccounts
                    (Some impY)
                    { request (LedgerAccountId (Guid.NewGuid())) with Target = Some (BookAsTransfer (LedgerAccountId (Guid.NewGuid()))) })
                (Error [ Server.Validation.bookingAccountUnknownText; Server.Validation.transferTargetNotBudgetText ])
                "beide Sätze"
    ]

// ============================================
// Befehl addLedgerBooking
// ============================================

/// Die Ports des API-Adapters: nur das Import-Konto steht in den Settings.
let private portsWith (accounts: Accounts) (entryId: EntryId) : Server.Api.LedgerBookingPorts =
    let settings = Map [ Ledger.QueryHandlers.importAccountSettingKey, (let (YnabAccountId g) = accounts.ImportYnab in string g) ]
    { Setting = fun key -> async.Return (Map.tryFind key settings)
      NewEntryId = fun () -> entryId }

/// Die Ports des API-Adapters ohne jede Einstellung.
let private emptyPorts (entryId: EntryId) : Server.Api.LedgerBookingPorts =
    { Setting = fun _ -> async.Return None
      NewEntryId = fun () -> entryId }

[<Tests>]
let commandTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Buchung erfassen: Befehl (ledger-at63w)" [
        testCase "eine Ausgabe auf Bar schreibt nur CashExpenseAdded mit UserInBb, ohne Push" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = newEntryId ()
            let result = book accounts entryId (request accounts.Bar)

            Expect.equal result (Ok { EntryId = (let (EntryId g) = entryId in g); AccountName = "Bar" }) "angelegt"
            let events = eventsOf entryId
            Expect.equal (events |> List.map (fun r -> r.EventType)) [ "CashExpenseAdded" ] "Ereignisse"
            Expect.isTrue (events |> List.forall (fun r -> r.Event.Actor = romanInBb)) "Actor UserInBb"
            match events.Head.Event.Body with
            | CashExpenseAdded p ->
                Expect.equal p.AccountId accounts.Bar "gewähltes Konto"
                Expect.equal p.Amount (eur -8.60m) "Ausgabe negativ im Kassenbuch"
                Expect.equal p.Category (Some food) "Kategorie mit Namen"
                // ledger-ay81j: in BB erfasst, ohne import_id.
                Expect.isNone p.ImportId "keine import_id im Ereignis"
            | other -> failtest $"CashExpenseAdded erwartet: {other}"
            Expect.isFalse (entryOf entryId).LinkedToYnab "nicht verknüpft"

        testCase "eine Einnahme steht positiv im Kassenbuch" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = newEntryId ()
            book accounts entryId { request accounts.Tagesgeld with IsOutflow = false; Amount = 50m } |> ignore
            Expect.equal (entryOf entryId).Amount (eur 50m) "Einnahme positiv"
            Expect.equal (entryOf entryId).AccountId accounts.Tagesgeld "Konto"

        testCase "ein Konto als Ziel bucht einen Übertrag ohne Kategorie, der Payee heißt wie das Ziel" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = newEntryId ()
            book accounts entryId { request accounts.Bar with Target = Some (BookAsTransfer accounts.Tagesgeld) } |> ignore

            let types = eventsOf entryId |> List.map (fun r -> r.EventType)
            Expect.equal (List.take 2 types) [ "CashExpenseAdded"; "EntryTransferTargetSetInBb" ] "Übertrag im Log"
            Expect.isFalse (List.contains "EntryLinkedToYnab" types) "kein Push"
            let entry = entryOf entryId
            Expect.equal entry.TransferAccountId (Some accounts.Tagesgeld) "Übertrags-Ziel als Kassenbuch-Konto (ADR 0118)"
            Expect.isNone entry.Category "ohne Kategorie"
            Expect.equal entry.Payee (Some "Transfer : Tagesgeld ING") "Payee wie YNAB ihn nennt"
            Expect.equal entry.PayeeBeforeTransfer (Some "Bäckerei Lange") "Payee davor bleibt"

        // Jede Ablehnung ohne Ereignis, mit dem Satz aus Validation.fs.
        for label, change, expected in
            [ "das Import-Konto", (fun (a: Accounts) (r: LedgerBookingRequest) -> { r with AccountId = guidOf a.Import }), Server.Validation.bookingImportAccountText
              "ein geschlossenes Konto", (fun a r -> { r with AccountId = guidOf a.Closed }), Server.Validation.bookingAccountClosedText
              "ein unbekanntes Konto", (fun _ r -> { r with AccountId = Guid.NewGuid() }), Server.Validation.bookingAccountUnknownText
              "ein Übertrag auf das eigene Konto", (fun a r -> { r with Target = Some (BookAsTransfer a.Bar) }), Server.Validation.transferOwnAccountText
              "ein Übertrag auf ein geschlossenes Konto", (fun a r -> { r with Target = Some (BookAsTransfer a.Closed) }), Server.Validation.transferTargetNotBudgetText
              "ein Übertrag auf ein unbekanntes Konto", (fun _ r -> { r with Target = Some (BookAsTransfer (LedgerAccountId (Guid.NewGuid()))) }), Server.Validation.transferTargetNotBudgetText
              "ein Übertrag auf ein gespiegeltes Konto außerhalb des Budgets", (fun a r -> { r with Target = Some (BookAsTransfer a.OutsideMirrored) }), Server.Validation.transferTargetNotBudgetText
              "ein Übertrag auf ein BB-eigenes Konto außerhalb des Budgets", (fun a r -> { r with Target = Some (BookAsTransfer a.OutsideBbOwned) }), Server.Validation.transferTargetNotBudgetText
              // Review ledger-fb961: kein Übertrag über die Grenze des Budgets, auch nicht vom Konto der Buchung aus.
              "ein Übertrag von einem BB-eigenen Konto außerhalb des Budgets", (fun a r -> { r with AccountId = guidOf a.OutsideBbOwned; Target = Some (BookAsTransfer a.Bar) }), Server.Validation.transferAccountNotBudgetText
              "ein Übertrag von einem gespiegelten Konto außerhalb des Budgets", (fun a r -> { r with AccountId = guidOf a.OutsideMirrored; Target = Some (BookAsTransfer a.Tagesgeld) }), Server.Validation.transferAccountNotBudgetText
              // ledger-hhgab: außerhalb des Budgets gibt es keine Kategorien.
              "eine Kategorie auf einem BB-eigenen Konto außerhalb des Budgets", (fun a r -> { r with AccountId = guidOf a.OutsideBbOwned; Target = Some (BookOnCategory (YnabCategoryId (Guid.NewGuid()))) }), "Ein Konto außerhalb des Budgets hat keine Kategorien."
              "eine Kategorie auf einem gespiegelten Konto außerhalb des Budgets", (fun a r -> { r with AccountId = guidOf a.OutsideMirrored; Target = Some (BookOnCategory (YnabCategoryId (Guid.NewGuid()))) }), "Ein Konto außerhalb des Budgets hat keine Kategorien."
              "ein geschlossenes Konto mit Übertrag auf ein unbekanntes Konto (beide Sätze)", (fun a r -> { r with AccountId = guidOf a.Closed; Target = Some (BookAsTransfer (LedgerAccountId (Guid.NewGuid()))) }), Server.Validation.bookingAccountClosedText + " " + Server.Validation.transferTargetNotBudgetText ] do
            testCase $"Ablehnung ohne Ereignis: {label}" <| fun () ->
                setup ()
                let accounts = freshAccounts ()
                let entryId = newEntryId ()
                let result = book accounts entryId (change accounts (request accounts.Bar))
                Expect.equal result (Error expected) "konkrete Meldung"
                Expect.isEmpty (eventsOf entryId) "kein Ereignis"

        testCase "Ablehnung ohne Ereignis: Kategorie unbekannt" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = newEntryId ()
            let tools = toolsWith accounts (Error Ledger.QueryHandlers.categoryUnknownText)
            Expect.equal
                (addLedgerBooking (romanAt now) entryId tools (request accounts.Bar) |> Async.RunSynchronously)
                (Error Ledger.QueryHandlers.categoryUnknownText)
                "Satz"
            Expect.isEmpty (eventsOf entryId) "kein Ereignis"

        testCase "API-Adapter: ungültige Eingabe wird ohne Ereignis abgelehnt" <| fun () ->
            setup ()
            let entryId = newEntryId ()
            let result =
                Server.Api.addLedgerBookingWith (emptyPorts entryId) today (romanAt now) { request (LedgerAccountId (Guid.NewGuid())) with Amount = 0m }
                |> Async.RunSynchronously
            Expect.equal result (Error Server.Validation.AmountNotPositiveText) "Satz aus Validation.fs"
            Expect.isEmpty (eventsOf entryId) "kein Ereignis"

        // Bestandsreview ledger 2026-12-05, Gruppe G3 (ledger-nt03p): die Sätze kamen englisch und mit Komma
        // verbunden über „Buchung anlegen“. Jetzt deutsch, getrennt durch ein Leerzeichen wie bei
        // `setEntrySplitsWithAmount`.
        testCase "API-Adapter: zwei Fehler stehen deutsch, durch ein Leerzeichen getrennt, ohne Ereignis" <| fun () ->
            setup ()
            let entryId = newEntryId ()
            let result =
                Server.Api.addLedgerBookingWith
                    (emptyPorts entryId)
                    today
                    (romanAt now)
                    { request (LedgerAccountId (Guid.NewGuid())) with Amount = 1_000_000.01m; Date = today.AddDays 1.0 }
                |> Async.RunSynchronously
            Expect.equal result (Error "Der Betrag ist zu groß. Das Datum liegt in der Zukunft.") "beide Sätze"
            Expect.isEmpty (eventsOf entryId) "kein Ereignis"

        testCase "API-Adapter: das Import-Konto aus den Settings wird abgelehnt" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = newEntryId ()
            let refused =
                Server.Api.addLedgerBookingWith (portsWith accounts entryId) today (romanAt now) (request accounts.Import) |> Async.RunSynchronously
            Expect.equal refused (Error Server.Validation.bookingImportAccountText) "Import-Konto aus den Settings"
            Expect.isEmpty (eventsOf entryId) "kein Ereignis"

        // Bug ledger-h5d5q: ging am Handy die Antwort verloren, buchte ein zweiter Tipp noch einmal. Über den API-Adapter,
        // weil dort die Id aus dem Aufruf zur Id der Buchung wird; `NewEntryId` liefert je Aufruf eine neue.
        testCase "API-Adapter: derselbe Aufruf zweimal bucht einmal, bei einem Übertrag mit genau einer Gegenbuchung" <| fun () ->
            setup ()
            for asTransfer, entriesOnTarget in [ false, 0; true, 1 ] do
                let accounts = freshAccounts ()
                let id = Guid.NewGuid()
                let ports = { emptyPorts (newEntryId ()) with NewEntryId = newEntryId }
                let first =
                    { request accounts.Bar with
                        EntryId = Some id
                        Target = if asTransfer then Some (BookAsTransfer accounts.Tagesgeld) else None }
                let submit req = Server.Api.addLedgerBookingWith ports today (romanAt now) req |> Async.RunSynchronously
                Expect.equal (submit first) (Ok { EntryId = id; AccountName = "Bar" }) "erster Aufruf unter der Id"
                let events = eventsOf (EntryId id)
                Expect.equal (submit first) (Error alreadyRecorded) "zweiter Aufruf"
                Expect.equal (submit { first with Amount = 99m }) (Error alreadyRecorded) "geänderter Betrag"
                Expect.equal (eventsOf (EntryId id)) events "kein weiteres Ereignis"
                let countOn account = loadEntriesForAccount account |> Async.RunSynchronously |> List.length
                Expect.equal (countOn accounts.Bar) 1 "eine Buchung"
                Expect.equal (countOn accounts.Tagesgeld) entriesOnTarget "Gegenbuchungen"

        // Bug ledger-h5d5q: auch eine weggenommene Buchung belegt ihre Id, ein verspätetes Absenden bucht nicht neu.
        testCase "API-Adapter: nach dem Verwerfen oder Löschen bucht derselbe Aufruf nicht noch einmal" <| fun () ->
            setup ()
            for name, remove in
                [ "verworfen", Server.Api.discardCapturedBookingWith (romanAt now)
                  "gelöscht", Server.Api.deleteEntryWith (romanAt now) ] do
                let accounts = freshAccounts ()
                let id = Guid.NewGuid()
                let req = { request accounts.Bar with EntryId = Some id; Target = None }
                let submit () = Server.Api.addLedgerBookingWith (emptyPorts (newEntryId ())) today (romanAt now) req |> Async.RunSynchronously
                Expect.isOk (submit ()) $"{name}: gebucht"
                Expect.equal (remove id |> Async.RunSynchronously) (Ok ()) name
                let events = eventsOf (EntryId id)
                Expect.equal (submit ()) (Error alreadyRecorded) $"{name}: abgelehnt"
                Expect.equal (eventsOf (EntryId id)) events $"{name}: kein weiteres Ereignis"

        testCase "API-Adapter: zwei gleichzeitige Aufrufe mit derselben Id buchen einmal" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let req = { request accounts.Bar with EntryId = Some (Guid.NewGuid()); Target = None }
            let results =
                [ for _ in 1..5 -> Server.Api.addLedgerBookingWith (emptyPorts (newEntryId ())) today (romanAt now) req ]
                |> Async.Parallel
                |> Async.RunSynchronously
            Expect.equal (results |> Array.filter Result.isOk |> Array.length) 1 "ein Erfolg"
            Expect.equal (loadEntriesForAccount accounts.Bar |> Async.RunSynchronously |> List.length) 1 "eine Buchung"

        testCase "API-Adapter: gleiche Werte mit verschiedenen Ids oder ohne Id buchen je Aufruf einmal" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let ports = { emptyPorts (newEntryId ()) with NewEntryId = newEntryId }
            for id in [ Some (Guid.NewGuid()); Some (Guid.NewGuid()); None; None ] do
                let req = { request accounts.Bar with EntryId = id; Target = None }
                Expect.isOk (Server.Api.addLedgerBookingWith ports today (romanAt now) req |> Async.RunSynchronously) $"{id}"
            Expect.equal (loadEntriesForAccount accounts.Bar |> Async.RunSynchronously |> List.length) 4 "vier Buchungen"

        // ledger-a7k4t (ADR 0111 Punkt 11): Konto und Ziel kommen aus `ledger_accounts`.
        testCase "API-Adapter: ein Übertrag auf ein geschlossenes oder unbekanntes Konto wird abgelehnt" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = newEntryId ()
            let book target =
                Server.Api.addLedgerBookingWith
                    (portsWith accounts entryId) today (romanAt now) { request accounts.Bar with Target = Some (BookAsTransfer target) }
                |> Async.RunSynchronously
            Expect.equal (book accounts.Closed) (Error Server.Validation.transferTargetNotBudgetText) "geschlossen"
            Expect.equal (book (LedgerAccountId (Guid.NewGuid()))) (Error Server.Validation.transferTargetNotBudgetText) "unbekannt"
            Expect.isEmpty (eventsOf entryId) "kein Ereignis"
    ]

// ============================================
// Rückgängig: discardCapturedBooking
// ============================================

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

/// Eine im Kassenbuch erfasste Buchung auf Bar.
let private captured (accounts: Accounts) : EntryId =
    let entryId = newEntryId ()
    book accounts entryId (request accounts.Bar) |> ignore
    entryId

/// Eine erfasste Buchung, die vor ledger-cmd1j mit YNAB verknüpft wurde.
let private capturedLinked (accounts: Accounts) : EntryId =
    let entryId = captured accounts
    appendAndApply [
        { EntryId = entryId; OccurredAt = now; Actor = romanInBb
          Body = EntryLinkedToYnab { YnabTransactionId = $"ynab-t8k2h-{Guid.NewGuid()}" } }
    ]
    |> Async.RunSynchronously
    entryId

let private quickAddEntry (accounts: Accounts) : EntryId =
    let entryId = newEntryId ()
    let input : CashExpenseInput =
        { AccountId = accounts.Bar; Date = today; Amount = eur -3m; Payee = Some "Kiosk"; Memo = None; Category = None }
    addCashExpense QuickAdd now entryId input |> Async.RunSynchronously |> ignore
    entryId

let private reconcile (entryId: EntryId) =
    appendAndApply [
        { EntryId = entryId; OccurredAt = now; Actor = YnabMirror
          Body = EntryClearedStateChangeObservedInYnab { OldCleared = Uncleared; NewCleared = Reconciled } }
    ]
    |> Async.RunSynchronously

let private discard (entryId: EntryId) =
    discardCapturedBooking (romanAt now) loadEntryOrigin entryId |> Async.RunSynchronously

[<Tests>]
let discardTests =
    /// Lehnt ab: der erwartete Satz, kein Ereignis.
    let expectRefused (expected: string) (entryId: EntryId) =
        let before = eventsOf entryId |> List.length
        Expect.equal (discard entryId) (Error expected) "der Satz"
        Expect.equal (eventsOf entryId |> List.length) before "kein Ereignis"
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Buchung erfassen: Rückgängig (ledger-at63w)" [
        testCase "eine über Quick Add entstandene Buchung lässt sich so nicht verwerfen" <| fun () ->
            setup ()
            expectRefused discardNotCapturedText (quickAddEntry (freshAccounts ()))

        testCase "eine schon verworfene Buchung wird nicht ein zweites Mal verworfen" <| fun () ->
            setup ()
            let entryId = captured (freshAccounts ())
            discard entryId |> ignore
            expectRefused (removedRefusalText RemovedDiscarded) entryId

        testCase "eine abgeglichene erfasste Buchung lässt sich nicht verwerfen" <| fun () ->
            setup ()
            let entryId = captured (freshAccounts ())
            reconcile entryId
            Expect.equal (entryOf entryId).Cleared Reconciled "abgeglichen"
            expectRefused discardReconciledText entryId

        testCase "eine vom Spiegel als gelöscht beobachtete erfasste Buchung lässt sich nicht verwerfen" <| fun () ->
            setup ()
            let entryId = captured (freshAccounts ())
            appendAndApply [ { EntryId = entryId; OccurredAt = now; Actor = YnabMirror; Body = EntryDeletionObservedInYnab } ]
            |> Async.RunSynchronously
            expectRefused (removedRefusalText RemovedDeleted) entryId

        testCase "eine wartende Buchung lässt sich nicht verwerfen: Wartesperre" <| fun () ->
            // ledger-vfr4h (ADR 0093 Punkt 6): vorher kam "Nur eine in BB erfasste Buchung" statt des
            // Satzes der Wartesperre.
            setup ()
            let accounts = freshAccounts ()
            expectRefused possibleDuplicateLockedText (seedHeld accounts.Bar)

        testCase "jede Ablehnung nennt ihren Satz" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let refusals : (string * (unit -> EntryId) * string) list = [
                "unbekannt", newEntryId, "Buchung nicht gefunden"
                "gelöscht",
                (fun () ->
                    let id = captured accounts
                    discard id |> ignore
                    id),
                removedRefusalText RemovedDiscarded
                "nicht erfasst", (fun () -> quickAddEntry accounts), discardNotCapturedText
                "abgeglichen",
                (fun () ->
                    let id = captured accounts
                    reconcile id
                    id),
                discardReconciledText
                "wartend", (fun () -> seedHeld accounts.Bar), possibleDuplicateLockedText
            ]
            for name, arrange, expected in refusals do
                Expect.equal (discard (arrange ())) (Error expected) name
    ]

// ============================================
// Ohne YNAB-Ziel (ledger-t8k2h, ADR 0112 Punkte 3 und 4)
// ============================================

/// Seit ledger-cmd1j der einzige Weg (früher „ohne YNAB-Ziel“).
let private portsWithoutTarget = portsWith

/// Eine Kategorie, die nur in BBs Kategorienliste steht (`ledger_categories`).
let private freshListedCategory (name: string) : CategoryRef =
    let category = { CategoryId = YnabCategoryId (Guid.NewGuid()); CategoryName = name }
    upsertCategories [ { Id = category.CategoryId; Name = name; GroupName = "Alltag"; Available = None } ]
    |> Async.RunSynchronously
    category

[<Tests>]
let withoutTargetBookingTests =
    let created (entryId: EntryId) name = Ok { EntryId = (let (EntryId g) = entryId in g); AccountName = name }
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Buchung erfassen ohne YNAB-Ziel (ledger-t8k2h)" [
        // ledger-fb961: die Sperre aus ynab-sync-hvgyk ist weg (ADR 0119, ADR 0117 Punkt 11).
        testCase "auf einem offenen BB-eigenen Konto im Budget geht Erfassen mit Kategorie und als Übertrag" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let onOwn = { request accounts.Bar with AccountId = guidOf accounts.BbOwned }
            let withCategory = newEntryId ()
            Expect.equal (book accounts withCategory onOwn) (created withCategory "Sparschwein") "mit Kategorie angelegt"
            Expect.equal (entryOf withCategory).AccountId accounts.BbOwned "Konto"
            Expect.equal (entryOf withCategory).Category (Some food) "Kategorie"
            let asTransfer = newEntryId ()
            Expect.equal
                (book accounts asTransfer { onOwn with Target = Some (BookAsTransfer accounts.Bar) })
                (created asTransfer "Sparschwein")
                "als Übertrag angelegt"
            let entry = entryOf asTransfer
            Expect.equal entry.TransferAccountId (Some accounts.Bar) "Ziel"
            let counterpart = entry.TransferEntryId |> Option.bind (fun id -> loadEntry id |> Async.RunSynchronously)
            match counterpart with
            | Some c ->
                Expect.equal c.AccountId accounts.Bar "Gegenbuchung im Zielkonto"
                Expect.equal c.TransferAccountId (Some accounts.BbOwned) "die Gegenbuchung zeigt auf das BB-eigene Konto"
                Expect.equal c.Amount (eur 8.60m) "Gegenbetrag"
            | None -> failtest "Gegenbuchung erwartet"

        // Anfangsbuchung für ledger-tfcyr: ohne Ziel auf einem BB-eigenen Konto außerhalb des Budgets.
        testCase "eine Buchung ohne Ziel auf einem BB-eigenen Konto außerhalb geht durch und zählt nicht zu ohne Kategorie" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = newEntryId ()
            let opening = { request accounts.Bar with AccountId = guidOf accounts.OutsideBbOwned; Target = None; IsOutflow = false }
            Expect.equal (book accounts entryId opening) (created entryId "Depot") "angelegt"
            let entry = entryOf entryId
            Expect.equal entry.AccountId accounts.OutsideBbOwned "Konto"
            Expect.isNone entry.Category "ohne Kategorie"
            Expect.isNone entry.TransferAccountId "ohne Ziel"
            let boundary = BudgetBoundary.ofAccounts accounts.Ledger Map.empty
            Expect.isNone (budgetUncategorizedShare boundary entry) "kein Anteil an „ohne Kategorie“"

        testCase "ein geschlossenes BB-eigenes Konto bleibt abgelehnt" <| fun () ->
            setup ()
            let closedOwn = LedgerAccountId (Guid.NewGuid())
            let accounts = freshAccounts ()
            let accounts =
                { accounts with
                    Ledger = { Id = closedOwn; Name = "Altes Depot"; Kind = BankAccount; BudgetAxis = InBudget; Link = BbOwned; Closed = true } :: accounts.Ledger }
            let entryId = newEntryId ()
            Expect.equal
                (book accounts entryId { request accounts.Bar with AccountId = guidOf closedOwn })
                (Error Server.Validation.bookingAccountClosedText)
                "geschlossen"
            Expect.isEmpty (eventsOf entryId) "kein Ereignis"

        // Ein Weg über ledger-t8k2h (Schreiben ohne Ziel) und ledger-w3r9d (Lesesicht).
        testCase "erfassen, Betrag und Payee ändern, löschen und wiederherstellen, danach ist der Betrag frei" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = newEntryId ()
            book accounts entryId (request accounts.Bar) |> ignore
            Expect.isOk (setEntryAmount (romanAt now) entryId -7.50m |> Async.RunSynchronously) "Betrag"
            Expect.isOk (setEntryPayee (romanAt now) entryId (Some "Bäcker Nord") |> Async.RunSynchronously) "Payee"
            Expect.isOk (deleteEntry (romanAt now) entryId |> Async.RunSynchronously) "Löschen"
            Expect.isOk (restoreDeletedEntry (romanAt now) entryId |> Async.RunSynchronously) "Wiederherstellen"
            let (EntryId guid) = entryId
            let view = Ledger.QueryHandlers.getLedgerEntry guid |> Async.RunSynchronously |> Option.get
            Expect.equal view.Amount.Amount -7.50m "Betrag in BB"
            Expect.equal view.Payee (Some "Bäcker Nord") "Payee in BB"
            Expect.isNone view.AmountLockReason "Betrag nicht gesperrt"

        testCase "API-Adapter: die Buchung steht im Kassenbuch mit dem Namen aus BBs Kategorienliste" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let listed = freshListedCategory "Nur in BB"
            let entryId = newEntryId ()
            let result =
                Server.Api.addLedgerBookingWith
                    (portsWithoutTarget accounts entryId)
                    today
                    (romanAt now)
                    { request accounts.Bar with Target = Some (BookOnCategory listed.CategoryId) }
                |> Async.RunSynchronously
            Expect.equal result (created entryId "Bar") "angelegt"
            Expect.equal (eventsOf entryId |> List.map (fun r -> r.EventType)) [ "CashExpenseAdded" ] "kein EntryPushToYnabFailed, kein EntryLinkedToYnab"
            Expect.equal (entryOf entryId).Category (Some listed) "mit dem Namen aus BBs Kategorienliste"
            Expect.isFalse (entryOf entryId).LinkedToYnab "nicht verknüpft"

        testCase "API-Adapter: eine Kategorie, die BBs Liste nicht kennt, wird ohne YNAB abgelehnt" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = newEntryId ()
            let result =
                Server.Api.addLedgerBookingWith
                    (portsWithoutTarget accounts entryId)
                    today
                    (romanAt now)
                    { request accounts.Bar with Target = Some (BookOnCategory (YnabCategoryId (Guid.NewGuid()))) }
                |> Async.RunSynchronously
            Expect.equal result (Error "Die Kategorie gibt es nicht mehr.") "der Satz ohne YNAB-Bezug"
            Expect.isEmpty (eventsOf entryId) "kein Ereignis"

        // Seit ledger-n2c7d erfasst BB einen Übertrag mit Gegenbuchung (die Fälle des Befehls stehen in
        // LedgerTransferPairWithoutYnabTests). Hier der Anschluss.
        testCase "API-Adapter: Neue Buchung als Übertrag steht mit Gegenbuchung im Kassenbuch" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = newEntryId ()
            let transfer = { request accounts.Bar with Target = Some (BookAsTransfer accounts.Tagesgeld) }
            Expect.equal
                (Server.Api.addLedgerBookingWith (portsWithoutTarget accounts entryId) today (romanAt now) transfer |> Async.RunSynchronously)
                (created entryId "Bar")
                "angelegt, ohne Push-Fehler"
            let counterpart = (entryOf entryId).TransferEntryId |> Option.get
            Expect.equal (entryOf counterpart).AccountId accounts.Tagesgeld "Gegenbuchung im Konto des Ziels"
            Expect.equal (entryOf counterpart).Amount (eur 8.60m) "Gegenbetrag"
    ]

[<Tests>]
let withoutTargetDiscardTests =
    let discardWithoutTarget = discard
    let expectRefused (expected: string) (label: string) (entryId: EntryId) =
        let before = eventsOf entryId |> List.length
        Expect.equal (discardWithoutTarget entryId) (Error expected) label
        Expect.equal (eventsOf entryId |> List.length) before $"{label}: kein Ereignis"
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Buchung erfassen: Rückgängig ohne YNAB-Ziel (ledger-t8k2h)" [
        for label, arrange in
            [ "verknüpft", capturedLinked
              "nicht verknüpft", captured ] do
            testCase $"ohne YNAB-Ziel verwirft Rückgängig nur in BB ({label})" <| fun () ->
                setup ()
                let accounts = freshAccounts ()
                let entryId = arrange accounts
                Expect.equal (discardWithoutTarget entryId) (Ok ()) "verworfen"
                let last = eventsOf entryId |> List.last
                Expect.equal last.Event.Body (EntryDiscardedInBb { YnabTransactionId = None }) "ohne YNAB-Id"
                Expect.equal last.Event.Actor romanInBb "Actor"
                Expect.isTrue (entryOf entryId).Removal.IsSome "gilt als gelöscht"

        testCase "API-Adapter: Rückgängig gelingt nur in BB" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = capturedLinked accounts
            let (EntryId id) = entryId
            Expect.equal
                (Server.Api.discardCapturedBookingWith (romanAt now) id |> Async.RunSynchronously)
                (Ok ())
                "verworfen"
            Expect.equal (eventsOf entryId |> List.last).Event.Body (EntryDiscardedInBb { YnabTransactionId = None }) "ohne YNAB-Id"

        // Einen ganzen Übertrag verwirft BB ohne Ziel seit ledger-n2c7d samt Gegenbuchung (LedgerTransferPairWithoutYnabTests);
        // eine Übertragszeile im Split seit ledger-s2f8v samt Gegenbuchung (LedgerSplitTransferWithoutYnabTests). Hier hat
        // YNAB die Aufteilung angelegt, BB kennt die Gegenbuchung der Zeile nicht: Rückgängig lehnt weiter ab.
        testCase "ohne YNAB-Ziel lehnt Rückgängig eine Aufteilung mit Übertragszeile ohne bekannte Gegenbuchung ab" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let split = captured accounts
            appendAndApply [
                { EntryId = split; OccurredAt = now; Actor = YnabMirror
                  Body =
                    EntryCategorizationChangeObservedInYnab {
                        OldCategory = Some food; NewCategory = None; OldSplits = []
                        NewSplits = [
                            { Target = ToCategory (food.CategoryId, food.CategoryName); Amount = eur -4.60m; Memo = None }
                            { Target = ToTransfer (accounts.Tagesgeld, "Tagesgeld ING"); Amount = eur -4m; Memo = None } ] } }
            ]
            |> Async.RunSynchronously
            expectRefused "BB kennt die Gegenbuchung dieser Übertragszeile nicht." "Übertragszeile im Split" split

        testCase "ohne YNAB-Ziel bleiben abgeglichen, schon gelöscht und wartend gesperrt" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let reconciled = capturedLinked accounts
            reconcile reconciled
            expectRefused discardReconciledText "abgeglichen" reconciled
            let deleted = capturedLinked accounts
            appendAndApply [ { EntryId = deleted; OccurredAt = now; Actor = YnabMirror; Body = EntryDeletionObservedInYnab } ]
            |> Async.RunSynchronously
            expectRefused (removedRefusalText RemovedDeleted) "schon gelöscht" deleted
            expectRefused possibleDuplicateLockedText "wartend" (seedHeld accounts.Bar)
    ]

// ============================================
// Rückgängig unter der Schreib-Sperre (ADR 0055 Punkt 6, ledger-vfr4h)
// ============================================

[<Tests>]
let discardWriteGuardTests =
    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), dazu die prozessweite Schreib-Sperre: jeder Fall hält
    // die Sperre fest.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Buchung erfassen: Rückgängig, Schreib-Sperre" [
        testCase "Rückgängig während die Schreib-Sperre gehalten ist schreibt EntryDiscardedInBb erst nach der Freigabe" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let entryId = captured accounts
            let before = eventsOf entryId |> List.map (fun r -> r.EventType)
            let result =
                LedgerWriteGuardProbe.commandWaitsForWriteGuard
                    (fun () ->
                        Expect.equal (eventsOf entryId |> List.map (fun r -> r.EventType)) before "noch kein Ereignis während der Sperre")
                    (discardCapturedBooking (romanAt now) loadEntryOrigin entryId)
            Expect.equal result (Ok ()) "verworfen"
            Expect.equal
                (eventsOf entryId |> List.map (fun r -> r.EventType))
                (before @ [ "EntryDiscardedInBb" ])
                "ein Ereignis nach der Freigabe"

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
      OpenQuestion = None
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

        // ledger-fb961: gespeist aus Kontenliste und Sicht „Übertragsziele“ statt aus der YNAB-Kontenliste.
        // ledger-zhcmq: dahinter alle offenen BB-eigenen Konten nach Name, im und außerhalb des Budgets.
        testCase "wählbar sind die gespiegelten der Sicht, dahinter die offenen BB-eigenen nach Name, ohne Import-Konto" <| fun () ->
            let y () = Some (YnabAccountId (Guid.NewGuid()))
            let view id name ynab closed onBudget : LedgerAccountView =
                { Id = id; Name = name; Kind = LedgerBankAccount; OnBudget = onBudget; YnabAccountId = ynab; Closed = closed }
            let closedId, trackId, ownId, depotId, ownClosedId, ownImportId =
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            // Die BB-eigenen stehen absichtlich gegen die Namensfolge in der Eingabe (Eigen vor Depot): erst das Sortieren
            // in `bookingAccounts` bringt Depot nach vorn.
            let accounts =
                [ view ownId "Eigen" None false true
                  view bar "Bar" (y ()) false true
                  view imp "Giro" (y ()) false true
                  view trackId "Sparkonto" (y ()) false false
                  view closedId "Alt" (y ()) true true
                  view depotId "Depot" None false false
                  view ownClosedId "Altes Sparbuch" None true true ]
            // Die Sicht kennt das geschlossene Konto hier nur, um zu zeigen, dass die Kontenliste es trotzdem ausschließt.
            let targets : TransferTargetView list =
                [ for id, name in [ bar, "Bar"; imp, "Giro"; closedId, "Alt"; ownId, "Eigen" ] ->
                    { AccountId = LedgerAccountId id; Name = name; Balance = eur 0m; YnabAccountId = None } ]
            Expect.equal
                (bookingAccounts accounts targets (Some imp) |> List.map (fun a -> a.Name))
                [ "Bar"; "Depot"; "Eigen" ]
                "Bar, dahinter die BB-eigenen nach Name"
            // Auch ein BB-eigenes Import-Konto bleibt draußen.
            let withOwnImport = accounts @ [ view ownImportId "Import" None false true ]
            Expect.equal
                (bookingAccounts withOwnImport targets (Some ownImportId) |> List.map (fun a -> a.Name))
                [ "Bar"; "Giro"; "Depot"; "Eigen" ]
                "ohne das Import-Konto"

        testCase "die Zuletzt-Chips: je Konto neueste zuerst, ohne Doppelte" <| fun () ->
            let newestFirst =
                [ entryWith bar "Bäckerei Lange" -8.60m (Some food)
                  entryWith bar "bäckerei lange " -8.60m (Some food)
                  { entryWith bar "Tankstelle" -60m None with Removal = Some DeletionObservedInYnab }
                  entryWith bar "Tankstelle" -60m None
                  entryWith bar "Kiosk" -2m None
                  entryWith tag "Wochenmarkt" -23m None ]
            let captured = [ entryWith tag "Wochenmarkt" -23m None ]
            let defaults = Ledger.QueryHandlers.bookingDefaultsOf today (Some imp) (Some tag) captured newestFirst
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
            // ADR 0118, ledger-fb961: der Chip trägt die Kassenbuch-Konto-Id, auch für ein BB-eigenes Ziel ohne YNAB-Id.
            let targetLedger = Shared.Domain.LedgerAccountId (Guid.NewGuid())
            let transfer =
                { entryWith bar "Transfer : Depot" -100m None with
                    TransferAccountId = Some targetLedger
                    PayeeBeforeTransfer = Some "Sparen" }
            let defaults = Ledger.QueryHandlers.bookingDefaultsOf today None None [] [ transfer ]
            Expect.equal
                (defaults.Recent |> List.map (fun t -> t.Payee, t.Target))
                [ "Sparen", Some (BookAsTransfer targetLedger) ]
                "Zielkonto als Kassenbuch-Konto"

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
    addCashExpense actor now entryId input |> Async.RunSynchronously |> ignore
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
            Expect.equal (Ledger.QueryHandlers.bookingTemplateOf entry |> Option.map (fun t -> t.Memo)) (Some None) "kein Memo"
            let withMemo = { entryWith bar "Kiosk" -2m None with Memo = Some "Zeitung" }
            Expect.equal (Ledger.QueryHandlers.bookingTemplateOf withMemo |> Option.map (fun t -> t.Memo)) (Some (Some "Zeitung")) "Memo"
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
                seedCash romanInBb accounts.Tagesgeld today $"Tag {i}" -(decimal i) |> ignore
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
          Amount = None
          Enabled = true
          CreatedAt = now
          UpdatedAt = now }
    let ruleCategory = YnabCategoryId (Guid.NewGuid())
    let categoryFor last rules payee =
        Ledger.QueryHandlers.getBookingCategoryForPayeeWith (fun _ -> async.Return last) (fun () -> async.Return { Server.RulesEngine.RuleSet.Rules = rules; Precedences = [] }) payee
        |> Async.RunSynchronously
    let (YnabCategoryId foodId) = food.CategoryId
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Buchung erfassen: Kategorie zum Payee (ledger-at63w)" [
        testCase "die letzte Kategorie dieses Payees geht vor der Regel" <| fun () ->
            Expect.equal (categoryFor (Some foodId) [ rule "Bäcker" ruleCategory ] "Bäckerei Lange") (Some food.CategoryId) "letzte Kategorie"

        testCase "ohne Kategorie in der Historie gilt die passende Regel" <| fun () ->
            Expect.equal (categoryFor None [ rule "Bäcker" ruleCategory ] "Bäckerei Lange") (Some ruleCategory) "Regel"

        testCase "ohne Historie und ohne passende Regel bleibt die Kategorie leer" <| fun () ->
            Expect.isNone (categoryFor None [ rule "Tankstelle" ruleCategory ] "Bäckerei Lange") "leer"

        testCase "eine abgeschaltete Regel zählt nicht" <| fun () ->
            Expect.isNone (categoryFor None [ { rule "Bäcker" ruleCategory with Enabled = false } ] "Bäckerei Lange") "leer"

        // categorization-a008q (ADR 0128): beim Erfassen steht noch kein Betrag fest, und BB rät bei einem Konflikt nicht.
        testCase "eine Regel mit Betrag zählt beim Erfassen nicht, zwei Regeln mit verschiedenen Kategorien geben keine" <| fun () ->
            let withAmount = { rule "Bäcker" ruleCategory with Amount = Some { Amount = 8.99m; Currency = "EUR" } }
            Expect.isNone (categoryFor None [ withAmount ] "Bäckerei Lange") "nur mit Betrag"
            let other = YnabCategoryId (Guid.NewGuid())
            Expect.equal (categoryFor None [ withAmount; rule "Lange" other ] "Bäckerei Lange") (Some other) "die ohne Betrag"
            Expect.isNone (categoryFor None [ rule "Bäcker" ruleCategory; rule "Lange" other ] "Bäckerei Lange") "Konflikt"

        testCase "die letzte Kategorie ist die der jüngsten Buchung dieses Payees" <| fun () ->
            setup ()
            let accounts = freshAccounts ()
            let payee = $"Payee-at63w-{Guid.NewGuid():N}"
            let other : CategoryRef = { CategoryId = YnabCategoryId (Guid.NewGuid()); CategoryName = "Alt" }
            let add (date: DateTime) (category: CategoryRef) =
                let input : CashExpenseInput =
                    { AccountId = accounts.Bar; Date = date; Amount = eur -1m; Payee = Some payee; Memo = None; Category = Some category }
                addCashExpense romanInBb now (newEntryId ()) input |> Async.RunSynchronously |> ignore
            add (today.AddDays -1.0) food
            add (today.AddDays -10.0) other
            Expect.equal (loadLastPayeeCategory (payee.ToUpperInvariant()) |> Async.RunSynchronously) (Some foodId) "jüngste"
    ]
