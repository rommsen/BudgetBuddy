module LedgerRuleChoiceClientTests

// categorization-gkrpn, ADR 0128: auf eine Karte im Durchgehen passen mehrere Regeln mit verschiedenen Kategorien, Roman wählt
// eine. Erst setzt BB die Kategorie, dann merkt es den Vorrang; „Rückgängig“ geht umgekehrt. Die Abläufe laufen durch das echte
// `update` gegen einen Server im Speicher (`Server`), jede Antwort kommt über den echten Cmd zurück ins `update`.

open System
open Expecto
open Fable.Remoting.Client
open Shared.Domain
open Types
open Components.Ledger.Types
open Components.Ledger.EntryRules

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private categoryNo (n: int) = YnabCategoryId (Guid.Parse $"0195c400-0000-7000-8000-{n:D12}")
let private guidOf (YnabCategoryId g) = g
let private garden, private food, private leisure = categoryNo 1, categoryNo 2, categoryNo 3

let private categories : YnabCategory list =
    [ { Id = garden; Name = "Haus & Garten"; GroupName = "Wohnen"; Available = Some (eur 84.2m) }
      { Id = food; Name = "Essen/Einkaufen"; GroupName = "Alltag"; Available = Some (eur 120m) }
      { Id = leisure; Name = "Freizeit"; GroupName = "Alltag"; Available = None } ]

let private rule (n: int) (name: string) (category: YnabCategoryId) : ConflictingRule =
    { RuleId = RuleId (Guid.Parse $"0195c410-0000-7000-8000-{n:D12}"); RuleName = name; CategoryId = category; CategoryName = $"Alter Name {n}" }

let private diy, private market, private sport = rule 1 "Baumarkt" garden, rule 2 "Markt" food, rule 3 "Sport" leisure

let private entryOf (n: int) (payee: string) : LedgerEntryView =
    { UserName = None; Id = Guid.Parse $"0195f900-0000-7000-8000-{n:D12}"
      AccountId = Guid.Parse "0195e900-0000-7000-8000-000000000001"
      Date = DateTime(2026, 12, n)
      Amount = eur -37.9m
      Payee = Some payee
      Memo = None
      CategoryName = None
      CategoryId = None
      CategoryGroupName = None
      Reconciled = false
      SplitCategoryGroupNames = Map.empty
      Splits = []
      Origin = ImportedFromComdirect
      Removal = None
      NeedsReview = true
      Flag = NoFlag
      OpenQuestion = None
      IsTransfer = false
      TransferAccountId = None
      AmountLockReason = None
      SplitLockReason = None
      ExternalLinks = []
      PossibleDuplicate = None; CategoryFromOrderId = false; ReplacedCounterpartDate = None }

let private first = entryOf 3 "Baumarkt Nord"
let private second = entryOf 2 "Baumarkt Süd"
let private third = entryOf 1 "Bäckerei"

let private conflictOf (rules: ConflictingRule list) (winner: RuleId option) (entry: LedgerEntryView) : EntryRuleConflict =
    { EntryId = entry.Id; Rules = rules; Winner = winner }

// ============================================
// Ein Server im Speicher
// ============================================

/// Was mit einem Aufruf geschieht. Verloren heißt: der Client bekommt keine Antwort, ob sie ankam, weiß er nicht.
type private Fate =
    | Arrives
    | Refused
    | LostAfter
    | LostBefore

type private Server() =
    member val Categories : Map<Guid, YnabCategoryId> = Map.empty with get, set
    member val Precedences : RulePrecedence list = [] with get, set
    /// Die Aufrufe in der Reihenfolge, in der sie hinausgingen.
    member val Calls = ResizeArray<string>()
    /// Der Ausgang der nächsten schreibenden Aufrufe; danach kommt alles an.
    member val Fates : Fate list = [] with get, set
    member val ReadFails = false with get, set
    /// Das Nachlesen der Karte nach einem Abbruch scheitert auch.
    member val RereadFails = false with get, set
    /// Der Payee, den Roman inzwischen gesetzt hat.
    member val Payees : Map<Guid, string> = Map.empty with get, set
    member server.Next () =
        match server.Fates with
        | fate :: rest ->
            server.Fates <- rest
            fate
        | [] -> Arrives

let private lost () : exn = ProxyRequestException ({ StatusCode = 0; ResponseBody = "" }, "x", "") :> exn

/// Ein schreibender Aufruf: `apply` ändert den Server.
let private write (server: Server) (name: string) (refusal: 'e) (apply: unit -> 'a) : Async<Result<'a, 'e>> =
    async {
        server.Calls.Add name
        match server.Next () with
        | Arrives -> return Ok (apply ())
        | Refused -> return Error refusal
        | LostBefore -> return raise (lost ())
        | LostAfter ->
            apply () |> ignore
            return raise (lost ())
    }

let private sentBy (cmd: Elmish.Cmd<Msg>) : Msg list =
    let sent = ResizeArray<Msg>()
    for sub in cmd do
        try sub sent.Add with _ -> ()
    List.ofSeq sent

/// Die eine Antwort eines Cmds, der den Server fragt.
let private answerOf (cmd: Elmish.Cmd<Msg>) : Msg list = [ Tests.CmdTiming.firstDispatchedAfter 5000 cmd |> fst ]

let private serverEntry (server: Server) (entry: LedgerEntryView) : LedgerEntryView =
    let entry = { entry with Payee = server.Payees |> Map.tryFind entry.Id |> Option.orElse entry.Payee }
    match server.Categories |> Map.tryFind entry.Id with
    | Some id ->
        let category = categories |> List.find (fun c -> c.Id = id)
        { entry with CategoryId = Some (guidOf id); CategoryName = Some category.Name; CategoryGroupName = Some category.GroupName }
    | None -> entry

let private setCategory (server: Server) (name: string) (entryId: Guid) (category: YnabCategoryId option) : Async<Result<CategoryChangeOutcome, string>> =
    write server name "Datenbankfehler" (fun () ->
        let before = server.Categories |> Map.tryFind entryId
        server.Categories <- server.Categories |> Map.change entryId (fun _ -> category)
        { Previous = before |> Option.map (fun id -> { CategoryId = id; CategoryName = "vorher" })
          Change = if before = category then CategoryUnchanged else CategoryChanged
          PreviousTransferAccountId = None; LinkedCounterpartDate = None; ChangedEntries = None })

