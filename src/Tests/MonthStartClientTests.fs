module Tests.MonthStartClientTests

// budgeting-m3x7f: die Leiste Monatserster und die Vorschau mit abwählbaren Zeilen, als reine Funktionen
// (`Components.Budget.MonthStart`, `Components.Budget.Targets`) und durch das echte `update` der Budget-Seite. Die Cmds
// werden unter .NET nur gebaut, nie ausgeführt. Namen und Beträge sind erfunden.

open System
open Expecto
open Shared.Domain
open Shared.Budgeting
open Types
open Components.Budget.Types
open Components.Budget.Targets
open Components.Budget.MonthStart

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private past = "2026-10-01"
let private current = "2026-11-01"
let private next = "2026-12-01"

let private foodId = Guid.Parse "00000000-0000-0000-0000-0000000a3701"
let private drugstoreId = Guid.Parse "00000000-0000-0000-0000-0000000a3702"
let private clothesId = Guid.Parse "00000000-0000-0000-0000-0000000a3703"

let private category (id: Guid) (name: string) (available: decimal) (underfunded: decimal option) : BudgetCategory =
    { Id = id; Name = name; Assigned = eur 0m; Activity = eur 0m; Available = eur available
      Underfunded = underfunded |> Option.map eur; Target = None; Pause = None; Deactivated = None }

/// Lebensmittel und Drogerie sind überzogen, Kleidung nicht. Fehlbeträge 900 und 80.
let private monthOf (key: string) (toBeBudgeted: decimal) (categories: BudgetCategory list) : BudgetMonth =
    { Month = key; ToBeBudgeted = eur toBeBudgeted; MonthOverspent = None; PreviousMonthOverspent = None; MonthOverspentParts = None; PreviousMonthOverspentParts = None; OpenExpectedIncome = None; CopiedAt = None; Groups = [ { Name = "Laufend"; Categories = categories } ] }

let private openMonth (key: string) =
    monthOf key 1650m
        [ category foodId "Lebensmittel" -24.1m (Some 900m)
          category drugstoreId "Drogerie" -12.3m (Some 80m)
          category clothesId "Kleidung" 143m None ]

let private settledMonth (key: string) =
    monthOf key 90m [ category foodId "Lebensmittel" 0m (Some 0m); category clothesId "Kleidung" 143m None ]

let private frameAt (currentMonth: string) : BudgetFrame =
    { CurrentMonth = currentMonth; Months = [ past; current; next ]; CategoryOrder = [ foodId; drugstoreId; clothesId ]; MonthStartHidden = [] }

let private monthly (goal: decimal) : Target =
    { Goal = eur goal; Rhythm = Months 1; Kind = Need; Date = None; NeedsWholeAmount = Some true; Day = Some 15; CreatedIn = None }

/// Zwei Kategorien für Targets prüfen: eine gibt mehr aus (Hinweis), eine passt.
let private checkData (hints: bool) : TargetCheckData =
    let spending amount = [ for i in 0..11 -> { Month = DateTime(2025, 11, 1).AddMonths(i).ToString("yyyy-MM-01"); Activity = eur -amount } ]
    let source id name spent : TargetCheckSource =
        { CategoryId = id; Name = name; GroupName = "Laufend"; Target = Some (monthly 100m); Spending = spending spent; LastChange = None; FirstBooking = None }
    { Month = current
      Today = "2026-11-02"
      Categories = [ source foodId "Lebensmittel" (if hints then 150m else 100m); source clothesId "Kleidung" 100m ] }

/// Die Seite im gezeigten Monat, mit geladener Prüfung.
let private pageWith (frame: BudgetFrame) (month: BudgetMonth) (check: TargetCheckData) : Model =
    { Components.Budget.Types.init () with
        OnPage = BudgetPageShown
        Frame = Success frame
        Month = Success month
        ChosenMonth = Some month.Month
        MonthStartCheck = Success check }

let private page = pageWith (frameAt current) (openMonth current) (checkData true)

let private update (msg: Msg) (model: Model) = Components.Budget.State.update msg model

let private step (msg: Msg) (model: Model) : Model =
    let next, _, _ = update msg model
    next

let private cmdOf (msg: Msg) (model: Model) =
    let _, cmd, _ = update msg model
    cmd

let private fieldOf (kind: MonthStartField) (fields: MonthStartFieldView list) =
    fields |> List.find (fun f -> f.Field = kind)

let private figures hints apply overdrawn : MonthStartFigures =
    { Hints = hints; ApplyTotal = eur apply; Overdrawn = overdrawn }

/// Text am PC, Kurzform am Handy und Zustand eines Felds.
let private shown (f: MonthStartFieldView) = f.Text, f.ShortText, f.State

