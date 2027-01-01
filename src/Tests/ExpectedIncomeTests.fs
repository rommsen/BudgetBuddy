module ExpectedIncomeTests

// Erwartete Einnahmen (budgeting-sctz7, ADR 0127): Zustand, kein Ereignis. Der Stand im laufenden Monat und die Auswahl der
// Eingänge rein aus gefalteten Buchungen, die Validierung an der Grenze, Speichern und Lesen mit In-Memory-SQLite und das
// Laden aus dem Kassenbuch. Alle Namen und Beträge sind erfunden.

open System
open Expecto
open Dapper
open Microsoft.Data.Sqlite
open Shared.Domain
open Shared.Budgeting
open Ledger.Domain
open Ledger.Events
open Server.Budgeting.Domain
open Server.Budgeting.ExpectedIncomes

do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

let private run (a: Async<'T>) = Async.RunSynchronously a
let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private utc (y: int) (m: int) (d: int) = DateTime(y, m, d, 0, 0, 0, DateTimeKind.Utc)
let private now = DateTime(2027, 1, 1, 9, 0, 0, DateTimeKind.Utc)

// ============================================
// Bausteine
// ============================================

let private giro = LedgerAccountId (Guid.Parse "dddddddd-0000-0000-0000-000000000001")
let private zuVerteilen : CategoryRef = { CategoryId = YnabCategoryId (Guid.NewGuid()); CategoryName = "Zu verteilen" }

let private observed (payee: string) (date: DateTime) (amount: decimal) : EntryObservedInYnabPayload = {
    AccountId = giro
    YnabTransactionId = $"ynab-sctz7-{Guid.NewGuid()}"
    ImportId = None
    Date = date
    Amount = eur amount
    Payee = Some payee
    Memo = None
    Category = Some zuVerteilen
    Splits = []
    Cleared = Cleared
    TransferAccountId = None
    TransferYnabTransactionId = None
    Approved = true
    FlagColor = None
    FlagName = None
}

let private observedEvent (payload: EntryObservedInYnabPayload) (entryId: EntryId) : LedgerEvent =
    { EntryId = entryId; OccurredAt = now; Actor = YnabMirror; Body = EntryObservedInYnab payload }

/// Die gefaltete Buchung, wie das Kassenbuch sie liefert.
let private entry (payload: EntryObservedInYnabPayload) : Entry =
    match replay [ observedEvent payload (newEntryId ()) ] with
    | Some entry -> entry
    | None -> failtest "Buchung ohne Ereignis"

let private income : ExpectedIncome =
    { Id = Guid.Parse "eeeeeeee-0000-0000-0000-000000000001"
      Name = "Kindergeld"
      Amount = eur 500m
      LatestDay = 20
      Payee = "Familienkasse Süd" }

let private stateOn (day: DateOnly) (entries: Entry list) (income: ExpectedIncome) : ExpectedIncomeState =
    match expectedIncomeViews day entries [ income ] with
    | [ view ] -> view.State
    | views -> failtestf "eine Einnahme erwartet: %A" views

let private arrivedOn (date: DateTime) : ExpectedIncomeState = IncomeArrived { Day = date; Uncategorized = None }

// ============================================
// Der Stand im laufenden Monat
// ============================================

[<Tests>]
let stateTests =
    testList "Erwartete Einnahmen: Stand im laufenden Monat" [
        testCase "Am Tag selbst ist sie offen, am Tag danach ausgeblieben" <| fun () ->
            Expect.equal (stateOn (DateOnly(2027, 1, 1)) [] income) IncomeOpen "am Ersten"
            Expect.equal (stateOn (DateOnly(2027, 1, 20)) [] income) IncomeOpen "am Tag"
            Expect.equal (stateOn (DateOnly(2027, 1, 21)) [] income) IncomeMissed "danach"

        testCase "Mit Tag 31 ist sie am letzten Februartag noch offen" <| fun () ->
            let last = { income with LatestDay = 31 }
            Expect.equal (stateOn (DateOnly(2027, 2, 28)) [] last) IncomeOpen "am 28. Februar"
            Expect.equal (stateOn (DateOnly(2027, 3, 1)) [] last) IncomeOpen "im neuen Monat beginnt sie von vorn"

        testCase "Eine passende Buchung mit anderem Betrag ist gekommen, auch nach dem Tag" <| fun () ->
            let arrived = entry (observed income.Payee (utc 2027 1 24) 487.5m)
            Expect.equal (stateOn (DateOnly(2027, 1, 25)) [ arrived ] income) (arrivedOn (DateTime(2027, 1, 24))) "gekommen"

        testCase "Der Payee passt getrimmt und ohne Groß- und Kleinschreibung, auch mit Umlaut" <| fun () ->
            let shouted = entry (observed " FAMILIENKASSE SÜD " (utc 2027 1 12) 500m)
            Expect.equal (stateOn (DateOnly(2027, 1, 12)) [ shouted ] income) (arrivedOn (DateTime(2027, 1, 12))) "gekommen"
            let other = entry (observed "Familienkasse Nord" (utc 2027 1 12) 500m)
            Expect.equal (stateOn (DateOnly(2027, 1, 12)) [ other ] income) IncomeOpen "ein anderer Payee nicht"

        testCase "Ausgabe, Übertrag und Buchungen anderer Monate passen nicht" <| fun () ->
            let transferTo (payload: EntryObservedInYnabPayload) =
                { payload with TransferAccountId = Some giro; Category = None }
            let entries =
                [ entry (observed income.Payee (utc 2027 1 10) -500m)
                  entry (transferTo (observed income.Payee (utc 2027 1 11) 500m))
                  // Nur die Gegenbuchung ist bekannt, kein Übertragskonto.
                  { entry (observed income.Payee (utc 2027 1 11) 500m) with TransferEntryId = Some (newEntryId ()) }
                  entry (observed income.Payee (utc 2026 12 31) 500m)
                  entry (observed income.Payee (utc 2026 1 12) 500m)
                  entry (observed income.Payee (utc 2027 2 1) 500m) ]
            Expect.equal (stateOn (DateOnly(2027, 1, 12)) entries income) IncomeOpen "offen"

        testCase "Gekommen ohne Kategorie trägt den Betrag der Buchung, eine Kategorie oder Aufteilung nicht" <| fun () ->
            let without = { observed income.Payee (utc 2027 1 12) 487.5m with Category = None }
            let state entries = stateOn (DateOnly(2027, 1, 12)) entries income
            Expect.equal
                (state [ entry without ])
                (IncomeArrived { Day = DateTime(2027, 1, 12); Uncategorized = Some (eur 487.5m) })
                "ohne Kategorie"
            let split =
                { without with
                    Splits = [ { Target = ToCategory (zuVerteilen.CategoryId, zuVerteilen.CategoryName); Amount = eur 487.5m; Memo = None } ] }
            Expect.equal (state [ entry split ]) (arrivedOn (DateTime(2027, 1, 12))) "aufgeteilt"

        testCase "Bei mehreren Buchungen zählt der Tag der ersten, ohne Kategorie ihre Summe" <| fun () ->
            let second = { observed income.Payee (utc 2027 1 14) 100m with Category = None }
            let first = { observed income.Payee (utc 2027 1 12) 400m with Category = None }
            let state entries = stateOn (DateOnly(2027, 1, 15)) entries income
            Expect.equal
                (state [ entry second; entry first ])
                (IncomeArrived { Day = DateTime(2027, 1, 12); Uncategorized = Some (eur 500m) })
                "beide offen"
            Expect.equal
                (state [ entry second; entry { first with Category = Some zuVerteilen } ])
                (IncomeArrived { Day = DateTime(2027, 1, 12); Uncategorized = Some (eur 100m) })
                "nur die ohne Kategorie"
            let split =
                { second with
                    Splits =
                        [ { Target = ToCategory (zuVerteilen.CategoryId, zuVerteilen.CategoryName); Amount = eur 70m; Memo = None }
                          { Target = Uncategorized; Amount = eur 30m; Memo = None } ] }
            Expect.equal
                (state [ entry split ])
                (IncomeArrived { Day = DateTime(2027, 1, 14); Uncategorized = Some (eur 30m) })
                "von einer Aufteilung die Zeile ohne Kategorie"

        // Ihr Geld steht vielleicht schon unter der anderen Buchung da: gekommen ja, noch erwartet nein.
        testCase "Eine Buchung, die als mögliches Duplikat wartet, zählt nicht zur Summe ohne Kategorie" <| fun () ->
            let held : EntryHeldAsPossibleDuplicatePayload =
                { Reason = "Gleicher Betrag"; MatchYnabTransactionId = ""; MatchEntryId = None
                  Match = { Date = utc 2027 1 12; Amount = eur 500m; Payee = None; CategoryName = None } }
            let waiting day = { entry { observed income.Payee (utc 2027 1 day) 500m with Category = None } with PossibleDuplicate = Some held; LinkedToYnab = false }
            let state entries = stateOn (DateOnly(2027, 1, 15)) entries income
            Expect.equal (state [ waiting 12 ]) (arrivedOn (DateTime(2027, 1, 12))) "allein"
            let real = entry { observed income.Payee (utc 2027 1 12) 500m with Category = None }
            Expect.equal
                (state [ real; waiting 13 ])
                (IncomeArrived { Day = DateTime(2027, 1, 12); Uncategorized = Some (eur 500m) })
                "neben der echten: einmal"

        testCase "Der letzte Eingang kommt aus der jüngsten passenden Buchung, auch aus dem Vormonat" <| fun () ->
            let entries =
                [ entry (observed income.Payee (utc 2026 12 11) 500m)
                  entry (observed income.Payee (utc 2026 12 14) 500m)
                  entry (observed "Beispiel GmbH" (utc 2026 12 23) 2900m) ]
            let lastOf entries = (expectedIncomeViews (DateOnly(2027, 1, 1)) entries [ income ]).Head.LastArrival
            Expect.equal (lastOf entries) (Some (DateTime(2026, 12, 14))) "aus dem Dezember"
            Expect.isNone (lastOf []) "nie gekommen"

        testCase "Die Liste ist nach Tag sortiert, dann nach Name" <| fun () ->
            let named name day = { income with Id = Guid.NewGuid(); Name = name; LatestDay = day; Payee = name }
            let views = expectedIncomeViews (DateOnly(2027, 1, 1)) [] [ named "Miete" 5; named "Untermiete" 3; named "garage" 5 ]
            Expect.equal (views |> List.map (fun v -> v.Income.Name)) [ "Untermiete"; "garage"; "Miete" ] "Folge"
    ]

// ============================================
// Die offene Summe (budgeting-wht0m)
// ============================================

[<Tests>]
let openSumTests =
    let named payee amount day = { income with Id = Guid.NewGuid(); Name = payee; Payee = payee; Amount = eur amount; LatestDay = day }
    let sumOn day entries incomes = expectedIncomeViews (DateOnly(2027, 1, day)) entries incomes |> openExpectedIncome
    testList "Erwartete Einnahmen: offene Summe" [
        testCase "Alle offenen zählen mit ihrem Betrag, ausgebliebene nicht" <| fun () ->
            let incomes = [ named "Familienkasse" 500m 20; named "Untermiete" 60m 5; named "Garage" 45.5m 3 ]
            Expect.equal (sumOn 1 [] incomes) (Some (eur 605.5m)) "am Ersten alle drei"
            Expect.equal (sumOn 4 [] incomes) (Some (eur 560m)) "die Garage ist ausgeblieben"
            Expect.isNone (sumOn 21 [] incomes) "alle ausgeblieben"
            Expect.isNone (sumOn 1 [] []) "keine hinterlegt"

        // Sonst würde ein gedecktes Minus zwischen Abruf und Kategorisieren rot (ADR 0127 Punkt 4).
        testCase "Eine gekommene zählt mit dem Betrag ihrer Buchung, bis sie eine Kategorie trägt" <| fun () ->
            let without = { observed "Familienkasse" (utc 2027 1 12) 487.5m with Category = None }
            let incomes = [ named "Familienkasse" 500m 20; named "Untermiete" 60m 31 ]
            Expect.equal (sumOn 12 [ entry without ] incomes) (Some (eur 547.5m)) "ohne Kategorie, auch mit anderem Betrag"
            Expect.equal (sumOn 25 [ entry without ] incomes) (Some (eur 547.5m)) "auch nach ihrem Tag"
            Expect.equal (sumOn 12 [ entry { without with Category = Some zuVerteilen } ] incomes) (Some (eur 60m)) "mit Kategorie steckt sie in Zu verteilen"
    ]

/// Der gelesene Monat mit `ToBeBudgeted` und ohne offene Summe.
let private pageMonth (key: string) : BudgetMonth =
    { Month = key; ToBeBudgeted = eur -182.9m; Groups = []; MonthOverspent = None; PreviousMonthOverspent = None
      MonthOverspentParts = None; PreviousMonthOverspentParts = None; CopiedAt = None; OpenExpectedIncome = None }

// ============================================
// Die Auswahl der Eingänge
// ============================================

[<Tests>]
let candidateTests =
    let names = Map.ofList [ giro, "Girokonto" ]
    testList "Erwartete Einnahmen: Eingänge zur Auswahl" [
        testCase "Jeder Payee steht einmal mit der jüngsten Buchung, jüngste zuerst" <| fun () ->
            let entries =
                [ entry (observed "Beispiel GmbH" (utc 2026 12 23) 2900m)
                  entry (observed "Familienkasse Süd" (utc 2026 12 12) 480m)
                  entry (observed "FAMILIENKASSE SÜD" (utc 2027 1 12) 500m) ]
            Expect.equal
                (incomeCandidates names [] entries)
                [ { Payee = "FAMILIENKASSE SÜD"; Amount = eur 500m; Date = DateTime(2027, 1, 12); AccountName = "Girokonto" }
                  { Payee = "Beispiel GmbH"; Amount = eur 2900m; Date = DateTime(2026, 12, 23); AccountName = "Girokonto" } ]
                "zwei Payees"

        testCase "Hinterlegte Payees, Ausgaben, Überträge und Buchungen ohne Payee fehlen" <| fun () ->
            let entries =
                [ entry (observed " familienkasse süd" (utc 2027 1 12) 500m)
                  entry (observed "Markt" (utc 2027 1 12) -20m)
                  entry { observed "Sparkonto" (utc 2027 1 12) 100m with TransferAccountId = Some giro; Category = None }
                  entry { observed "" (utc 2027 1 12) 5m with Payee = Some "  " }
                  entry { observed "" (utc 2027 1 12) 5m with Payee = None } ]
            Expect.isEmpty (incomeCandidates names [ income ] entries) "nichts zur Wahl"
    ]

// ============================================
// Validierung an der Grenze
// ============================================

let private draft : ExpectedIncomeSave =
    { Target = NewExpectedIncome (income.Id, income.Payee); Name = income.Name; Amount = income.Amount; LatestDay = income.LatestDay }

[<Tests>]
let validationTests =
    let validate = Server.Validation.validateExpectedIncome
    testList "Erwartete Einnahmen: Validierung an der Grenze" [
        testCase "Name und Payee werden getrimmt, Betrag und Tag übernommen" <| fun () ->
            let raw = { draft with Target = NewExpectedIncome (income.Id, " Familienkasse Süd "); Name = " Kindergeld " }
            Expect.equal (validate [] raw) (Ok income) "gültig"

        testCase "Alle Fehler kommen zugleich" <| fun () ->
            let raw =
                { Target = NewExpectedIncome (Guid.Empty, "  "); Name = " "; Amount = { Amount = 0m; Currency = "USD" }; LatestDay = 32 }
            Expect.equal
                (validate [] raw)
                (Error
                    [ Server.Validation.ExpectedIncomeIdMissingText
                      ExpectedIncomeNameMissingText
                      Server.Validation.expectedIncomeCurrencyText "USD"
                      ExpectedIncomeAmountText
                      ExpectedIncomeDayText
                      ExpectedIncomePayeeMissingText ])
                "alle"

        testCase "Betrag und Tag gelten nur in ihren Grenzen" <| fun () ->
            let amount value = validate [] { draft with Amount = eur value } |> Result.map (fun i -> i.Amount.Amount)
            Expect.equal (amount 0.01m) (Ok 0.01m) "ein Cent"
            Expect.equal (amount -1m) (Error [ ExpectedIncomeAmountText ]) "negativ"
            Expect.equal (amount 1000000m) (Ok 1000000m) "die Obergrenze"
            Expect.equal (amount 1000000.01m) (Error [ ExpectedIncomeAmountTooLargeText ]) "darüber"
            Expect.equal (amount Decimal.MaxValue) (Error [ ExpectedIncomeAmountTooLargeText ]) "am Rand von decimal"
            Expect.equal (amount 1.005m) (Error [ ExpectedIncomeAmountCentText ]) "halber Cent"
            let day value = validate [] { draft with LatestDay = value } |> Result.map (fun i -> i.LatestDay)
            Expect.equal (day 1, day 31) (Ok 1, Ok 31) "Grenzen"
            Expect.equal (day 0) (Error [ ExpectedIncomeDayText ]) "Tag 0"

        testCase "Je Payee gibt es höchstens eine, auch in anderer Schreibung" <| fun () ->
            let other = { draft with Target = NewExpectedIncome (Guid.NewGuid(), "FAMILIENKASSE SÜD ") }
            Expect.equal (validate [ income ] other) (Error [ ExpectedIncomePayeeTakenText ]) "schon hinterlegt"

        testCase "Beim Ändern bleibt der Payee, eine unbekannte Einnahme wird abgelehnt" <| fun () ->
            let change = { Target = StoredExpectedIncome income.Id; Name = "Familiengeld"; Amount = eur 510m; LatestDay = 15 }
            Expect.equal
                (validate [ income ] change)
                (Ok { income with Name = "Familiengeld"; Amount = eur 510m; LatestDay = 15 })
                "geändert"
            Expect.equal (validate [] change) (Error [ Server.Validation.ExpectedIncomeUnknownText ]) "unbekannt"

        testCase "Dieselbe neue Einnahme ein zweites Mal ändert die erste, mit ihrem Payee" <| fun () ->
            let again = { draft with Target = NewExpectedIncome (income.Id, "Ein anderer"); LatestDay = 21 }
            Expect.equal (validate [ income ] again) (Ok { income with LatestDay = 21 }) "kein Zweitversuch mit anderem Payee"
    ]

// ============================================
// Speichern und Lesen
// ============================================

/// Eine eigene In-Memory-Datenbank; die erste Verbindung hält sie am Leben.
let private isolated (withTable: bool) : SqliteConnection * (unit -> SqliteConnection) =
    let connectionString = $"Data Source=expected-{Guid.NewGuid():N};Mode=Memory;Cache=Shared"
    let anchor = new SqliteConnection(connectionString)
    anchor.Open()
    if withTable then Budgeting.Persistence.createExpectedIncomesSchemaOn anchor
    anchor, (fun () -> new SqliteConnection(connectionString))

let private storedIn (connect: unit -> SqliteConnection) : ExpectedIncome list =
    use conn = connect ()
    Budgeting.Persistence.loadExpectedIncomesOn conn

[<Tests>]
let handlerTests =
    testList "Erwartete Einnahmen: Handler mit In-Memory-SQLite" [
        testCase "Anlegen, ändern und entfernen" <| fun () ->
            let _anchor, connect = isolated true
            Expect.equal (saveExpectedIncomeWith connect now { draft with Amount = eur 499.99m } |> run) (Ok ()) "angelegt"
            Expect.equal (storedIn connect) [ { income with Amount = eur 499.99m } ] "auf den Cent gespeichert"
            let change = { Target = StoredExpectedIncome income.Id; Name = "Familiengeld"; Amount = eur 510m; LatestDay = 31 }
            Expect.equal (saveExpectedIncomeWith connect now change |> run) (Ok ()) "geändert"
            Expect.equal (storedIn connect) [ { income with Name = "Familiengeld"; Amount = eur 510m; LatestDay = 31 } ] "eine Zeile"
            Expect.equal (removeExpectedIncomeWith connect income.Id |> run) (Ok ()) "entfernt"
            Expect.isEmpty (storedIn connect) "weg"
            Expect.equal (removeExpectedIncomeWith connect income.Id |> run) (Ok ()) "ein zweites Entfernen ist Ok"

        testCase "Eine Ablehnung schreibt nichts" <| fun () ->
            let _anchor, connect = isolated true
            saveExpectedIncomeWith connect now draft |> run |> ignore
            let second = { draft with Target = NewExpectedIncome (Guid.NewGuid(), income.Payee); LatestDay = 0 }
            Expect.equal
                (saveExpectedIncomeWith connect now second |> run)
                (Error [ ExpectedIncomeDayText; ExpectedIncomePayeeTakenText ])
                "beide Gründe"
            Expect.equal (storedIn connect) [ income ] "unverändert"

        testCase "Lese- und Schreibfehler kommen als kurze Meldung" <| fun () ->
            let _anchor, connect = isolated false
            let today = DateOnly(2027, 1, 1)
            Expect.equal (expectedIncomesWith connect today |> run) (Error ExpectedIncomesUnreadableText) "Liste"
            let month = pageMonth "2027-01-01"
            let monthWith connect entriesOf =
                withOpenExpectedIncome Server.Budgeting.ReadTiming.ReadTimer.Off connect entriesOf today (async.Return (Ok month)) |> run
            Expect.equal (monthWith connect (fun _ -> async.Return [])) (Ok month) "der Monat liest sich ohne lesbare Einnahmen, ohne offene Summe"
            let _stored, withIncome = isolated true
            saveExpectedIncomeWith withIncome now draft |> run |> ignore
            Expect.equal
                (monthWith withIncome (fun _ -> async.Return []) |> Result.map (fun m -> m.OpenExpectedIncome))
                (Ok (Some income.Amount))
                "Gegenprobe: lesbar steht die Summe da"
            Expect.equal (monthWith withIncome (fun _ -> async { return failwith "nicht lesbar" })) (Ok month) "ebenso ohne lesbares Kassenbuch"
            Expect.equal (incomeCandidatesWith connect today |> run) (Error IncomeCandidatesUnreadableText) "Auswahl"
            Expect.equal (saveExpectedIncomeWith connect now draft |> run) (Error [ ExpectedIncomeNotSavedText ]) "Speichern"
            Expect.equal (removeExpectedIncomeWith connect income.Id |> run) (Error ExpectedIncomeNotRemovedText) "Entfernen"
    ]

// ============================================
// Aus dem Kassenbuch
// ============================================

/// Die Jahre 2066 und 2067 gehören nur dieser Liste.
[<Tests>]
let ledgerTests =
    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), Isolation über Jahr, Konto und Payee.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Erwartete Einnahmen: aus dem Kassenbuch" [
        testCase "Gelöschte Buchungen und Konten außerhalb des Budgets zählen nicht, der Vormonat steht zur Auswahl" <| fun () ->
            Persistence.initializeDatabase ()
            Ledger.Persistence.initializeLedgerSchema ()
            let _anchor, connect = isolated true
            let account axis : LedgerAccount =
                { Id = LedgerAccountId (Guid.NewGuid()); Name = $"Konto {axis}"; Kind = BankAccount; BudgetAxis = axis; Link = BbOwned; Closed = false }
            let inside, outside = account InBudget, account OutsideBudget
            Ledger.Persistence.saveAccount inside |> run
            Ledger.Persistence.saveAccount outside |> run
            let seed (account: LedgerAccount) payee date (more: EntryId -> LedgerEvent list) =
                let id = newEntryId ()
                let first = observedEvent { observed payee date 500m with AccountId = account.Id } id
                Ledger.Persistence.appendAndApply (first :: more id) |> run
            let nothing (_: EntryId) : LedgerEvent list = []
            let deleted (id: EntryId) : LedgerEvent list =
                [ { EntryId = id; OccurredAt = now.AddHours 1.0; Actor = YnabMirror; Body = EntryDeletionObservedInYnab } ]
            seed inside "Gelöscht sctz7" (utc 2067 1 10) deleted
            seed outside "Depot sctz7" (utc 2067 1 11) nothing
            seed inside "Da sctz7" (utc 2067 1 12) nothing
            seed inside "Vormonat sctz7" (utc 2066 12 1) nothing
            seed inside "Zu alt sctz7" (utc 2066 11 30) nothing
            seed inside "Folgemonat sctz7" (utc 2067 2 1) nothing
            let today = DateOnly(2067, 1, 15)

            Expect.equal
                (incomeCandidatesWith connect today |> run)
                (Ok
                    [ { Payee = "Da sctz7"; Amount = eur 500m; Date = DateTime(2067, 1, 12); AccountName = inside.Name }
                      { Payee = "Vormonat sctz7"; Amount = eur 500m; Date = DateTime(2066, 12, 1); AccountName = inside.Name } ])
                "zur Auswahl"

            for payee in [ "Gelöscht sctz7"; "Depot sctz7"; "Da sctz7"; "Vormonat sctz7" ] do
                saveExpectedIncomeWith connect now { draft with Target = NewExpectedIncome (Guid.NewGuid(), payee); Name = payee }
                |> run
                |> fun saved -> Expect.equal saved (Ok ()) payee
            let states =
                match expectedIncomesWith connect today |> run with
                | Ok views -> views |> List.map (fun v -> v.Income.Payee, v.State, v.LastArrival)
                | Error e -> failtest e
            Expect.equal
                states
                [ "Da sctz7", arrivedOn (DateTime(2067, 1, 12)), Some (DateTime(2067, 1, 12))
                  "Depot sctz7", IncomeOpen, None
                  "Gelöscht sctz7", IncomeOpen, None
                  "Vormonat sctz7", IncomeOpen, Some (DateTime(2066, 12, 1)) ]
                "nur die Buchung im Budget ist gekommen"
            Expect.equal (incomeCandidatesWith connect today |> run) (Ok []) "hinterlegte stehen nicht mehr zur Auswahl"

        // Doktrin Punkt 3: die echte Verdrahtung im Budget-API samt Berliner Kalendertag. Mai und Juni 1960 gehören nur diesem Fall.
        testCase "Über die BudgetApi hinterlegt ändert sie weder den Monat noch die Historie, und es entsteht kein Ereignis" <| fun () ->
            Persistence.initializeDatabase ()
            Ledger.Persistence.initializeLedgerSchema ()
            Budgeting.Persistence.initializeBudgetingSchema ()
            let month, previous = "1960-06-01", "1960-05-01"
            use conn = Persistence.getConnection ()
            if conn.State <> Data.ConnectionState.Open then conn.Open()
            let food : YnabMonthCategory =
                { Id = Guid.NewGuid(); Name = "Essen"; GroupName = "Alltag"; GroupId = None; Assigned = eur 100m; Activity = eur -40m
                  Available = eur 75m; Target = None; Hidden = false; Deleted = false; Internal = false }
            (use tx = conn.BeginTransaction()
             for key in [ month; previous ] do
                 Budgeting.Persistence.writeYnabMonthSnapshotOn conn tx
                     { Raw = { Month = key; ToBeBudgeted = eur -400m; Categories = [ food ] }; FetchedAt = now; Validity = SnapshotValidity.Current }
             tx.Commit())
            // In UTC noch der 20., in Berlin schon der 21. Juni.
            let clock () = DateTime(1960, 6, 20, 23, 30, 0, DateTimeKind.Utc)
            let api =
                Server.Api.budgetApiWith asRoman (fun _ -> failwith "kein Befehl am Budget") clock (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")
            let readMonth key =
                match api.getBudgetMonth key |> run with
                | Ok read -> read
                | Error e -> failtest e
            let figures () =
                // Die offene Summe ist kein Geld des Monats, sie steht eigens unten.
                { readMonth month with OpenExpectedIncome = None }, api.getBudgetHistory () |> run, conn.ExecuteScalar<int64> "SELECT COUNT(*) FROM events"
            let before = figures ()
            let (shown, history, _) = before
            Expect.isOk history "die Historie ist lesbar"
            Expect.isLessThan shown.ToBeBudgeted.Amount 0m "der Monat ist lesbar und im Minus"

            let id = Guid.NewGuid()
            let payee = $"Familienkasse {id:N}"
            Expect.equal (api.saveExpectedIncome { draft with Target = NewExpectedIncome (id, payee) } |> run) (Ok ()) "hinterlegt"
            let listed () =
                match api.getExpectedIncomes () |> run with
                | Ok views -> views |> List.filter (fun v -> v.Income.Id = id)
                | Error e -> failtest e
            Expect.equal
                (listed ())
                [ { Income = { income with Id = id; Payee = payee }; State = IncomeMissed; LastArrival = None } ]
                "gelesen, am 21. ausgeblieben"
            Expect.equal (api.getIncomeCandidates () |> run) (Ok []) "keine Eingänge im Juni 1960"
            Expect.equal (figures ()) before "ausgeblieben: Monat, Historie und Ereignisse unverändert"
            let openId = Guid.NewGuid()
            Expect.equal
                (api.saveExpectedIncome { draft with Target = NewExpectedIncome (openId, $"Garage {openId:N}"); LatestDay = 31 } |> run)
                (Ok ())
                "eine noch offene"
            Expect.equal (figures ()) before "offen: auch dann unverändert"
            Expect.equal (readMonth month).OpenExpectedIncome (Some draft.Amount) "die offene Summe des laufenden Monats, ohne die ausgebliebene"
            Expect.isNone (readMonth previous).OpenExpectedIncome "ein anderer Monat trägt keine"
            Expect.equal (api.removeExpectedIncome openId |> run) (Ok ()) "wieder weg"
            Expect.equal (api.removeExpectedIncome id |> run) (Ok ()) "entfernt"
            Expect.isEmpty (listed ()) "weg"
    ]
