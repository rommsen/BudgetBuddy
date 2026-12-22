/// Split-Übertragszeile auf Kassenbuch-Konto-Id (ADR 0118 Punkt 6, ledger-pjqs6): die alte Form `transfer` trägt die
/// YNAB-Konto-Id und löst sich beim Laden über die Abbildung auf, neu geschrieben wird `ledgerTransfer`. Die einmalige
/// Umschlüsselung beim Start bringt `ledger_entries.splits`, die `baselineSplits` des gespeicherten Kategorie-Fehlschlags
/// und den Split-Index auf dieselbe Form. Dazu die Sicht „Übertragsziele“. Alle Daten sind erfunden.
module LedgerSplitTransferLedgerIdTests

open System
open Expecto
open Dapper
open Microsoft.Data.Sqlite
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence

let private at = DateTime(2026, 12, 20, 8, 0, 0, DateTimeKind.Utc)
let private day = DateTime(2026, 12, 19, 0, 0, 0, DateTimeKind.Utc)
let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private guid (n: int) = Guid.Parse $"0195c000-0000-7000-8000-0000000c9{n:D3}"

let private catA : CategoryRef = { CategoryId = YnabCategoryId (guid 900); CategoryName = "Haushalt pjqs6" }

// ============================================
// Codec: alte Form `transfer`, neue Form `ledgerTransfer`
// ============================================

/// Das YNAB-Konto im alten JSON und sein Kassenbuch-Konto.
let private ynab = YnabAccountId (guid 1)
let private ledger = LedgerAccountId (guid 2)
/// So stand das Ziel im alten JSON: die Guid des YNAB-Kontos.
let private asStored = LedgerAccountId (guid 1)
let private resolve (account: YnabAccountId) = if account = ynab then Some ledger else None

let private splitsTo (target: LedgerAccountId) : TransactionSplit list =
    [ { Target = ToCategory (catA.CategoryId, catA.CategoryName); Amount = eur -30m; Memo = None }
      { Target = ToTransfer (target, "Bargeld pjqs6"); Amount = eur -20m; Memo = Some "Abhebung" } ]

/// Das JSON von vor ledger-pjqs6: dieselbe Form, der Diskriminator hieß `transfer`.
let private oldJson (body: LedgerEventBody) = (encodePayload body).Replace("\"ledgerTransfer\"", "\"transfer\"")

/// Je Payload-Feld mit Split-Zeilen (`splits`, `oldSplits`/`newSplits`, `baselineSplits`) ein Körper in der heutigen
/// Version, mit dem Ziel jeder Übertragszeile.
let private affected : (string * (LedgerAccountId -> LedgerEventBody)) list = [
    "EntryObservedInYnab.splits",
    fun t ->
        EntryObservedInYnab {
            AccountId = LedgerAccountId (guid 10); YnabTransactionId = "ynab-pjqs6"; ImportId = None; Date = day
            Amount = eur -50m; Payee = Some "Markt"; Memo = None; Category = None; Splits = splitsTo t; Cleared = Cleared
            TransferAccountId = None; TransferYnabTransactionId = None; Approved = true; FlagColor = None; FlagName = None }
    "EntryCategorizationChangeObservedInYnab.oldSplits/newSplits",
    fun t ->
        EntryCategorizationChangeObservedInYnab {
            OldCategory = None; NewCategory = None; OldSplits = splitsTo t; NewSplits = splitsTo t }
    "EntryCategorizedByRule.splits",
    fun t -> EntryCategorizedByRule { RuleName = "Regel pjqs6"; Category = None; Splits = splitsTo t; PayeeOverride = None }
    "EntryRecategorized.oldSplits/newSplits",
    fun t ->
        EntryRecategorized {
            OldCategory = Some catA; NewCategory = None; OldSplits = splitsTo t; NewSplits = splitsTo t
            OldPayee = Some "Markt"; NewPayee = Some "Markt"; SplitTransferCounterparts = None }
    "EntryCategorizationWriteBackFailed.baselineSplits",
    fun t ->
        EntryCategorizationWriteBackFailed {
            Reason = "Zeitüberschreitung"; BaselineCategory = None; BaselineSplits = splitsTo t
            YnabDeletedTransactionId = None; BaselineTransferAccountId = None }
    "EntryDeletedInBb.splits",
    fun t ->
        EntryDeletedInBb {
            YnabTransactionId = None; Date = day; Amount = eur -50m; Payee = Some "Markt"; Memo = None; Category = None
            Splits = splitsTo t; TransferAccountId = None; FlagColor = None; Cleared = Cleared; Approved = true
            ImportId = None }
]