let private fieldTests =
    testList "Felder der Leiste" [
        test "Targets prüfen zeigt die Hinweise, erledigt bei 0, ohne lesbare Prüfung ohne Zahl" {
            let check hints = monthStartFields CurrentMonth (figures hints 0m 0) Set.empty |> fieldOf CheckField
            Expect.equal
                (check (HintsKnown 28))
                { Field = CheckField; Text = "28 Targets prüfen"; ShortText = "28 Targets prüfen ›"; State = FieldOpen; Title = None; AriaLabel = None }
                "offen"
            Expect.equal (shown (check (HintsKnown 0))) ("✓ Targets geprüft", "✓ geprüft", FieldDone) "erledigt"
            let unreadable = check (HintsUnreadable "keine Verbindung zum Server")
            Expect.equal (shown unreadable) ("Targets prüfen", "Targets prüfen ›", FieldOpen) "nicht lesbar: offen ohne Zahl"
            Expect.equal unreadable.Title (Some "Keine Verbindung zum Server") "die Meldung als Tooltip"
            Expect.equal (shown (check HintsPending)) ("Targets prüfen", "Targets prüfen ›", FieldOpen) "lädt"
            Expect.isNone (check HintsPending).Title "lädt: kein Tooltip"
        }
        test "Im kommenden Monat zeigt Targets prüfen die Zahl mit dem Hinweis auf den laufenden Monat" {
            // budgeting-gvajj, Bug: `getTargetCheck` gilt immer für den laufenden Monat. Im kommenden Monat zeigte das
            // Feld dieselbe Zahl ohne Hinweis, dass sie zum laufenden Monat gehört (Entscheidung Roman: B).
            let check hints = monthStartFields FutureMonth (figures hints 0m 0) Set.empty |> fieldOf CheckField
            let three = check (HintsKnown 3)
            Expect.equal (shown three) ("3 Targets prüfen", "3 Targets prüfen ›", FieldOpen) "die Zahl bleibt"
            Expect.equal three.Title (Some "Hinweise für den laufenden Monat") "Tooltip"
            Expect.equal three.AriaLabel (Some "3 Targets prüfen, Hinweise für den laufenden Monat") "aria-label"
            let none = check (HintsKnown 0)
            Expect.equal none.State FieldDone "erledigt"
            Expect.equal none.AriaLabel (Some "Targets geprüft, Hinweise für den laufenden Monat") "aria-label erledigt"
            let unreadable = check (HintsUnreadable "keine Verbindung zum Server")
            Expect.equal unreadable.Text "Targets prüfen" "nicht lesbar"
            Expect.equal unreadable.Title (Some "Hinweise für den laufenden Monat. Keine Verbindung zum Server") "Hinweis und Meldung"
            Expect.equal unreadable.AriaLabel (Some "Targets prüfen, Zahl nicht bekannt, Hinweise für den laufenden Monat") "aria-label ohne Zahl"
            let others = monthStartFields FutureMonth (figures (HintsKnown 3) 10m 1) Set.empty |> List.filter (fun f -> f.Field <> CheckField)
            Expect.isTrue (others |> List.forall (fun f -> f.Title.IsNone && f.AriaLabel.IsNone)) "die anderen Felder gelten dem gezeigten Monat"
            let future = step ToggleMonthStart (pageWith (frameAt current) (openMonth next) (checkData true))
            let shownField = monthStartBar future |> Option.map (fieldOf CheckField)
            Expect.equal (shownField |> Option.bind (fun f -> f.Title)) (Some "Hinweise für den laufenden Monat") "die Leiste im Dezember"
            Expect.isNone (monthStartBar page |> Option.bind (fieldOf CheckField >> fun f -> f.AriaLabel)) "im laufenden Monat kein Zusatz"
        }
        test "Targets prüfen zählt wie die Kopf-Karte der Seite: nur Zeilen außerhalb von Passt" {
            Expect.equal (hintsOf (Success (checkData true))) (HintsKnown 1) "eine mehr, eine passt"
            Expect.equal (hintsOf (Success (checkData false))) (HintsKnown 0) "beide passen"
            Expect.equal (hintsOf (Failure "weg")) (HintsUnreadable "weg") "Lesefehler mit Meldung"
        }
        test "Targets anwenden zeigt die Summe ohne €, erledigt bei 0, aktiv bei offener Vorschau" {
            let apply total active = monthStartFields CurrentMonth (figures (HintsKnown 0) total 0) active |> fieldOf ApplyField
            Expect.equal (shown (apply 1560m Set.empty)) ("1.560,00 Targets anwenden", "1.560,00 anwenden ›", FieldOpen) "offen"
            Expect.equal (shown (apply 0m Set.empty)) ("✓ Targets angewendet", "✓ angewendet", FieldDone) "erledigt"
            Expect.equal (apply 1560m (Set.ofList [ ApplyField ])).State FieldActive "aktiv"
        }
        test "Überzogene decken zählt die überzogenen Kategorien, erledigt bei 0, aktiv beim Filter" {
            let covered count active = monthStartFields CurrentMonth (figures (HintsKnown 0) 0m count) active |> fieldOf OverdrawnField
            Expect.equal (shown (covered 2 Set.empty)) ("2 Überzogene decken", "2 Überzogene ›", FieldOpen) "offen"
            Expect.equal (shown (covered 0 Set.empty)) ("✓ Überzogene gedeckt", "✓ gedeckt", FieldDone) "erledigt"
            Expect.equal (covered 0 (Set.ofList [ OverdrawnField ])).State FieldActive "aktiv geht vor erledigt"
        }
        test "Die drei Felder stehen in der Reihenfolge der Skizze und folgen dem Monat, ohne Feld für Zu verteilen" {
            // budgeting-xq9zb: das Feld verteilen entfällt, Zu verteilen trägt der Block im Kopf.
            let fields = monthStartBar page |> Option.defaultValue []
            Expect.equal (fields |> List.map (fun f -> f.Field)) [ CheckField; ApplyField; OverdrawnField ] "Reihenfolge"
            Expect.equal (fields |> List.map (fun f -> f.Text)) [ "1 Targets prüfen"; "980,00 Targets anwenden"; "2 Überzogene decken" ] "Werte aus Prüfung und Monat"
        }
        test "Targets anwenden zählt eine in BB deaktivierte Kategorie mit Fehlbetrag nicht mit" {
            // Regressionstest budgeting-t7dka: vorher zählte die Leiste den Fehlbetrag der deaktivierten Drogerie mit.
            let month =
                monthOf current 1650m
                    [ category foodId "Lebensmittel" -24.1m (Some 900m)
                      { category drugstoreId "Drogerie" -12.3m (Some 80m) with Deactivated = Some true } ]
            let fields = monthStartBar (pageWith (frameAt current) month (checkData true)) |> Option.defaultValue []
            Expect.equal (fields |> fieldOf ApplyField).Text "900,00 Targets anwenden" "ohne Drogerie"
        }
        test "Filter Überzogen und offene Vorschau machen ihr Feld aktiv" {
            let states model = monthStartBar model |> Option.defaultValue [] |> List.map (fun f -> f.State)
            Expect.equal (states { page with Filter = OverdrawnOnly }) [ FieldOpen; FieldOpen; FieldActive ] "Überzogen"
            Expect.equal (states { page with Targets = PreviewLoading }) [ FieldOpen; FieldActive; FieldOpen ] "Vorschau"
        }
    ]

