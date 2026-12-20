module Tests.LedgerMonthSumsTests

// ledger-w3n8d, ADR 0107: zwei Monatsabfragen des Kassenbuchs. Je Monat die Summe unkategorisierter Buchungen und
// Split-Zeilen (Vortrag und Zu verteilen der Kette ab dem Anker), je Monatsende die Summe aller Kontosalden (seit
// budgeting-tehy1 ohne Aufrufer in der Produktion, die Kontrollsumme des Ketten-Rücktests ist entfallen).
// Gegen In-Memory-SQLite; die Jahre 2043 und 2044 gehören nur diesen Tests. Alle Zahlen und Namen sind erfunden.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private run (a: Async<'T>) = Async.RunSynchronously a
let private utc (y: int) (m: int) (d: int) = DateTime(y, m, d, 0, 0, 0, DateTimeKind.Utc)
let private month (y: int) (m: int) = DateTime(y, m, 1)

let private observed (date: DateTime) (amount: decimal) : EntryObservedInYnabPayload = {
    AccountId = LedgerAccountId (Guid.NewGuid())
    YnabTransactionId = $"ynab-w3n8d-{Guid.NewGuid()}"
    ImportId = None
    Date = date
    Amount = eur amount
    Payee = Some "Empfänger W3n8d"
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

let private event (occurredAt: DateTime) (body: LedgerEventBody) (entryId: EntryId) : LedgerEvent =
    { EntryId = entryId; OccurredAt = occurredAt; Actor = YnabMirror; Body = body }

let private observedEvent (payload: EntryObservedInYnabPayload) (entryId: EntryId) : LedgerEvent =
    event (utc 2044 6 1) (EntryObservedInYnab payload) entryId

/// Legt eine Buchung an und gibt ihre Id zurück.
let private seed (events: EntryId -> LedgerEvent list) : EntryId =
    let id = newEntryId ()
    appendAndApply (events id) |> run
    id

let private seedObserved (payload: EntryObservedInYnabPayload) : EntryId =
    seed (fun e -> [ observedEvent payload e ])

let private category (name: string) : CategoryRef =
    { CategoryId = YnabCategoryId (Guid.NewGuid()); CategoryName = name }

let private initialize () =
    Persistence.initializeDatabase ()
    Ledger.Persistence.initializeLedgerSchema ()

[<Tests>]
let ledgerMonthSumsTests =
    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`). Die Summen zählen über alle Konten, Isolation kommt aus
    // den Jahren 2043 und 2044, die nur diese Liste bebucht.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Kassenbuch: Unkategorisiertes je Monat und Salden je Monatsende (SQLite)" [
        testCase "Eine unkategorisierte Buchung zählt, ein Übertrag nicht, ein Monat ohne Buchung steht mit 0 drin" <| fun () ->
            initialize ()
            seedObserved (observed (utc 2043 3 10) -10m) |> ignore
            seedObserved
                { observed (utc 2043 3 12) -200m with
                    TransferAccountId = Some (Shared.Domain.LedgerAccountId (Guid.NewGuid()))
                    TransferYnabTransactionId = Some "gegenbuchung-w3n8d" }
            |> ignore
            seedObserved { observed (utc 2043 3 14) -33m with Category = Some (category "Kategorie A W3n8d") } |> ignore

            let result = Ledger.QueryHandlers.getUncategorizedByMonth [ month 2043 3; month 2043 4 ] |> run
            Expect.equal result [ month 2043 3, eur -10m; month 2043 4, eur 0m ] "nur die unkategorisierte Buchung"

        // Review-Fund nach budgeting-wbvzn: die Kandidaten luden jeden Übertrag ohne Kategorie, auch ohne Konto außerhalb
        // des Budgets, wo er nie zählt. Ohne Schalter bleibt die Abfrage wie vor wbvzn.
        testCase "Ein Übertrag ohne Kategorie ist nur mit dem Schalter für Überträge ein Kandidat des Unkategorisierten" <| fun () ->
            initialize ()
            let plain = seedObserved (observed (utc 2043 2 10) -10m)
            let transfer =
                seedObserved
                    { observed (utc 2043 2 12) -200m with
                        TransferAccountId = Some (Shared.Domain.LedgerAccountId (Guid.NewGuid()))
                        TransferYnabTransactionId = Some "gegenbuchung-w3n8d-kandidat" }
            let candidates withTransfers =
                loadUncategorizedCandidates withTransfers (utc 2043 2 1) (utc 2043 2 28) |> run |> List.map (fun e -> e.Id) |> Set.ofList
            Expect.equal (candidates false) (Set.ofList [ plain ]) "ohne Schalter nur die Buchung ohne Kategorie"
            Expect.equal (candidates true) (Set.ofList [ plain; transfer ]) "mit Schalter auch der Übertrag"

        testCase "Eine unkategorisierte Split-Zeile zählt mit ihrem Anteil, eine in YNAB gelöschte Buchung nicht" <| fun () ->
            initialize ()
            let food = category "Kategorie B W3n8d"
            seedObserved
                { observed (utc 2043 5 3) -70m with
                    Category = Some (category "Split")
                    Splits =
                        [ { Target = ToCategory (food.CategoryId, food.CategoryName); Amount = eur -6m; Memo = None }
                          { Target = Uncategorized; Amount = eur -4m; Memo = None }
                          { Target = ToTransfer (LedgerAccountId (Guid.NewGuid()), "Bargeld"); Amount = eur -60m; Memo = None } ] }
            |> ignore
            seed (fun e ->
                [ observedEvent (observed (utc 2043 5 8) -99m) e
                  event (utc 2044 6 2) EntryDeletionObservedInYnab e ])
            |> ignore
            // Erstattung ohne Kategorie mindert die Summe.
            seedObserved (observed (utc 2043 5 20) 1.5m) |> ignore

            let result = Ledger.QueryHandlers.getUncategorizedByMonth [ month 2043 5 ] |> run
            Expect.equal result [ month 2043 5, eur -2.5m ] "Split-Anteil -4, Erstattung +1,5, gelöschte fehlt"

        testCase "Eine im Folgemonat kategorisierte Buchung fehlt danach im Unkategorisierten ihres Monats und zählt in der Kategorie" <| fun () ->
            initialize ()
            let household = category "Kategorie C W3n8d"
            let (YnabCategoryId householdId) = household.CategoryId
            let entry = seedObserved (observed (utc 2043 10 28) -25m)
            let october = [ month 2043 10 ]

            Expect.equal
                (Ledger.QueryHandlers.getUncategorizedByMonth october |> run)
                [ month 2043 10, eur -25m ]
                "vor dem Kategorisieren"
            Expect.isNone
                (Ledger.QueryHandlers.getMonthlyActivityByCategory [ householdId ] october |> run |> Map.tryFind householdId)
                "Kategorie vorher ohne Aktivität"

            appendAndApply
                [ event
                      (utc 2043 11 4)
                      (EntryCategorizationChangeObservedInYnab
                          { OldCategory = None; NewCategory = Some household; OldSplits = []; NewSplits = [] })
                      entry ]
            |> run

            Expect.equal
                (Ledger.QueryHandlers.getUncategorizedByMonth october |> run)
                [ month 2043 10, eur 0m ]
                "nach dem Kategorisieren im November"
            Expect.equal
                (Ledger.QueryHandlers.getMonthlyActivityByCategory [ householdId ] october |> run |> Map.tryFind householdId)
                (Some [ month 2043 10, eur -25m ])
                "die Aktivität der Kategorie im Oktober trägt den Betrag"

        testCase "Der Saldo zum Monatsende zählt alle Konten bis einschließlich des letzten Tags, keine späteren und keine gelöschten" <| fun () ->
            initialize ()
            seedObserved (observed (utc 2044 1 31) 100m) |> ignore
            seedObserved (observed (utc 2044 2 1) -30m) |> ignore
            seedObserved { observed (utc 2044 2 29) -5m with Category = Some (category "Kategorie D W3n8d") } |> ignore
            seedObserved (observed (utc 2044 3 1) -1000m) |> ignore
            seed (fun e ->
                [ observedEvent (observed (utc 2044 2 10) -7m) e
                  event (utc 2044 6 2) EntryDeletionObservedInYnab e ])
            |> ignore

            // Die Buchungen anderer Tests vor 2044 stecken in jedem Saldo; die Unterschiede zwischen den Monaten
            // gehören nur diesem Test.
            let result =
                Ledger.QueryHandlers.getAccountBalancesAtMonthEnds [ month 2044 2; month 2043 12; month 2044 1 ] |> run
            Expect.equal (result |> List.map fst) [ month 2043 12; month 2044 1; month 2044 2 ] "je Monat eine Zeile, aufsteigend"
            let amounts = result |> List.map (fun (_, m) -> m.Amount)
            Expect.equal (amounts.[1] - amounts.[0]) 100m "Januar zählt den 31."
            Expect.equal (amounts.[2] - amounts.[1]) -35m "Februar zählt den 1. und den 29., nicht den 1. März und nicht die gelöschte"
    ]

[<Tests>]
let uncategorizedShareTests =
    let entryOf (payload: EntryObservedInYnabPayload) : Entry =
        let id = newEntryId ()
        match replay [ observedEvent payload id ] with
        | Some entry -> entry
        | None -> failtest "Buchung erwartet"
    let split (target: SplitTarget) (amount: decimal) = { Target = target; Amount = eur amount; Memo = None }
    let transfer () = ToTransfer (LedgerAccountId (Guid.NewGuid()), "Bargeld")
    testList "Kassenbuch: unkategorisierter Anteil einer Buchung" [
        testCase "Eine Buchung mit aufgelöster Gegenbuchung hat keinen unkategorisierten Anteil" <| fun () ->
            let entry = { entryOf (observed (utc 2043 7 1) -10m) with TransferEntryId = Some (newEntryId ()) }
            Expect.isNone (uncategorizedShare entry) "Übertrag"

        testCase "Eine Buchung mit Übertragskonto ohne aufgelöste Gegenbuchung hat keinen unkategorisierten Anteil" <| fun () ->
            let entry = { entryOf (observed (utc 2043 7 1) -10m) with TransferAccountId = Some (Shared.Domain.LedgerAccountId (Guid.NewGuid())) }
            Expect.isNone (uncategorizedShare entry) "Übertrag"

        testCase "Ein Split nur aus Übertrags- und Kategorie-Zeilen hat keinen unkategorisierten Anteil" <| fun () ->
            let food = category "Kategorie E W3n8d"
            let entry =
                entryOf
                    { observed (utc 2043 7 1) -10m with
                        Splits = [ split (ToCategory (food.CategoryId, food.CategoryName)) -4m; split (transfer ()) -6m ] }
            Expect.isNone (uncategorizedShare entry) "keine unkategorisierte Zeile"

        testCase "Zwei unkategorisierte Split-Zeilen zählen mit ihrer Summe" <| fun () ->
            let entry =
                entryOf
                    { observed (utc 2043 7 1) -10m with
                        Splits = [ split Uncategorized -3m; split (transfer ()) -5m; split Uncategorized -2m ] }
            Expect.equal (uncategorizedShare entry) (Some (eur -5m)) "-3 und -2"
    ]

[<Tests>]
let singleCallTests =
    testList "Kassenbuch: Monatssummen in einem Aufruf für alle Monate" [
        testCase "Das Unkategorisierte aller angefragten Monate kommt aus einem Ladeaufruf vom ersten bis zum letzten Tag" <| fun () ->
            let calls = ResizeArray<DateTime * DateTime>()
            let load first last =
                async {
                    calls.Add((first, last))
                    return BudgetBoundary.empty, []
                }
            let result =
                Ledger.QueryHandlers.getUncategorizedByMonthWith load [ DateTime(2043, 6, 15); month 2043 4; month 2043 5 ]
                |> run
            Expect.equal (List.ofSeq calls) [ month 2043 4, DateTime(2043, 6, 30) ] "ein Aufruf über alle Monate"
            Expect.equal (result |> List.map fst) [ month 2043 4; month 2043 5; month 2043 6 ] "je Monat eine Zeile"

        testCase "Die Salden aller Monatsenden kommen aus einem Ladeaufruf bis zum letzten Tag des letzten Monats" <| fun () ->
            let calls = ResizeArray<DateTime>()
            let load last =
                async {
                    calls.Add last
                    return []
                }
            let result =
                Ledger.QueryHandlers.getAccountBalancesAtMonthEndsWith load (fun () -> async.Return []) [ month 2044 2; month 2044 1 ]
                |> run
            Expect.equal (List.ofSeq calls) [ DateTime(2044, 2, 29) ] "ein Aufruf bis zum 29. Februar"
            Expect.equal result [ month 2044 1, eur 0m; month 2044 2, eur 0m ] "ohne Buchung 0"

        testCase "Ohne angefragten Monat wird nichts geladen" <| fun () ->
            let unexpected _ = failwith "kein Ladeaufruf erwartet"
            Expect.equal (Ledger.QueryHandlers.getUncategorizedByMonthWith (fun a b -> unexpected (a, b)) [] |> run) [] "leer"
            Expect.equal (Ledger.QueryHandlers.getAccountBalancesAtMonthEndsWith unexpected unexpected [] |> run) [] "leer"
    ]

// budgeting-hv4t8: die Zahl der Buchungen ohne Kategorie je Monat für die Ursache „Ohne Kategorie“ im Kopf der
// Budget-Seite. Eine Buchung zählt einmal, auch mit mehreren Split-Zeilen ohne Kategorie; kategorisierte Buchungen und
// Überträge zählen nicht; ein Monat ohne steht mit 0 drin.
[<Tests>]
let uncategorizedCountTests =
    let entryOf (payload: EntryObservedInYnabPayload) : Entry =
        let id = newEntryId ()
        match replay [ observedEvent payload id ] with
        | Some entry -> entry
        | None -> failtest "Buchung erwartet"
    let split (target: SplitTarget) (amount: decimal) = { Target = target; Amount = eur amount; Memo = None }
    let food = category "Kategorie Hv4t8"
    testList "Kassenbuch: Zahl der Buchungen ohne Kategorie je Monat" [
        testCase "Ein Split mit zwei Zeilen ohne Kategorie zählt einmal, eine Buchung ohne Kategorie einmal" <| fun () ->
            let splitEntry =
                entryOf { observed (utc 2043 7 3) -10m with Splits = [ split Uncategorized -3m; split (ToCategory (food.CategoryId, food.CategoryName)) -5m; split Uncategorized -2m ] }
            let plain = entryOf (observed (utc 2043 7 9) -4m)
            Expect.equal (Ledger.QueryHandlers.monthlyUncategorizedCount BudgetBoundary.empty [ month 2043 7 ] [ splitEntry; plain ]) [ month 2043 7, 2 ] "zwei Buchungen"

        testCase "Kategorisierte Buchungen und Überträge zählen nicht, ein Monat ohne steht mit 0 drin" <| fun () ->
            let categorized = entryOf { observed (utc 2043 7 3) -10m with Category = Some food }
            let transfer = { entryOf (observed (utc 2043 7 4) -10m) with TransferEntryId = Some (newEntryId ()) }
            let august = entryOf (observed (utc 2043 8 1) -1m)
            Expect.equal
                (Ledger.QueryHandlers.monthlyUncategorizedCount BudgetBoundary.empty [ month 2043 8; month 2043 7; month 2043 9 ] [ categorized; transfer; august ])
                [ month 2043 7, 0; month 2043 8, 1; month 2043 9, 0 ]
                "Juli 0, August 1, September ohne Buchungen 0"

        testCase "Die Zahl aller angefragten Monate kommt aus einem Ladeaufruf vom ersten bis zum letzten Tag" <| fun () ->
            let calls = ResizeArray<DateTime * DateTime>()
            let load first last =
                async {
                    calls.Add((first, last))
                    return BudgetBoundary.empty, [ entryOf (observed (utc 2043 5 20) -1m) ]
                }
            let result = Ledger.QueryHandlers.getUncategorizedCountByMonthWith load [ month 2043 5; month 2043 4 ] |> run
            Expect.equal (List.ofSeq calls) [ month 2043 4, DateTime(2043, 5, 31) ] "ein Aufruf über alle Monate"
            Expect.equal result [ month 2043 4, 0; month 2043 5, 1 ] "je Monat eine Zeile"
            let unexpected _ = failwith "kein Ladeaufruf erwartet"
            Expect.equal (Ledger.QueryHandlers.getUncategorizedCountByMonthWith (fun a b -> unexpected (a, b)) [] |> run) [] "ohne Monat nichts"
    ]