[<Tests>]
let codecTests =
    testList "Split-Übertragszeile als Kassenbuch-Konto: Codec" [
        for label, bodyWith in affected do
            testCase $"{label}: alte Form transfer mit Abbildung das Kassenbuch-Konto, ohne Abbildung Error" <| fun () ->
                let old = bodyWith asStored
                let json = oldJson old
                Expect.stringContains json "\"transfer\"" "Vorbedingung: alte Form im JSON"
                let eventType, version = eventTypeName old, schemaVersion old
                Expect.equal (decodePayload resolve eventType version json) (Ok (bodyWith ledger)) "aufgelöst"
                Expect.isError (decodePayload noYnabAccountResolution eventType version json) "ohne Abbildung laut"

            testCase $"{label}: neu geschrieben ledgerTransfer, Hin und zurück derselbe Wert ohne Abbildung" <| fun () ->
                let body = bodyWith ledger
                let json = encodePayload body
                Expect.stringContains json "\"ledgerTransfer\"" "neuer Diskriminator"
                Expect.isFalse (json.Contains "\"transfer\"") "keine alte Form"
                Expect.equal
                    (decodePayload noYnabAccountResolution (eventTypeName body) (schemaVersion body) json)
                    (Ok body)
                    "Rundreise"

        testCase "die alte Form wörtlich, wie der frühere Encoder sie schrieb" <| fun () ->
            let json =
                $"""[{{"target":{{"kind":"transfer","accountId":"{guid 1}","accountName":"Bargeld pjqs6"}},"amount":{{"amount":"-20","currency":"EUR"}},"memo":null}}]"""
            let decoded = Thoth.Json.Net.Decode.fromString (Codec.decodeSplits resolve) json
            Expect.equal
                decoded
                (Ok [ { Target = ToTransfer (ledger, "Bargeld pjqs6"); Amount = eur -20m; Memo = None } ])
                "das YNAB-Ziel wird zum Kassenbuch-Konto"
            match Thoth.Json.Net.Decode.fromString (Codec.decodeSplits noYnabAccountResolution) json with
            | Error message -> Expect.stringContains message (string (guid 1)) "YNAB-Konto in der Meldung"
            | Ok _ -> failtest "Error erwartet"
    ]

// ============================================
// Ältere Ereignisversionen mit der alten Split-Form `transfer`
// ============================================

/// Eine Split-Zeile in der alten Form, wörtlich wie der frühere Encoder sie schrieb: das Ziel ist die YNAB-Konto-Guid.
let private oldTransferSplit =
    $"""{{"target":{{"kind":"transfer","accountId":"{guid 1}","accountName":"Bargeld pjqs6"}},"amount":{{"amount":"-20","currency":"EUR"}},"memo":null}}"""

/// Dieselbe Zeile nach dem Auflösen: das Kassenbuch-Konto.
let private resolvedSplits : TransactionSplit list =
    [ { Target = ToTransfer (ledger, "Bargeld pjqs6"); Amount = eur -20m; Memo = None } ]

let private storedDay = "2026-12-19T00:00:00.0000000Z"

