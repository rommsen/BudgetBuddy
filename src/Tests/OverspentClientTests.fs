module Tests.OverspentClientTests

// budgeting-hv4t8 (Skizze „Budget-Kopf: Überziehung erklären“, freigegeben am 2026-12-15): der Knopf zur Überziehung im
// Kopf der Budget-Seite, seine Erklärung, „decken“ aus Zu verteilen samt Rückgängig und die Zeile „ohne Kategorie“ in
// „Braucht dich“. Reine Funktionen und das echte `update`; die Aufrufe hinter `update` liegen in Lambdas und laufen
// unter .NET nie. Namen und Beträge sind erfunden, die Beträge folgen dem Fall vom 15.12.

open System
open Expecto
open Shared.Domain
open Shared.Budgeting
open Types
open Components.Budget.Types
open Components.Budget.Overspent

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private december = "2026-12-01"
let private january = "2027-01-01"
let private november = "2026-11-01"

let private cat (name: string) (available: decimal) : BudgetCategory =
    { Id = Guid.NewGuid()
      Name = name
      Assigned = eur 0m
      Activity = eur 0m
      Available = eur available
      Underfunded = None
      Target = None
      Pause = None; Deactivated = None }

let private food = cat "Essen auswärts" -58m
let private pocket = cat "Taschengeld" -5m
let private clothes = cat "Kleidung" 158.59m

let private partsOf (uncategorized: decimal) (count: int) (categories: OverspentCategory list) : OverspentParts =
    { Uncategorized = eur uncategorized; UncategorizedCount = count; Categories = categories }

let private listedPart (c: BudgetCategory) : OverspentCategory =
    { Id = c.Id; Name = c.Name; Amount = c.Available; Place = OverspentListed }

let private monthWith (key: string) (toBeBudgeted: decimal) (overspent: decimal option) (before: decimal option) (categories: BudgetCategory list) : BudgetMonth =
    { Month = key
      ToBeBudgeted = eur toBeBudgeted
      Groups = [ { Name = "Alltag"; Categories = categories } ]
      CopiedAt = None
      MonthOverspent = overspent |> Option.map eur
      PreviousMonthOverspent = before |> Option.map eur
      MonthOverspentParts = None
      PreviousMonthOverspentParts = None
      OpenExpectedIncome = None }

/// Der Dezember vom 15.12.: 78,70 € zu verteilen, 215,91 € überzogen (ohne Kategorie 152,91 €, zwei Kategorien).
let private decemberBoth =
    { monthWith december 78.70m (Some -215.91m) (Some 0m) [ clothes; food; pocket ] with
        MonthOverspentParts = Some (partsOf -152.91m 1 [ listedPart food; listedPart pocket ]) }

let private lines (button: OverspentButton option) =
    button |> Option.map (fun b -> buttonLine b, b.Sub)

// ============================================
// Knopf im Kopf
// ============================================

let private buttonTests =
    testList "Texte des Knopfs zur Überziehung" [
        testCase "Laufender Monat mit offener Überziehung: überzogen, geht am 1. des Folgemonats ab" <| fun () ->
            Expect.equal
                (lines (overspentButton december decemberBoth))
                (Some ("215,91 € überzogen", "geht am 1. Januar von Zu verteilen ab"))
                "Dezember"

        testCase "Folgemonat: darin der Betrag aus dem laufenden Monat, bis zum letzten Tag dort deckbar" <| fun () ->
            let jan = monthWith january -137.21m (Some -30m) (Some -215.91m) []
            Expect.equal (lines (overspentButton december jan)) (Some ("darin 215,91 € aus Dezember", "bis 31.12. im Dezember deckbar")) "Januar als Folgemonat"
            Expect.equal ((overspentButton december jan) |> Option.map (fun b -> b.Amount)) (Some "215,91 €") "Betrag ohne Vorzeichen"

        testCase "Laufender Monat nur mit Abzug aus dem Vormonat: abgezogen, Vormonat überzogen geblieben" <| fun () ->
            let jan = monthWith january -137.21m (Some 0m) (Some -215.91m) []
            Expect.equal (lines (overspentButton january jan)) (Some ("215,91 € aus Dezember abgezogen", "Dezember überzogen geblieben")) "Januar nach dem Ersten"

        testCase "Beides im laufenden Monat (F1): der Knopf nennt die offene Überziehung, die zweite Zeile den Abzug" <| fun () ->
            let nov = monthWith november 10m (Some -5m) (Some -1234.5m) []
            Expect.equal (lines (overspentButton november nov)) (Some ("5,00 € überzogen", "dazu 1.234,50 € aus Oktober abgezogen")) "November"

        testCase "Ohne Überziehung, im abgeschlossenen Monat, ab H+2 und ohne Werte kein Knopf" <| fun () ->
            Expect.isNone (overspentButton december (monthWith december 1m (Some 0m) (Some 0m) [])) "ohne Überziehung"
            Expect.isNone (overspentButton december (monthWith november 1m (Some -50m) (Some -50m) [])) "abgeschlossener Monat"
            Expect.isNone (overspentButton november (monthWith january 1m (Some -50m) (Some -50m) [])) "H+2"
            Expect.isNone (overspentButton december (monthWith december 1m None None [])) "None im laufenden Monat"
            Expect.isNone (overspentButton december (monthWith january 1m None None [])) "None im Folgemonat"
            // Eine eigene Überziehung des Folgemonats ist kein Fall des Knopfs.
            Expect.isNone (overspentButton december (monthWith january 1m (Some -30m) (Some 0m) [])) "nur eigene Überziehung in H+1"

        testCase "Über den Jahreswechsel und im Februar: richtige Monatsnamen und letzter Tag" <| fun () ->
            let nov = monthWith november 1m (Some -10m) (Some 0m) []
            Expect.equal (lines (overspentButton november nov)) (Some ("10,00 € überzogen", "geht am 1. Dezember von Zu verteilen ab")) "November"
            let feb = monthWith "2027-02-01" 1m (Some -10m) (Some 0m) []
            Expect.equal (lines (overspentButton "2027-02-01" feb)) (Some ("10,00 € überzogen", "geht am 1. März von Zu verteilen ab")) "Februar"
            let march = monthWith "2027-03-01" 1m (Some 0m) (Some -10m) []
            Expect.equal (lines (overspentButton "2027-02-01" march)) (Some ("darin 10,00 € aus Februar", "bis 28.02. im Februar deckbar")) "März als Folgemonat"
    ]

