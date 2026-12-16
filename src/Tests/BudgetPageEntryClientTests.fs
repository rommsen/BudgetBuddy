module Tests.BudgetPageEntryClientTests

// budgeting-vksa6, ADR 0101: die Budget-Seite hält den Monat beim Ortswechsel. Wer die Seite von vorn betritt (aus
// Kassenbuch, Übersicht oder Einstellungen), sieht einen geladenen laufenden Monat sofort; er wird still neu gelesen
// (`Reloaded`), danach zieht die Seite mit YNAB nach. Ein anderer geladener Monat weicht wie bisher `Loading`.
// Die Aufrufe hinter `update` liegen in Lambdas und laufen unter .NET nie; gezählt werden die Cmds.

open System
open Expecto
open Shared.Domain
open Shared.Budgeting
open Types
open Components.Budget.Types
open Components.Budget.Month

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private food : BudgetCategory =
    { Id = Guid.Parse "00000000-0000-0000-0000-0000000e5601"
      Name = "Lebensmittel"
      Assigned = eur 300m
      Activity = eur -120m
      Available = eur 180m
      Underfunded = None
      Target = None
      Pause = None; OpenWriteBack = None; TargetInYnab = None; Deactivated = None; CarryoverInYnab = None; ActivityInYnab = None }

let private october = "2026-10-01"
let private november = "2026-11-01"
let private december = "2026-12-01"

/// Ein Monat mit Zu verteilen als Merkmal: daran erkennt der Test, welche Antwort die Seite zeigt.
let private monthWith (key: string) (toBeBudgeted: decimal) : BudgetMonth =
    { Month = key; ToBeBudgeted = eur toBeBudgeted; ToBeBudgetedInYnab = None; MonthOverspent = None; PreviousMonthOverspent = None; MonthOverspentParts = None; PreviousMonthOverspentParts = None; CopiedAt = None; Groups = [ { Name = "Alltag"; Categories = [ food ] } ] }

let private frame : BudgetFrame =
    { CurrentMonth = november
      Months = [ october; november; december ]
      CategoryOrder = []
      MonthStartHidden = [] }

let private update msg model =
    let model', cmd, _ = Components.Budget.State.update msg model
    model', cmd

let private run (msgs: Msg list) (model: Model) : Model =
    msgs |> List.fold (fun current msg -> fst (update msg current)) model

/// Die Seite mit Rahmen und gelesenem November (Zu verteilen 40), danach verlassen (etwa ins Kassenbuch).
let private leftOnNovember : Model =
    let framed = run [ FrameLoaded (Ok frame) ] (init ())
    run [ Loaded (framed.MonthGeneration, Ok (monthWith november 40m)); PageLeft ] framed

/// Dezember gewählt und gelesen, dann verlassen.
let private leftOnDecember : Model =
    let chosen = run [ PageEntered; SelectMonth december ] leftOnNovember
    run [ Loaded (chosen.MonthGeneration, Ok (monthWith december 70m)); PageLeft ] chosen

let private toBeBudgetedOf (model: Model) : decimal option =
    match model.Month with
    | Success month -> Some month.ToBeBudgeted.Amount
    | _ -> None

