module Tests.LedgerAccountSourceTests

// Kontenwahl aus dem Kassenbuch (ledger-a7k4t, ADR 0111 Punkt 4 und 11): Schattenvergleich der Konten und Log-Zeile
// (rein), das Festhalten des Vergleichs (eigene In-Memory-DB), der Spiegel-Lauf mit `transfer_payee_id` und
// Vergleich, die Kontenwahl am Endpoint und die Übertrags-Payees beim Push eines Splits (zählender Payee-Port).
// Alle Namen und Ids sind erfunden.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Dapper
open Shared.Domain
open Server.YnabObservations
open Ledger.Events
open Ledger.Domain
open Ledger.CommandHandlers

let private ynabId (n: int) = YnabAccountId (Guid.Parse(sprintf "0a7c4000-0000-7000-8000-%012d" n))

let private observed (account: YnabAccountId) (name: string) (closed: bool) : YnabAccountObservation =
    { AccountId = account; Name = name; Closed = closed; Deleted = false; TransferPayeeId = None }

let private mirrored (account: YnabAccountId) (name: string) (closed: bool) : LedgerAccount =
    { Id = LedgerAccountId (Guid.NewGuid()); Name = name; Kind = BankAccount; BudgetAxis = InBudget; Link = YnabMirrored account; Closed = closed }

let private guidOf (YnabAccountId g) = g

// ============================================
// Schattenvergleich (rein)
// ============================================

[<Tests>]
let comparisonTests =
    testList "Konten: Schattenvergleich" [
        testCase "je Fall einer Klasse genau eine Zeile, für gleiche Konten und ein BB-eigenes Konto keine" <| fun () ->
            let bb = [
                mirrored (ynabId 1) "Girokonto" false
                mirrored (ynabId 2) "Alter Name" false
                mirrored (ynabId 3) "Tagesgeld" false
                // In YNAB gelöscht gilt als geschlossen, wie im Spiegel: keine Zeile.
                mirrored (ynabId 4) "Depot" true
                mirrored (ynabId 5) "Nur in BB" false
                { mirrored (ynabId 9) "Sparschwein" false with Link = BbOwned }
            ]
            let ynab = [
                observed (ynabId 1) "Girokonto" false
                observed (ynabId 2) "Neuer Name" false
                observed (ynabId 3) "Tagesgeld" true
                { observed (ynabId 4) "Depot" false with Deleted = true }
                observed (ynabId 6) "Nur in YNAB" false
            ]
            Expect.equal
                (compareAccounts bb ynab)
                [ { Account = ynabId 2; Deviation = AccountNameDiffers; ValueInBb = Some "Alter Name"; ValueInYnab = Some "Neuer Name" }
                  { Account = ynabId 3; Deviation = AccountClosedDiffers; ValueInBb = Some "nein"; ValueInYnab = Some "ja" }
                  { Account = ynabId 6; Deviation = AccountMissingInBb; ValueInBb = None; ValueInYnab = None }
                  { Account = ynabId 5; Deviation = AccountMissingInYnab; ValueInBb = None; ValueInYnab = None } ]
                "vier Zeilen, je Klasse eine"

        testCase "eine andere Folge in YNABs Kontenliste ergibt keine Zeile" <| fun () ->
            let bb = [ mirrored (ynabId 1) "Girokonto" false; mirrored (ynabId 2) "Tagesgeld" false ]
            Expect.isEmpty
                (compareAccounts bb [ observed (ynabId 2) "Tagesgeld" false; observed (ynabId 1) "Girokonto" false ])
                "keine Klasse Reihenfolge für Konten"

        testCase "die Log-Zeile ordnet jede Zahl ihrer Klasse zu und nennt sonst nichts" <| fun () ->
            let rows cls n =
                List.init n (fun i -> { Account = ynabId (100 + i); Deviation = cls; ValueInBb = Some "Name erfunden"; ValueInYnab = None })
            let all =
                rows AccountMissingInBb 1 @ rows AccountMissingInYnab 2 @ rows AccountNameDiffers 3 @ rows AccountClosedDiffers 4
            Expect.equal
                (accountComparisonLogLine all)
                "Konten im Schatten: fehlt in BB 1, fehlt in YNAB 2, Name 3, geschlossen 4"
                "Zahl je Klasse"

        testCase "ein Lauf wird festgehalten ohne Vorlauf, bei anderer Menge und ohne Abweichung nach Abweichungen, bei gleicher Menge nicht" <| fun () ->
            let missing = { Account = ynabId 1; Deviation = AccountMissingInYnab; ValueInBb = None; ValueInYnab = None }
            let renamed = { Account = ynabId 2; Deviation = AccountNameDiffers; ValueInBb = Some "Alt"; ValueInYnab = Some "Neu" }
            let stored rows = Some (List.map storedAccountComparison rows)
            Expect.isTrue (accountComparisonsDifferFromLastRecorded None [ missing ]) "ohne Vorlauf"
            Expect.isFalse (accountComparisonsDifferFromLastRecorded (stored [ missing ]) [ missing ]) "gleiche Menge"
            Expect.isFalse (accountComparisonsDifferFromLastRecorded (stored [ missing; renamed ]) [ renamed; missing ]) "andere Reihenfolge"
            Expect.isTrue (accountComparisonsDifferFromLastRecorded (stored [ missing ]) [ missing; renamed ]) "andere Menge"
            Expect.isTrue (accountComparisonsDifferFromLastRecorded (stored [ missing ]) []) "ohne Abweichung danach"
    ]

