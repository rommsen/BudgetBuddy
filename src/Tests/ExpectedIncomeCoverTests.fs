module Tests.ExpectedIncomeCoverTests

// budgeting-wht0m, ADR 0127 Punkt 6: ein Minus in Zu verteilen, das die offenen erwarteten Einnahmen decken, steht gelb statt
// rot. Die eine Regel (`minusVerdict`), jede Anzeige des Budgets über ihren eigenen Betrag, und die Links aus „Minus
// ausgleichen“ in die Einstellungen. „Zu tun“ prüft `OverviewTodoTests`, Buddy `BuddyFaceTests`, die offene Summe
// `ExpectedIncomeTests`.

open System
open Expecto
open Shared.Domain
open Shared.Budgeting
open Types
open Components.Budget.Types

module SettingsState = Components.Settings.State
module SettingsTypes = Components.Settings.Types
module Incomes = Components.Settings.ExpectedIncomes

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private expected = eur 560m
let private tooLittle = eur 150m

let private category (n: int) (available: decimal) : BudgetCategory =
    { Id = Guid $"00000000-0000-0000-0000-{n:D12}"; Name = $"Kategorie {n}"; Assigned = eur 100m; Activity = eur 0m
      Available = eur available; Underfunded = None; Target = None; Pause = None; Deactivated = None }

let private food = category 1 80m
let private clothes = category 2 -20m

let private january = "2027-01-01"

let private monthWith (toBeBudgeted: decimal) (openIncome: Money option) : BudgetMonth =
    { Month = january; ToBeBudgeted = eur toBeBudgeted; Groups = [ { Name = "Alltag"; Categories = [ food; clothes ] } ]
      MonthOverspent = None; PreviousMonthOverspent = None; MonthOverspentParts = None; PreviousMonthOverspentParts = None
      OpenExpectedIncome = openIncome; CopiedAt = None }

let private page (month: BudgetMonth) : Model =
    { Components.Budget.State.init () with
        Frame = Success { CurrentMonth = january; Months = [ january; "2027-02-01" ]; CategoryOrder = []; MonthStartHidden = [] }
        Month = Success month
        Freshness = MonthRead }

let private step (msg: Msg) (model: Model) : Model =
    let next, _, _ = Components.Budget.State.update msg model
    next

let private onFood (month: BudgetMonth) : Model = page month |> step (SelectCategory food.Id)

let private onBalance (month: BudgetMonth) : Components.Budget.Balance.BalanceSheet =
    match (page month |> step OpenBalance).Balance with
    | Some sheet -> sheet
    | None -> failtest "Minus ausgleichen erwartet"

let private moneyTab (model: Model) : MoneyTabState =
    match model.TabMoney with
    | Some tab -> tab
    | None -> failtest "Tab Geld erwartet"

let private covered = monthWith -182.9m (Some expected)
let private uncovered = monthWith -182.9m (Some tooLittle)
let private without = monthWith -182.9m None

let private ruleTests =
    testList "Die Regel" [
        testCase "Gedeckt ist ein Minus, sobald es mit der offenen Summe genau 0 ergibt, ein Cent zu wenig nicht" <| fun () ->
            Expect.equal (minusVerdict (Some (eur 182.9m)) -182.9m) (CoveredMinus (eur 182.9m)) "genau 0"
            Expect.equal (minusVerdict (Some (eur 182.89m)) -182.9m) UncoveredMinus "ein Cent zu wenig"
            Expect.equal (minusVerdict None -0.01m) UncoveredMinus "ohne offene Summe wie bisher"

        testCase "Ohne Minus gibt es nichts zu decken" <| fun () ->
            for amount in [ 0m; 0.01m ] do
                for openIncome in [ None; Some expected ] do
                    Expect.equal (minusVerdict openIncome amount) NoMinus $"{amount}, {openIncome}"
    ]

