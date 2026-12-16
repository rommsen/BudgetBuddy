module Tests.BudgetPanelOverviewTests

// budgeting-me13q: das Budget-Panel ohne Auswahl (Summen des Monats, „Braucht dich“), was eine Zeile dort tut, der
// Rückweg aus dem Detail und der zweite Klick auf die gewählte Zeile. Reine Funktionen und das echte `update`; die
// Aufrufe hinter `update` liegen in Lambdas und laufen unter .NET nie.

open Expecto
open Shared.Domain
open Shared.Budgeting
open Types
open Components.Budget.Types
open Components.Budget.Month
open Components.Budget.MonthStart
open Components.Budget.PanelOverview
open Components.Budget.InspectorView

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private target (goal: decimal) (rhythm: TargetRhythm) (kind: TargetKind) : Target =
    { Goal = eur goal; Rhythm = rhythm; Kind = kind; Date = None; NeedsWholeAmount = Some true; Day = None; CreatedIn = None }

let private cat (name: string) (available: decimal) (underfunded: decimal option) : BudgetCategory =
    { Id = System.Guid.NewGuid()
      Name = name
      Assigned = eur 0m
      Activity = eur 0m
      Available = eur available
      Underfunded = underfunded |> Option.map eur
      Target = underfunded |> Option.map (fun _ -> target 100m (Months 1) Need)
      Pause = None; OpenWriteBack = None; TargetInYnab = None; Deactivated = None; CarryoverInYnab = None; ActivityInYnab = None }

let private monthOf (groups: BudgetGroup list) : BudgetMonth =
    { Month = "2026-11-01"; ToBeBudgeted = eur 0m; ToBeBudgetedInYnab = None; MonthOverspent = None; PreviousMonthOverspent = None; MonthOverspentParts = None; PreviousMonthOverspentParts = None; CopiedAt = None; Groups = groups }

let private frame : BudgetFrame =
    { CurrentMonth = "2026-11-01"; Months = [ "2026-10-01"; "2026-11-01"; "2026-12-01" ]; CategoryOrder = []; MonthStartHidden = [] }

let private update msg model =
    let next, _, external = Components.Budget.State.update msg model
    next, external

let private step msg model = fst (update msg model)

let private selectedId (m: Model) = m.Selected |> Option.map (fun s -> s.CategoryId)

// ============================================
// Summen des Monats
// ============================================

let private totalsTests =
    let withTarget name t = { cat name 0m None with Target = Some t }
    testList "Summen des Monats" [
        test "Zugewiesen, Aktivität und Verfügbar summieren alle Kategorien ungerundet" {
            let month =
                monthOf
                    [ { Name = "Alltag"
                        Categories =
                          [ { cat "Essen" -12.505m None with Assigned = eur 100.004m; Activity = eur -112.509m }
                            { cat "Alt" 5m None with Deactivated = Some true; Activity = eur -5m } ] }
                      { Name = "Wohnen"; Categories = [ { cat "Miete" 20.001m None with Assigned = eur 20.001m } ] } ]
            let totals = monthTotals month
            Expect.equal totals.Assigned (eur 120.005m) "Zugewiesen"
            Expect.equal totals.Activity (eur -117.509m) "Aktivität"
            Expect.equal totals.Available (eur 12.496m) "Verfügbar"
        }
        test "Targets im Monat: monatlich voll, alle 3 Monate ein Drittel, pausiert, deaktiviert und ohne Monatswert nicht" {
            let monthly = withTarget "Essen" (target 300m (Months 1) Need)
            let quarterly = withTarget "Versicherung" (target 100m (Months 3) Need)
            let paused = { withTarget "Reise" (target 500m (Months 1) Need) with Pause = Some PausedInBb }
            let deactivated = { withTarget "Alt" (target 70m (Months 1) Need) with Deactivated = Some true }
            let balance = withTarget "Polster" (target 1000m NoRhythm TargetBalance)
            let month = monthOf [ { Name = "Alltag"; Categories = [ monthly; quarterly; paused; deactivated; balance ] } ]
            Expect.equal (monthTotals month).TargetsMonthly (eur (300m + 100m / 3m)) "300 + ein Drittel von 100, ungerundet"
            for name, c, expected in
                [ "pausiert zählt nicht", paused, 0m
                  "deaktiviert zählt nicht", deactivated, 0m
                  "Art ohne Monatswert zählt nicht", balance, 0m
                  "alle 3 Monate zählt ein Drittel", quarterly, 100m / 3m ] do
                Expect.equal (monthTotals (monthOf [ { Name = "G"; Categories = [ c ] } ])).TargetsMonthly (eur expected) name
        }
        test "Filter, Suche und Einklappen ändern die Summen nicht" {
            let month =
                monthOf
                    [ { Name = "Alltag"; Categories = [ cat "Essen" -30m (Some 20m); cat "Kino" 10m None ] }
                      { Name = "Wohnen"; Categories = [ cat "Miete" 5m None ] } ]
            let model = { init () with Frame = Success frame; Month = Success month }
            let changed =
                model |> step (SelectFilter OverdrawnOnly) |> step (CategorySearchChanged "kino") |> step (ToggleGroup "Wohnen")
            match model.Month, changed.Month with
            | Success before, Success after -> Expect.equal (monthTotals after) (monthTotals before) "gleich"
            | _ -> failtest "der Monat bleibt geladen"
            Expect.equal (monthTotals month).Available (eur -15m) "über alle Kategorien"
        }
        test "Ohne Kategorie stehen alle Summen auf 0 Euro" {
            let totals = monthTotals (monthOf [])
            Expect.equal [ totals.Assigned; totals.Activity; totals.Available; totals.TargetsMonthly ] [ eur 0m; eur 0m; eur 0m; eur 0m ] "0"
        }
    ]