// ============================================
// Erklärung
// ============================================

let private explanationTests =
    testList "Erklärung zur Überziehung" [
        testCase "Laufender Monat: Titel, Satz mit erwartetem Stand des Folgemonats, decken als Aktion" <| fun () ->
            match explanation december decemberBoth with
            | [ section ] ->
                Expect.equal section.Title "215,91 € überzogen im Dezember" "Titel"
                Expect.equal
                    section.Text
                    "Das fehlt in Kategorien des Dezembers. Was bis 31. Dezember nicht gedeckt ist, geht am 1. Januar von Zu verteilen ab. Stand heute stehen im Januar dann -137,21 € zu verteilen."
                    "Satz"
                Expect.equal section.Action CoverAction "decken"
            | other -> failtest $"ein Abschnitt erwartet: {other}"

        testCase "Folgemonat und laufender Monat nach dem Ersten: Titel, Satz und „Zum Dezember“" <| fun () ->
            let jan = monthWith january -137.21m (Some 0m) (Some -215.91m) []
            match explanation december jan, explanation january jan with
            | [ next ], [ after ] ->
                Expect.equal next.Title "Darin 215,91 € aus Dezember" "Titel H+1"
                Expect.equal
                    next.Text
                    "Im Dezember überzogen und hier schon abgezogen. Bis 31. Dezember deckst du es im Dezember: Setzt du die Buchung in eine Kategorie mit Rest oder holst Geld aus einer anderen Kategorie, steigt dieser Betrag."
                    "Satz H+1"
                Expect.equal next.Action (GoToMonth (december, "Dezember")) "Zum Dezember"
                Expect.equal after.Title "215,91 € aus Dezember abgezogen" "Titel nach dem Ersten"
                Expect.equal
                    after.Text
                    "Im Dezember überzogen geblieben und am 1. Januar abgezogen. Setzt du die Buchung dort in eine Kategorie mit Rest oder holst Geld aus einer anderen Kategorie, steigt Zu verteilen um diesen Betrag."
                    "Satz nach dem Ersten"
                Expect.equal after.Action (GoToMonth (december, "Dezember")) "Zum Dezember"
            | other -> failtest $"je ein Abschnitt erwartet: {other}"

        testCase "Beides im laufenden Monat (F1): zuerst die offene Überziehung, dann der Abzug, je mit eigenen Ursachen" <| fun () ->
            let nov =
                { monthWith november 100m (Some -58m) (Some -40m) [ food ] with
                    MonthOverspentParts = Some (partsOf 0m 0 [ listedPart food ])
                    PreviousMonthOverspentParts = Some (partsOf -40m 2 []) }
            match explanation november nov with
            | [ opened; deducted ] ->
                Expect.equal (opened.Title, opened.Action) ("58,00 € überzogen im November", CoverAction) "erst offen"
                Expect.equal (opened.Causes |> List.map (fun c -> c.Name)) [ "Essen auswärts" ] "Ursachen offen"
                Expect.equal (deducted.Title, deducted.Action) ("40,00 € aus Oktober abgezogen", GoToMonth ("2026-10-01", "Oktober")) "dann der Abzug"
                Expect.equal
                    (deducted.Causes |> List.map (fun c -> c.Name, c.Meta, c.Target))
                    [ "Ohne Kategorie", "2 Buchungen · im Kassenbuch Kategorie setzen", UncategorizedInLedger "2026-10-01" ]
                    "Ursachen des Vormonats"
            | other -> failtest $"zwei Abschnitte erwartet: {other}"

        testCase "Ursachen: ohne Kategorie, Liste in Listenfolge, gelöscht, mit Ziel" <| fun () ->
            let deleted = { Id = Guid.NewGuid(); Name = "Weg"; Amount = eur -1m; Place = OverspentDeleted }
            // Die Teile nennen die Kategorien der Liste in anderer Folge: im gezeigten Monat gilt `Groups`.
            let month = { decemberBoth with MonthOverspentParts = Some (partsOf -152.91m 1 [ deleted; listedPart pocket; listedPart food ]) }
            Expect.equal
                (causes month december true month.MonthOverspentParts |> List.map (fun c -> c.Name, c.Meta, c.Amount, c.Target))
                [ "Ohne Kategorie", "1 Buchung · im Kassenbuch Kategorie setzen", eur -152.91m, UncategorizedInLedger december
                  "Essen auswärts", "überzogen · Geld hineinlegen", eur -58m, CategoryInMonth (food.Id, december)
                  "Taschengeld", "überzogen · Geld hineinlegen", eur -5m, CategoryInMonth (pocket.Id, december)
                  "Weg", "gelöscht", eur -1m, DeletedCategory ]
                "Folge und Texte"

        testCase "Ursachen des Vormonats: die Kategorien der Liste aus den Teilen, in der Folge der gezeigten Liste" <| fun () ->
            let jan = { monthWith january 0m (Some 0m) (Some -63m) [ clothes; food; pocket ] with PreviousMonthOverspentParts = Some (partsOf 0m 0 [ listedPart pocket; listedPart food ]) }
            Expect.equal
                (causes jan december false jan.PreviousMonthOverspentParts |> List.map (fun c -> c.Name, c.Target))
                [ "Essen auswärts", CategoryInMonth (food.Id, december); "Taschengeld", CategoryInMonth (pocket.Id, december) ]
                "Folge der Liste, Ziel im Vormonat"
    ]

// ============================================
// Decken aus Zu verteilen
// ============================================