let private fieldMsgTests =
    let viewOf kind state = { Field = kind; Text = "x"; ShortText = "x"; State = state; Title = None; AriaLabel = None }
    testList "Was ein Feld tut" [
        test "Jedes offene oder aktive Feld schickt seine Nachricht, nur Überzogene decken unterscheidet PC und Handy" {
            for panel in [ true; false ] do
                for state in [ FieldOpen; FieldActive ] do
                    Expect.equal (fieldMsg panel (viewOf CheckField state)) (Some OpenTargetCheck) $"Targets prüfen, {state}, panel {panel}"
                    Expect.equal (fieldMsg panel (viewOf ApplyField state)) (Some OpenTargets) $"Targets anwenden, {state}, panel {panel}"
                    Expect.equal (fieldMsg panel (viewOf OverdrawnField state)) (Some (CoverOverdrawn panel)) $"Überzogene decken, {state}, panel {panel}"
        }
        test "Ein erledigtes Feld tut nichts" {
            for panel in [ true; false ] do
                for kind in [ CheckField; ApplyField; OverdrawnField ] do
                    Expect.isNone (fieldMsg panel (viewOf kind FieldDone)) $"{kind}, panel {panel}"
        }
        test "Überzogene decken in der stehenden Leiste setzt über das echte update den Filter Überzogen" {
            let fields = monthStartBar page |> Option.defaultValue []
            match fieldMsg false (fieldOf OverdrawnField fields) with
            | Some msg -> Expect.equal (step msg page).Filter OverdrawnOnly "Filter Überzogen"
            | None -> failtest "offenes Feld erwartet"
        }
    ]

/// Der Monat mit Zu verteilen `tbb` und den Kategorien von `openMonth` (Fehlbeträge 900 und 80).
let private pageWithToBeBudgeted (month: string) (tbb: decimal) =
    let m = { openMonth month with ToBeBudgeted = eur tbb }
    pageWith (frameAt current) m (checkData true)