/// Je ältere Version mit Split-Feldern, deren Decoder `resolve` bekommt (ledger-pjqs6, Review): Ereignistyp, Version,
/// das JSON von damals und der erwartete Körper.
let private olderVersions : (string * int * string * LedgerEventBody) list = [
    "EntryObservedInYnab", 1,
    $"""{{"accountId":"{guid 10}","ynabTransactionId":"ynab-pjqs6","date":"{storedDay}","amount":{{"amount":"-20","currency":"EUR"}},"cleared":"Cleared","splits":[{oldTransferSplit}]}}""",
    EntryObservedInYnab {
        AccountId = LedgerAccountId (guid 10); YnabTransactionId = "ynab-pjqs6"; ImportId = None; Date = day
        Amount = eur -20m; Payee = None; Memo = None; Category = None; Splits = resolvedSplits; Cleared = Cleared
        TransferAccountId = None; TransferYnabTransactionId = None; Approved = true; FlagColor = None; FlagName = None }

    "EntryObservedInYnab", 2,
    $"""{{"accountId":"{guid 10}","ynabTransactionId":"ynab-pjqs6","date":"{storedDay}","amount":{{"amount":"-20","currency":"EUR"}},"cleared":"Cleared","approved":false,"splits":[{oldTransferSplit}]}}""",
    EntryObservedInYnab {
        AccountId = LedgerAccountId (guid 10); YnabTransactionId = "ynab-pjqs6"; ImportId = None; Date = day
        Amount = eur -20m; Payee = None; Memo = None; Category = None; Splits = resolvedSplits; Cleared = Cleared
        TransferAccountId = None; TransferYnabTransactionId = None; Approved = false; FlagColor = None; FlagName = None }

    "EntryRecategorized", 1,
    $"""{{"oldSplits":[],"newSplits":[{oldTransferSplit}]}}""",
    EntryRecategorized {
        OldCategory = None; NewCategory = None; OldSplits = []; NewSplits = resolvedSplits
        OldPayee = None; NewPayee = None; SplitTransferCounterparts = None }

    "EntryCategorizationWriteBackFailed", 1,
    $"""{{"reason":"Zeitüberschreitung","baselineSplits":[{oldTransferSplit}]}}""",
    EntryCategorizationWriteBackFailed {
        Reason = "Zeitüberschreitung"; BaselineCategory = None; BaselineSplits = resolvedSplits
        YnabDeletedTransactionId = None; BaselineTransferAccountId = None }

    "EntryDeletedInBb", 1,
    $"""{{"ynabTransactionId":"ynab-pjqs6","date":"{storedDay}","amount":{{"amount":"-20","currency":"EUR"}},"cleared":"Cleared","approved":true,"splits":[{oldTransferSplit}]}}""",
    EntryDeletedInBb {
        YnabTransactionId = Some "ynab-pjqs6"; Date = day; Amount = eur -20m; Payee = None; Memo = None; Category = None
        Splits = resolvedSplits; TransferAccountId = None; FlagColor = None; Cleared = Cleared; Approved = true; ImportId = None }

    "EntryDeletedInBb", 2,
    $"""{{"ynabTransactionId":null,"date":"{storedDay}","amount":{{"amount":"-20","currency":"EUR"}},"cleared":"Cleared","approved":true,"splits":[{oldTransferSplit}]}}""",
    EntryDeletedInBb {
        YnabTransactionId = None; Date = day; Amount = eur -20m; Payee = None; Memo = None; Category = None
        Splits = resolvedSplits; TransferAccountId = None; FlagColor = None; Cleared = Cleared; Approved = true; ImportId = None }
]

[<Tests>]
let olderVersionTests =
    testList "Split-Übertragszeile als Kassenbuch-Konto: ältere Ereignisversionen" [
        for eventType, version, json, expected in olderVersions do
            testCase $"{eventType} Version {version}: alte Form transfer mit Abbildung das Kassenbuch-Konto, ohne Abbildung Error" <| fun () ->
                Expect.equal (decodePayload resolve eventType version json) (Ok expected) "aufgelöst"
                Expect.isError (decodePayload noYnabAccountResolution eventType version json) "ohne Abbildung laut"
    ]

// ============================================
// Einmalige Umschlüsselung beim Start
// ============================================