let private coverTests =
    testList "decken aus Zu verteilen" [
        testCase "Genug Zu verteilen: je überzogener Kategorie der Liste eine Zeile über den Fehlbetrag" <| fun () ->
            match coverPlan decemberBoth with
            | Some plan ->
                Expect.equal (plan.Lines |> List.map (fun l -> l.CategoryId, l.Amount)) [ food.Id, eur 58m; pocket.Id, eur 5m ] "Zeilen"
                Expect.equal (coverButtonText plan) "63,00 € aus Zu verteilen decken" "Knopf"
                Expect.equal (coverAfter None plan) { Text = "deckt 2 Kategorien, Zu verteilen danach"; Amount = "15,70 €"; Verdict = NoMinus } "Zeile darunter"
            | None -> failtest "decken erwartet"

        testCase "Genau so viel Zu verteilen wie überzogen: decken steht, danach 0" <| fun () ->
            let exact = { decemberBoth with ToBeBudgeted = eur 63m }
            Expect.equal
                (coverPlan exact |> Option.map (coverAfter None))
                (Some { Text = "deckt 2 Kategorien, Zu verteilen danach"; Amount = "0,00 €"; Verdict = NoMinus })
                "danach 0, nicht negativ"

        // budgeting-xzcnk
        testCase "Zu wenig Zu verteilen: gedeckt wird trotzdem die ganze Summe, der Rest steht mit Minus" <| fun () ->
            let full = coverPlan decemberBoth |> Option.map (fun p -> p.Lines, coverButtonText p)
            Expect.isSome full "Vergleich mit genug Zu verteilen"
            for toBeBudgeted, rest in [ 62.99m, "-0,01 €"; 10m, "-53,00 €"; 0m, "-63,00 €"; -5m, "-68,00 €" ] do
                let plan = coverPlan { decemberBoth with ToBeBudgeted = eur toBeBudgeted }
                Expect.equal (plan |> Option.map (fun p -> p.Lines, coverButtonText p)) full $"{toBeBudgeted}: dieselben Zeilen und derselbe Knopf, kein Teildecken"
                Expect.equal
                    (plan |> Option.map (coverAfter None))
                    (Some { Text = "deckt 2 Kategorien, Zu verteilen danach"; Amount = rest; Verdict = UncoveredMinus })
                    $"{toBeBudgeted}: Zeile darunter"

        // budgeting-xzcnk
        testCase "Eine einzige überzogene Kategorie: decken steht auch bei zu wenig Zu verteilen" <| fun () ->
            let one = monthWith december 1m (Some -5m) (Some 0m) [ clothes; pocket ]
            Expect.equal
                (coverPlan one |> Option.map (fun p -> coverButtonText p, coverAfter None p))
                (Some ("5,00 € aus Zu verteilen decken", { Text = "deckt 1 Kategorie, Zu verteilen danach"; Amount = "-4,00 €"; Verdict = UncoveredMinus }))
                "Knopf und Zeile"

        testCase "Nur gelöschte überzogen oder keine Kategorie überzogen: kein decken" <| fun () ->
            let onlyDeleted =
                { monthWith december 100m (Some -7m) (Some 0m) [ clothes ] with
                    MonthOverspentParts = Some (partsOf 0m 0 [ { Id = Guid.NewGuid(); Name = "Alter Vertrag"; Amount = eur -7m; Place = OverspentDeleted } ]) }
            Expect.isNone (coverPlan onlyDeleted) "nur gelöschte"
            let onlyUncategorized = { monthWith december 500m (Some -152.91m) (Some 0m) [ clothes ] with MonthOverspentParts = Some (partsOf -152.91m 1 []) }
            Expect.isNone (coverPlan onlyUncategorized) "keine Kategorie überzogen"
    ]

// ============================================
// Lauf, Rückgängig, Antworten
// ============================================

let private report (month: string) (lines: (Guid * decimal * decimal) list) : ApplyReport =
    { ApplicationId = "app-1"
      Month = month
      Lines =
        lines
        |> List.map (fun (id, oldA, newA) ->
            { CategoryId = id; CategoryName = "K"; OldAssigned = eur oldA; NewAssigned = eur newA })
      ActualToBeBudgeted = None }

let private written = report december [ food.Id, 100m, 158m; pocket.Id, 45m, 50m ]

