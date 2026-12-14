module Tests.BudgetListTests

// budgeting-c9z7h: die Budget-Liste mit Status je Zeile (überzogen oder fehlt), getrennten Filtern Fehlt und Überzogen,
// Summen je Gruppe und Gruppen zum Einklappen für die Sitzung. Alles als reine Funktion oder über das echte `update`.

open Expecto
open Shared.Domain
open Shared.Budgeting
open Types
open Components.Budget.Types
open Components.Budget.Month
open Components.Budget.Inspector

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private target : Target =
    { Goal = eur 100m; Rhythm = Months 1; Kind = Need; Date = None; NeedsWholeAmount = Some true; Day = None; CreatedIn = None }

let private cat (name: string) (available: decimal) (underfunded: decimal option) : BudgetCategory =
    { Id = System.Guid.NewGuid()
      Name = name
      Assigned = eur 0m
      Activity = eur 0m
      Available = eur available
      Underfunded = underfunded |> Option.map eur
      Target = underfunded |> Option.map (fun _ -> target)
      Pause = None; OpenWriteBack = None; TargetInYnab = None; Deactivated = None; CarryoverInYnab = None; ActivityInYnab = None }

/// Überzogen mit Fehlbetrag, nur Fehlbetrag, pausiert mit Fehlbetrag, ohne alles.
let private overdrawnWithGap = cat "Essen" -30m (Some 1600m)
let private onlyGap = cat "Kino" 10m (Some 20m)
let private pausedGap = { cat "Reise" 0m (Some 50m) with Pause = Some PausedInBb }
let private plain = cat "Strom" 3m None

let private statusGroups : BudgetGroup list =
    [ { Name = "Alltag"; Categories = [ overdrawnWithGap; onlyGap; pausedGap ] }
      { Name = "Wohnen"; Categories = [ plain ] } ]

let private names (groups: BudgetGroup list) =
    groups |> List.map (fun g -> g.Name, g.Categories |> List.map (fun c -> c.Name))

let private statusTests =
    testList "Status je Zeile und Filter" [
        test "Überzogen geht vor dem Fehlbetrag, ohne Minus zählt der Fehlbetrag, pausiert und ohne Target nichts" {
            Expect.equal (listStatus overdrawnWithGap) Overdrawn "überzogen, kein fehlt"
            Expect.equal (listStatus onlyGap) (Missing (eur 20m)) "fehlt"
            Expect.equal (listStatus pausedGap) NoStatus "pausiert zählt nicht"
            Expect.equal (listStatus plain) NoStatus "nichts"
            Expect.equal (listStatus (cat "Null" 0m None)) NoStatus "0 ist kein Minus"
        }
        test "Die Zeile zeigt fehlt nur ohne Minus" {
            Expect.equal (missingText overdrawnWithGap) None "überzogen statt fehlt"
            Expect.equal (missingText onlyGap) (Some "fehlt 20,00 €") "fehlt"
        }
        test "Eine überzogene Kategorie mit Fehlbetrag steht nur unter Überzogen, eine mit Fehlbetrag ohne Minus nur unter Fehlt" {
            Expect.equal (names (shownGroups MissingOnly "" statusGroups)) [ "Alltag", [ "Kino" ] ] "Fehlt"
            Expect.equal (names (shownGroups OverdrawnOnly "" statusGroups)) [ "Alltag", [ "Essen" ] ] "Überzogen"
        }
        test "Fehlt und Überzogen zählen getrennt, unabhängig von der Suche" {
            Expect.equal (filterChipLabel MissingOnly statusGroups) "Fehlt (1)" "ohne die überzogene"
            Expect.equal (filterChipLabel OverdrawnOnly statusGroups) "Überzogen (1)" "Verfügbar unter 0"
            let searchedAway = shownGroups AllCategories "strom" statusGroups
            Expect.equal (names searchedAway) [ "Wohnen", [ "Strom" ] ] "die Suche zeigt nur Strom"
            Expect.equal (filterCount MissingOnly statusGroups) 1 "die Zahl zählt den ganzen Monat"
        }
    ]

let private totalsGroup : BudgetGroup =
    { Name = "Alltag"
      Categories =
        [ { cat "Essen" -12.505m None with Assigned = eur 100.004m; Activity = eur -112.509m }
          { cat "Kino" 20.001m None with Assigned = eur 20.001m; Activity = eur 0m }
          { cat "Alt" 5m None with Deactivated = Some true; Activity = eur -5m } ] }