let private displayTests =
    testList "Anzeigen im Budget" [
        testCase "Der Block im Kopf ist gelb mit der offenen Summe, wenn sie reicht, sonst rot wie bisher" <| fun () ->
            let block month = Components.Budget.Month.toBeBudgetedBlock (page month)
            Expect.equal (block covered) (Some (Components.Budget.Month.MinusExpected (eur -182.9m, expected))) "gelb"
            Expect.equal (block uncovered) (Some (Components.Budget.Month.MinusLeft (eur -182.9m))) "reicht nicht"
            Expect.equal (block without) (Some (Components.Budget.Month.MinusLeft (eur -182.9m))) "keine offene Summe"
            Expect.equal (block (monthWith 5m (Some expected))) (Some (Components.Budget.Month.MoneyLeft (eur 5m))) "ohne Minus"
            Expect.equal
                (Components.Budget.Balance.expectedButtonLabel (eur -182.9m) expected)
                "Zu verteilen -182,90 €, 560,00 € erwartet, Einzelheiten"
                "Name des Knopfs"

        testCase "Der gelbe Block öffnet Minus ausgleichen wie der rote" <| fun () ->
            let opened, _, _ = Components.Budget.State.update OpenBalance (page covered)
            Expect.isSome opened.Balance "offen"

        // Jede Anzeige urteilt über ihren eigenen Betrag: mit 50 € aus einer Kategorie reichen die 150 € für den Rest.
        testCase "Minus ausgleichen urteilt über den noch offenen Betrag, vor und nach dem Lauf" <| fun () ->
            let sheet = { (onBalance covered) with Texts = Map.empty }
            let tone month sum =
                let texts = if sum = 0m then Map.empty else Map.ofList [ food.Id, string sum ]
                (Components.Budget.Balance.status month { sheet with Texts = texts }).Tone
            Expect.equal (tone covered 0m) Components.Budget.Balance.StatusExpected "gedeckt"
            Expect.equal (tone uncovered 0m) Components.Budget.Balance.StatusOpen "reicht nicht"
            Expect.equal (tone uncovered 50m) Components.Budget.Balance.StatusExpected "der Rest ist gedeckt"
            Expect.equal
                (Components.Budget.Balance.editingStatus (Some expected) (eur -182.9m) 182.9m).Tone
                Components.Budget.Balance.StatusCovered
                "ausgeglichen bleibt grün"
            let run : Components.Budget.Balance.BalanceRun =
                { Month = january; ToBeBudgetedBefore = eur -182.9m; Request = { Direction = ToToBeBudgeted; Lines = []; CommandId = None }
                  Report = { ApplicationId = "a"; Month = january; Lines = []; ActualToBeBudgeted = None }; Undo = None; FollowUp = None }
            let afterRun month = (Components.Budget.Balance.status month { sheet with Run = Some run }).Tone
            Expect.equal (afterRun covered) Components.Budget.Balance.StatusExpected "nach dem Lauf"
            Expect.equal (afterRun uncovered) Components.Budget.Balance.StatusOpen "nach dem Lauf, reicht nicht"

        testCase "Unter dem Status steht der gelbe Satz oder der Link zum Hinterlegen, in anderen Monaten nichts" <| fun () ->
            let hint = Components.Budget.Balance.expectedHint
            Expect.equal (hint true covered) (CoveredMinus expected) "gedeckt"
            Expect.equal (hint true uncovered) UncoveredMinus "reicht nicht"
            Expect.equal (hint true without) UncoveredMinus "keine hinterlegt"
            Expect.equal (hint true (monthWith 0m (Some expected))) NoMinus "kein Minus mehr"
            Expect.equal (hint false without) NoMinus "ein anderer Monat"
            Expect.equal
                (Components.Budget.Balance.expectedCoversText expected)
                "Es kommen noch erwartete Einnahmen von 560,00 €. Sie decken das Minus, du musst nichts ausgleichen."
                "Satz"

        testCase "Die Karte Monat der Übersicht urteilt über Zu verteilen" <| fun () ->
            let verdict month = (Components.Overview.Types.monthSummary month (DateTime(2027, 1, 1))).Verdict
            Expect.equal (verdict covered) (CoveredMinus expected) "gelb"
            Expect.equal (verdict uncovered) UncoveredMinus "rot"

        testCase "Zu verteilen in der Kategorie-Auswahl und unter decken folgt derselben Regel" <| fun () ->
            let picker month =
                (Components.Budget.MovesView.counterpartPickerProps (page month) month (moneyTab (onFood month)) ignore).ToBeBudgeted
            Expect.equal (picker covered |> Option.map (fun row -> row.Covered)) (Some true) "gelb"
            Expect.equal (picker uncovered |> Option.map (fun row -> row.Covered)) (Some false) "rot"
            let after month =
                Components.Budget.Overspent.coverPlan month
                |> Option.map (fun plan -> (Components.Budget.Overspent.coverAfter month.OpenExpectedIncome plan).Verdict)
            Expect.equal (after covered) (Some (CoveredMinus expected)) "nach dem Decken, gelb"
            Expect.equal (after (monthWith 0m (Some (eur 19.99m)))) (Some UncoveredMinus) "ein Cent zu wenig"

        // 20 € mehr für eine Kategorie: danach stehen -202,90 €. Die 202,89 € deckten das Minus des Monats, das danach nicht.
        testCase "Zu verteilen danach beim Zuweisen urteilt über den Betrag danach" <| fun () ->
            let verdict openIncome =
                let typed = onFood (monthWith -182.9m openIncome) |> step (AssignTextChanged "120")
                match Components.Budget.Moves.assignPreview (monthWith -182.9m openIncome) food (moneyTab typed) with
                | Components.Budget.Moves.AssignAfter (_, _, after, verdict) -> after, verdict
                | other -> failtest $"Vorschau erwartet, war {other}"
            Expect.equal (verdict (Some (eur 202.9m))) (eur -202.9m, CoveredMinus (eur 202.9m)) "genau gedeckt"
            Expect.equal (verdict (Some (eur 202.89m))) (eur -202.9m, UncoveredMinus) "ein Cent zu wenig"
            Expect.equal (verdict None) (eur -202.9m, UncoveredMinus) "keine offene Summe"

        // Die Kategorie steht selbst im Minus, trotz reichlich offener Summe bleibt sie ungedeckt.
        testCase "Beim Holen und Abgeben deckt die offene Summe nur die Zeile Zu verteilen, über den Betrag danach" <| fun () ->
            let ends mode openIncome =
                let month = monthWith -182.9m openIncome
                let moving =
                    [ SelectCategory clothes.Id; SwitchMoneyMode mode; TransferAmountChanged "10"; PickCounterpart ToBeBudgetedSide ]
                    |> List.fold (fun model msg -> step msg model) (page month)
                let source, target = Components.Budget.Moves.transferEnds month (moneyTab moving)
                let verdict (side: Components.Budget.Moves.TransferEnd option) = side |> Option.map (fun s -> s.Verdict)
                verdict source, verdict target
            Expect.equal (ends TakeMode (Some (eur 192.9m))) (Some (CoveredMinus (eur 192.9m)), Some UncoveredMinus) "von, genau gedeckt"
            Expect.equal (ends TakeMode (Some (eur 192.89m))) (Some UncoveredMinus, Some UncoveredMinus) "von, ein Cent zu wenig"
            Expect.equal (ends TakeMode None) (Some UncoveredMinus, Some UncoveredMinus) "von, keine offene Summe"
            Expect.equal (ends GiveMode (Some (eur 172.9m))) (Some UncoveredMinus, Some (CoveredMinus (eur 172.9m))) "nach, der Rest ist gedeckt"

        // budgeting-kyxjj: „Zu verteilen danach“ war in der Vorschau immer neutral, im Tab Geld im Minus rot (Fix 002a1f69).
        testCase "Targets anwenden urteilt über Zu verteilen danach, nicht über das des Monats" <| fun () ->
            let verdict openIncome amount = Components.Budget.Targets.targetsVerdict (page (monthWith 982.1m openIncome)) (eur amount)
            Expect.equal (verdict (Some (eur 182.9m)) -182.9m) (CoveredMinus (eur 182.9m)) "genau gedeckt"
            Expect.equal (verdict (Some (eur 182.89m)) -182.9m) UncoveredMinus "ein Cent zu wenig"
            Expect.equal (verdict None -0.01m) UncoveredMinus "keine offene Summe"
            Expect.equal (verdict (Some expected) 0m) NoMinus "null ist kein Minus"

        testCase "Die Farbe zum Urteil: gelb, rot oder die des Platzes" <| fun () ->
            let color = Components.Budget.Month.minusColor "platz"
            Expect.equal
                (color NoMinus, color (CoveredMinus expected), color UncoveredMinus)
                ("platz", Client.DesignSystem.Tokens.Colors.attention, Client.DesignSystem.Tokens.Colors.error)
                "Farben"
    ]