let private blockTests =
    // budgeting-xq9zb: der Block Zu verteilen im Kopf und der Knopf „Verteilen“ (R1).
    testList "Block Zu verteilen" [
        test "Über 0 grün, genau 0 grau, unter 0 rot, ohne geladenen Monat kein Block" {
            Expect.equal (Components.Budget.Month.toBeBudgetedBlock (pageWithToBeBudgeted current 1650m)) (Some (Components.Budget.Month.MoneyLeft (eur 1650m))) "über 0"
            Expect.equal (Components.Budget.Month.toBeBudgetedBlock (pageWithToBeBudgeted current 0m)) (Some (Components.Budget.Month.NothingLeft (eur 0m))) "genau 0"
            Expect.equal (Components.Budget.Month.toBeBudgetedBlock (pageWithToBeBudgeted current -0.01m)) (Some (Components.Budget.Month.MinusLeft (eur -0.01m))) "ein Cent im Minus"
            Expect.equal (Components.Budget.Month.toBeBudgetedBlock (pageWithToBeBudgeted current 0.01m)) (Some (Components.Budget.Month.MoneyLeft (eur 0.01m))) "ein Cent über 0"
            Expect.isNone (Components.Budget.Month.toBeBudgetedBlock { page with Month = Loading }) "lädt"
        }
        test "Beim Monatswechsel bleibt der Block des alten Monats" {
            let changing = step (SelectMonth next) (pageWithToBeBudgeted current 1650m)
            Expect.isTrue (Components.Budget.Month.monthChanging changing) "Vorbedingung: der Wechsel läuft"
            Expect.equal (Components.Budget.Month.toBeBudgetedBlock changing) (Some (Components.Budget.Month.MoneyLeft (eur 1650m))) "der alte Betrag"
        }
        test "Verteilen steht nur über 0 mit Fehlbetrag in einem Monat, der Targets erlaubt" {
            let distribute = Components.Budget.Month.distributeAction
            Expect.equal (distribute (pageWithToBeBudgeted current 1650m)) (Some OpenTargets) "laufender Monat, über 0, mit Fehlbetrag"
            Expect.equal (distribute (pageWithToBeBudgeted next 1650m)) (Some OpenTargets) "kommender Monat"
            Expect.isNone (distribute (pageWithToBeBudgeted past 1650m)) "vergangener Monat"
            Expect.isNone (distribute (pageWithToBeBudgeted current 0m)) "genau 0"
            Expect.isNone (distribute (pageWithToBeBudgeted current -182.9m)) "Minus"
            let noGap = pageWith (frameAt current) (settledMonth current) (checkData true)
            Expect.isNone (distribute noGap) "über 0 ohne Fehlbetrag"
            Expect.isNone (distribute { page with Month = Loading }) "ohne geladenen Monat"
        }
        test "Ein Klick auf Verteilen öffnet die Vorschau Targets anwenden über das echte update" {
            let model = pageWithToBeBudgeted current 1650m
            match Components.Budget.Month.distributeAction model with
            | Some msg ->
                let opened, cmd, _ = update msg model
                Expect.equal opened.Targets PreviewLoading "die Vorschau lädt"
                Expect.equal (List.length cmd) 1 "ein Aufruf (hinter einem Lambda, unter .NET nur gebaut)"
            | None -> failtest "der Knopf Verteilen soll stehen"
        }
        test "Während eines Monatswechsels sind Verteilen und der rote Block gesperrt, sonst nicht" {
            // Review budgeting-xq9zb: ersetzt den Test aus Review budgeting-baw01 („nur verteilen im Alarm gesperrt, wie
            // der Kopf-Knopf“). Ohne die Sperre öffnete ein Klick auf den gedimmten Block des alten Monats etwas für
            // einen Monat, der gerade geht.
            let locked = Components.Budget.Month.toBeBudgetedBlockLocked
            let green = pageWithToBeBudgeted current 1650m
            let red = pageWithToBeBudgeted current -182.9m
            Expect.isSome (Components.Budget.Month.distributeAction green) "Vorbedingung: grün mit Knopf"
            Expect.equal (Components.Budget.Month.toBeBudgetedBlock red) (Some (Components.Budget.Month.MinusLeft (eur -182.9m))) "Vorbedingung: rot"
            Expect.isFalse (locked green) "grün, kein Wechsel: Verteilen frei"
            Expect.isFalse (locked red) "rot, kein Wechsel: Ausgleichen frei"
            let greenChanging = step (SelectMonth next) green
            let redChanging = step (SelectMonth next) red
            Expect.isTrue (Components.Budget.Month.monthChanging greenChanging) "Vorbedingung: Wechsel läuft (grün)"
            Expect.isSome (Components.Budget.Month.distributeAction greenChanging) "im Wechsel steht Verteilen weiter"
            Expect.isTrue (locked greenChanging) "grün im Wechsel: Verteilen gesperrt"
            Expect.isTrue (locked redChanging) "rot im Wechsel: Ausgleichen gesperrt"
        }
    ]

