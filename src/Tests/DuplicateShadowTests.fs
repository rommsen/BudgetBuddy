module Tests.DuplicateShadowTests

// Schattenprüfung der Duplikate gegen das Kassenbuch (banking-import-sw1zc, ADR 0110): die Kandidaten aus dem
// Kassenbuch, die Tabelle `import_duplicate_comparisons` und der Live-Anschluss in `Api.fs`. Den Ablauf im Abruf prüfen
// `BankImportTests` (Comdirect) und `IngImportTests` (beide ING-Konten), das Urteil `DuplicateDetectionTests`.

open System
open Expecto
open Dapper
open Microsoft.Data.Sqlite
open Shared.Domain
open Ledger.Events

let private run (work: Async<'T>) = Async.RunSynchronously work

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private at = DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc)

let private appendOn (conn: SqliteConnection) (entryId: EntryId) (actor: Actor) (body: LedgerEventBody) =
    Ledger.Persistence.appendAndApplyOn conn [ { EntryId = entryId; OccurredAt = at; Actor = actor; Body = body } ]

/// Eine ING-Buchung, wie der Abruf sie anlegt, erfundene Daten.
let private importedOn (conn: SqliteConnection) (account: LedgerAccountId) (day: DateTime) (payee: string) : EntryId =
    let entryId = newEntryId ()
    appendOn conn entryId IngImport (
        EntryImportedFromIng
            { AccountId = account; ImportId = "ING:" + Guid.NewGuid().ToString("N").Substring(0, 28); Date = day
              Amount = eur -10m; Payee = Some payee; Memo = None; Cleared = Uncleared; Approved = false })
    entryId

let private held : EntryHeldAsPossibleDuplicatePayload =
    { Reason = "In YNAB steht eine Buchung mit gleichem Betrag."
      MatchYnabTransactionId = "ynab-erfunden"
      MatchEntryId = None
      Match = { Date = DateTime(2026, 12, 1); Amount = eur -10m; Payee = Some "Laden"; CategoryName = None } }

/// Eine eigene In-Memory-Datenbank mit `events` und den Kassenbuch-Tabellen.
let private isolatedLedgerDb () =
    let anchor, connect = BudgetEventsFixture.isolatedDb ()
    Ledger.Persistence.createLedgerSchemaOn anchor
    anchor, connect

[<CLIMutable>]
type private ComparisonRow = {
    session_id: string
    target: string
    import_id: string
    ynab_verdict: string
    ledger_verdict: string
    ynab_transaction_id: string
    entry_id: string
    ``class``: string
    recorded_at: string
}

let private comparison (importId: string) : Persistence.DuplicateComparisons.DuplicateComparison =
    { SessionId = Some "sitzung-erfunden"
      Target = "Comdirect"
      ImportId = importId
      YnabVerdict = "unsicheres Duplikat"
      LedgerVerdict = "kein Duplikat"
      YnabTransactionId = Some "ynab-erfunden"
      EntryId = None
      Class = "Spiegel zurück"
      RecordedAt = DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc) }

let private rowsOf (conn: SqliteConnection) (importId: string) =
    conn.Query<ComparisonRow>("SELECT * FROM import_duplicate_comparisons WHERE import_id = @importId", {| importId = importId |})
    |> List.ofSeq