// ============================================
// Root: Links in die Einstellungen, späte Antworten
// ============================================

let private dispatched (cmd: Elmish.Cmd<State.Msg>) : State.Msg list =
    let sent = ResizeArray<State.Msg>()
    for effect in cmd do
        try effect sent.Add with _ -> ()
    List.ofSeq sent

let private rootTests =
    testList "Einstellungen und späte Antworten" [
        testCase "Beide Links in Minus ausgleichen öffnen die Einstellungen an der Karte" <| fun () ->
            for add in [ false; true ] do
                let root = { RootModelFixture.rootModel Budget with Budget = page covered }
                let _, cmd = State.update (State.BudgetMsg (OpenExpectedIncomes add)) root
                Expect.equal
                    (dispatched cmd)
                    [ State.SettingsMsg (SettingsTypes.RevealExpectedIncomesRequested add); State.NavigateTo Settings ]
                    $"{add}"

        testCase "Der rote Link zeigt gleich die letzten Eingänge, der gelbe die Liste, auch nach einer früher offenen Auswahl" <| fun () ->
            let start = fst (SettingsState.init ())
            let choosing = { start with ExpectedIncomes = { start.ExpectedIncomes with Choice = Some (Success []) } }
            let reveal add =
                let model, cmd = SettingsState.update (SettingsTypes.RevealExpectedIncomesRequested add) choosing
                let sent = ResizeArray()
                for effect in cmd do effect sent.Add
                model, List.ofSeq sent
            let list, listSent = reveal false
            Expect.isTrue list.RevealExpectedIncomes "rollt ins Bild"
            Expect.isNone list.ExpectedIncomes.Choice "die Liste"
            Expect.isEmpty listSent "keine Auswahl"
            let _, addSent = reveal true
            Expect.equal addSent [ SettingsTypes.ExpectedIncomesMsg Incomes.AddRequested ] "die Auswahl"
            Expect.isFalse (fst (SettingsState.update SettingsTypes.ExpectedIncomesRevealed list)).RevealExpectedIncomes "nur einmal"

        // Review budgeting-wht0m: die Auswahl lud hinter dem Formular mit und stand nach dem Speichern statt der Liste da.
        testCase "Ein angefangenes Formular bleibt beim roten Link stehen, nach dem Speichern kommt die Liste" <| fun () ->
            let form : Incomes.Form =
                { Place = Incomes.InCard; Target = StoredExpectedIncome food.Id; Payee = "Familienkasse"; Name = "Kindergeld"
                  AmountText = "500"; LatestDay = 20; LastArrival = None; Errors = []; Save = Incomes.NotSaving }
            let start = fst (SettingsState.init ())
            let editing = { start with ExpectedIncomes = { start.ExpectedIncomes with Form = Some form } }
            let model, cmd = SettingsState.update (SettingsTypes.RevealExpectedIncomesRequested true) editing
            let sent = ResizeArray()
            for effect in cmd do effect sent.Add
            Expect.equal model.ExpectedIncomes.Form (Some form) "das Formular steht noch"
            Expect.isEmpty sent "keine Auswahl dahinter"

        // Sonst bliebe die Übersicht oder das Budget auf dem Stand von vor dem Speichern, bis man die Seite wechselt.
        testCase "Kommt die Antwort auf ein Speichern erst auf Übersicht oder Budget an, liest die Seite neu" <| fun () ->
            let save : ExpectedIncomeSave = { Target = StoredExpectedIncome food.Id; Name = "Kindergeld"; Amount = eur 500m; LatestDay = 20 }
            let answer = State.SettingsMsg (SettingsTypes.ExpectedIncomesMsg (Incomes.Saved (save, Ok (Ok []))))
            let follow page = State.update answer (RootModelFixture.rootModel page) |> snd |> dispatched
            Expect.contains (follow Overview) (State.OverviewMsg Components.Overview.Types.ReloadRequested) "Übersicht"
            Expect.contains (follow Budget) (State.BudgetMsg QuietReloadRequested) "Budget"
            Expect.isFalse
                (follow Settings |> List.exists (function State.OverviewMsg _ | State.BudgetMsg _ -> true | _ -> false))
                "in den Einstellungen liest beim Betreten die nächste Seite"
    ]

[<Tests>]
let tests = testList "Erwartete Einnahmen decken ein Minus" [ ruleTests; displayTests; rootTests ]
