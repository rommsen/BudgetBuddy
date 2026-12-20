module LedgerPushFailureTests

// Gescheiterter Push nach YNAB als Ereignis (ledger-rynk5, ADR 0021 Punkt 2, Nachtrag).
//
//  * reine Domäne: Codec, `apply`, Replay, Historie (alte Ereignisse bleiben lesbar, ADR 0119);
//  * Migration der Spalte linked_to_ynab.
// Die Befehle mit Push nach YNAB entfallen mit ledger-cmd1j.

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

let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }

let private accountId = LedgerAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000000c1")
let private at = DateTime(2026, 10, 19, 10, 0, 0, DateTimeKind.Utc)
let private later = DateTime(2026, 10, 19, 11, 30, 0, DateTimeKind.Utc)

let private eventAt (time: DateTime) (entryId: EntryId) (actor: Actor) (body: LedgerEventBody) : LedgerEvent = {
    EntryId = entryId
    OccurredAt = time
    Actor = actor
    Body = body
}

let private observedPayload (ynabTxId: string) : EntryObservedInYnabPayload = {
    AccountId = accountId
    YnabTransactionId = ynabTxId
    ImportId = None
    Date = DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)
    Amount = eur -12.00m
    Payee = Some "Rewe"
    Memo = None
    Category = None
    Splits = []
    Cleared = Cleared
    TransferAccountId = None
    TransferYnabTransactionId = None
    Approved = true
    FlagColor = None
    FlagName = None
}

let private cashAdded : CashExpenseAddedPayload = {
    AccountId = accountId
    Date = DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)
    Amount = eur -3.00m
    Payee = Some "Kiosk"
    Memo = None
    Category = None
    Cleared = Uncleared
    Approved = false
    ImportId = None
}

/// Eine Comdirect-Buchung vor der Verknüpfung (Zustand per `apply`).
let private comdirectEntry () : EntryId * Entry =
    let entryId = newEntryId ()
    let created =
        eventAt at entryId QuickAdd (CashExpenseAdded cashAdded)
    entryId, apply None created

let private failedEvent (time: DateTime) (entryId: EntryId) (reason: string) =
    eventAt time entryId ComdirectImport (EntryPushToYnabFailed { Reason = reason })

let private linkedEvent (actor: Actor) (entryId: EntryId) =
    eventAt later entryId actor (EntryLinkedToYnab { YnabTransactionId = "ynab-x" })

// ============================================
// Reine Domäne
// ============================================

