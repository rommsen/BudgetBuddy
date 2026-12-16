module Tests.WithoutYnabSurfaceTests

// Ohne YNAB verschwindet YNAB aus der Oberfläche (ynab-sync-hvgyk, Etappe 4 Punkt 7). Der Root liest „ohne YNAB“ aus
// seinen Einstellungen (`WithoutYnabSince`) und gibt es an Kassenbuch und Budget weiter, die Abruf-Karte bekommt es in
// der View. Jede Stelle mit Text oder Knopf zu YNAB ist hier mit beiden Schalterständen geprüft, auf der Ebene, auf der
// sie entschieden wird. Die Sätze des Servers prüfen ihre eigenen Testdateien (MoveMoneyTests, AssignManyTests,
// LedgerBookingCaptureTests, IngSettingsTests, LedgerTransferPairWithoutYnabTests, LedgerCashBookingTests).

open System
open Expecto
open Types
open Shared.Domain
open Shared.Budgeting
open Components.Budget.Types

let private since = DateTime(2027, 2, 2, 8, 0, 0, DateTimeKind.Utc)

let private settings (withoutYnabSince: DateTime option) : AppSettingsView =
    { Comdirect = None
      Ynab = Some { HasToken = true; DefaultBudgetId = Some (YnabBudgetId "b"); DefaultAccountId = None; QuickAddAccountId = None }
      Sync = { DaysToFetch = 30; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 360 }
      Ing = None
      WithoutYnabSince = withoutYnabSince }

let private rootModel () : State.Model =
    let settingsModel, _ = Components.Settings.State.init ()
    let rulesModel, _ = Components.Rules.State.init ()
    let ledgerModel, _ = Components.Ledger.State.init ()
    { CurrentPage = Page.Overview
      Feedback = None
      Pwa = Pwa.initialState
      Settings = settingsModel
      Fetch = Components.Fetch.Types.init
      Rules = rulesModel
      Ledger = ledgerModel
      Budget = Components.Budget.State.init ()
      Overview = Components.Overview.Types.init
      Reports = Components.Reports.Types.initAt (DateTime(2026, 12, 1))
      Factsheets = Components.Factsheets.Types.initAt (System.DateTime(2026, 12, 1))
      SettingsReturn = Page.Overview; Linking = State.noLinking }

let private settingsMsg (msg: Components.Settings.Types.Msg) (model: State.Model) : State.Model =
    State.update (State.SettingsMsg msg) model |> fst

/// Die Einstellungen laden gerade: so setzt `LoadSettings` den Stand. `LoadSettings` selbst baut einen Abruf über den
/// Remoting-Proxy, der unter .NET wirft; deshalb hier der Stand und eine Nachricht ohne Abruf.
let private whileLoading (model: State.Model) : State.Model =
    { model with Settings = { model.Settings with Settings = Loading } }
    |> settingsMsg Components.Settings.Types.IngCardRevealed

let private seenBy (model: State.Model) : bool * bool = model.Ledger.WithoutYnab, model.Budget.WithoutYnab

