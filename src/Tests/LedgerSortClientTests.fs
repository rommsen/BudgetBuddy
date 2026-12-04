module LedgerSortClientTests

// ledger-bn913 (ADR 0051): Sortierzustand im Client. Reine Funktionen und der Reducer ohne
// DOM. Die Kopfzellen im echten Browser prüft `scripts/ledger-sort-headers.test.mjs`.

open System
open Expecto
open Shared.Domain
open Types
open Components.Ledger.Types
open Components.Ledger.State
open Components.Ledger.View

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private accountId = Guid.Parse "0195e900-0000-7000-8000-000000000001"

let private entryOn (n: int) (date: DateTime) (amount: decimal) : LedgerEntryView = {
    Id = Guid.Parse $"0195f900-0000-7000-8000-0000000000{n:D2}"
    AccountId = accountId
    Date = date
    Amount = eur amount
    Payee = Some $"Payee {n}"
    Memo = None
    CategoryName = None
    CategoryId = None
    CategoryGroupName = None
    Reconciled = false
    SplitCategoryGroupNames = Map.empty
    Splits = []
    Origin = MirroredFromYnab
    DeletedInYnab = false
    NeedsReview = false
    Flag = NoFlag
    IsTransfer = false
    TransferAccountId = None
    ReviewMarkWriteBackFailure = None
    CategorizationWriteBackFailure = None
    FlagWriteBackFailure = None
    MemoWriteBackFailure = None
    AmountWriteBackFailure = None
    AmountLockReason = None
    PayeeWriteBackFailure = None
    LinkedToYnab = false
    PushToYnabFailure = None
    SplitLocks = None
    ExternalLinks = []
    PossibleDuplicate = None; CategoryFromOrderId = false
}

let private baseModel () : Model =
    let model, _ = init ()
    { model with
        SelectedFilter = Some AllAccounts
        Entries = Success [ entryOn 1 (DateTime(2026, 10, 1)) -5m ]
        NextPage = 3
        LocallyRemoved = 2
        Selection = Picked (Set.singleton (Guid.Parse "0195f900-0000-7000-8000-000000000001"))
        Filters = { noFilters with Search = Some "rewe" } }

/// Die Nachrichten, die ein Cmd abschickt.
let private dispatched (cmd: Elmish.Cmd<Msg>) : Msg list =
    let sink = ResizeArray<Msg>()
    cmd |> List.iter (fun sub -> sub sink.Add)
    List.ofSeq sink

let private step (msg: Msg) (model: Model) =
    let model', cmd, _ = update msg model
    model', dispatched cmd