let private totalsTests =
    testList "Summen je Gruppe" [
        test "Zugewiesen, Aktivität und Verfügbar summieren Plus und Minus ungerundet, auch deaktivierte" {
            let totals = groupTotals totalsGroup
            Expect.equal totals.Assigned (eur 120.005m) "Zugewiesen"
            Expect.equal totals.Activity (eur -117.509m) "Aktivität"
            Expect.equal totals.Available (eur 12.496m) "Verfügbar"
        }
        test "Eine leere Gruppe summiert 0" {
            let totals = groupTotals { Name = "Leer"; Categories = [] }
            Expect.equal (totals.Assigned.Amount, totals.Activity.Amount, totals.Available.Amount) (0m, 0m, 0m) "0"
        }
        test "Filter und Suche ändern die Summe nicht" {
            let all = visibleGroups Set.empty AllCategories "" [ totalsGroup ] |> List.exactlyOne
            let searched = visibleGroups Set.empty AllCategories "kino" [ totalsGroup ] |> List.exactlyOne
            let filtered = visibleGroups Set.empty OverdrawnOnly "" [ totalsGroup ] |> List.exactlyOne
            Expect.equal (searched.Categories |> List.map (fun c -> c.Name)) [ "Kino" ] "die Suche wirkt auf die Zeilen"
            Expect.equal (filtered.Categories |> List.map (fun c -> c.Name)) [ "Essen" ] "der Filter auch"
            Expect.equal searched.Totals all.Totals "Suche"
            Expect.equal filtered.Totals all.Totals "Filter"
        }
    ]

let private foldTests =
    let collapsed = Set.ofList [ "Alltag" ]
    let rowsOf groups = groups |> List.map (fun (g: ListGroup) -> g.Name, g.Fold, g.Categories |> List.map (fun c -> c.Name))
    testList "Gruppen einklappen" [
        test "Zu ohne Suche und Filter verbirgt die Zeilen, der Kopf bleibt" {
            Expect.equal
                (rowsOf (visibleGroups collapsed AllCategories "" statusGroups))
                [ "Alltag", FoldClosed, []; "Wohnen", FoldOpen, [ "Strom" ] ]
                "Alltag zu"
        }
        test "Mit Suche oder Filter sind alle gezeigten Gruppen offen und ohne Pfeil" {
            Expect.equal
                (rowsOf (visibleGroups collapsed AllCategories "kin" statusGroups))
                [ "Alltag", Unfoldable, [ "Kino" ] ]
                "Suche"
            Expect.equal
                (rowsOf (visibleGroups collapsed MissingOnly "" statusGroups))
                [ "Alltag", Unfoldable, [ "Kino" ] ]
                "Filter"
        }
        test "Nach dem Leeren von Suche und Filter gilt der gespeicherte Zustand wieder" {
            let model = { init () with Month = Success { Month = "2026-11-01"; ToBeBudgeted = eur 0m; ToBeBudgetedInYnab = None; CopiedAt = None; Groups = statusGroups } }
            let step msg m =
                let next, _, _ = Components.Budget.State.update msg m
                next
            let closed = model |> step (ToggleGroup "Alltag")
            let searching = closed |> step (CategorySearchChanged "kin")
            let cleared = searching |> step ClearCategorySearch
            let groupsOf (m: Model) =
                match m.Month with
                | Success month -> rowsOf (visibleGroups m.CollapsedGroups m.Filter m.CategorySearch month.Groups)
                | _ -> []
            Expect.equal (groupsOf searching) [ "Alltag", Unfoldable, [ "Kino" ] ] "mit Suche offen"
            Expect.equal searching.CollapsedGroups (Set.ofList [ "Alltag" ]) "der Zustand bleibt"
            Expect.equal (groupsOf cleared |> List.head) ("Alltag", FoldClosed, []) "nach dem Leeren wieder zu"
            let reopened = cleared |> step (ToggleGroup "Alltag")
            Expect.equal reopened.CollapsedGroups Set.empty "der zweite Klick klappt auf"
        }
        test "Nur Leerzeichen in der Suche zählen nicht als Suche" {
            Expect.equal
                (rowsOf (visibleGroups collapsed AllCategories "   " statusGroups) |> List.head)
                ("Alltag", FoldClosed, [])
                "zu"
        }
    ]