let private runTests =
    let opened = Some (openExplanation december)
    let sent () =
        match update (Some decemberBoth) 1 Cover opened with
        | Some state, [ SendCover (1, month, request) ] -> state, month, request
        | other -> failtest $"Auftrag erwartet: {other}"
    testList "Lauf und Rückgängig in der Erklärung" [
        testCase "decken schickt einen Auftrag aus Zu verteilen an den Monat der Erklärung" <| fun () ->
            let _, month, request = sent ()
            Expect.equal month december "Monat"
            Expect.equal request.Direction FromToBeBudgeted "aus Zu verteilen"
            Expect.equal (request.Lines |> List.map (fun l -> l.CategoryId, l.Amount)) [ food.Id, eur 58m; pocket.Id, eur 5m ] "Zeilen"

        testCase "Nach dem Lauf: ✓ mit Betrag und Zahl, Rückgängig nimmt den ganzen Lauf zurück" <| fun () ->
            let state, _, request = sent ()
            match update (Some decemberBoth) 2 (CoverAnswered (1, Ok written)) (Some state) with
            | Some after, effects ->
                Expect.equal effects [ Reread ] "der Monat wird neu gelesen"
                Expect.equal (result after) (Some (CoverDone ("63,00 € in 2 Kategorien", true))) "Zeile mit Rückgängig"
                match update (Some decemberBoth) 2 UndoCover (Some after) with
                | Some undoing, [ SendUndo (2, run) ] ->
                    let month, undo = undoRequest (Guid.NewGuid()) run
                    Expect.equal (month, undo.Direction, undo.Lines) (december, ToToBeBudgeted, request.Lines) "Gegenrichtung, dieselben Zeilen"
                    let undone = report december [ food.Id, 158m, 100m; pocket.Id, 50m, 45m ]
                    match update (Some decemberBoth) 3 (UndoAnswered (2, Ok undone)) (Some undoing) with
                    | Some final, _ ->
                        Expect.equal (result final) (Some (CoverDone ("Zurückgenommen: 63,00 € aus 2 Kategorien", false))) "Rückgängig fertig"
                        Expect.equal (update (Some decemberBoth) 4 UndoCover (Some final) |> snd) [] "kein zweites Rückgängig"
                    | other -> failtest $"Erklärung erwartet: {other}"
                | other -> failtest $"Rückgängig erwartet: {other}"
            | other -> failtest $"Erklärung erwartet: {other}"

        testCase "Abgelehnt: rot „Nicht gedeckt: <Grund>“, nichts neu gelesen" <| fun () ->
            let state, _, _ = sent ()
            match update (Some decemberBoth) 2 (CoverAnswered (1, Error "Kategorie fehlt im Monat")) (Some state) with
            | Some after, effects ->
                Expect.equal effects [] "nichts geschrieben"
                Expect.equal (result after) (Some (CoverRefusedLine "Nicht gedeckt: Kategorie fehlt im Monat")) "rot"
            | other -> failtest $"Erklärung erwartet: {other}"

        testCase "Antwort fehlt: gelb, der Monat wird neu gelesen" <| fun () ->
            let state, _, _ = sent ()
            match update (Some decemberBoth) 2 (CoverCallLost 1) (Some state) with
            | Some after, effects ->
                Expect.equal effects [ Reread ] "neu lesen"
                Expect.equal (result after) (Some (CoverUnclear CoverLostText)) "gelb"
            | other -> failtest $"Erklärung erwartet: {other}"

        testCase "Während eines Aufrufs tut decken nichts, eine fremde Antwort ändert die Erklärung nicht" <| fun () ->
            let state, _, _ = sent ()
            Expect.equal (update (Some decemberBoth) 2 Cover (Some state)) (Some state, []) "zweiter Klick"
            match update (Some decemberBoth) 2 (CoverAnswered (7, Ok written)) (Some state) with
            | Some after, effects ->
                Expect.equal after.Call state.Call "der Aufruf läuft weiter"
                Expect.contains effects Reread "die fremde Antwort hat geschrieben"
            | other -> failtest $"Erklärung erwartet: {other}"

        testCase "Antwort bei geschlossener Erklärung: Meldung am nächsten Platz ohne Rückgängig" <| fun () ->
            Expect.equal
                (update (Some decemberBoth) 2 (CoverAnswered (1, Ok written)) None)
                (None, [ Reread; LineAfterClose (CoverDone ("63,00 € in 2 Kategorien", false)) ])
                "Meldung"

        // budgeting-xzcnk
        testCase "Reicht Zu verteilen nicht, schickt decken denselben Auftrag über die ganzen Fehlbeträge, Rückgängig nimmt ihn ganz zurück" <| fun () ->
            let _, _, enough = sent ()
            for toBeBudgeted in [ 10m; 0m; -5m ] do
                let short = Some { decemberBoth with ToBeBudgeted = eur toBeBudgeted }
                match update short 1 Cover opened with
                | Some state, [ SendCover (1, month, request) ] ->
                    Expect.equal (month, request) (december, enough) $"{toBeBudgeted}: ein Auftrag, ganze Fehlbeträge"
                    let after = update short 2 (CoverAnswered (1, Ok written)) (Some state) |> fst
                    match update short 2 UndoCover after with
                    | _, [ SendUndo (2, run) ] ->
                        Expect.equal ((undoRequest (Guid.NewGuid()) run |> snd).Lines) request.Lines $"{toBeBudgeted}: alle Zeilen zurück"
                    | other -> failtest $"Rückgängig erwartet: {other}"
                | other -> failtest $"Auftrag erwartet: {other}"

        testCase "Ohne überzogene Kategorie der Liste oder im anderen Monat schickt decken nichts" <| fun () ->
            Expect.equal (update (Some (monthWith december 500m (Some -152.91m) (Some 0m) [ clothes ])) 1 Cover opened |> snd) [] "keine überzogen"
            Expect.equal (update (Some { decemberBoth with Month = january }) 1 Cover opened |> snd) [] "anderer Monat"
    ]

// ============================================
// „Braucht dich“ und die Seite
// ============================================

let private frame : BudgetFrame =
    { CurrentMonth = december; Months = [ november; december; january ]; CategoryOrder = []; MonthStartHidden = [] }

let private loaded (month: BudgetMonth) : Model =
    { Components.Budget.State.init () with OnPage = BudgetPageShown; Frame = Success frame; Month = Success month; ChosenMonth = (if month.Month = december then None else Some month.Month) }