let private storageFailure = RulesError.DatabaseError ("set_precedence", "BB konnte die Regeln nicht speichern.")

let private pairWinnerCategory (winner: RuleId) : YnabCategoryId option =
    [ diy; market; sport ] |> List.tryFind (fun r -> r.RuleId = winner) |> Option.map (fun r -> r.CategoryId)

/// Die Paare zwischen `winner` und `losers` und die übrigen. Eigene Rechnung: mit der aus `EntryRules` bestätigte der Server deren Fehler.
let private splitPairs (winner: RuleId) (losers: RuleId list) (all: RulePrecedence list) : RulePrecedence list * RulePrecedence list =
    let pairs = set [ for loser in losers do yield! [ winner, loser; loser, winner ] ]
    all |> List.partition (fun p -> pairs.Contains (p.Winner, p.Loser))

/// Die Antworten des Servers auf eine Nachricht, über die echten Cmds, soweit sie ohne Proxy gehen.
let private answers (server: Server) (queue: LedgerEntryView list) (conflicts: EntryRuleConflict list) (model: Model) (msg: Msg) : Msg list =
    match msg with
    | RunSetEntryCategory (id, category) ->
        answerOf (Client.Retry.sending (setCategory server "Kategorie" id) category (fun result -> EntryCategorySet (id, category, result)))
    | RunUndoCategory (id, previous) ->
        let category = previous |> Option.map (fun p -> p.CategoryId)
        answerOf (Client.Retry.sending (setCategory server "Kategorie zurück" id) category (fun result -> EntryCategoryRestored (id, previous, result)))
    | RunSetRulePrecedence (id, winner, losers, before) ->
        let read () = async { return if server.ReadFails then raise (lost ()) else server.Precedences }
        let set (winner: RuleId, losers: RuleId list) =
            if server.Categories |> Map.tryFind id <> (pairWinnerCategory winner) then failtest "Vorrang ohne die Kategorie des Gewinners"
            write server "Vorrang" storageFailure (fun () ->
                let previous, others = splitPairs winner losers server.Precedences
                server.Precedences <- (losers |> List.map (fun l -> { Winner = winner; Loser = l })) @ others
                previous)
        answerOf (Components.Ledger.State.setRulePrecedenceCmd read set (id, winner, losers, before))
    | RunUndoRulePrecedence (id, request) ->
        let undo (request: PrecedenceUndo) =
            // Dieselbe Prüfung wie der echte Server: fremde Paare lehnt er ab.
            Expect.isOk (Server.Validation.validatePrecedenceUndo request) "der frühere Stand nennt nur die Paare der Wahl"
            write server "Vorrang zurück" storageFailure (fun () ->
                server.Precedences <- request.Previous @ snd (splitPairs request.Winner request.Losers server.Precedences))
        answerOf (Components.Ledger.State.undoRulePrecedenceCmd undo (id, request))
    | RunReviewConfirm id ->
        [ ReviewConfirmed (id, Ok { Previous = { IsApproved = false; ClearedState = ReviewUncleared }; Change = ReviewMarkChanged }) ]
    | RunReviewRefresh id | RunRefreshEntry id ->
        let fresh = queue |> List.tryFind (fun e -> e.Id = id) |> Option.map (serverEntry server)
        if (reviewCardOf model |> Option.exists (fun card -> card.Id = id)) then
            [ Components.Ledger.State.reviewRefreshAnswer model id (if server.RereadFails then Error "keine Verbindung zum Server" else Ok fresh) ]
        else []
    | RunLoadReviewQueue generation ->
        let waiting = conflicts |> List.filter (fun c -> not (server.Categories.ContainsKey c.EntryId))
        [ ReviewQueueLoaded (generation, waiting, Ok (queue |> List.map (serverEntry server))) ]
    | _ -> []

/// Ein Schritt ohne Folgen: das Modell, was hinausgeht und was nach außen gemeldet wird.
let private send (msg: Msg) (model: Model) : Model * Msg list * ExternalMsg =
    let model', cmd, external = Components.Ledger.State.update msg model
    model', sentBy cmd, external

