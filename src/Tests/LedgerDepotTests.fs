module Tests.LedgerDepotTests

// Depot einrichten und Papiere einordnen (ledger-zjh7n, ADR 0117 Punkt 2, Nachträge 2026-12-19 und 2026-12-20):
// die reinen Entscheidungen in `Ledger.Depot`, die Prüfung an der Grenze in `Server.Validation` und die Befehle in
// `Ledger.CommandHandlers` gegen die geteilte In-Memory-DB. Alle ISINs, Depotnummern und Namen sind erfunden.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Depot

// Erfundene ISINs mit gültiger Prüfziffer und dem Länderkürzel XX.
let private isinA = "XX0000000010"
let private isinB = "XX0000000028"

let private account (name: string) (axis: BudgetAxis) (closed: bool) : LedgerAccount =
    { Id = newLedgerAccountId (); Name = name; Kind = BankAccount; BudgetAxis = axis; Link = BbOwned; Closed = closed }

let private depotOf (catchAll: LedgerAccountId) : Depot =
    { Id = DepotId (Guid.NewGuid()); Bank = IngBank; DepotNumber = "123456"; Name = "Depot erfunden"; CatchAllAccountId = catchAll }

let private assignment (isin: string) (accountId: LedgerAccountId) (status: SecurityStatus) : SecurityAssignment =
    { Isin = isin; AccountId = accountId; SecurityName = $"Papier {isin}"; Status = status }

