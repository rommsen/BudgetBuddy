module LedgerOutsideBudgetTests

// Konto außerhalb des Budgets: keine Kategorien (ledger-hhgab, ADR 0117). Der Bug: die erste Bewertung des Depots stand
// mit „ohne Kategorie“ in Gelb da wie ein offener Fall, und jeder Weg bot dort eine Kategorie an.
//
//  * Befehle gegen In-Memory-SQLite (Gruppe `TestGroups.InMemoryDb`): Kategorie, Aufteilung, Stapel;
//  * reine Funktionen der Ansicht und das echte `update` unter .NET.
// „Neue Buchung“ steht in LedgerBookingCaptureTests und LedgerCaptureClientTests, der Import in BankImportTests, die
// Adapter in RemotingEndpointNegativeTests.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private at = DateTime(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc)
let private run (a: Async<'a>) : 'a = Async.RunSynchronously a
let private sentence = "Ein Konto außerhalb des Budgets hat keine Kategorien."

/// Eigene Kategorien, sonst nirgends in `src/Tests` (geteilte In-Memory-DB).
let private food : CategoryRef =
    { CategoryId = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000a4a01"); CategoryName = "Essen hhgab" }
let private home : CategoryRef =
    { CategoryId = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000a4a02"); CategoryName = "Haus hhgab" }

let private accountWith (axis: BudgetAxis) : LedgerAccountId =
    let id = LedgerAccountId (Guid.NewGuid())
    saveMirroredAccount { Id = id; Name = $"Konto {id}"; Kind = BankAccount; BudgetAxis = axis; Link = BbOwned; Closed = false } None None
    |> run
    id

let private seed (account: LedgerAccountId) (category: CategoryRef option) : EntryId =
    let id = newEntryId ()
    appendAndApply [
        { EntryId = id; OccurredAt = at; Actor = romanInBb
          Body =
            CashExpenseAdded {
                AccountId = account; Date = at.Date; Amount = eur -50m; Payee = Some "Markt"; Memo = None; Category = category
                Cleared = Uncleared; Approved = false; ImportId = None } } ]
    |> run
    id

let private entryOf (id: EntryId) : Entry = loadEntry id |> run |> Option.get
let private eventCount (id: EntryId) = loadEventsForEntry id |> run |> List.length
let private guidOf (EntryId id) = id
let private line (target: SplitTarget) (amount: decimal) : TransactionSplit = { Target = target; Amount = eur amount; Memo = None }
let private onCategory (category: CategoryRef) = ToCategory (category.CategoryId, category.CategoryName)

/// Teilt die Buchung (50 €) auf zwei Kategorien auf, wie vor der Regel möglich: direkt als Ereignis.
let private oldSplit (entry: EntryId) : unit =
    appendAndApply [
        { EntryId = entry; OccurredAt = at; Actor = romanInBb
          Body =
            EntryRecategorized {
                OldCategory = None; NewCategory = None; OldSplits = []
                NewSplits = [ line (onCategory food) -20m; line (onCategory home) -30m ]
                OldPayee = Some "Markt"; NewPayee = Some "Markt"; SplitTransferCounterparts = None } } ]
    |> run

[<Tests>]
let commandTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            upsertCategories
                [ for c in [ food; home ] ->
                    { Id = c.CategoryId; Name = c.CategoryName; GroupName = "Alltag"; Available = None } ]
            |> run
            body ())
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Konto außerhalb des Budgets: Befehle lehnen eine Kategorie ab" [

        testCase "setEntryCategory: eine Kategorie wird ohne Ereignis abgelehnt, None räumt eine alte ab" <| fun () ->
            let entry = seed (accountWith OutsideBudget) (Some food)
            let before = eventCount entry
            Expect.equal (setEntryCategory (romanAt at) entry (Some home.CategoryId) |> run |> Result.map ignore) (Error sentence) "Satz"
            Expect.equal (eventCount entry) before "kein Ereignis"
            Expect.isOk (setEntryCategory (romanAt at) entry None |> run) "abräumen geht"
            Expect.isNone (entryOf entry).Category "ohne Kategorie"

        testCase "setEntryCategory im Budget bleibt, wie es war" <| fun () ->
            let entry = seed (accountWith InBudget) None
            Expect.isOk (setEntryCategory (romanAt at) entry (Some food.CategoryId) |> run) "gesetzt"
            Expect.equal (entryOf entry).Category (Some food) "Kategorie"

        testCase "setEntrySplits: eine Zeile mit Kategorie wird ohne Ereignis abgelehnt, auch allein und neben einer ohne" <| fun () ->
            let entry = seed (accountWith OutsideBudget) None
            let before = eventCount entry
            for label, lines in
                [ "zwei Kategorien", [ line (onCategory food) -20m; line (onCategory home) -30m ]
                  "eine Kategorie, eine ohne", [ line Uncategorized -20m; line (onCategory home) -30m ]
                  "eine Zeile", [ line (onCategory food) -50m ] ] do
                Expect.equal (setEntrySplits (romanAt at) entry lines |> run |> Result.map ignore) (Error sentence) label
            Expect.equal (eventCount entry) before "kein Ereignis"

        testCase "setEntrySplits: eine einzige Zeile ohne Kategorie über den ganzen Betrag hebt eine alte Aufteilung auf" <| fun () ->
            let entry = seed (accountWith OutsideBudget) None
            oldSplit entry
            Expect.equal (entryOf entry).Splits.Length 2 "alte Aufteilung"
            Expect.isOk (setEntrySplits (romanAt at) entry [ line Uncategorized -50m ] |> run) "angenommen"
            Expect.isEmpty (entryOf entry).Splits "aufgehoben"
            Expect.isNone (entryOf entry).Category "ohne Kategorie"

        testCase "setEntrySplitsWithAmount: eine alte Aufteilung mit Kategorien nimmt keinen neuen Betrag an" <| fun () ->
            let entry = seed (accountWith OutsideBudget) None
            oldSplit entry
            let before = eventCount entry
            Expect.equal
                (setEntrySplitsWithAmount (romanAt at) entry [ line (onCategory food) -20m; line (onCategory home) -40m ] -60m |> run |> Result.map ignore)
                (Error sentence)
                "Satz"
            Expect.equal (eventCount entry) before "kein Ereignis"
            Expect.equal (entryOf entry).Amount (eur -50m) "Betrag unverändert"

        testCase "setEntryCategoryBatch: überspringt mit eigenem Grund und ändert die Buchung im Budget" <| fun () ->
            let outside = seed (accountWith OutsideBudget) None
            let old = seed (accountWith OutsideBudget) (Some food)
            let inside = seed (accountWith InBudget) None
            let before = eventCount outside, eventCount old
            let outcome =
                match setEntryCategoryBatch (romanAt at) (BatchPicked [ guidOf outside; guidOf old; guidOf inside ]) (Some home.CategoryId) |> run with
                | Ok outcome -> outcome
                | Error e -> failtest e
            Expect.equal outcome.Skipped [ SkipOutsideBudget; SkipOutsideBudget ] "übersprungen"
            Expect.equal (outcome.Changed |> List.map (fun c -> c.EntryId)) [ guidOf inside ] "geändert"
            Expect.equal (eventCount outside, eventCount old) before "kein Ereignis"

        testCase "setEntryCategoryBatch: „ohne Kategorie“ als Ziel räumt nur die Buchung im Budget ab" <| fun () ->
            let old = seed (accountWith OutsideBudget) (Some food)
            let inside = seed (accountWith InBudget) (Some food)
            let before = eventCount old
            let outcome =
                match setEntryCategoryBatch (romanAt at) (BatchPicked [ guidOf old; guidOf inside ]) None |> run with
                | Ok outcome -> outcome
                | Error e -> failtest e
            Expect.equal outcome.Skipped [ SkipOutsideBudget ] "übersprungen"
            Expect.equal (outcome.Changed |> List.map (fun c -> c.EntryId)) [ guidOf inside ] "geändert"
            Expect.equal (eventCount old) before "kein Ereignis"
            Expect.equal ((entryOf old).Category, (entryOf inside).Category) (Some food, None) "Kategorien"
    ]

// ============================================
// Ansicht
// ============================================

module private Screen =
    open Types
    open Components.Ledger.Types

    let accountId = Guid.Parse "0195e8a4-0000-7000-8000-0000000000aa"
    let categoryId = Guid.Parse "0195d8a4-0000-7000-8000-0000000000f1"

    /// Eine ungeprüfte Bewertung ohne Kategorie, wie sie Roman am 21.12. sah.
    let valuation : LedgerEntryView =
        { Id = Guid.Parse "0195f8a4-0000-7000-8000-000000000001"
          AccountId = accountId
          Date = DateTime(2026, 12, 21)
          Amount = eur 12.50m
          Payee = Some "Bewertung"
          Memo = None
          CategoryName = None
          CategoryId = None
          CategoryGroupName = None
          Reconciled = false
          SplitCategoryGroupNames = Map.empty
          Splits = []
          Origin = ValuedFromDepot
          Removal = None
          NeedsReview = true
          Flag = NoFlag
          OpenQuestion = None
          IsTransfer = false
          TransferAccountId = None
          AmountLockReason = None
          SplitLockReason = None
          ExternalLinks = []
          PossibleDuplicate = None
          CategoryFromOrderId = false
          ReplacedCounterpartDate = None
          UserName = None }

    let oldCategory =
        { valuation with CategoryName = Some "Lebensmittel"; CategoryId = Some categoryId; CategoryGroupName = Some "Alltag" }
    let split =
        { valuation with
            Splits =
                [ { Target = ToCategory (YnabCategoryId categoryId, "Lebensmittel"); Amount = eur 10m; Memo = None }
                  { Target = Uncategorized; Amount = eur 2.50m; Memo = None } ] }
    let transfer = { valuation with IsTransfer = true; TransferAccountId = Some (LedgerAccountId (Guid.NewGuid())) }

    let all = [ "ohne", valuation; "alte Kategorie", oldCategory; "Aufteilung", split; "Übertrag", transfer ]

    let accountsWith (onBudget: bool) : RemoteData<LedgerAccountsView> =
        Success
            { Accounts =
                [ { Id = accountId; Name = "Depot erfunden"; Kind = LedgerSecuritiesAccount; OnBudget = onBudget; YnabAccountId = None; Closed = false } ]
              DefaultAccountId = None }

    let run (msg: Msg) (model: Model) : Model * Msg list * ExternalMsg =
        let model', cmd, external = Components.Ledger.State.update msg model
        let sent = ResizeArray<Msg>()
        for sub in cmd do
            try sub sent.Add with _ -> ()
        model', List.ofSeq sent, external

    /// Das offene Detail von `entry`; `onBudget` sagt, wo sein Konto steht.
    let detail (onBudget: bool) (entry: LedgerEntryView) : Model =
        let model, _ = Components.Ledger.State.init ()
        { model with
            Accounts = accountsWith onBudget
            Entries = Success [ entry ]
            DetailFor = Some entry
            Categories = Success [ { Id = YnabCategoryId categoryId; Name = "Lebensmittel"; GroupName = "Alltag"; Available = None } ]
            CategoriesLoadedAt = Some DateTime.Now }

    /// Das Durchgehen mit `entry` als Karte.
    let review (onBudget: bool) (entry: LedgerEntryView) : Model =
        let opened, _, _ = run ReviewOpened { detail onBudget entry with DetailFor = None }
        let loaded, _, _ = run (ReviewQueueLoaded (opened.ReviewGeneration, [], Ok [ entry ])) opened
        loaded

open Components.Ledger.Types
open Components.Ledger.View

[<Tests>]
let viewTests =
    testList "Konto außerhalb des Budgets: Ansicht ohne Kategorie" [

        // Der Bug: „ohne Kategorie“ in Gelb an jeder Bewertung des Depots.
        testCase "Liste und Tabelle zeigen „außerhalb des Budgets“ in text-muted, nie Gelb, auch mit alter Kategorie" <| fun () ->
            for label, entry in Screen.all do
                Expect.isTrue (entryOutsideBudget outsideBudget entry) $"{label}: entscheidet die Budget-Achse"
                Expect.isFalse (isWithoutCategory outsideBudget entry) $"{label}: kein offener Fall"
                for form in [ PhoneRow; TableRow ] do
                    Expect.equal (listCategoryLabel form outsideBudget entry) "außerhalb des Budgets" $"{label}, {form}"
                let classes = categoryClassName outsideBudget entry
                Expect.stringContains classes Client.DesignSystem.Tokens.Colors.textMuted $"{label}: gedämpft"
                Expect.isFalse (classes.Contains Client.DesignSystem.Tokens.Colors.attention) $"{label}: nicht gelb"
                Expect.isNone (categoryMenuLabel outsideBudget entry) $"{label}: nichts zu filtern"

        testCase "eine unbekannte Kontenliste zählt als im Budget" <| fun () ->
            for accounts in [ Types.NotAsked; Types.Loading; Types.Failure "x"; Types.Success { Accounts = []; DefaultAccountId = None } ] do
                Expect.isTrue (isWithoutCategory (accountOnBudget accounts) Screen.valuation) $"{accounts}"
            Expect.isFalse (isWithoutCategory (accountOnBudget (Screen.accountsWith false)) Screen.valuation) "geladen, außerhalb"
            Expect.isTrue (isWithoutCategory (accountOnBudget (Screen.accountsWith true)) Screen.valuation) "geladen, im Budget"

        testCase "das Feld im Detail ist gedämpfter Text ohne Klick, im Budget bleibt es Gelb mit Klick" <| fun () ->
            for label, entry in Screen.all do
                let outside = Screen.detail false entry
                Expect.equal (detailCategoryText outside entry) "außerhalb des Budgets" label
                Expect.equal (detailCategoryColor outside entry) Client.DesignSystem.Tokens.Colors.textMuted $"{label}: Farbe"
                Expect.isNone (categoryArrowMsg outside entry) $"{label}: kein Klick"
                Expect.isNone (splitActionMsg (accountOnBudget outside.Accounts) entry) $"{label}: kein Aufteilen"
                // Dort öffnet das Feld auch bei einer aufgeteilten Buchung nichts, also nennt es keinen Grund (ledger-t5qsd).
                let memoOpen, _, _ = Screen.run (StartMemoEdit entry.Id) outside
                Expect.isTrue memoOpen.MemoEdit.IsSome $"{label}: Memo offen"
                Expect.isNone (categoryHeldTitle memoOpen entry) $"{label}: kein Grund"
            let inside = Screen.detail true Screen.valuation
            Expect.equal (detailCategoryText inside Screen.valuation) "ohne Kategorie" "im Budget: Text"
            Expect.equal (detailCategoryColor inside Screen.valuation) Client.DesignSystem.Tokens.Colors.attention "im Budget: Gelb"
            Expect.equal (categoryArrowMsg inside Screen.valuation) (Some (OpenCategoryPicker Screen.valuation.Id)) "im Budget: Klick"

        testCase "keine Nachricht öffnet Picker, Split-Editor oder Regel-Formular oder schickt eine Kategorie" <| fun () ->
            let messages : (string * Msg) list =
                let id = Screen.valuation.Id
                [ "Picker", OpenCategoryPicker id
                  "Kategorie", StartSetEntryCategory (id, Some (YnabCategoryId Screen.categoryId))
                  "Übertrag", StartSetEntryTransfer (id, LedgerAccountId (Guid.NewGuid()), false)
                  "Split-Editor", OpenSplitEditor id
                  "Regel", RuleFromEntryRequested id ]
            for label, msg in messages do
                let outside = Screen.detail false Screen.valuation
                let after, sent, external = Screen.run msg outside
                Expect.isNone after.CategoryPickerFor $"{label}: kein Picker"
                Expect.isNone after.SplitEditor $"{label}: kein Editor"
                Expect.isEmpty sent $"{label}: kein Aufruf"
                Expect.equal external NoOp $"{label}: kein Formular"
                // Gegenstück: im Budget wirkt dieselbe Nachricht.
                let inside = Screen.detail true Screen.valuation
                let after, sent, external = Screen.run msg inside
                Expect.isTrue (after.CategoryPickerFor.IsSome || after.SplitEditor.IsSome || not sent.IsEmpty || external <> NoOp) $"{label}: im Budget"

        testCase "der Betrag einer alten Aufteilung ist gesperrt, einer einfachen Buchung nicht" <| fun () ->
            Expect.equal (amountLockFor outsideBudget Screen.split) (Some amountSplitOutsideBudgetText) "aufgeteilt"
            Expect.isNone (amountLockFor outsideBudget Screen.valuation) "einfach"
            Expect.isNone (amountLockFor inBudget Screen.split) "im Budget"
            // Durch das echte `update`: dieselbe Buchung öffnet das Betragsfeld nur im Budget.
            let opened onBudget (entry: LedgerEntryView) =
                let after, _, _ = Screen.run (OpenAmountEdit entry.Id) (Screen.detail onBudget entry)
                after.AmountEdit.IsSome
            Expect.isFalse (opened false Screen.split) "aufgeteilt, außerhalb: bleibt zu"
            Expect.isTrue (opened false Screen.valuation) "einfach, außerhalb: öffnet"
            Expect.isTrue (opened true Screen.split) "aufgeteilt, im Budget: öffnet"

        testCase "die Karte der Split-Zeilen fehlt im Detail bei einer alten Aufteilung außerhalb, im Budget steht sie" <| fun () ->
            Expect.isEmpty (detailSplitLines outsideBudget Screen.split) "außerhalb"
            Expect.equal (detailSplitLines inBudget Screen.split |> List.map fst) [ "Lebensmittel"; "kein Ziel" ] "im Budget"

        testCase "die Zusammenfassung führt sie in einer Zeile in text-muted, „ohne Kategorie“ zählt nur Buchungen im Budget" <| fun () ->
            let elsewhere = Guid.NewGuid()
            let isOnBudget id = (id = elsewhere)
            let open' = { Screen.valuation with AccountId = elsewhere; Amount = eur -5m }
            let summary = selectionSummaryOf isOnBudget (open' :: (Screen.all |> List.map snd))
            Expect.equal
                (summary.ByCategory |> List.map (fun l -> l.Label, l.Amount, Client.DesignSystem.MultiSelect.summaryToneClass l.Tone))
                [ "ohne Kategorie", -5m, Client.DesignSystem.Tokens.Colors.attention
                  "außerhalb des Budgets", 50m, Client.DesignSystem.Tokens.Colors.textMuted ]
                "zwei Zeilen, Gelb und gedämpft"

        testCase "im Durchgehen fehlt nichts: der Text statt der Auswahl, „Passt“ ist frei, kein Aufteilen" <| fun () ->
            let model = Screen.review false Screen.valuation
            Expect.equal (reviewCategoryValue model Screen.valuation) ReviewOutsideBudget "Feld"
            Expect.isTrue (reviewHasTarget outsideBudget Screen.valuation) "Passt ist frei"
            Expect.equal (reviewSplitLink outsideBudget Screen.valuation) SplitLinkHidden "kein Link Aufteilen"
            let picking, sent, _ = Screen.run ReviewOpenCategory model
            Expect.isNone picking.CategoryPickerFor "kein Picker"
            Expect.isEmpty sent "keine Vorschläge geladen"
            // „Passt“ als Knopf, Wisch nach rechts und Enter, im Budget ohne Kategorie wirkt keiner davon.
            Expect.equal (reviewKeyFor model "BODY" false false "Enter") (Some KeyConfirm) "Enter ist frei"
            let confirmed onBudget msg =
                let after, _, _ = Screen.run msg (Screen.review onBudget Screen.valuation)
                after.Review |> Option.bind (fun r -> r.Confirming)
            for label, msg in [ "Knopf", ReviewConfirm; "Wisch", ReviewSwiped (120.0, 0.0); "Enter", ReviewKey KeyConfirm ] do
                Expect.equal (confirmed false msg) (Some Screen.valuation.Id) $"{label} wirkt"
                Expect.isNone (confirmed true msg) $"{label}: im Budget ohne Kategorie nicht"
            let withSuggestions = { model with Review = model.Review |> Option.map (fun r -> { r with Suggestions = [ YnabCategoryId Screen.categoryId ] }) }
            Expect.isEmpty (reviewSuggestionChips withSuggestions Screen.valuation) "keine Vorschläge"
            let inside = { withSuggestions with Accounts = Screen.accountsWith true }
            Expect.equal (reviewSuggestionChips inside Screen.valuation |> List.length) 1 "im Budget bleiben die Vorschläge"
            Expect.equal (reviewCategoryValue inside Screen.valuation) ReviewMissing "im Budget fehlt die Kategorie"

        testCase "die Tastenleiste im Durchgehen nennt K und A nur im Budget" <| fun () ->
            let keys isOnBudget = reviewKeysFor withLena isOnBudget Screen.valuation |> List.map fst
            Expect.equal (keys outsideBudget) [ "Enter"; "S"; "L"; "Z"; "Esc" ] "außerhalb"
            Expect.equal (keys inBudget) [ "Enter"; "S"; "K"; "A"; "L"; "Z"; "Esc" ] "im Budget"

        testCase "„aus Bestellnummer“ steht auf der Karte nur im Budget" <| fun () ->
            let byOrder = { Screen.oldCategory with CategoryFromOrderId = true }
            Expect.isFalse (reviewShowsOrderIdOrigin outsideBudget byOrder) "außerhalb"
            Expect.isTrue (reviewShowsOrderIdOrigin inBudget byOrder) "im Budget"
            Expect.isFalse (reviewShowsOrderIdOrigin inBudget Screen.oldCategory) "Kategorie anderer Herkunft"

        testCase "„Neueste Buchungen“: gedämpft außerhalb, Gelb ohne Kategorie erst mit geladenen Konten" <| fun () ->
            let color accounts entry = Components.Overview.View.recentCategoryColor accounts entry
            let outside, inside = Screen.accountsWith false, Screen.accountsWith true
            for label, entry in Screen.all do
                Expect.equal (color outside entry) Client.DesignSystem.Tokens.Colors.textMuted $"{label}: außerhalb"
            Expect.equal (color inside Screen.valuation) Client.DesignSystem.Tokens.Colors.attention "ohne Kategorie"
            Expect.equal (color inside Screen.oldCategory) "" "mit Kategorie"
            for accounts in [ Types.NotAsked; Types.Loading; Types.Failure "x" ] do
                Expect.equal (color accounts Screen.valuation) "" $"{accounts}: noch offen, ob es im Budget steht"
    ]

/// „Kategorie setzen“ für die Auswahl: gesperrt, wenn sicher jede gewählte Buchung außerhalb des Budgets steht.
[<Tests>]
let selectionTests =
    let depot = Screen.accountId
    let giro = Guid.Parse "0195e8a4-0000-7000-8000-0000000000ab"
    let entryOn (account: Guid) (n: int) =
        { Screen.valuation with Id = Guid.Parse $"0195f8a4-0000-7000-8000-0000000001{n:D2}"; AccountId = account }
    let depotRows = [ entryOn depot 1; entryOn depot 2 ]
    let giroRow = entryOn giro 3
    let accounts : Types.RemoteData<LedgerAccountsView> =
        let account id name onBudget : LedgerAccountView =
            { Id = id; Name = name; Kind = LedgerBankAccount; OnBudget = onBudget; YnabAccountId = None; Closed = false }
        Types.Success { Accounts = [ account depot "Depot erfunden" false; account giro "Giro erfunden" true ]; DefaultAccountId = None }
    /// „Alle Konten“ mit den geladenen Zeilen `rows`, der Treffer hat `total`.
    let listed (rows: LedgerEntryView list) (total: int) (selection: Selection) : Model =
        let model, _ = Components.Ledger.State.init ()
        { model with
            Accounts = accounts
            SelectedFilter = Some AllAccounts
            Entries = Types.Success rows
            TotalCount = total
            HasMoreEntries = total > List.length rows
            Categories = Types.Success []
            CategoriesLoadedAt = Some DateTime.Now
            Selection = selection }
    let picked rows = Picked (rows |> List.map (fun (e: LedgerEntryView) -> e.Id) |> Set.ofList)
    let onDepot (model: Model) = { model with SelectedFilter = Some (OneAccount depot) }

    let locked =
        [ "gewählt, geladen", listed (giroRow :: depotRows) 3 (picked depotRows)
          "gewählt, eine nur gemerkt",
          { listed [ depotRows.[0] ] 1 (picked depotRows) with PickedRows = Map.ofList [ depotRows.[1].Id, depotRows.[1] ] }
          "alle außer der im Budget, alles geladen", listed (giroRow :: depotRows) 3 (AllExcept (Set.singleton giroRow.Id))
          "alle im Depot, nicht alles geladen", onDepot (listed depotRows 40 (AllExcept Set.empty)) ]
    let free =
        [ "gemischt", listed (giroRow :: depotRows) 3 (picked (giroRow :: depotRows))
          "eine gewählte ist unbekannt", listed [ depotRows.[0] ] 1 (picked depotRows)
          "alle, nicht alles geladen", listed depotRows 40 (AllExcept Set.empty)
          "Konten nicht geladen", { listed depotRows 2 (picked depotRows) with Accounts = Types.Loading } ]

    testList "Konto außerhalb des Budgets: „Kategorie setzen“ für die Auswahl" [
        // Der Knopf blieb frei und bot Kategorien an, die der Server für jede gewählte Buchung überspringt.
        testCase "gesperrt mit Grund, wenn sicher alle gewählten Buchungen außerhalb stehen, sonst frei" <| fun () ->
            for label, model in locked do
                Expect.equal (selectionCategoryDisabledReason model) (Some "Außerhalb des Budgets gibt es keine Kategorien") label
            for label, model in free do
                Expect.isNone (selectionCategoryDisabledReason model) label
            Expect.isNone (selectionCategoryDisabledReason (onDepot (listed depotRows 2 NoSelection))) "ohne Auswahl kein Grund"

        testCase "gesperrt öffnet `update` keinen Picker und schickt keine Kategorie" <| fun () ->
            let isBatch = function RunCategoryBatch _ -> true | _ -> false
            for expected, cases in [ false, locked; true, free ] do
                for label, model in cases do
                    let opened, _, _ = Screen.run ToggleBatchCategoryPicker model
                    Expect.equal opened.BatchCategoryPickerOpen expected $"{label}: Picker"
                    let started, sent, _ = Screen.run (StartCategoryBatch (Some (YnabCategoryId Screen.categoryId))) model
                    Expect.equal (started.BatchRunning.IsSome, List.exists isBatch sent) (expected, expected) $"{label}: Aufruf"

        testCase "bleiben bei offenem Picker nur Buchungen außerhalb gewählt, schließt er" <| fun () ->
            let opened, _, _ = Screen.run ToggleBatchCategoryPicker (listed (giroRow :: depotRows) 3 (picked (giroRow :: depotRows)))
            Expect.isTrue opened.BatchCategoryPickerOpen "gemischt offen"
            let left, _, _ = Screen.run (ToggleRowSelected giroRow.Id) opened
            Expect.equal left.Selection (picked depotRows) "Auswahl"
            Expect.isFalse left.BatchCategoryPickerOpen "Picker zu"
    ]
