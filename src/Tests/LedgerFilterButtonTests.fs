module LedgerFilterButtonTests

// ledger-q1hw2 (ADR 0053): die Filter-Knöpfe am Payee und an der Kategorie im Detail lösen
// das Zellmenü aus ledger-rfq5p ab. Die Beschriftungen und der Lesepfad stammen aus
// ledger-rfq5p; neu sind die Beschriftung der Knöpfe, der Rückbau des Zellmenüs und die
// Reduzierer-Pfade, die das Detail offen lassen. Eigene Fixture-Ids (Präfix 0195c1f0).

open System
open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.QueryHandlers
open Components.Ledger.Types
open Components.Ledger.View
open Types

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private categoryGuid = Guid.Parse "0195c1f0-0000-7000-8000-000000000001"
let private otherCategoryGuid = Guid.Parse "0195c1f0-0000-7000-8000-000000000002"

let private view (payee: string option) (categoryId: Guid option) : LedgerEntryView = {
    UserName = None
    Id = Guid.Parse "0195c1f0-0000-7000-8000-000000000100"
    AccountId = Guid.Parse "0195c1f0-0000-7000-8000-000000000200"
    Date = DateTime(2026, 10, 1)
    Amount = eur -10m
    Payee = payee
    Memo = None
    CategoryName = categoryId |> Option.map (fun _ -> "Lebensmittel")
    CategoryId = categoryId
    CategoryGroupName = categoryId |> Option.map (fun _ -> "Alltag")
    Reconciled = false
    SplitCategoryGroupNames = Map.empty
    Splits = []
    Origin = MirroredFromYnab
    Removal = None
    NeedsReview = false
    Flag = NoFlag
    OpenQuestion = None
    IsTransfer = false
    TransferAccountId = None
    AmountLockReason = None
    SplitLockReason = None
    ExternalLinks = []
    PossibleDuplicate = None; CategoryFromOrderId = false; ReplacedCounterpartDate = None
}

let private split : TransactionSplit =
    { Target = ToCategory (YnabCategoryId categoryGuid, "Lebensmittel"); Amount = eur -5m; Memo = None }

let private freshModel () : Model =
    let model, _ = Components.Ledger.State.init ()
    model