let private enterTests =
    testList "Betreten mit geladenem Monat" [
        testCase "Der geladene laufende Monat bleibt beim Betreten stehen und wird still neu gelesen" <| fun () ->
            let entered, cmd = update PageEntered leftOnNovember
            Expect.equal entered.Month leftOnNovember.Month "der November steht mit unveränderten Gruppen"
            Expect.equal entered.Freshness MonthStale "bis zur Antwort veraltet"
            Expect.equal entered.MonthGeneration (leftOnNovember.MonthGeneration + 1) "eine neue Abfrage"
            // Stilles Nachlesen, Rahmen und Prüfung der Leiste Monatserster.
            Expect.equal (List.length cmd) 3 "Monat, Rahmen und Prüfung"
            // Gefragt wird der November mit der neuen Generation, die Antwort kommt über `Reloaded`: ein Fehler lässt den
            // Stand stehen statt der Fehlerkarte.
            let enteredFresh, how = Components.Budget.Inspector.enterPage leftOnNovember
            Expect.equal how Components.Budget.Inspector.FreshEntry "von vorn betreten"
            match Components.Budget.State.enterMonthRequest enteredFresh with
            | _, Some (month, answer) ->
                Expect.equal month november "der laufende Monat wird gefragt"
                let reply = Ok (monthWith november 55m)
                Expect.equal (answer reply) (Reloaded (leftOnNovember.MonthGeneration + 1, reply)) "still, über Reloaded, mit der neuen Generation"
            | _, None -> failtest "kein stilles Nachlesen beim Betreten"
            // Der Rahmen bringt kein zweites Lesen und kein `Loading`.
            let framed, frameCmd = update (FrameLoaded (Ok frame)) entered
            Expect.equal framed.Month leftOnNovember.Month "der November steht auch nach dem Rahmen"
            Expect.equal framed.MonthGeneration entered.MonthGeneration "kein zweites Lesen"
            Expect.isEmpty frameCmd "kein Aufruf nach dem Rahmen"
            let read = run [ Reloaded (framed.MonthGeneration, Ok (monthWith november 55m)) ] framed
            Expect.equal (toBeBudgetedOf read) (Some 55m) "die Antwort ersetzt den Stand"
            Expect.equal read.Freshness MonthRead "gelesen"

        testCase "Ist ein anderer Monat geladen, kommt der laufende Monat mit Ladeanzeige" <| fun () ->
            let entered, cmd = update PageEntered leftOnDecember
            Expect.equal entered.Month Loading "Ladeanzeige"
            Expect.isNone entered.ChosenMonth "laufender Monat"
            Expect.equal (List.length cmd) 2 "Rahmen und Prüfung, der Monat folgt dem Rahmen"
            let framed, frameCmd = update (FrameLoaded (Ok frame)) entered
            Expect.equal framed.Month Loading "weiter Ladeanzeige"
            Expect.equal (List.length frameCmd) 1 "jetzt wird der November gelesen"
            let read = run [ Loaded (framed.MonthGeneration, Ok (monthWith november 40m)) ] framed
            Expect.equal (toBeBudgetedOf read) (Some 40m) "November"

        // Zwischen Verlassen und Betreten begann ein neuer Monat: der stehende November ist nicht mehr der laufende.
        testCase "Bringt der Rahmen beim Betreten einen neuen laufenden Monat, wird er mit Ladeanzeige gelesen" <| fun () ->
            let entered = run [ PageEntered ] leftOnNovember
            let rolled = { frame with CurrentMonth = december }
            let framed, cmd = update (FrameLoaded (Ok rolled)) entered
            Expect.equal framed.Month Loading "Ladeanzeige"
            Expect.equal (shownMonth framed) (Some december) "der Dezember wird angesteuert"
            Expect.equal (List.length cmd) 1 "der Dezember wird gelesen"
            let late = run [ Reloaded (entered.MonthGeneration, Ok (monthWith november 55m)) ] framed
            Expect.equal late.Month Loading "die späte Antwort des Novembers zeigt nichts"
            let read = run [ Loaded (framed.MonthGeneration, Ok (monthWith december 70m)) ] late
            Expect.equal (toBeBudgetedOf read) (Some 70m) "Dezember"

        testCase "Scheitert der Rahmen beim Betreten, bleibt der Monat und der Hinweis nennt die Monate" <| fun () ->
            let entered = run [ PageEntered ] leftOnNovember
            let failed, cmd = update (FrameLoaded (Error "Timeout")) entered
            Expect.equal failed.Month leftOnNovember.Month "der November steht"
            Expect.equal failed.StaleMonths (Some (ReadFailed "Timeout")) "Monate nicht neu gelesen"
            Expect.isEmpty cmd "kein zweites Lesen"

        testCase "Scheitert das stille Nachlesen beim Betreten, bleibt der alte Stand und der Hinweis erscheint" <| fun () ->
            let entered = run [ PageEntered; FrameLoaded (Ok frame) ] leftOnNovember
            let failed, cmd, external = Components.Budget.State.update (Reloaded (entered.MonthGeneration, Error "YNAB antwortet nicht")) entered
            Expect.equal failed.Month leftOnNovember.Month "der alte Stand bleibt"
            Expect.equal failed.StaleAmounts (Some (ReadFailed "YNAB antwortet nicht")) "Hinweis mit Grund"
            Expect.equal
                (staleHint failed |> Option.map (fun h -> h.Text))
                (Some "Beträge nicht neu gelesen, sie können veraltet sein.")
                "der Text wie nach jedem gescheiterten Nachlesen"
            Expect.equal external NoOp "kein Toast"
            Expect.isEmpty cmd "kein Nachziehen nach einem Fehler"
    ]

