/// Die allgemeine Budget-Historie `#/budget/history` (budgeting-h7q4v): reine Übergänge und die Zeilen nach §7.11
/// (budgeting-yarty). Die Zeilen (Durchläufe,
/// Pausen, Target-Änderungen) bildet `generalHistoryRows` in `Shared.Budgeting`, hier liegen Filter, Aufklappen
/// und die Rückkehr.
module Components.Budget.History

open Shared.Budgeting
open Types
open Client.DesignSystem
open Components.Budget.Types
open Components.Budget.Inspector

/// Die Filter nach Art in ihrer Reihenfolge: erst was in BB entschieden wurde, dann was aus YNAB kam
/// (budgeting-dgrp7). Target-Änderungen und Pausen stehen bei dem, was in BB entschieden wurde (budgeting-r5h2n).
let runFilters : RunFilter list =
    [ AllRuns
      RunsOf (Decision MovementOrigin.TargetsApplied)
      RunsOf (Decision MovementOrigin.MoneyMoved)
      RunsOf (Decision MovementOrigin.MoneyAssigned)
      TargetChanges
      RunsOf HistoryOrigin.ObservedInYnab
      RunsOf HistoryOrigin.TakenOverFromYnab ]

/// Die Filter, die die Auswahl zeigt. Ohne YNAB (ynab-sync-hvgyk) stehen „In YNAB zugewiesen“ und „Aus YNAB übernommen“
/// nur, wenn die geladene Historie Durchläufe dieser Herkunft hat; neue entstehen dann nicht mehr.
let runFiltersFor (withoutYnab: bool) (rows: RemoteData<GeneralHistoryRow list>) : RunFilter list =
    if not withoutYnab then
        runFilters
    else
        let loaded =
            match rows with
            | Success loaded -> loaded
            | NotAsked
            | Loading
            | Failure _ -> []
        let hasRunsOf (origin: HistoryOrigin) =
            loaded |> List.exists (function RunRow run -> run.Origin = origin | TargetRow _ -> false)
        runFilters
        |> List.filter (fun filter ->
            match filter with
            | RunsOf HistoryOrigin.ObservedInYnab -> hasRunsOf HistoryOrigin.ObservedInYnab
            | RunsOf HistoryOrigin.TakenOverFromYnab -> hasRunsOf HistoryOrigin.TakenOverFromYnab
            | _ -> true)

let runFilterLabel (filter: RunFilter) : string =
    match filter with
    | AllRuns -> "Alle"
    | RunsOf (Decision MovementOrigin.TargetsApplied) -> "Targets anwenden"
    | RunsOf (Decision MovementOrigin.MoneyMoved) -> "Verschieben"
    | RunsOf (Decision MovementOrigin.MoneyAssigned) -> "Zuweisen"
    | TargetChanges -> "Targets"
    | RunsOf HistoryOrigin.ObservedInYnab -> "In YNAB zugewiesen"
    // Wie die Zeile der Übernahme ("Aus YNAB übernommen, N Kategorien").
    | RunsOf HistoryOrigin.TakenOverFromYnab -> "Aus YNAB übernommen"

/// Die Zeilen, die der Filter zeigt: Alle zeigt alles, "Targets" nur Pausen und Target-Änderungen, jeder andere
/// nur Durchläufe seiner Herkunft (budgeting-r5h2n).
let shownRows (filter: RunFilter) (rows: GeneralHistoryRow list) : GeneralHistoryRow list =
    match filter with
    | AllRuns -> rows
    | TargetChanges -> rows |> List.filter (function TargetRow _ -> true | RunRow _ -> false)
    | RunsOf origin -> rows |> List.filter (function RunRow r -> r.Origin = origin | TargetRow _ -> false)

/// Nur ein Durchlauf Targets anwenden klappt auf: Verschieben und Zuweisen stehen ganz in ihrer Zeile.
let expandable (run: HistoryRun) : bool =
    run.Origin = Decision MovementOrigin.TargetsApplied && not (List.isEmpty run.Lines)

/// Steht der Durchlauf aufgeklappt? Nur ein aufklappbarer kann offen sein.
let isRunOpen (history: GeneralHistory) (run: HistoryRun) : bool =
    expandable run && history.Expanded.Contains run.RunId