// ============================================
// Zeilen „Braucht dich“
// ============================================

let private rowName (row: NeedsYouRow) =
    match row with
    | NeedsOverdrawn c -> $"überzogen {c.Name}"
    | NeedsMissing (c, m) -> $"fehlt {c.Name} {m.Amount}"
    | NeedsAllMissing n -> $"alle {n}"
    | NeedsTargetCheck n -> $"prüfen {n}"

let private needsYouTests =
    let current = Some CurrentMonth
    testList "Zeilen Braucht dich" [
        test "Reihenfolge: überzogen, dann fehlt in der Reihenfolge der Liste, zuletzt Targets prüfen" {
            let month =
                monthOf
                    [ { Name = "Alltag"; Categories = [ cat "Kino" 10m (Some 20m); cat "Essen" -30m None ] }
                      { Name = "Wohnen"; Categories = [ cat "Strom" 0m (Some 5m); cat "Miete" -1m None ] } ]
            Expect.equal
                (needsYou current (HintsKnown 2) month |> List.map rowName)
                [ "überzogen Essen"; "überzogen Miete"; "fehlt Kino 20"; "fehlt Strom 5"; "prüfen 2" ]
                "Reihenfolge"
        }
        test "Eine überzogene Kategorie mit Fehlbetrag steht nur als überzogen da, pausiert ohne Minus gar nicht" {
            let month =
                monthOf
                    [ { Name = "Alltag"
                        Categories = [ cat "Essen" -30m (Some 1600m); { cat "Reise" 0m (Some 50m) with Pause = Some PausedInBb } ] } ]
            Expect.equal (needsYou current (HintsKnown 0) month |> List.map rowName) [ "überzogen Essen" ] "nur überzogen"
        }
        test "Höchstens fünf Kategorie-Zeilen, danach Alle mit der Zahl des Filters Fehlt" {
            let missing = [ for i in 1..6 -> cat $"F{i}" 0m (Some (decimal i)) ]
            let month = monthOf [ { Name = "Alltag"; Categories = cat "Essen" -1m None :: missing } ]
            let rows = needsYou current (HintsKnown 0) month |> List.map rowName
            Expect.equal rows [ "überzogen Essen"; "fehlt F1 1"; "fehlt F2 2"; "fehlt F3 3"; "fehlt F4 4"; "alle 6" ] "fünf und Alle 6"
            Expect.equal (filterCount MissingOnly month.Groups) 6 "n ist die Zahl des Filters"
            let exactlyFive = monthOf [ { Name = "Alltag"; Categories = missing |> List.take 5 } ]
            Expect.hasLength (needsYou current (HintsKnown 0) exactlyFive) 5 "genau fünf: keine Zeile Alle"
        }
        test "Mehr als fünf überzogene stehen alle da, fehlende dann nur über Alle" {
            let overdrawn = [ for i in 1..6 -> cat $"U{i}" -1m None ]
            let month = monthOf [ { Name = "Alltag"; Categories = overdrawn @ [ cat "Kino" 0m (Some 3m) ] } ]
            Expect.equal
                (needsYou current (HintsKnown 0) month |> List.map rowName)
                ([ for i in 1..6 -> $"überzogen U{i}" ] @ [ "alle 1" ])
                "sechs überzogene und Alle 1"
        }
        test "Targets prüfen nur mit bekannter Zahl über 0 und nicht im vergangenen Monat" {
            let empty = monthOf [ { Name = "Alltag"; Categories = [ cat "Kino" 5m None ] } ]
            let checkRows kind hints = needsYou kind hints empty |> List.map rowName
            Expect.equal (checkRows current (HintsKnown 3)) [ "prüfen 3" ] "laufender Monat"
            Expect.equal (checkRows (Some FutureMonth) (HintsKnown 3)) [ "prüfen 3" ] "kommender Monat"
            Expect.equal (checkRows (Some PastMonth) (HintsKnown 3)) [] "vergangener Monat"
            Expect.equal (checkRows current (HintsKnown 0)) [] "0"
            Expect.equal (checkRows current HintsPending) [] "lädt"
            Expect.equal (checkRows current (HintsUnreadable "kaputt")) [] "nicht lesbar"
            Expect.equal (checkRows None (HintsKnown 3)) [] "Monatsart unbekannt"
        }
        test "Ohne offenen Punkt ist die Liste leer" {
            Expect.equal (needsYou current (HintsKnown 0) (monthOf [])) [] "leer"
        }
    ]