let private pageTests =
    testList "Seite: Erklärung und „Braucht dich“" [
        testCase "„Braucht dich“ im laufenden Monat: nach den überzogenen die Buchungen ohne Kategorie" <| fun () ->
            let rows = Components.Budget.PanelOverview.needsYou (Some CurrentMonth) Components.Budget.MonthStart.HintsPending decemberBoth
            Expect.equal
                (rows |> List.map (function
                    | Components.Budget.PanelOverview.NeedsOverdrawn c -> c.Name
                    | Components.Budget.PanelOverview.NeedsUncategorized (n, amount, _) -> $"{n} {amount.Amount}"
                    | _ -> "anderes"))
                [ "Essen auswärts"; "Taschengeld"; "1 -152.91" ]
                "Folge"
            Expect.equal
                (Components.Budget.PanelOverview.needsYouRowMsg (Components.Budget.PanelOverview.NeedsUncategorized (1, eur -152.91m, december)))
                (CauseClicked (UncategorizedInLedger december))
                "Klick wie die Ursache"

        testCase "„Braucht dich“ ohne Buchungen ohne Kategorie und im vergangenen Monat: keine Zeile ohne Kategorie" <| fun () ->
            let isUncategorized = function Components.Budget.PanelOverview.NeedsUncategorized _ -> true | _ -> false
            let without = { decemberBoth with MonthOverspentParts = Some (partsOf 0m 0 [ listedPart food ]) }
            Expect.isFalse (Components.Budget.PanelOverview.needsYou (Some CurrentMonth) Components.Budget.MonthStart.HintsPending without |> List.exists isUncategorized) "ohne"
            Expect.isFalse (Components.Budget.PanelOverview.needsYou (Some PastMonth) Components.Budget.MonthStart.HintsPending decemberBoth |> List.exists isUncategorized) "vergangen"
            Expect.isFalse (Components.Budget.PanelOverview.needsYou (Some CurrentMonth) Components.Budget.MonthStart.HintsPending { decemberBoth with MonthOverspentParts = None } |> List.exists isUncategorized) "ohne Teile"

        testCase "Der Knopf öffnet und schließt die Erklärung, ein Monatswechsel schließt sie" <| fun () ->
            let step msg model = let next, _, _ = Components.Budget.State.update msg model in next
            let opened = step ToggleExplanation (loaded decemberBoth)
            Expect.equal (opened.Explanation |> Option.map (fun e -> e.Month)) (Some december) "offen"
            Expect.isNone (step ToggleExplanation opened).Explanation "zweiter Klick schließt"
            Expect.isNone (step CloseExplanation opened).Explanation "Esc, ✕ oder daneben"
            Expect.isNone (step (SelectMonth january) opened).Explanation "Monatswechsel"

        testCase "Bei offener Erklärung lassen die Tasten der Seite Esc liegen, die Erklärung nimmt es" <| fun () ->
            let selected = Components.Budget.State.update (CauseClicked (CategoryInMonth (food.Id, december))) (loaded decemberBoth) |> fun (m, _, _) -> m
            Expect.equal (Components.Budget.Inspector.pageListAction selected "Escape" OtherFocus false false false) Client.DesignSystem.ListKeys.ClosePanel "ohne Erklärung schließt Esc das Panel"
            let opened = { selected with Explanation = Some (openExplanation december) }
            Expect.equal (Components.Budget.Inspector.pageListAction opened "Escape" OtherFocus false false false) Client.DesignSystem.ListKeys.Leave "mit Erklärung nicht"

        testCase "Ursachen: ohne Kategorie ins Kassenbuch, gelöscht ohne Ziel, Kategorie mit Tab Geld" <| fun () ->
            let opened = { loaded decemberBoth with Explanation = Some (openExplanation december) }
            let _, _, toLedger = Components.Budget.State.update (CauseClicked (UncategorizedInLedger december)) opened
            Expect.equal toLedger (ShowUncategorizedInLedger december) "Kassenbuch"
            let _, _, deleted = Components.Budget.State.update (CauseClicked DeletedCategory) opened
            Expect.equal deleted NoOp "gelöscht ohne Ziel"
            let selected, _, _ = Components.Budget.State.update (CauseClicked (CategoryInMonth (food.Id, december))) opened
            Expect.equal (selected.Selected |> Option.map (fun s -> s.CategoryId), selected.Tab) (Some food.Id, MoneyTab) "gewählt mit Tab Geld"
            Expect.isNone selected.Explanation "die Erklärung schließt"

        // Review-Fund budgeting-hv4t8: die Monatsgrenzen standen inline im Root (`ShowUncategorizedInLedger`).
        testCase "Ohne Kategorie im Kassenbuch: Chip und Zeitraum vom Ersten bis zum letzten Tag des Monats" <| fun () ->
            let range month =
                Components.Ledger.Types.uncategorizedInMonth month
                |> Option.map (fun f -> f.WithoutCategory, f.DateRange |> Option.map (fun r -> r.Quick, r.From, r.To))
            let span (fromDay: DateTime) (toDay: DateTime) = Some (true, Some (None, Some fromDay, Some toDay))
            Expect.equal (range december) (span (DateTime(2026, 12, 1)) (DateTime(2026, 12, 31))) "Dezember bleibt im Jahr"
            Expect.equal (range january) (span (DateTime(2027, 1, 1)) (DateTime(2027, 1, 31))) "Januar nach dem Jahreswechsel"
            Expect.equal (range "2027-02-01") (span (DateTime(2027, 2, 1)) (DateTime(2027, 2, 28))) "Februar"
            Expect.equal (range "2028-02-01") (span (DateTime(2028, 2, 1)) (DateTime(2028, 2, 29))) "Februar im Schaltjahr"
            Expect.equal (range "2026-04-01") (span (DateTime(2026, 4, 1)) (DateTime(2026, 4, 30))) "Monat mit 30 Tagen"
            Expect.isNone (range "kein Monat") "unlesbar"
            let filters = Components.Ledger.Types.uncategorizedInMonth december |> Option.get
            Expect.equal { filters with WithoutCategory = false; DateRange = None } Components.Ledger.Types.noFilters "übrige Filter leer"

        testCase "Eine Kategorie des Vormonats: erst gewählt, dann der Wechsel in den Vormonat" <| fun () ->
            let jan = { monthWith january -137.21m (Some 0m) (Some -215.91m) [ food ] with PreviousMonthOverspentParts = Some (partsOf 0m 0 [ listedPart food ]) }
            let model = { Components.Budget.State.init () with OnPage = BudgetPageShown; Frame = Success { frame with CurrentMonth = january; Months = [ december; january ] }; Month = Success jan }
            let after, _, _ = Components.Budget.State.update (CauseClicked (CategoryInMonth (food.Id, december))) model
            Expect.equal (after.Selected |> Option.map (fun s -> s.CategoryId)) (Some food.Id) "gewählt"
            Expect.equal after.ChosenMonth (Some december) "im Vormonat"
    ]