// ============================================
// Festhalten (eigene In-Memory-DB)
// ============================================

[<CLIMutable>]
type private RunRow = { recorded_at: string; deviations: int64 }

[<CLIMutable>]
type private RecordedRow = { recorded_at: string; ynab_account_id: string; ``class``: string; bb_value: string; ynab_value: string }

[<CLIMutable>]
type private PayeeColumnRow = { name: string; transfer_payee_id: string }

[<Tests>]
let storageTests =
    testList "Konten: Festhalten des Vergleichs" [
        testCase "eine bestehende Kontentabelle bekommt die Spalten transfer_payee_id und ynab_position, zweimal angelegt ohne Fehler und ohne Verlust" <| fun () ->
            let anchor, _ = BudgetEventsFixture.isolatedDb ()
            use _anchor = anchor
            anchor.Execute(
                """CREATE TABLE ledger_accounts (id TEXT PRIMARY KEY, name TEXT NOT NULL, kind TEXT NOT NULL,
                       link_kind TEXT NOT NULL, ynab_account_id TEXT, closed INTEGER NOT NULL DEFAULT 0);
                   INSERT INTO ledger_accounts (id, name, kind, link_kind, ynab_account_id, closed)
                   VALUES ('konto-alt', 'Konto erfunden', 'BankAccount', 'YnabMirrored', 'ynab-erfunden', 0)""")
            |> ignore

            Ledger.Persistence.createLedgerSchemaOn anchor
            Ledger.Persistence.createLedgerSchemaOn anchor

            Expect.equal
                (anchor.Query<PayeeColumnRow>("SELECT name, transfer_payee_id FROM ledger_accounts")
                 |> Seq.map (fun r -> r.name, r.transfer_payee_id)
                 |> List.ofSeq)
                [ "Konto erfunden", null ]
                "die Zeile bleibt, die Payee ist noch leer"
            Expect.equal
                (anchor.ExecuteScalar<int64>("SELECT COUNT(*) FROM ledger_accounts WHERE ynab_position IS NULL"))
                1L
                "die Spalte ynab_position ist da, noch ohne Stelle"

        testCase "gleiche Läufe hält der Vergleich einmal fest, eine geänderte Menge und ein Lauf ohne Abweichung danach wieder" <| fun () ->
            let anchor, _ = BudgetEventsFixture.isolatedDb ()
            use _anchor = anchor
            Ledger.Persistence.createLedgerSchemaOn anchor
            // Zweimal angelegt: wiederholbar.
            Ledger.Persistence.createLedgerSchemaOn anchor
            let missing = { Account = ynabId 1; Deviation = AccountMissingInYnab; ValueInBb = None; ValueInYnab = None }
            let renamed = { Account = ynabId 2; Deviation = AccountNameDiffers; ValueInBb = Some "Alt"; ValueInYnab = Some "Neu" }
            let hour n = DateTime(2026, 12, 6, n, 0, 0, DateTimeKind.Utc)
            let text n = (hour n).ToString("o", Globalization.CultureInfo.InvariantCulture)

            Ledger.Persistence.recordAccountComparisonsOn anchor (hour 1) [ missing ]
            Ledger.Persistence.recordAccountComparisonsOn anchor (hour 2) [ missing ]
            Ledger.Persistence.recordAccountComparisonsOn anchor (hour 3) [ renamed; missing ]
            Ledger.Persistence.recordAccountComparisonsOn anchor (hour 4) [ missing; renamed ]
            Ledger.Persistence.recordAccountComparisonsOn anchor (hour 5) []
            Ledger.Persistence.recordAccountComparisonsOn anchor (hour 6) []

            Expect.equal
                (anchor.Query<RunRow>("SELECT recorded_at, deviations FROM ledger_account_comparison_runs ORDER BY rowid")
                 |> Seq.map (fun r -> r.recorded_at, r.deviations)
                 |> List.ofSeq)
                [ text 1, 1L; text 3, 2L; text 5, 0L ]
                "ein Lauf je Änderung, auch der ohne Abweichung"
            Expect.equal
                (anchor.Query<RecordedRow>("SELECT recorded_at, ynab_account_id, class, bb_value, ynab_value FROM ledger_account_comparisons ORDER BY rowid")
                 |> Seq.map (fun r -> r.recorded_at, r.ynab_account_id, r.``class``, r.bb_value, r.ynab_value)
                 |> List.ofSeq)
                [ text 1, string (guidOf (ynabId 1)), "fehlt in YNAB", null, null
                  text 3, string (guidOf (ynabId 2)), "Name weicht ab", "Alt", "Neu"
                  text 3, string (guidOf (ynabId 1)), "fehlt in YNAB", null, null ]
                "die Zeilen nur der festgehaltenen Läufe"
    ]

