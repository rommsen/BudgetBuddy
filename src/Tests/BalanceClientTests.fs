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
      Pause = None; Deactivated = None }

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
      MonthOverspent = None; PreviousMonthOverspent = None; MonthOverspentParts = None; PreviousMonthOverspentParts = None; CopiedAt = None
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
    let run' = { Month = monthKey; ToBeBudgetedBefore = eur -182.90m; Request = { Direction = ToToBeBudgeted; Lines = []; CommandId = None }; Report = { ApplicationId = "a"; Month = monthKey; Lines = []; ActualToBeBudgeted = None }; Undo = None; FollowUp = None }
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
    let button (pairs: (BudgetCategory * string) list) = submitButton true month { openSheet monthKey with Texts = texts pairs }
    testList "Knopf unten" [
        test "Gesperrt bei Summe 0, bei Betrag über Verfügbar und bei ungültiger Eingabe, sonst aktiv mit Summe" {
            Expect.equal (button []) { Label = "Zurücknehmen"; Enabled = false; Finish = false } "leer"
            Expect.equal (button [ food, "0" ]).Enabled false "Summe 0"
            Expect.equal (button [ drugstore, "50" ]).Enabled false "über Verfügbar"
            Expect.equal (button [ food, "10"; drugstore, "1+" ]).Enabled false "ungültig"
            Expect.equal (button [ food, "-5" ]).Enabled false "mit Minus"
            Expect.equal (button [ restaurant, "92"; drugstore, "20" ]) { Label = "112,00 € zurücknehmen"; Enabled = true; Finish = false } "aktiv"
        }
        // Design-Review budgeting-q8m4z: der Knopf im Kopf hieß fest „Zu verteilen ist im Minus, ausgleichen“, der Betrag
        // fehlte im Namen.
        test "Der Knopf Zu verteilen im Kopf nennt im Namen den Betrag" {
            Expect.equal (toBeBudgetedButtonLabel (eur -182.90m)) "Zu verteilen -182,90 €, ausgleichen" "dreistellig"
            Expect.equal (toBeBudgetedButtonLabel (eur -12345.67m)) "Zu verteilen -12.345,67 €, ausgleichen" "fünfstellig"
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
            let ctx = { Month = Some month; Fresh = true; Recent = []; NextCall = 1 }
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
      Undo = None
      FollowUp = None }

let private undoTests =
    testList "Rückgängig für den Lauf" [
        test "undoRequest dreht die Richtung in beide Richtungen und behält Zeilen, Beträge und Monat, die Id kommt als Parameter" {
            let run = sentRun [ Written; Written ]
            let id = Guid.NewGuid()
            Expect.equal (undoRequest id run) (monthKey, { run.Request with Direction = FromToBeBudgeted; CommandId = Some id }) "nach Zu verteilen wird aus Zu verteilen"
            let back = { run with Request = { run.Request with Direction = FromToBeBudgeted } }
            Expect.equal (undoRequest id back) (monthKey, { run.Request with Direction = ToToBeBudgeted; CommandId = Some id }) "aus Zu verteilen wird nach Zu verteilen"
        }
        test "Angeboten nur, wenn jede Zeile geschrieben ist, und nicht bei leerem Bericht" {
            Expect.isTrue (undoOffered (sentRun [ Written; Written ])) "alle geschrieben"
            for outcome in [ Failed "weg"; ChangedInYnab; WithdrawnInBb ] do
                Expect.isFalse (undoOffered (sentRun [ Written; outcome ])) $"{outcome}"
            Expect.isFalse (undoOffered { sentRun [ Written; Written ] with Report = reportOf [] }) "leer"
        }
        test "Die Zeilen über dem Knopf: Erfolg mit Rückgängig, Teilfehler mit Gründen, Rückgängig ohne Aktion" {
            let sheetWith run = { openSheet monthKey with Run = Some run }
            Expect.equal (result (sheetWith (sentRun [ Written; Written ]))) (Some (ResultDone ("132,00 € aus 2 Kategorien zurückgenommen", true))) "Erfolg"
            Expect.equal
                (result (sheetWith (sentRun [ Written; Failed "YNAB hat abgelehnt (HTTP 400)" ])))
                (Some (ResultPartial ("1 von 2 zurückgenommen, 92,00 €", [ "Urlaub", "YNAB hat abgelehnt (HTTP 400)" ])))
                "Teilfehler"
            let undone = { sentRun [ Written; Written ] with Undo = Some { (reportOf [ restaurant, -92m, Written; holiday, -40m, Written ]) with ApplicationId = "app-2" } }
            Expect.equal (result (sheetWith undone)) (Some (ResultDone ("Rückgängig: 132,00 € zurück in 2 Kategorien", false))) "zurück"
            Expect.equal (result { openSheet monthKey with Failure = Some (CallRefused "Monat nicht lesbar") }) (Some (ResultRefused "Nicht zurückgenommen: Monat nicht lesbar")) "abgelehnt"
            Expect.equal
                (result { sheetWith (sentRun [ Written; Written ]) with Run = Some { sentRun [ Written; Written ] with FollowUp = Some (CallRefused "Monat nicht lesbar") } })
                (Some (ResultRefused "Nicht zurückgeholt: Monat nicht lesbar"))
                "Rückgängig abgelehnt"
        }
    ]

// Doktrin Punkt 20, Vorbild `moveWays`: Abläufe über mehrere Nachrichten als Aufzählung der Reihenfolgen durch das echte
// `update`. Das Orakel zählt Wirkungen und liest Felder, es rechnet nichts nach.
let private ctxAt (call: int) = { Month = Some month; Fresh = true; Recent = [ restaurant.Id ]; NextCall = call }
let private ctx = ctxAt 1

let private stepsWith (context: BalanceContext) (msgs: Msg list) (start: BalanceSheet option) : BalanceSheet option * BalanceEffect list =
    msgs |> List.fold (fun (sheet, effects) msg -> let next, more = update context msg sheet in next, effects @ more) (start, [])
let private steps = stepsWith ctx

let private sends effects = effects |> List.filter (function SendRun _ -> true | _ -> false) |> List.length
let private undos effects = effects |> List.filter (function SendUndo _ -> true | _ -> false) |> List.length
let private stale effects = effects |> List.contains MonthStale

let private filled = Some { openSheet monthKey with Texts = texts [ restaurant, "92"; holiday, "40" ] }
let private allWrittenReport = reportOf [ restaurant, 92m, Written; holiday, 40m, Written ]
let private partialReport = reportOf [ restaurant, 92m, Written; holiday, 40m, Failed "weg" ]
let private undoReport = { (reportOf [ restaurant, -92m, Written; holiday, -40m, Written ]) with ApplicationId = "app-2" }
let private written = Answered (1, Ok allWrittenReport)

let private flowTests =
    testList "Abläufe" [
        test "Der Auftrag trägt die Zeilen in der Reihenfolge des Sheets, ohne Vorzeichen, nach Zu verteilen" {
            match steps [ Submit ] filled with
            | _, [ SendRun (1, m, request) ] ->
                Expect.equal m monthKey "Monat"
                Expect.equal request { Direction = ToToBeBudgeted; Lines = [ { CategoryId = restaurant.Id; Amount = eur 92m }; { CategoryId = holiday.Id; Amount = eur 40m } ]; CommandId = None } "Zeilen"
            | other -> failtestf "ein Auftrag erwartet: %A" other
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
        test "Lehnt der Server ab, steht der Grund und die Felder bleiben" {
            match steps [ Submit; Answered (1, Error "Monat nicht lesbar") ] filled with
            | Some sheet, effects ->
                Expect.equal sheet.Texts filled.Value.Texts "Felder"
                Expect.isFalse (stale effects) "nichts geschrieben"
                Expect.equal (result sheet) (Some (ResultRefused "Nicht zurückgenommen: Monat nicht lesbar")) "Grund"
            | other -> failtestf "Sheet erwartet: %A" other
        }
        // Review-Fund budgeting-q8m4z: der Abbruch stand als „Nicht zurückgenommen: Ob zurückgenommen wurde, ist
        // unklar …“ da, eine falsche Aussage über Geld.
        test "Bricht das Senden ab, steht gelb, dass es unklar ist, die Felder bleiben, der Monat wird gelesen, der Knopf wartet darauf" {
            // Der Grund endet mit einem Punkt, der Satz hat trotzdem nur einen (infrastructure-wk8wp).
            match steps [ Submit; CallLost (1, "Die Antwort des Servers ließ sich nicht lesen. BB neu laden.") ] filled with
            | Some sheet, effects ->
                Expect.equal (result sheet) (Some (ResultUnclear "Unklar, ob zurückgenommen wurde: Die Antwort des Servers ließ sich nicht lesen. BB neu laden.")) "Ergebnis"
                Expect.equal sheet.Texts filled.Value.Texts "Felder"
                Expect.isTrue (stale effects) "neu lesen"
                Expect.isFalse (submitButton false month sheet).Enabled "gesperrt bis zum Neu-Lesen"
                Expect.isTrue (submitButton true month sheet).Enabled "danach frei"
            | other -> failtestf "Sheet erwartet: %A" other
        }
        // Review-Fund budgeting-q8m4z: „Nicht zurückgeholt: Ob zurückgeholt wurde, ist unklar …“.
        test "Bricht das Rückgängig ab, steht gelb, dass es unklar ist, der Monat wird gelesen, ein zweites Rückgängig gibt es nicht" {
            match stepsWith (ctxAt 2) [ UndoRun; UndoLost (2, "Die Antwort des Servers ließ sich nicht lesen. BB neu laden."); UndoRun ] (fst (steps [ Submit; written ] filled)) with
            | Some sheet, effects ->
                Expect.equal (result sheet) (Some (ResultUnclear "Unklar, ob zurückgeholt wurde: Die Antwort des Servers ließ sich nicht lesen. BB neu laden.")) "Ergebnis"
                Expect.equal (sheet.Run |> Option.bind (fun r -> r.FollowUp)) (Some (CallBroken "Die Antwort des Servers ließ sich nicht lesen. BB neu laden.")) "Grund am Lauf"
                Expect.equal (undos effects) 1 "kein zweites Rückgängig"
                Expect.isTrue (stale effects) "neu lesen"
                Expect.equal sheet.Call BalanceIdle "Knopf frei"
            | other -> failtestf "Sheet erwartet: %A" other
        }
        // budgeting-vk926: rückte der gezeigte Monat weiter, rechnete `update` mit dem neuen Monat aus dem Kontext und
        // schickte den Auftrag an den Monat des Sheets, Beträge aus dem neuen Monat wurden im alten zurückgenommen.
        test "Ist der Monat im Kontext nicht der des Sheets, bleibt jede Eingabe ohne Wirkung und es geht kein Auftrag hinaus" {
            let december = { ctx with Month = Some { month with Month = "2026-12-01" } }
            let active = Some { filled.Value with ActiveRow = Some restaurant.Id }
            for msg in [ TextChanged (food.Id, "5"); FillRest food.Id; Stepped 10m; Submit ] do
                Expect.equal (update december msg active) (active, []) $"%A{msg}"
            let afterRun = fst (steps [ Submit; written ] filled)
            Expect.equal (update december UndoRun afterRun) (afterRun, []) "kein Rückgängig"
            Expect.equal (update december Close active) (None, []) "Schließen geht"
        }
        // budgeting-vk926: eine Antwort an ein geschlossenes Sheet fiel in `discarded` und brachte nur das Neulesen,
        // Ablehnung, Abbruch und Teilfehler erschienen nirgends.
        test "Eine Antwort ohne Sheet meldet die Texte des Sheets, ohne Rückgängig" {
            let unclear verb = $"Unklar, ob {verb} wurde: weg. Der Stand wird neu gelesen."
            for msg, expected in
                [ Answered (1, Error "Monat nicht lesbar"), ResultRefused "Nicht zurückgenommen: Monat nicht lesbar"
                  CallLost (1, "weg"), ResultUnclear (unclear "zurückgenommen")
                  Answered (1, Ok allWrittenReport), ResultDone ("132,00 € aus 2 Kategorien zurückgenommen", false)
                  Answered (1, Ok partialReport), ResultPartial ("1 von 2 zurückgenommen, 92,00 €", [ "Urlaub", "weg" ])
                  UndoAnswered (1, Ok undoReport), ResultDone ("Zurückgeholt: 132,00 € in 2 Kategorien", false)
                  UndoAnswered (1, Ok { undoReport with Lines = [ undoReport.Lines.Head; { undoReport.Lines.[1] with Outcome = Failed "weg" } ] }),
                  ResultPartial ("1 von 2 zurückgeholt, 92,00 €", [ "Urlaub", "weg" ])
                  UndoAnswered (1, Error "abgelehnt"), ResultRefused "Nicht zurückgeholt: abgelehnt"
                  UndoLost (1, "weg"), ResultUnclear (unclear "zurückgeholt") ] do
                let _, effects = update ctx msg None
                Expect.equal (effects |> List.choose (function ReportAfterClose r -> Some r | _ -> None)) [ expected ] $"%A{msg}"
        }
        test "Ohne geladenen Monat wirken nur Antworten und Schließen" {
            let noMonth = { ctx with Month = None }
            let sending, _ = steps [ Submit ] filled
            for msg in [ TextChanged (food.Id, "5"); FillRest food.Id; Stepped 10m; UndoRun ] do
                Expect.equal (update noMonth msg filled) (filled, []) $"%A{msg}"
            Expect.equal (update noMonth Submit filled) (filled, []) "kein Auftrag"
            Expect.isTrue (update noMonth written sending |> fst |> Option.exists (fun s -> s.Run.IsSome)) "Antwort wirkt"
            Expect.equal (update noMonth Close sending) (None, []) "Schließen"
        }
    ]

/// Ein Weg, der im Sheet einen Aufruf startet. `Base` ist das Sheet, in dem der Start möglich ist, frisch geöffnet;
/// `Landed` und `Lost` sind Antwort und Abbruch des Aufrufs mit seiner Nummer. Alle Antworten schreiben etwas.
type private BalanceWay =
    { Name: string
      Base: BalanceSheet option
      Start: Msg
      Landed: int -> Msg
      Lost: int -> Msg
      /// Der Anfang der gelben Zeile nach einem Abbruch.
      Unclear: string
      /// Gibt es den Aufruf je geöffnetem Sheet nur einmal (Rückgängig)?
      Once: bool }

let private balanceWays : BalanceWay list =
    [ { Name = "Senden"
        Base = filled
        Start = Submit
        Landed = fun call -> Answered (call, Ok allWrittenReport)
        Lost = fun call -> CallLost (call, "weg")
        Unclear = "Unklar, ob zurückgenommen wurde"
        Once = false }
      { Name = "Rückgängig"
        Base = fst (steps [ Submit; written ] filled)
        Start = UndoRun
        Landed = fun call -> UndoAnswered (call, Ok undoReport)
        Lost = fun call -> UndoLost (call, "weg")
        Unclear = "Unklar, ob zurückgeholt wurde"
        Once = true } ]

/// Wo die Aufzählung steht, mit eigenem Merker statt der Felder des Sheets: die Nummer des nächsten Aufrufs, die
/// offenen Aufrufe mit dem geöffneten Sheet, zu dem sie gehören, das aktuelle Sheet, die Starts in diesem Sheet und
/// der zuletzt beantwortete Aufruf (für eine späte zweite Antwort).
type private BalanceWalk = { Next: int; Pending: (int * int) list; Opened: int; Started: int; Done: int option }

let private unclearText (shown: BalanceResult option) : string option =
    match shown with
    | Some (ResultUnclear text) -> Some text
    | _ -> None

/// Alle Ereignisse in diesem Zustand: zweiter Tipp, Schließen, wieder Öffnen, Antwort und Abbruch je offenem Aufruf,
/// eine späte Antwort auf einen schon beantworteten.
let private balanceEvents (way: BalanceWay) (sheet: BalanceSheet option) (walk: BalanceWalk) : (string * Msg option) list =
    [ if sheet.IsSome then
          "Start", Some way.Start
          "Schließen", Some Close
      else
          "Öffnen", None
      for call, _ in walk.Pending do
          $"Antwort {call}", Some (way.Landed call)
          $"Abbruch {call}", Some (way.Lost call)
      match walk.Done with
      | Some call -> $"späte Antwort {call}", Some (way.Landed call)
      | None -> () ]

/// Geht alle Folgen bis `depth` ab und prüft jeden Schritt. Gibt zurück, wie viele Aufrufe gestartet wurden.
let private walkBalance (way: BalanceWay) (depth: int) : int =
    let visited = Collections.Generic.HashSet<BalanceSheet option * BalanceWalk> HashIdentity.Structural
    let mutable starts = 0
    let rec go (left: int) (path: string list) (sheet: BalanceSheet option) (walk: BalanceWalk) =
        for name, msg in balanceEvents way sheet walk do
            let path' = name :: path
            let shown = $"{way.Name}: " + String.concat ", " (List.rev path')
            let after, effects, walk' =
                match msg with
                | None -> way.Base, [], { walk with Opened = walk.Opened + 1; Started = 0 }
                | Some msg ->
                    let after, effects = update (ctxAt walk.Next) msg sheet
                    // Neu lesen und die Meldung einer Antwort ohne ihr Sheet (`ReportAfterClose`) sind keine Aufrufe.
                    let outgoing = effects |> List.filter (function SendRun _ | SendUndo _ -> true | _ -> false)
                    Expect.isLessThanOrEqual outgoing.Length 1 $"höchstens ein Aufruf je Nachricht: {shown}"
                    let answeredCall =
                        match msg with
                        | Answered (call, _) | CallLost (call, _)
                        | UndoAnswered (call, _) | UndoLost (call, _) -> Some call
                        | _ -> None
                    let walk' =
                        match outgoing with
                        | [ _ ] ->
                            Expect.isFalse (walk.Pending |> List.exists (fun (_, opened) -> opened = walk.Opened)) $"Doppeltipp: ein zweiter Aufruf, solange einer läuft: {shown}"
                            if way.Once then Expect.equal walk.Started 0 $"nur einmal je Sheet: {shown}"
                            starts <- starts + 1
                            { walk with Next = walk.Next + 1; Pending = (walk.Next, walk.Opened) :: walk.Pending; Started = walk.Started + 1 }
                        | _ -> walk
                    match answeredCall with
                    | Some call ->
                        // Jede Antwort schreibt etwas, jeder Abbruch kann es: der Monat wird immer neu gelesen.
                        Expect.isTrue (stale effects) $"Monat neu lesen: {shown}"
                        let mine = sheet.IsSome && walk.Pending |> List.exists (fun (c, opened) -> c = call && opened = walk.Opened)
                        if mine then
                            Expect.equal (after |> Option.map (fun s -> s.Call)) (Some BalanceIdle) $"Knopf frei nach der Antwort: {shown}"
                            if name.StartsWith "Abbruch" then
                                Expect.isTrue (unclearText (after |> Option.bind result) |> Option.exists (fun t -> t.StartsWith way.Unclear)) $"gelb unklar: {shown}"
                        else
                            Expect.equal after sheet $"fremde Antwort ändert das Sheet nicht: {shown}"
                        after, effects, { walk' with Pending = walk'.Pending |> List.filter (fun (c, _) -> c <> call); Done = Some call }
                    | None -> after, effects, walk'
            ignore effects
            // Design-Review budgeting-q8m4z: während eines Aufrufs verwarf `update` jede Eingabe still, die Felder sahen
            // aber bedienbar aus. Gesperrt (Felder `ReadOnly`, „Rest“ und Schritte gedämpft) genau dann, wenn ein Aufruf
            // dieses geöffneten Sheets offen ist; das Orakel ist der eigene Merker der Aufzählung.
            match after with
            | Some opened ->
                let running = walk'.Pending |> List.exists (fun (_, o) -> o = walk'.Opened)
                Expect.equal (inputsLocked opened) running $"Eingaben gesperrt genau während des eigenen Aufrufs: {shown}"
                if running then
                    let typed, _ = update (ctxAt walk'.Next) (TextChanged (restaurant.Id, "1")) after
                    Expect.equal typed after $"gesperrt verwirft update die Eingabe: {shown}"
            | None -> ()
            if left > 1 && visited.Add((after, walk')) then go (left - 1) path' after walk'
    go depth [] way.Base { Next = 2; Pending = []; Opened = 1; Started = 0; Done = None }
    starts

let private wayTests =
    testList "Senden und Rückgängig in allen Reihenfolgen" [
        for way in balanceWays do
            test $"{way.Name}: Doppeltipp, Schließen und Öffnen, Antwort, Abbruch und späte Antwort in jeder Reihenfolge" {
                let starts = walkBalance way 7
                Expect.isGreaterThan starts 5 "die Aufzählung startet Aufrufe"
            }
    ]

// Öffnen über den Kopf, Monatswechsel und Verlassen der Seite durch das echte `Budget.State.update`. Das Öffnen über
// „Zu tun“ prüft `OverviewTodoTests`.
let private frame : BudgetFrame =
    { CurrentMonth = monthKey; Months = [ monthKey; "2026-12-01" ]; CategoryOrder = []; MonthStartHidden = [] }
let private loaded = { Components.Budget.Types.init () with OnPage = Components.Budget.Types.BudgetPageShown; Frame = Success frame; Month = Success month }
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
        test "Monatswechsel, Verlassen der Seite und Schließen schließen das Sheet, in jeder Reihenfolge mit der Antwort" {
            let written = bm (Answered (1, Ok (reportOf [ restaurant, 92m, Written ])))
            for ending in [ Components.Budget.Types.SelectMonth "2026-12-01"; Components.Budget.Types.PageLeft; bm Close ] do
                for order in [ [ ending; written ]; [ written; ending ] ] do
                    let model = budgetRun ([ openMsg; bm (TextChanged (restaurant.Id, "92")); bm Submit ] @ order) loaded
                    Expect.isNone model.Balance $"%A{order}: zu"
                    Expect.equal model.Freshness Components.Budget.Types.MonthStale $"%A{order}: Monat veraltet"
        }
        test "Eine Antwort nach dem Monatswechsel ändert das Sheet nicht, auch wenn es im neuen Monat wieder offen ist" {
            let december = { month with Month = "2026-12-01" }
            let model =
                budgetRun [ openMsg; bm (TextChanged (restaurant.Id, "92")); bm Submit; Components.Budget.Types.SelectMonth "2026-12-01" ] loaded
            let reopened = budgetRun [ Components.Budget.Types.Loaded (model.MonthGeneration, Ok december); openMsg ] model
            let answered = budgetRun [ bm (Answered (1, Ok (reportOf [ restaurant, 92m, Written ]))) ] reopened
            Expect.isTrue (answered.Balance |> Option.exists (fun s -> s.Month = "2026-12-01" && s.Run.IsNone)) "kein fremder Lauf"
        }
        // Review-Fund budgeting-q8m4z: die Antwort war nur an den Monat gebunden. Senden, Schließen, im selben Monat neu
        // öffnen und wieder senden: die Antwort von Lauf 1 wurde der Bericht von Lauf 2, Rückgängig kehrte Lauf 2 um.
        // Seit budgeting-tzvbs sendet die Seite keinen zweiten Lauf, solange einer läuft (`moveGate`). Die Nummer je Aufruf
        // gilt weiter und steht hier am reinen `Balance.update`.
        test "Eine Antwort gilt nur ihrem Aufruf, auch wenn das Sheet im selben Monat wieder offen ist und neu sendet" {
            let secondSheet = Some { openSheet monthKey with Texts = texts [ holiday, "40" ] }
            let second, _ = stepsWith (ctxAt 2) [ Submit ] secondSheet
            let late, effects = stepsWith (ctxAt 3) [ Answered (1, Ok (reportOf [ restaurant, 92m, Written ])) ] second
            Expect.equal late second "Lauf 2 wartet weiter"
            Expect.isTrue (late |> Option.exists (fun s -> s.Run.IsNone && s.Call <> BalanceIdle)) "ohne fremden Bericht"
            Expect.isTrue (stale effects) "die späte Antwort liest den Monat neu"
            let own, _ = stepsWith (ctxAt 3) [ Answered (2, Ok (reportOf [ holiday, 40m, Written ])) ] late
            Expect.equal
                (own |> Option.bind (fun s -> s.Run) |> Option.map (fun r -> r.Request.Lines |> List.map (fun l -> l.CategoryId), r.Report.Lines |> List.map (fun l -> l.CategoryId)))
                (Some ([ holiday.Id ], [ holiday.Id ]))
                "Lauf 2 bekommt seinen Bericht"
        }
    ]

/// Wie `budgetRun`, dazu die Meldung der letzten Nachricht.
let private budgetSteps (msgs: Components.Budget.Types.Msg list) model =
    msgs |> List.fold (fun (m, _) msg -> let next, _, external = Components.Budget.State.update msg m in next, external) (model, Components.Budget.Types.NoOp)

let private december = { month with Month = "2026-12-01" }
let private decemberFrame : BudgetFrame = { frame with CurrentMonth = "2026-12-01" }

// budgeting-vk926: das Sheet hing an seinem Monat, die Seite rechnete mit dem gezeigten. Rückte der gezeigte Monat über
// den Monatsersten weiter, blieb das Sheet offen, und die Antwort eines geschlossenen Sheets ging verloren.
let private monthTests =
    let openMsg = Components.Budget.Types.OpenBalance
    let bm m = Components.Budget.Types.BalanceMsg m
    let typed = [ openMsg; bm (TextChanged (restaurant.Id, "92")) ]
    let moved = Components.Budget.Types.FrameRefreshed (Ok decemberFrame)
    testList "Sheet und gezeigter Monat" [
        // Regressionstest budgeting-vk926: `FrameRefreshed` rückte den Monat weiter, ohne dass `closesBalance` griff;
        // `Submit` schickte danach Beträge aus Dezember an November.
        test "Rückt der gezeigte Monat über den Monatsersten weiter, schließt das Sheet und kein Auftrag geht an den alten Monat" {
            let opened = budgetRun typed loaded
            let refreshed = budgetRun [ moved ] opened
            let model = budgetRun [ Components.Budget.Types.Loaded (refreshed.MonthGeneration, Ok december); bm Submit ] refreshed
            Expect.isNone model.Balance "zu"
            Expect.equal model.BalanceCalls opened.BalanceCalls "kein assignMany"
        }
        test "Rückt ein Rahmen nach Wiederholen den Monat weiter, schließt das Sheet ebenso" {
            let model = budgetRun (typed @ [ Components.Budget.Types.Load; Components.Budget.Types.FrameLoaded (Ok decemberFrame) ]) loaded
            Expect.isNone model.Balance "zu"
        }
        test "Ein Rahmen, der den gezeigten Monat nicht ändert, lässt das Sheet samt Eingabe und laufendem Aufruf offen" {
            let sending = budgetRun (typed @ [ bm Submit ]) loaded
            let model = budgetRun [ Components.Budget.Types.FrameRefreshed (Ok frame) ] sending
            Expect.equal model.Balance sending.Balance "unverändert offen"
            Expect.isTrue (model.Balance |> Option.exists (fun s -> s.Call <> BalanceIdle)) "Aufruf läuft"
        }
        test "Mit gewähltem vergangenem Monat bleibt das Sheet über den Monatsersten offen" {
            let past = { loaded with Frame = Success decemberFrame; ChosenMonth = Some monthKey }
            let opened = budgetRun typed past
            let model = budgetRun [ Components.Budget.Types.FrameRefreshed (Ok { decemberFrame with CurrentMonth = "2027-01-01" }) ] opened
            Expect.equal model.Balance opened.Balance "offen"
        }
    ]

let private closedAnswerTests =
    let openMsg = Components.Budget.Types.OpenBalance
    let bm m = Components.Budget.Types.BalanceMsg m
    let sending = budgetRun [ openMsg; bm (TextChanged (restaurant.Id, "92")); bm Submit ] loaded
    let call = sending.BalanceCalls
    let toast text tone = Components.Budget.Types.ShowToast (text, tone)
    testList "Antwort nach dem Schließen" [
        // Regressionstest budgeting-vk926: nach dem Schließen während „Zurücknehmen“ fiel die Antwort weg (`NoOp`).
        test "Die Antwort nach Schließen, Monatswechsel, Verlassen der Seite oder weiterrückendem Monat steht in der Leiste" {
            for ending in
                [ bm Close
                  Components.Budget.Types.SelectMonth "2026-12-01"
                  Components.Budget.Types.PageLeft
                  Components.Budget.Types.FrameRefreshed (Ok decemberFrame) ] do
                for answer, expected in
                    [ Answered (call, Error "Monat nicht lesbar"), toast "Nicht zurückgenommen: Monat nicht lesbar" ToastError
                      CallLost (call, "Die Antwort des Servers ließ sich nicht lesen. BB neu laden."),
                      toast "Unklar, ob zurückgenommen wurde: Die Antwort des Servers ließ sich nicht lesen. BB neu laden. Der Stand wird neu gelesen." ToastWarning
                      UndoLost (call, "Die Antwort des Servers ließ sich nicht lesen. BB neu laden."),
                      toast "Unklar, ob zurückgeholt wurde: Die Antwort des Servers ließ sich nicht lesen. BB neu laden. Der Stand wird neu gelesen." ToastWarning
                      Answered (call, Ok (reportOf [ restaurant, 92m, Written; holiday, 40m, Failed "weg" ])),
                      toast "1 von 2 zurückgenommen, 92,00 €: Urlaub: weg" ToastWarning
                      Answered (call, Ok (reportOf [ restaurant, 92m, Written ])), toast "92,00 € aus 1 Kategorie zurückgenommen" ToastSuccess ] do
                    let model, external = budgetSteps [ ending; bm answer ] sending
                    Expect.isNone model.Balance $"%A{ending}: zu"
                    Expect.equal external expected $"%A{ending}, %A{answer}"
        }
        // Review-Fund budgeting-vk926: ohne Sheet stand „Rückgängig: 132,00 € zurück in 2 Kategorien“ in der Leiste,
        // `splitText` ließ oben nur „Rückgängig“ stehen, das liest sich wie der Knopf der Leiste (§7.13).
        test "Die Antwort auf Rückgängig nach dem Schließen nennt oben, was zurückgeholt wurde" {
            let undoing = budgetRun [ bm (Answered (call, Ok (reportOf [ restaurant, 92m, Written; holiday, 40m, Written ]))); bm UndoRun ] sending
            let undoCall = undoing.BalanceCalls
            Expect.notEqual undoCall call "Rückgängig läuft mit eigener Nummer"
            for answer, expected, lines in
                [ UndoAnswered (undoCall, Ok (reportOf [ restaurant, -92m, Written; holiday, -40m, Written ])),
                  toast "Zurückgeholt: 132,00 € in 2 Kategorien" ToastSuccess,
                  ("Zurückgeholt", Some "132,00 € in 2 Kategorien")
                  UndoAnswered (undoCall, Ok (reportOf [ restaurant, -92m, Written ])),
                  toast "Zurückgeholt: 92,00 € in 1 Kategorie" ToastSuccess,
                  ("Zurückgeholt", Some "92,00 € in 1 Kategorie")
                  UndoAnswered (undoCall, Ok (reportOf [ restaurant, -92m, Written; holiday, -40m, Failed "weg" ])),
                  toast "1 von 2 zurückgeholt, 92,00 €: Urlaub: weg" ToastWarning,
                  ("1 von 2 zurückgeholt, 92,00 €", Some "Urlaub: weg") ] do
                let _, external = budgetSteps [ bm Close; bm answer ] undoing
                Expect.equal external expected $"%A{answer}"
                match external with
                | Components.Budget.Types.ShowToast (text, _) -> Expect.equal (FeedbackSlot.splitText text) lines $"Zeilen %A{answer}"
                | other -> failtest $"keine Meldung: %A{other}"
        }
        test "Ist der Inspektor offen, steht die Antwort als Zeile im Sheet" {
            let model, external = budgetSteps [ Components.Budget.Types.SelectCategory food.Id; bm (Answered (call, Error "Monat nicht lesbar")) ] sending
            Expect.equal external Components.Budget.Types.NoOp "nicht in der Leiste"
            Expect.equal
                (model.SheetLine |> Option.map (fun l -> l.Tone, l.Text))
                (Some (Components.Budget.Types.LineError, "Nicht zurückgenommen: Monat nicht lesbar"))
                "Zeile im Sheet"
        }
        test "Die späte Antwort eines früheren Sheets ändert das offene nicht und steht in der Leiste" {
            let second = budgetRun [ bm Close; openMsg; bm (TextChanged (holiday.Id, "40")) ] sending
            let model, external = budgetSteps [ bm (Answered (call, Ok (reportOf [ restaurant, 92m, Written ]))) ] second
            Expect.equal model.Balance second.Balance "offenes Sheet unverändert"
            Expect.equal external (toast "92,00 € aus 1 Kategorie zurückgenommen" ToastSuccess) "in der Leiste"
        }
        test "Eine Antwort an das offene Sheet steht über dem Knopf und nicht zusätzlich in der Leiste" {
            let model, external = budgetSteps [ bm (Answered (call, Error "Monat nicht lesbar")) ] sending
            Expect.equal external Components.Budget.Types.NoOp "keine Meldung"
            Expect.equal (model.Balance |> Option.bind result) (Some (ResultRefused "Nicht zurückgenommen: Monat nicht lesbar")) "über dem Knopf"
        }
    ]

// budgeting-tzvbs (Geld): der Bericht stand erst nach dem Neu-Lesen im Monat, und das Feld Zugewiesen blieb während des
// Aufrufs frei. „+10“ schickte „alt + 10“ absolut hinaus und nahm das Ausgleichen der Kategorie zurück.
let private standTests =
    let openMsg = Components.Budget.Types.OpenBalance
    let bm m = Components.Budget.Types.BalanceMsg m
    /// Restaurant mit Zugewiesen 100 € und Verfügbar 92 €.
    let diner = { restaurant with Assigned = eur 100m }
    let dinerMonth =
        { month with
            Groups = month.Groups |> List.map (fun g -> { g with Categories = g.Categories |> List.map (fun c -> if c.Id = diner.Id then diner else c) }) }
    let takenMonth = Components.Budget.Month.withAssigned diner.Id (eur 8m) dinerMonth
    let start = { loaded with Month = Success dinerMonth }
    let lineOf (oldA: decimal) (newA: decimal) (outcome: LineOutcome) : ApplyLineResult =
        { CategoryId = diner.Id; CategoryName = diner.Name; OldAssigned = eur oldA; NewAssigned = eur newA; Outcome = outcome }
    let reportWith (lines: ApplyLineResult list) : ApplyReport =
        { ApplicationId = "app-1"; Month = monthKey; Lines = lines; ActualToBeBudgeted = None }
    let sending = budgetRun [ openMsg; bm (TextChanged (diner.Id, "92")); bm Submit ] start
    let taken = bm (Answered (1, Ok (reportWith [ lineOf 100m 8m Written ])))
    let plus10 =
        [ Components.Budget.Types.SelectCategory diner.Id
          Components.Budget.Types.AssignTextChanged "+10"
          Components.Budget.Types.AssignFieldLeft ]
    let queued (model: Components.Budget.Types.Model) = model.AssignQueue |> List.map (fun w -> w.CategoryId, w.Assigned.Amount)
    let failedRead (model: Components.Budget.Types.Model) = Components.Budget.Types.Reloaded (model.MonthGeneration, Error "weg")
    let assignedOf (model: Components.Budget.Types.Model) =
        match model.Month with
        | Success m -> m.Groups |> List.collect (fun g -> g.Categories) |> List.find (fun c -> c.Id = diner.Id) |> fun c -> c.Assigned.Amount
        | _ -> failtest "Monat erwartet"
    /// Nach der Antwort: sofort und nach einem gescheiterten Neu-Lesen rechnet „+10“ vom neuen Stand.
    let expectPlus10 (name: string) (expected: decimal) (answered: Components.Budget.Types.Model) =
        Expect.equal (queued (budgetRun plus10 answered)) [ diner.Id, expected ] $"{name}: vor dem Neu-Lesen"
        Expect.equal (queued (budgetRun (failedRead answered :: plus10) answered)) [ diner.Id, expected ] $"{name}: Neu-Lesen gescheitert"
    testList "Der Bericht steht sofort im Monat" [
        test "100 € zugewiesen, 92 € zurückgenommen, dann „+10“: 18 €, nicht 110 €" {
            expectPlus10 "Sheet offen" 18m (budgetRun [ taken ] sending)
            expectPlus10 "Sheet zu" 18m (budgetRun [ bm Close; taken ] sending)
        }
        test "Nach dem Rückgängig rechnet „+10“ wieder von 100 €" {
            // Das Neu-Lesen nach dem Lauf ist da: die Seite zeigt 8 €.
            let answered = budgetRun [ taken ] sending
            let undoing = budgetRun [ Components.Budget.Types.Reloaded (answered.MonthGeneration, Ok takenMonth); bm UndoRun ] answered
            let undone = bm (UndoAnswered (2, Ok (reportWith [ lineOf 8m 100m Written ])))
            expectPlus10 "Sheet offen" 110m (budgetRun [ undone ] undoing)
            expectPlus10 "Sheet zu" 110m (budgetRun [ bm Close; undone ] undoing)
        }
        test "Ein Bericht für einen anderen Monat ändert die gezeigten Zahlen nicht" {
            let moving = budgetRun [ Components.Budget.Types.SelectMonth "2026-12-01" ] sending
            let inDecember = budgetRun [ Components.Budget.Types.Loaded (moving.MonthGeneration, Ok { dinerMonth with Month = "2026-12-01" }) ] moving
            Expect.equal (assignedOf (budgetRun [ taken ] inDecember)) 100m "Dezember bleibt"
        }
        // Der Ausgang ist offen: 100 € oder 8 €. Eine Zuweisung von dort wäre geraten.
        test "Bricht ein Aufruf ab, nimmt das Feld nichts an, bis das Neu-Lesen den Stand bringt" {
            let undoing = budgetRun [ taken; bm UndoRun ] sending
            for name, before, lost in
                [ "Zurücknehmen", sending, CallLost (1, "weg")
                  "Rückgängig", undoing, UndoLost (2, "weg") ] do
                let unclear = budgetRun [ bm lost ] before
                Expect.isSome unclear.Balance $"{name}: das Sheet bleibt mit der gelben Zeile stehen"
                Expect.isEmpty (queued (budgetRun plus10 unclear)) $"{name}: gesperrt"
                Expect.isTrue (Components.Budget.Moves.assignFieldReadOnly unclear) $"{name}: schreibgeschützt"
                Expect.isEmpty (queued (budgetRun (failedRead unclear :: plus10) unclear)) $"{name}: auch nach gescheitertem Neu-Lesen"
                let read = budgetRun [ Components.Budget.Types.Reloaded (unclear.MonthGeneration, Ok dinerMonth) ] unclear
                Expect.equal (queued (budgetRun plus10 read)) [ diner.Id, 110m ] $"{name}: frei auf dem gelesenen Stand"
        }
        // Review-Fund budgeting-tzvbs: der Abbruch traf den gezeigten Monat statt den Monat des Aufrufs. Nach einem
        // Monatswechsel sperrte er das Feld Zugewiesen im neuen Monat.
        test "Bricht ein Aufruf nach dem Wechsel in einen anderen Monat ab, bleibt das Feld dort frei" {
            let moving = budgetRun [ Components.Budget.Types.SelectMonth "2026-12-01" ] sending
            let inDecember = budgetRun [ Components.Budget.Types.Loaded (moving.MonthGeneration, Ok { dinerMonth with Month = "2026-12-01" }) ] moving
            let lost = budgetRun [ bm (CallLost (1, "weg")) ] inDecember
            Expect.notEqual lost.Freshness Components.Budget.Types.MonthUnclear "der Dezember ist nicht unklar"
            Expect.isFalse (Components.Budget.Moves.assignFieldReadOnly lost) "nicht schreibgeschützt"
            Expect.equal (queued (budgetRun plus10 lost)) [ diner.Id, 110m ] "„+10“ geht hinaus"
        }
    ]

// budgeting-wks7m (Geld): nach einem abgebrochenen Aufruf war der Knopf sofort frei. Ein zweiter Tipp vor dem Neu-Lesen ging
// mit neuer Befehls-Id hinaus, der Server rechnet relativ und nahm denselben Betrag noch einmal zurück.
let private lostAnswerTests =
    let openMsg = Components.Budget.Types.OpenBalance
    let bm m = Components.Budget.Types.BalanceMsg m
    let typing = bm (TextChanged (restaurant.Id, "92"))
    let retyped = bm (TextChanged (holiday.Id, "40"))
    let sending = budgetRun [ openMsg; typing; bm Submit ] loaded
    let undoing = budgetRun [ bm (Answered (1, Ok (reportOf [ restaurant, 92m, Written ]))); bm UndoRun ] sending
    let failedRead (model: Components.Budget.Types.Model) = Components.Budget.Types.Reloaded (model.MonthGeneration, Error "weg")
    /// Wie viele Aufrufe `msgs` ab `model` startet.
    let callsAfter msgs (model: Components.Budget.Types.Model) = (budgetRun msgs model).BalanceCalls - model.BalanceCalls
    /// Alle Wege zu einem zweiten Tipp auf Zurücknehmen vor dem Neu-Lesen.
    let secondTries =
        [ "Zurücknehmen, sofort", sending, [ bm (CallLost (1, "weg")) ], []
          "Zurücknehmen, nach neuer Eingabe", sending, [ bm (CallLost (1, "weg")) ], [ retyped ]
          "Zurücknehmen, Sheet neu geöffnet", sending, [ bm (CallLost (1, "weg")) ], [ bm Close; openMsg; typing ]
          "Zurücknehmen, Abbruch bei geschlossenem Sheet", sending, [ bm Close; bm (CallLost (1, "weg")) ], [ openMsg; typing ]
          "Zurücknehmen, gleich nach einem geschriebenen Lauf", sending, [ bm (Answered (1, Ok (reportOf [ restaurant, 92m, Written ]))) ], [ bm Close; openMsg; retyped ]
          "Rückgängig, neue Eingabe", undoing, [ bm (UndoLost (2, "weg")) ], [ retyped ]
          "Rückgängig, Sheet neu geöffnet", undoing, [ bm (UndoLost (2, "weg")) ], [ bm Close; openMsg; retyped ] ]
    testList "Vor und nach dem Neu-Lesen des Monats" [
        test "Vor dem Neu-Lesen und nach einem gescheiterten geht kein zweiter Auftrag hinaus" {
            for name, before, lost, again in secondTries do
                let unclear = budgetRun lost before
                let tries = again @ [ bm Submit; bm Submit ]
                Expect.equal (callsAfter tries unclear) 0 $"{name}: vor dem Neu-Lesen"
                Expect.equal (callsAfter (failedRead unclear :: tries) unclear) 0 $"{name}: Neu-Lesen gescheitert"
        }
        test "Nach gelungenem Neu-Lesen geht wieder genau ein Auftrag hinaus" {
            for name, before, lost, again in secondTries do
                let unclear = budgetRun lost before
                let read = budgetRun [ Components.Budget.Types.Reloaded (unclear.MonthGeneration, Ok month) ] unclear
                Expect.equal (callsAfter (again @ [ bm Submit; bm Submit ]) read) 1 name
        }
        test "Das Sheet nennt die Sperre, bietet nach gescheitertem Neu-Lesen „Neu laden“ und zeigt danach den neuen Stand" {
            // Der verlorene Auftrag hatte geschrieben: Restaurant ist leer, Zu verteilen steht bei -90,90 €.
            let after = Components.Budget.Month.withAssigned restaurant.Id (eur 0m) month
            let waiting = Some "Zurücknehmen geht erst wieder, wenn die Beträge neu geladen sind."
            let hint (model: Components.Budget.Types.Model) =
                match model.Month, model.Balance with
                | Success m, Some sheet -> submitHint (Components.Budget.Month.balanceNamesLock model) m sheet
                | _ -> failtest "Sheet und Monat erwartet"
            let reload (model: Components.Budget.Types.Model) =
                Components.Budget.Month.balanceStaleHint model |> Option.map (fun h -> h.Text, h.Reasons, h.Running)
            let staleText = "Beträge nicht neu gelesen, sie können veraltet sein."
            let lost = budgetRun [ bm (CallLost (1, "weg")) ] sending
            Expect.equal (hint sending) None "während des Aufrufs kein Hinweis"
            Expect.equal (hint lost, reload lost) (waiting, None) "Neu-Lesen läuft"
            let failed = budgetRun [ Components.Budget.Types.Reloaded (lost.MonthGeneration, Error "offline"); retyped ] lost
            Expect.equal (hint failed, reload failed) (waiting, Some (staleText, [ "offline" ], false)) "gescheitert"
            Expect.equal (Components.Budget.Month.pageStaleHint failed) None "die Seite wiederholt den Hinweis nicht"
            Expect.isSome (Components.Budget.Month.pageStaleHint (budgetRun [ bm Close ] failed)) "ohne Sheet steht er auf der Seite"
            let again = budgetRun [ Components.Budget.Types.RereadStale ] failed
            Expect.isSome again.Balance "das Sheet bleibt offen"
            Expect.equal (hint again, reload again) (waiting, Some (staleText, [ "offline" ], true)) "„Neu laden“ läuft"
            let read = budgetRun [ Components.Budget.Types.Reloaded (again.MonthGeneration, Ok after) ] again
            Expect.equal (reload read) None "kein Hinweis mehr"
            Expect.equal (read.Balance |> Option.map (shownCandidates after)) (Some (candidates after)) "Zeilen des neuen Stands"
            Expect.isFalse (candidates after |> List.exists (fun r -> r.CategoryId = restaurant.Id)) "Restaurant ist leer"
            Expect.equal (hint read) None "Sperre weg"
            Expect.equal (read.Balance |> Option.map (fun s -> (submitButton true after s).Label)) (Some "40,00 € zurücknehmen") "nur was noch da ist"
            Expect.equal (callsAfter [ bm Submit ] read) 1 "sendet"
        }
        // Review-Fund budgeting-wks7m: der Satz blitzte bei jedem stillen Neu-Lesen auf, etwa bei der Rückkehr in den Vordergrund.
        test "Ein stilles Neu-Lesen ohne Anlass sperrt kurz, nennt aber keine Störung" {
            let quiet = budgetRun [ openMsg; typing; Components.Budget.Types.QuietReloadRequested ] loaded
            match quiet.Balance with
            | Some sheet ->
                Expect.isFalse (submitButton (Components.Budget.Month.monthIsFresh quiet) month sheet).Enabled "gesperrt"
                Expect.equal (submitHint (Components.Budget.Month.balanceNamesLock quiet) month sheet) None "kein Satz"
                Expect.equal (callsAfter [ bm Submit ] quiet) 0 "sendet nicht"
                let failed = budgetRun [ failedRead quiet ] quiet
                Expect.equal
                    (submitHint (Components.Budget.Month.balanceNamesLock failed) month sheet)
                    (Some "Zurücknehmen geht erst wieder, wenn die Beträge neu geladen sind.")
                    "gescheitert: der Grund steht da"
            | None -> failtest "Sheet erwartet"
        }
        // Review-Fund budgeting-wks7m: „Der Stand wird neu gelesen.“ stand auch nach gescheitertem und gelungenem Neu-Lesen da.
        test "Ein unklarer Ausgang sagt in jedem Stand, wie es um das Neu-Lesen steht, beim Zurücknehmen und beim Rückgängig" {
            let note (model: Components.Budget.Types.Model) =
                model.Balance |> Option.bind (rereadNote (Components.Budget.Month.monthIsFresh model))
            for name, before, lost in [ "Zurücknehmen", sending, CallLost (1, "weg"); "Rückgängig", undoing, UndoLost (2, "weg") ] do
                let unclear = budgetRun [ bm lost ] before
                Expect.isNone (note unclear) $"{name}: noch nicht gelesen"
                Expect.isNone (Components.Budget.Month.balanceStaleHint unclear) $"{name}: liest noch"
                let failed = budgetRun [ failedRead unclear ] unclear
                Expect.isSome (Components.Budget.Month.balanceStaleHint failed) $"{name}: gescheitert, „Neu laden“ im Sheet"
                Expect.isNone (note failed) $"{name}: gescheitert, nicht als geladen gemeldet"
                let read = budgetRun [ Components.Budget.Types.Reloaded (unclear.MonthGeneration, Ok month) ] unclear
                Expect.equal (note read) (Some "Die Beträge sind jetzt neu geladen. Sie zeigen, ob es geklappt hat.") $"{name}: gelesen"
        }
        test "Nach dem Lauf stehen weder Sperre noch „Neu laden“ im Sheet, „Fertig“ geht" {
            let done' = budgetRun [ bm (Answered (1, Ok (reportOf [ restaurant, 92m, Written ]))) ] sending
            let failed = budgetRun [ failedRead done' ] done'
            Expect.equal (Components.Budget.Month.balanceStaleHint failed) None "kein Hinweis"
            match failed.Balance with
            | Some sheet ->
                Expect.equal (submitHint true month sheet) None "keine Sperre"
                Expect.isTrue (submitButton false month sheet).Enabled "Fertig"
            | None -> failtest "Sheet erwartet"
        }
    ]

let private gateTests =
    let openMsg = Components.Budget.Types.OpenBalance
    let bm m = Components.Budget.Types.BalanceMsg m
    let sendsFrom msg model =
        let next, _, external = Components.Budget.State.update msg model
        next.BalanceCalls - (model: Components.Budget.Types.Model).BalanceCalls, next, external
    // Review-Fund budgeting-tzvbs: die gelbe Zeile ging in die Leiste, am Handy unter dem offenen Sheet. Sie steht jetzt im
    // Sheet selbst, auf dem Ergebnisplatz.
    let shownInSheet (model: Components.Budget.Types.Model) (external: Components.Budget.Types.ExternalMsg) =
        external = Components.Budget.Types.NoOp && (model.Balance |> Option.exists (fun s -> s.StartBlocked))
    let withoutNote (sheet: BalanceSheet option) = sheet |> Option.map (fun s -> { s with StartBlocked = false })
    let typed = [ openMsg; bm (TextChanged (restaurant.Id, "92")) ]
    // Eine Zuweisung wartet noch, wenn das Sheet schon offen ist.
    let queue = [ Components.Budget.Types.SelectCategory food.Id; Components.Budget.Types.AssignTextChanged "+1"; Components.Budget.Types.AssignFieldLeft ]
    testList "Start nur bei ruhendem Zuweisen" [
        // budgeting-tzvbs: der Auftrag ging hinaus, während eine absolute Zuweisung unterwegs war (ADR 0078 Punkt 5).
        test "Zurücknehmen und Rückgängig warten auf die Schlange, die Eingaben bleiben stehen" {
            let waiting = (budgetRun queue loaded).AssignQueue
            let afterRun outcome = budgetRun (typed @ [ bm Submit; bm (Answered (1, Ok (reportOf [ restaurant, 92m, outcome ]))) ]) loaded
            for name, start, model in
                [ "Zurücknehmen", Submit, budgetRun typed loaded
                  "Rückgängig", UndoRun, afterRun Written ] do
                let busy = { model with AssignQueue = waiting }
                let sent, next, external = sendsFrom (bm start) busy
                Expect.equal sent 0 $"{name}: kein Auftrag"
                Expect.equal (withoutNote next.Balance) busy.Balance $"{name}: das Sheet bleibt, wie es ist"
                Expect.isTrue (shownInSheet next external) $"{name}: gelbe Zeile im Sheet"
                let sent, _, _ = sendsFrom (bm start) model
                Expect.equal sent 1 $"{name}: bei Ruhe startet es"
        }
        test "Felder, Suche, Rest, Fertig und Schließen hängen nicht an der Schlange" {
            let waiting = (budgetRun queue loaded).AssignQueue
            let busy = { budgetRun typed loaded with AssignQueue = waiting }
            let filled = budgetRun [ bm (TextChanged (holiday.Id, "40")); bm (SearchChanged "url"); bm (FillRest food.Id) ] busy
            Expect.equal (filled.Balance |> Option.map (fun s -> s.Search, s.Texts.Count)) (Some ("url", 3)) "Eingaben"
            Expect.isNone (budgetRun [ bm Close ] busy).Balance "Schließen"
            let finished = { budgetRun (typed @ [ bm Submit; bm (Answered (1, Ok (reportOf [ restaurant, 92m, Written ]))) ]) loaded with AssignQueue = waiting }
            let _, closed, external = sendsFrom (bm Submit) finished
            Expect.equal (closed.Balance, external) (None, Components.Budget.Types.NoOp) "Fertig"
        }
        test "Ein zweiter Lauf startet nicht, solange der erste läuft, auch nach Schließen und Öffnen" {
            let first = budgetRun (typed @ [ bm Submit; bm Close ] @ typed) loaded
            let sent, waiting, external = sendsFrom (bm Submit) first
            Expect.equal sent 0 "wartet"
            Expect.isTrue (shownInSheet waiting external) "gelbe Zeile im Sheet"
            let answered = budgetRun [ bm (Answered (1, Error "abgelehnt")) ] first
            let sent, _, _ = sendsFrom (bm Submit) answered
            Expect.equal sent 1 "nach der Antwort frei"
        }
        // Review-Fund budgeting-tzvbs: ein offener Bericht von Targets anwenden verwarf den Tipp still, der Knopf sah aktiv aus.
        test "Jeder gesperrte Start zeigt die gelbe Zeile im Sheet: laufender Aufruf, wartende Zuweisung, offener Bericht" {
            let preview : TargetPreview =
                { Month = monthKey; Lines = []; Skipped = []; Total = eur 0m; ToBeBudgeted = eur 0m; ToBeBudgetedAfter = eur 0m; CommandId = None }
            let waiting = (budgetRun queue loaded).AssignQueue
            let afterRun outcome = budgetRun (typed @ [ bm Submit; bm (Answered (1, Ok (reportOf [ restaurant, 92m, outcome ]))) ]) loaded
            for name, start, model in
                [ "Zurücknehmen", Submit, budgetRun typed loaded
                  "Rückgängig", UndoRun, afterRun Written ] do
                for reason, busy in
                    [ "laufender Aufruf", { model with CoverPending = Some { Number = 9; ForMonth = monthKey } }
                      "wartende Zuweisung", { model with AssignQueue = waiting }
                      "offener Bericht", { model with Targets = Components.Budget.Types.ApplyFailed (preview, Components.Budget.Types.ApplyLost) } ] do
                    let sent, next, external = sendsFrom (bm start) busy
                    Expect.equal sent 0 $"{name}, {reason}: kein Auftrag"
                    Expect.equal (withoutNote next.Balance) busy.Balance $"{name}, {reason}: Eingaben bleiben stehen"
                    Expect.isTrue (shownInSheet next external) $"{name}, {reason}: gelbe Zeile im Sheet"
                    let typedOn = budgetRun [ bm (TextChanged (holiday.Id, "1")) ] next
                    Expect.isFalse (typedOn.Balance |> Option.exists (fun s -> s.StartBlocked)) $"{name}, {reason}: endet mit der nächsten Aktion"
        }
        // Entscheidung Roman 2026-12-05 (budgeting-vk926): hinaus geht es auch während des Aufrufs.
        test "Monat, Kategorie und Seite lassen sich während des Aufrufs wechseln, das Feld der Kategorie nimmt nichts an" {
            let sending = budgetRun (typed @ [ bm Submit ]) loaded
            Expect.equal (budgetRun [ Components.Budget.Types.SelectMonth "2026-12-01" ] sending).ChosenMonth (Some "2026-12-01") "Monat"
            let onFood = budgetRun [ Components.Budget.Types.SelectCategory food.Id ] sending
            Expect.equal (onFood.Selected |> Option.map (fun s -> s.CategoryId)) (Some food.Id) "Kategorie"
            let tried = budgetRun [ Components.Budget.Types.AssignStepped 10m; Components.Budget.Types.AssignTextChanged "+5"; Components.Budget.Types.AssignFieldLeft ] onFood
            Expect.isEmpty tried.AssignQueue "keine Zuweisung"
            Expect.isTrue (Components.Budget.Moves.assignFieldReadOnly onFood) "schreibgeschützt"
            Expect.isFalse (Components.Budget.Moves.canStartMove onFood) "keine andere Bewegung"
            Expect.isNone (budgetRun [ Components.Budget.Types.CloseInspector ] onFood).Selected "Schließen"
            let away = budgetRun [ Components.Budget.Types.PageLeft ] sending
            Expect.isNone away.Balance "Seite verlassen: das Sheet schließt"
            let back = budgetRun [ Components.Budget.Types.PageEntered ] away
            Expect.isFalse (Components.Budget.Moves.canStartMove back) "zurück auf der Seite: der Aufruf läuft weiter"
            let foreign = budgetRun [ bm (Answered (7, Error "fremd")) ] onFood
            Expect.isTrue (Components.Budget.Moves.assignFieldReadOnly foreign) "eine fremde Antwort gibt nicht frei"
            let answered = budgetRun [ bm (Answered (1, Error "abgelehnt")) ] onFood
            Expect.isFalse (Components.Budget.Moves.assignFieldReadOnly answered) "die eigene Antwort gibt frei"
        }
    ]

// budgeting-vk926: `RecentCounterpartsLoaded` trug keine Nummer, eine ältere Antwort überschrieb eine neuere.
let private recentTests =
    testList "Zuletzt verwendet" [
        // Die Antworten baut der Konstruktor, den auch der Aufruf bekommt (`startRecentRead`, `openBalance`): bände er
        // die Nummer vor dem Hochzählen, verwürfe der Client jede Antwort, und dieser Test würde rot.
        test "Nur die Antwort auf die zuletzt gestartete Abfrage zählt" {
            let selected = budgetRun [ Components.Budget.Types.SelectCategory food.Id ] loaded
            let picker, firstAnswer = Components.Budget.Moves.startRecentRead selected
            let opened, secondAnswer = Components.Budget.State.openBalance picker
            Expect.isSome opened.Balance "Sheet offen"
            let model =
                budgetRun
                    [ (Option.get secondAnswer) (Ok [ holiday.Id ])
                      firstAnswer (Error "weg") ]
                    opened
            Expect.equal model.RecentCounterparts (Success [ holiday.Id ]) "die Liste aus Abfrage 2 bleibt"
        }
        test "Die Antwort auf die Abfrage beim Öffnen des Pickers zählt" {
            let picker, answer = Components.Budget.Moves.startRecentRead loaded
            Expect.equal picker.RecentCounterparts Loading "liest"
            let model = budgetRun [ answer (Ok [ holiday.Id ]) ] picker
            Expect.equal model.RecentCounterparts (Success [ holiday.Id ]) "Ergebnis"
        }
    ]

[<Tests>]
let tests =
    testList "Minus ausgleichen" [ rowTests; statusTests; restTests; submitTests; stepTests; undoTests; flowTests; wayTests; pageTests; monthTests; closedAnswerTests; standTests; lostAnswerTests; gateTests; recentTests ]