// budgeting-tzvbs (Geld): der Bericht stand erst nach dem Neu-Lesen im Monat. „+10“ im Feld Zugewiesen schickte
// „alt + 10“ absolut hinaus und nahm das Decken der Kategorie zurück.
let private standTests =
    let run (msgs: Components.Budget.Types.Msg list) (model: Model) =
        msgs |> List.fold (fun m msg -> let next, _, _ = Components.Budget.State.update msg m in next) model
    let queued (model: Model) = model.AssignQueue |> List.map (fun w -> w.CategoryId, w.Assigned.Amount)
    let plus10 = [ SelectCategory food.Id; AssignTextChanged "+10"; AssignFieldLeft ]
    let failedRead (model: Model) = Reloaded (model.MonthGeneration, Error "weg")
    let expectPlus10 (name: string) (expected: decimal) (answered: Model) =
        Expect.equal (queued (run plus10 answered)) [ food.Id, expected ] $"{name}: vor dem Neu-Lesen"
        Expect.equal (queued (run (failedRead answered :: plus10) answered)) [ food.Id, expected ] $"{name}: Neu-Lesen gescheitert"
    let lines oldFood newFood oldPocket newPocket =
        report december [ food.Id, oldFood, newFood; pocket.Id, oldPocket, newPocket ]
    let sending = run [ ToggleExplanation; ExplanationMsg Cover ] (loaded decemberBoth)
    let covered = ExplanationMsg (CoverAnswered (1, Ok (lines 0m 58m 0m 5m)))
    let shownInExplanation (model: Model) (external: ExternalMsg) =
        external = NoOp && (model.Explanation |> Option.exists (fun e -> e.StartBlocked))
    let withoutNote (state: ExplanationState option) = state |> Option.map (fun e -> { e with StartBlocked = false })
    testList "Der Bericht steht sofort im Monat" [
        testCase "58 € gedeckt, dann „+10“: 68 €, nicht 10 €" <| fun () ->
            expectPlus10 "Erklärung offen" 68m (run [ covered ] sending)
            expectPlus10 "Erklärung zu" 68m (run [ CloseExplanation; covered ] sending)

        testCase "Nach dem Rückgängig rechnet „+10“ wieder vom Stand vor dem Decken" <| fun () ->
            // Das Neu-Lesen nach dem Decken ist da: die Seite zeigt 58 €.
            let answered = run [ covered ] sending
            let coveredMonth = decemberBoth |> Components.Budget.Month.withAssigned food.Id (eur 58m) |> Components.Budget.Month.withAssigned pocket.Id (eur 5m)
            let undoing = run [ Reloaded (answered.MonthGeneration, Ok coveredMonth); ExplanationMsg UndoCover ] answered
            let undone = ExplanationMsg (UndoAnswered (2, Ok (lines 58m 0m 5m 0m)))
            expectPlus10 "Erklärung offen" 10m (run [ undone ] undoing)
            expectPlus10 "Erklärung zu" 10m (run [ CloseExplanation; undone ] undoing)

        testCase "Bricht ein Aufruf ab, nimmt das Feld nichts an, bis das Neu-Lesen den Stand bringt" <| fun () ->
            let undoing = run [ covered; ExplanationMsg UndoCover ] sending
            for name, before, lost in [ "decken", sending, CoverCallLost 1; "Rückgängig", undoing, UndoLost 2 ] do
                let unclear = run [ ExplanationMsg lost ] before
                Expect.isEmpty (queued (run plus10 unclear)) $"{name}: gesperrt"
                Expect.isEmpty (queued (run (failedRead unclear :: plus10) unclear)) $"{name}: auch nach gescheitertem Neu-Lesen"
                let read = run [ Reloaded (unclear.MonthGeneration, Ok decemberBoth) ] unclear
                Expect.equal (queued (run plus10 read)) [ food.Id, 10m ] $"{name}: frei auf dem gelesenen Stand"

        // ADR 0078 Punkt 5: eine wartende absolute Zuweisung nähme das Decken zurück.
        testCase "decken und Rückgängig warten auf die Schlange, eine offene Eingabe wird zuerst gespeichert" <| fun () ->
            let waiting = (run plus10 (loaded decemberBoth)).AssignQueue
            let opened = run [ ToggleExplanation ] (loaded decemberBoth)
            for name, start, model in
                [ "decken", Cover, opened
                  "Rückgängig", UndoCover, run [ covered ] sending ] do
                let next, cmd, external = Components.Budget.State.update (ExplanationMsg start) { model with AssignQueue = waiting }
                Expect.isTrue cmd.IsEmpty $"{name}: kein Auftrag"
                Expect.equal (next.CoverPending, withoutNote next.Explanation) (None, model.Explanation) $"{name}: die Erklärung bleibt, wie sie ist"
                Expect.isTrue (shownInExplanation next external) $"{name}: gelbe Zeile in der Erklärung"
            let editing = run [ SelectCategory food.Id; AssignTextChanged "+10"; ToggleExplanation ] (loaded decemberBoth)
            let saved = run [ ExplanationMsg Cover ] editing
            Expect.equal (queued saved, saved.CoverPending) ([ food.Id, 10m ], None) "gespeichert, nicht gedeckt"
            let tapped, _, external = Components.Budget.State.update (ExplanationMsg Cover) saved
            Expect.isTrue (shownInExplanation tapped external) "gelb in der Erklärung"
            Expect.isNone tapped.SheetLine "nicht im Inspektor"
            let written = run [ AssignAnswered (Ok (report december [])) ] tapped
            let started = run [ Reloaded (written.MonthGeneration, Ok decemberBoth); ExplanationMsg Cover ] written
            Expect.equal
                (started.CoverPending |> Option.map (fun p -> p.Number), started.Explanation |> Option.map (fun e -> e.StartBlocked))
                (Some 1, Some false)
                "der nächste Tipp deckt und beendet die gelbe Zeile"

        // Review-Fund budgeting-tzvbs: die gelbe Zeile ging in die Leiste, am Handy unter dem Sheet der Erklärung; ein offener
        // Bericht von Targets anwenden verwarf den Tipp still, der Knopf sah aktiv aus.
        testCase "Jeder gesperrte Start zeigt die gelbe Zeile in der Erklärung: laufender Aufruf, wartende Zuweisung, offener Bericht" <| fun () ->
            let preview : TargetPreview =
                { Month = december; Lines = []; Skipped = []; Total = eur 0m; ToBeBudgeted = eur 0m; ToBeBudgetedAfter = eur 0m; CommandId = None }
            let waiting = (run plus10 (loaded decemberBoth)).AssignQueue
            let opened = run [ ToggleExplanation ] (loaded decemberBoth)
            for name, start, model in
                [ "decken", Cover, opened
                  "Rückgängig", UndoCover, run [ covered ] sending ] do
                for reason, busy in
                    [ "laufender Aufruf", { model with BalancePending = Some { Number = 9; ForMonth = december } }
                      "wartende Zuweisung", { model with AssignQueue = waiting }
                      "offener Bericht", { model with Targets = ApplyFailed (preview, ApplyLost) } ] do
                    let next, cmd, external = Components.Budget.State.update (ExplanationMsg start) busy
                    Expect.isTrue cmd.IsEmpty $"{name}, {reason}: kein Auftrag"
                    Expect.equal (withoutNote next.Explanation) busy.Explanation $"{name}, {reason}: die Erklärung bleibt, wie sie ist"
                    Expect.isTrue (shownInExplanation next external) $"{name}, {reason}: gelbe Zeile in der Erklärung"

        testCase "Monat und Kategorie lassen sich während des Deckens wechseln, „Minus ausgleichen“ startet nicht" <| fun () ->
            Expect.equal (run [ SelectMonth january ] sending).ChosenMonth (Some january) "Monat"
            Expect.equal ((run [ SelectCategory clothes.Id ] sending).Selected |> Option.map (fun s -> s.CategoryId)) (Some clothes.Id) "Kategorie"
            let sheet = { Components.Budget.Balance.openSheet december with Texts = Map.ofList [ clothes.Id, "20" ] }
            let other = run [ BalanceMsg Components.Budget.Balance.Submit ] { sending with Explanation = None; Balance = Some sheet }
            Expect.equal (other.BalanceCalls, other.Balance |> Option.map (fun s -> { s with StartBlocked = false })) (0, Some sheet) "kein zweiter Auftrag"
    ]