// ============================================
// Was eine Zeile tut, Panel ohne Auswahl
// ============================================

let private actionTests =
    let essen = cat "Essen" -30m None
    let kino = cat "Kino" 10m (Some 20m)
    let strom = cat "Strom" 3m None
    let month =
        monthOf [ { Name = "Alltag"; Categories = [ essen; kino ] }; { Name = "Wohnen"; Categories = [ strom ] } ]
    let model = { init () with Frame = Success frame; Month = Success month }
    testList "Was eine Zeile in Braucht dich tut" [
        test "Eine Kategorie-Zeile wählt die Kategorie mit Tab Geld im Modus Zuweisen und klappt ihre Gruppe auf" {
            let start = { model with Tab = HistoryTab; Filter = MissingOnly } |> step (ToggleGroup "Alltag")
            let chosen = start |> step (NeedsYouCategoryClicked essen.Id)
            Expect.equal (selectedId chosen) (Some essen.Id) "gewählt"
            Expect.equal chosen.Tab MoneyTab "Tab Geld"
            Expect.equal (chosen.TabMoney |> Option.map (fun t -> t.Mode)) (Some AssignMode) "Zuweisen"
            Expect.isEmpty chosen.CollapsedGroups "Alltag wieder auf"
            Expect.equal chosen.Filter MissingOnly "der Filter bleibt"
        }
        test "Eine Kategorie-Zeile tut während eines Monatswechsels nichts" {
            let changing = model |> step (SelectMonth "2026-12-01")
            Expect.isTrue (monthChanging changing) "der Wechsel läuft"
            Expect.isNone (selectedId (changing |> step (NeedsYouCategoryClicked essen.Id))) "keine Auswahl aus dem alten Monat"
        }
        test "Jede Zeile schickt ihre Nachricht: Kategorie wählen, Filter Fehlt, Seite der Prüfung" {
            Expect.equal (needsYouRowMsg (NeedsOverdrawn essen)) (NeedsYouCategoryClicked essen.Id) "überzogen"
            Expect.equal (needsYouRowMsg (NeedsMissing (kino, eur 20m))) (NeedsYouCategoryClicked kino.Id) "fehlt"
            Expect.equal (needsYouRowMsg (NeedsAllMissing 7)) (SelectFilter MissingOnly) "Alle"
            Expect.equal (needsYouRowMsg (NeedsTargetCheck 3)) OpenTargetCheck "Targets prüfen"
        }
        test "Targets prüfen öffnet die Seite, Alle setzt den Filter Fehlt" {
            let _, external = update (needsYouRowMsg (NeedsTargetCheck 3)) model
            Expect.equal external ShowTargetCheck "Targets prüfen"
            Expect.equal (model |> step (needsYouRowMsg (NeedsAllMissing 1))).Filter MissingOnly "Filter Fehlt"
        }
        test "Ohne Auswahl mit Monat die Übersicht, ohne Monat leer, beim Laden mit Auswahl das Skeleton" {
            Expect.equal (emptyPanel model) (PanelOverview month) "Übersicht"
            Expect.equal (emptyPanel { model with Month = Loading }) PanelBlank "ohne Monat leer"
            Expect.equal (emptyPanel { model with Month = Failure "kaputt" }) PanelBlank "Ladefehler leer"
            let chosen = model |> step (SelectCategory kino.Id)
            Expect.equal (emptyPanel { chosen with Month = Loading }) PanelLoading "Skeleton"
        }
        test "Beim Monatswechsel bleibt die Übersicht des alten Monats stehen" {
            let changing = model |> step (SelectMonth "2026-12-01")
            Expect.equal (emptyPanel changing) (PanelOverview month) "der alte Monat"
        }
        test "Braucht dich zum Zustand der Seite liest Monatsart und Prüfung" {
            Expect.equal (needsYouOf model |> List.map rowName) [ "überzogen Essen"; "fehlt Kino 20" ] "ohne geladene Prüfung"
            Expect.equal (needsYouOf { model with Month = Loading }) [] "ohne Monat"
        }
    ]