let private syncTests =
    testList "Nachziehen nach dem Betreten" [
        testCase "Nach der Antwort des stillen Nachlesens zieht die Seite den gelesenen Monat genau einmal nach" <| fun () ->
            for frameFirst in [ true; false ] do
                // Ein Hinweis „YNAB-Stand von …“ vom letzten Besuch: das neue Nachziehen beendet ihn.
                let entered = run [ PageEntered ] { leftOnNovember with YnabSync = SyncFailed (november, ReadFailed "alt") }
                let answer = Reloaded (entered.MonthGeneration, Ok (monthWith november 55m))
                let order = if frameFirst then [ FrameLoaded (Ok frame); answer ] else [ answer; FrameLoaded (Ok frame) ]
                let final, cmds =
                    order
                    |> List.fold (fun (model, counts) msg -> let next, cmd = update msg model in next, counts @ [ List.length cmd ]) (entered, [])
                let expected = if frameFirst then [ 0; 1 ] else [ 1; 0 ]
                Expect.equal cmds expected $"ein Aufruf syncBudgetMonth nach der Antwort, keiner nach dem Rahmen (Rahmen zuerst: {frameFirst})"
                Expect.equal final.YnabSync SyncQuiet $"das Nachziehen läuft, der alte Hinweis ist weg (Rahmen zuerst: {frameFirst})"
                // Das Nachziehen gilt dem gelesenen November: seine Antwort „geändert“ tauscht den Monat.
                let synced = run [ MonthSynced (final.MonthGeneration, november, Ok (MonthChanged (monthWith november 65m))) ] final
                Expect.equal (toBeBudgetedOf synced) (Some 65m) $"die Antwort des Nachziehens gilt (Rahmen zuerst: {frameFirst})"
    ]

/// Verfügbar 0, Fehlbetrag 100 von YNAB, 500 zu verteilen.
let private repair : BudgetCategory =
    { food with
        Id = Guid.Parse "00000000-0000-0000-0000-0000000e5602"
        Name = "Reparatur"
        Assigned = eur 200m
        Activity = eur -200m
        Available = eur 0m
        Underfunded = Some (eur 100m)
        Target = Some { Goal = eur 300m; Rhythm = Months 1; Kind = Need; Date = None; NeedsWholeAmount = None; Day = None; CreatedIn = None } }

let private gapMonth : BudgetMonth =
    { Month = november; ToBeBudgeted = eur 500m; ToBeBudgetedInYnab = None; MonthOverspent = None; PreviousMonthOverspent = None; MonthOverspentParts = None; PreviousMonthOverspentParts = None; CopiedAt = None; Groups = [ { Name = "Alltag"; Categories = [ repair; food ] } ] }