// ============================================
// Spiegel-Lauf (geteilte In-Memory-DB)
// ============================================

let private at = DateTime(2026, 12, 6, 9, 0, 0, DateTimeKind.Utc)

/// Das Server-Log (stderr) während `work`.
let private serverLogOf (work: unit -> 'a) : 'a * string =
    let original = Console.Error
    use writer = new IO.StringWriter()
    Console.SetError writer
    try
        let result = work ()
        result, writer.ToString()
    finally
        Console.SetError original

let private fetchersWith (accounts: YnabAccountObservation list) (compare: DateTime -> YnabAccountObservation list -> Async<unit>) =
    { emptyMirrorFetchers with
        FetchAccounts = fun _ -> async.Return (Ok { Accounts = accounts; ServerKnowledge = 7L })
        CompareAccounts = compare }

let private runOk (fetchers: MirrorFetchers) =
    match runMirror at fetchers (YnabBudgetId $"budget-a7k4t-{Guid.NewGuid()}") |> Async.RunSynchronously with
    | Ok summary -> summary
    | Error err -> failtestf "Lauf sollte gelingen, war: %s" err

let private noCompare = fun (_: DateTime) (_: YnabAccountObservation list) -> async { return () }

[<CLIMutable>]
type private AccountStateRow = { id: string; name: string; closed: int64; transfer_payee_id: string }

let private accountRowsOf (accounts: YnabAccountId list) =
    use conn = global.Persistence.getConnection ()
    conn.Query<AccountStateRow>(
        "SELECT id, name, closed, transfer_payee_id FROM ledger_accounts WHERE ynab_account_id IN @ids ORDER BY name",
        {| ids = accounts |> List.map (guidOf >> string) |})
    |> List.ofSeq

/// Ein Port, der jeden Aufruf mitschreibt; `load` liefert BBs Konten zur Zeit des Vergleichs.
type private ShadowProbe(load: unit -> Async<LedgerAccount list>) =
    let calls = Collections.Generic.List<string>()
    let logs = Collections.Generic.List<string>()
    let recorded = Collections.Generic.List<AccountComparison list>()
    member _.Calls = List.ofSeq calls
    member _.Logs = List.ofSeq logs
    member _.Recorded = List.ofSeq recorded
    member _.Port: AccountShadowPort = {
        Load = fun () -> async { calls.Add "Load"; return! load () }
        Record = fun _ rows -> async { calls.Add "Record"; recorded.Add rows }
        Log = fun line -> logs.Add line
    }

[<CLIMutable>]
type private ComparisonRow = { ``class``: string; bb_value: string; ynab_value: string }

[<Tests>]
let mirrorTests =
    let testCase name body =
        testCase name (fun () ->
            Ledger.Persistence.initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())

    // ledger-a7k4t. Geteilt: die In-Memory-DB (Kassenbuch, Spiegel-Gedächtnis) und das Server-Log (`Console.SetError`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Konten im Spiegel-Lauf" [
        testCase "der Spiegel schreibt YNABs transfer_payee_id je Konto, ein zweiter Lauf ändert nichts" <| fun () ->
            let giro, tagesgeld = YnabAccountId (Guid.NewGuid()), YnabAccountId (Guid.NewGuid())
            let giroPayee, tagesgeldPayee = Guid.NewGuid(), Guid.NewGuid()
            let ynab = [
                { observed giro "Giro erfunden" false with TransferPayeeId = Some (string giroPayee) }
                { observed tagesgeld "Tagesgeld erfunden" false with TransferPayeeId = Some (string tagesgeldPayee) }
            ]

            runOk (fetchersWith ynab noCompare) |> ignore
            let first = accountRowsOf [ giro; tagesgeld ]
            runOk (fetchersWith ynab noCompare) |> ignore

            Expect.equal
                (first |> List.map (fun r -> r.name, r.transfer_payee_id))
                [ "Giro erfunden", string giroPayee; "Tagesgeld erfunden", string tagesgeldPayee ]
                "je Konto die Payee"
            Expect.equal (accountRowsOf [ giro; tagesgeld ]) first "der zweite Lauf ändert nichts"
            let known = loadKnownTransferPayees () |> Async.RunSynchronously
            Expect.equal
                (Map.tryFind giro known, Map.tryFind tagesgeld known)
                (Some (YnabPayeeId giroPayee), Some (YnabPayeeId tagesgeldPayee))
                "der Push liest dieselben Payees"

        testCase "der Spiegel schreibt die Stelle in YNABs Kontenliste und zieht sie bei geänderter Folge nach, ohne Vergleichszeile" <| fun () ->
            let x, y = YnabAccountId (Guid.NewGuid()), YnabAccountId (Guid.NewGuid())
            let live = (liveMirrorFetchers "token-erfunden" (YnabBudgetId "budget-erfunden")).CompareAccounts
            let positionsOf () =
                let positions = Ledger.Persistence.loadYnabPositions () |> Async.RunSynchronously
                let ledgerOf account = (Ledger.Persistence.findAccountByYnabAccountId account |> Async.RunSynchronously |> Option.get).Id
                Map.tryFind (ledgerOf x) positions, Map.tryFind (ledgerOf y) positions

            runOk (fetchersWith [ observed x "Konto X erfunden" false; observed y "Konto Y erfunden" false ] live) |> ignore
            let first = positionsOf ()
            runOk (fetchersWith [ observed y "Konto Y erfunden" false; observed x "Konto X erfunden" false ] live) |> ignore

            Expect.equal first (Some 0, Some 1) "Stelle nach dem ersten Lauf"
            Expect.equal (positionsOf ()) (Some 1, Some 0) "nachgezogen"
            use conn = global.Persistence.getConnection ()
            let classes =
                conn.Query<ComparisonRow>(
                    "SELECT class, bb_value, ynab_value FROM ledger_account_comparisons WHERE ynab_account_id IN @ids",
                    {| ids = [ string (guidOf x); string (guidOf y) ] |})
                |> Seq.map (fun r -> r.``class``)
                |> List.ofSeq
            Expect.equal classes [ "fehlt in BB"; "fehlt in BB" ] "die geänderte Folge ergibt keine Zeile, nur der erste Lauf"

        testCase "wirft der Vergleich, läuft der Spiegel wie ohne ihn und das Log nennt nur den Typnamen" <| fun () ->
            let quiet, thrown = YnabAccountId (Guid.NewGuid()), YnabAccountId (Guid.NewGuid())
            let throwing = fun (_: DateTime) (_: YnabAccountObservation list) -> async { return raise (InvalidOperationException "Vergleich kaputt (simuliert)") }

            let withoutFailure = runOk (fetchersWith [ { observed quiet "Konto erfunden" false with TransferPayeeId = Some "p-1" } ] noCompare)
            let withFailure, log =
                serverLogOf (fun () -> runOk (fetchersWith [ { observed thrown "Konto erfunden" false with TransferPayeeId = Some "p-1" } ] throwing))

            Expect.equal withFailure withoutFailure "dasselbe Ergebnis des Laufs"
            Expect.equal
                (accountRowsOf [ thrown ] |> List.map (fun r -> r.name, r.transfer_payee_id))
                [ "Konto erfunden", "p-1" ]
                "das Konto ist gespiegelt"
            Expect.stringContains log "Konten: Schattenvergleich übersprungen (InvalidOperationException)" "nur der Typname"
            Expect.isFalse (log.Contains "simuliert") "nicht die Meldung"

        testCase "der Vergleich sieht BBs Stand vor dem Nachziehen, hält die Zeilen fest und schreibt genau die Log-Zeile" <| fun () ->
            let account = YnabAccountId (Guid.NewGuid())
            let ownAccounts () =
                async {
                    let! all = Ledger.Persistence.loadAccounts ()
                    return all |> List.filter (fun a -> a.Link = YnabMirrored account)
                }
            let first, second = ShadowProbe(ownAccounts), ShadowProbe(ownAccounts)
            let failing = ShadowProbe(fun () -> async { return raise (InvalidOperationException "nicht lesbar (simuliert)") })

            runOk (fetchersWith [ observed account "Vorher" false ] (compareAccountsInShadow first.Port)) |> ignore
            runOk (fetchersWith [ observed account "Nachher" true ] (compareAccountsInShadow second.Port)) |> ignore
            runOk (fetchersWith [ observed account "Nachher" true ] (compareAccountsInShadow failing.Port)) |> ignore

            Expect.equal first.Recorded [ [ { Account = account; Deviation = AccountMissingInBb; ValueInBb = None; ValueInYnab = None } ] ] "erst fehlt es in BB"
            Expect.equal first.Logs [ "Konten im Schatten: fehlt in BB 1, fehlt in YNAB 0, Name 0, geschlossen 0" ] "Log-Zeile des ersten Laufs"
            Expect.equal
                second.Recorded
                [ [ { Account = account; Deviation = AccountNameDiffers; ValueInBb = Some "Vorher"; ValueInYnab = Some "Nachher" }
                    { Account = account; Deviation = AccountClosedDiffers; ValueInBb = Some "nein"; ValueInYnab = Some "ja" } ] ]
                "dann Name und geschlossen gegen den Stand vor dem Lauf"
            Expect.equal second.Logs [ "Konten im Schatten: fehlt in BB 0, fehlt in YNAB 0, Name 1, geschlossen 1" ] "Log-Zeile des zweiten Laufs"
            Expect.equal failing.Calls [ "Load" ] "nach dem Wurf kein Festhalten"
            Expect.equal failing.Logs [ "Konten: Schattenvergleich übersprungen (InvalidOperationException)" ] "nur der Typname"

        // Belegt den Anschluss in `liveMirrorFetchers` (`compareAccountsInShadow liveAccountShadowPort`): mit einem No-op
        // dort bleibt die Tabelle ohne Zeilen zu diesem Konto und das Server-Log ohne Zeile. Gefunden hat er einen Fehler
        // im Live-Port: `Log = eprintfn "%s"` band den stderr-Writer beim Start, die Zeile ging am umgeleiteten
        // Server-Log vorbei; jetzt `fun line -> eprintfn "%s" line`.
        testCase "der Live-Anschluss hält die Abweichungen in ledger_account_comparisons fest und schreibt ins Server-Log" <| fun () ->
            let account = YnabAccountId (Guid.NewGuid())
            let live = (liveMirrorFetchers "token-erfunden" (YnabBudgetId "budget-erfunden")).CompareAccounts

            let _, log = serverLogOf (fun () -> runOk (fetchersWith [ observed account "Vorher" false ] live))
            runOk (fetchersWith [ observed account "Nachher" true ] live) |> ignore

            Expect.stringContains log "Konten im Schatten: fehlt in BB 1, fehlt in YNAB " "die Log-Zeile im Server-Log"
            use conn = global.Persistence.getConnection ()
            let rows =
                conn.Query<ComparisonRow>(
                    "SELECT class, bb_value, ynab_value FROM ledger_account_comparisons WHERE ynab_account_id = @id",
                    {| id = string (guidOf account) |})
                |> Seq.map (fun r -> r.``class``, r.bb_value, r.ynab_value)
                |> Set.ofSeq
            Expect.equal
                rows
                (Set.ofList [ "fehlt in BB", null, null; "Name weicht ab", "Vorher", "Nachher"; "geschlossen weicht ab", "nein", "ja" ])
                "der Vergleich vor jedem Nachziehen steht in der Tabelle"

        testCase "ohne Payee im Aufruf bleibt die gespeicherte transfer_payee_id stehen" <| fun () ->
            let account = mirrored (YnabAccountId (Guid.NewGuid())) "Konto erfunden" false
            let ynab = match account.Link with YnabMirrored id -> id | BbOwned -> failwith "gespiegelt erwartet"
            Ledger.Persistence.saveMirroredAccount account (Some "payee-erfunden") None |> Async.RunSynchronously
            Ledger.Persistence.saveMirroredAccount { account with Name = "Neuer Name erfunden" } None None |> Async.RunSynchronously
            Expect.equal
                (accountRowsOf [ ynab ] |> List.map (fun r -> r.name, r.transfer_payee_id))
                [ "Neuer Name erfunden", "payee-erfunden" ]
                "Name nachgezogen, Payee bleibt"

        // Review ledger-a7k4t (B2): Ein Konto, das aus YNABs Kontenliste fiel, behielt seine alte Stelle, die inzwischen
        // ein anderes Konto trug; in der Kontenwahl stand es dann nach Name vor oder zwischen den Konten mit Stelle.
        testCase "ein Konto, das aus YNABs Kontenliste fällt, verliert seine Stelle und steht hinter den Konten mit Stelle" <| fun () ->
            let prefix = $"a7k4t-pos-{Guid.NewGuid()}"
            let a, b = YnabAccountId (Guid.NewGuid()), YnabAccountId (Guid.NewGuid())
            runOk (fetchersWith [ observed a $"{prefix} A" false; observed b $"{prefix} B" false ] noCompare) |> ignore
            runOk (fetchersWith [ observed b $"{prefix} B" false ] noCompare) |> ignore

            let positions = Ledger.Persistence.loadYnabPositions () |> Async.RunSynchronously
            let ledgerOf account = (Ledger.Persistence.findAccountByYnabAccountId account |> Async.RunSynchronously |> Option.get).Id
            Expect.equal (Map.tryFind (ledgerOf a) positions, Map.tryFind (ledgerOf b) positions) (None, Some 0) "A ohne Stelle, B vorn"
            let names =
                match Server.Api.ledgerApi.getBudgetAccounts () |> Async.RunSynchronously with
                | Ok accounts -> accounts |> List.filter (fun x -> x.Name.StartsWith prefix) |> List.map (fun x -> x.Name)
                | Error e -> failtest e
            Expect.equal names [ $"{prefix} B"; $"{prefix} A" ] "B vor A"
    ]