let private standsTests =
    testList "Wann die Leiste steht" [
        test "Im laufenden Monat steht sie, solange eines der Felder 1 bis 3 offen ist" {
            Expect.isTrue (monthStartStands CurrentMonth false true MonthStartByRule) "offen"
            Expect.isFalse (monthStartStands CurrentMonth false false MonthStartByRule) "Felder 1 bis 3 erledigt"
        }
        test "Für diesen Monat ausgeblendet steht sie nicht, im Vormonat ausgeblendet steht sie wieder" {
            Expect.isFalse (monthStartStands CurrentMonth true true MonthStartByRule) "ausgeblendet"
            let november = { page with MonthStartHidden = Set.ofList [ current ] }
            Expect.isNone (monthStartBar november) "im November ausgeblendet"
            let december = pageWith (frameAt next) (openMonth next) (checkData true)
            Expect.isSome (monthStartBar { december with MonthStartHidden = Set.ofList [ current ] }) "im Dezember steht sie wieder"
            let fromServer = { page with Frame = Success { frameAt current with MonthStartHidden = [ current ] } }
            Expect.isNone (monthStartBar fromServer) "ausgeblendet laut Server"
        }
        // budgeting-wnkgj: danach hält der Platzhalter beim Laden den Platz der Zeile frei.
        test "Solange der Monat lädt, ist sie im laufenden Monat zu erwarten, außer sie ist ausgeblendet oder geschlossen" {
            let loading = { page with Month = Loading }
            Expect.isTrue (monthStartExpected loading) "laufender Monat"
            Expect.isTrue (monthStartExpected { loading with Frame = Loading; ChosenMonth = None }) "vor dem Rahmen gilt der laufende Monat"
            Expect.isFalse (monthStartExpected { loading with MonthStartHidden = Set.ofList [ current ] }) "ausgeblendet"
            Expect.isFalse (monthStartExpected { loading with Frame = Success { frameAt current with MonthStartHidden = [ current ] } }) "ausgeblendet laut Server"
            Expect.isFalse (monthStartExpected { loading with MonthStartToggle = MonthStartClosed }) "geschlossen"
            Expect.isFalse (monthStartExpected { loading with ChosenMonth = Some past }) "vergangener Monat"
            Expect.isFalse (monthStartExpected { loading with ChosenMonth = Some next }) "kommender Monat"
            Expect.isTrue (monthStartExpected { loading with ChosenMonth = Some next; MonthStartToggle = MonthStartOpened }) "kommender Monat, geöffnet"
        }
        test "Alle drei Felder erledigt bei Zu verteilen über 0: sie steht nicht" {
            let settled = pageWith (frameAt current) (settledMonth current) (checkData false)
            Expect.isNone (monthStartBar settled) "Zu verteilen 90 hält sie nicht"
            Expect.isFalse (anyFieldOpen (figures (HintsKnown 0) 0m 0)) "nichts offen"
        }
        test "Ein Minus in Zu verteilen allein blendet die Leiste im laufenden Monat nicht ein" {
            // budgeting-baw01: die Regel bleibt (Roman), das Minus zeigen der rote Block im Kopf und „Zu tun“.
            let minus = pageWith (frameAt current) (monthOf current -182.9m [ category clothesId "Kleidung" 143m None ]) (checkData false)
            Expect.isNone (monthStartBar minus) "die Leiste steht nicht"
        }
        test "Eine Prüfung, die lädt oder nicht lesbar ist, hält die Leiste nicht auf" {
            Expect.isFalse (anyFieldOpen (figures HintsPending 0m 0)) "lädt"
            Expect.isFalse (anyFieldOpen (figures (HintsUnreadable "weg") 0m 0)) "nicht lesbar"
            Expect.isTrue (anyFieldOpen (figures (HintsKnown 1) 0m 0)) "ein Hinweis"
        }
        test "Im kommenden Monat nicht von selbst, im vergangenen nie" {
            Expect.isFalse (monthStartStands FutureMonth false true MonthStartByRule) "kommender Monat"
            Expect.isFalse (monthStartStands PastMonth false true MonthStartByRule) "vergangener Monat"
            Expect.isFalse (monthStartStands PastMonth false true MonthStartOpened) "auch nicht über den Kopfknopf"
        }
        test "Über den Kopfknopf geöffnet steht sie trotz Ausblenden oder fertig, auch im kommenden Monat" {
            Expect.isTrue (monthStartStands CurrentMonth true true MonthStartOpened) "ausgeblendet"
            Expect.isTrue (monthStartStands CurrentMonth false false MonthStartOpened) "fertig"
            Expect.isTrue (monthStartStands FutureMonth false false MonthStartOpened) "kommender Monat"
            Expect.isFalse (monthStartStands CurrentMonth false true MonthStartClosed) "über den Kopfknopf geschlossen"
        }
    ]