[<Tests>]
let rootTests =
    testList "Ohne YNAB: der Root gibt den Schalter weiter" [
        test "vor dem Laden gilt „mit YNAB“" {
            Expect.equal (seenBy (rootModel ())) (false, false) "Kassenbuch und Budget mit YNAB"
            Expect.equal (seenBy (rootModel () |> whileLoading)) (false, false) "beim Laden"
        }
        test "geladene Einstellungen mit `WithoutYnabSince`: Kassenbuch und Budget ohne YNAB, ohne ihn mit YNAB" {
            let without = rootModel () |> settingsMsg (Components.Settings.Types.SettingsLoaded (Ok (settings (Some since))))
            Expect.equal (seenBy without) (true, true) "ohne YNAB"
            let withYnab = rootModel () |> settingsMsg (Components.Settings.Types.SettingsLoaded (Ok (settings None)))
            Expect.equal (seenBy withYnab) (false, false) "mit YNAB"
        }
        test "ein Ladefehler gilt als „mit YNAB“, auch nach einem früheren Stand ohne YNAB" {
            let failed =
                rootModel ()
                |> settingsMsg (Components.Settings.Types.SettingsLoaded (Ok (settings (Some since))))
                |> whileLoading
            Expect.equal (seenBy failed) (false, false) "beim Neulesen"
            let failed = failed |> settingsMsg (Components.Settings.Types.SettingsLoaded (Error "Http error (0)"))
            Expect.equal (seenBy failed) (false, false) "nach dem Fehler"
        }
        test "die Abruf-Karte liest denselben Wert (`withoutYnabOf`), nur geladen und gesetzt heißt ohne YNAB" {
            let withoutYnabOf = Components.Settings.Types.withoutYnabOf
            Expect.isFalse (withoutYnabOf NotAsked) "nicht geladen"
            Expect.isFalse (withoutYnabOf Loading) "lädt"
            Expect.isFalse (withoutYnabOf (Failure "x")) "Fehler"
            Expect.isFalse (withoutYnabOf (Success (settings None))) "mit YNAB"
            Expect.isTrue (withoutYnabOf (Success (settings (Some since)))) "ohne YNAB"
        }

        // Review zu ynab-sync-hvgyk: beim Kaltstart auf `#/ledger` kam der Spiegel-Stand vor den Einstellungen an, und
        // der Lauf im Hintergrund startete trotz „ohne YNAB“ („Spiegeln gescheitert: BB läuft ohne YNAB.“). Aufgezählt
        // wird jede Reihenfolge von Einstellungen und Antworten auf das Lesen des Spiegel-Stands durch das echte Root-
        // `update` (Doktrin Punkt 20). Das Orakel: ein Lauf startet nie, solange die Einstellungen fehlen, nie ohne YNAB,
        // und mit YNAB am Ende genau einmal.
        test "der Spiegel läuft im Hintergrund erst, wenn die Einstellungen „mit YNAB“ sagen, in jeder Reihenfolge" {
            let stale = { RanAt = DateTime(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc); Outcome = MirrorRunFailed "alt" }
            // Nur `Cmd.ofMsg`, `Cmd.map` und `Cmd.batch` werden ausgeführt; ein Abruf steckt hinter einem Lambda des
            // Kassenbuchs und wird hier nicht gestartet, seine Antwort schickt der Test selbst.
            let dispatched (cmd: Elmish.Cmd<State.Msg>) =
                let sent = ResizeArray<State.Msg>()
                cmd |> List.iter (fun effect -> effect sent.Add)
                List.ofSeq sent
            let isRun msg = match msg with State.LedgerMsg Components.Ledger.Types.RunMirror -> true | _ -> false
            let isReload msg = match msg with State.LedgerMsg Components.Ledger.Types.LoadMirrorStatus -> true | _ -> false
            let mutable walks = 0
            for withoutYnabSince in [ None; Some since ] do
                let start =
                    let root = rootModel ()
                    { root with
                        CurrentPage = Page.Ledger
                        // Die Konten der Karte „Konten“ laden schon: so baut `SettingsLoaded` keinen Abruf.
                        Settings = { root.Settings with Settings = Loading; IngYnabAccounts = Loading }
                        Ledger = { root.Ledger with LastMirrorRun = Loading; MirrorStatusGeneration = 1 } }
                // `pending`: die Generation eines offenen Lesens des Spiegel-Stands. `runs`: gestartete Läufe.
                let rec explore (model: State.Model) (settingsDelivered: bool) (pending: int option) (runs: int) (path: string list) =
                    let step (name: string) (msg: State.Msg) (settingsNow: bool) =
                        let next, cmd = State.update msg model
                        let sent = dispatched cmd
                        let runs' = runs + (sent |> List.filter isRun |> List.length)
                        let path' = name :: path
                        let where = String.concat " > " (List.rev path')
                        if not settingsNow then Expect.equal runs' 0 $"kein Lauf vor den Einstellungen: {where}"
                        if withoutYnabSince.IsSome then Expect.equal runs' 0 $"kein Lauf ohne YNAB: {where}"
                        // Ein neues Lesen läuft synchron durch das Kassenbuch und erhöht die Generation.
                        let next, pending' =
                            if sent |> List.exists isReload then
                                let reloaded, _ = State.update (State.LedgerMsg Components.Ledger.Types.LoadMirrorStatus) next
                                reloaded, Some reloaded.Ledger.MirrorStatusGeneration
                            else
                                next, (if name = "Spiegel-Stand" then None else pending)
                        explore next settingsNow pending' runs' path'
                    let mutable moved = false
                    if not settingsDelivered then
                        moved <- true
                        step
                            "Einstellungen"
                            (State.SettingsMsg (Components.Settings.Types.SettingsLoaded (Ok (settings withoutYnabSince))))
                            true
                    match pending with
                    | Some generation ->
                        moved <- true
                        step
                            "Spiegel-Stand"
                            (State.LedgerMsg (Components.Ledger.Types.MirrorStatusLoaded (generation, Ok (Some stale))))
                            settingsDelivered
                    | None -> ()
                    if not moved then
                        walks <- walks + 1
                        let where = String.concat " > " (List.rev path)
                        let expected = if withoutYnabSince.IsSome then 0 else 1
                        Expect.equal runs expected $"Läufe am Ende ({where})"
                explore start false (Some 1) 0 []
            Expect.equal walks 4 "beide Reihenfolgen je Schalterstand"
        }
    ]

// --------------------------------------------
// Kassenbuch
// --------------------------------------------

let private pendingReplacement : LedgerEntryView =
    { Id = Guid.Parse "0195f6a1-0000-7000-8000-000000000001"
      AccountId = Guid.Parse "0195f6a2-0000-7000-8000-000000000001"
      Date = DateTime(2027, 2, 3)
      Amount = { Amount = -81.90m; Currency = "EUR" }
      Payee = Some "Bauhaus"
      Memo = None
      CategoryName = None
      CategoryId = None
      CategoryGroupName = None
      Reconciled = false
      SplitCategoryGroupNames = Map.empty
      Splits = []
      Origin = MirroredFromYnab
      Removal = None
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
      LinkedToYnab = true
      AwaitsYnab = false
      PushToYnabFailure = None
      SplitLocks = Some { CannotSplitReason = None; CannotChangeReason = None; ReplacementPending = true }
      ExternalLinks = []
      PossibleDuplicate = None
      CategoryFromOrderId = false; ReplacedCounterpartDate = None }

[<Tests>]
let ledgerTests =
    let open' = Components.Ledger.View.headerActionsFor
    let mirrors (actions: Components.Ledger.View.LedgerHeaderAction list) =
        actions
        |> List.filter (fun a -> a = Components.Ledger.View.MirrorIcon || a = Components.Ledger.View.MirrorButton)
    testList "Ohne YNAB: Kassenbuch" [
        test "„Jetzt spiegeln“ fehlt ohne YNAB auf beiden Tabs, mit YNAB steht es in beiden Formen" {
            for onRules in [ false; true ] do
                Expect.isEmpty (mirrors (open' true onRules 3)) $"ohne YNAB, Regeln {onRules}"
                Expect.equal
                    (mirrors (open' false onRules 3))
                    [ Components.Ledger.View.MirrorIcon; Components.Ledger.View.MirrorButton ]
                    $"mit YNAB, Regeln {onRules}"
            Expect.equal
                (open' true false 3)
                [ Components.Ledger.View.FetchIcon
                  Components.Ledger.View.FetchButton
                  Components.Ledger.View.ReviewButton 3
                  Components.Ledger.View.CaptureBooking ]
                "Buchungen ohne YNAB: der Rest bleibt in seiner Folge"
        }
        test "Sheet „Betrag“: ohne YNAB nur der Satz zur Bank-Referenz" {
            Expect.equal
                (Components.Ledger.Types.amountNoteFor true)
                "Bei einer importierten Buchung bleibt die Bank-Referenz erhalten."
                "ohne YNAB"
            Expect.equal
                (Components.Ledger.Types.amountNoteFor false)
                "Geht auch an YNAB. Bei einer importierten Buchung bleibt die Bank-Referenz erhalten."
                "mit YNAB"
        }
        test "Verwerfen außerhalb des Durchgehens: ohne YNAB „Verworfen“, mit YNAB wie bisher" {
            let entryId = Guid.NewGuid()
            let toastOf (withoutYnab: bool) =
                let model, _ = Components.Ledger.State.init ()
                let _, _, external =
                    Components.Ledger.State.update
                        (Components.Ledger.Types.ReviewDiscarded (entryId, Ok ()))
                        { model with WithoutYnab = withoutYnab }
                match external with
                | Components.Ledger.Types.ShowToastWithAction (text, _, _) -> text
                | other -> failtest $"Toast erwartet, war {other}"
            Expect.equal (toastOf true) "Verworfen" "ohne YNAB"
            Expect.equal (toastOf false) "Verworfen, nicht nach YNAB gegangen" "mit YNAB"
        }
        test "offener Ersatz ohne Fehlschlag: ohne YNAB ein Satz ohne YNAB, mit YNAB wie bisher" {
            let reasonOf withoutYnab =
                Components.Ledger.Types.categoryHintFor withoutYnab None pendingReplacement |> Option.map (fun h -> h.Reason)
            Expect.equal
                (reasonOf true)
                (Some "Die Aufteilung ist nicht abgeschlossen. Verwerfen, Löschen und Wiederherstellen gehen deshalb nicht.")
                "ohne YNAB"
            Expect.equal
                (reasonOf false)
                (Some "Der Ersatz ist in YNAB noch nicht bestätigt. Erneut senden oder den Spiegel abwarten.")
                "mit YNAB"
            // Die Leiste im Detail nimmt den Schalter mit.
            match Components.Ledger.View.detailNoticeWithPayee true None None None None None None NotAsked pendingReplacement with
            | Some (Components.Ledger.View.CategoryNotice hint) ->
                Expect.equal hint.Reason Components.Ledger.Types.replacementPendingAfterYnabText "Leiste ohne YNAB"
            | other -> failtest $"Kategorie-Leiste erwartet, war {other}"
        }
        test "ein alter Spiegel-Stand startet ohne YNAB keinen Lauf im Hintergrund, mit YNAB schon" {
            let stale = Some { RanAt = DateTime(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc); Outcome = MirrorRunFailed "BB läuft ohne YNAB." }
            let after withoutYnab =
                let model, _ = Components.Ledger.State.init ()
                let model = { model with WithoutYnab = withoutYnab; YnabModeKnown = true; MirrorStatusGeneration = 1 }
                let next, _, _ = Components.Ledger.State.update (Components.Ledger.Types.MirrorStatusLoaded (1, Ok stale)) model
                next.MirrorRunning
            Expect.isFalse (after true) "ohne YNAB kein Lauf"
            Expect.isTrue (after false) "mit YNAB läuft er"
        }
        test "der leere Zustand „Noch kein Konto“ bietet ohne YNAB kein „Jetzt spiegeln“ an, mit YNAB schon" {
            Expect.isFalse (Components.Ledger.View.emptyStateOffersMirror true) "ohne YNAB"
            Expect.isTrue (Components.Ledger.View.emptyStateOffersMirror false) "mit YNAB"
        }
        test "die Kopfzeile nennt ohne YNAB keinen Spiegel-Stand" {
            let run = Success (Some { RanAt = DateTime(2027, 1, 1, 8, 0, 0, DateTimeKind.Utc); Outcome = MirrorRunFailed "BB läuft ohne YNAB." })
            Expect.isNone (Components.Ledger.View.lastRunSubtitle true run) "ohne YNAB"
            Expect.isNone (Components.Ledger.View.lastRunSubtitle true (Success None)) "ohne YNAB, nie gelaufen"
            Expect.isSome (Components.Ledger.View.lastRunSubtitle false run) "mit YNAB"
        }
    ]

// --------------------------------------------
// Abruf-Karte
// --------------------------------------------

[<Tests>]
let fetchTests =
    let counts = { emptyFetchCounts with NewEntries = 3; Held = 1 }
    testList "Ohne YNAB: Abruf-Karte" [
        test "ein unsicheres Duplikat wartet auf dich, ohne YNAB ohne „nach YNAB“" {
            Expect.equal (Components.Fetch.Types.resultSentence true [] counts) "1 vielleicht doppelt, wartet auf dich." "ohne YNAB, Einzahl"
            Expect.equal
                (Components.Fetch.Types.resultSentence true [] { counts with Held = 2 })
                "2 vielleicht doppelt, warten auf dich."
                "ohne YNAB, Mehrzahl"
            Expect.equal
                (Components.Fetch.Types.resultSentence false [] counts)
                "1 vielleicht doppelt, wartet auf dich und geht erst danach nach YNAB."
                "mit YNAB"
        }
    ]

// --------------------------------------------
// Budget, Historie und Kategorien
// --------------------------------------------

let private run (origin: HistoryOrigin) : GeneralHistoryRow =
    RunRow
        { RunId = Guid.NewGuid()
          Origin = origin
          OccurredAt = DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc)
          Month = "2026-12-01"
          Text = "Lauf"
          Amount = { Amount = 10m; Currency = "EUR" }
          Status = RunWritten
          Lines = [] }

[<Tests>]
let budgetTests =
    let ynabFilters = [ RunsOf HistoryOrigin.ObservedInYnab; RunsOf HistoryOrigin.TakenOverFromYnab ]
    let shownYnab (filters: RunFilter list) = filters |> List.filter (fun f -> List.contains f ynabFilters)
    testList "Ohne YNAB: Budget und Kategorien" [
        test "Kopf: ohne YNAB der Knopf „Kategorien verwalten“ statt Menü ⋮, mit YNAB das Menü mit beiden Einträgen" {
            Expect.equal (Components.Budget.Types.budgetHeadAction true) Components.Budget.Types.ManageCategoriesButton "ohne YNAB"
            Expect.equal
                (Components.Budget.Types.budgetHeadAction false)
                (Components.Budget.Types.BudgetMenu [ Components.Budget.Types.ManageCategories; Components.Budget.Types.WriteTargetsToYnab ])
                "mit YNAB"
        }
        test "Dialog „Targets nach YNAB schreiben“ nur mit dem Menüeintrag" {
            Expect.isFalse (Components.Budget.Types.offersTargetsToYnab (Components.Budget.Types.budgetHeadAction true)) "ohne YNAB"
            Expect.isTrue (Components.Budget.Types.offersTargetsToYnab (Components.Budget.Types.budgetHeadAction false)) "mit YNAB"
            Expect.isFalse
                (Components.Budget.Types.offersTargetsToYnab (Components.Budget.Types.BudgetMenu [ Components.Budget.Types.ManageCategories ]))
                "Menü ohne den Eintrag"
        }
        test "Targets anwenden läuft: ohne YNAB ohne „nach YNAB“" {
            Expect.equal (Components.Budget.Types.applyingText true) "Wird angewendet …" "ohne YNAB"
            Expect.equal (Components.Budget.Types.applyingText false) "Schreibe nach YNAB ..." "mit YNAB"
        }
        test "Monat ohne sichtbare Kategorie: ohne YNAB ohne „YNAB liefert“" {
            Expect.equal
                (Components.Budget.Types.noCategoriesText true)
                "Für diesen Monat gibt es keine sichtbaren Kategorien."
                "ohne YNAB"
            Expect.equal
                (Components.Budget.Types.noCategoriesText false)
                "YNAB liefert für diesen Monat keine sichtbaren Kategorien."
                "mit YNAB"
        }
        test "Historie: der Leertext ohne Filter nennt ohne YNAB keine Änderungen aus YNAB" {
            Expect.equal
                (Components.Budget.History.emptyText true AllRuns)
                "Noch keine Einträge. Targets anwenden, Verschieben, Zuweisen, Target-Änderungen und Pausen erscheinen hier."
                "ohne YNAB"
            Expect.stringContains (Components.Budget.History.emptyText false AllRuns) "Änderungen aus YNAB" "mit YNAB"
        }
        test "Historie: die YNAB-Filter stehen ohne YNAB nur bei Einträgen dieser Art, mit YNAB immer" {
            let filtersFor withoutYnab rows = Components.Budget.History.runFiltersFor withoutYnab rows
            let decided = run (Decision MovementOrigin.MoneyMoved)
            Expect.isEmpty (shownYnab (filtersFor true (Success [ decided ]))) "ohne YNAB, keine Einträge aus YNAB"
            Expect.isEmpty (shownYnab (filtersFor true Loading)) "ohne YNAB, lädt"
            Expect.equal
                (shownYnab (filtersFor true (Success [ decided; run HistoryOrigin.ObservedInYnab ])))
                [ RunsOf HistoryOrigin.ObservedInYnab ]
                "ohne YNAB, mit Zuweisung in YNAB"
            Expect.equal
                (shownYnab (filtersFor true (Success [ run HistoryOrigin.TakenOverFromYnab; run HistoryOrigin.ObservedInYnab ])))
                ynabFilters
                "ohne YNAB, mit beiden"
            Expect.equal (filtersFor false (Success [ decided ])) Components.Budget.History.runFilters "mit YNAB alle"
            Expect.equal
                (filtersFor true (Success [ decided ]))
                (Components.Budget.History.runFilters |> List.filter (fun f -> not (List.contains f ynabFilters)))
                "die übrigen Filter bleiben"
        }
        test "Kategorien-Sheet: ohne YNAB keine Sätze zu YNAB, mit YNAB wie bisher" {
            Expect.isNone (Components.Budget.CategoriesView.categoryTransferNote true) "Kategorie ohne YNAB"
            Expect.equal
                (Components.Budget.CategoriesView.categoryTransferNote false)
                (Some "Name und Gruppe werden nach YNAB übertragen.")
                "Kategorie mit YNAB"
            Expect.isNone (Components.Budget.CategoriesView.groupTransferNote true) "Gruppe ohne YNAB"
            Expect.equal (Components.Budget.CategoriesView.groupTransferNote false) (Some "Der Name wird nach YNAB übertragen.") "Gruppe mit YNAB"
            Expect.isNone (Components.Budget.CategoriesView.deactivatedNoteFor true) "deaktiviert ohne YNAB"
            Expect.equal
                (Components.Budget.CategoriesView.deactivatedNoteFor false)
                (Some "In YNAB noch sichtbar, dort ausblenden.")
                "deaktiviert mit YNAB"
            Expect.equal
                (Components.Budget.CategoriesView.activeSwitchTextFor true)
                "Deaktiviert verschwindet sie aus Auswahl und Budget. Buchungen und Historie bleiben."
                "Schalter Kategorie ohne YNAB"
            Expect.equal
                (Components.Budget.CategoriesView.activeSwitchTextFor false)
                Components.Budget.CategoriesView.ActiveSwitchText
                "Schalter Kategorie mit YNAB"
            Expect.equal
                (Components.Budget.CategoriesView.groupActiveSwitchTextFor true)
                "Deaktiviert verschwindet sie samt ihren Kategorien aus Auswahl und Budget. Buchungen und Historie bleiben."
                "Schalter Gruppe ohne YNAB"
            Expect.equal
                (Components.Budget.CategoriesView.groupActiveSwitchTextFor false)
                Components.Budget.Categories.GroupActiveSwitchText
                "Schalter Gruppe mit YNAB"
        }
    ]

// --------------------------------------------
// Einstellungen
// --------------------------------------------

let private settingsModel (withoutYnabSince: DateTime option) : Components.Settings.Types.Model =
    let model, _ = Components.Settings.State.init ()
    { model with Settings = Success (settings withoutYnabSince) }

[<Tests>]
let settingsTests =
    testList "Ohne YNAB: Einstellungen" [
        test "oben steht ohne YNAB die Karte „Konten“, mit YNAB und vor dem Laden „YNAB Verbindung“" {
            let topCardOf = Components.Settings.Types.topCardOf
            Expect.equal (topCardOf (settingsModel (Some since))) Components.Settings.Types.AccountsCard "ohne YNAB"
            Expect.equal (topCardOf (settingsModel None)) Components.Settings.Types.YnabConnectionCard "mit YNAB"
            let loading, _ = Components.Settings.State.init ()
            Expect.equal (topCardOf loading) Components.Settings.Types.YnabConnectionCard "vor dem Laden"
        }
        test "die Karte „Konten“ lädt die Konten aus dem Kassenbuch, sobald die Einstellungen ohne YNAB da sind" {
            let loaded (withoutYnabSince: DateTime option) =
                let model, _ = Components.Settings.State.init ()
                let after, _, _ = Components.Settings.State.update (Components.Settings.Types.SettingsLoaded (Ok (settings withoutYnabSince))) model
                after.IngYnabAccounts
            Expect.equal (loaded (Some since)) Loading "ohne YNAB: die Auswahl lädt"
            Expect.equal (loaded None) NotAsked "mit YNAB ohne ING-Konten: nichts geladen"
        }
        test "eine gespeicherte Kontenwahl steht danach im Stand, ohne YNAB auch ohne Token" {
            let account = YnabAccountId (Guid.NewGuid())
            let model, _ = Components.Settings.State.init ()
            let noToken (withoutYnabSince: DateTime option) =
                { model with Settings = Success { settings withoutYnabSince with Ynab = None } }
            let after (msg: Components.Settings.Types.Msg) (start: Components.Settings.Types.Model) =
                let m, _, _ = Components.Settings.State.update msg start
                match m.Settings with
                | Success s -> s.Ynab
                | _ -> failtest "Einstellungen erwartet"
            let quickAdd = after (Components.Settings.Types.QuickAddAccountSet (account, Ok ())) (noToken (Some since))
            Expect.equal (quickAdd |> Option.bind (fun y -> y.QuickAddAccountId)) (Some account) "Quick-Add ohne YNAB"
            let import = after (Components.Settings.Types.DefaultAccountSet (account, Ok ())) (noToken (Some since))
            Expect.equal (import |> Option.bind (fun y -> y.DefaultAccountId)) (Some account) "Import ohne YNAB"
            Expect.isNone (after (Components.Settings.Types.QuickAddAccountSet (account, Ok ())) (noToken None)) "mit YNAB ohne Token wie bisher"
        }
        test "Karte ING: ohne YNAB heißt das Zielkonto „Konto“, die Texte drumherum ohne YNAB" {
            let without = Components.Settings.Types.ingTargetWords true
            let words = [ without.Label; without.Loading; without.NotLoaded; without.Choose; without.LoadFailed; without.Unknown; without.UnknownNotLoaded ]
            for word in words do
                Expect.isFalse (word.Contains "YNAB") $"ohne YNAB: {word}"
            Expect.equal without.Label "Konto" "Beschriftung"
            Expect.equal (Components.Settings.Types.ingTargetWords false).Label "YNAB-Konto" "mit YNAB"
            Expect.equal
                (Components.Settings.Types.ingTargetName true (Failure "x") (YnabAccountId (Guid.NewGuid())))
                "Konto (nicht geladen)"
                "nach … ohne YNAB"
            Expect.equal
                (Components.Settings.Types.ingTargetName false (Failure "x") (YnabAccountId (Guid.NewGuid())))
                "YNAB-Konto (nicht geladen)"
                "nach … mit YNAB"
        }
        test "Karte ING: der Stichtag-Satz ohne YNAB nur mit dem ersten Satz" {
            Expect.equal (Components.Settings.Types.ingStartDateNote true) "Buchungen vor dem Stichtag holt BB nicht." "ohne YNAB"
            Expect.equal
                (Components.Settings.Types.ingStartDateNote false)
                "Buchungen vor dem Stichtag holt BB nicht. Bis dahin kommen sie über YNAB."
                "mit YNAB"
        }
        test "Karte Lena: ohne YNAB ohne die YNAB-Flag-Farbe" {
            Expect.equal (Components.Settings.Types.lenaFlagColorDescription true) "Die Flag-Farbe für „Lena fragen“" "ohne YNAB"
            Expect.equal
                (Components.Settings.Types.lenaFlagColorDescription false)
                "Die YNAB-Flag-Farbe, die Sie in YNAB Lena genannt haben"
                "mit YNAB"
        }
    ]