// ============================================
// Kontenwahl am Endpoint (geteilte In-Memory-DB)
// ============================================

[<Tests>]
let endpointTests =
    let testCase name body =
        testCase name (fun () ->
            Ledger.Persistence.initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())

    // ledger-a7k4t. Geteilt: die In-Memory-DB (Kassenbuch).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Kontenwahl aus ledger_accounts" [
        // Vorher holte `getBudgetAccounts` YNABs Kontenliste (ohne Token ein Fehler). Die Einstellungen der Testdatenbank
        // tragen weder Token noch Budget; einen YNAB-Port hat der Endpoint nicht mehr. Speist auch die ING-Kontenauswahl.
        // Iteration 2 (Verifier-FAIL): die Kontenwahl kam nach Name statt in der heutigen Folge von YNABs Kontenliste. Die
        // YNAB-Folge hier ist nicht alphabetisch (B vor A); ohne die Sortierung nach `ynab_position` wird der Test rot.
        testCase "die offenen gespiegelten Konten in der Folge von YNABs Kontenliste, ungespiegelte dahinter nach Name, mit Stand, ohne YNAB" <| fun () ->
            let prefix = $"a7k4t-{Guid.NewGuid()}"
            let bY, aY, closedY = YnabAccountId (Guid.NewGuid()), YnabAccountId (Guid.NewGuid()), YnabAccountId (Guid.NewGuid())
            runOk (fetchersWith [ observed bY $"{prefix} B" false; observed closedY $"{prefix} C" true; observed aY $"{prefix} A" false ] noCompare)
            |> ignore
            // Konten ohne Stelle (seit dem Bau noch nicht gespiegelt), absichtlich nicht nach Name angelegt.
            let g = mirrored (YnabAccountId (Guid.NewGuid())) $"{prefix} G" false
            let e = mirrored (YnabAccountId (Guid.NewGuid())) $"{prefix} E" false
            let own = { mirrored (YnabAccountId (Guid.NewGuid())) $"{prefix} D" false with Link = BbOwned }
            for account in [ g; e; own ] do
                Ledger.Persistence.saveAccount account |> Async.RunSynchronously
            let aLedger =
                Ledger.Persistence.findAccountByYnabAccountId aY |> Async.RunSynchronously |> Option.get
            Ledger.Persistence.appendAndApply [
                { EntryId = newEntryId (); OccurredAt = at; Actor = UserInBb
                  Body =
                    CashExpenseAdded {
                        AccountId = aLedger.Id; Date = at; Amount = { Amount = -8.60m; Currency = "EUR" }; Payee = Some "Laden erfunden"
                        Memo = None; Category = None; Cleared = Uncleared; Approved = true; ImportId = None } }
            ]
            |> Async.RunSynchronously

            let accounts =
                match Server.Api.ledgerApi.getBudgetAccounts () |> Async.RunSynchronously with
                | Ok accounts -> accounts |> List.filter (fun x -> x.Name.StartsWith prefix)
                | Error e -> failtest e
            let ynabOf (account: LedgerAccount) = match account.Link with YnabMirrored id -> id | BbOwned -> failwith "gespiegelt erwartet"
            let zero = { Amount = 0m; Currency = "EUR" }
            Expect.equal
                accounts
                [ { Id = bY; Name = $"{prefix} B"; Balance = zero; OnBudget = true; Closed = false }
                  { Id = aY; Name = $"{prefix} A"; Balance = { Amount = -8.60m; Currency = "EUR" }; OnBudget = true; Closed = false }
                  { Id = ynabOf e; Name = $"{prefix} E"; Balance = zero; OnBudget = true; Closed = false }
                  { Id = ynabOf g; Name = $"{prefix} G"; Balance = zero; OnBudget = true; Closed = false } ]
                "YNABs Folge ohne das geschlossene, dann die ohne Stelle nach Name, ohne das BB-eigene"
    ]

