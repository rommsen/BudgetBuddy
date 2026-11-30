module Tests.BalanceClientTests

// budgeting-q8m4z: das Sheet „Minus ausgleichen“. Die Anzeige rechnen reine Funktionen in `Components.Budget.Balance`;
// die Abläufe laufen durch das echte `Balance.update` (Wirkungen sichtbar) und das echte `Budget.State.update` (Öffnen,
// Schließen, Monatswechsel). Die Aufrufe hinter `update` liegen in Lambdas und laufen unter .NET nie.

open System
open Expecto
open FsCheck
open Shared.Domain
open Shared.Budgeting
open Types
open Components.Budget.Balance

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private category (n: int) name (available: decimal) : BudgetCategory =
    { Id = Guid(sprintf "00000000-0000-0000-0000-%012d" n)
      Name = name
      Assigned = eur available
      Activity = eur 0m
      Available = eur available
      Underfunded = None
      Target = None
      Pause = None; OpenWriteBack = None; TargetInYnab = None; Deactivated = None; ActivityInYnab = None }

let private food = category 1 "Lebensmittel" 187.70m
let private drugstore = category 2 "Drogerie" 48.10m
let private restaurant = category 3 "Restaurant" 92m
let private holiday = category 4 "Urlaub" 1240m
let private empty = category 5 "Geschenke" 0m
let private overdrawn = category 6 "Auto" -12m
let private off = { category 7 "Alt" 50m with Deactivated = Some true }

let private monthKey = "2026-11-01"
let private monthOf (toBeBudgeted: decimal) : BudgetMonth =
    { Month = monthKey
      ToBeBudgeted = eur toBeBudgeted
      CopiedAt = None
      Groups =
        [ { Name = "Lebenshaltung"; Categories = [ food; drugstore; restaurant; overdrawn ] }
          { Name = "Rücklagen"; Categories = [ holiday; empty; off ] }
          { Name = "Leer"; Categories = [ empty ] } ] }

let private month = monthOf -182.90m
let private all = candidates month
let private rowOf (c: BudgetCategory) = all |> List.find (fun r -> r.CategoryId = c.Id)
let private ids (rows: BalanceRow list) = rows |> List.map (fun r -> r.CategoryId)
let private texts (pairs: (BudgetCategory * string) list) = pairs |> List.map (fun (c, t) -> c.Id, t) |> Map.ofList

let private rowTests =
    testList "Zeilen" [
        test "Verfügbar über 0 steht drin, 0, Minus und deaktivierte nicht" {
            Expect.equal (ids all) [ food.Id; drugstore.Id; restaurant.Id; holiday.Id ] "nur mit Guthaben"
        }
        test "Zuletzt verwendet: höchstens 5, nur aus der Liste, in den Gruppen nicht doppelt, leere Gruppen fallen weg" {
            let rows = balanceRows all [ restaurant.Id; overdrawn.Id; holiday.Id; restaurant.Id ] ""
            Expect.equal (ids rows.Recent) [ restaurant.Id; holiday.Id ] "Reihenfolge, ohne Minus, ohne Dublette"
            Expect.equal (rows.Groups |> List.map (fun g -> g.Name, ids g.Rows)) [ "Lebenshaltung", [ food.Id; drugstore.Id ] ] "Rücklagen leer, fällt weg"
            let many = [ for n in 10..16 -> category n $"K{n}" 5m ]
            let manyRows = candidates { month with Groups = [ { Name = "Viele"; Categories = many } ] }
            Expect.equal (balanceRows manyRows (many |> List.map (fun c -> c.Id)) "").Recent.Length 5 "höchstens 5"
        }
        test "Während der Suche entfällt Zuletzt verwendet, Treffer stehen in ihren Gruppen, auch über den Gruppennamen" {
            let rows = balanceRows all [ restaurant.Id ] "rest"
            Expect.isEmpty rows.Recent "kein Zuletzt"
            Expect.equal (rows.Groups |> List.map (fun g -> ids g.Rows)) [ [ restaurant.Id ] ] "Treffer in der Gruppe"
            Expect.equal ((balanceRows all [] "rücklagen").Groups |> List.collect (fun g -> ids g.Rows)) [ holiday.Id ] "Gruppenname"
        }
        test "Eingetragene Beträge ausgeblendeter Zeilen zählen weiter in Summe und Status" {
            let sheet = { openSheet monthKey with Texts = texts [ food, "50"; holiday, "40" ]; Search = "urlaub" }
            Expect.equal (status month sheet).Amount (eur -92.90m) "beide zählen"
        }
    ]