/// Der Monat für Auswahl und Pfeiltasten: Alltag (Essen, Kino), Wohnen (Strom, Gas), Freizeit (Sport).
let private selectionTests =
    let essen, kino, strom, gas, sport = cat "Essen" 1m None, cat "Kino" 1m None, cat "Strom" 1m None, cat "Gas" 1m None, cat "Sport" 1m None
    let groups =
        [ { Name = "Alltag"; Categories = [ essen; kino ] }
          { Name = "Wohnen"; Categories = [ strom; gas ] }
          { Name = "Freizeit"; Categories = [ sport ] } ]
    let month = { Month = "2026-11-01"; ToBeBudgeted = eur 0m; ToBeBudgetedInYnab = None; CopiedAt = None; Groups = groups }
    let model = { init () with Month = Success month }
    let step msg m =
        let next, _, _ = Components.Budget.State.update msg m
        next
    let selectedId (m: Model) = m.Selected |> Option.map (fun s -> s.CategoryId)
    testList "Einklappen und Auswahl" [
        test "Eine gewählte Kategorie bleibt gewählt, wenn ihre Gruppe zuklappt" {
            let chosen = model |> step (SelectCategory strom.Id) |> step (ToggleGroup "Wohnen")
            Expect.equal (selectedId chosen) (Some strom.Id) "bleibt gewählt"
            Expect.equal chosen.CollapsedGroups (Set.ofList [ "Wohnen" ]) "Wohnen zu"
        }
        test "Der Pfeil überspringt die Zeilen einer zugeklappten Gruppe" {
            let down = model |> step (SelectCategory kino.Id) |> step (ToggleGroup "Wohnen") |> step (StepCategory Next)
            Expect.equal (selectedId down) (Some sport.Id) "von Kino über Wohnen zu Sport"
            let up = down |> step (StepCategory Previous)
            Expect.equal (selectedId up) (Some kino.Id) "zurück zu Kino"
        }
        test "Von einer verborgenen Auswahl läuft der Pfeil von ihrer Position aus weiter" {
            let hidden = model |> step (SelectCategory strom.Id) |> step (ToggleGroup "Wohnen")
            Expect.equal (selectedId (hidden |> step (StepCategory Next))) (Some sport.Id) "nach unten"
            Expect.equal (selectedId (hidden |> step (StepCategory Previous))) (Some kino.Id) "nach oben"
        }
        test "Erste und letzte Zeile per Taste überspringen zugeklappte Gruppen" {
            let closed = model |> step (ToggleGroup "Alltag") |> step (ToggleGroup "Freizeit")
            Expect.equal (selectedId (applyPageKey FirstRow closed)) (Some strom.Id) "erste sichtbare"
            Expect.equal (selectedId (applyPageKey LastRow closed)) (Some gas.Id) "letzte sichtbare"
        }
        test "expandGroupOf klappt die Gruppe einer Kategorie auf und lässt die anderen zu" {
            let closed = model |> step (ToggleGroup "Wohnen") |> step (ToggleGroup "Freizeit")
            let opened = expandGroupOf gas.Id closed
            Expect.equal opened.CollapsedGroups (Set.ofList [ "Freizeit" ]) "nur Wohnen auf"
            Expect.equal (expandGroupOf (System.Guid.NewGuid()) closed) closed "unbekannte Kategorie ändert nichts"
        }
        test "Der Zustand bleibt beim Monatswechsel und beim Betreten der Seite" {
            let framed =
                { model with
                    Frame = Success { CurrentMonth = "2026-11-01"; Months = [ "2026-10-01"; "2026-11-01" ]; CategoryOrder = []; MonthStartHidden = [] } }
                |> step (ToggleGroup "Wohnen")
            let switched, _ = select "2026-10-01" framed
            Expect.equal switched.CollapsedGroups (Set.ofList [ "Wohnen" ]) "Monatswechsel"
            let entered, _ = enterPage framed
            Expect.equal entered.CollapsedGroups (Set.ofList [ "Wohnen" ]) "Betreten"
        }
    ]

[<Tests>]
let tests =
    testList "Budget-Liste (c9z7h)" [ statusTests; totalsTests; foldTests; selectionTests ]