/// Eine eigene In-Memory-Datenbank mit dem Kassenbuch-Schema; beide Marken sind danach gesetzt (leeres Kassenbuch).
let private isolated () : SqliteConnection =
    let conn = new SqliteConnection("Data Source=:memory:")
    conn.Open()
    createLedgerSchemaOn conn
    conn

let private insertAccount (conn: SqliteConnection) (id: Guid) (ynabId: Guid) (name: string) =
    conn.Execute(
        """INSERT INTO ledger_accounts (id, name, kind, link_kind, ynab_account_id, closed, on_budget)
           VALUES (@id, @name, 'BankAccount', 'YnabMirrored', @ynab, 0, 1)""",
        {| id = id.ToString(); name = name; ynab = ynabId.ToString() |}
    )
    |> ignore

let private on (entryId: EntryId) (actor: Actor) (body: LedgerEventBody) : LedgerEvent =
    { EntryId = entryId; OccurredAt = at; Actor = actor; Body = body }

/// Die Konten der Probe: Giro und Bargeld mit Kassenbuch-Konto, ein YNAB-Ziel ohne.
let private giro, giroYnab = guid 101, guid 201
let private bar, barYnab = guid 102, guid 202
let private orphanYnab = guid 301
let private orphanName = "Altes Bargeld pjqs6"

let private splitOn (target: Guid) (name: string) : TransactionSplit list =
    [ { Target = ToCategory (catA.CategoryId, catA.CategoryName); Amount = eur -30m; Memo = None }
      { Target = ToTransfer (LedgerAccountId target, name); Amount = eur -20m; Memo = None } ]

/// Schreibt das Kassenbuch so, wie es vor ledger-pjqs6 stand: die Ziele der Split-Zeilen als YNAB-Konto-Id in der Form
/// `transfer`, im Log, in `ledger_entries.splits`, in den `baselineSplits` und im Split-Index. Geschrieben wird über
/// `appendAndApplyOn` mit der YNAB-Guid als Ziel, danach bekommt das JSON den alten Diskriminator, und die Marke fällt
/// weg. Liefert den Zustand vor dem Umbenennen (so muss er nach der Umschlüsselung, mit übersetzten Zielen, aussehen).
let private seedBeforeMigration (conn: SqliteConnection) : Entry list =
    insertAccount conn giro giroYnab "Giro pjqs6"
    insertAccount conn bar barYnab "Bargeld pjqs6"
    let cashOn (payee: string) =
        CashExpenseAdded {
            AccountId = LedgerAccountId giro; Date = day; Amount = eur -50m; Payee = Some payee; Memo = None
            Category = Some catA; Cleared = Uncleared; Approved = true; ImportId = None }
    let recategorized (splits: TransactionSplit list) =
        EntryRecategorized {
            OldCategory = Some catA; NewCategory = None; OldSplits = []; NewSplits = splits
            OldPayee = Some "Markt"; NewPayee = Some "Markt"; SplitTransferCounterparts = None }
    let toBar, toOrphan, failed = EntryId (guid 401), EntryId (guid 402), EntryId (guid 403)
    appendAndApplyOn conn [
        on toBar romanInBb (cashOn "Markt")
        on toBar romanInBb (recategorized (splitOn barYnab "Bargeld pjqs6"))
        // Ein Ziel, das kein Kassenbuch-Konto trägt; nur die Zeile nennt seinen Namen.
        on toOrphan romanInBb (cashOn "Kiosk")
        on toOrphan romanInBb (recategorized (splitOn orphanYnab orphanName))
        // Ein gespeicherter Kategorie-Fehlschlag mit einer Übertragszeile in den `baselineSplits`.
        on failed romanInBb (cashOn "Bäcker")
        on failed romanInBb (
            EntryCategorizationWriteBackFailed {
                Reason = "Zeitüberschreitung"; BaselineCategory = None; BaselineSplits = splitOn barYnab "Bargeld pjqs6"
                YnabDeletedTransactionId = None; BaselineTransferAccountId = None })
    ]
    let before = loadAllEntriesOn conn
    // Nur in dieser eigenen Datenbank: das Log wird zum Log von vor ledger-pjqs6, dafür fällt die Sperre gegen Änderungen
    // kurz weg und kommt über `createSchemaOn` wieder.
    conn.Execute("DROP TRIGGER events_no_update") |> ignore
    conn.Execute("""UPDATE events SET payload = REPLACE(payload, '"ledgerTransfer"', '"transfer"') WHERE context = 'ledger'""")
    |> ignore
    EventStore.createSchemaOn conn
    conn.Execute("""UPDATE ledger_entries SET splits = REPLACE(splits, '"ledgerTransfer"', '"transfer"')""") |> ignore
    conn.Execute(
        """UPDATE ledger_entries
           SET categorization_write_back_failure = REPLACE(categorization_write_back_failure, '"ledgerTransfer"', '"transfer"')
           WHERE categorization_write_back_failure IS NOT NULL"""
    )
    |> ignore
    conn.Execute("DELETE FROM ledger_migrations WHERE name = @n", {| n = splitTransferTargetMigrationName |}) |> ignore
    let oldForms =
        conn.ExecuteScalar<int64>(
            """SELECT COUNT(*) FROM ledger_entries
               WHERE splits LIKE '%"transfer"%' OR categorization_write_back_failure LIKE '%"transfer"%'"""
        )
    if oldForms <> 3L then failwith $"die Probe trägt die alte Form nicht dreimal: {oldForms}"
    before