let private updateTests =
    testList "Leiste durch update" [
        test "Der Kopfknopf öffnet und schließt die Leiste und schreibt nichts" {
            let settled = pageWith (frameAt current) (settledMonth current) (checkData false)
            let opened = step ToggleMonthStart settled
            Expect.isSome (monthStartBar opened) "geöffnet, obwohl fertig"
            Expect.isEmpty (cmdOf ToggleMonthStart settled) "kein Aufruf"
            Expect.isNone (monthStartBar (step ToggleMonthStart opened)) "wieder zu"
            Expect.isNone (monthStartBar (step ToggleMonthStart page)) "eine stehende Leiste schließt er"
            Expect.isNone (monthStartBar (step PageLeft opened)) "nach dem Verlassen gilt die Regel"
        }
        test "Den Kopfknopf gibt es im laufenden und kommenden Monat, im vergangenen tut er nichts" {
            let pastPage = pageWith (frameAt current) (openMonth past) (checkData true)
            Expect.isFalse (monthStartButtonVisible pastPage) "nicht im vergangenen"
            Expect.equal (step ToggleMonthStart pastPage).MonthStartToggle MonthStartByRule "keine Wirkung"
            let future = pageWith (frameAt current) (openMonth next) (checkData true)
            Expect.isNone (monthStartBar future) "kommender Monat: nicht von selbst"
            Expect.isSome (monthStartBar (step ToggleMonthStart future)) "über den Kopfknopf"
        }
        test "Ausblenden blendet für den Monat aus, setzt den Filter auf Alle und speichert auf dem Server" {
            let filtered = { (step ToggleMonthStart (pageWith (frameAt current) (settledMonth current) (checkData false))) with Filter = OverdrawnOnly }
            let hidden, cmd, _ = update HideMonthStart filtered
            Expect.equal hidden.MonthStartHidden (Set.ofList [ current ]) "der November"
            Expect.equal hidden.Filter AllCategories "Filter Alle"
            Expect.equal hidden.MonthStartToggle MonthStartByRule "der Kopfknopf gilt nicht mehr"
            Expect.isNone (monthStartBar hidden) "weg"
            Expect.equal (List.length cmd) 1 "ein Aufruf an den Server"
        }
        test "Überzogene decken am PC: Filter Überzogen, erste überzogene Zeile, Tab Geld" {
            let covered = step (CoverOverdrawn true) { page with Tab = HistoryTab }
            Expect.equal covered.Filter OverdrawnOnly "Filter"
            Expect.equal (covered.Selected |> Option.map (fun s -> s.CategoryId)) (Some foodId) "Lebensmittel"
            Expect.equal covered.Tab MoneyTab "Tab Geld"
            // leiste-pc-rot.png: "900,00 zuweisen". Eine rote Kategorie startet sonst auf Holen.
            Expect.equal (covered.TabMoney |> Option.map (fun t -> t.CategoryId, t.Mode)) (Some (foodId, AssignMode)) "Modus Zuweisen"
            let fromTake = step (CoverOverdrawn true) (step (SwitchMoneyMode TakeMode) covered)
            Expect.equal (fromTake.TabMoney |> Option.map (fun t -> t.Mode)) (Some AssignMode) "auch wenn die Zeile schon gewählt war"
        }
        test "Überzogene decken am Handy setzt nur den Filter, ohne überzogene Zeile bleibt die leere Ansicht" {
            let phone = step (CoverOverdrawn false) page
            Expect.equal (phone.Filter, phone.Selected) (OverdrawnOnly, None) "nur der Filter"
            let settled = step (CoverOverdrawn true) (pageWith (frameAt current) (settledMonth current) (checkData false))
            Expect.equal (settled.Filter, settled.Selected) (OverdrawnOnly, None) "nichts gewählt"
        }
        test "Im kommenden Monat über den Kopfknopf geöffnet, blendet Ausblenden nur diesen Monat aus" {
            let december = step ToggleMonthStart (pageWith (frameAt current) (openMonth next) (checkData true))
            Expect.isSome (monthStartBar december) "über den Kopfknopf im Dezember"
            let hidden, sent = hideMonthStart december
            Expect.equal sent (Some next) "der Server hält den Dezember fest"
            Expect.equal hidden.MonthStartHidden (Set.ofList [ next ]) "nur der Dezember"
            let _, cmd, _ = update HideMonthStart december
            Expect.equal (List.length cmd) 1 "ein Aufruf an den Server"
        }
        test "Ausblenden abgelehnt: rot, abgebrochen: gelb, die Leiste bleibt auf dieser Seite ausgeblendet" {
            let hidden = step HideMonthStart page
            let after, cmd, external = update (MonthStartHideAnswered (Error "Ausblenden nicht gespeichert.")) hidden
            Expect.equal external (ShowToast ("Ausblenden nicht gespeichert.", ToastError)) "der Satz des Servers"
            let _, _, offline = update (MonthStartHideLost "keine Verbindung zum Server") hidden
            Expect.equal offline (ShowToast ("Ob das Ausblenden gespeichert ist, ist unklar: keine Verbindung zum Server.", ToastWarning)) "der Ausgang ist offen"
            Expect.isEmpty cmd "kein neuer Aufruf"
            Expect.isNone (monthStartBar after) "bleibt ausgeblendet"
            Expect.equal after.MonthStartHidden (Set.ofList [ current ]) "der November"
        }
        test "Ausblenden: die Antwort des Servers und ein Abbruch kommen getrennt an" {
            let expectAnswer call expected = Tests.CmdTiming.expectAfter 0 expected (Components.Budget.State.hideMonthStartCmdWith call current)
            expectAnswer (fun _ -> async { return Error "nein" }) (MonthStartHideAnswered (Error "nein"))
            expectAnswer (fun _ -> async { return failwith "raw" }) (MonthStartHideLost "Die Antwort des Servers ließ sich nicht lesen. BB neu laden.")
        }
        test "Überzogene decken leert die Suche, damit Zahl und Liste übereinstimmen" {
            // Mit der Suche "Drog" wäre Drogerie die erste überzogene Zeile, das Feld zählt aber zwei.
            let covered = step (CoverOverdrawn true) { page with CategorySearch = "Drog" }
            Expect.equal covered.CategorySearch "" "Suche leer"
            Expect.equal (covered.Selected |> Option.map (fun s -> s.CategoryId)) (Some foodId) "die erste überzogene der ganzen Liste"
            let phone = step (CoverOverdrawn false) { page with CategorySearch = "Drog" }
            Expect.equal (phone.CategorySearch, phone.Filter) ("", OverdrawnOnly) "am Handy auch"
        }
        test "Überzogene decken während eines Monatswechsels setzt nur den Filter" {
            let changing = step (SelectMonth next) { page with Tab = HistoryTab }
            Expect.isTrue (Components.Budget.Month.monthChanging changing) "der Wechsel läuft"
            let covered = step (CoverOverdrawn true) changing
            Expect.equal covered.Filter OverdrawnOnly "Filter"
            Expect.isNone covered.Selected "keine Zeile aus dem alten Monat"
            Expect.equal covered.Tab HistoryTab "kein Tabwechsel"
        }
        test "Das Betreten lädt die Prüfung neu, eine späte Antwort zählt nicht, ein Fehler macht nur das Feld leer" {
            let entered = step PageEntered page
            Expect.equal entered.MonthStartCheck (Success (checkData true)) "der alte Stand bleibt bis zur Antwort"
            let stale = step (MonthStartCheckLoaded (entered.MonthStartCheckGeneration - 1, Ok (checkData false))) entered
            Expect.equal stale.MonthStartCheck (Success (checkData true)) "überholt"
            let failed = step (MonthStartCheckLoaded (entered.MonthStartCheckGeneration, Error "weg")) entered
            // Das Betreten lädt auch den Monat neu; die Leiste steht mit dem geladenen Monat.
            let shown = { page with MonthStartCheck = failed.MonthStartCheck }
            Expect.equal (monthStartBar shown |> Option.map (List.head >> fun f -> f.Text)) (Some "Targets prüfen") "Feld ohne Zahl, Leiste steht"
        }
    ]