[<Tests>]
let pushFailureDomainTests =
    testList "Ledger Push-Fehlschlag (Domäne)" [

        testCase "Codec-Rundreise und Ereignis-Name, Schema-Version 1" <| fun () ->
            let body = EntryPushToYnabFailed { Reason = "Netzwerkfehler: größer als erwartet" }
            Expect.equal (eventTypeName body) "EntryPushToYnabFailed" "Name"
            Expect.equal (schemaVersion body) 1 "Version"
            Expect.equal (decodePayload noYnabAccountResolution "EntryPushToYnabFailed" 1 (encodePayload body)) (Ok body) "Rundreise"

        testCase "apply hält Grund und Zeitpunkt, die Buchung ist noch nicht verknüpft" <| fun () ->
            let entryId, e0 = comdirectEntry ()
            Expect.isFalse e0.LinkedToYnab "vor der Verknüpfung"
            Expect.isNone e0.PushToYnabFailure "nichts offen"
            let failed = apply (Some e0) (failedEvent at entryId "Timeout")
            Expect.equal failed.PushToYnabFailure (Some { Reason = "Timeout"; FailedAt = at }) "Grund und Zeit"
            Expect.isFalse failed.LinkedToYnab "Fehlschlag verknüpft nicht"

        testCase "ein zweiter Fehlschlag ersetzt Grund und Zeitpunkt des ersten" <| fun () ->
            let entryId, e0 = comdirectEntry ()
            let first = apply (Some e0) (failedEvent at entryId "Timeout")
            let second = apply (Some first) (failedEvent later entryId "HTTP 429")
            Expect.equal second.PushToYnabFailure (Some { Reason = "HTTP 429"; FailedAt = later }) "ersetzt"

        testCase "EntryLinkedToYnab löst den Fehlschlag auf, auch mit Actor YnabMirror" <| fun () ->
            for actor in [ ComdirectImport; QuickAdd; YnabMirror ] do
                let entryId, e0 = comdirectEntry ()
                let failed = apply (Some e0) (failedEvent at entryId "Timeout")
                let linked = apply (Some failed) (linkedEvent actor entryId)
                Expect.isNone linked.PushToYnabFailure $"aufgelöst durch {actor}"
                Expect.isTrue linked.LinkedToYnab $"verknüpft durch {actor}"

        testCase "Replay ergibt denselben Zustand: Fehlschlag offen" <| fun () ->
            let entryId = newEntryId ()
            let events = [
                eventAt at entryId QuickAdd (CashExpenseAdded cashAdded)
                failedEvent at entryId "Timeout"
                failedEvent later entryId "HTTP 429"
            ]
            let folded = events |> List.fold (fun s ev -> Some (apply s ev)) None
            Expect.equal (replay events) folded "Replay gleich Faltung"
            Expect.equal (replay events |> Option.get).PushToYnabFailure (Some { Reason = "HTTP 429"; FailedAt = later }) "offen"

        testCase "Replay ergibt denselben Zustand: Fehlschlag aufgelöst" <| fun () ->
            let entryId = newEntryId ()
            let events = [
                eventAt at entryId QuickAdd (CashExpenseAdded cashAdded)
                failedEvent at entryId "Timeout"
                linkedEvent YnabMirror entryId
            ]
            let folded = events |> List.fold (fun s ev -> Some (apply s ev)) None
            Expect.equal (replay events) folded "Replay gleich Faltung"
            let final = replay events |> Option.get
            Expect.isNone final.PushToYnabFailure "aufgelöst"
            Expect.isTrue final.LinkedToYnab "verknüpft"

        testCase "eine vom Spiegel gesehene Buchung ist von Anfang an verknüpft" <| fun () ->
            let entryId = newEntryId ()
            let e = apply None (eventAt at entryId YnabMirror (EntryObservedInYnab (observedPayload "ynab-m")))
            Expect.isTrue e.LinkedToYnab "Spiegel"

        testCase "Historie: Push nach YNAB gescheitert mit Grund" <| fun () ->
            Expect.equal
                (Ledger.QueryHandlers.ReadModel.describe (EntryPushToYnabFailed { Reason = "Netzwerkfehler: Timeout" }))
                "Push nach YNAB gescheitert: Netzwerkfehler: Timeout"
                "Satz"

        testCase "Gründe nennen die Fehlerart" <| fun () ->
            Expect.stringContains (ynabErrorText (YnabError.NetworkError "Timeout")) "Netzwerkfehler" "Netz"
            Expect.stringContains (ynabErrorText (YnabError.RateLimitExceeded 30)) "429" "Limit"
            Expect.stringContains (ynabErrorText (YnabError.Unauthorized "x")) "401" "Zugang"
    ]

[<Tests>]
let pushFailureMigrationTests =
    testList "Ledger Push-Fehlschlag (Migration)" [

        testCase "Migration trägt linked_to_ynab aus der Fremd-Id-Tabelle nach" <| fun () ->
            use conn = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:")
            conn.Open()
            let exec (sql: string) =
                use cmd = new Microsoft.Data.Sqlite.SqliteCommand(sql, conn)
                cmd.ExecuteNonQuery() |> ignore
            exec "CREATE TABLE ledger_entries (id TEXT PRIMARY KEY, account_id TEXT NOT NULL, deleted_in_ynab INTEGER NOT NULL DEFAULT 0)"
            exec "CREATE TABLE ledger_entry_links (entry_id TEXT NOT NULL, system TEXT NOT NULL, value TEXT NOT NULL)"
            exec "INSERT INTO ledger_entries (id, account_id) VALUES ('mit-link', 'k'), ('ohne-link', 'k')"
            exec "INSERT INTO ledger_entry_links VALUES ('mit-link', 'ynab', 'y-1'), ('ohne-link', 'importid', 'i-1')"

            migrateLedgerEntryColumns conn

            use read = new Microsoft.Data.Sqlite.SqliteCommand("SELECT id, linked_to_ynab, push_failure_reason FROM ledger_entries ORDER BY id", conn)
            use reader = read.ExecuteReader()
            Expect.isTrue (reader.Read()) "Zeile mit-link"
            Expect.equal (reader.GetString 0, reader.GetInt64 1) ("mit-link", 1L) "verknüpft"
            Expect.isTrue (reader.IsDBNull 2) "kein Fehlschlag"
            Expect.isTrue (reader.Read()) "Zeile ohne-link"
            Expect.equal (reader.GetString 0, reader.GetInt64 1) ("ohne-link", 0L) "nur ImportId, nicht verknüpft"
            reader.Close()

            // Ein zweiter Lauf (weiterer Prozessstart) wirft nicht und lässt den Backfill-Stand stehen.
            migrateLedgerEntryColumns conn
            use again = new Microsoft.Data.Sqlite.SqliteCommand("SELECT linked_to_ynab FROM ledger_entries WHERE id = 'mit-link'", conn)
            Expect.equal (again.ExecuteScalar() :?> int64) 1L "bleibt verknüpft"
    ]