/// Der Leertext der Liste (budgeting-c6vn4, A9): ohne Filter nennt er, was hier erscheint. Die Filter aus
/// YNAB nennen, was fehlt: dort entsteht nichts durch einen Durchlauf in BB (budgeting-dgrp7).
/// Ohne YNAB (ynab-sync-hvgyk) entfallen im Leertext ohne Filter die Änderungen aus YNAB.
let emptyText (withoutYnab: bool) (filter: RunFilter) : string =
    match filter with
    | AllRuns when withoutYnab ->
        "Noch keine Einträge. Targets anwenden, Verschieben, Zuweisen, Target-Änderungen und Pausen erscheinen hier."
    | AllRuns ->
        "Noch keine Einträge. Targets anwenden, Verschieben, Zuweisen, Target-Änderungen, Pausen und Änderungen aus YNAB erscheinen hier."
    | TargetChanges -> "Keine Target-Änderungen oder Pausen"
    | RunsOf HistoryOrigin.ObservedInYnab -> "Keine Zuweisungen in YNAB"
    | RunsOf HistoryOrigin.TakenOverFromYnab -> "Keine Übernahme aus YNAB"
    | RunsOf (Decision _) -> "Keine Durchläufe dieser Art"

/// Text und Klassen des Betrags rechts in der Zeile (budgeting-c6vn4, A5), über dieselbe Funktion wie die
/// Einzelzeilen. Eine Verschiebung trägt kein Vorzeichen: ihre Richtung steht im Text.
let runAmount (run: HistoryRun) : string * string =
    match run.Origin with
    | Decision MovementOrigin.MoneyMoved -> Money.formatAmountText false true run.Amount.Amount run.Amount.Currency, Money.signedListAmountClass
    // Eine Summe ohne Richtung: ohne Vorzeichen, mit Währung wie Verschieben.
    | HistoryOrigin.TakenOverFromYnab -> Money.formatAmountText false true run.Amount.Amount run.Amount.Currency, Money.signedListAmountClass
    | Decision MovementOrigin.TargetsApplied
    | Decision MovementOrigin.MoneyAssigned
    | HistoryOrigin.ObservedInYnab -> historyChangeAmount run.Amount

/// Was als Stand eines Durchlaufs dasteht.
type RunBadge =
    /// Dasselbe Badge wie bei einer Bewegung, daneben ein Grund.
    | StatusBadge of HistoryStatus
    /// Ein Teil-Fehlschlag: ein rotes Badge, am Handy kurz ("1 von 3"), am PC lang ("1 von 3
    /// fehlgeschlagen"). Die Gründe stehen in den Einzelzeilen.
    | PartlyFailedBadge of short: string * long: string
    /// Kein Badge: der Durchlauf kam aus YNAB und wurde nicht geschrieben (budgeting-dgrp7).
    | NoBadge

/// Der Stand eines Durchlaufs in den Worten einer Bewegung (budgeting-c6vn4, A6). Ein Teil-Fehlschlag
/// steht ganz im Badge: neben Zeit und Monat passt am Handy kein zweiter Text.
let runBadge (status: RunStatus) : RunBadge =
    match status with
    | RunWritten -> StatusBadge HistoryWritten
    | RunOpen -> StatusBadge HistoryOpen
    | RunChangedInYnab -> StatusBadge HistoryChangedInYnab
    | RunReplacedInBb -> StatusBadge HistoryReplacedInBb
    | RunWithdrawnInBb -> StatusBadge HistoryWithdrawnInBb
    | RunFromYnab -> NoBadge
    | RunFailed reason -> StatusBadge (HistoryFailed reason)
    | RunPartlyFailed (failed, total) -> PartlyFailedBadge ($"{failed} von {total}", $"{failed} von {total} fehlgeschlagen")

let private shortMonthNames =
    [| "Jan."; "Feb."; "März"; "Apr."; "Mai"; "Juni"; "Juli"; "Aug."; "Sept."; "Okt."; "Nov."; "Dez." |]

/// "2026-11-01" als "Nov. 2026", für die zweite Zeile am Handy. Ein unlesbarer Wert bleibt, wie er ist.
let shortMonthYearLabel (month: string) : string =
    match month.Split '-' with
    | [| year; mm; _ |] ->
        match System.Int32.TryParse mm with
        | true, m when m >= 1 && m <= 12 -> $"{shortMonthNames.[m - 1]} {year}"
        | _ -> month
    | _ -> month