// ============================================
// decken über Schließen, Öffnen und Neulesen
// ============================================

// Review-Fund budgeting-hv4t8 (Geld): „decken“ konnte doppelt senden. `CloseExplanation` warf den Laufzustand weg, das
// Wiederöffnen begann mit `CoverIdle`, und `coverPlan` rechnete aus dem noch nicht neu gelesenen Monat; auch ohne
// Schließen deckte ein zweiter Klick nach der Antwort ein zweites Mal. Die Aufzählung geht jede Reihenfolge von Öffnen,
// Schließen, decken, Rückgängig, Antwort, Ablehnung, Abbruch, später Antwort und Neulesen durch das echte
// `Budget.State.update`. Das Orakel ist ein eigener Merker: der Stand in YNAB, die offenen Aufrufe und die Rückgängig je
// Lauf, nicht die Felder des Modells.

/// Der Monat, wie YNAB ihn nach `covered` geschriebenen Läufen liefert: 0 der Dezember vom 15.12., 1 gedeckt.
let private monthAt (covered: int) : BudgetMonth =
    match covered with
    | 0 -> decemberBoth
    | _ ->
        { monthWith december 15.70m (Some -152.91m) (Some 0m) [ clothes; { food with Available = eur 0m }; { pocket with Available = eur 0m } ] with
            MonthOverspentParts = Some (partsOf -152.91m 1 []) }

type private CallKind =
    | CoverCall
    | UndoCall

/// Wo die Aufzählung steht: Stand in YNAB (geschriebene Läufe netto), nächste Aufrufnummer, offene Aufrufe mit Art und
/// geöffneter Erklärung, die Zahl der Öffnungen, ob der laufende Lauf schon zurückgenommen wurde, und der zuletzt
/// beantwortete Aufruf (für eine späte zweite Antwort).
type private CoverWalk =
    { Covered: int
      Next: int
      Pending: (int * CallKind * int) list
      Opened: int
      Undone: bool
      Done: (int * CallKind) option }

type private Answer =
    | Landed
    | Refused
    | Lost

let private answerMsg (kind: CallKind) (answer: Answer) (call: int) : Components.Budget.Types.Msg =
    let undone = report december [ food.Id, 158m, 100m; pocket.Id, 50m, 45m ]
    match kind, answer with
    | CoverCall, Landed -> ExplanationMsg (CoverAnswered (call, Ok written))
    | CoverCall, Refused -> ExplanationMsg (CoverAnswered (call, Error "abgelehnt"))
    | CoverCall, Lost -> ExplanationMsg (CoverCallLost call)
    | UndoCall, Landed -> ExplanationMsg (UndoAnswered (call, Ok undone))
    | UndoCall, Refused -> ExplanationMsg (UndoAnswered (call, Error "abgelehnt"))
    | UndoCall, Lost -> ExplanationMsg (UndoLost call)

/// Die Meldung einer Antwort, deren Erklärung zu ist oder einem anderen Aufruf gilt, mit eigenem Wortlaut.
let private toastOf (kind: CallKind) (answer: Answer) : ExternalMsg =
    match kind, answer with
    | CoverCall, Landed -> ShowToast ("63,00 € in 2 Kategorien", ToastSuccess)
    | CoverCall, Refused -> ShowToast ("Nicht gedeckt: abgelehnt", ToastError)
    | UndoCall, Landed -> ShowToast ("Zurückgenommen: 63,00 € aus 2 Kategorien", ToastSuccess)
    | UndoCall, Refused -> ShowToast ("Nicht zurückgenommen: abgelehnt", ToastError)
    | CoverCall, Lost -> ShowToast ("Ob gedeckt wurde, ist unklar: keine Antwort vom Server. Der Monat wird neu gelesen.", ToastWarning)
    | UndoCall, Lost -> ShowToast ("Ob zurückgenommen wurde, ist unklar: keine Antwort vom Server. Der Monat wird neu gelesen.", ToastWarning)