let private targetChangeTests =
    // budgeting-gvajj, Bug: die Leiste las ihre Prüfung nur bei `PageEntered`. Nach einer Target-Änderung im Inspektor
    // oder auf der Seite Targets prüfen zeigte das Feld Targets prüfen den alten Stand, bis Roman die Seite verließ und
    // wieder betrat.
    let written = TargetChangeAnswered (foodId, current, Ok (TargetWritten (Some (monthly 150m))))
    let lost = TargetChangeCallLost (foodId, current, "Http error (0)")
    let rereads (name: string) (msg: Msg) =
        test name {
            let g = page.MonthStartCheckGeneration
            let answered = step msg page
            Expect.equal answered.MonthStartCheckGeneration (g + 1) "eine neue Prüfung"
            Expect.equal answered.MonthStartCheck (Success (checkData true)) "der alte Stand bleibt bis zur Antwort"
            let stale = step (MonthStartCheckLoaded (g, Ok (checkData false))) answered
            Expect.equal stale.MonthStartCheck (Success (checkData true)) "die ältere Antwort zählt nicht"
            let fresh = step (MonthStartCheckLoaded (g + 1, Ok (checkData false))) answered
            Expect.equal fresh.MonthStartCheck (Success (checkData false)) "der neue Stand"
        }
    testList "Leiste nach einer Target-Änderung" [
        rereads "Nach einem geschriebenen Target liest die Leiste ihre Prüfung neu" written
        rereads "Nach einem Target-Aufruf mit offenem Ausgang liest die Leiste ihre Prüfung neu" lost
        test "Eine abgelehnte Target-Änderung liest die Leiste nicht neu" {
            let rejected = step (TargetChangeAnswered (foodId, current, Error "abgelehnt")) page
            Expect.equal rejected.MonthStartCheckGeneration page.MonthStartCheckGeneration "keine neue Prüfung"
            Expect.equal rejected.MonthStartCheck page.MonthStartCheck "der Stand bleibt"
        }
    ]

let private lineA = { CategoryId = foodId; CategoryName = "Lebensmittel"; GroupName = "Laufend"; OldAssigned = eur 0m; Underfunded = eur 900m; NewAssigned = eur 900m; Target = None }
let private lineB = { lineA with CategoryId = drugstoreId; CategoryName = "Drogerie"; Underfunded = eur 80m; NewAssigned = eur 80m }

let private preview : TargetPreview =
    { Month = current; Lines = [ lineA; lineB ]; Skipped = []; Total = eur 980m; ToBeBudgeted = eur 1650m; ToBeBudgetedAfter = eur 670m; CommandId = None }

let private ready = { page with Targets = PreviewReady (Components.Budget.Targets.previewShownOf preview) }

/// Eine Nachricht im Ablauf der Vorschau.
type private PreviewWay =
    | Deselect of Guid
    | Apply
    | ChangeMonth