let private dispatched (cmd: Elmish.Cmd<'msg>) : 'msg list =
    let collected = ResizeArray<'msg>()
    cmd |> List.iter (fun effect -> effect collected.Add)
    List.ofSeq collected

let private update msg model = Components.Ledger.State.update msg model

let private storedEntry : Entry = {
    Id = EntryId (Guid.Parse "0195c1f0-0000-7000-8000-000000000100")
    AccountId = LedgerAccountId (Guid.Parse "0195c1f0-0000-7000-8000-000000000200")
    Date = DateTime(2026, 10, 1)
    Amount = eur -10m
    Payee = Some "REWE"
    Memo = None
    Category = Some { CategoryId = YnabCategoryId categoryGuid; CategoryName = "Lebensmittel" }
    Splits = []
    Cleared = Uncleared
    TransferEntryId = None
    TransferAccountId = None
    SplitTransferCounterparts = Map.empty
    Removal = None
    Approved = true
    FlagColor = None
    FlagName = None
    OpenQuestion = None
    ReviewMarkWriteBackFailure = None
    CategorizationWriteBackFailure = None
    FlagWriteBackFailure = None
    MemoWriteBackFailure = None
    AmountWriteBackFailure = None
    PayeeWriteBackFailure = None
    LinkedToYnab = false
    PushToYnabFailure = None
    PayeeBeforeTransfer = None
    PossibleDuplicate = None; PendingReplacement = None; MergedIntoEntryId = None; AwaitsCounterpartLink = false
}

[<Tests>]
let filterButtonTests =
    testList "Filter-Knöpfe im Detail (ledger-q1hw2, ADR 0053)" [

        testList "Beschriftung der Knöpfe" [
            test "Der Payee-Knopf trägt den vollen Namen" {
                Expect.equal
                    (payeeFilterLabel (view (Some "Stadtwerke Musterstadt GmbH") None))
                    (Some "Nur Buchungen von Stadtwerke Musterstadt GmbH zeigen")
                    "voller Name, keine Kürzung"
            }
            test "Der Payee-Knopf fehlt ohne Payee, bei leerem Text und bei Leerzeichen" {
                for payee in [ None; Some ""; Some "   " ] do
                    Expect.isNone (payeeFilterLabel (view payee None)) $"kein Knopf für {payee}"
            }
            test "Der Kategorie-Knopf trägt die voll qualifizierte Kategorie" {
                let entry = view (Some "REWE") (Some categoryGuid)
                Expect.equal (categoryFilterLabel inBudget entry) (Some "Nur Buchungen in Alltag: Lebensmittel zeigen") "voller Name"
            }
            test "Der Kategorie-Knopf fehlt bei Split, ohne Kategorie und beim Übertrag ohne Kategorie" {
                Expect.isNone (categoryFilterLabel inBudget (view (Some "REWE") None)) "ohne Kategorie"
                Expect.isNone
                    (categoryFilterLabel inBudget { view (Some "REWE") (Some categoryGuid) with Splits = [ split ] })
                    "Split"
                Expect.isNone
                    (categoryFilterLabel inBudget { view (Some "Umbuchung") None with IsTransfer = true })
                    "Übertrag ohne Kategorie"
            }
            test "Auch eine in YNAB gelöschte Buchung bekommt beide Knöpfe (Filtern ändert die Buchung nicht)" {
                let entry = { view (Some "REWE") (Some categoryGuid) with Removal = Some RemovedInYnab }
                Expect.isSome (payeeFilterLabel entry) "Payee"
                Expect.isSome (categoryFilterLabel inBudget entry) "Kategorie"
            }
        ]

        testList "Beschriftung der Einträge" [
            test "payeeMenuLabel nennt den Payee" {
                Expect.equal (payeeMenuLabel (view (Some "REWE") None)) (Some "Nach REWE filtern") "Eintrag mit Payee"
            }
            test "payeeMenuLabel liefert None ohne Payee, bei leerem Text und bei Leerzeichen" {
                for payee in [ None; Some ""; Some "   " ] do
                    Expect.isNone (payeeMenuLabel (view payee None)) $"kein Eintrag für {payee}"
            }
            test "categoryMenuLabel nimmt den Text der PC-Zelle" {
                let entry = view (Some "REWE") (Some categoryGuid)
                Expect.equal (categoryMenuLabel inBudget entry) (Some "Nach Alltag: Lebensmittel filtern") "voll qualifiziert"
                Expect.equal (categoryMenuLabel inBudget entry) (Some $"Nach {categoryLabelQualified inBudget entry} filtern") "gleicht der Zelle"
            }
            test "categoryMenuLabel liefert None bei Buchung ohne Kategorie" {
                Expect.isNone (categoryMenuLabel inBudget (view (Some "REWE") None)) "keine CategoryId"
            }
            test "categoryMenuLabel liefert None bei Split, auch mit einer einzigen Kategorie (ADR 0038)" {
                let entry = { view (Some "REWE") None with Splits = [ split ] }
                Expect.isNone (categoryMenuLabel inBudget entry) "Split zeigt keine einzelne Kategorie"
                let withId = { view (Some "REWE") (Some categoryGuid) with Splits = [ split ] }
                Expect.isNone (categoryMenuLabel inBudget withId) "auch mit gesetzter Id"
            }
            test "categoryMenuLabel liefert None bei Übertrag ohne Kategorie" {
                let entry = { view (Some "Umbuchung") None with IsTransfer = true }
                Expect.isNone (categoryMenuLabel inBudget entry) "ein Übertrag ohne Kategorie hat nichts zu filtern"
            }
        ]

        testList "Lesepfad" [
            // ledger-w3r9d, seit ledger-cmd1j ohne YNAB-Ziel: eine nicht verknüpfte Buchung bekommt keinen Sperrgrund.
            test "toEntryView setzt für eine nicht verknüpfte Buchung keine Betragssperre" {
                Expect.isFalse storedEntry.LinkedToYnab "nicht verknüpft"
                let view = ReadModel.toEntryView Map.empty Map.empty Map.empty MirroredFromYnab storedEntry
                Expect.isNone view.AmountLockReason "kein Sperrgrund"
            }
            test "toEntryView füllt CategoryId aus der Kategorie der Buchung" {
                let view = ReadModel.toEntryView Map.empty Map.empty Map.empty MirroredFromYnab storedEntry
                Expect.equal view.CategoryId (Some categoryGuid) "die Id der Kategorie, nicht ein Nachschlagen über den Namen"
            }
            test "toEntryView lässt CategoryId bei Buchung ohne Kategorie und bei Split leer" {
                let ohne = ReadModel.toEntryView Map.empty Map.empty Map.empty MirroredFromYnab { storedEntry with Category = None }
                Expect.isNone ohne.CategoryId "ohne Kategorie"
                let aufgeteilt =
                    ReadModel.toEntryView Map.empty Map.empty Map.empty MirroredFromYnab
                        { storedEntry with Category = None; Splits = [ split ] }
                Expect.isNone aufgeteilt.CategoryId "Split"
            }
            // ledger-rjhwp: die Links kommen aus Payee und dem AKTUELLEN Memo der Buchung
            // (ein in BB bearbeitetes Memo ist die Grundlage, nicht das ursprüngliche).
            test "toEntryView füllt ExternalLinks aus Payee und aktuellem Memo" {
                let amazon = { storedEntry with Payee = Some "AMAZON PAYMENTS"; Memo = Some "01305-304-1234567-7654321 Lampe" }
                let view = ReadModel.toEntryView Map.empty Map.empty Map.empty MirroredFromYnab amazon
                Expect.equal
                    (view.ExternalLinks |> List.map (fun l -> l.Label))
                    [ "Bestellung 304-1234567-7654321" ]
                    "Bestellnummer aus dem Memo"
                Expect.stringContains view.ExternalLinks.Head.Url "orderID=304-1234567-7654321" "Deep-Link mit Id"
            }
            test "toEntryView: ein bearbeitetes Memo ersetzt die Grundlage der Erkennung" {
                let before = { storedEntry with Payee = Some "AMAZON PAYMENTS"; Memo = Some "304-1234567-7654321" }
                let after = { before with Memo = Some "Geschenk" }
                let linksOf e = (ReadModel.toEntryView Map.empty Map.empty Map.empty MirroredFromYnab e).ExternalLinks |> List.map (fun l -> l.Label)
                Expect.equal (linksOf before) [ "Bestellung 304-1234567-7654321" ] "vorher: Deep-Link"
                Expect.equal (linksOf after) [ "Amazon Orders" ] "nachher: nur die Bestellübersicht"
            }
            test "toEntryView: Buchung ohne Treffer und ohne Memo hat keine Links" {
                let view = ReadModel.toEntryView Map.empty Map.empty Map.empty MirroredFromYnab { storedEntry with Memo = None }
                Expect.isEmpty view.ExternalLinks "REWE ist weder Amazon noch PayPal"
            }
        ]

        testList "Reduzierer" [
            let filtered =
                { (freshModel ()) with
                    Filters =
                        { noFilters with
                            CategoryIds = Set.ofList [ otherCategoryGuid; Guid.NewGuid() ]
                            DateRange = Some { Quick = Some ThisYear; From = Some (DateTime(2026, 1, 1)); To = None }
                            Search = Some "Alt"
                            AmountMin = Some 5m
                            WithoutCategory = true }
                    OnlyNeedsReview = true
                    SelectedFilter = Some (OneAccount (Guid.Parse "0195c1f0-0000-7000-8000-000000000200"))
                    NextPage = 3
                    Selection = Picked (Set.ofList [ Guid.NewGuid() ])
                    DetailFor = Some (view (Some "REWE") None)
                    // Am PC (Panel) bleibt das Detail offen; am Handy schließt „alle zeigen“ am Payee es (ledger-zfj78,
                    // `LedgerDetailOrderTests`).
                    DetailForm = DetailPanel
                    History = Success [] }

            // ledger-d9z3n: der Knopf am Payee setzt die Suche auf den Payee, sie steht auch im Feld.
            test "FilterByRowPayee setzt die Suche auf den Payee, lässt das Detail offen und lädt neu" {
                let updated, cmd, _ = update (FilterByRowPayee "REWE") filtered
                Expect.equal updated.Filters.Search (Some "REWE") "Suche gesetzt"
                Expect.equal updated.SearchDraft "REWE" "der Payee steht im Suchfeld"
                Expect.isGreaterThan updated.SearchVersion filtered.SearchVersion "eine wartende Eingabe ist überholt"
                Expect.equal updated.Filters.CategoryIds filtered.Filters.CategoryIds "Kategorien bleiben"
                Expect.equal updated.Filters.DateRange filtered.Filters.DateRange "Zeitraum bleibt"
                Expect.equal updated.Filters.AmountMin filtered.Filters.AmountMin "Betrag bleibt"
                Expect.isTrue updated.Filters.WithoutCategory "Ohne Kategorie bleibt"
                Expect.isTrue updated.OnlyNeedsReview "Zu prüfen bleibt"
                Expect.equal updated.SelectedFilter filtered.SelectedFilter "Konto bleibt"
                Expect.equal updated.DetailFor filtered.DetailFor "Detail bleibt offen, dieselbe Buchung"
                Expect.equal updated.History filtered.History "Historie bleibt stehen"
                Expect.contains (dispatched cmd) (RunLoadEntriesPage 0) "lädt neu"
            }

            test "FilterByRowCategory ersetzt die Auswahl, schaltet Ohne Kategorie aus und lässt den Rest stehen" {
                let updated, cmd, _ = update (FilterByRowCategory categoryGuid) filtered
                Expect.equal updated.Filters.CategoryIds (Set.singleton categoryGuid) "genau diese Id"
                Expect.isFalse updated.Filters.WithoutCategory "Ohne Kategorie aus (ADR 0048)"
                Expect.equal updated.Filters.DateRange filtered.Filters.DateRange "Zeitraum bleibt"
                Expect.equal updated.Filters.AmountMin filtered.Filters.AmountMin "Betrag bleibt"
                Expect.equal updated.Filters.Search (Some "Alt") "Suche bleibt"
                Expect.isTrue updated.OnlyNeedsReview "Zu prüfen bleibt"
                Expect.equal updated.SelectedFilter filtered.SelectedFilter "Konto bleibt"
                Expect.equal updated.DetailFor filtered.DetailFor "Detail bleibt offen, dieselbe Buchung"
                Expect.equal updated.History filtered.History "Historie bleibt stehen"
                Expect.contains (dispatched cmd) (RunLoadEntriesPage 0) "lädt neu"
            }

            test "Beide Filter-Nachrichten leeren die Auswahl und setzen die Seite auf 0" {
                for msg in [ FilterByRowPayee "REWE"; FilterByRowCategory categoryGuid ] do
                    let updated, _, _ = update msg filtered
                    Expect.equal updated.NextPage 0 $"Seite 0 nach {msg}"
                    Expect.equal updated.Selection NoSelection $"Auswahl leer nach {msg}"
            }

            test "Nach FilterByRowPayee trägt die Seitenanfrage den Payee als Suche" {
                let updated, _, _ = update (FilterByRowPayee "REWE") filtered
                let query = Components.Ledger.State.buildPageQuery updated Components.Ledger.Types.AllAccounts 0
                Expect.equal query.Search (Some "REWE") "Anfrage mit Suche"
                Expect.equal query.Page 0 "ab Seite 0"
            }

            test "Nach FilterByRowCategory trägt die Seitenanfrage genau die Kategorie ohne Ohne-Kategorie" {
                let updated, _, _ = update (FilterByRowCategory categoryGuid) filtered
                let query = Components.Ledger.State.buildPageQuery updated Components.Ledger.Types.AllAccounts 0
                Expect.equal query.CategoryIds [ categoryGuid ] "Anfrage mit einer Kategorie"
                Expect.isFalse query.WithoutCategory "ohne Ohne-Kategorie"
            }
        ]
    ]