/// Das Durchgehen mit Server: `step` schickt eine Nachricht, danach antwortet der Server, bis nichts mehr läuft.
type private Walk(server: Server, queue: LedgerEntryView list, conflicts: EntryRuleConflict list) =
    let externals = ResizeArray<ExternalMsg>()
    let sentAll = ResizeArray<Msg>()
    let mutable model =
        { fst (Components.Ledger.State.init ()) with Users = withLena; Categories = Success categories; DetailForm = DetailSheet }
    let mutable open' : Msg list = []
    member _.Model = model
    member _.Server = server
    member _.Externals = List.ofSeq externals
    /// Alles, was hinausging, seit der letzten Abfrage.
    member _.TakeSent () =
        let sent = List.ofSeq sentAll
        sentAll.Clear ()
        sent
    /// Die nächste ausstehende Nachricht an den Server, ohne sie zu beantworten.
    member _.Open = open'
    /// Nur der Schritt: was er auslöst, bleibt offen.
    member _.Start (msg: Msg) =
        let next, sent, external = send msg model
        model <- next
        if external <> NoOp then externals.Add external
        sentAll.AddRange sent
        open' <- open' @ sent
    /// Der Server beantwortet die erste offene Nachricht.
    member walk.AnswerOne () =
        match open' with
        | msg :: rest ->
            open' <- rest
            for answer in answers server queue conflicts model msg do walk.Start answer
        | [] -> ()
    member walk.Settle () =
        let mutable turns = 0
        while not (List.isEmpty open') do
            turns <- turns + 1
            if turns > 500 then failtest "Der Ablauf endet nicht"
            walk.AnswerOne ()
    member walk.Step (msg: Msg) =
        walk.Start msg
        walk.Settle ()

let private walking (queue: LedgerEntryView list) (conflicts: EntryRuleConflict list) (precedences: RulePrecedence list) : Walk =
    let server = Server(Precedences = precedences)
    let walk = Walk(server, queue, conflicts)
    walk.Step ReviewOpened
    walk

let private pair = [ diy; market ]
/// Die Frage auf der ersten Karte, ohne gespeicherten Vorrang.
let private cardOf (rules: ConflictingRule list) : CardConflict =
    { EntryId = first.Id; Subject = entrySubject first; Rules = rules; Standing = None }
let private marketWins = { Winner = market.RuleId; Loser = diy.RuleId }
let private diyWins = { Winner = diy.RuleId; Loser = market.RuleId }

/// Die Frage auf der Karte: die Regeln in ihrer Reihenfolge, `[]` ohne Frage.
let private asked (walk: Walk) : string list =
    reviewCardOf walk.Model
    |> Option.bind (cardConflictFor walk.Model)
    |> Option.map (fun conflict -> conflict.Rules |> List.map (fun r -> r.RuleName))
    |> Option.defaultValue []

/// Welche Regel die Karte als „gewinnt zurzeit“ nennt.
let private standing (walk: Walk) : string option =
    reviewCardOf walk.Model
    |> Option.bind (cardConflictFor walk.Model)
    |> Option.bind (fun conflict -> conflict.Rules |> List.tryFind (fun r -> Some r.RuleId = conflict.Standing))
    |> Option.map (fun r -> r.RuleName)

/// Tippt auf die Regel dieses Namens, über die Knöpfe der Karte.
let private tap (name: string) (walk: Walk) : Msg =
    let card = reviewCardOf walk.Model |> Option.get
    cardConflictFor walk.Model card
    |> Option.map (conflictOptions categories)
    |> Option.defaultValue []
    |> List.pick (fun (_, detail, choice) -> if detail = $"Regel „{name}“" then Some (StartRuleChoice choice) else None)

let private stepOf (walk: Walk) (entry: LedgerEntryView) : RuleChoiceStep option =
    walk.Model.RuleChoices |> Map.tryFind entry.Id |> Option.map (fun c -> c.Step)

let private footOf (walk: Walk) =
    walk.Model.Review |> Option.bind (fun r -> r.Last) |> Option.map (fun last -> let line = reviewLastLine last in line.Tone, line.Action, line.Button)

let private cardCategory (walk: Walk) = reviewCardOf walk.Model |> Option.bind (fun card -> card.CategoryName)

// ============================================
// Texte, Knöpfe, Reihenfolge
// ============================================

[<Tests>]
let textTests =
    testList "Regelkonflikt: Texte und Knöpfe" [
        test "Das Feld nennt zwei Regeln in Worten, mehr als Zahl" {
            Expect.equal (conflictFieldText pair) "Zwei Regeln passen" "zwei"
            Expect.equal (conflictFieldText [ diy; market; sport ]) "3 Regeln passen" "drei"
            Expect.equal (conflictQuestionText pair) "Welche Regel gewinnt? BB merkt es sich für diese zwei." "Frage zu zwei"
            Expect.equal (conflictQuestionText [ diy; market; sport ]) "Welche Regel gewinnt? BB merkt es sich für diese 3." "Frage zu drei"
        }
        test "Jeder Knopf nennt die Kategorie mit heutigem Namen und seine Regel und lässt genau sie gewinnen" {
            let shown = conflictOptions categories (cardOf [ diy; market; sport ])
            Expect.equal
                (shown |> List.map (fun (category, detail, _) -> category, detail))
                [ "Haus & Garten", "Regel „Baumarkt“"; "Essen/Einkaufen", "Regel „Markt“"; "Freizeit", "Regel „Sport“" ]
                "Kategorie und Regel"
            for (_, detail, choice) in shown do
                Expect.equal detail $"Regel „{choice.Winner.RuleName}“" "der Knopf wählt die Regel, die er nennt"
                Expect.equal choice.EntryId first.Id "Buchung"
            Expect.equal (shown |> List.map (fun (_, _, c) -> losersOf c |> List.map (fun r -> r.RuleName))) [ [ "Markt"; "Sport" ]; [ "Baumarkt"; "Sport" ]; [ "Baumarkt"; "Markt" ] ] "Verlierer"
        }
        test "Kennt die Kategorienliste die Kategorie nicht, steht der Name aus der Regel" {
            Expect.equal (conflictOptions [] (cardOf [ diy ]) |> List.map (fun (c, _, _) -> c)) [ "Alter Name 1" ] "Name der Regel"
        }
        test "Der Satz nach der Wahl nennt Gewinner und Verlierer" {
            Expect.equal (choiceDoneText (choiceOf (cardOf pair) diy)) "„Baumarkt“ gewinnt ab jetzt gegen „Markt“." "einer"
            Expect.equal (choiceDoneText (choiceOf (cardOf pair) market)) "„Markt“ gewinnt ab jetzt gegen „Baumarkt“." "andersherum"
            Expect.equal (choiceDoneText (choiceOf (cardOf [ diy; market; sport ]) sport)) "„Sport“ gewinnt ab jetzt gegen „Baumarkt“ und „Markt“." "zwei"
        }
        test "Die Zeile zeigt nur einen freien Knopf, wenn nichts läuft, und „Erneut“ nur nach einem Fehler" {
            let line step = ruleChoiceLine { choiceOf (cardOf pair) diy with Step = step } |> Option.map (fun l -> l.Tone, l.Label, l.Act, l.Running)
            let refused : FailureLine = { Tone = FeedbackError; Title = "Nicht gespeichert"; Reason = "Grund" }
            Expect.isNone (line SettingCategory) "solange die Kategorie läuft, steht die Frage da"
            Expect.equal (line SavingPrecedence) (Some (FeedbackInfo, "Rückgängig", UndoChoice, true)) "Vorrang läuft"
            Expect.equal (line ChoiceDone) (Some (FeedbackInfo, "Rückgängig", UndoChoice, false)) "fertig"
            Expect.equal (line UndoingPrecedence) (Some (FeedbackInfo, "Rückgängig", UndoChoice, true)) "Rücknahme läuft"
            Expect.equal (line UndoingCategory) (Some (FeedbackInfo, "Rückgängig", UndoChoice, true)) "Rücknahme läuft noch"
            Expect.equal (line (PrecedenceFailed refused)) (Some (FeedbackError, "Erneut", RetryPrecedence, false)) "nur der Vorrang noch einmal"
            Expect.equal (line (ChoiceUndoFailed refused)) (Some (FeedbackError, "Erneut", UndoChoice, false)) "die Rücknahme noch einmal"
        }
        test "Der Gewinner steht zuerst, eine Wahl seit dem Laden geht dem Stand des Servers vor" {
            let namesOf known conflict = conflictRules known conflict |> List.map (fun r -> r.RuleName)
            let undecided = conflictOf pair None first
            Expect.equal (namesOf [] undecided) [ "Baumarkt"; "Markt" ] "ohne Vorrang wie vom Server"
            Expect.equal (namesOf [ marketWins ] undecided) [ "Markt"; "Baumarkt" ] "Wahl seit dem Laden"
            let decided = conflictOf pair (Some diy.RuleId) first
            Expect.equal (namesOf [] decided) [ "Baumarkt"; "Markt" ] "Vorrang vom Server"
            Expect.equal (namesOf [ marketWins ] decided) [ "Markt"; "Baumarkt" ] "umgedreht"
            // Drei Regeln: erst wenn eine beide anderen schlägt, steht sie vorn.
            let three = conflictOf [ diy; market; sport ] None first
            Expect.equal (namesOf [ { Winner = sport.RuleId; Loser = diy.RuleId } ] three) [ "Baumarkt"; "Markt"; "Sport" ] "nur gegen eine"
            Expect.equal
                (namesOf [ { Winner = sport.RuleId; Loser = diy.RuleId }; { Winner = sport.RuleId; Loser = market.RuleId } ] three)
                [ "Sport"; "Baumarkt"; "Markt" ]
                "gegen beide"
            // Gegen eine Regel mit derselben Kategorie braucht der Gewinner keinen Vorrang.
            let sameCategory = { sport with CategoryId = market.CategoryId }
            Expect.equal (namesOf [ marketWins ] (conflictOf [ diy; sameCategory; market ] None first)) [ "Markt"; "Baumarkt"; "Sport" ] "gleiche Kategorie"
        }
    ]

// ============================================
// Die Karte
// ============================================

[<Tests>]
let cardTests =
    testList "Regelkonflikt: die Karte im Durchgehen" [
        test "Passen zwei Regeln auf eine Buchung ohne Kategorie, fragt die Karte, und „Passt“ ist gesperrt" {
            let walk = walking [ first ] [ conflictOf pair None first ] []
            Expect.equal (asked walk) [ "Baumarkt"; "Markt" ] "beide Regeln"
            Expect.isFalse (reviewCanFinish walk.Model first) "erst die Kategorie"
            walk.Step ReviewConfirm
            Expect.equal (reviewCardOf walk.Model |> Option.map (fun c -> c.Id)) (Some first.Id) "die Karte bleibt"
        }
        test "Ohne Konflikt steht die Karte wie heute ohne Kategorie" {
            let walk = walking [ first ] [] []
            Expect.isEmpty (asked walk) "keine Frage"
            Expect.isFalse (reviewCanFinish walk.Model first) "gesperrt wie heute"
        }
        test "Die Karte zeigt erst die Frage, dann die Zeile zur Wahl, nie beides und nie daneben die Bestätigung am Feld" {
            let walk = walking [ first ] [ conflictOf pair None first ] []
            let shown () = cardRulesFor walk.Model (reviewCardOf walk.Model |> Option.get)
            Expect.equal (shown ()) { MissingText = "Zwei Regeln passen"; UnderField = RuleQuestion (cardOf pair); Locked = false; NewPrice = None } "die Frage"
            walk.Start (tap "Markt" walk)
            Expect.equal (shown ()).UnderField (RuleQuestion (cardOf pair)) "solange die Kategorie läuft"
            Expect.isTrue (shown ()).Locked "die Knöpfe sind gesperrt"
            walk.Settle ()
            match (shown ()).UnderField with
            | RuleChoiceNote line -> Expect.equal line.Text "„Markt“ gewinnt ab jetzt gegen „Baumarkt“." "die Zeile"
            | other -> failtest $"{other}"
            walk.Step (StartSetEntryCategory (first.Id, Some leisure))
            match (shown ()).UnderField with
            | CategoryNote note -> Expect.equal note.Text "Freizeit" "nach dem Feld seine Bestätigung"
            | other -> failtest $"{other}"
            let plain = walking [ first ] [] []
            Expect.equal (cardRulesFor plain.Model first) { MissingText = "Kategorie wählen"; UnderField = NothingUnderField; Locked = false; NewPrice = None } "ohne Konflikt"
        }
        test "Hat sich die Buchung für die Regeln geändert, fragt die Karte nicht mehr" {
            let walk = walking [ first ] [ conflictOf pair None first ] []
            for name, changed in
                [ "Payee", { first with Payee = Some "Tankhof" }
                  "Memo", { first with Memo = Some "Gutschein" }
                  "Betrag", { first with Amount = eur -12m }
                  "Kategorie", { first with CategoryId = Some (guidOf food); CategoryName = Some "Essen/Einkaufen" }
                  "Übertrag", { first with IsTransfer = true } ] do
                Expect.isNone (cardConflictFor walk.Model changed) name
        }
        test "„Fragen an dich“ stellt die Frage nicht" {
            let walk = walking [ first ] [ conflictOf pair None first ] []
            let questions = { walk.Model with Review = walk.Model.Review |> Option.map (fun r -> { r with Kind = QuestionWalk }) }
            Expect.isNone (cardConflictFor questions first) "nur beim Durchgehen"
        }
        // Schlange und Konflikte kommen in einer Antwort, sonst spränge die Karte.
        test "Die Konflikte kommen mit der Schlange, scheitern sie, kommt die Schlange allein" {
            let conflicts = [ conflictOf pair None first ]
            let run (readQueue: unit -> Async<LedgerEntryView list>) (readConflicts: unit -> Async<EntryRuleConflict list>) =
                answerOf (Components.Ledger.State.reviewQueueCmd readQueue readConflicts 7)
            let queue () = async { return [ first ] }
            Expect.equal (run queue (fun () -> async { return conflicts })) [ ReviewQueueLoaded (7, conflicts, Ok [ first ]) ] "beides"
            Expect.equal (run queue (fun () -> async { return raise (lost ()) })) [ ReviewQueueLoaded (7, [], Ok [ first ]) ] "nur die Schlange"
            Expect.equal
                (run (fun () -> async { return raise (lost ()) }) (fun () -> async { return conflicts }))
                [ ReviewQueueLoaded (7, [], Error "keine Verbindung zum Server") ]
                "ohne Schlange der Fehler"
        }
        test "Die Tasten wirken neben der Frage wie heute, Enter auf einer Regel gehört dem Knopf" {
            let walk = walking [ first ] [ conflictOf pair None first ] []
            let key tag name = Components.Ledger.View.reviewKeyFor walk.Model tag false false name
            Expect.isNone (key "BODY" "Enter") "ohne Kategorie passt nichts"
            Expect.isNone (key "BUTTON" "Enter") "der Knopf wählt selbst"
            Expect.equal (key "BUTTON" "k") (Some KeyOpenCategory) "K öffnet die Auswahl"
            Expect.equal (key "BUTTON" "s") (Some KeySkip) "S geht weiter"
        }
    ]

// ============================================
// Die Wahl
// ============================================

[<Tests>]
let choiceTests =
    testList "Regelkonflikt: eine Regel gewinnt" [
        test "Ein Tipp setzt erst die Kategorie und merkt dann den Vorrang gegen die anderen" {
            let walk = walking [ first; third ] [ conflictOf [ diy; market; sport ] None first ] []
            walk.Step (tap "Markt" walk)
            Expect.equal (List.ofSeq walk.Server.Calls) [ "Kategorie"; "Vorrang" ] "in dieser Reihenfolge"
            Expect.equal (cardCategory walk) (Some "Essen/Einkaufen") "Kategorie der Regel"
            Expect.containsAll walk.Server.Precedences [ marketWins; { Winner = market.RuleId; Loser = sport.RuleId } ] "gegen beide anderen"
            Expect.equal (stepOf walk first) (Some ChoiceDone) "die Zeile steht"
            Expect.isEmpty (asked walk) "die Frage ist weg"
            Expect.isTrue (reviewCanFinish walk.Model (reviewCardOf walk.Model |> Option.get)) "„Passt“ ist frei"
            Expect.isEmpty walk.Externals "keine Meldung daneben"
        }
        test "Solange eine Wahl läuft, hält sie die Karte und nimmt keinen zweiten Tipp an" {
            let walk = walking [ first; second ] [ conflictOf pair None first ] []
            let other = tap "Markt" walk
            walk.Start (tap "Baumarkt" walk)
            for stage in [ "Kategorie läuft"; "Vorrang läuft" ] do
                let before = walk.Model
                for msg in [ other; ReviewConfirm; ReviewSkip; ReviewPickSuggestion food; StartSetEntryCategory (first.Id, Some food); StartUndoRuleChoice first.Id; ReviewUndoField ] do
                    let after, sent, _ = send msg before
                    Expect.isEmpty sent $"{stage}: {msg} schickt nichts"
                    Expect.equal after.RuleChoices before.RuleChoices $"{stage}: {msg} ändert die Wahl nicht"
                Expect.isTrue (reviewCardHeld before first.Id) $"{stage}: gehalten"
                walk.AnswerOne ()
                // Hinter der Kategorie stehen noch andere Folgen an: bis der Vorrang an der Reihe ist.
                while not (walk.Open |> List.tryHead |> Option.forall (function RunSetRulePrecedence _ -> true | _ -> false)) do walk.AnswerOne ()
            walk.Settle ()
            Expect.equal walk.Server.Precedences [ diyWins ] "nur die erste Wahl"
        }
        test "Rückgängig nimmt erst den Vorrang, dann die Kategorie zurück, und die Frage steht wieder da" {
            let walk = walking [ first ] [ conflictOf pair (Some market.RuleId) first ] [ marketWins ]
            Expect.equal (asked walk) [ "Markt"; "Baumarkt" ] "Gewinner zuerst"
            walk.Step (tap "Baumarkt" walk)
            Expect.equal walk.Server.Precedences [ diyWins ] "umgedreht"
            walk.Step (StartUndoRuleChoice first.Id)
            Expect.equal (List.ofSeq walk.Server.Calls) [ "Kategorie"; "Vorrang"; "Vorrang zurück"; "Kategorie zurück" ] "Reihenfolge"
            Expect.equal walk.Server.Precedences [ marketWins ] "der Vorrang von davor"
            Expect.isNone (cardCategory walk) "ohne Kategorie"
            Expect.equal (asked walk) [ "Markt"; "Baumarkt" ] "die Frage in derselben Reihenfolge"
            Expect.isNone (stepOf walk first) "keine Zeile"
            Expect.isNone (walk.Model.Review |> Option.bind (fun r -> r.FieldNote)) "keine Bestätigung am Feld"
        }
        test "Nach „Rückgängig“ liest die Karte sich neu, wie nach jeder Kategorie" {
            let walk = walking [ first ] [ conflictOf pair None first ] []
            walk.Step (tap "Markt" walk)
            walk.TakeSent () |> ignore
            walk.Step (StartUndoRuleChoice first.Id)
            Expect.contains (walk.TakeSent ()) (RunReviewRefresh first.Id) "neu gelesen"
        }
        // Review von categorization-gkrpn: die Frage kam mit dem neuen Payee wieder, auf den keine der Regeln passen muss.
        test "Hat sich die Buchung nach der Wahl geändert, fragt die Karte nach „Rückgängig“ nicht wieder" {
            let walk = walking [ first ] [ conflictOf pair None first ] []
            walk.Step (tap "Markt" walk)
            walk.Server.Payees <- Map.ofList [ first.Id, "Tankhof" ]
            walk.Step (PayeeSet (first.Id, Ok { PreviousPayee = first.Payee; PayeeChange = PayeeChanged; CurrentPayee = Some "Tankhof" }))
            Expect.equal (stepOf walk first) (Some ChoiceDone) "die Zeile steht noch da"
            walk.Step (StartUndoRuleChoice first.Id)
            Expect.isNone (cardCategory walk) "ohne Kategorie"
            Expect.isEmpty walk.Server.Precedences "ohne Vorrang"
            Expect.isEmpty (asked walk) "keine Frage zum alten Payee"
        }
        // Review von categorization-gkrpn: die Bestätigung der ersten Karte galt danach als jüngste Aktion, Z tat nichts.
        test "Kommt die Kategorie erst an, wenn nach „Lena fragen“ die nächste Karte steht, nimmt Z die Frage zurück" {
            let walk = walking [ first; second ] [ conflictOf pair None first ] []
            walk.Start (tap "Markt" walk)
            walk.Start ReviewAsk
            walk.Start (QuestionAnswered (first.Id, AskUser lenaUser, Ok (lenaAsked first.Id)))
            walk.Settle ()
            Expect.equal (reviewCardOf walk.Model |> Option.map (fun c -> c.Id)) (Some second.Id) "die nächste Karte"
            Expect.equal walk.Server.Precedences [ marketWins ] "die Wahl kam an"
            walk.Start (ReviewKey KeyUndo)
            Expect.isTrue (walk.Open |> List.exists (function RunUndoQuestion _ -> true | _ -> false)) "die Frage geht zurück"
        }
        test "Taste Z nimmt die ganze Wahl zurück" {
            let walk = walking [ first ] [ conflictOf pair None first ] []
            walk.Step (tap "Markt" walk)
            Expect.equal (Components.Ledger.View.reviewKeyFor walk.Model "BODY" false false "z") (Some KeyUndo) "Z gilt"
            walk.Step (ReviewKey KeyUndo)
            Expect.isEmpty walk.Server.Precedences "Vorrang"
            Expect.isNone (cardCategory walk) "Kategorie"
        }
        test "Scheitert die Kategorie, geht kein Vorrang hinaus, und „Erneut“ holt beides nach" {
            for fate in [ Refused; LostBefore; LostAfter ] do
                let walk = walking [ first ] [ conflictOf pair None first ] []
                walk.Server.Fates <- [ fate ]
                // Sonst lädt schon das Nachlesen der Karte „verfügbar“ neu.
                walk.Server.RereadFails <- true
                walk.Step (tap "Markt" walk)
                Expect.equal (List.ofSeq walk.Server.Calls) [ "Kategorie" ] $"{fate}: kein Vorrang"
                let tone, action = if fate = Refused then FeedbackError, "Kategorie nicht geändert" else FeedbackWarning, "Ob die Kategorie geändert ist, ist unklar:"
                Expect.equal (footOf walk) (Some (tone, action, Some "Erneut")) $"{fate}: Meldung wie heute"
                walk.Step ReviewRetryLast
                Expect.equal walk.Server.Precedences [ marketWins ] $"{fate}: Vorrang nachgeholt"
                Expect.equal (cardCategory walk) (Some "Essen/Einkaufen") $"{fate}: Kategorie"
                Expect.equal (stepOf walk first) (Some ChoiceDone) $"{fate}: Zeile"
                // Kam der erste Versuch an, meldet der zweite „ohne Änderung“: ob „verfügbar“ stimmt, weiß nur der Server.
                Expect.equal (walk.TakeSent () |> List.contains LoadCategories) (fate = LostAfter) $"{fate}: „verfügbar“ neu"
                walk.Step (StartUndoRuleChoice first.Id)
                Expect.isNone (cardCategory walk) $"{fate}: zurück ohne Kategorie"
                Expect.isEmpty walk.Server.Precedences $"{fate}: zurück ohne Vorrang"
        }
        test "Scheitert nur der Vorrang, bleibt die Kategorie, und die Zeile sagt es mit Grund und „Erneut“" {
            for fate, expected in
                [ Refused, "Vorrang nicht gespeichert: BB konnte die Regeln nicht speichern."
                  LostBefore, "Ob der Vorrang gespeichert ist, ist unklar: keine Verbindung zum Server." ] do
                let walk = walking [ first ] [ conflictOf pair None first ] []
                walk.Server.Fates <- [ Arrives; fate ]
                walk.Step (tap "Markt" walk)
                Expect.equal (cardCategory walk) (Some "Essen/Einkaufen") $"{fate}: Kategorie bleibt"
                match stepOf walk first with
                | Some (PrecedenceFailed line) ->
                    Expect.equal (FailureLine.sentence line) expected $"{fate}: Satz"
                    Expect.equal (FailureLine.isUnclear line) (fate <> Refused) $"{fate}: gelb nur bei unklarem Ausgang"
                | other -> failtest $"{fate}: {other}"
                Expect.isTrue (reviewCanFinish walk.Model (reviewCardOf walk.Model |> Option.get)) $"{fate}: „Passt“ ist frei"
                walk.Step (RetryRulePrecedence first.Id)
                Expect.equal (stepOf walk first) (Some ChoiceDone) $"{fate}: nach „Erneut“"
                Expect.equal (walk.Server.Calls |> Seq.filter ((=) "Kategorie") |> Seq.length) 1 $"{fate}: die Kategorie geht nicht noch einmal hinaus"
        }
        test "Kam „Rückgängig“ an der Kategorie ohne Antwort an und scheitert das Nachlesen, lädt „Erneut“ auch „verfügbar“ neu" {
            let walk = walking [ first ] [ conflictOf pair None first ] []
            walk.Step (tap "Markt" walk)
            walk.Server.RereadFails <- true
            walk.Server.Fates <- [ Arrives; LostAfter ]
            walk.Step (StartUndoRuleChoice first.Id)
            walk.TakeSent () |> ignore
            walk.Step (StartUndoRuleChoice first.Id)
            Expect.contains (walk.TakeSent ()) LoadCategories "neu gelesen"
            Expect.isNone (cardCategory walk) "ohne Kategorie"
        }
        // Die verlorene Antwort: der erste Versuch kam an, der zweite sieht als „davor“ schon seine Wirkung.
        test "Nach einer verlorenen Antwort stellt Rückgängig den Vorrang von vor dem ersten Versuch wieder her" {
            let walk = walking [ first ] [ conflictOf pair (Some market.RuleId) first ] [ marketWins ]
            walk.Server.Fates <- [ Arrives; LostAfter ]
            walk.Step (tap "Baumarkt" walk)
            walk.Step (RetryRulePrecedence first.Id)
            Expect.equal walk.Server.Precedences [ diyWins ] "gespeichert"
            walk.Step (StartUndoRuleChoice first.Id)
            Expect.equal walk.Server.Precedences [ marketWins ] "der Stand von davor"
        }
        test "Lässt sich der Stand vor der Wahl nicht lesen, ändert BB nichts am Vorrang" {
            let walk = walking [ first ] [ conflictOf pair None first ] []
            walk.Server.ReadFails <- true
            walk.Step (tap "Markt" walk)
            Expect.equal (List.ofSeq walk.Server.Calls) [ "Kategorie" ] "kein Schreiben"
            match stepOf walk first with
            | Some (PrecedenceFailed line) ->
                Expect.isFalse (FailureLine.isUnclear line) "nichts geschrieben, also rot"
                Expect.equal line.Reason "der bisherige Vorrang ließ sich nicht lesen (keine Verbindung zum Server)" "Grund"
            | other -> failtest $"{other}"
            walk.Step (StartUndoRuleChoice first.Id)
            Expect.equal (List.ofSeq walk.Server.Calls) [ "Kategorie"; "Kategorie zurück" ] "nur die Kategorie geht zurück"
            Expect.equal (asked walk) [ "Baumarkt"; "Markt" ] "die Frage steht wieder da"
        }
        test "Die Kategorie über das Feld oder einen Vorschlag gilt nur für diese Buchung" {
            for msg in [ StartSetEntryCategory (first.Id, Some food); ReviewPickSuggestion food ] do
                let walk = walking [ first ] [ conflictOf pair None first ] []
                walk.Step msg
                Expect.equal (List.ofSeq walk.Server.Calls) [ "Kategorie" ] "kein Vorrang"
                Expect.isEmpty walk.Model.RuleChoices "keine Zeile"
                Expect.equal (cardCategory walk) (Some "Essen/Einkaufen") "Kategorie"
        }
        test "Eine andere Kategorie über das Feld nimmt die Zeile weg und lässt den Vorrang stehen" {
            let walk = walking [ first ] [ conflictOf pair None first ] []
            walk.Step (tap "Markt" walk)
            walk.Step (StartSetEntryCategory (first.Id, Some leisure))
            Expect.isNone (stepOf walk first) "keine Zeile"
            Expect.equal walk.Server.Precedences [ marketWins ] "Vorrang"
        }
        test "Wartet dahinter dasselbe Paar, steht dort der Gewinner zuerst, und BB ordnet nichts von selbst zu" {
            let walk = walking [ first; second ] [ conflictOf pair None first; conflictOf pair None second ] []
            walk.Step (tap "Markt" walk)
            walk.Step ReviewConfirm
            Expect.equal (reviewCardOf walk.Model |> Option.map (fun c -> c.Id)) (Some second.Id) "die zweite Karte"
            Expect.isNone (cardCategory walk) "ohne Kategorie"
            Expect.equal (asked walk) [ "Markt"; "Baumarkt" ] "der Gewinner zuerst"
            walk.Step (tap "Markt" walk)
            Expect.equal (cardCategory walk) (Some "Essen/Einkaufen") "ein Tipp setzt sie"
            walk.Step (StartUndoRuleChoice second.Id)
            Expect.equal walk.Server.Precedences [ marketWins ] "Rückgängig lässt die Wahl der ersten Karte stehen"
        }
        test "Eine Wahl zu einem anderen Paar vergisst die erste nicht" {
            let walk =
                walking [ first; second; third ] [ conflictOf pair None first; conflictOf [ diy; sport ] None second; conflictOf pair None third ] []
            for name in [ "Markt"; "Sport" ] do
                walk.Step (tap name walk)
                walk.Step ReviewConfirm
            Expect.equal (asked walk) [ "Markt"; "Baumarkt" ] "der Gewinner der ersten Karte zuerst"
        }
        // Roman, 2027-01-02: ohne das Wort dreht ein Tipp den Vorrang aus Versehen um.
        test "Gewinnt schon eine Regel, nennt die Karte sie, auch nach „Rückgängig“" {
            let walk = walking [ first; second ] [ conflictOf pair None first; conflictOf pair None second ] []
            Expect.isNone (standing walk) "noch nichts entschieden"
            walk.Step (tap "Markt" walk)
            walk.Step ReviewConfirm
            Expect.equal (standing walk) (Some "Markt") "die Wahl der ersten Karte"
            walk.Step (tap "Baumarkt" walk)
            walk.Step (StartUndoRuleChoice second.Id)
            Expect.equal (standing walk) (Some "Markt") "zurückgenommen gilt wieder die erste"
            let stored = walking [ first ] [ conflictOf pair (Some diy.RuleId) first ] [ diyWins ]
            Expect.equal (standing stored) (Some "Baumarkt") "der Vorrang vom Server"
            let three = walking [ first ] [ conflictOf [ diy; market; sport ] None first ] [ diyWins ]
            Expect.isNone (standing three) "gegen die dritte ist noch offen, wer gewinnt"
        }
        test "Nach Rückgängig steht das Paar auf der nächsten Karte wieder wie vorher" {
            let walk = walking [ first; second ] [ conflictOf pair None first; conflictOf pair None second ] []
            walk.Step (tap "Markt" walk)
            walk.Step (StartUndoRuleChoice first.Id)
            walk.Step ReviewSkip
            Expect.equal (asked walk) [ "Baumarkt"; "Markt" ] "ohne Vorrang"
        }
        test "Nach der Wahl fragt BB nicht nach einer neuen Regel" {
            let walk = walking [ first ] [ conflictOf pair None first ] []
            walk.Start (tap "Markt" walk)
            let category = EntryCategorySet (first.Id, Some food, Ok { Previous = None; Change = CategoryChanged; PreviousTransferAccountId = None; LinkedCounterpartDate = None; ChangedEntries = None })
            let _, sent, _ = send category walk.Model
            Expect.isFalse (sent |> List.exists (function RunCheckRuleOffer _ -> true | _ -> false)) "keine Frage an den Server"
        }
        test "Verlässt Roman die Seite nach der Kategorie, geht der Vorrang trotzdem hinaus" {
            for fate, external in
                [ Arrives, None
                  Refused, Some (ShowToast ("Vorrang nicht gespeichert: BB konnte die Regeln nicht speichern.", ToastError)) ] do
                let walk = walking [ first ] [ conflictOf pair None first ] []
                walk.Server.Fates <- [ Arrives; fate ]
                walk.Start (tap "Markt" walk)
                walk.Start ReviewLeft
                walk.Settle ()
                Expect.equal (List.ofSeq walk.Server.Calls) [ "Kategorie"; "Vorrang" ] $"{fate}: beide Schritte"
                Expect.equal (List.tryLast walk.Externals) external $"{fate}: nur ein Fehler meldet sich"
                Expect.isEmpty walk.Model.RuleChoices $"{fate}: kein Rest"
        }
    ]

// ============================================
// Alle Reihenfolgen
// ============================================

/// Was mitten in einen Ablauf fällt.
type private Interruption =
    | Undisturbed
    | SecondTap
    | QueueReloads
    | PageLeft

/// „Erneut“, solange die Karte es anbietet.
let private retryAll (walk: Walk) =
    let mutable turns = 0
    let mutable offered = true
    while offered && turns < 8 do
        turns <- turns + 1
        match stepOf walk first, footOf walk with
        | Some (PrecedenceFailed _), _ -> walk.Step (RetryRulePrecedence first.Id)
        | Some (ChoiceUndoFailed _), _ -> walk.Step (StartUndoRuleChoice first.Id)
        | _, Some (_, _, Some "Erneut") -> walk.Step ReviewRetryLast
        | _ -> offered <- false

/// Ein Vorrang zwischen zwei Regeln, von denen eine nicht auf der Karte steht: keine Wahl darf ihn anfassen.
let private foreign = { Winner = sport.RuleId; Loser = diy.RuleId }

/// Was die Karte sagt, stimmt mit dem Server überein. Das Orakel liest nur den Server und die Anzeige.
let private expectHonest (walk: Walk) (context: string) =
    let model = walk.Model
    Expect.isFalse (categoryBusy model first.Id) $"{context}: nichts hängt"
    let onServer = walk.Server.Categories |> Map.tryFind first.Id
    match reviewCardOf model with
    | Some card when card.Id = first.Id && not (model.UnclearSince.ContainsKey first.Id) ->
        Expect.equal (card.CategoryId |> Option.map YnabCategoryId) onServer $"{context}: Kategorie wie am Server"
        Expect.equal (List.isEmpty (asked walk)) onServer.IsSome $"{context}: gefragt wird genau ohne Kategorie"
    | _ -> ()
    // Die Zeile nennt Gewinner und Verlierer: genau das gilt am Server.
    match model.RuleChoices |> Map.tryFind first.Id with
    | Some ({ Step = ChoiceDone; Winner = winner } as choice) ->
        Expect.equal onServer (Some winner.CategoryId) $"{context}: die Zeile steht nur mit der Kategorie"
        let chosen = [ for loser in losersOf choice -> { Winner = winner.RuleId; Loser = loser.RuleId } ]
        Expect.equal (walk.Server.Precedences |> List.filter ((<>) foreign)) chosen $"{context}: und mit dem Vorrang"
    | Some { Step = PrecedenceFailed _ | ChoiceUndoFailed _; Winner = winner } ->
        Expect.equal onServer (Some winner.CategoryId) $"{context}: die Kategorie bleibt"
    | _ -> ()

[<Tests>]
let orderTests =
    testList "Regelkonflikt: jede Reihenfolge von Erfolg, Ablehnung und verlorener Antwort" [
        test "Die Karte zeigt nie einen Vorrang oder eine Kategorie, die nicht gilt, und Rückgängig führt zum Stand davor" {
            let fates = [ Arrives; Refused; LostAfter; LostBefore ]
            for before, interruptions in [ [ foreign ], [ Undisturbed ]; [ diyWins; foreign ], [ Undisturbed; SecondTap; QueueReloads; PageLeft ] ] do
                let winner = if before = [ foreign ] then None else Some diy.RuleId
                for interruption in interruptions do
                    for at in (if interruption = Undisturbed then [ 0 ] else [ 0; 1; 2; 3 ]) do
                        for a in fates do
                            for b in fates do
                                for c in (if interruption = Undisturbed then fates else [ Arrives; LostAfter ]) do
                                    let context = $"vorher {before.Length}, {interruption} nach {at}, {a}/{b}/{c}"
                                    let walk = walking [ first; second ] [ conflictOf pair winner first; conflictOf pair winner second ] before
                                    walk.Server.Fates <- [ a; b; c ]
                                    let other = tap "Baumarkt" walk
                                    walk.Start (tap "Markt" walk)
                                    for _ in 1 .. at do walk.AnswerOne ()
                                    match interruption with
                                    | Undisturbed -> ()
                                    | SecondTap -> walk.Start other
                                    | QueueReloads -> walk.Start ReviewOpened
                                    | PageLeft ->
                                        walk.Start ReviewLeft
                                        walk.Start ReviewOpened
                                    walk.Settle ()
                                    expectHonest walk $"{context}, nach der Wahl"
                                    retryAll walk
                                    expectHonest walk $"{context}, nach „Erneut“"
                                    Expect.contains walk.Server.Precedences foreign $"{context}: der fremde Vorrang bleibt"
                                    if interruption = Undisturbed then
                                        Expect.equal (stepOf walk first) (Some ChoiceDone) $"{context}: am Ende steht die Wahl"
                                    match stepOf walk first with
                                    | Some ChoiceDone ->
                                        walk.Server.Fates <- [ c; a; b ]
                                        walk.Start (StartUndoRuleChoice first.Id)
                                        // Dieselbe Störung noch einmal, jetzt mitten in „Rückgängig“.
                                        for _ in 1 .. at do walk.AnswerOne ()
                                        if interruption = QueueReloads then walk.Start ReviewOpened
                                        walk.Settle ()
                                        expectHonest walk $"{context}, nach Rückgängig"
                                        retryAll walk
                                        match walk.Server.Categories |> Map.tryFind first.Id, footOf walk with
                                        // Scheiterte es, während die Schlange neu lud, sagt es die Zeile unter dem Knopf.
                                        | Some _, Some (tone, _, None) when interruption = QueueReloads ->
                                            Expect.notEqual tone FeedbackOk $"{context}: Fehler gemeldet"
                                        | remaining, _ ->
                                            Expect.isNone remaining $"{context}: ohne Kategorie"
                                            Expect.equal (set walk.Server.Precedences) (set before) $"{context}: Vorrang von davor"
                                            Expect.equal (List.length (asked walk)) 2 $"{context}: die Frage steht wieder da"
                                    | _ -> ()
        }
    ]