let private statusTests =
    let run' = { Month = monthKey; ToBeBudgetedBefore = eur -182.90m; Request = { Direction = ToToBeBudgeted; Lines = []; CommandId = None }; Report = { ApplicationId = "a"; Month = monthKey; Lines = []; ActualToBeBudgeted = None }; Retried = false; Undo = None; FollowUpError = None }
    let line (c: BudgetCategory) (amount: decimal) outcome : ApplyLineResult =
        { CategoryId = c.Id; CategoryName = c.Name; OldAssigned = c.Assigned; NewAssigned = eur (c.Assigned.Amount - amount); Outcome = outcome }
    testList "Status oben" [
        test "Noch offen, rot, solange die Summe unter dem Minus liegt" {
            Expect.equal (editingStatus (eur -182.90m) 112m) { Label = "Noch offen"; Amount = eur -70.90m; Tone = StatusOpen } "offen"
        }
        test "Genau gedeckt: Gedeckt, danach zu verteilen 0,00 €, grün" {
            Expect.equal (editingStatus (eur -182.90m) 182.90m) { Label = "Gedeckt, danach zu verteilen"; Amount = eur 0m; Tone = StatusCovered } "gedeckt"
        }
        test "Über das Minus: Danach zu verteilen, neutral" {
            Expect.equal (editingStatus (eur -182.90m) 200m) { Label = "Danach zu verteilen"; Amount = eur 17.10m; Tone = StatusNeutral } "darüber"
        }
        test "Nach dem Lauf zählen nur geschriebene Zeilen: Zu verteilen jetzt" {
            let report = { run'.Report with Lines = [ line restaurant 92m Written; line food 90.90m Written ] }
            Expect.equal (runStatus { run' with Report = report }) { Label = "Zu verteilen jetzt"; Amount = eur 0m; Tone = StatusNeutral } "gedeckt"
        }
        test "Teilfehler: die gescheiterte Zeile bleibt offen" {
            let report = { run'.Report with Lines = [ line restaurant 92m Written; line holiday 40m (Failed "HTTP 400"); line food 50.90m Written ] }
            Expect.equal (runStatus { run' with Report = report }) { Label = "Noch offen"; Amount = eur -40m; Tone = StatusOpen } "40 offen"
        }
    ]

let private restTests =
    testList "Rest" [
        test "Rest setzt min(offen ohne diese Zeile, Verfügbar) und leert bei nichts offen" {
            for name, given, row, expected in
                [ "offen größer als Verfügbar", [], restaurant, "92,00"
                  "Verfügbar größer als offen", [ restaurant, "92" ], holiday, "90,90"
                  "eigene Eingabe zählt nicht", [ holiday, "5" ], holiday, "182,90"
                  "nichts offen", [ holiday, "200" ], food, ""
                  "genau gedeckt", [ restaurant, "92"; holiday, "90,90" ], food, ""
                  "ungültige Eingabe anderswo zählt nicht", [ food, "abc" ], restaurant, "92,00" ] do
                Expect.equal (restText month.ToBeBudgeted all (texts given) (rowOf row)) expected name
        }
    ]

let private submitTests =
    let button (pairs: (BudgetCategory * string) list) = submitButton month { openSheet monthKey with Texts = texts pairs }
    testList "Knopf unten" [
        test "Gesperrt bei Summe 0, bei Betrag über Verfügbar und bei ungültiger Eingabe, sonst aktiv mit Summe" {
            Expect.equal (button []) { Label = "Zurücknehmen"; Enabled = false; Finish = false } "leer"
            Expect.equal (button [ food, "0" ]).Enabled false "Summe 0"
            Expect.equal (button [ drugstore, "50" ]).Enabled false "über Verfügbar"
            Expect.equal (button [ food, "10"; drugstore, "1+" ]).Enabled false "ungültig"
            Expect.equal (button [ food, "-5" ]).Enabled false "mit Minus"
            Expect.equal (button [ restaurant, "92"; drugstore, "20" ]) { Label = "112,00 € zurücknehmen"; Enabled = true; Finish = false } "aktiv"
        }
        test "Der Fehler am Feld nennt das Verfügbar" {
            Expect.equal (fieldError (rowOf drugstore) "50") (Some "Höchstens 48,10 €") "über Verfügbar"
            Expect.equal (fieldError (rowOf drugstore) "48,10") None "genau Verfügbar"
            Expect.equal (fieldError (rowOf drugstore) "x") (Some Components.Budget.AmountMath.InvalidCalculationText) "ungültig"
        }
        testProperty "Aktiv genau dann, wenn die Summe über 0 ist und kein Feld über Verfügbar oder ungültig" <| fun (entries: (byte * int16 * bool) list) ->
            let pairs =
                entries
                |> List.truncate 6
                |> List.map (fun (i, cents, garbage) ->
                    let c = [ food; drugstore; restaurant; holiday ][int i % 4]
                    c, (if garbage then "x" else Components.Budget.AmountMath.formatSignedAmount (decimal cents / 100m)))
                |> List.distinctBy fst
            let oracleAmount (c: BudgetCategory, t: string) =
                if t = "x" then None
                else
                    let v = Decimal.Parse(t.Replace(",", "."), Globalization.CultureInfo.InvariantCulture)
                    if v < 0m then None else Some (c, v)
            let parsed = pairs |> List.map oracleAmount
            let valid = parsed |> List.forall (function Some (c, v) -> v <= c.Available.Amount | None -> false)
            let sum = parsed |> List.sumBy (function Some (_, v) -> v | None -> 0m)
            (button pairs).Enabled = (valid && sum > 0m)
    ]

let private stepTests =
    testList "Schritte und Verfügbar danach" [
        test "Ein Schritt geht nie unter 0 und ändert nur die aktive Zeile" {
            Expect.equal (steppedText "" 20m) "20,00" "von leer"
            Expect.equal (steppedText "15" -20m) "" "nicht unter 0"
            Expect.equal (steppedText "abc" 10m) "10,00" "ungültig gilt als 0"
            let ctx = { Month = month; Recent = [] }
            let sheet = { openSheet monthKey with Texts = texts [ food, "5"; restaurant, "10" ]; ActiveRow = Some restaurant.Id }
            match update ctx (Stepped 50m) (Some sheet) with
            | Some next, [] -> Expect.equal next.Texts (texts [ food, "5"; restaurant, "60,00" ]) "nur Restaurant"
            | other -> failtestf "Schritt erwartet: %A" other
        }
        test "Mehr als Verfügbar per Schritt ergibt den Fehler am Feld" {
            Expect.isSome (fieldError (rowOf drugstore) (steppedText "40" 10m)) "48,10 überschritten"
        }
        test "Verfügbar danach nur bei gültigem Betrag über 0 ohne Fehler" {
            Expect.equal (availableLine (rowOf food) "") "Verfügbar 187,70 €" "leer"
            Expect.equal (availableLine (rowOf food) "50,90") "Verfügbar 187,70 € · danach 136,80 €" "mit Betrag"
            Expect.equal (availableLine (rowOf drugstore) "50") "Verfügbar 48,10 €" "mit Fehler"
            Expect.equal (availableLine (rowOf food) "0") "Verfügbar 187,70 €" "0"
        }
    ]

let private reportOf (lines: (BudgetCategory * decimal * LineOutcome) list) : ApplyReport =
    { ApplicationId = "app-1"
      Month = monthKey
      Lines =
        lines
        |> List.map (fun (c, amount, outcome) ->
            { CategoryId = c.Id; CategoryName = c.Name; OldAssigned = c.Assigned; NewAssigned = eur (c.Assigned.Amount - amount); Outcome = outcome })
      ActualToBeBudgeted = None }

let private sentRun (outcomes: LineOutcome list) : BalanceRun =
    let lines = List.zip [ restaurant; holiday ] [ 92m; 40m ]
    { Month = monthKey
      ToBeBudgetedBefore = eur -182.90m
      Request = { Direction = ToToBeBudgeted; Lines = lines |> List.map (fun (c, a) -> { CategoryId = c.Id; Amount = eur a }); CommandId = None }
      Report = reportOf (List.map2 (fun (c, a) o -> c, a, o) lines outcomes)
      Retried = false
      Undo = None
      FollowUpError = None }

let private undoTests =
    testList "Rückgängig für den Lauf" [
        test "undoRequest dreht die Richtung und behält Zeilen, Beträge und Monat, die Id kommt als Parameter" {
            let run = sentRun [ Written; Written ]
            let id = Guid.NewGuid()
            Expect.equal (undoRequest id run) (monthKey, { run.Request with Direction = FromToBeBudgeted; CommandId = Some id }) "Gegenrichtung"
        }
        test "Angeboten nur, wenn jede Zeile geschrieben ist, nicht nach Erneut senden und nicht bei leerem Bericht" {
            Expect.isTrue (undoOffered (sentRun [ Written; Written ])) "alle geschrieben"
            for outcome in [ Failed "weg"; ChangedInYnab; WithdrawnInBb ] do
                Expect.isFalse (undoOffered (sentRun [ Written; outcome ])) $"{outcome}"
            Expect.isFalse (undoOffered { sentRun [ Written; Written ] with Report = reportOf [] }) "leer"
            Expect.isFalse (undoOffered { sentRun [ Written; Written ] with Retried = true }) "nach Erneut senden"
        }
        test "Die Zeilen über dem Knopf: Erfolg mit Rückgängig, Teilfehler mit Gründen und Erneut senden, Rückgängig ohne Aktion" {
            let sheetWith run = { openSheet monthKey with Run = Some run }
            Expect.equal (result (sheetWith (sentRun [ Written; Written ]))) (Some (ResultDone ("132,00 € aus 2 Kategorien zurückgenommen", true))) "Erfolg"
            Expect.equal
                (result (sheetWith (sentRun [ Written; Failed "YNAB hat abgelehnt (HTTP 400)" ])))
                (Some (ResultPartial ("1 von 2 zurückgenommen, 92,00 €", [ "Urlaub", "YNAB hat abgelehnt (HTTP 400)" ], Some "app-1")))
                "Teilfehler"
            let undone = { sentRun [ Written; Written ] with Undo = Some { (reportOf [ restaurant, -92m, Written; holiday, -40m, Written ]) with ApplicationId = "app-2" } }
            Expect.equal (result (sheetWith undone)) (Some (ResultDone ("Rückgängig: 132,00 € zurück in 2 Kategorien", false))) "zurück"
            Expect.equal (result { openSheet monthKey with Refusal = Some "Monat nicht lesbar" }) (Some (ResultRefused "Nicht zurückgenommen: Monat nicht lesbar")) "abgelehnt"
        }
    ]

// Doktrin Punkt 20, Vorbild `moveWays`: Abläufe über mehrere Nachrichten als Aufzählung der Reihenfolgen durch das echte
// `update`. Das Orakel zählt Wirkungen und liest Felder, es rechnet nichts nach.
let private ctx = { Month = month; Recent = [ restaurant.Id ] }

let private steps (msgs: Msg list) (start: BalanceSheet option) : BalanceSheet option * BalanceEffect list =
    msgs |> List.fold (fun (sheet, effects) msg -> let next, more = update ctx msg sheet in next, effects @ more) (start, [])

let private sends effects = effects |> List.filter (function SendRun _ -> true | _ -> false) |> List.length
let private undos effects = effects |> List.filter (function SendUndo _ -> true | _ -> false) |> List.length
let private stale effects = effects |> List.contains MonthStale

let private filled = Some { openSheet monthKey with Texts = texts [ restaurant, "92"; holiday, "40" ] }
let private written = Answered (monthKey, Ok (reportOf [ restaurant, 92m, Written; holiday, 40m, Written ]))

let private flowTests =
    testList "Abläufe" [
        test "Doppeltipp: in jeder Reihenfolge von zwei Tipps und der Antwort geht genau ein Auftrag hinaus" {
            for order in [ [ Submit; Submit; written ]; [ Submit; written; Submit ]; [ written; Submit; Submit ] ] do
                let _, effects = steps order filled
                Expect.equal (sends effects) 1 $"%A{order}"
        }
        test "Der Auftrag trägt die Zeilen in der Reihenfolge des Sheets, ohne Vorzeichen, nach Zu verteilen" {
            match steps [ Submit ] filled with
            | _, [ SendRun (m, request) ] ->
                Expect.equal m monthKey "Monat"
                Expect.equal request { Direction = ToToBeBudgeted; Lines = [ { CategoryId = restaurant.Id; Amount = eur 92m }; { CategoryId = holiday.Id; Amount = eur 40m } ]; CommandId = None } "Zeilen"
            | other -> failtestf "ein Auftrag erwartet: %A" other
        }
        test "Senden, Antwort, Rückgängig: genau ein Rückgängig, danach kein Angebot und kein zweites" {
            let sheet, effects = steps [ Submit; written; UndoRun; UndoRun ] filled
            Expect.equal (undos effects) 1 "ein Rückgängig"
            Expect.isTrue (stale effects) "Monat veraltet nach geschriebener Zeile"
            let after, more = steps [ UndoAnswered (monthKey, Ok (reportOf [ restaurant, -92m, Written; holiday, -40m, Written ])); UndoRun ] sheet
            Expect.equal (undos more) 0 "kein Rückgängig des Rückgängig"
            match after |> Option.bind (fun s -> result s) with
            | Some (ResultDone (_, offered)) -> Expect.isFalse offered "ohne Aktion"
            | other -> failtestf "Rückgängig-Zeile erwartet: %A" other
        }
        test "Das Angebot endet mit Schließen und mit einer neuen Eingabe, in jeder Reihenfolge danach gibt es kein Rückgängig" {
            for ending in [ Close; TextChanged (food.Id, "5"); FillRest food.Id; Stepped 10m ] do
                let sheet, effects = steps [ FieldFocused food.Id; Submit; written; ending; UndoRun ] filled
                Expect.equal (undos effects) 0 $"%A{ending}"
                Expect.isTrue (sheet |> Option.forall (fun s -> s.Run.IsNone)) $"%A{ending}: kein Lauf mehr"
        }
        test "Eine neue Eingabe nach dem Lauf leert die geschriebenen Zeilen" {
            match steps [ Submit; written; TextChanged (food.Id, "5") ] filled with
            | Some sheet, _ -> Expect.equal sheet.Texts (texts [ food, "5" ]) "nur die neue"
            | other -> failtestf "Sheet erwartet: %A" other
        }
        test "Eine Antwort an ein geschlossenes Sheet oder zu einem anderen Monat wird verworfen, liest aber den Monat neu" {
            let closed, effects = steps [ Submit; Close; written ] filled
            Expect.isNone closed "zu bleibt zu"
            Expect.isTrue (stale effects) "neu lesen"
            let other, effects' = steps [ Submit; Answered ("2026-12-01", Ok (reportOf [ restaurant, 92m, Written ])) ] filled
            Expect.isTrue (other |> Option.exists (fun s -> s.Run.IsNone && s.Call <> BalanceIdle)) "wartet weiter"
            Expect.isTrue (stale effects') "neu lesen"
        }
        test "Lehnt der Server ab, steht der Grund und die Felder bleiben" {
            match steps [ Submit; Answered (monthKey, Error "Monat nicht lesbar") ] filled with
            | Some sheet, effects ->
                Expect.equal sheet.Texts filled.Value.Texts "Felder"
                Expect.isFalse (stale effects) "nichts geschrieben"
                Expect.equal (result sheet) (Some (ResultRefused "Nicht zurückgenommen: Monat nicht lesbar")) "Grund"
            | other -> failtestf "Sheet erwartet: %A" other
        }
        test "Erneut senden geht mit der ApplicationId hinaus, danach gibt es kein Rückgängig" {
            let partial = Answered (monthKey, Ok (reportOf [ restaurant, 92m, Written; holiday, 40m, Failed "weg" ]))
            let sheet, effects = steps [ Submit; partial; RetryFailedLines; RetryFailedLines ] filled
            Expect.equal (effects |> List.filter (function SendRetry "app-1" -> true | _ -> false) |> List.length) 1 "einmal"
            let after, more = steps [ Retried (monthKey, Ok (reportOf [ restaurant, 92m, Written; holiday, 40m, Written ])); UndoRun ] sheet
            Expect.equal (undos more) 0 "kein Rückgängig nach Erneut senden"
            Expect.isTrue (after |> Option.exists (fun s -> s.Run |> Option.exists (fun r -> r.Retried))) "Erneut gesendet"
        }
    ]

// Öffnen über den Kopf und über „Zu tun“, Monatswechsel und Verlassen der Seite durch das echte `Budget.State.update`.
let private frame : BudgetFrame =
    { CurrentMonth = monthKey; Months = [ monthKey; "2026-12-01" ]; CategoryOrder = []; MonthStartHidden = [] }
let private loaded = { Components.Budget.Types.init () with Frame = Success frame; Month = Success month }
let private budgetRun (msgs: Components.Budget.Types.Msg list) model =
    msgs |> List.fold (fun m msg -> let next, _, _ = Components.Budget.State.update msg m in next) model

let private pageTests =
    let openMsg = Components.Budget.Types.OpenBalance
    let bm m = Components.Budget.Types.BalanceMsg m
    testList "Auf der Budget-Seite" [
        test "Der Kopf öffnet das Sheet nur bei Zu verteilen unter 0" {
            Expect.isSome (budgetRun [ openMsg ] loaded).Balance "unter 0"
            for amount in [ 0m; 10m ] do
                Expect.isNone (budgetRun [ openMsg ] { loaded with Month = Success (monthOf amount) }).Balance $"{amount}"
        }
        test "Während eines Monatswechsels öffnet der Kopf nichts" {
            let changing = budgetRun [ Components.Budget.Types.SelectMonth "2026-12-01" ] loaded
            Expect.isNone (budgetRun [ openMsg ] changing).Balance "gesperrt"
        }
        test "Zu tun öffnet nach dem Laden des laufenden Monats das Sheet" {
            let entering = { budgetRun [ Components.Budget.Types.EnterWithAction Components.Budget.Types.BalanceFromOverview ] loaded with Month = Loading }
            let answered = budgetRun [ Components.Budget.Types.Loaded (entering.MonthGeneration, Ok month) ] entering
            Expect.isSome answered.Balance "offen"
            Expect.isNone answered.EntryAction "verbraucht"
        }
        test "Monatswechsel, Verlassen der Seite und Schließen schließen das Sheet, in jeder Reihenfolge mit der Antwort" {
            let written = bm (Answered (monthKey, Ok (reportOf [ restaurant, 92m, Written ])))
            for ending in [ Components.Budget.Types.SelectMonth "2026-12-01"; Components.Budget.Types.PageLeft; bm Close ] do
                for order in [ [ ending; written ]; [ written; ending ] ] do
                    let model = budgetRun ([ openMsg; bm (TextChanged (restaurant.Id, "92")); bm Submit ] @ order) loaded
                    Expect.isNone model.Balance $"%A{order}: zu"
                    Expect.equal model.Freshness Components.Budget.Types.MonthStale $"%A{order}: Monat veraltet"
        }
        test "Eine Antwort nach dem Monatswechsel wird verworfen, auch wenn das Sheet im neuen Monat wieder offen ist" {
            let december = { month with Month = "2026-12-01" }
            let model =
                budgetRun [ openMsg; bm (TextChanged (restaurant.Id, "92")); bm Submit; Components.Budget.Types.SelectMonth "2026-12-01" ] loaded
            let reopened = budgetRun [ Components.Budget.Types.Loaded (model.MonthGeneration, Ok december); openMsg ] model
            let answered = budgetRun [ bm (Answered (monthKey, Ok (reportOf [ restaurant, 92m, Written ]))) ] reopened
            Expect.isTrue (answered.Balance |> Option.exists (fun s -> s.Month = "2026-12-01" && s.Run.IsNone)) "kein fremder Lauf"
        }
    ]

[<Tests>]
let tests =
    testList "Minus ausgleichen" [ rowTests; statusTests; restTests; submitTests; stepTests; undoTests; flowTests; pageTests ]