let rec private permutations (items: 'a list) : 'a list list =
    match items with
    | [] -> [ [] ]
    | _ -> items |> List.collect (fun x -> permutations (List.filter ((<>) x) items) |> List.map (fun rest -> x :: rest))

let private previewTests =
    testList "Vorschau mit abwählbaren Zeilen" [
        test "Summe und Zu verteilen danach folgen der Auswahl, ohne Auswahl ist Anwenden gesperrt" {
            let shown = { Components.Budget.Targets.previewShownOf preview with Excluded = Set.ofList [ foodId ] }
            let selected = selectedPreview shown
            Expect.equal (selected.Total, selected.ToBeBudgetedAfter) (eur 80m, eur 1570m) "nur Drogerie"
            Expect.isTrue (canApplyTargets shown) "eine Zeile gewählt"
            Expect.isFalse (canApplyTargets { shown with Excluded = Set.ofList [ foodId; drugstoreId ] }) "keine gewählt"
            Expect.isTrue (lineChosen shown drugstoreId && not (lineChosen shown foodId)) "Haken"
        }
        test "Wieder anwählen nimmt die Zeile zurück" {
            let twice = ready |> step (ToggleTargetLine foodId) |> step (ToggleTargetLine foodId)
            Expect.equal twice.Targets ready.Targets "wie vorher"
        }
        // Regression: nach "Stand hat sich geändert" begann die neue Vorschau mit allen Zeilen, ein zweites Anwenden
        // schrieb die abgewählte Kategorie mit.
        test "Stand hat sich geändert: die Abwahl bleibt, soweit die Zeile in der neuen Vorschau noch steht" {
            let applying = ready |> step (ToggleTargetLine foodId) |> step ConfirmTargets
            let fresh = { preview with Lines = [ { lineA with Underfunded = eur 950m; NewAssigned = eur 950m }; lineB ]; Total = eur 1030m; ToBeBudgetedAfter = eur 620m }
            let changed = applying |> step (TargetsApplied (Ok (PreviewChanged fresh)))
            Expect.equal changed.Targets (PreviewReady { Components.Budget.Targets.previewShownOf fresh with Changed = true; Excluded = Set.ofList [ foodId ] }) "Abwahl bleibt"
            let _, resent = confirmTargets changed
            Expect.equal (resent |> Option.map (fun p -> p.Lines |> List.map (fun l -> l.CategoryId))) (Some [ drugstoreId ]) "das zweite Anwenden schickt nur Drogerie"
            let withoutFood = { preview with Lines = [ lineB ]; Total = eur 80m; ToBeBudgetedAfter = eur 1570m }
            let gone = applying |> step (TargetsApplied (Ok (PreviewChanged withoutFood)))
            Expect.equal gone.Targets (PreviewReady { Components.Budget.Targets.previewShownOf withoutFood with Changed = true }) "eine verschwundene Zeile fällt aus der Abwahl"
        }
        // Doktrin Punkt 20: alle Reihenfolgen von Abwählen, Anwenden und Monatswechsel nach dem Öffnen.
        test "Anwenden schickt genau die Zeilen, die beim Anwenden gewählt sind, in jeder Reihenfolge" {
            let ways = permutations [ Deselect foodId; Deselect drugstoreId; Apply; ChangeMonth ]
            for way in ways do
                // Orakel: bis zum Anwenden zählt jedes Abwählen, danach keins; der Monatswechsel ändert die Auswahl nicht.
                let excluded, sent =
                    way
                    |> List.fold
                        (fun (excluded: Set<Guid>, sent: Guid list option) msg ->
                            match msg, sent with
                            | Deselect id, None -> excluded.Add id, None
                            | Apply, None ->
                                let chosen = [ foodId; drugstoreId ] |> List.filter (excluded.Contains >> not)
                                excluded, (if List.isEmpty chosen then None else Some chosen)
                            | _ -> excluded, sent)
                        (Set.empty, None)
                let toMsg w =
                    match w with
                    | Deselect id -> ToggleTargetLine id
                    | Apply -> ConfirmTargets
                    | ChangeMonth -> SelectMonth next
                let final, sentCmds =
                    way |> List.fold (fun (model, sends) w ->
                        let next, cmd, _ = update (toMsg w) model
                        next, (if w = Apply then sends + List.length cmd else sends)) (ready, 0)
                match sent with
                | Some lines ->
                    // Summe und Zu verteilen danach aus den Beträgen der Testdaten: Lebensmittel 900, Drogerie 80,
                    // Zu verteilen 1.650.
                    let amountOf id = if id = foodId then 900m else 80m
                    let total = lines |> List.sumBy amountOf
                    match final.Targets with
                    | Applying shown ->
                        let p = selectedPreview shown
                        Expect.equal (p.Lines |> List.map (fun l -> l.CategoryId)) lines $"%A{way}: gesendete Zeilen"
                        Expect.equal p.Total (eur total) $"%A{way}: Summe der Auswahl"
                        Expect.equal p.ToBeBudgetedAfter (eur (1650m - total)) $"%A{way}: Zu verteilen danach"
                        Expect.equal p.Month current $"%A{way}: Monat der Vorschau"
                    | other -> failtest $"%A{way}: Anwenden erwartet, bekam %A{other}"
                    Expect.equal sentCmds 1 $"%A{way}: genau ein Aufruf"
                | None ->
                    Expect.equal final.Targets (PreviewReady { Components.Budget.Targets.previewShownOf preview with Excluded = excluded }) $"%A{way}: nichts gesendet"
                    Expect.equal sentCmds 0 $"%A{way}: kein Aufruf"
        }
    ]

[<Tests>]
let tests =
    testList "Monatserster, Client (budgeting-m3x7f)" [ fieldTests; fieldMsgTests; blockTests; standsTests; updateTests; targetChangeTests; previewTests ]
