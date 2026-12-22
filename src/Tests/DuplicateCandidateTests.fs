module Tests.DuplicateCandidateTests

// Duplikatprüfung des Abrufs gegen das Kassenbuch (banking-import-sw1zc, banking-import-rw1j5, ADR 0110): die
// Kandidaten aus dem Kassenbuch, die stehengebliebene Tabelle `import_duplicate_comparisons` und der Live-Anschluss in
// `Api.fs`. Den Ablauf im Abruf prüfen `BankImportTests` (Comdirect) und `IngImportTests` (beide ING-Konten), das Urteil
// `DuplicateDetectionTests`.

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
            appendOn anchor discarded romanInBb (EntryDiscardedAsDuplicateInBb { MatchedYnabTransactionId = None; MatchedEntryId = None })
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
            Expect.isTrue (candidates |> List.forall (fun c -> c.YnabTransactionId.IsNone)) "beide nicht mit YNAB verknüpft"

        testCase "eine mit YNAB verknüpfte Buchung genau am ersten Tag des Fensters zählt mit, mit Übertrag, Gegenbuchung, Memo und allen import_id-Verknüpfungen" <| fun () ->
            let anchor, _ = isolatedLedgerDb ()
            use _anchor = anchor
            let account = newLedgerAccountId ()
            let entryId = newEntryId ()
            let counterpart = newEntryId ()
            let transferAccount = LedgerAccountId (Guid.NewGuid())
            let ynabId = $"ynab-{Guid.NewGuid():N}"
            appendOn anchor entryId YnabMirror (
                EntryObservedInYnab
                    { AccountId = account; YnabTransactionId = ynabId; ImportId = Some "BB:ERFUNDEN"
                      Date = DateTime(2026, 12, 1); Amount = eur -25.5m; Payee = Some "Transfer : Tagesgeld"
                      Memo = Some "Umbuchung, Ref: ERFUNDEN"; Category = None; Splits = []; Cleared = Uncleared
                      TransferAccountId = Some transferAccount; TransferYnabTransactionId = None; Approved = true
                      FlagColor = None; FlagName = None })
            // Die Ersatz-import_id kommt als zweite Verknüpfung dazu, die Gegenbuchung über den Spiegel.
            appendOn anchor entryId romanInBb (
                EntryReplacementSentToYnab { OldYnabTransactionId = "ynab-alt-erfunden"; NewImportId = "BB:ERFUNDEN:r1" })
            appendOn anchor entryId YnabMirror (
                EntryTransferCounterpartObservedInYnab
                    { CounterpartEntryId = counterpart; CounterpartYnabTransactionId = "ynab-gegen-erfunden" })

            match Ledger.Persistence.loadDuplicateCandidatesOn anchor account (DateTime(2026, 12, 1)) with
            | [ c ] ->
                Expect.equal
                    (c.EntryId, c.Date.Date, c.Amount, c.Payee, c.Memo, List.sort c.ImportIds, c.TransferAccountId, c.TransferEntryId, c.YnabTransactionId)
                    (entryId, DateTime(2026, 12, 1), eur -25.5m, Some "Transfer : Tagesgeld", Some "Umbuchung, Ref: ERFUNDEN",
                     [ "BB:ERFUNDEN"; "BB:ERFUNDEN:r1" ], Some transferAccount, Some counterpart, Some ynabId)
                    "der Stand der Buchung"
            | other -> failtestf "eine Buchung erwartet, waren %A" other

        // Review-Lauf banking-import-rw1j5: Nach einem Ersatz in YNAB trägt die Buchung die alte Id als `ynab` und als
        // `ynabsuperseded`. Die Wartemarke muss die neue Id tragen, auch wenn die alte lexikalisch vorne liegt.
        testCase "nach einem Ersatz in YNAB trägt der Kandidat die neue YNAB-Id, nicht die abgelöste" <| fun () ->
            let anchor, _ = isolatedLedgerDb ()
            use _anchor = anchor
            let account = newLedgerAccountId ()
            let entryId = newEntryId ()
            let suffix = Guid.NewGuid().ToString("N")
            let oldId, newId = $"ynab-a-{suffix}", $"ynab-b-{suffix}"
            appendOn anchor entryId YnabMirror (
                EntryObservedInYnab
                    { AccountId = account; YnabTransactionId = oldId; ImportId = None
                      Date = DateTime(2026, 12, 2); Amount = eur -9.99m; Payee = Some "Laden"
                      Memo = None; Category = None; Splits = []; Cleared = Uncleared
                      TransferAccountId = None; TransferYnabTransactionId = None; Approved = true
                      FlagColor = None; FlagName = None })
            appendOn anchor entryId romanInBb (
                EntryReplacedInYnab { OldYnabTransactionId = oldId; NewYnabTransactionId = newId; NewImportId = None })

            match Ledger.Persistence.loadDuplicateCandidatesOn anchor account (DateTime(2026, 12, 1)) with
            | [ c ] -> Expect.equal c.YnabTransactionId (Some newId) "die neue YNAB-Id"
            | other -> failtestf "eine Buchung erwartet, waren %A" other

        // Review-Lauf banking-import-rw1j5: Bei mehreren passenden Buchungen gewinnt der erste Kandidat. Die Reihenfolge
        // legt die Abfrage fest (Datum, dann Id), nicht der Abfrageplan von SQLite.
        testCase "die Kandidaten kommen nach Datum sortiert, unabhängig von der Reihenfolge des Erfassens" <| fun () ->
            let anchor, _ = isolatedLedgerDb ()
            use _anchor = anchor
            let account = newLedgerAccountId ()
            let later = importedOn anchor account (DateTime(2026, 12, 3)) "Später"
            let earlier = importedOn anchor account (DateTime(2026, 12, 2)) "Früher"
            let candidates = Ledger.Persistence.loadDuplicateCandidatesOn anchor account (DateTime(2026, 12, 1))
            Expect.equal (candidates |> List.map (fun c -> c.EntryId)) [ earlier; later ] "früheres Datum zuerst"

        // banking-import-rw1j5: die Wartemarke trägt die Kategorie des Treffers, der Order-ID-Vorschlag seine
        // Kategorie-Id. Eine Split-Buchung hat keine.
        testCase "eine kategorisierte Buchung trägt Kategorie-Id und Name, eine Split-Buchung keine" <| fun () ->
            let anchor, _ = isolatedLedgerDb ()
            use _anchor = anchor
            let account = newLedgerAccountId ()
            let categoryId = Guid.NewGuid()
            let category = Some { CategoryId = YnabCategoryId categoryId; CategoryName = "Elektronik" }
            let observe (entryId: EntryId) (splits: TransactionSplit list) =
                appendOn anchor entryId YnabMirror (
                    EntryObservedInYnab
                        { AccountId = account; YnabTransactionId = $"ynab-{Guid.NewGuid():N}"; ImportId = None
                          Date = DateTime(2026, 12, 2); Amount = eur -20m; Payee = Some "AMAZON"
                          Memo = Some "Bestellung 302-1234567-7654321"; Category = category; Splits = splits; Cleared = Uncleared
                          TransferAccountId = None; TransferYnabTransactionId = None; Approved = true
                          FlagColor = None; FlagName = None })
            let plain, split = newEntryId (), newEntryId ()
            observe plain []
            observe split [ { Target = Uncategorized; Amount = eur -12m; Memo = None }; { Target = Uncategorized; Amount = eur -8m; Memo = None } ]
            let candidates = Ledger.Persistence.loadDuplicateCandidatesOn anchor account (DateTime(2026, 12, 1))
            let categoryOf entryId =
                candidates |> List.find (fun c -> c.EntryId = entryId) |> fun c -> c.CategoryId, c.CategoryName
            Expect.equal (categoryOf plain) (Some (categoryId.ToString()), Some "Elektronik") "kategorisiert"
            Expect.equal (categoryOf split) (None, None) "Split ohne Kategorie"
    ]