[<Tests>]
let candidateTests =
    testList "Kandidaten der Duplikatprüfung aus dem Kassenbuch" [
        testCase "von verworfen, zusammengelegt, wartend, nicht verknüpft und vor dem Fenster zählen genau die wartende und die nicht verknüpfte" <| fun () ->
            let anchor, _ = isolatedLedgerDb ()
            use _anchor = anchor
            let account = newLedgerAccountId ()
            let inWindow = DateTime(2026, 12, 2)
            let discarded = importedOn anchor account inWindow "Verworfen"
            appendOn anchor discarded IngImport (EntryHeldAsPossibleDuplicate held)
            appendOn anchor discarded UserInBb (EntryDiscardedAsDuplicateInBb { MatchedYnabTransactionId = None; MatchedEntryId = None })
            let merged = importedOn anchor account inWindow "Zusammengelegt"
            appendOn anchor merged IngImport (EntryLinkedToYnab { YnabTransactionId = $"ynab-{Guid.NewGuid():N}" })
            appendOn anchor merged YnabMirror (
                EntryMergedIntoOtherObservedInYnab
                    { SurvivorEntryId = newEntryId (); SurvivorYnabTransactionId = "ynab-bleibt"
                      AbsorbedYnabTransactionId = "ynab-weg"; SurvivorPayee = None; SurvivorDate = inWindow })
            let waiting = importedOn anchor account inWindow "Wartend"
            appendOn anchor waiting IngImport (EntryHeldAsPossibleDuplicate held)
            let unlinked = importedOn anchor account inWindow "Nicht verknüpft"
            importedOn anchor account (DateTime(2026, 11, 30)) "Vor dem Fenster" |> ignore
            importedOn anchor (newLedgerAccountId ()) inWindow "Anderes Konto" |> ignore

            let candidates = Ledger.Persistence.loadDuplicateCandidatesOn anchor account (DateTime(2026, 12, 1))

            Expect.equal
                (candidates |> List.map (fun c -> c.EntryId) |> Set.ofList)
                (Set.ofList [ waiting; unlinked ])
                "nur die wartende und die nicht verknüpfte"
            Expect.isTrue (candidates |> List.forall (fun c -> not c.LinkedToYnab)) "beide nicht mit YNAB verknüpft"

        testCase "eine mit YNAB verknüpfte Buchung genau am ersten Tag des Fensters zählt mit, mit Übertrag, Gegenbuchung, Memo und allen import_id-Verknüpfungen" <| fun () ->
            let anchor, _ = isolatedLedgerDb ()
            use _anchor = anchor
            let account = newLedgerAccountId ()
            let entryId = newEntryId ()
            let counterpart = newEntryId ()
            let transferAccount = YnabAccountId (Guid.NewGuid())
            appendOn anchor entryId YnabMirror (
                EntryObservedInYnab
                    { AccountId = account; YnabTransactionId = $"ynab-{Guid.NewGuid():N}"; ImportId = Some "BB:ERFUNDEN"
                      Date = DateTime(2026, 12, 1); Amount = eur -25.5m; Payee = Some "Transfer : Tagesgeld"
                      Memo = Some "Umbuchung, Ref: ERFUNDEN"; Category = None; Splits = []; Cleared = Uncleared
                      TransferAccountId = Some transferAccount; TransferYnabTransactionId = None; Approved = true
                      FlagColor = None; FlagName = None })
            // Die Ersatz-import_id kommt als zweite Verknüpfung dazu, die Gegenbuchung über den Spiegel.
            appendOn anchor entryId UserInBb (
                EntryReplacementSentToYnab { OldYnabTransactionId = "ynab-alt-erfunden"; NewImportId = "BB:ERFUNDEN:r1" })
            appendOn anchor entryId YnabMirror (
                EntryTransferCounterpartObservedInYnab
                    { CounterpartEntryId = counterpart; CounterpartYnabTransactionId = "ynab-gegen-erfunden" })

            match Ledger.Persistence.loadDuplicateCandidatesOn anchor account (DateTime(2026, 12, 1)) with
            | [ c ] ->
                Expect.equal
                    (c.EntryId, c.Date.Date, c.Amount, c.Payee, c.Memo, List.sort c.ImportIds, c.TransferAccountId, c.TransferEntryId, c.LinkedToYnab)
                    (entryId, DateTime(2026, 12, 1), eur -25.5m, Some "Transfer : Tagesgeld", Some "Umbuchung, Ref: ERFUNDEN",
                     [ "BB:ERFUNDEN"; "BB:ERFUNDEN:r1" ], Some transferAccount, Some counterpart, true)
                    "der Stand der Buchung"
            | other -> failtestf "eine Buchung erwartet, waren %A" other
    ]