let private coverTests =
    testList "Fehlbetrag nach dem Betreten mit geladenem Monat" [
        // Der stehende Monat ist bis zur Antwort des stillen Nachlesens veraltet, auch wenn der Rahmen vorher antwortet
        // oder scheitert. Sonst buchte der Fehlbetrag-Knopf den Betrag vom alten Stand.
        testCase "Der Fehlbetrag-Knopf bucht erst nach der Antwort des stillen Nachlesens, auch wenn der Rahmen vorher kommt" <| fun () ->
            for label, frameAnswer in [ "Rahmen da", Ok frame; "Rahmen gescheitert", Error "Timeout" ] do
                let gapLeft = { leftOnNovember with Month = Success gapMonth }
                let onGap = run [ PageEntered; FrameLoaded frameAnswer; SelectCategory repair.Id ] gapLeft
                let _, before, _ = Components.Budget.State.update CoverMissing onGap
                Expect.equal (List.length before) 0 $"vor der Antwort keine Buchung ({label})"
                let read = run [ Reloaded (onGap.MonthGeneration, Ok gapMonth) ] onGap
                let _, after, _ = Components.Budget.State.update CoverMissing read
                Expect.equal (List.length after) 1 $"nach der Antwort eine Buchung ({label})"
    ]

let private entryActionTests =
    testList "Eintrag aus „Zu tun“ beim Betreten mit geladenem Monat" [
        testCase "Minus ausgleichen öffnet erst nach der Antwort des stillen Nachlesens" <| fun () ->
            for frameFirst in [ true; false ] do
                // Der stehende Stand hat schon ein Minus: das Sheet darf trotzdem nicht auf ihm aufgehen.
                let minusLeft = { leftOnNovember with Month = Success (monthWith november -5m) }
                let entered = run [ EnterWithAction BalanceFromOverview; PageEntered ] minusLeft
                Expect.isNone entered.Balance "nicht auf dem alten Stand"
                let answer = Reloaded (entered.MonthGeneration, Ok (monthWith november -8m))
                let beforeAnswer = if frameFirst then run [ FrameLoaded (Ok frame) ] entered else entered
                Expect.isNone beforeAnswer.Balance $"vor der Antwort zu (Rahmen zuerst: {frameFirst})"
                Expect.equal beforeAnswer.EntryAction (Some BalanceFromOverview) $"der Eintrag wartet (Rahmen zuerst: {frameFirst})"
                let answered = run [ answer ] beforeAnswer
                Expect.equal (answered.Balance |> Option.map (fun s -> s.Month)) (Some november) $"nach der Antwort offen (Rahmen zuerst: {frameFirst})"
                Expect.isNone answered.EntryAction $"verbraucht (Rahmen zuerst: {frameFirst})"

        testCase "Scheitert das stille Nachlesen, verfällt der Eintrag" <| fun () ->
            let minusLeft = { leftOnNovember with Month = Success (monthWith november -5m) }
            let entered = run [ EnterWithAction BalanceFromOverview; PageEntered; FrameLoaded (Ok frame) ] minusLeft
            let failed = run [ Reloaded (entered.MonthGeneration, Error "weg") ] entered
            Expect.isNone failed.Balance "kein Sheet"
            Expect.isNone failed.EntryAction "verfallen"
            let later = run [ Reloaded (failed.MonthGeneration, Ok (monthWith november -8m)) ] failed
            Expect.isNone later.Balance "auch ein späteres Lesen öffnet nichts"
    ]

// ============================================
// Aufzählung aller Reihenfolgen (Doktrin Punkt 20)
// ============================================

/// Was die Aufzählung selbst weiß. Sie glaubt nicht dem Code, den der Test prüft: den angesteuerten Monat leitet sie
/// aus den Nachrichten ab. Aus dem Modell liest sie nur die Generation, die ein gestartetes Lesen trägt, und beim
/// Betreten, ob ein Monat geladen war.
type private WalkState = {
    /// Der laufende Monat aus dem zuletzt angekommenen Rahmen.
    Current: string
    /// Der per Monatswahl-Tipp gewählte Monat, wenn er nicht der laufende ist. „Seite da“ setzt ihn zurück.
    Chosen: string option
    /// Der Monat, den die Seite zeigen soll: der gewählte, sonst der laufende.
    Target: string
    /// Gestartete, noch unbeantwortete Lesen: Generation und Monat. Höchstens drei, das älteste fällt heraus.
    Pending: (int * string) list
    /// Beantwortete Lesen, nach denen das Nachziehen starten kann. Höchstens zwei.
    Answered: (int * string) list
    /// Die Generation des zuletzt gestarteten Lesens.
    Latest: int
    /// Seit dem Betreten mit stehendem laufendem Monat kam keine gültige Antwort eines Lesens dieses Monats: der stehende
    /// Stand ist veraltet, der Fehlbetrag-Knopf darf nicht von ihm buchen.
    EntryReadOpen: bool
}