[<Tests>]
let comparisonTableTests =
    testList "Tabelle der früheren Schattenprüfung" [
        // banking-import-rw1j5: nichts schreibt mehr in die Tabelle, das Schema legt sie weiter an (bestehende
        // Datenbanken unverändert, Entscheidung Roman 2026-12-11).
        testCase "initializeDatabase legt die Tabelle weiter an, auch erneut ohne Fehler" <| fun () ->
            use conn = new SqliteConnection("Data Source=:memory:")
            Persistence.initializeDatabaseOn conn
            Persistence.initializeDatabaseOn conn
            let tables =
                conn.Query<string>("SELECT name FROM sqlite_master WHERE type = 'table' AND name = 'import_duplicate_comparisons'")
                |> List.ofSeq
            Expect.equal tables [ "import_duplicate_comparisons" ] "die Tabelle steht"
    ]

[<Tests>]
let liveWiringTests =
    // Geteilt: die In-Memory-DB. Je Fall eigenes Kassenbuch-Konto.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Duplikatprüfung am Server angeschlossen" [
        // Test-Doktrin Punkt 3: der Live-Port `DuplicateCandidates` von Comdirect (`liveImportPorts`) und ING
        // (`liveIngImportPorts().Import`) liest das Kassenbuch.
        testCase "Comdirect und ING lesen die Kandidaten aus dem Kassenbuch des Servers" <| fun () ->
            Persistence.initializeDatabase ()
            Ledger.Persistence.initializeLedgerSchema ()
            use conn = Persistence.getConnection ()
            conn.Open()
            let account = newLedgerAccountId ()
            let entryId = importedOn conn account (DateTime(2026, 12, 2)) "Laden"
            let comdirect = Server.Api.liveImportPorts.DuplicateCandidates account (DateTime(2026, 12, 1)) |> run
            Expect.equal (comdirect |> List.map (fun c -> c.EntryId)) [ entryId ] "Comdirect: Kandidat aus dem Kassenbuch"
            let ing = (Server.Api.liveIngImportPorts ()).Import.DuplicateCandidates account (DateTime(2026, 12, 1)) |> run
            Expect.equal (ing |> List.map (fun c -> c.EntryId)) [ entryId ] "ING: Kandidat aus dem Kassenbuch"
    ]