/// Ein Eintrag der Seite als Zeile nach §7.11 (budgeting-yarty): Zeit, Kürzel, Text, Betrag. Eine Pause oder
/// Target-Änderung hat keinen Betrag.
let rowItem (row: GeneralHistoryRow) : HistoryList.Item =
    match row with
    | RunRow run ->
        { Key = string run.RunId
          When = historyTimeText run.OccurredAt
          Who = originWho run.Origin
          Text = run.Text
          Amount = Some (fst (runAmount run)) }
    | TargetRow target ->
        { Key = string target.EntryId
          When = historyTimeText target.OccurredAt
          Who = WhoBb
          Text = target.Text
          Amount = None }

/// Der Zusatz unter dem Text einer Zeile (budgeting-yarty): was BB über §7.11 hinaus zeigt.
type RowNote = {
    /// Der Monat der Buchung am PC: „November 2026“.
    Month: string
    /// Derselbe Monat am Handy: „Nov. 2026“.
    ShortMonth: string
    /// Der Stand: geschrieben, fehlgeschlagen mit Grund, teilweise, oder keiner.
    Badge: RunBadge
}

let rowNote (row: GeneralHistoryRow) : RowNote =
    let month, badge =
        match row with
        | RunRow run -> run.Month, runBadge run.Status
        | TargetRow target -> target.Month, (target.Status |> Option.map StatusBadge |> Option.defaultValue NoBadge)
    { Month = monthLabel month; ShortMonth = shortMonthYearLabel month; Badge = badge }

let private withHistory (model: Model) (change: GeneralHistory -> GeneralHistory) : Model =
    { model with GeneralHistory = change model.GeneralHistory }

/// Der Knopf Historie: die Budget-Seite merkt sich die Rückkehr.
let openGeneralHistory (model: Model) : Model =
    withHistory model (fun h -> { h with ReturnPending = true })

/// Die Seite wird betreten: die Einträge kommen neu, Filter und Aufklappen beginnen von vorn.
let enterGeneralHistory (model: Model) : Model =
    withHistory model (fun h ->
        { h with
            Rows = Loading
            Filter = AllRuns
            FilterChoiceOpen = false
            Expanded = Set.empty
            Generation = h.Generation + 1 })

/// "Wiederholen": nur neu laden, Filter und Aufklappen bleiben stehen.
let retryGeneralHistory (model: Model) : Model =
    withHistory model (fun h -> { h with Rows = Loading; Generation = h.Generation + 1 })

/// Eine Antwort mit fremder Generation ist überholt: ein späteres Betreten oder Wiederholen lädt schon.
let applyGeneralHistoryLoaded (generation: int) (result: Result<HistoryEntry list, string>) (model: Model) : Model =
    withHistory model (fun h ->
        if generation <> h.Generation then h
        else
            match result with
            | Ok entries -> { h with Rows = Success (generalHistoryRows entries) }
            | Error message -> { h with Rows = Failure message })

/// Das Feld „Zeigen“ öffnet die Auswahl „Historie zeigen“.
let openRunFilterChoice (model: Model) : Model =
    withHistory model (fun h -> { h with FilterChoiceOpen = true })

/// Die Auswahl schließt ohne Wahl, der Filter bleibt.
let closeRunFilterChoice (model: Model) : Model =
    withHistory model (fun h -> { h with FilterChoiceOpen = false })

/// Eine Wahl in der Auswahl: sie schließt und filtert.
let selectRunFilter (filter: RunFilter) (model: Model) : Model =
    withHistory model (fun h -> { h with Filter = filter; FilterChoiceOpen = false })

/// Ein Tipp klappt auf, ein zweiter zu.
let toggleRun (runId: System.Guid) (model: Model) : Model =
    withHistory model (fun h ->
        let expanded =
            if h.Expanded.Contains runId then h.Expanded.Remove runId else h.Expanded.Add runId
        { h with Expanded = expanded })

/// Der Knopf Zurück: kam die Historie über den Knopf Historie, liegt die Budget-Seite im Browser-Verlauf
/// direkt davor und Zurück geht einen Schritt zurück, statt einen neuen Eintrag anzulegen. Per Link
/// geöffnet, führt es zur Budget-Seite.
let leaveGeneralHistory (model: Model) : ExternalMsg =
    if model.GeneralHistory.ReturnPending then StepBackToBudgetPage else ShowBudgetPage

/// Die Historie wurde woandershin verlassen: das nächste Betreten der Budget-Seite beginnt von vorn.
let abandonGeneralHistory (model: Model) : Model =
    withHistory model (fun h -> { h with ReturnPending = false })
