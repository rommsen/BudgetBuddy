module Tests.LedgerAccountSourceTests

// Kontenwahl aus dem Kassenbuch (ledger-a7k4t, ADR 0111 Punkt 11): die Spalten `transfer_payee_id` und `ynab_position`
// (eigene In-Memory-DB), das Speichern eines Kontos, die Kontenwahl am Endpoint in der eingefrorenen Folge von YNABs
// Kontenliste und die Übertrags-Payees beim Push eines Splits (zählender Payee-Port). Schattenvergleich und Spiegel-Lauf
// der Konten sind mit dem Spiegel entfallen (ledger-wy10y, ADR 0119). Alle Namen und Ids sind erfunden.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Dapper
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.CommandHandlers

let private ynabId (n: int) = YnabAccountId (Guid.Parse(sprintf "0a7c4000-0000-7000-8000-%012d" n))

let private mirrored (account: YnabAccountId) (name: string) (closed: bool) : LedgerAccount =
    { Id = LedgerAccountId (Guid.NewGuid()); Name = name; Kind = BankAccount; BudgetAxis = InBudget; Link = YnabMirrored account; Closed = closed }

let private guidOf (YnabAccountId g) = g

let private at = DateTime(2026, 12, 6, 9, 0, 0, DateTimeKind.Utc)

// ============================================
// Spalten der Kontentabelle (eigene In-Memory-DB)
// ============================================

[<CLIMutable>]
type private PayeeColumnRow = { name: string; transfer_payee_id: string }

[<Tests>]
let storageTests =
    testList "Konten: Spalten der Kontentabelle" [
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
    ]

// ============================================
// Konto speichern (geteilte In-Memory-DB)
// ============================================

[<CLIMutable>]
type private AccountStateRow = { id: string; name: string; closed: int64; transfer_payee_id: string }

let private accountRowsOf (accounts: YnabAccountId list) =
    use conn = global.Persistence.getConnection ()
    conn.Query<AccountStateRow>(
        "SELECT id, name, closed, transfer_payee_id FROM ledger_accounts WHERE ynab_account_id IN @ids ORDER BY name",
        {| ids = accounts |> List.map (guidOf >> string) |})
    |> List.ofSeq

[<Tests>]
let saveAccountTests =
    let testCase name body =
        testCase name (fun () ->
            Ledger.Persistence.initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())

    // Geteilt: die In-Memory-DB (Kassenbuch).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Konten: Konto speichern" [
        testCase "ohne Payee im Aufruf bleibt die gespeicherte transfer_payee_id stehen" <| fun () ->
            let account = mirrored (YnabAccountId (Guid.NewGuid())) "Konto erfunden" false
            let ynab = match account.Link with YnabMirrored id -> id | BbOwned -> failwith "gespiegelt erwartet"
            Ledger.Persistence.saveMirroredAccount account (Some "payee-erfunden") None |> Async.RunSynchronously
            Ledger.Persistence.saveMirroredAccount { account with Name = "Neuer Name erfunden" } None None |> Async.RunSynchronously
            Expect.equal
                (accountRowsOf [ ynab ] |> List.map (fun r -> r.name, r.transfer_payee_id))
                [ "Neuer Name erfunden", "payee-erfunden" ]
                "Name nachgezogen, Payee bleibt"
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
            // Die Stelle in YNABs Kontenliste ist seit dem Ausbau des Spiegels eingefroren (ledger-wy10y, ADR 0119): sie
            // steht so in `ledger_accounts`, wie der letzte Spiegel-Lauf sie schrieb.
            for position, (account, name, closed) in List.indexed [ bY, $"{prefix} B", false; closedY, $"{prefix} C", true; aY, $"{prefix} A", false ] do
                Ledger.Persistence.saveMirroredAccount (mirrored account name closed) None (Some position) |> Async.RunSynchronously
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