/// Alle Ereignisse in diesem Zustand mit der Antwort, die sie tragen (`None` für Klicks und Neulesen).
let private coverEvents (model: Model) (walk: CoverWalk) : (string * Components.Budget.Types.Msg * (int * CallKind * Answer * bool) option) list =
    [ if model.Explanation.IsSome then
          "decken", ExplanationMsg Cover, None
          "Rückgängig", ExplanationMsg UndoCover, None
          "Schließen", CloseExplanation, None
      else
          "Öffnen", ToggleExplanation, None
      for call, kind, _ in walk.Pending do
          for answer in [ Landed; Refused; Lost ] do
              $"%A{answer} {call}", answerMsg kind answer call, Some (call, kind, answer, false)
      match walk.Done with
      | Some (call, kind) -> $"späte Antwort {call}", answerMsg kind Landed call, Some (call, kind, Landed, true)
      | None -> ()
      "Neu gelesen", Reloaded (model.MonthGeneration, Ok (monthAt walk.Covered)), None ]

/// Geht alle Folgen bis `depth` ab und prüft jeden Schritt. Gibt die Zahl der gesendeten Aufrufe zurück.
let private walkCover (depth: int) : int =
    let visited = Collections.Generic.Dictionary<Model * CoverWalk, int> HashIdentity.Structural
    let mutable sends = 0
    let rec go (left: int) (path: string list) (model: Model) (walk: CoverWalk) =
        for name, msg, answer in coverEvents model walk do
            let path' = name :: path
            let shown = String.concat ", " (List.rev path')
            let after, cmd, external = Components.Budget.State.update msg model
            // Ein Klick auf decken oder Rückgängig bringt nur dann einen Cmd, wenn er sendet.
            let sent = (name = "decken" || name = "Rückgängig") && not cmd.IsEmpty
            Expect.equal after.CoverCalls (model.CoverCalls + (if sent then 1 else 0)) $"die Aufrufnummer steigt nur beim Senden: {shown}"
            let walk' =
                if sent then
                    Expect.isEmpty walk.Pending $"kein zweiter Aufruf, solange einer läuft: {shown}"
                    sends <- sends + 1
                    let kind = if name = "decken" then CoverCall else UndoCall
                    match kind with
                    | CoverCall ->
                        Expect.equal walk.Covered 0 $"decken nur, wenn in YNAB nichts gedeckt ist: {shown}"
                        Expect.equal model.Freshness MonthRead $"decken nur aus einem neu gelesenen Monat: {shown}"
                    | UndoCall -> Expect.isFalse walk.Undone $"Rückgängig nur einmal je Lauf: {shown}"
                    { walk with
                        Next = walk.Next + 1
                        Pending = (walk.Next, kind, walk.Opened) :: walk.Pending
                        // Ein neuer Lauf darf wieder einmal zurückgenommen werden.
                        Undone = (kind = UndoCall) }
                else
                    match msg with
                    | Components.Budget.Types.ToggleExplanation when model.Explanation.IsNone -> { walk with Opened = walk.Opened + 1 }
                    | _ -> walk
            Expect.equal after.CoverCalls (walk'.Next - 1) $"Aufrufnummer wie gezählt: {shown}"
            let walk' =
                match answer with
                | Some (call, kind, kindAnswer, late) ->
                    // Abgelehnt schreibt nichts; eine Antwort und ein Abbruch können geschrieben haben: der Monat wird
                    // neu gelesen. Ein Abbruch gilt als angekommen.
                    if kindAnswer = Refused then
                        Expect.equal after.MonthGeneration model.MonthGeneration $"nach einer Ablehnung kein Neulesen: {shown}"
                    else
                        Expect.isGreaterThan after.MonthGeneration model.MonthGeneration $"Neulesen nach einer Antwort: {shown}"
                    let mine =
                        not late && model.Explanation.IsSome && walk.Pending |> List.exists (fun (c, _, opened) -> c = call && opened = walk.Opened)
                    if mine then Expect.equal external NoOp $"die eigene Antwort steht in der Erklärung: {shown}"
                    else Expect.equal external (toastOf kind kindAnswer) $"Meldung am nächsten Platz: {shown}"
                    if late then
                        walk'
                    else
                        let covered =
                            match kind, kindAnswer with
                            | _, Refused -> walk'.Covered
                            | CoverCall, _ -> walk'.Covered + 1
                            | UndoCall, _ -> walk'.Covered - 1
                        Expect.isLessThanOrEqual covered 1 $"höchstens ein Lauf gedeckt: {shown}"
                        Expect.isGreaterThanOrEqual covered 0 $"nicht mehr zurückgenommen als gedeckt: {shown}"
                        { walk' with
                            Covered = covered
                            Pending = walk'.Pending |> List.filter (fun (c, _, _) -> c <> call)
                            Done = Some (call, kind) }
                | None -> walk'
            let seen, deepest = visited.TryGetValue((after, walk'))
            if left > 1 && not (seen && deepest >= left - 1) then
                visited[(after, walk')] <- left - 1
                go (left - 1) path' after walk'
    go depth [] (loaded decemberBoth) { Covered = 0; Next = 1; Pending = []; Opened = 0; Undone = false; Done = None }
    sends

let private coverWalkTests =
    testList "decken und Rückgängig über Schließen, Öffnen und Neulesen" [
        testCase "Jede Reihenfolge deckt höchstens einmal je Lauf und nimmt höchstens einmal zurück" <| fun () ->
            let sends = walkCover 10
            Expect.isGreaterThan sends 50 "die Aufzählung sendet"
    ]

[<Tests>]
let tests =
    testList "Überziehung im Kopf der Budget-Seite (Client)" [ buttonTests; explanationTests; coverTests; runTests; pageTests; standTests; coverWalkTests ]
