module Tests.LedgerMonthFlowTests

// ledger-rd7gb: die Monatssummen des Kassenbuchs („Eingänge im …“, „Ausgaben im …“ im Panel ohne Auswahl).
//  * reine Rechnung `Ledger.Domain.monthFlow`: je Anteil brutto, Überträge und gelöschte Buchungen zählen nie;
//  * Prüfung an der Grenze (`Validation.validateLedgerMonthFlowQuery`): Monat und Konto, alle Fehler zugleich;
//  * Abfrage gegen In-Memory-SQLite (`QueryHandlers.getLedgerMonthFlow`): Monatsgrenzen, ein Konto und „Alle Konten“.
// Das Jahr 2061 gehört nur diesen Tests. Alle Zahlen und Namen sind erfunden.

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

let private observed (account: LedgerAccountId) (date: DateTime) (amount: decimal) : EntryObservedInYnabPayload = {
    AccountId = account
    YnabTransactionId = $"ynab-rd7gb-{Guid.NewGuid()}"
    ImportId = None
    Date = date
    Amount = eur amount
    Payee = Some "Empfänger Rd7gb"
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

let private observedEvent (payload: EntryObservedInYnabPayload) (entryId: EntryId) : LedgerEvent =
    { EntryId = entryId; OccurredAt = utc 2061 6 1; Actor = YnabMirror; Body = EntryObservedInYnab payload }

let private entryOf (payload: EntryObservedInYnabPayload) : Entry =
    match replay [ observedEvent payload (newEntryId ()) ] with
    | Some entry -> entry
    | None -> failtest "Buchung erwartet"

let private anyAccount = LedgerAccountId (Guid.NewGuid())
let private plain (amount: decimal) = entryOf (observed anyAccount (utc 2061 3 10) amount)
let private split (target: SplitTarget) (amount: decimal) = { Target = target; Amount = eur amount; Memo = None }
let private transfer () = ToTransfer (LedgerAccountId (Guid.NewGuid()), "Tagesgeld")
let private food = ToCategory (YnabCategoryId (Guid.NewGuid()), "Lebensmittel")

let private withSplits (amount: decimal) (splits: TransactionSplit list) =
    entryOf { observed anyAccount (utc 2061 3 10) amount with Splits = splits }

let private flow (inflow: decimal) (outflow: decimal) : LedgerMonthFlow = { Inflow = eur inflow; Outflow = eur outflow }

let private freshAccount () : LedgerAccountId =
    global.Persistence.initializeDatabase ()
    initializeLedgerSchema ()
    let account = LedgerAccountId (Guid.NewGuid())
    saveAccount { Id = account; Name = "Konto Rd7gb"; Kind = BankAccount; BudgetAxis = InBudget; Link = BbOwned; Closed = false } |> run
    account

let private seedObserved (payload: EntryObservedInYnabPayload) : unit =
    let id = newEntryId ()
    appendAndApply [ observedEvent payload id ] |> run

[<Tests>]
let monthFlowTests =
    testList "Kassenbuch: Monatssummen rechnen" [
        test "Ein Eingang zählt in Eingänge" {
            Expect.equal (monthFlow "EUR" [ plain 120m ]) (flow 120m 0m) "Eingang"
        }

        test "Eine Ausgabe zählt in Ausgaben" {
            Expect.equal (monthFlow "EUR" [ plain -45.5m ]) (flow 0m -45.5m) "Ausgabe"
        }

        test "Ein Übertrag über das Übertragskonto zählt nicht" {
            let entry = { plain -200m with TransferAccountId = Some (Shared.Domain.LedgerAccountId (Guid.NewGuid())) }
            Expect.equal (monthFlow "EUR" [ entry; plain -1m ]) (flow 0m -1m) "nur die Ausgabe"
        }

        test "Ein Übertrag über die Gegenbuchung zählt nicht" {
            let entry = { plain 200m with TransferEntryId = Some (newEntryId ()) }
            Expect.equal (monthFlow "EUR" [ entry; plain 2m ]) (flow 2m 0m) "nur der Eingang"
        }

        test "Ein Split mit Übertrags-Zeile zählt nur die übrigen Zeilen" {
            let entry = withSplits -70m [ split food -10m; split (transfer ()) -60m ]
            Expect.equal (monthFlow "EUR" [ entry ]) (flow 0m -10m) "ohne die Übertrags-Zeile"
        }

        test "Ein Split mit Zeilen beider Vorzeichen zählt je Zeile" {
            let entry = withSplits -30m [ split food -50m; split food 20m ]
            Expect.equal (monthFlow "EUR" [ entry ]) (flow 20m -50m) "brutto je Zeile"
        }

        test "Eine unkategorisierte Split-Zeile zählt" {
            let entry = withSplits -12m [ split Uncategorized -4m; split food -8m ]
            Expect.equal (monthFlow "EUR" [ entry ]) (flow 0m -12m) "beide Zeilen"
        }

        test "Eine gelöschte Buchung zählt nicht" {
            let entry = { plain -99m with Removal = Some DeletedInBb }
            Expect.equal (monthFlow "EUR" [ entry; plain 5m ]) (flow 5m 0m) "ohne die gelöschte"
        }

        test "Ohne Buchung sind beide Summen 0" {
            Expect.equal (monthFlow "EUR" []) (flow 0m 0m) "leer"
        }
    ]

[<Tests>]
let validationTests =
    let known = Guid.NewGuid()
    testList "Kassenbuch: Anfrage der Monatssummen prüfen" [
        test "Ein bekanntes Konto und ein Monatserster gehen durch" {
            Expect.equal
                (Server.Validation.validateLedgerMonthFlowQuery (Set.ofList [ known ]) { AccountId = Some known; Scope = EveryAccount; Month = "2061-03-01" })
                (Ok (Some (LedgerAccountId known), DateTime(2061, 3, 1)))
                "gültig"
        }

        test "„Alle Konten“ braucht kein bekanntes Konto" {
            Expect.equal
                (Server.Validation.validateLedgerMonthFlowQuery Set.empty { AccountId = None; Scope = EveryAccount; Month = "2061-03-01" })
                (Ok (None, DateTime(2061, 3, 1)))
                "gültig"
        }

        test "Ein Monat, der kein Monatserster ist, wird abgelehnt" {
            for month in [ "2061-03-02"; "2061-3-1"; "März"; "" ] do
                match Server.Validation.validateLedgerMonthFlowQuery Set.empty { AccountId = None; Scope = EveryAccount; Month = month } with
                | Error [ message ] -> Expect.stringContains message "JJJJ-MM-01" month
                | other -> failtest $"{month}: ein Fehler erwartet, war {other}"
        }

        test "Ein unbekanntes Konto wird abgelehnt, mit einem falschen Monat beide Fehler zugleich" {
            let unknown = Guid.NewGuid()
            match Server.Validation.validateLedgerMonthFlowQuery (Set.ofList [ known ]) { AccountId = Some unknown; Scope = EveryAccount; Month = "2061-13-01" } with
            | Error [ monthError; accountError ] ->
                Expect.stringContains monthError "2061-13-01" "Monat"
                Expect.stringContains accountError (string unknown) "Konto"
            | other -> failtest $"zwei Fehler erwartet, war {other}"
        }
    ]

[<Tests>]
let handlerTests =
    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`). Isolation über eigene Konten und das Jahr 2061, das nur
    // diese Liste bebucht; „Alle Konten“ sieht im Juli 2061 nur die Buchungen dieses Falls.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Kassenbuch: Monatssummen lesen (SQLite)" [
        testCase "Es zählen der Erste und der Letzte des Monats, nicht der Vormonat und nicht der Folgemonat" <| fun () ->
            let giro = freshAccount ()
            let other = freshAccount ()
            seedObserved (observed giro (utc 2061 6 30) 1000m)
            seedObserved (observed giro (utc 2061 7 1) 300m)
            seedObserved (observed giro (utc 2061 7 31) -40m)
            seedObserved (observed giro (utc 2061 8 1) -2000m)
            seedObserved (observed other (utc 2061 7 15) -7m)
            seedObserved (observed other (utc 2061 7 16) 11m)
            let (LedgerAccountId giroId) = giro

            Expect.equal
                (Ledger.QueryHandlers.getLedgerMonthFlow { AccountId = Some giroId; Scope = EveryAccount; Month = "2061-07-01" } |> run)
                (Ok (flow 300m -40m))
                "ein Konto"
            Expect.equal
                (Ledger.QueryHandlers.getLedgerMonthFlow { AccountId = None; Scope = EveryAccount; Month = "2061-07-01" } |> run)
                (Ok (flow 311m -47m))
                "alle Konten"

        testCase "Ein unbekanntes Konto ergibt einen Fehler, keine Summen" <| fun () ->
            freshAccount () |> ignore
            match Ledger.QueryHandlers.getLedgerMonthFlow { AccountId = Some (Guid.NewGuid()); Scope = EveryAccount; Month = "2061-07-01" } |> run with
            | Error message -> Expect.stringContains message "Unbekanntes Konto" "Meldung"
            | Ok value -> failtest $"Fehler erwartet, war {value}"
    ]