[<Tests>]
let sortClientTests =
    testList "Sortierzustand im Client (ledger-bn913)" [

        test "Model.Sort startet mit defaultSort" {
            let model, _ = init ()
            Expect.equal model.Sort LedgerSort.defaultSort "Datum absteigend"
        }

        test "buildPageQuery trägt die wirksame Sortierung" {
            let model = { baseModel () with Sort = { Field = SortByAmount; Direction = SortAsc } }
            let query = buildPageQuery model None 0
            Expect.equal query.Sort { Field = SortByAmount; Direction = SortAsc } "Betrag aufsteigend"
        }

        test "Konto-Sortierung bei einem einzelnen Konto liefert defaultSort" {
            let model =
                { baseModel () with
                    Sort = { Field = SortByAccount; Direction = SortDesc }
                    SelectedFilter = Some (OneAccount accountId) }
            Expect.equal (effectiveSort model) LedgerSort.defaultSort "Spalte gibt es dort nicht"
            Expect.equal (buildPageQuery model (Some accountId) 0).Sort LedgerSort.defaultSort "Anfrage trägt defaultSort"
            Expect.equal model.Sort { Field = SortByAccount; Direction = SortDesc } "Modell behält die Wahl"
        }

        test "Konto-Sortierung in der Gesamtsicht bleibt wirksam" {
            let model = { baseModel () with Sort = { Field = SortByAccount; Direction = SortAsc } }
            Expect.equal (effectiveSort model) { Field = SortByAccount; Direction = SortAsc } "Gesamtsicht"
        }

        test "sortStartDirection: Datum absteigend, Betrag aufsteigend, Rest aufsteigend" {
            Expect.equal (sortStartDirection SortByDate) SortDesc "Datum"
            Expect.equal (sortStartDirection SortByAmount) SortAsc "Betrag"
            Expect.equal (sortStartDirection SortByPayee) SortAsc "Payee"
            Expect.equal (sortStartDirection SortByCategory) SortAsc "Kategorie"
            Expect.equal (sortStartDirection SortByAccount) SortAsc "Konto"
        }

        test "SetSort auf ein anderes Feld setzt Feld und Startrichtung und lädt neu" {
            let before = baseModel ()
            let after, msgs = step (SetSort SortByAmount) before
            Expect.equal after.Sort { Field = SortByAmount; Direction = SortAsc } "Betrag aufsteigend"
            Expect.equal after.NextPage 0 "Seite 0"
            Expect.equal after.LocallyRemoved 0 "Versatz zurück"
            Expect.equal after.Selection NoSelection "Auswahl leer"
            Expect.equal after.Filters before.Filters "Filter unverändert"
            Expect.equal after.SelectedFilter before.SelectedFilter "Konto unverändert"
            Expect.equal msgs [ RunLoadEntriesPage 0 ] "genau eine Abfrage der Seite 0"
        }

        test "SetSort auf das aktive Feld dreht die Richtung" {
            let before = { baseModel () with Sort = { Field = SortByAmount; Direction = SortAsc } }
            let after, msgs = step (SetSort SortByAmount) before
            Expect.equal after.Sort { Field = SortByAmount; Direction = SortDesc } "gedreht"
            Expect.equal after.NextPage 0 "Seite 0"
            Expect.equal after.LocallyRemoved 0 "Versatz zurück"
            Expect.equal after.Selection NoSelection "Auswahl leer"
            Expect.equal after.Filters before.Filters "Filter unverändert"
            Expect.equal msgs [ RunLoadEntriesPage 0 ] "genau eine Abfrage der Seite 0"
            let back, _ = step (SetSort SortByAmount) after
            Expect.equal back.Sort { Field = SortByAmount; Direction = SortAsc } "wieder aufsteigend"
        }

        test "Datum: Klick auf den Standard dreht auf aufsteigend" {
            let after, _ = step (SetSort SortByDate) (baseModel ())
            Expect.equal after.Sort { Field = SortByDate; Direction = SortAsc } "Datum aufsteigend"
        }

        test "Klick auf Datum bei einzelnem Konto mit Konto-Wahl dreht das sichtbare Datum" {
            let before =
                { baseModel () with
                    Sort = { Field = SortByAccount; Direction = SortAsc }
                    SelectedFilter = Some (OneAccount accountId) }
            let after, _ = step (SetSort SortByDate) before
            Expect.equal after.Sort { Field = SortByDate; Direction = SortAsc } "gedreht gegenüber dem gezeigten Datum absteigend"
        }

        // ledger-d9z3n: „Filter löschen“ setzt die Sortierung zurück, sie steht als Chip unter den gesetzten Filtern.
        test "Kontowechsel und Filterwechsel lassen Sort stehen, Filter löschen setzt sie zurück" {
            let sort = { Field = SortByPayee; Direction = SortDesc }
            let before = { baseModel () with Sort = sort }
            let afterAccount, _ = step (SelectFilter (OneAccount accountId)) before
            Expect.equal afterAccount.Sort sort "SelectFilter"
            let afterToggle, _ = step ToggleOnlyNeedsReview before
            Expect.equal afterToggle.Sort sort "Chip"
            let afterClear, _ = step ClearAllFilters before
            Expect.equal afterClear.Sort LedgerSort.defaultSort "Filter löschen"
        }

        test "usesDayGroups ist nur für Datum wahr, in beiden Richtungen" {
            Expect.isTrue (usesDayGroups { Field = SortByDate; Direction = SortDesc }) "Datum absteigend"
            Expect.isTrue (usesDayGroups { Field = SortByDate; Direction = SortAsc }) "Datum aufsteigend"
            for field in [ SortByAmount; SortByPayee; SortByCategory; SortByAccount ] do
                for dir in [ SortAsc; SortDesc ] do
                    Expect.isFalse (usesDayGroups { Field = field; Direction = dir }) $"{field} {dir}"
        }

        test "groupByDate gruppiert eine aufsteigend gelieferte Liste" {
            let d1, d2 = DateTime(2026, 10, 1), DateTime(2026, 10, 2)
            let entries = [ entryOn 1 d1 -10m; entryOn 2 d1 -5m; entryOn 3 d2 20m ]
            let groups = groupByDate SortAsc entries
            Expect.equal (groups |> List.map fst) [ d1; d2 ] "aufsteigende Reihenfolge bleibt"
            Expect.equal (groups |> List.map (snd >> List.length)) [ 2; 1 ] "Größen"
        }

        // ledger-t7k2w: die Handy-Liste ist bei jeder Sortierung flach, jede Zeile trägt ihr Datum.
        test "mobileRowDateText: jede Handy-Zeile zeigt ihr Datum" {
            let today = DateTime(2026, 10, 20)
            Expect.equal (mobileRowDateText today (entryOn 1 (DateTime(2026, 10, 3)) -1m)) "03.10." "Datum"
            Expect.equal (mobileRowDateText today (entryOn 2 today -1m)) "Heute" "Heute"
        }

        test "dayOrdered: Handy-Liste nach Datum in der Ordnung der Tage, sonst wie geliefert" {
            let d1, d2 = DateTime(2026, 10, 1), DateTime(2026, 10, 2)
            let a, b, c = entryOn 1 d1 -10m, entryOn 2 d2 20m, entryOn 3 d1 -5m
            Expect.equal (dayOrdered { Field = SortByDate; Direction = SortAsc } [ a; b; c ]) [ a; c; b ] "Tag für Tag, aufsteigend"
            Expect.equal (dayOrdered { Field = SortByDate; Direction = SortDesc } [ a; b; c ]) [ b; a; c ] "Tag für Tag, absteigend"
            Expect.equal (dayOrdered { Field = SortByAmount; Direction = SortAsc } [ a; b; c ]) [ a; b; c ] "wie geliefert"
        }

        test "headerSortDirection: nur der aktive Kopf trägt eine Richtung" {
            let sort = { Field = SortByAmount; Direction = SortAsc }
            Expect.equal (headerSortDirection sort SortByAmount) Client.DesignSystem.Table.Ascending "aktiv aufsteigend"
            Expect.equal (headerSortDirection { sort with Direction = SortDesc } SortByAmount) Client.DesignSystem.Table.Descending "aktiv absteigend"
            Expect.equal (headerSortDirection sort SortByDate) Client.DesignSystem.Table.Unsorted "inaktiv"
        }

        test "aria-sort je Richtung" {
            Expect.equal (Client.DesignSystem.Table.ariaSortValue Client.DesignSystem.Table.Ascending) "ascending" "auf"
            Expect.equal (Client.DesignSystem.Table.ariaSortValue Client.DesignSystem.Table.Descending) "descending" "ab"
            Expect.equal (Client.DesignSystem.Table.ariaSortValue Client.DesignSystem.Table.Unsorted) "none" "keine"
        }

        test "Kopfzellen: Datum, Konto, Payee, Kategorie und Betrag sortieren, Memo und Status nicht" {
            // ledger-r8h19: ersetzt den Quelltext-Test; der Tabellenkopf ruft nur `tableHeaderFor`.
            let sortOf column = tableHeaderFor column |> Option.bind (fun h -> h.HeaderSortField)
            Expect.equal (sortOf DateColumn) (Some SortByDate) "Datum"
            Expect.equal (sortOf AccountColumn) (Some SortByAccount) "Konto"
            Expect.equal (sortOf PayeeColumn) (Some SortByPayee) "Payee"
            Expect.equal (sortOf CategoryColumn) (Some SortByCategory) "Kategorie"
            Expect.equal (sortOf AmountColumn) (Some SortByAmount) "Betrag"
            Expect.equal (sortOf MemoColumn) None "Memo nicht sortierbar"
            Expect.isNone (tableHeaderFor SelectColumn) "das Kästchen hat einen eigenen Kopf"
            Expect.equal (tableHeaderFor AmountColumn |> Option.map (fun h -> h.HeaderAlign)) (Some (Some "right")) "Betrag rechtsbündig"
        }
    ]