let private take (count: int) (items: 'T list) : 'T list = items |> List.truncate count

/// Merkmal einer Antwort des Lesens: Zu verteilen = Generation. Das Nachziehen trägt 1000 + Generation.
let private readAnswer (generation: int) (month: string) = monthWith month (decimal generation)
let private syncAnswer (generation: int) (month: string) = monthWith month (1000m + decimal generation)

/// Der Rahmen, nachdem der Dezember begonnen hat.
let private rolledFrame : BudgetFrame = { frame with CurrentMonth = december }

let private frameFor (current: string) : BudgetFrame = if current = december then rolledFrame else frame

let private events (model: Model) (state: WalkState) : (string * Msg) list =
    [ "Seite da", PageEntered
      "Seite weg", PageLeft
      "November", SelectMonth november
      "Dezember", SelectMonth december
      "Rahmen", FrameLoaded (Ok (frameFor state.Current))
      // Ein Monat rückt nur vorwärts: der neue laufende Monat kommt höchstens einmal.
      if state.Current = november then "Rahmen neuer Monat", FrameLoaded (Ok rolledFrame)
      "Rahmen gescheitert", FrameLoaded (Error "Timeout")
      // „Wiederholen“ steht nur auf der Fehlerkarte.
      match model.Month with
      | Failure _ -> "Wiederholen", Load
      | _ -> ()
      for generation, month in state.Pending do
          $"Gelesen {month} #{generation}", Loaded (generation, Ok (readAnswer generation month))
          $"Lesen gescheitert {month} #{generation}", Loaded (generation, Error "weg")
          $"Still gelesen {month} #{generation}", Reloaded (generation, Ok (readAnswer generation month))
          $"Nachlesen gescheitert {month} #{generation}", Reloaded (generation, Error "weg")
      for generation, month in state.Answered do
          $"Sync geändert {month} #{generation}", MonthSynced (generation, month, Ok (MonthChanged (syncAnswer generation month)))
          $"Sync gescheitert {month} #{generation}", MonthSynced (generation, month, Error "weg") ]

/// Der Zustand der Aufzählung nach der Nachricht. Ein gestartetes Lesen erkennt sie an der gestiegenen Generation, sein
/// Monat ist der, den das Cmd fragt (`shownMonth`).
let private advance (msg: Msg) (before: Model) (after: Model) (state: WalkState) : WalkState =
    let current =
        match msg with
        | FrameLoaded (Ok received) -> received.CurrentMonth
        | _ -> state.Current
    let chosen =
        match msg with
        | PageEntered -> None
        | SelectMonth month -> if month = current then None else Some month
        | _ -> state.Chosen
    let target = chosen |> Option.defaultValue current
    let answered (generation: int) = state.Pending |> List.filter (fun (g, _) -> g <> generation)
    let validAnswer (generation: int) =
        generation = state.Latest && (state.Pending |> List.exists (fun (g, m) -> g = generation && m = state.Target))
    let entryReadOpen =
        match msg with
        | PageEntered ->
            match before.Month with
            | Success month -> month.Month = current
            | _ -> false
        | Loaded (generation, Ok _)
        | Reloaded (generation, Ok _) when validAnswer generation -> false
        | _ -> state.EntryReadOpen && target = state.Target
    let state' =
        match msg with
        | Loaded (generation, Ok _)
        | Reloaded (generation, Ok _) ->
            let month = state.Pending |> List.find (fun (g, _) -> g = generation) |> snd
            { state with Pending = answered generation; Answered = take 2 ((generation, month) :: state.Answered) }
        | Loaded (generation, Error _)
        | Reloaded (generation, Error _) -> { state with Pending = answered generation }
        | MonthSynced (generation, _, _) -> { state with Answered = state.Answered |> List.filter (fun (g, _) -> g <> generation) }
        | _ -> state
    let started =
        if after.MonthGeneration > before.MonthGeneration then
            match shownMonth after with
            | Some month -> { state' with Pending = take 3 ((after.MonthGeneration, month) :: state'.Pending); Latest = after.MonthGeneration }
            | None -> { state' with Latest = after.MonthGeneration }
        else
            state'
    { started with Current = current; Chosen = chosen; Target = target; EntryReadOpen = entryReadOpen }

/// Was das Orakel gezählt hat: ohne genug Treffer je Fall prüfte die Aufzählung nur einen Weg.
type private Seen =
    | LeftMonthAnswer
    | ValidRead
    | ValidSync
    | KeptOnEntry
    | LoadingOnEntry
    | FailedQuietRead
    | FailedRead
    | StaleUntilAnswer

let private check (path: string list) (msg: Msg) (before: Model) (after: Model) (state: WalkState) (state': WalkState) : Seen option =
    let shownPath = String.concat ", " (List.rev path)
    Expect.equal (shownMonth after) (Some state'.Target) $"die Seite steuert den richtigen Monat an: {shownPath}"
    // Gültig ist nur die Antwort auf das zuletzt gestartete Lesen für den angesteuerten Monat. Jede andere gehört zu
    // einem verlassenen Monat oder zu einem früheren Besuch (November, Dezember, November) und ändert nichts.
    let answerFor (generation: int) (month: string) (valid: unit -> Seen option) =
        if month <> state.Target || generation <> state.Latest then
            Expect.equal after.Month before.Month $"eine Antwort für einen verlassenen Monat ändert nichts: {shownPath}"
            Some LeftMonthAnswer
        else valid ()
    match msg with
    | PageEntered ->
        match before.Month with
        | Success month when month.Month = state.Current ->
            Expect.equal after.Month before.Month $"der geladene laufende Monat bleibt stehen: {shownPath}"
            Some KeptOnEntry
        | Success _ ->
            Expect.equal after.Month Loading $"ein anderer Monat weicht der Ladeanzeige: {shownPath}"
            Some LoadingOnEntry
        | _ -> None
    | Loaded (generation, Ok _)
    | Reloaded (generation, Ok _) ->
        let month = state.Pending |> List.find (fun (g, _) -> g = generation) |> snd
        answerFor generation month (fun () ->
            Expect.equal (after.Month |> function Success m -> Some (m.Month, m.ToBeBudgeted.Amount) | _ -> None) (Some (month, decimal generation)) $"die gültige Antwort steht da: {shownPath}"
            Some ValidRead)
    | Loaded (generation, Error _) ->
        let month = state.Pending |> List.find (fun (g, _) -> g = generation) |> snd
        answerFor generation month (fun () ->
            Expect.equal after.Month (Failure "weg") $"das gescheiterte Lesen zeigt die Fehlerkarte: {shownPath}"
            Some FailedRead)
    | Reloaded (generation, Error _) ->
        let month = state.Pending |> List.find (fun (g, _) -> g = generation) |> snd
        answerFor generation month (fun () ->
            match before.Month with
            | Success shown when shown.Month = month ->
                Expect.equal after.Month before.Month $"der alte Stand bleibt nach gescheitertem Nachlesen: {shownPath}"
                Expect.equal after.StaleAmounts (Some (ReadFailed "weg")) $"Hinweis „Beträge nicht neu gelesen“: {shownPath}"
                Some FailedQuietRead
            | _ -> None)
    | MonthSynced (generation, month, Ok (MonthChanged _)) ->
        answerFor generation month (fun () ->
            Expect.equal (toBeBudgetedOf after) (Some (1000m + decimal generation)) $"das gültige Nachziehen tauscht den Monat: {shownPath}"
            Some ValidSync)
    | MonthSynced (generation, month, _) -> answerFor generation month (fun () -> None)
    | _ -> None

/// Nach jeder Nachricht: Steht der beim Betreten gehaltene Monat noch ohne gültige Antwort seines Lesens, ist er veraltet
/// (`MonthStale`), auch wenn der Rahmen vorher antwortet oder scheitert. Sonst buchte `CoverMissing` vom alten Stand.
let private checkStale (path: string list) (after: Model) (state': WalkState) : Seen option =
    match after.Month with
    | Success shown when state'.EntryReadOpen && shown.Month = state'.Target ->
        let shownPath = String.concat ", " (List.rev path)
        Expect.equal after.Freshness MonthStale $"der gehaltene Monat bleibt bis zur Antwort veraltet: {shownPath}"
        Some StaleUntilAnswer
    | _ -> None

/// Geht alle Folgen bis `depth` ab. Ein Zustand, der schon mit gleicher oder größerer Resttiefe besucht wurde, bringt
/// nichts Neues. Gibt zurück, wie viele Schritte geprüft wurden und wie oft jeder Fall des Orakels lief.
let private walk (depth: int) (start: Model) : int * Map<Seen, int> =
    let visited = Collections.Generic.Dictionary<Model * WalkState, int> HashIdentity.Structural
    let mutable steps = 0
    let mutable counts = Map.empty
    let count (seen: Seen option) =
        match seen with
        | Some seen -> counts <- counts |> Map.change seen (fun n -> Some ((defaultArg n 0) + 1))
        | None -> ()
    let rec go (left: int) (path: string list) (model: Model) (state: WalkState) =
        for name, msg in events model state do
            let after, _ = update msg model
            let state' = advance msg model after state
            let path' = name :: path
            steps <- steps + 1
            count (check path' msg model after state state')
            count (checkStale path' after state')
            let seen, deepest = visited.TryGetValue((after, state'))
            if left > 1 && not (seen && deepest >= left - 1) then
                visited[(after, state')] <- left - 1
                go (left - 1) path' after state'
    let initial =
        { Current = november
          Chosen = None
          Target = november
          Pending = []
          Answered = [ start.MonthGeneration, november ]
          Latest = start.MonthGeneration
          EntryReadOpen = false }
    go depth [] start initial
    steps, counts

let private orderTests =
    testList "Reihenfolgen von Betreten, Verlassen, Monatswahl, Rahmen, Lesen und Nachziehen" [
        testCase "Alle Folgen bis Tiefe 8: keine zeigt eine Antwort für einen verlassenen Monat" <| fun () ->
            let steps, counts = walk 8 leftOnNovember
            let count seen = counts |> Map.tryFind seen |> Option.defaultValue 0
            // Gemessen am 2026-12-05 (rund 5 s): 1396926 Schritte, verlassen oder überholt 623632, gültig gelesen 109940,
            // gültig nachgezogen 7688, stehend betreten 29027, mit Ladeanzeige betreten 8534, Nachlesen gescheitert 12435,
            // Lesen gescheitert 54970, gehaltener Monat vor der Antwort 168751.
            Expect.isGreaterThan steps 200000 "geprüfte Schritte"
            Expect.isGreaterThan (count LeftMonthAnswer) 10000 "Antworten für einen verlassenen Monat"
            Expect.isGreaterThan (count ValidRead) 10000 "gültige Antworten des Lesens"
            Expect.isGreaterThan (count ValidSync) 1000 "gültige Antworten des Nachziehens"
            Expect.isGreaterThan (count KeptOnEntry) 10000 "Betreten mit stehendem Monat"
            Expect.isGreaterThan (count LoadingOnEntry) 1000 "Betreten mit anderem Monat"
            Expect.isGreaterThan (count FailedQuietRead) 1000 "gescheitertes Nachlesen"
            Expect.isGreaterThan (count FailedRead) 1000 "gescheitertes Lesen"
            Expect.isGreaterThan (count StaleUntilAnswer) 1000 "gehaltener Monat vor der Antwort"
    ]

[<Tests>]
let tests =
    testList "Budget-Seite hält den Monat beim Betreten (Client)" [ enterTests; syncTests; coverTests; entryActionTests; orderTests ]