[<CLIMutable>]
type private MappingRow = { ynab_account_id: string; id: string }

[<CLIMutable>]
type private IndexRow = { entry_id: string; transfer_account_id: string }

[<CLIMutable>]
type private PlaceholderRow = { name: string; link_kind: string; closed: int64; on_budget: int64 }

let private mappingOn (conn: SqliteConnection) : Map<Guid, Guid> =
    conn.Query<MappingRow>("SELECT ynab_account_id, id FROM ledger_accounts WHERE ynab_account_id IS NOT NULL")
    |> Seq.map (fun r -> Guid.Parse r.ynab_account_id, Guid.Parse r.id)
    |> Map.ofSeq

let private splitIndexOn (conn: SqliteConnection) =
    conn.Query<IndexRow>("SELECT entry_id, transfer_account_id FROM ledger_entry_split_transfers ORDER BY entry_id, transfer_account_id")
    |> Seq.map (fun r -> r.entry_id, r.transfer_account_id)
    |> Seq.toList

/// Der Zustand vor der Umschlüsselung mit übersetzten Zielen der Split-Zeilen: so muss er danach aussehen.
let private rekeyed (mapping: Map<Guid, Guid>) (entry: Entry) : Entry =
    let rekeySplits (splits: TransactionSplit list) =
        splits
        |> List.map (fun s ->
            match s.Target with
            | ToTransfer (LedgerAccountId g, name) -> { s with Target = ToTransfer (LedgerAccountId (Map.find g mapping), name) }
            | _ -> s)
    { entry with
        Splits = rekeySplits entry.Splits
        CategorizationWriteBackFailure =
            entry.CategorizationWriteBackFailure
            |> Option.map (fun f -> { f with BaselineSplits = rekeySplits f.BaselineSplits }) }

let private markCount (conn: SqliteConnection) =
    conn.ExecuteScalar<int64>("SELECT COUNT(*) FROM ledger_migrations WHERE name = @n", {| n = splitTransferTargetMigrationName |})