[<Tests>]
let comparisonTableTests =
    testList "Tabelle der Schattenprüfung" [
        testCase "initializeDatabase läuft auf einer Datenbank mit der Tabelle erneut ohne Fehler, die Zeilen bleiben" <| fun () ->
            use conn = new SqliteConnection("Data Source=:memory:")
            Persistence.initializeDatabaseOn conn
            Persistence.DuplicateComparisons.recordOn conn [ comparison "BB:WIEDERHOLT" ]
            Persistence.initializeDatabaseOn conn
            match rowsOf conn "BB:WIEDERHOLT" with
            | [ row ] ->
                Expect.equal
                    (row.session_id, row.target, row.ynab_verdict, row.ledger_verdict, row.ynab_transaction_id, row.entry_id, row.``class``)
                    ("sitzung-erfunden", "Comdirect", "unsicheres Duplikat", "kein Duplikat", "ynab-erfunden", null, "Spiegel zurück")
                    "die Zeile steht unverändert"
            | other -> failtestf "eine Zeile erwartet, waren %A" other
    ]

[<Tests>]
let liveWiringTests =
    // Geteilt: die In-Memory-DB. Je Fall eigenes Kassenbuch-Konto und eigene import_id.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Schattenprüfung am Server angeschlossen" [
        testCase "Comdirect und ING prüfen über die Schattenprüfung des Servers" <| fun () ->
            Expect.isTrue (obj.ReferenceEquals(Server.Api.liveImportPorts.DuplicateShadow, Server.Api.liveDuplicateShadow)) "Comdirect"
            let ing = Server.Api.liveIngImportPorts ()
            Expect.isTrue (obj.ReferenceEquals(ing.Import.DuplicateShadow, Server.Api.liveDuplicateShadow)) "ING"

        testCase "die Schattenprüfung des Servers liest die Kandidaten aus dem Kassenbuch und schreibt die Zeilen in die Tabelle" <| fun () ->
            Persistence.initializeDatabase ()
            Ledger.Persistence.initializeLedgerSchema ()
            use conn = Persistence.getConnection ()
            conn.Open()
            let account = newLedgerAccountId ()
            let entryId = importedOn conn account (DateTime(2026, 12, 2)) "Laden"
            let shadow = Server.Api.liveDuplicateShadow
            let candidates = shadow.LoadCandidates account (DateTime(2026, 12, 1)) |> run
            Expect.equal (candidates |> List.map (fun c -> c.EntryId)) [ entryId ] "Kandidat aus dem Kassenbuch"
            let importId = $"BB:LIVE{Guid.NewGuid():N}"
            shadow.Record [ comparison importId ] |> run
            Expect.equal (rowsOf conn importId |> List.map (fun r -> r.``class``)) [ "Spiegel zurück" ] "Zeile in der Tabelle"

        testCase "die Ziele des Servers heißen Comdirect, ING Girokonto und ING Extra-Konto" <| fun () ->
            let setting _ = async.Return None
            let ingAccount kind =
                { Iban = "DE00000000000000000000"; Label = "erfunden"; Kind = kind
                  YnabAccountId = YnabAccountId (Guid.NewGuid()); StartDate = DateTime(2026, 12, 1) }
            Expect.equal
                [ Server.Api.liveImportPorts.Target.Name
                  (Server.Api.liveIngImportTargetWith setting (ingAccount IngGiro)).Name
                  (Server.Api.liveIngImportTargetWith setting (ingAccount IngExtra)).Name ]
                [ "Comdirect"; "ING Girokonto"; "ING Extra-Konto" ]
                "Namen in Log und Tabelle"
    ]

[<Tests>]
let liveSessionTests =
    // Geteilt: die Sitzung im Speicher des Servers (`SyncSessionManager`), prozessweit. Der Fall startet und räumt sie,
    // darum allein.
    testSequenced <| testList "Schattenprüfung: Sitzung des Servers" [
        testCase "die Schattenprüfung des Servers trägt die laufende Sitzung des Abrufs" <| fun () ->
            let session = Server.SyncSessionManager.startNewSession ()
            try
                Expect.equal
                    (Server.Api.liveDuplicateShadow.CurrentSession () |> Option.map (fun s -> s.Id))
                    (Some session.Id)
                    "dieselbe Sitzung wie der Abruf"
            finally
                Server.SyncSessionManager.clearSession ()
    ]
