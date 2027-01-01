/// Erwartete Einnahmen hinterlegen, ändern, entfernen und mit ihrem Stand lesen (Context `budgeting`, budgeting-sctz7,
/// ADR 0127). Zustand, kein Ereignis (ADR 0083): die Befehle schreiben nur `budget_expected_incomes`, nie `events` und
/// nichts im Kassenbuch. Ob das Geld da ist, leitet jedes Lesen aus dem Kassenbuch ab (`Domain.expectedIncomeViews`).
module Server.Budgeting.ExpectedIncomes

open System
open Microsoft.Data.Sqlite
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting.Domain

// Nur der Grund: die Karte setzt „… konnten nicht geladen werden“ davor.
[<Literal>]
let ExpectedIncomesUnreadableText = "Datenbankfehler, der Grund steht im Server-Log."

[<Literal>]
let IncomeCandidatesUnreadableText = "Datenbankfehler, der Grund steht im Server-Log."

[<Literal>]
let ExpectedIncomeNotSavedText = "Einnahme nicht gespeichert, bitte noch einmal versuchen."

[<Literal>]
let ExpectedIncomeNotRemovedText = "Einnahme nicht entfernt, bitte noch einmal versuchen."

/// Die Buchungen des laufenden Monats und der `monthsBefore` davor auf Konten im Budget, ohne gelöschte.
let private entriesSince (monthsBefore: int) (today: DateOnly) : Async<Ledger.Domain.Entry list> =
    let thisMonth = DateTime(today.Year, today.Month, 1)
    Ledger.Persistence.loadEntriesBetween OnlyBudgetAccounts None (thisMonth.AddMonths -monthsBefore) (thisMonth.AddMonths(1).AddDays -1.0)

/// Mit dem vorigen Monat: er zeigt den letzten Eingang und steht zur Auswahl.
let private recentEntries = entriesSince 1

/// Für die offene Summe zählt nur der laufende Monat.
let currentEntries : DateOnly -> Async<Ledger.Domain.Entry list> = entriesSince 0

let private viewsWith
    (connect: unit -> SqliteConnection)
    (entriesOf: DateOnly -> Async<Ledger.Domain.Entry list>)
    (today: DateOnly)
    : Async<Result<ExpectedIncomeView list, string>> =
    async {
        try
            use conn = connect ()
            match Budgeting.Persistence.loadExpectedIncomesOn conn with
            | [] -> return Ok []
            | incomes ->
                let! entries = entriesOf today
                return Ok (expectedIncomeViews today entries incomes)
        with ex ->
            Budgeting.Persistence.logReadFailure "Erwartete Einnahmen lesen" ex.Message
            return Error ExpectedIncomesUnreadableText
    }

/// Die erwarteten Einnahmen mit ihrem Stand am Berliner Tag `today`. Ohne hinterlegte liest BB das Kassenbuch nicht.
let expectedIncomesWith (connect: unit -> SqliteConnection) (today: DateOnly) : Async<Result<ExpectedIncomeView list, string>> =
    viewsWith connect recentEntries today

/// Trägt die offene Summe (`Domain.openExpectedIncome`) in den gelesenen Monat der Budget-Seite ein, nur im laufenden.
/// Sind die Einnahmen oder ihre Buchungen (`entriesOf`, in der Produktion `currentEntries`) nicht lesbar, kommt der Monat ohne
/// sie, ein Minus bleibt dann rot (budgeting-wht0m). `timer` misst das Lesen als `einnahmen`.
let withOpenExpectedIncome
    (timer: ReadTiming.ReadTimer)
    (connect: unit -> SqliteConnection)
    (entriesOf: DateOnly -> Async<Ledger.Domain.Entry list>)
    (today: DateOnly)
    (read: Async<Result<BudgetMonth, string>>)
    : Async<Result<BudgetMonth, string>> =
    async {
        match! read with
        | Ok month when month.Month = currentMonthKey today ->
            match! timer.Time "einnahmen" (fun () -> viewsWith connect entriesOf today) with
            | Ok views -> return Ok { month with OpenExpectedIncome = openExpectedIncome views }
            | Error reason ->
                Budgeting.Persistence.logBestEffortFailure $"Offene Summe für {month.Month} lesen" reason
                return Ok month
        | other -> return other
    }

/// Die Eingänge, aus denen eine erwartete Einnahme werden kann (`Domain.incomeCandidates`).
let incomeCandidatesWith (connect: unit -> SqliteConnection) (today: DateOnly) : Async<Result<IncomeCandidate list, string>> =
    async {
        try
            use conn = connect ()
            let stored = Budgeting.Persistence.loadExpectedIncomesOn conn
            let! entries = recentEntries today
            let! accounts = Ledger.Persistence.loadAccounts ()
            let names = accounts |> List.map (fun a -> a.Id, a.Name) |> Map.ofList
            return Ok (incomeCandidates names stored entries)
        with ex ->
            Budgeting.Persistence.logReadFailure "Eingänge für erwartete Einnahmen lesen" ex.Message
            return Error IncomeCandidatesUnreadableText
    }

/// Legt eine erwartete Einnahme an oder ändert sie (`Validation.validateExpectedIncome`). Prüfen und Schreiben laufen in
/// einer Transaktion: zwei Geräte legen zum selben Payee keine zwei an. Eine Ablehnung schreibt nichts.
let saveExpectedIncomeWith
    (connect: unit -> SqliteConnection)
    (now: DateTime)
    (save: ExpectedIncomeSave)
    : Async<Result<unit, string list>> =
    async {
        try
            use conn = connect ()
            if conn.State <> Data.ConnectionState.Open then conn.Open()
            use tx = conn.BeginTransaction()
            match Server.Validation.validateExpectedIncome (Budgeting.Persistence.loadExpectedIncomesIn conn tx) save with
            | Error errors -> return Error errors
            | Ok income ->
                Budgeting.Persistence.saveExpectedIncomeIn conn tx income now
                tx.Commit()
                return Ok ()
        with ex ->
            eprintfn "Erwartete Einnahme speichern gescheitert: %s" ex.Message
            return Error [ ExpectedIncomeNotSavedText ]
    }

/// Entfernt eine erwartete Einnahme. Eine unbekannte ist Ok: sie ist schon weg.
let removeExpectedIncomeWith (connect: unit -> SqliteConnection) (id: Guid) : Async<Result<unit, string>> =
    async {
        try
            use conn = connect ()
            Budgeting.Persistence.deleteExpectedIncomeOn conn id
            return Ok ()
        with ex ->
            eprintfn "Erwartete Einnahme entfernen gescheitert: %s" ex.Message
            return Error ExpectedIncomeNotRemovedText
    }