let private errorsOf (result: Result<'a, string list>) : string list =
    match result with
    | Ok _ -> []
    | Error errors -> errors

// ============================================
// Reine Entscheidungen
// ============================================

[<Tests>]
let setUpDepotTests =
    let request = { Bank = IngBank; DepotNumber = " 12 34 56 "; Name = " Direkt-Depot erfunden " }
    let depotId = DepotId (Guid.NewGuid())
    let catchAllId = newLedgerAccountId ()
    testList "Depot einrichten (rein)" [
        test "legt Depot und genau ein Auffangkonto an: BB-eigenes Wertpapierkonto außerhalb des Budgets mit dem Namen des Depots" {
            match setUpDepot [] [] depotId catchAllId request with
            | Error errors -> failtest $"abgelehnt: {errors}"
            | Ok (depot, catchAll) ->
                Expect.equal
                    catchAll
                    { Id = catchAllId; Name = "Direkt-Depot erfunden"; Kind = SecuritiesAccount; BudgetAxis = OutsideBudget; Link = BbOwned; Closed = false }
                    "Auffangkonto"
                Expect.equal depot.CatchAllAccountId catchAll.Id "das Depot zeigt auf sein Auffangkonto"
                Expect.equal depot.DepotNumber "123456" "Depotnummer ohne Leerzeichen"
                Expect.equal depot.Name "Direkt-Depot erfunden" "Name des Depots ohne Rand"
                Expect.equal depot.Bank IngBank "Bank"
        }
        test "dieselbe Depotnummer derselben Bank ein zweites Mal wird abgelehnt, auch mit anderen Leerzeichen" {
            let existing = { depotOf (newLedgerAccountId ()) with DepotNumber = "123456" }
            Expect.equal (errorsOf (setUpDepot [ existing ] [] depotId catchAllId request)) [ depotAlreadySetUpText ] "doppelt"
            let other = { existing with DepotNumber = "654321" }
            Expect.isOk (setUpDepot [ other ] [] depotId catchAllId request) "eine andere Depotnummer geht"
        }
        test "ein vergebener Kontoname wird abgelehnt, ohne Rücksicht auf Schreibweise und auch bei einem geschlossenen Konto, mit der doppelten Depotnummer gesammelt" {
            let taken = account "direkt-depot ERFUNDEN" InBudget true
            let existing = { depotOf (newLedgerAccountId ()) with DepotNumber = "123456" }
            Expect.equal
                (errorsOf (setUpDepot [ existing ] [ taken ] depotId catchAllId request))
                [ depotAlreadySetUpText; accountNameTakenText ]
                "beide Fehler"
        }
    ]

[<Tests>]
let assignUnknownSecuritiesTests =
    let catchAll = newLedgerAccountId ()
    let budgetAccount = newLedgerAccountId ()
    let state = { Depot = depotOf catchAll; Assignments = [ assignment isinA budgetAccount Classified ] }
    testList "Unbekannte Papiere aus dem Depotabruf (rein)" [
        test "ein unbekanntes Papier kommt ins Auffangkonto mit der Marke „neu“ und dem Namen aus dem Abruf" {
            Expect.equal
                (assignUnknownSecurities state [ { Isin = isinB; Name = "Fonds erfunden" } ])
                [ { Isin = isinB; AccountId = catchAll; SecurityName = "Fonds erfunden"; Status = Unclassified } ]
                "neu im Auffangkonto"
        }
        test "ein bekanntes Papier bleibt, wo es ist, ohne neue Zuordnung" {
            Expect.isEmpty (assignUnknownSecurities state [ { Isin = isinA; Name = "anderer Name" } ]) "keine Zuordnung"
        }
        // Invariante: eine ISIN gehört genau einem Konto, auch wenn der Abruf sie zweimal nennt.
        test "eine ISIN, die im Abruf zweimal steht, bekommt genau eine Zuordnung" {
            let added = assignUnknownSecurities state [ { Isin = isinB; Name = "Fonds" }; { Isin = isinB; Name = "Fonds" } ]
            Expect.equal (added |> List.map (fun a -> a.Isin)) [ isinB ] "eine Zuordnung"
        }
    ]

[<Tests>]
let classifySecurityTests =
    let catchAll = newLedgerAccountId ()
    let classifiedBudget = newLedgerAccountId ()
    let newAccountId = newLedgerAccountId ()
    let fresh = assignment isinB catchAll Unclassified
    let state = { Depot = depotOf catchAll; Assignments = [ assignment isinA classifiedBudget Classified; fresh ] }
    let accounts = [ account "Giro erfunden" InBudget false ]
    testList "Papier einordnen (rein)" [
        test "„Vermögen“ nimmt nur die Marke weg, das Papier bleibt im Auffangkonto, kein Konto entsteht" {
            Expect.equal
                (classifySecurity state accounts newAccountId isinB KeepAsWealth)
                (Ok { Assignment = { fresh with Status = Classified }; OpenedAccount = None })
                "Vermögen"
        }
        test "„Neues Konto“ legt ein BB-eigenes Wertpapierkonto im Budget an, ordnet ihm das Papier zu und nimmt die Marke weg" {
            Expect.equal
                (classifySecurity state accounts newAccountId isinB (OpenBudgetAccount " Geldmarkt erfunden "))
                (Ok
                    { Assignment = { fresh with AccountId = newAccountId; Status = Classified }
                      OpenedAccount =
                        Some { Id = newAccountId; Name = "Geldmarkt erfunden"; Kind = SecuritiesAccount; BudgetAxis = InBudget; Link = BbOwned; Closed = false } })
                "neues Budget-Konto"
        }
        test "ein im Depot unbekanntes Papier wird abgelehnt" {
            Expect.equal (errorsOf (classifySecurity state accounts newAccountId "XX0000000036" KeepAsWealth)) [ securityUnknownText ] "unbekannt"
        }
        // Invariante: eine eingeordnete ISIN wechselt das Konto nicht (kein Umhängen); ein Budget-Konto hält genau eine ISIN.
        test "ein schon eingeordnetes Papier wird abgelehnt, für „Vermögen“ wie für „Neues Konto“" {
            Expect.equal (errorsOf (classifySecurity state accounts newAccountId isinA KeepAsWealth)) [ securityAlreadyClassifiedText ] "Vermögen"
            Expect.equal
                (errorsOf (classifySecurity state accounts newAccountId isinA (OpenBudgetAccount "Zweites Konto")))
                [ securityAlreadyClassifiedText ]
                "Neues Konto"
        }
        test "ein vergebener Name des neuen Kontos wird abgelehnt, gesammelt mit einem unbekannten Papier" {
            Expect.equal
                (errorsOf (classifySecurity state accounts newAccountId isinB (OpenBudgetAccount "GIRO erfunden")))
                [ accountNameTakenText ]
                "vergeben"
            Expect.equal
                (errorsOf (classifySecurity state accounts newAccountId "XX0000000036" (OpenBudgetAccount "Giro erfunden")))
                [ securityUnknownText; accountNameTakenText ]
                "gesammelt"
        }
    ]

// ============================================
// Prüfung an der Grenze
// ============================================

[<Tests>]
let validationTests =
    let depotId = DepotId (Guid.NewGuid())
    testList "Depot und Papier: Prüfung an der Grenze" [
        test "„Depot einrichten“ ohne Depotnummer und ohne Name meldet beide Fehler" {
            Expect.equal
                (errorsOf (Server.Validation.validateDepotSetUp { Bank = IngBank; DepotNumber = " "; Name = "" }))
                [ Server.Validation.depotNumberMissingText; Server.Validation.depotNameMissingText ]
                "beide"
            Expect.isOk (Server.Validation.validateDepotSetUp { Bank = IngBank; DepotNumber = "1"; Name = "D" }) "gültig"
        }
        test "„Papier einordnen“ mit ungültiger ISIN und leerem Namen meldet beide Fehler" {
            Expect.equal
                (errorsOf (Server.Validation.validateSecurityClassification { DepotId = depotId; Isin = "XX0000000011"; Choice = OpenBudgetAccount "  " }))
                [ Server.Validation.isinInvalidText; Server.Validation.securityAccountNameMissingText ]
                "beide"
        }
        test "„Papier einordnen“ nimmt die ISIN ohne Rand, „Vermögen“ braucht keinen Namen" {
            Expect.equal
                (Server.Validation.validateSecurityClassification { DepotId = depotId; Isin = $" {isinA} "; Choice = KeepAsWealth })
                (Ok { DepotId = depotId; Isin = isinA; Choice = KeepAsWealth })
                "gültig"
        }
        test "„Papier einordnen“ nimmt eine kleingeschriebene gültige ISIN an und trägt sie in Großbuchstaben weiter" {
            Expect.equal
                (Server.Validation.validateSecurityClassification { DepotId = depotId; Isin = isinA.ToLowerInvariant(); Choice = KeepAsWealth })
                (Ok { DepotId = depotId; Isin = isinA; Choice = KeepAsWealth })
                "klein geschrieben"
        }
    ]

// ============================================
// Befehle gegen die In-Memory-DB
// ============================================

[<Tests>]
let commandTests =
    let testCase name body =
        testCase name (fun () ->
            Ledger.Persistence.initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())

    let run (work: Async<'a>) = Async.RunSynchronously work
    let accountById (id: LedgerAccountId) =
        Ledger.Persistence.loadAccounts () |> run |> List.tryFind (fun a -> a.Id = id)
    let setUp (prefix: string) =
        match Ledger.CommandHandlers.setUpDepot { Bank = IngBank; DepotNumber = $"{Guid.NewGuid():N}"; Name = $"{prefix} Depot" } |> run with
        | Ok depot -> depot
        | Error errors -> failtest $"Depot nicht eingerichtet: {errors}"
    /// Ein Depotbestand mit diesen Papieren (ohne Wert, also ohne Bankstand und Bewertung); liefert die neuen Zuordnungen.
    let receive (depotId: DepotId) (received: ReceivedSecurity list) =
        Ledger.CommandHandlers.recordDepotHoldings (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin") {
            DepotId = depotId
            ObservedAt = DateTime(2026, 12, 18, 8, 0, 0, DateTimeKind.Utc)
            StatementTime = None
            Total = None
            Positions =
                [ for r in received ->
                    { Isin = r.Isin; Wkn = None; Name = r.Name; Quantity = 1m; Price = None; PriceTime = None; Value = None; CostPrice = None } ]
        }
        |> run
        |> Result.map (fun recorded -> recorded.NewSecurities)

    // „Papier einordnen“ je Ablehnungsregel: ein frisches Depot mit isinA eingeordnet („Vermögen“) und isinB mit der
    // Marke „neu“; jeder Fall prüft die Meldung und dass Zuordnungen und Konten des Depots unverändert bleiben.
    let rejectionCases : (string * (string -> DepotId -> SecurityClassificationRequest) * string list) list = [
        "ein im Depot unbekanntes Papier wird abgelehnt",
        (fun _ depotId -> { DepotId = depotId; Isin = "XX0000000036"; Choice = KeepAsWealth }),
        [ securityUnknownText ]
        "ein schon eingeordnetes Papier wird abgelehnt",
        (fun prefix depotId -> { DepotId = depotId; Isin = isinA; Choice = OpenBudgetAccount $"{prefix} Neu" }),
        [ securityAlreadyClassifiedText ]
        "„Neues Konto“ ohne Namen wird abgelehnt",
        (fun _ depotId -> { DepotId = depotId; Isin = isinB; Choice = OpenBudgetAccount " " }),
        [ Server.Validation.securityAccountNameMissingText ]
        "„Neues Konto“ mit einem vergebenen Namen (dem des Auffangkontos) wird abgelehnt",
        (fun prefix depotId -> { DepotId = depotId; Isin = isinB; Choice = OpenBudgetAccount $"{prefix} Depot" }),
        [ accountNameTakenText ]
        "ein unbekanntes Depot wird abgelehnt",
        (fun _ _ -> { DepotId = DepotId (Guid.NewGuid()); Isin = isinB; Choice = KeepAsWealth }),
        [ depotUnknownText ]
    ]
    let rejectionTests =
        rejectionCases
        |> List.map (fun (name, request, expected) ->
            testCase $"„Papier einordnen“: {name}, der Zustand bleibt unverändert" <| fun () ->
                let prefix = $"zjh7n-{Guid.NewGuid()}"
                let depot = setUp prefix
                receive depot.Id [ { Isin = isinA; Name = "A" }; { Isin = isinB; Name = "B" } ] |> ignore
                Ledger.CommandHandlers.classifySecurity { DepotId = depot.Id; Isin = isinA; Choice = KeepAsWealth } |> run |> ignore
                let accountsOfCase () =
                    Ledger.Persistence.loadAccounts () |> run |> List.filter (fun a -> a.Name.StartsWith prefix)
                let stateBefore = Ledger.Persistence.loadDepotState depot.Id |> run
                let accountsBefore = accountsOfCase ()
                Expect.equal (Ledger.CommandHandlers.classifySecurity (request prefix depot.Id) |> run) (Error expected) "Meldung"
                Expect.equal (Ledger.Persistence.loadDepotState depot.Id |> run) stateBefore "Zuordnungen unverändert"
                Expect.equal (accountsOfCase ()) accountsBefore "Konten unverändert")

    // ledger-zjh7n. Geteilt: die In-Memory-DB (Kassenbuch, Depots); Namen und Depotnummern je Fall eindeutig.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Depot und Papier: Befehle" [
        testCase "„Depot einrichten“ speichert Depot und Auffangkonto außerhalb des Budgets ohne Buchung, ein zweites Mal wird abgelehnt" <| fun () ->
            let prefix = $"zjh7n-{Guid.NewGuid()}"
            let number = $"{Guid.NewGuid():N}"
            let request = { Bank = IngBank; DepotNumber = number; Name = $"{prefix} Depot" }
            let depot =
                match Ledger.CommandHandlers.setUpDepot request |> run with
                | Ok depot -> depot
                | Error errors -> failtest $"abgelehnt: {errors}"
            Expect.equal
                (accountById depot.CatchAllAccountId)
                (Some { Id = depot.CatchAllAccountId; Name = $"{prefix} Depot"; Kind = SecuritiesAccount; BudgetAxis = OutsideBudget; Link = BbOwned; Closed = false })
                "Auffangkonto gespeichert"
            Expect.equal
                (Ledger.Persistence.loadDepotState depot.Id |> run)
                (Some { Depot = depot; Assignments = [] })
                "Depot gespeichert"
            Expect.isEmpty (Ledger.Persistence.loadEntriesForAccount depot.CatchAllAccountId |> run) "keine Buchung"
            Expect.equal
                (Ledger.CommandHandlers.setUpDepot { request with Name = $"{prefix} anderer Name" } |> run)
                (Error [ depotAlreadySetUpText ])
                "dieselbe Depotnummer derselben Bank"

        testCase "„Depot einrichten“ ruft die Prüfung an der Grenze auf" <| fun () ->
            Expect.equal
                (Ledger.CommandHandlers.setUpDepot { Bank = IngBank; DepotNumber = ""; Name = " " } |> run)
                (Error [ Server.Validation.depotNumberMissingText; Server.Validation.depotNameMissingText ])
                "beide Fehler"

        testCase "ein Papier aus dem Abruf landet im Auffangkonto mit Marke „neu“, ein bekanntes bleibt beim zweiten Abruf, wo es ist" <| fun () ->
            let depot = setUp $"zjh7n-{Guid.NewGuid()}"
            let received = [ { Isin = isinA; Name = "Fonds erfunden" } ]
            Expect.equal
                (receive depot.Id received)
                (Ok [ { Isin = isinA; AccountId = depot.CatchAllAccountId; SecurityName = "Fonds erfunden"; Status = Unclassified } ])
                "neu"
            Ledger.CommandHandlers.classifySecurity { DepotId = depot.Id; Isin = isinA; Choice = KeepAsWealth } |> run |> ignore
            Expect.equal (receive depot.Id received) (Ok []) "bekannt"
            Expect.equal
                (Ledger.Persistence.loadDepotState depot.Id |> run |> Option.map (fun s -> s.Assignments))
                (Some [ { Isin = isinA; AccountId = depot.CatchAllAccountId; SecurityName = "Fonds erfunden"; Status = Classified } ])
                "bleibt eingeordnet im Auffangkonto"
            Expect.equal
                (receive (DepotId (Guid.NewGuid())) received)
                (Error depotUnknownText)
                "unbekanntes Depot"

        testCase "„Neues Konto“ legt ein Budget-Konto ohne Buchung an, das in der Sicht Übertragsziele steht; das Auffangkonto steht dort nicht" <| fun () ->
            let prefix = $"zjh7n-{Guid.NewGuid()}"
            let depot = setUp prefix
            receive depot.Id [ { Isin = isinB; Name = "Geldmarkt erfunden" } ] |> ignore
            let outcome =
                match Ledger.CommandHandlers.classifySecurity { DepotId = depot.Id; Isin = isinB; Choice = OpenBudgetAccount $"{prefix} Geldmarkt" } |> run with
                | Ok outcome -> outcome
                | Error errors -> failtest $"abgelehnt: {errors}"
            let opened =
                match outcome.OpenedAccount with
                | Some opened -> opened
                | None -> failtest "kein Konto angelegt"
            Expect.equal
                (accountById opened.Id)
                (Some { Id = opened.Id; Name = $"{prefix} Geldmarkt"; Kind = SecuritiesAccount; BudgetAxis = InBudget; Link = BbOwned; Closed = false })
                "Budget-Konto gespeichert"
            Expect.equal
                (Ledger.Persistence.loadDepotState depot.Id |> run |> Option.map (fun s -> s.Assignments))
                (Some [ { Isin = isinB; AccountId = opened.Id; SecurityName = "Geldmarkt erfunden"; Status = Classified } ])
                "zugeordnet, ohne Marke"
            Expect.isEmpty (Ledger.Persistence.loadEntriesForAccount opened.Id |> run) "keine Buchung"
            let targets = Ledger.QueryHandlers.getTransferTargets () |> run |> List.map (fun t -> t.AccountId)
            Expect.contains targets opened.Id "Budget-Konto ist Übertragsziel"
            Expect.isFalse (List.contains depot.CatchAllAccountId targets) "Auffangkonto ist kein Übertragsziel"

        testCase "ein Übertrag auf das Auffangkonto oder von ihm bleibt abgelehnt" <| fun () ->
            let prefix = $"zjh7n-{Guid.NewGuid()}"
            let depot = setUp prefix
            // Keine Lockerung von `checkTransferTargetInLedger` (Nachtrag 2026-12-20): kein Übertrag über die Budget-Grenze.
            let giro = account $"{prefix} Giro" InBudget false
            Ledger.Persistence.saveAccount giro |> run
            let accounts = Ledger.Persistence.loadAccounts () |> run
            Expect.equal
                (Server.Validation.checkTransferTargetInLedger accounts giro.Id depot.CatchAllAccountId)
                (Error Server.Validation.transferTargetNotBudgetText)
                "Übertrag auf das Auffangkonto"
            Expect.equal
                (Server.Validation.checkTransferTargetInLedger accounts depot.CatchAllAccountId giro.Id)
                (Error Server.Validation.transferAccountNotBudgetText)
                "Übertrag vom Auffangkonto"

        testCase "„Papier einordnen“ nimmt die ISIN mit Rand an und ordnet das Papier ein" <| fun () ->
            let depot = setUp $"zjh7n-{Guid.NewGuid()}"
            receive depot.Id [ { Isin = isinA; Name = "Fonds erfunden" } ] |> ignore
            Expect.isOk
                (Ledger.CommandHandlers.classifySecurity { DepotId = depot.Id; Isin = $" {isinA} "; Choice = KeepAsWealth } |> run)
                "angenommen"
            Expect.equal
                (Ledger.Persistence.loadDepotState depot.Id |> run |> Option.map (fun s -> s.Assignments |> List.map (fun a -> a.Isin, a.Status)))
                (Some [ isinA, Classified ])
                "eingeordnet"

        // Verhindert: der Schreibweg der Einordnung überschrieb per Upsert Konto und Marke eines schon eingeordneten
        // Papiers stumm (Umhängen, verboten nach dem Nachtrag 2026-12-20 zu ADR 0117).
        testCase "eine Einordnung für ein schon eingeordnetes Papier scheitert auch direkt im Schreibweg, Zuordnung und Konten bleiben unverändert" <| fun () ->
            let prefix = $"zjh7n-{Guid.NewGuid()}"
            let depot = setUp prefix
            receive depot.Id [ { Isin = isinA; Name = "Fonds erfunden" } ] |> ignore
            Ledger.CommandHandlers.classifySecurity { DepotId = depot.Id; Isin = isinA; Choice = KeepAsWealth } |> run |> ignore
            let before = Ledger.Persistence.loadDepotState depot.Id |> run
            let moved = { Id = newLedgerAccountId (); Name = $"{prefix} Umgehängt"; Kind = SecuritiesAccount; BudgetAxis = InBudget; Link = BbOwned; Closed = false }
            let reassignment = { Isin = isinA; AccountId = moved.Id; SecurityName = "Fonds erfunden"; Status = Classified }
            Expect.throws
                (fun () -> Ledger.Persistence.saveSecurityClassification depot.Id (Some moved) reassignment |> run)
                "Umhängen im Schreibweg"
            Expect.equal (Ledger.Persistence.loadDepotState depot.Id |> run) before "Zuordnung unverändert"
            Expect.isNone (accountById moved.Id) "kein Konto angelegt"

        yield! rejectionTests
    ]