// ============================================
// Rückweg und zweiter Klick
// ============================================

let private secondClickTests =
    let food = { cat "Lebensmittel" 80m None with Assigned = eur 900m }
    let trip = cat "Urlaub" -30.5m None
    let month = { monthOf [ { Name = "Alltag"; Categories = [ food; trip ] } ] with ToBeBudgeted = eur 100m }
    let model = { init () with Frame = Success frame; Month = Success month }
    testList "Rückweg und zweiter Klick" [
        test "Zweimal dieselbe Zeile ergibt keine Auswahl" {
            let twice = model |> step (CategoryRowClicked food.Id) |> step (CategoryRowClicked food.Id)
            Expect.isNone twice.Selected "abgewählt"
        }
        test "Erst A, dann B ergibt B" {
            let other = model |> step (CategoryRowClicked food.Id) |> step (CategoryRowClicked trip.Id)
            Expect.equal (selectedId other) (Some trip.Id) "B"
        }
        test "Der zweite Klick mit offener Eingabe im Tab Geld geht denselben Weg wie Schließen" {
            let editing =
                { (model |> step (CategoryRowClicked food.Id)) with Tab = MoneyTab }
                |> step (SwitchMoneyMode AssignMode)
                |> step (AssignTextChanged "+20")
            Expect.isSome (editing.TabMoney |> Option.bind (fun t -> t.Entry)) "die Eingabe ist offen"
            let byClick, clickExternal = update (CategoryRowClicked food.Id) editing
            let byClose, closeExternal = update CloseInspector editing
            Expect.equal byClick byClose "dasselbe Modell"
            Expect.equal clickExternal closeExternal "dieselbe Meldung"
            Expect.isNone byClick.Selected "abgewählt"
            Expect.isNonEmpty byClick.AssignQueue "die Eingabe wird wie beim Schließen gespeichert"
        }
        test "SelectCategory mit derselben Id wählt nicht ab" {
            let again = model |> step (SelectCategory food.Id) |> step (SelectCategory food.Id)
            Expect.equal (selectedId again) (Some food.Id) "bleibt gewählt"
        }
    ]

[<Tests>]
let tests =
    testList "Budget-Panel ohne Auswahl" [ totalsTests; needsYouTests; actionTests; secondClickTests ]