// ============================================
// Übertrags-Payees beim Push eines Splits (rein, zählender Payee-Port)
// ============================================

[<Tests>]
let transferPayeeTests =
    let target = ynabId 20
    let knownPayee = YnabPayeeId (Guid.Parse "0a7c4000-0000-7000-8000-0000000000e1")
    let fetchedPayee = YnabPayeeId (Guid.Parse "0a7c4000-0000-7000-8000-0000000000e2")
    let category = YnabCategoryId (Guid.Parse "0a7c4000-0000-7000-8000-0000000000c1")
    let splits : TransactionSplit list = [
        { Target = ToCategory (category, "Kategorie erfunden"); Amount = { Amount = -5m; Currency = "EUR" }; Memo = None }
        { Target = ToTransfer (target, "Konto erfunden"); Amount = { Amount = -7m; Currency = "EUR" }; Memo = None }
    ]
    let payeeIdsOf (body: string) =
        match Thoth.Json.Net.Decode.fromString
                (Thoth.Json.Net.Decode.at [ "transaction"; "subtransactions" ]
                    (Thoth.Json.Net.Decode.list (Thoth.Json.Net.Decode.object (fun get -> get.Optional.Field "payee_id" Thoth.Json.Net.Decode.string))))
                body with
        | Ok ids -> ids
        | Error e -> failtest e
    /// Ein Payee-Port, der seine Aufrufe zählt und `payees` als YNABs Payee-Liste liefert.
    let countingWith (payees: YnabPayee list) =
        let calls = ref 0
        let fetch () =
            async {
                calls.Value <- calls.Value + 1
                return Ok payees
            }
        calls, fetch
    /// Ein Payee-Port, der seine Aufrufe zählt und YNABs Übertrags-Payee des Ziels liefert.
    let counting () =
        countingWith [ { Id = fetchedPayee; Name = "Transfer : Konto erfunden"; TransferAccountId = Some target } ]
    let replacementPayeeIdOf (body: string) =
        match Thoth.Json.Net.Decode.fromString
                (Thoth.Json.Net.Decode.at [ "transaction" ] (Thoth.Json.Net.Decode.object (fun get -> get.Optional.Field "payee_id" Thoth.Json.Net.Decode.string)))
                body with
        | Ok id -> id
        | Error e -> failtest e
    let wholeTransfer : Server.YnabClient.SplitReplacement = {
        AccountId = ynabId 21; Date = DateTime(2026, 12, 1); Amount = { Amount = -12m; Currency = "EUR" }
        Payee = Some "Transfer : Konto erfunden"; Memo = None; FlagColor = None; Cleared = "cleared"; Approved = true
        ImportId = None; CategoryId = None; Splits = []; TransferAccountId = Some target }
    let bodyOf known fetch =
        match Server.YnabClient.splitBodyWith known fetch splits |> Async.RunSynchronously with
        | Ok body -> body
        | Error e -> failtest $"{e}"
    let (YnabPayeeId knownGuid), (YnabPayeeId fetchedGuid) = knownPayee, fetchedPayee
    // ledger-a7k4t
    testList "Übertrags-Payees beim Push" [
        testCase "mit der Payee aus ledger_accounts trägt der Body sie als payee_id, ohne YNABs Payee-Liste" <| fun () ->
            let calls, fetch = counting ()
            let body = bodyOf (Map.ofList [ target, knownPayee ]) fetch
            Expect.equal (payeeIdsOf body) [ None; Some (string knownGuid) ] "payee_id aus dem Kassenbuch"
            Expect.equal calls.Value 0 "kein Aufruf von getPayees"

        testCase "fehlt sie, läuft der Rückfall über YNABs Payee-Liste genau einmal" <| fun () ->
            let calls, fetch = counting ()
            let body = bodyOf Map.empty fetch
            Expect.equal (payeeIdsOf body) [ None; Some (string fetchedGuid) ] "payee_id aus YNAB"
            Expect.equal calls.Value 1 "ein Aufruf von getPayees"

        testCase "die Neuanlage eines ganzen Übertrags nimmt die Payee aus ledger_accounts, ohne YNABs Payee-Liste" <| fun () ->
            let calls, fetch = counting ()
            match Server.YnabClient.replacementBodyWith (Map.ofList [ target, knownPayee ]) fetch wholeTransfer |> Async.RunSynchronously with
            | Ok body -> Expect.equal (replacementPayeeIdOf body) (Some (string knownGuid)) "payee_id aus dem Kassenbuch"
            | Error e -> failtest $"{e}"
            Expect.equal calls.Value 0 "kein Aufruf von getPayees"

        testCase "die Neuanlage eines ganzen Übertrags ohne Payee im Kassenbuch nimmt sie aus YNABs Payee-Liste, genau ein Aufruf" <| fun () ->
            let calls, fetch = counting ()
            match Server.YnabClient.replacementBodyWith Map.empty fetch wholeTransfer |> Async.RunSynchronously with
            | Ok body -> Expect.equal (replacementPayeeIdOf body) (Some (string fetchedGuid)) "payee_id aus YNAB"
            | Error e -> failtest $"{e}"
            Expect.equal calls.Value 1 "ein Aufruf von getPayees"

        testCase "ein Split mit einem bekannten und einem unbekannten Ziel fragt YNAB einmal und trägt beide Payees" <| fun () ->
            let second = ynabId 22
            let secondPayee = Guid.Parse "0a7c4000-0000-7000-8000-0000000000e3"
            // YNABs Liste kennt das bekannte Ziel absichtlich nicht: dessen Payee muss aus dem Kassenbuch kommen.
            let calls, fetch =
                countingWith [ { Id = YnabPayeeId secondPayee; Name = "Transfer : Zweites erfunden"; TransferAccountId = Some second } ]
            let mixed = splits @ [ { Target = ToTransfer (second, "Zweites erfunden"); Amount = { Amount = -2m; Currency = "EUR" }; Memo = None } ]
            match Server.YnabClient.splitBodyWith (Map.ofList [ target, knownPayee ]) fetch mixed |> Async.RunSynchronously with
            | Ok body ->
                Expect.equal (payeeIdsOf body) [ None; Some (string knownGuid); Some (string secondPayee) ] "beide payee_id"
            | Error e -> failtest $"{e}"
            Expect.equal calls.Value 1 "ein Aufruf von getPayees"

        testCase "ein Split nur mit Kategorien fragt YNABs Payee-Liste nicht" <| fun () ->
            let calls, fetch = counting ()
            let onlyCategories = splits |> List.filter (fun s -> match s.Target with ToCategory _ -> true | _ -> false)
            Expect.isOk (Server.YnabClient.splitBodyWith Map.empty fetch onlyCategories |> Async.RunSynchronously) "Body"
            Expect.equal calls.Value 0 "kein Aufruf von getPayees"
    ]