[<Tests>]
let migrationTests =
    testList "Split-Übertragszeile als Kassenbuch-Konto: Umschlüsselung beim Start" [
        testCase "der Zustand trägt danach die Kassenbuch-Konten, das Replay ergibt ihn, der Split-Index gleicht dem Neuaufbau" <| fun () ->
            use conn = isolated ()
            let before = seedBeforeMigration conn
            Expect.equal (migrateSplitTransferTargetsOn conn) 3 "zwei Split-Spalten und ein Kategorie-Fehlschlag umgeschrieben"
            let mapping = mappingOn conn
            let after = loadAllEntriesOn conn
            Expect.equal after (before |> List.map (rekeyed mapping)) "derselbe fachliche Zustand, Ziele umgeschlüsselt"
            Expect.equal (replayAllOn conn) after "Replay aus den Ereignissen der alten Form gleich dem Zustand"
            let failure = after |> List.pick (fun e -> e.CategorizationWriteBackFailure)
            Expect.contains
                (failure.BaselineSplits |> List.map (fun s -> s.Target))
                (ToTransfer (LedgerAccountId bar, "Bargeld pjqs6"))
                "Baseline des Fehlschlags trägt das Kassenbuch-Konto"
            let migratedIndex = splitIndexOn conn
            Expect.contains (migratedIndex |> List.map snd) (bar.ToString()) "der Index trägt das Kassenbuch-Konto"
            Expect.isFalse (migratedIndex |> List.exists (fun (_, a) -> a = barYnab.ToString())) "keine YNAB-Id mehr im Index"
            rebuildSplitIndexes conn |> ignore
            Expect.equal migratedIndex (splitIndexOn conn) "Index nach der Migration gleich dem Index nach rebuildSplitIndexes"

        testCase "ein verwaistes YNAB-Ziel einer Split-Zeile bekommt ein geschlossenes Platzhalter-Konto mit dem Namen der Zeile" <| fun () ->
            use conn = isolated ()
            seedBeforeMigration conn |> ignore
            migrateSplitTransferTargetsOn conn |> ignore
            let r =
                conn.QuerySingle<PlaceholderRow>(
                    "SELECT name, link_kind, closed, on_budget FROM ledger_accounts WHERE ynab_account_id = @y",
                    {| y = orphanYnab.ToString() |}
                )
            Expect.equal (r.name, r.link_kind, r.closed, r.on_budget) (orphanName, "YnabMirrored", 1L, 1L) "Platzhalter"

        testCase "die Umschlüsselung läuft genau einmal, auf einer schon umgeschlüsselten Datenbank ohne Wirkung" <| fun () ->
            use conn = isolated ()
            seedBeforeMigration conn |> ignore
            migrateSplitTransferTargetsOn conn |> ignore
            let accounts () = conn.ExecuteScalar<int64>("SELECT COUNT(*) FROM ledger_accounts")
            let snapshot () = accounts (), loadAllEntriesOn conn, splitIndexOn conn
            let first = snapshot ()
            Expect.equal (markCount conn) 1L "Marke gesetzt"
            Expect.equal (migrateSplitTransferTargetsOn conn) 0 "hinter der Marke kein Lauf"
            Expect.equal (snapshot ()) first "unverändert"
            conn.Execute("DELETE FROM ledger_migrations WHERE name = @n", {| n = splitTransferTargetMigrationName |}) |> ignore
            Expect.equal (migrateSplitTransferTargetsOn conn) 0 "auch ohne Marke nichts umzuschreiben"
            Expect.equal (snapshot ()) first "auch ohne Marke unverändert, kein neues Platzhalter-Konto"

        testCase "ein frisches Kassenbuch setzt nur die Marke" <| fun () ->
            use conn = isolated ()
            Expect.equal (markCount conn) 1L "Marke gesetzt"
            Expect.equal (conn.ExecuteScalar<int64>("SELECT COUNT(*) FROM ledger_accounts")) 0L "kein Konto angelegt"
    ]

// ============================================
// Die Sicht „Übertragsziele“
// ============================================

[<Tests>]
let transferTargetsViewTests =
    let account (n: int) (name: string) (axis: BudgetAxis) (link: AccountLink) (closed: bool) : LedgerAccount =
        { Id = LedgerAccountId (guid (500 + n)); Name = name; Kind = BankAccount; BudgetAxis = axis; Link = link; Closed = closed }
    let mirrored (n: int) = YnabMirrored (YnabAccountId (guid (600 + n)))
    // Nach Name, wie `loadAccounts` sie liefert; die zwei letzten stehen absichtlich nicht in der Namensfolge, damit die
    // Sortierung der BB-eigenen Konten in der Sicht selbst geprüft ist (ledger-zhcmq).
    let accounts =
        [ account 1 "Altes Konto" InBudget (mirrored 1) true
          account 2 "Bargeld" InBudget (mirrored 2) false
          account 3 "Depot" OutsideBudget BbOwned false
          account 4 "Girokonto" InBudget (mirrored 4) false
          account 5 "Kreditkarte" InBudget (mirrored 5) false
          account 6 "Sparkonto" OutsideBudget (mirrored 6) false
          account 7 "Tagesgeld" InBudget BbOwned false
          account 8 "Altes Sparbuch" InBudget BbOwned true
          account 9 "Haushaltskasse" InBudget BbOwned false ]
    // Stellen aus YNABs Kontenliste; Bargeld hat keine und steht dahinter.
    let positions = Map.ofList [ LedgerAccountId (guid 504), 0; LedgerAccountId (guid 505), 1; LedgerAccountId (guid 506), 2 ]
    let balances = Map.ofList [ guid 504, eur 120m ]

    testList "Sicht Übertragsziele" [
        testCase "die gespiegelten Konten in der Folge von getBudgetAccounts, mit Kassenbuch-Id" <| fun () ->
            let targets = Ledger.QueryHandlers.ReadModel.transferTargetsOf accounts positions balances
            let mirroredTargets = targets |> List.filter (fun t -> t.YnabAccountId.IsSome)
            let budget =
                Ledger.QueryHandlers.ReadModel.budgetAccountsOf accounts positions balances |> List.filter (fun a -> a.OnBudget)
            Expect.equal
                (mirroredTargets |> List.map (fun t -> t.YnabAccountId))
                (budget |> List.map (fun a -> Some a.Id))
                "Regression: dieselben Konten in derselben Folge wie die Kontenwahl"
            Expect.equal (mirroredTargets |> List.map (fun t -> t.Name)) [ "Girokonto"; "Kreditkarte"; "Bargeld" ] "Folge"
            Expect.equal
                (mirroredTargets |> List.map (fun t -> t.AccountId))
                [ LedgerAccountId (guid 504); LedgerAccountId (guid 505); LedgerAccountId (guid 502) ]
                "Kassenbuch-Konto-Id"
            Expect.equal (mirroredTargets |> List.map (fun t -> t.Balance)) [ eur 120m; eur 0m; eur 0m ] "Stand aus dem Kassenbuch"

        // ledger-zhcmq: die offenen BB-eigenen Konten im Budget stehen hinter den gespiegelten, nach Name.
        testCase "BB-eigene Konten im Budget hinter den gespiegelten nach Name, ohne YNAB-Id" <| fun () ->
            let targets = Ledger.QueryHandlers.ReadModel.transferTargetsOf accounts positions balances
            Expect.equal
                (targets |> List.map (fun t -> t.Name))
                [ "Girokonto"; "Kreditkarte"; "Bargeld"; "Haushaltskasse"; "Tagesgeld" ]
                "gespiegelte unverändert, BB-eigene dahinter"
            Expect.equal
                (targets |> List.skip 3 |> List.map (fun t -> t.AccountId, t.YnabAccountId))
                [ LedgerAccountId (guid 509), None; LedgerAccountId (guid 507), None ]
                "Kassenbuch-Konto-Id ohne YNAB-Id"

        testCase "geschlossene Konten und Konten außerhalb des Budgets fehlen" <| fun () ->
            let names = Ledger.QueryHandlers.ReadModel.transferTargetsOf accounts positions balances |> List.map (fun t -> t.Name)
            for missing in [ "Altes Konto"; "Sparkonto"; "Depot"; "Altes Sparbuch" ] do
                Expect.isFalse (List.contains missing names) $"{missing} fehlt"
    ]
