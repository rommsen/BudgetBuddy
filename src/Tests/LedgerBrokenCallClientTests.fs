module LedgerBrokenCallClientTests

// ledger-y73w7: Lehnt BB eine Änderung an einer Buchung ab, steht es rot. Bricht der Aufruf ab, kann sie angekommen sein:
// dann steht gelb „Ob …, ist unklar: <Grund>.“, BB liest die Buchung neu, und der gelbe Hinweis geht mit diesem Lesen.
// ledger-v8ejy: dasselbe für die Entscheidungen im Durchgehen, die Sammelaktionen und „Neue Buchung“.

open System
open Expecto
open Shared.Domain
open Types
open Client
open Client.DesignSystem
open Components.Ledger.Types

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private accountB = Guid.Parse "0195e800-0000-7000-8000-0000000000bb"
let private homeId = Guid.Parse "0195d800-0000-7000-8000-0000000000f2"
let private home : CategoryChoice = { CategoryId = YnabCategoryId homeId; CategoryName = "Haushalt" }
let private toB = LedgerAccountId accountB

let private entryOf (n: int) : LedgerEntryView = questionEntry n
let private row = entryOf 1
let private other = entryOf 2
let private id = row.Id

let private categories : YnabCategory list =
    [ { Id = YnabCategoryId row.CategoryId.Value; Name = "Lebensmittel"; GroupName = "Alltag"; Available = Some (eur 120m) }
      { Id = home.CategoryId; Name = "Haushalt"; GroupName = "Alltag"; Available = Some (eur 50m) } ]

let private accounts : LedgerAccountsView =
    { Accounts =
        [ { Id = row.AccountId; Name = "Giro"; Kind = LedgerBankAccount; OnBudget = true; YnabAccountId = None; Closed = false }
          { Id = accountB; Name = "Tagesgeld"; Kind = LedgerBankAccount; OnBudget = true; YnabAccountId = None; Closed = false } ]
      DefaultAccountId = Some row.AccountId }

let private lines : TransactionSplit list =
    [ { Target = ToCategory (home.CategoryId, "Haushalt"); Amount = eur -6m; Memo = None }
      { Target = ToCategory (YnabCategoryId row.CategoryId.Value, "Lebensmittel"); Amount = eur -4m; Memo = None } ]

let private unreviewed : ReviewMarkState = { IsApproved = false; ClearedState = ReviewUncleared }

/// Führt die Befehle aus und sammelt ihre Nachrichten. Effekte mit Gerätespeicher oder Proxy laufen unter .NET nicht.
let private dispatched (cmd: Elmish.Cmd<'msg>) : 'msg list =
    let sent = ResizeArray<'msg>()
    for effect in cmd do
        try effect sent.Add with _ -> ()
    List.ofSeq sent

let private run (msg: Msg) (model: Model) : Model * Msg list * ExternalMsg =
    let model', cmd, external = Components.Ledger.State.update msg model
    model', dispatched cmd, external

let private step (msg: Msg) (model: Model) : Model =
    let model', _, _ = run msg model
    model'

let private pageOf (rows: LedgerEntryView list) : LedgerEntryPage =
    { Entries = rows
      TotalCount = List.length rows
      TotalAmount = eur (rows |> List.sumBy (fun e -> e.Amount.Amount))
      DeletedCount = 0
      NeedsReviewCount = rows |> List.filter (fun e -> e.NeedsReview) |> List.length
      QuestionCounts = Map.empty
      WithoutCategoryCount = 0 }

/// Das Kassenbuch „Alle im Budget“ mit zwei Buchungen, kein Detail.
let private listed () : Model =
    { fst (Components.Ledger.State.init ()) with
        Accounts = Success accounts
        SelectedFilter = Some AllAccounts
        Categories = Success categories
        CategoriesLoadedAt = Some DateTime.Now
        TransferTargets = Success [ { AccountId = toB; Name = "Tagesgeld"; Balance = eur 0m; YnabAccountId = None } ]
        Users = withLena
        DetailForm = DetailSheet }
    |> fun m -> step (EntriesPageLoaded (m.EntriesGeneration, 0, Ok (pageOf [ row; other ]))) m

/// Dasselbe mit offenem Detail der ersten Buchung.
let private inDetail () : Model = { listed () with DetailFor = Some row }

/// Die erste Buchung als Karte im Durchgehen.
let private onCard () : Model =
    let opened = listed () |> step ReviewOpened
    step (ReviewQueueLoaded (opened.ReviewGeneration, [], Ok [ row; other ])) opened

// ============================================
// Wo ein Fehler steht
// ============================================

let private broken = CallBroken "keine Verbindung zum Server"
let private refused = CallRefused "Geht nicht"

let private toneOfProblem (problem: ErrorDisplay.FieldProblem) =
    match problem with
    | ErrorDisplay.FieldProblem.Refused text -> FeedbackError, text
    | ErrorDisplay.FieldProblem.Unclear text -> FeedbackWarning, text

/// Jeder Hinweis zur ersten Buchung, den BB gerade zeigt: am Feld, in der Leiste, im offenen Editor, an der Zeile, unter
/// „Buchung löschen“ und in der Zeile unter dem Knopf der Karte.
let private shown (model: Model) : (FeedbackTone * string) list =
    [ match model.DetailNote with
      | Some note when note.Text <> "" -> note.Tone, note.Text
      | _ -> ()
      match Components.Ledger.View.detailNoticeOf model row with
      | Some notice ->
          let props = Components.Ledger.View.detailNoticeProps notice
          (match props.Tone with
           | Detail.NoticeRed -> FeedbackError
           | Detail.NoticeYellow -> FeedbackWarning
           | Detail.NoticeNeutral -> FeedbackInfo),
          props.Reason
      | None -> ()
      match model.MemoEdit, model.MemoRows |> Map.tryFind id with
      | Some _, Some (MemoCommandFailed line) -> line.Tone, FailureLine.sentence line
      | _ -> ()
      match model.AmountEdit, model.AmountRows |> Map.tryFind id with
      | Some _, Some (AmountCommandFailed line) -> line.Tone, FailureLine.sentence line
      | _ -> ()
      match model.PayeeEdit |> Option.bind (fun e -> e.PayeeFieldError) with
      | Some problem -> toneOfProblem problem
      | None -> ()
      match model.SplitEditor |> Option.bind (fun e -> e.SaveError) with
      | Some line -> line.Tone, FailureLine.sentence line
      | None -> ()
      match Components.Ledger.View.deleteFailureFor model row with
      | Some line -> line.Tone, FailureLine.sentence line
      | None -> ()
      match model.DeletedRow with
      | Some { Phase = DeletedRowRestoreFailed line } -> line.Tone, FailureLine.sentence line
      | _ -> () ]

/// Der Text einer Meldung, wie Leiste und Toast ihn zusammensetzen.
let private said (external: ExternalMsg) : (FeedbackTone * string) list =
    let text (message: FeedbackMessage) = message.Tone, FeedbackSlot.toastText message
    match external with
    | PostFeedback note -> [ text (FeedbackSlot.ofNote Guid.Empty note) ]
    | ShowToast (message, kind) -> [ text (FeedbackSlot.ofToast Guid.Empty message kind None) ]
    | _ -> []

let private lineOf (model: Model) : (FeedbackTone * string) list =
    match model.Review |> Option.bind (fun r -> r.Last) with
    | Some last ->
        let line = reviewLastLine last
        [ line.Tone, $"{line.Action} {line.Detail}" ]
    | None -> []

// ============================================
// Die Befehle
// ============================================

type private Reads =
    /// Nur die Buchung.
    | EntryOnly
    /// Dazu Kontostände, Liste und Kategorien.
    | Money

type private Command =
    { Name: string
      Answer: CallFailure -> Msg
      /// Der Satzteil nach „Ob“.
      Unclear: string
      Reads: Reads }

let private transferRow = { row with IsTransfer = true; TransferAccountId = Some toB; CategoryId = None; CategoryName = None }

let private duplicate : PossibleDuplicateView =
    { Reason = "Gleicher Betrag am selben Tag"; MatchDate = DateTime(2026, 12, 1); MatchAmount = eur -10m; MatchPayee = Some "Rewe"
      MatchCategoryName = None; MatchEntryId = None }

let private waiting = { row with PossibleDuplicate = Some duplicate }

let private commands : Command list =
    [ { Name = "Geprüft"; Answer = (fun f -> ReviewMarkSet (id, Reviewed, Error f)); Unclear = "der Prüfvermerk gesetzt ist"; Reads = EntryOnly }
      { Name = "Als ungeprüft markieren"; Answer = (fun f -> ReviewMarkSet (id, Unreviewed, Error f)); Unclear = "der Prüfvermerk aufgehoben ist"; Reads = EntryOnly }
      { Name = "Geprüft per Wisch"; Answer = (fun f -> SwipeReviewedDone (id, row.Payee, Error f)); Unclear = "der Prüfvermerk gesetzt ist"; Reads = EntryOnly }
      { Name = "Geprüft Rückgängig"; Answer = (fun f -> ReviewMarkRestored (id, unreviewed, Error f)); Unclear = "der Prüfvermerk zurückgesetzt ist"; Reads = EntryOnly }
      { Name = "Kategorie"; Answer = (fun f -> EntryCategorySet (id, Some home.CategoryId, Error f)); Unclear = "die Kategorie geändert ist"; Reads = EntryOnly }
      { Name = "Kategorie Rückgängig"; Answer = (fun f -> EntryCategoryRestored (id, Some home, Error f)); Unclear = "die Kategorie zurückgesetzt ist"; Reads = EntryOnly }
      { Name = "Übertrag"; Answer = (fun f -> EntryTransferSet (id, toB, false, Error f)); Unclear = "der Übertrag gesetzt ist"; Reads = Money }
      { Name = "Übertrag Rückgängig"; Answer = (fun f -> EntryTransferSet (id, toB, true, Error f)); Unclear = "der Übertrag zurückgesetzt ist"; Reads = Money }
      { Name = "Memo"; Answer = (fun f -> MemoSet (id, Error f)); Unclear = "das Memo geändert ist"; Reads = EntryOnly }
      { Name = "Memo Rückgängig"; Answer = (fun f -> MemoRestored (id, Error f)); Unclear = "das Memo zurückgesetzt ist"; Reads = EntryOnly }
      { Name = "Betrag"; Answer = (fun f -> AmountSet (id, Error f)); Unclear = "der Betrag geändert ist"; Reads = Money }
      { Name = "Betrag Rückgängig"; Answer = (fun f -> AmountRestored (id, Error f)); Unclear = "der Betrag zurückgesetzt ist"; Reads = Money }
      { Name = "Payee"; Answer = (fun f -> PayeeSet (id, Error f)); Unclear = "der Payee geändert ist"; Reads = EntryOnly }
      { Name = "Payee Rückgängig"; Answer = (fun f -> PayeeRestored (id, Error f)); Unclear = "der Payee zurückgesetzt ist"; Reads = EntryOnly }
      { Name = "Aufteilung"; Answer = (fun f -> SplitsSaved (id, lines, Error f)); Unclear = "die Aufteilung gespeichert ist"; Reads = Money }
      { Name = "Aufteilung mit Betrag"; Answer = (fun f -> SplitsWithAmountSaved (id, lines, eur -10m, Error f)); Unclear = "Betrag und Aufteilung gespeichert sind"; Reads = Money }
      { Name = "Aufteilung Rückgängig"; Answer = (fun f -> SplitsRestored (id, [], Error f)); Unclear = "die Aufteilung zurückgenommen ist"; Reads = Money }
      { Name = "Löschen"; Answer = (fun f -> EntryDeleteFinished (id, Error f)); Unclear = "die Buchung gelöscht ist"; Reads = Money }
      { Name = "Löschen Rückgängig"; Answer = (fun f -> EntryRestoreFinished (id, Error f)); Unclear = "die Buchung wiederhergestellt ist"; Reads = Money }
      { Name = "Anlegen Rückgängig"; Answer = (fun f -> CapturedDiscarded (id, Error f)); Unclear = "die Buchung zurückgenommen ist"; Reads = Money }
      { Name = "Passt, weiter"; Answer = (fun f -> ReviewConfirmed (id, Error f)); Unclear = "die Buchung geprüft ist"; Reads = EntryOnly }
      { Name = "Ist neu"; Answer = (fun f -> ReviewConfirmedNew (id, Error f)); Unclear = "die Buchung als neu übernommen ist"; Reads = Money }
      { Name = "Verwerfen"; Answer = (fun f -> ReviewDiscarded (id, Error f)); Unclear = "die Buchung verworfen ist"; Reads = Money }
      { Name = "Verwerfen Rückgängig"; Answer = (fun f -> DiscardedDuplicateRestored (id, Error f)); Unclear = "die Buchung wiederhergestellt ist"; Reads = Money }
      { Name = "Gegenbuchung zurückholen"; Answer = (fun f -> CounterpartTakeoverRevoked (id, Error f)); Unclear = "die Gegenbuchung zurückgeholt ist"; Reads = Money } ]

let private commandNamed (name: string) : Command = commands |> List.find (fun c -> c.Name = name)

let private splitting (model: Model) : Model =
    { model with SplitEditor = Some { Components.Ledger.SplitEditor.startState row with AmountFrom = None } }

/// Die offenen Eingaben je mit einem Entwurf, der Antwort auf „Speichern“ und dem Entwurf, der stehen bleiben muss.
let private editors : (string * string * Model * Msg * (Model -> string)) list =
    [ "Memo", "Memo",
      inDetail () |> step (StartMemoEdit id) |> step (MemoEditChanged "Grillfest"),
      MemoEditChanged "Grillfest am Samstag",
      (fun m -> m.MemoEdit |> Option.map (fun e -> e.MemoDraft) |> Option.defaultValue "zu")
      "Betrag", "Betrag",
      inDetail () |> step (OpenAmountEdit id) |> step (AmountDraftChanged "45"),
      AmountDraftChanged "45,50",
      (fun m -> m.AmountEdit |> Option.map (fun e -> e.AmountDraft) |> Option.defaultValue "zu")
      "Payee", "Payee",
      { inDetail () with PayeeEdit = Some { PayeeEntryId = id; PayeeFieldError = None } },
      PayeeSearchEdited,
      (fun m -> if m.PayeeEdit.IsSome then "offen" else "zu")
      "Aufteilung", "Aufteilung",
      inDetail () |> splitting |> step AddSplitLine |> step (SetSplitLineAmount (0, "6")),
      SetSplitLineAmount (0, "6,50"),
      (fun m -> m.SplitEditor |> Option.map (fun e -> string (e.Lines |> List.map (fun l -> l.AmountText))) |> Option.defaultValue "zu") ]

// ============================================
// Der Server
// ============================================

/// Der Stand am Server. `Reads = false`: jedes Lesen scheitert.
type private Server = { Stored: LedgerEntryView; Reads: bool }

let private answerWith (server: Server) (value: 'a) : Result<'a, string> = if server.Reads then Ok value else Error "keine Verbindung zum Server"

/// Beantwortet jedes Lesen von Buchung, Karte und Liste, bis nichts mehr aussteht, und sammelt die übrigen Nachrichten.
let rec private serve (server: Server) (sent: Msg list) (model: Model) : Model * Msg list * ExternalMsg list =
    let answer (msg: Msg) =
        let model', next, external = run msg model
        let last, rest, externals = serve server next model'
        last, rest, external :: externals
    match sent with
    | [] -> model, [], []
    | msg :: rest ->
        let entryIs entryId = entryId = server.Stored.Id
        let after, kept, externals =
            match msg with
            | RunRefreshEntry entryId when entryIs entryId ->
                answer (Components.Ledger.State.entryRefreshAnswer model entryId (answerWith server (Some server.Stored)))
            | RunRereadQuestion entryId when entryIs entryId ->
                answer (Components.Ledger.State.questionRereadAnswer model entryId (answerWith server (Some server.Stored)))
            | RunReviewRefresh entryId when entryIs entryId ->
                answer (Components.Ledger.State.reviewRefreshAnswer model entryId (answerWith server (Some server.Stored)))
            | RefreshEntries -> answer RefreshEntries
            | RunRefreshEntries ->
                match Components.Ledger.State.refreshRequest model with
                | Some (_, toMsg) ->
                    let rows = [ server.Stored; other ] |> List.filter (fun e -> e.Removal.IsNone)
                    answer (toMsg (answerWith server (pageOf rows)))
                | None -> model, [], []
            | kept -> model, [ kept ], []
        let last, more, moreExternals = serve server rest after
        last, kept @ more, externals @ moreExternals

/// Bricht den Befehl ab und beantwortet danach alles Lesen mit dem Stand `stored`.
let private breaks (command: Command) (stored: LedgerEntryView) (model: Model) : Model * ExternalMsg list =
    let broke, sent, external = run (command.Answer broken) model
    let after, _, externals = serve { Stored = stored; Reads = true } sent broke
    after, external :: externals

/// Was der Befehl an der Buchung geändert hätte.
let private arrived (command: Command) (entry: LedgerEntryView) : LedgerEntryView =
    match command.Name with
    | "Geprüft" | "Geprüft per Wisch" | "Passt, weiter" -> { entry with NeedsReview = false }
    | "Geprüft Rückgängig" | "Als ungeprüft markieren" -> { entry with NeedsReview = true }
    | "Kategorie" | "Kategorie Rückgängig" -> { entry with CategoryId = Some homeId; CategoryName = Some "Haushalt" }
    | "Übertrag" | "Übertrag Rückgängig" -> { entry with IsTransfer = true; TransferAccountId = Some toB; CategoryId = None }
    | "Memo" | "Memo Rückgängig" -> { entry with Memo = Some "Grillfest" }
    | "Betrag" | "Betrag Rückgängig" -> { entry with Amount = eur -45m }
    | "Payee" | "Payee Rückgängig" -> { entry with Payee = Some "Rewe" }
    | "Aufteilung" | "Aufteilung mit Betrag" -> { entry with Splits = lines; CategoryId = None }
    | "Aufteilung Rückgängig" -> { entry with Splits = [] }
    | "Löschen" | "Anlegen Rückgängig" -> { entry with Removal = Some RemovedDeleted }
    | "Ist neu" -> { entry with PossibleDuplicate = None }
    | "Verwerfen" -> { entry with Removal = Some RemovedAsDuplicate }
    | "Gegenbuchung zurückholen" -> { entry with PossibleDuplicate = Some duplicate; ReplacedCounterpartDate = None }
    | _ -> entry

/// Die Buchung vor dem Befehl, so dass seine Änderung an ihr zu sehen ist.
let private startOf (command: Command) : LedgerEntryView =
    match command.Name with
    | "Geprüft Rückgängig" | "Als ungeprüft markieren" -> { row with NeedsReview = false }
    | "Aufteilung Rückgängig" -> { row with Splits = lines; CategoryId = None; CategoryName = None }
    | "Ist neu" | "Verwerfen" -> waiting
    | "Gegenbuchung zurückholen" -> { row with ReplacedCounterpartDate = Some (DateTime(2026, 12, 9)) }
    | _ -> row

/// Das Modell mit diesem Stand der ersten Buchung in Liste und Detail.
let private withStart (command: Command) (model: Model) : Model =
    let start = startOf command
    { model with
        Entries = model.Entries |> RemoteData.map (List.map (fun e -> if e.Id = id then start else e))
        DetailFor = model.DetailFor |> Option.map (fun _ -> start) }

/// Der Stand der ersten Buchung in der Liste und im Detail.
let private rowsShown (model: Model) : LedgerEntryView list =
    [ yield! model.Entries |> RemoteData.withDefault [] |> List.filter (fun e -> e.Id = id)
      yield! model.DetailFor |> Option.filter (fun d -> d.Id = id) |> Option.toList ]

let private unclearSentence (command: Command) = $"Ob {command.Unclear}, ist unklar: keine Verbindung zum Server."

[<Tests>]
let toneTests =
    testList "Kassenbuch, einzelne Buchung: Ablehnung rot, Abbruch gelb" [

        for command in commands do
            let refusedHints (model: Model) (msg: Msg) =
                let model', _, external = run msg model
                shown model' @ said external

            testCase $"{command.Name}: abgelehnt steht rot da, mit dem Grund des Servers" <| fun () ->
                for name, model in [ "Detail offen", inDetail (); "Detail zu", listed () ] do
                    let hints = refusedHints model (command.Answer refused)
                    Expect.isNonEmpty hints $"{name}: ein Hinweis"
                    for tone, text in hints do
                        Expect.equal tone FeedbackError $"{name}: rot, {text}"
                        Expect.stringContains text "Geht nicht" $"{name}: der Grund"

            testCase $"{command.Name}: abgebrochen steht gelb da, was unklar ist und warum" <| fun () ->
                for name, model in [ "Detail offen", inDetail (); "Detail zu", listed () ] do
                    let hints = refusedHints model (command.Answer broken)
                    Expect.isNonEmpty hints $"{name}: ein Hinweis"
                    for tone, text in hints do
                        Expect.equal (tone, text) (FeedbackWarning, unclearSentence command) name

            testCase $"{command.Name}: nach einem Abbruch liest BB neu, nach einer Ablehnung nicht" <| fun () ->
                for name, model in [ "Detail offen", inDetail (); "Detail zu", listed (); "Karte", onCard () ] do
                    let _, sent, _ = run (command.Answer broken) model
                    let reads = if name = "Karte" then RunReviewRefresh id else RunRefreshEntry id
                    Expect.equal (sent |> List.filter ((=) reads) |> List.length) 1 $"{name}: die Buchung, einmal"
                    let money = [ LoadBalances; RefreshEntries; LoadCategories ]
                    let expected = match command.Reads with Money -> money | EntryOnly -> []
                    Expect.equal (money |> List.filter (fun m -> List.contains m sent)) expected $"{name}: Kontostände, Liste, Kategorien"
                    let withHistory = { model with DetailFor = Some row; History = Loading }
                    if name = "Detail offen" then
                        let _, sent, _ = run (command.Answer broken) withHistory
                        Expect.contains sent (LoadHistory id) $"{name}: die Historie"
                    let _, sent, _ = run (command.Answer refused) model
                    Expect.isEmpty sent $"{name}: abgelehnt liest nichts"

        testCase "Ein Serverfehler mit Kennung ist auch ein Abbruch" <| fun () ->
            let ends = ResizeArray<Msg>()
            let failing (_: string) : Async<Result<MemoOutcome, string>> =
                async {
                    return raise (Fable.Remoting.Client.ProxyRequestException
                        ({ StatusCode = 500; ResponseBody = """{"error":"Interner Fehler im Server (Kennung 3f9a1c2e), Details stehen im Server-Log."}""" }, "Http error (500)", """{"error":"Interner Fehler im Server (Kennung 3f9a1c2e), Details stehen im Server-Log."}"""))
                }
            let rejecting (_: string) : Async<Result<MemoOutcome, string>> = async { return Error "zu lang" }
            for call in [ failing; rejecting ] do
                for effect in Retry.sending call "x" (fun result -> MemoSet (id, result)) do effect ends.Add
            let deadline = DateTime.UtcNow.AddSeconds 10.0
            while ends.Count < 2 && DateTime.UtcNow < deadline do Threading.Thread.Sleep 10
            Expect.containsAll
                (List.ofSeq ends)
                [ MemoSet (id, Error (CallBroken "Interner Fehler im Server (Kennung 3f9a1c2e), Details stehen im Server-Log."))
                  MemoSet (id, Error (CallRefused "zu lang")) ]
                "getrennt"

        testCase "War die Buchung ein Übertrag, kann mit der Kategorie auch Geld bewegt sein" <| fun () ->
            let model = { listed () with Entries = Success [ transferRow; other ] }
            let _, sent, _ = run ((commandNamed "Kategorie").Answer broken) model
            Expect.containsAll sent [ LoadBalances; RefreshEntries; LoadCategories; RunRefreshEntry id ] "wie nach einem Erfolg"

        testCase "Auf der Karte steht der Abbruch gelb in der Zeile, „Erneut“ bleibt auch nach dem Neulesen" <| fun () ->
            for name in [ "Kategorie"; "Kategorie Rückgängig"; "Übertrag"; "Übertrag Rückgängig"; "Aufteilung Rückgängig" ] do
                let command = commandNamed name
                let refusedCard = onCard () |> step (command.Answer refused)
                Expect.equal (lineOf refusedCard |> List.map fst) [ FeedbackError ] $"{name}: abgelehnt rot"
                let after, _ = breaks command row (onCard ())
                Expect.equal (lineOf after) [ FeedbackWarning, unclearSentence command ] $"{name}: gelb, auch nach dem Lesen"
                Expect.equal (after.Review |> Option.bind (fun r -> r.Last) |> Option.map (fun l -> (reviewLastLine l).Button)) (Some (Some "Erneut")) name

        testCase "Der Payee auf der Karte: Abbruch gelb in der Zeile, bei offener Auswahl am Feld" <| fun () ->
            let opened = onCard () |> step (OpenPayeeEdit id) |> step (StartSavePayee (id, Some "Rewe"))
            Expect.equal (opened |> step (PayeeSet (id, Error broken)) |> shown) [ FeedbackWarning, unclearSentence (commandNamed "Payee") ] "am Feld"
            let closed = { opened with PayeeEdit = None } |> step (PayeeSet (id, Error broken))
            Expect.equal (lineOf closed) [ FeedbackWarning, unclearSentence (commandNamed "Payee") ] "in der Zeile"

        testCase "„Rückgängig“ nach „Passt“ und nach dem Payee bricht ab: gelb in der Zeile, die Karte bleibt stehen" <| fun () ->
            let confirmed =
                onCard () |> step ReviewConfirm |> step (ReviewConfirmed (id, Ok { Previous = unreviewed; Change = ReviewMarkChanged }))
            Expect.equal (reviewCardOf confirmed |> Option.map (fun c -> c.Id)) (Some other.Id) "die nächste Karte"
            let back = confirmed |> step ReviewUndoLast
            let command = commandNamed "Geprüft Rückgängig"
            let after, externals = breaks command { row with NeedsReview = false } back
            Expect.equal (lineOf after) [ FeedbackWarning, unclearSentence command ] "gelb"
            Expect.equal (reviewCardOf after |> Option.map (fun c -> c.Id)) (Some id) "am Server noch geprüft, die Karte bleibt"
            Expect.isTrue (externals |> List.forall ((=) NoOp)) "kein Toast"
            let changed = onCard () |> step (OpenPayeeEdit id) |> step (StartSavePayee (id, Some "Rewe"))
            let undone =
                changed
                |> step (PayeeSet (id, Ok { PreviousPayee = row.Payee; CurrentPayee = Some "Rewe"; PayeeChange = PayeeChanged }))
                |> step ReviewUndoLast
                |> step (PayeeRestored (id, Error broken))
            Expect.equal (lineOf undone) [ FeedbackWarning, unclearSentence (commandNamed "Payee Rückgängig") ] "Payee"

        testCase "Die Leiste: „Vielleicht doppelt“ bleibt gelb, eine weggenommene Buchung grau" <| fun () ->
            let toneOf entry =
                Components.Ledger.View.detailNoticeOf (inDetail ()) entry
                |> Option.map (fun notice -> (Components.Ledger.View.detailNoticeProps notice).Tone)
            Expect.equal (toneOf { row with Removal = Some RemovedDeleted }) (Some Detail.NoticeNeutral) "gelöscht"
            Expect.equal
                (Components.Ledger.View.detailNoticeProps Components.Ledger.View.PossibleDuplicateNotice).Tone
                Detail.NoticeYellow
                "doppelt?"

        testCase "Die Rückfrage: abgelehnt rot in der Leiste, ohne Antwort gelb" <| fun () ->
            let asked failure = listed () |> step (QuestionAnswered (id, AskUser lenaUser, Error failure))
            Expect.equal (shown (asked refused)) [ FeedbackError, "Geht nicht" ] "rot"
            Expect.equal (shown (asked broken) |> List.map fst) [ FeedbackWarning ] "gelb"

        testCase "Der Hinweis an der Zeile zum Prüfvermerk nennt den ganzen Satz unter „Unklar“" <| fun () ->
            let hint failure =
                (listed () |> step (SwipeReviewedDone (id, row.Payee, Error failure))).ReviewMarkRows |> Map.tryFind id |> reviewMarkHintFor
            Expect.equal (hint refused) (Some { Tone = FeedbackError; Title = "Prüfvermerk nicht gesetzt"; Reason = "Geht nicht" }) "rot"
            Expect.equal
                (hint broken)
                (Some { Tone = FeedbackWarning; Title = "Unklar"; Reason = unclearSentence (commandNamed "Geprüft") })
                "gelb"

        testCase "Der Fuß von „Betrag“ und „Aufteilen“: abgelehnt wie bisher, abgebrochen der Satz in zwei Teilen" <| fun () ->
            let line = FailureLine.ofFailure "Betrag nicht geändert" "der Betrag geändert ist"
            let parts failure =
                let m = Components.Ledger.View.failureSheetLine "Nicht geändert" (line failure)
                m.Tone, m.Action, m.Detail
            Expect.equal (parts refused) (Feedback.Tone.Error, "Nicht geändert", Some "Geht nicht") "rot"
            Expect.equal
                (parts broken)
                (Feedback.Tone.Warning, "Ob der Betrag geändert ist, ist unklar:", Some "keine Verbindung zum Server.")
                "gelb"
    ]

[<Tests>]
let rereadTests =
    testList "Kassenbuch, einzelne Buchung: Neulesen nach einem Abbruch" [

        for command in commands do
            // Orakel: der Stand am Server, einmal mit und einmal ohne die Änderung.
            testCase $"{command.Name}: der gelbe Hinweis geht mit dem Lesen, die Buchung zeigt den Stand des Servers" <| fun () ->
                let start = startOf command
                // Die beiden haben einen eigenen Test: die weggenommene Buchung steht nicht in der Liste.
                if command.Name <> "Löschen Rückgängig" && command.Name <> "Verwerfen Rückgängig" then Expect.notEqual (arrived command start) start "die Änderung ist zu sehen"
                for place, model in [ "Detail offen", withStart command (inDetail ()); "Detail zu", withStart command (listed ()) ] do
                    for came, stored in [ "angekommen", arrived command start; "nicht angekommen", start ] do
                        let where = $"{place}, {came}"
                        let after, externals = breaks command stored model
                        Expect.isEmpty (shown after |> List.filter (fun (tone, _) -> tone <> FeedbackInfo)) $"{where}: kein Hinweis mehr"
                        for entry in rowsShown after do
                            Expect.equal entry stored $"{where}: Stand des Servers"
                        Expect.equal
                            (after.Entries |> RemoteData.withDefault [] |> List.filter (fun e -> e.Id = id))
                            (if stored.Removal.IsNone then [ stored ] else [])
                            $"{where}: in der Liste"
                        // Die Meldung in Leiste oder Toast geht mit.
                        match externals |> List.choose (function PostFeedback note -> Some note | _ -> None) with
                        | [ note ] -> Expect.contains externals (WithdrawFeedback (note, None)) $"{where}: die Meldung geht"
                        | [] -> ()
                        | more -> failtestf "%s: höchstens eine Meldung, waren %A" where more

            testCase $"{command.Name}: scheitert das Lesen, bleibt der gelbe Hinweis, die spätere Liste nimmt ihn weg" <| fun () ->
                for place, model in [ "Detail offen", inDetail (); "Detail zu", listed () ] do
                    let broke, sent, _ = run (command.Answer broken) model
                    let failed, _, externals = serve { Stored = row; Reads = false } sent broke
                    Expect.equal (shown failed) (shown broke) $"{place}: bleibt"
                    Expect.isEmpty (externals |> List.filter (function WithdrawFeedback _ -> true | _ -> false)) $"{place}: auch die Meldung"
                    // Rückkehr in den Vordergrund: die Wurzel schickt `RefreshEntries`.
                    let later, _, externals = serve { Stored = row; Reads = true } [ RefreshEntries ] failed
                    Expect.isEmpty (shown later) $"{place}: weg"
                    Expect.equal
                        (externals |> List.exists (function WithdrawFeedback _ -> true | _ -> false))
                        failed.UnclearFeedback.IsSome
                        $"{place}: mit ihr die Meldung"

            testCase $"{command.Name}: ein Lesen von vor dem Abbruch nimmt den Hinweis nicht weg" <| fun () ->
                let model = inDetail ()
                let entryBefore = Components.Ledger.State.entryRefreshAnswer model id (Ok (Some row))
                let refreshing = model |> step RefreshEntries
                let listBefore = Components.Ledger.State.refreshRequest refreshing |> Option.map (fun (_, toMsg) -> toMsg (Ok (pageOf [ row; other ])))
                let broke, _, _ = run (command.Answer broken) refreshing
                Expect.isNonEmpty (shown broke @ [ if broke.UnclearFeedback.IsSome then FeedbackWarning, "Meldung" ]) "steht"
                for name, answer in [ "Buchung", Some entryBefore; "Liste", listBefore ] do
                    let after, _, external = run answer.Value broke
                    Expect.equal (shown after) (shown broke) $"{name}: bleibt"
                    Expect.equal external NoOp $"{name}: die Meldung auch"

        testCase "Ein neuer Aufbau der Liste nimmt den Hinweis weg, wenn er nach dem Abbruch begann" <| fun () ->
            let broke = listed () |> step ((commandNamed "Kategorie").Answer broken)
            let loading = broke |> step ToggleIncludeDeleted
            let old = loading |> step (EntriesPageLoaded (broke.EntriesGeneration, 0, Ok (pageOf [ row; other ])))
            Expect.isNonEmpty (shown old) "die Antwort der alten Liste zählt nicht"
            let loaded = loading |> step (EntriesPageLoaded (loading.EntriesGeneration, 0, Ok (pageOf [ arrived (commandNamed "Kategorie") row; other ])))
            Expect.isEmpty (shown loaded) "weg"
            Expect.equal (rowsShown loaded |> List.map (fun e -> e.CategoryId)) [ Some homeId ] "der neue Wert"

        testCase "Bricht ein zweiter Befehl ab, zählt das Lesen zum ersten nicht" <| fun () ->
            let first = inDetail () |> step (EntryDeleteFinished (id, Error broken))
            let reading = Components.Ledger.State.entryRefreshAnswer first id (Ok (Some row))
            let second = first |> step (MemoSet (id, Error broken))
            Expect.equal (second |> step reading |> shown |> List.length) 2 "beide stehen noch"
            Expect.isEmpty (second |> step (Components.Ledger.State.entryRefreshAnswer second id (Ok (Some row))) |> shown) "das spätere Lesen räumt beide auf"

        testCase "Im Durchgehen mit offenen „Details“ geht der Hinweis mit dem Lesen der Karte, ein früheres Lesen zählt nicht" <| fun () ->
            for name in [ "Kategorie"; "Memo"; "Betrag"; "Übertrag"; "Payee" ] do
                let command = commandNamed name
                let card = onCard () |> step ReviewShowDetails
                let before = Components.Ledger.State.reviewRefreshAnswer card id (Ok (Some row))
                let broke, sent, _ = run (command.Answer broken) card
                Expect.isNonEmpty (shown broke) $"{name}: steht"
                Expect.equal (broke |> step before |> shown) (shown broke) $"{name}: das frühere Lesen lässt ihn stehen"
                let after, _, _ = serve { Stored = arrived command row; Reads = true } sent broke
                Expect.isEmpty (shown after) $"{name}: weg"
                Expect.equal (reviewCardOf after) (Some (arrived command row)) $"{name}: Stand des Servers"

        testCase "Die Rückfrage ohne Antwort: der gelbe Hinweis geht mit dem Lesen, samt Meldung" <| fun () ->
            let undo : QuestionUndo = { EntryId = id; ExpectedQuestionId = None; PreviousQuestionId = None }
            for name, lost in [ "Fragen", QuestionAnswered (id, AskUser lenaUser, Error broken); "Rückgängig", QuestionUndone (undo, Error broken) ] do
                for place, model in [ "Detail offen", inDetail (); "Detail zu", listed () ] do
                    let broke, sent, external = run lost model
                    let after, _, externals = serve { Stored = row; Reads = true } sent broke
                    Expect.isNonEmpty (shown broke) $"{name}, {place}: steht"
                    Expect.isEmpty (shown after) $"{name}, {place}: weg"
                    match external with
                    | PostFeedback note -> Expect.contains externals (WithdrawFeedback (note, None)) $"{name}, {place}: die Meldung geht"
                    | _ -> ()

        // Bug aus dem Review zu ledger-y73w7: das Lesen scheiterte mit, der zweite Versuch meldet „unverändert“, und das
        // Feld zeigte ohne Hinweis den alten Wert.
        testCase "Meldet der zweite Versuch „unverändert“, weil der erste ankam, liest BB die Buchung neu" <| fun () ->
            let same : CategoryChangeOutcome =
                { Previous = None; Change = CategoryUnchanged; PreviousTransferAccountId = None; LinkedCounterpartDate = None
                  ChangedEntries = None }
            let sameMemo : MemoOutcome = { PreviousMemo = Some "Grillfest"; CurrentMemo = Some "Grillfest"; MemoChange = MemoUnchanged }
            let sameAmount : AmountOutcome =
                { PreviousAmount = eur -45m; CurrentAmount = eur -45m; AmountChange = AmountUnchanged; CounterpartEntryId = None }
            for name, second in
                [ "Kategorie", EntryCategorySet (id, Some home.CategoryId, Ok same)
                  "Übertrag", EntryTransferSet (id, toB, false, Ok same)
                  "Memo", MemoSet (id, Ok sameMemo)
                  "Betrag", AmountSet (id, Ok sameAmount)
                  "Aufteilung", SplitsSaved (id, lines, Ok same)
                  "Aufteilung mit Betrag", SplitsWithAmountSaved (id, lines, eur -10m, Ok same) ] do
                let command = commandNamed name
                for place, model in [ "Detail", inDetail (); "Karte", onCard () ] do
                    let broke, sent, _ = run (command.Answer broken) model
                    let failed, _, _ = serve { Stored = row; Reads = false } sent broke
                    let again, sent, _ = run second failed
                    if command.Reads = Money then Expect.containsAll sent [ LoadBalances; LoadCategories ] $"{name}, {place}: auch das Geld"
                    let after, _, _ = serve { Stored = arrived command row; Reads = true } sent again
                    let now = if place = "Karte" then reviewCardOf after |> Option.toList else rowsShown after |> List.distinct
                    Expect.equal now [ arrived command row ] $"{name}, {place}: Stand des Servers"
                    Expect.isEmpty (shown after) $"{name}, {place}: ohne Hinweis"

        // Bug aus dem Review zu ledger-y73w7: die Karte änderte sich während des Lesens, die Antwort fiel still weg.
        testCase "Ändert ein anderer Befehl die Karte während des Lesens, liest BB sie danach noch einmal" <| fun () ->
            let command = commandNamed "Kategorie"
            let broke, _, _ = run (command.Answer broken) (onCard ())
            let reading = Components.Ledger.State.reviewRefreshAnswer broke id (Ok (Some (arrived command row)))
            let payee : PayeeOutcome = { PreviousPayee = row.Payee; CurrentPayee = Some "Rewe"; PayeeChange = PayeeChanged }
            let changed, sent, _ = run (PayeeSet (id, Ok payee)) broke
            let late = step reading changed
            let stored = { arrived command row with Payee = Some "Rewe" }
            let after, _, _ = serve { Stored = stored; Reads = true } sent late
            Expect.equal (reviewCardOf after) (Some stored) "Kategorie und Payee vom Server"

        // Bug aus dem Review zu ledger-y73w7: mit der gelben Meldung verschwand das einzige „Rückgängig“.
        testCase "Blieb die Buchung nach einem unklaren Wiederherstellen gelöscht, bietet die Meldung wieder „Rückgängig“ an" <| fun () ->
            let model = { listed () with Entries = Success [ other ] }
            let broke, sent, external = run (EntryRestoreFinished (id, Error broken)) model
            let posted = match external with PostFeedback note -> note | other -> failtestf "Meldung erwartet, war %A" other
            let instead (stored: LedgerEntryView) =
                let _, _, externals = serve { Stored = stored; Reads = true } sent broke
                externals |> List.choose (function WithdrawFeedback (note, instead) when note = posted -> Some instead | _ -> None)
            Expect.equal
                (instead { row with Removal = Some RemovedDeleted })
                [ Some (Components.Ledger.State.entryDeletedFeedback row.Payee id) ]
                "gelöscht, mit Rückgängig"
            Expect.equal (instead row) [ None ] "wieder da: die Meldung geht"

        testCase "Eine Ablehnung bleibt beim Neulesen stehen" <| fun () ->
            let refusedMemo = listed () |> step (MemoSet (id, Error refused)) |> step (EntryDeleteFinished (id, Error broken))
            let after, _, _ = serve { Stored = row; Reads = true } [ RunRefreshEntry id ] refusedMemo
            Expect.equal (shown after) [ FeedbackError, "Geht nicht" ] "rot bleibt, gelb geht"

        testCase "Hat sich die Buchung während des Lesens geändert, liest BB noch einmal" <| fun () ->
            let broke = inDetail () |> step ((commandNamed "Kategorie").Answer broken)
            let answer = Components.Ledger.State.entryRefreshAnswer broke id (Ok (Some row))
            let memo : MemoOutcome = { PreviousMemo = None; CurrentMemo = Some "Milch"; MemoChange = MemoChanged }
            let after, sent, _ = broke |> step (MemoSet (id, Ok memo)) |> run answer
            Expect.equal (rowsShown after |> List.map (fun e -> e.Memo) |> List.distinct) [ Some "Milch" ] "die veraltete Antwort trägt nichts ein"
            Expect.contains sent (RunRefreshEntry id) "liest noch einmal"

        testCase "Kam die Kategorie an, lädt auch das Verfügbare neu, der Prüfvermerk zählt neu" <| fun () ->
            for name, expected in [ "Kategorie", [ RunRefreshTotals; LoadCategories ]; "Geprüft", [ RunRefreshTotals ]; "Memo", [] ] do
                let command = commandNamed name
                let broke, sent, _ = run (command.Answer broken) (inDetail ())
                let _, rest, _ = serve { Stored = arrived command row; Reads = true } sent broke
                Expect.equal (rest |> List.filter (fun m -> m = RunRefreshTotals || m = LoadCategories)) expected name

        testCase "Mit dem Chip „Zu prüfen“ verlässt eine angekommene Prüfung die Liste, eine angekommene Rücknahme holt sie zurück" <| fun () ->
            let onlyOpen = { listed () with OnlyNeedsReview = true }
            let command = commandNamed "Geprüft per Wisch"
            let broke, sent, _ = run (command.Answer broken) onlyOpen
            let after, _, _ = serve { Stored = arrived command row; Reads = true } sent broke
            Expect.equal (after.Entries |> RemoteData.withDefault [] |> List.map (fun e -> e.Id)) [ other.Id ] "weg"
            let swiped = onlyOpen |> step (SwipeReviewedDone (id, row.Payee, Ok { Previous = unreviewed; Change = ReviewMarkChanged }))
            Expect.equal (swiped.Entries |> RemoteData.withDefault [] |> List.map (fun e -> e.Id)) [ other.Id ] "weggewischt"
            let back, _ = breaks (commandNamed "Geprüft Rückgängig") row swiped
            Expect.equal (back.Entries |> RemoteData.withDefault [] |> List.map (fun e -> e.Id)) [ id; other.Id ] "wieder da"

        testCase "Kam das Löschen an, steht die Buchung nicht mehr in der Liste, und das Detail bietet kein Löschen an" <| fun () ->
            let after, _ = breaks (commandNamed "Löschen") (arrived (commandNamed "Löschen") row) (inDetail ())
            Expect.equal (after.Entries |> RemoteData.withDefault [] |> List.map (fun e -> e.Id)) [ other.Id ] "aus der Liste"
            match after.DetailFor with
            | Some entry -> Expect.isFalse (Components.Ledger.View.detailDeleteVisible entry) "kein zweites Löschen"
            | None -> failtest "das Detail bleibt offen"
            let greyed = { inDetail () with FilteredOut = Set.singleton id }
            let after, _ = breaks (commandNamed "Löschen") (arrived (commandNamed "Löschen") row) greyed
            Expect.equal (after.Entries |> RemoteData.withDefault [] |> List.map (fun e -> e.Id)) [ other.Id ] "auch eine ausgegraute"

        testCase "Die Zeile „gelöscht“ nach einem unklaren Wiederherstellen: gelb, dann wieder „gelöscht“ oder die Buchung" <| fun () ->
            let deleted = listed () |> step (EntryDeleteFinished (id, Ok ()))
            let gone = { deleted with Entries = Success [ other ] }
            let broke, sent, external = run (EntryRestoreFinished (id, Error broken)) (gone |> step (StartRestoreDeletedEntry id))
            Expect.equal external NoOp "am Platz, keine Meldung"
            let undo : Feedback.Act = { Label = "Rückgängig"; OnClick = ignore }
            match broke.DeletedRow |> Option.map (fun r -> Components.Ledger.View.deletedRowPhase undo r.Phase) with
            | Some (Feedback.RemovedPhase.RestoreUnclear (text, act)) ->
                Expect.equal (text, act.Label) (unclearSentence (commandNamed "Löschen Rückgängig"), "Rückgängig") "gelb mit Rückgängig"
            | other -> failtestf "RestoreUnclear erwartet, war %A" other
            let stillGone, _, _ = serve { Stored = { row with Removal = Some RemovedDeleted }; Reads = true } sent broke
            Expect.equal (stillGone.DeletedRow |> Option.map (fun r -> r.Phase)) (Some DeletedRowShown) "nicht angekommen: wieder „gelöscht“"
            let back, _, _ = serve { Stored = row; Reads = true } sent broke
            Expect.isNone back.DeletedRow "angekommen: die Zeile endet"
            Expect.equal (back.Entries |> RemoteData.withDefault [] |> List.map (fun e -> e.Id)) [ id; other.Id ] "die Buchung steht wieder da"

        testCase "Das Öffnen einer Buchung mit unklarem Stand liest sie neu" <| fun () ->
            let broke = listed () |> step ((commandNamed "Kategorie").Answer broken)
            let _, sent, _ = run (OpenDetail row) broke
            Expect.contains sent (RunRefreshEntry id) "liest"
            let _, sent, _ = run (OpenDetail other) broke
            Expect.isFalse (sent |> List.exists (function RunRefreshEntry _ -> true | _ -> false)) "eine andere nicht"
    ]

[<Tests>]
let draftTests =
    testList "Kassenbuch, einzelne Buchung: offene Eingabe nach einem Abbruch" [

        for name, command, opened, typing, draftOf in editors do
            let command = commandNamed command

            testCase $"{name}: der Entwurf und der gelbe Hinweis bleiben beim Neulesen, auch beim Weitertippen" <| fun () ->
                Expect.notEqual (draftOf opened) "zu" "offen"
                let broke, sent, external = run (command.Answer broken) opened
                Expect.equal external NoOp "kein Toast"
                Expect.equal (shown broke) [ FeedbackWarning, unclearSentence command ] "nur im Editor"
                let typed = broke |> step typing
                let stored = { arrived command row with Memo = Some "vom Server" }
                let after, _, _ = serve { Stored = stored; Reads = true } sent typed
                Expect.equal (draftOf after) (draftOf typed) "der Entwurf"
                Expect.equal (rowsShown after |> List.distinct) [ stored ] "die Buchung dahinter ist neu"
                Expect.equal (shown after) [ FeedbackWarning, unclearSentence command ] "der Hinweis im Editor"

            testCase $"{name}: nach einer Ablehnung bleibt der Entwurf, Tippen nimmt die rote Zeile weg" <| fun () ->
                let failed = opened |> step (command.Answer refused)
                Expect.equal (draftOf failed) (draftOf opened) "der Entwurf"
                Expect.equal (shown failed |> List.map fst) [ FeedbackError ] "rot im Editor"
                Expect.isEmpty (failed |> step typing |> shown) "weg"

        testCase "„Speichern“ sendet den Entwurf noch einmal und nimmt den Hinweis weg, „Abbrechen“ auch" <| fun () ->
            let broke = inDetail () |> step (StartMemoEdit id) |> step (MemoEditChanged "Grillfest") |> step (MemoSet (id, Error broken))
            let again, sent, _ = run (StartSaveMemo id) broke
            Expect.equal sent [ RunSetMemo (id, "Grillfest") ] "noch einmal"
            Expect.isEmpty (shown again) "beim Speichern weg"
            Expect.isEmpty (broke |> step CancelMemoEdit |> shown) "beim Abbrechen weg"
            let amount = inDetail () |> step (OpenAmountEdit id) |> step (AmountDraftChanged "45") |> step (AmountSet (id, Error broken))
            let again, sent, _ = run (StartSaveAmount id) amount
            Expect.isTrue (sent |> List.exists (function RunSetAmount _ -> true | _ -> false)) "auch der Betrag"
            Expect.isEmpty (shown again) "beim Betrag weg"
            let payee = { inDetail () with PayeeEdit = Some { PayeeEntryId = id; PayeeFieldError = None } } |> step (PayeeSet (id, Error broken))
            let again, sent, _ = run (StartSavePayee (id, Some "Rewe")) payee
            Expect.equal sent [ RunSetPayee (id, Some "Rewe") ] "auch der Payee"
            Expect.isEmpty (shown again) "beim Payee weg"

        testCase "Kam die Änderung an, schließt „Speichern“ den Editor ohne Aufruf und ohne Hinweis" <| fun () ->
            let memo = inDetail () |> step (StartMemoEdit id) |> step (MemoEditChanged "Grillfest")
            let amount = inDetail () |> step (OpenAmountEdit id) |> step (AmountDraftChanged "45")
            for name, editing, stored, save in
                [ "Memo", memo, { row with Memo = Some "Grillfest" }, StartSaveMemo id
                  "Betrag", amount, { row with Amount = eur -45m }, StartSaveAmount id ] do
                let read, _ = breaks (commandNamed name) stored editing
                Expect.isNonEmpty (shown read) $"{name}: im offenen Editor steht der Hinweis"
                let closed, sent, _ = run save read
                Expect.isEmpty sent $"{name}: kein Aufruf"
                Expect.isTrue (closed.MemoEdit.IsNone && closed.AmountEdit.IsNone) $"{name}: zu"
                Expect.isEmpty (shown closed) $"{name}: kein Hinweis"

        testCase "Öffnet „Speichern“ beim Betrag die Aufteilung, bleibt vom Abbruch kein Hinweis" <| fun () ->
            let editing = inDetail () |> step (OpenAmountEdit id) |> step (AmountDraftChanged "45")
            let read, _ = breaks (commandNamed "Betrag") { row with Splits = lines; CategoryId = None } editing
            let opened = step (StartSaveAmount id) read
            Expect.isSome opened.SplitEditor "die Aufteilung ist offen"
            Expect.isEmpty (shown opened) "kein Hinweis"

        testCase "Schließt das Detail mit offenem Memo, steht der geklärte Hinweis beim nächsten Öffnen nicht mehr da" <| fun () ->
            let broke, sent, _ =
                inDetail () |> step (StartMemoEdit id) |> step (MemoEditChanged "Grillfest") |> run (MemoSet (id, Error broken))
            let read, _, _ = serve { Stored = row; Reads = true } sent broke
            for name, close in [ "geschlossen", CloseDetail; "andere Buchung", OpenDetail other ] do
                // „Schließen“ mit offenem Memo beendet erst das Memo, deshalb der Weg an `CloseDetail` direkt.
                let left = step close read
                let opened, sent, _ = run (OpenDetail row) left
                Expect.isEmpty (shown opened) $"{name}: schon beim Öffnen weg"
                Expect.isFalse (sent |> List.contains (RunRefreshEntry id)) $"{name}: der Stand ist bekannt"
            Expect.isEmpty (shown (dropEntryInput read)) "auch nach „Ansehen“"
    ]

[<Tests>]
let withdrawTests =
    testList "Kassenbuch, einzelne Buchung: die gelbe Meldung am Meldungsplatz" [

        testCase "Die Wurzel nimmt genau diese Meldung weg, eine neuere bleibt stehen" <| fun () ->
            let root = { RootModelFixture.rootModel Ledger with Ledger = listed () }
            let note = FailureLine.note (undoFailureLine "die Buchung zurückgenommen ist" broken)
            let posted = State.update (State.ShowFeedback (FeedbackSlot.ofNote (Guid.NewGuid()) note)) root |> fst
            Expect.isSome posted.Feedback "steht"
            Expect.isNone (State.update (State.WithdrawFeedback (note, None)) posted |> fst).Feedback "weg"
            let newer = State.update (State.ShowToast ("Geprüft", ToastSuccess)) posted |> fst
            Expect.isSome (State.update (State.WithdrawFeedback (note, None)) newer |> fst).Feedback "die neuere bleibt"
            let deleted = Components.Ledger.State.entryDeletedFeedback row.Payee id
            let replaced = State.update (State.WithdrawFeedback (note, Some deleted)) posted |> fst
            Expect.isTrue (replaced.Feedback |> Option.exists (FeedbackSlot.shows deleted)) "ersetzt"
            Expect.equal (State.update (State.WithdrawFeedback (note, Some deleted)) newer |> fst).Feedback newer.Feedback "die neuere bleibt auch dann"

        testCase "Vom Abbruch auf der Seite bis zur Wurzel: die Meldung steht und geht mit dem Lesen" <| fun () ->
            // Führt die Nachricht und ihre Folgen aus, soweit sie den Meldungsplatz betreffen.
            let send (msg: Msg) (root: State.Model) =
                let next, cmd = State.update (State.LedgerMsg msg) root
                dispatched cmd
                |> List.choose (function State.ShowFeedback _ | State.WithdrawFeedback _ as m -> Some m | _ -> None)
                |> List.fold (fun m msg -> State.update msg m |> fst) next
            let root = { RootModelFixture.rootModel Ledger with Ledger = listed () }
            let broke = send (CapturedDiscarded (id, Error broken)) root
            Expect.isSome broke.Feedback "steht"
            let read = send (Components.Ledger.State.entryRefreshAnswer broke.Ledger id (Ok (Some row))) broke
            Expect.isNone read.Feedback "weg"

        testCase "Der Toast am PC zeigt den ganzen Satz" <| fun () ->
            let note = FailureLine.note (undoFailureLine "die Buchung zurückgenommen ist" broken)
            Expect.equal
                (FeedbackSlot.toastText (FeedbackSlot.ofNote Guid.Empty note))
                "Ob die Buchung zurückgenommen ist, ist unklar: keine Verbindung zum Server."
                "Satz"
    ]

// ============================================
// Entscheidungen im Durchgehen (ledger-v8ejy)
// ============================================

/// Diese Buchungen als Karten im Durchgehen, dieselben in der Liste dahinter.
let private walking (queue: LedgerEntryView list) : Model =
    let opened = { listed () with Entries = Success queue } |> step ReviewOpened
    step (ReviewQueueLoaded (opened.ReviewGeneration, [], Ok queue)) opened

let private cardOf (model: Model) = reviewCardOf model |> Option.map (fun card -> card.Id)
let private lineButton (model: Model) = model.Review |> Option.bind (fun r -> r.Last) |> Option.bind (fun last -> (reviewLastLine last).Button)

/// Die Aufrufe, die etwas ändern.
let private writes (sent: Msg list) =
    sent
    |> List.filter (function
        | RunReviewConfirm _ | RunReviewConfirmNew _ | RunReviewDiscard _ | RunRestoreDiscardedDuplicate _
        | RunRevokeCounterpartTakeover _ -> true
        | _ -> false)

/// Tippt den Knopf, bricht den Aufruf ab und beantwortet das Lesen: `Some` mit diesem Stand des Servers, `None` scheitert.
let private breaksOn (command: Command) (tap: Msg) (stored: LedgerEntryView option) (model: Model) : Model =
    let broke, sent, external = model |> step tap |> run (command.Answer broken)
    Expect.equal external NoOp "auf der Karte steht es in der Zeile, keine Meldung"
    let after, _, _ = serve { Stored = stored |> Option.defaultValue row; Reads = stored.IsSome } sent broke
    after

let private takenOver = { row with ReplacedCounterpartDate = Some (DateTime(2026, 12, 9)) }

/// Die Entscheidungen an der gezeigten Karte: Befehl, Knopf, Buchung davor, Zeile nach dem Erfolg.
let private decisions : (string * Msg * LedgerEntryView * (string * string option)) list =
    [ "Passt, weiter", ReviewConfirm, row, ("Passt", None)
      "Ist neu", ReviewConfirmNew, waiting, ("Als neu übernommen", None)
      "Verwerfen", ReviewDiscard, waiting, ("Verworfen", Some "Rückgängig")
      "Gegenbuchung zurückholen", StartRevokeCounterpartTakeover id, takenOver, ("Rückgängig", None) ]

/// Die Entscheidungen, nach denen die Karte weitergeht.
let private movesOn name = name = "Passt, weiter" || name = "Verwerfen"

[<Tests>]
let decisionTests =
    testList "Durchgehen: Entscheidung abgelehnt oder abgebrochen" [

        for name, tap, start, (doneText, doneButton) in decisions do
            let command = commandNamed name

            testCase $"{name}: abgelehnt steht rot in der Zeile, abgebrochen gelb, beide mit „Erneut“, die Karte bleibt" <| fun () ->
                let sending = walking [ start; other ] |> step tap
                let failed, sent, external = run (command.Answer refused) sending
                Expect.equal (lineOf failed |> List.map fst, external) ([ FeedbackError ], NoOp) "rot"
                Expect.stringContains (snd (lineOf failed).Head) "Geht nicht" "der Grund"
                Expect.isEmpty sent "liest nichts"
                Expect.equal (lineButton failed, cardOf failed) (Some "Erneut", Some id) "Erneut"
                let lost = walking [ start; other ] |> breaksOn command tap (Some start)
                Expect.equal (lineOf lost) [ FeedbackWarning, unclearSentence command ] "gelb, auch nach dem Lesen"
                Expect.equal (lineButton lost, cardOf lost) (Some "Erneut", Some id) "Erneut"
                Expect.equal (reviewCardOf lost) (Some start) "nicht angekommen: der Stand davor"

            testCase $"{name}: kam es trotz Abbruch an, bleibt die Karte mit dem neuen Stand stehen, „Erneut“ sendet nichts mehr" <| fun () ->
                let stored = arrived command start
                let after = walking [ start; other ] |> breaksOn command tap (Some stored)
                Expect.equal (reviewCardOf after) (Some stored) "die Karte springt nicht weg und zeigt den Stand des Servers"
                Expect.equal (lineOf after) [ FeedbackWarning, unclearSentence command ] "die Zeile bleibt gelb"
                for button in [ yield ReviewRetryLast; if movesOn name then yield tap ] do
                    let next, sent, _ = run button after
                    Expect.isEmpty (writes sent) $"{button}: kein zweiter Aufruf"
                    Expect.equal (cardOf next) (Some (if movesOn name then other.Id else id)) $"{button}: die Karte danach"
                    Expect.equal (lineOf next |> List.map fst, lineButton next) ([ FeedbackOk ], doneButton) $"{button}: ✓"
                    Expect.stringStarts (snd (lineOf next).Head) doneText $"{button}: was geschah"

            testCase $"{name}: ein Lesen von vor dem Abbruch lässt die Karte stehen" <| fun () ->
                let sending = walking [ start; other ] |> step tap
                let early = Components.Ledger.State.reviewRefreshAnswer sending id (Ok (Some (arrived command start)))
                let after = sending |> step (command.Answer broken) |> step early
                Expect.equal (cardOf after) (Some id) "dieselbe Karte"
                Expect.equal (lineOf after) [ FeedbackWarning, unclearSentence command ] "gelb"

            testCase $"{name}: scheitert auch das Lesen, geht „Erneut“ noch einmal hinaus" <| fun () ->
                let after = walking [ start; other ] |> breaksOn command tap None
                let again, sent, _ = run ReviewRetryLast after
                Expect.equal (List.length (writes sent)) 1 "ein Aufruf"
                Expect.equal (cardOf again) (Some id) "an derselben Karte"

        // „Ist neu“, „Verwerfen“ und seine Rücknahme lehnt der Server beim zweiten Mal ab, weil der erste Versuch ankam.
        testCase "Lehnt der Server den zweiten Versuch ab, weil der erste ankam, bleibt die Zeile nicht rot" <| fun () ->
            for name, tap, start, (doneText, _) in decisions do
                if name <> "Passt, weiter" then
                    let command = commandNamed name
                    let again = walking [ start; other ] |> breaksOn command tap None |> step ReviewRetryLast
                    let told, sent, _ = run (command.Answer refused) again
                    let after, _, _ = serve { Stored = arrived command start; Reads = true } sent told
                    Expect.equal (lineOf after |> List.map fst) [ FeedbackOk ] $"{name}: ✓"
                    Expect.stringStarts (snd (lineOf after).Head) doneText name
                    Expect.equal (reviewCardOf after) (Some (arrived command start)) $"{name}: die Karte bleibt"

        // Verifier-Fund zu ledger-v8ejy: die Karte sprang weiter, und danach stand rot „Nicht verworfen“ zu einer verworfenen Buchung.
        testCase "Geht „Erneut“ vor der Antwort des Neulesens hinaus, bleibt die Karte, und die Ablehnung danach steht nicht rot" <| fun () ->
            for name, tap, start, (doneText, doneButton) in decisions do
                let command = commandNamed name
                let stored = arrived command start
                let broke = walking [ start; other ] |> step tap |> step (command.Answer broken)
                let reading = Components.Ledger.State.reviewRefreshAnswer broke id (Ok (Some stored))
                for button in [ ReviewRetryLast; tap ] do
                    let again, sent, _ = run button broke
                    Expect.equal (List.length (writes sent)) 1 $"{name}, {button}: der zweite Versuch läuft"
                    let read = step reading again
                    Expect.equal (cardOf read) (Some id) $"{name}, {button}: die Karte bleibt"
                    // Bei „Passt“ gilt, solange der Prüfvermerk läuft, erst dessen Antwort.
                    if name <> "Passt, weiter" then
                        Expect.equal (reviewCardOf read) (Some stored) $"{name}, {button}: der Stand des Servers"
                        let told = step (command.Answer refused) read
                        Expect.equal (lineOf told |> List.map fst, lineButton told) ([ FeedbackOk ], doneButton) $"{name}, {button}: ✓"
                        Expect.stringStarts (snd (lineOf told).Head) doneText $"{name}, {button}: was geschah"
                        Expect.equal (cardOf told) (Some id) $"{name}, {button}: dieselbe Karte"

        testCase "Der zweite Versuch von „Passt, weiter“ geht weiter, auch wenn der erste ankam" <| fun () ->
            let again = walking [ row; other ] |> breaksOn (commandNamed "Passt, weiter") ReviewConfirm None |> step ReviewConfirm
            let reviewed : ReviewMarkState = { IsApproved = true; ClearedState = ReviewCleared }
            let after = again |> step (ReviewConfirmed (id, Ok { Previous = reviewed; Change = ReviewMarkUnchanged }))
            Expect.equal (cardOf after) (Some other.Id) "die nächste Karte"
            Expect.equal (lineButton after) None "ohne „Rückgängig“: der Vorzustand ist nicht bekannt"

        testCase "Verwerfen Rückgängig bricht ab: die gezeigte Karte bleibt, „Erneut“ sendet nur, wenn es nicht ankam" <| fun () ->
            let discarded = arrived (commandNamed "Verwerfen") waiting
            let command = commandNamed "Verwerfen Rückgängig"
            let undoing () =
                walking [ waiting; other ] |> step ReviewDiscard |> step (ReviewDiscarded (id, Ok ()))
            for listHasIt in [ true; false ] do
                let undoing () = if listHasIt then undoing () else { undoing () with SelectedFilter = None }
                Expect.equal (cardOf (undoing ())) (Some other.Id) "die nächste Karte"
                let failed = undoing () |> step ReviewUndoLast |> step (command.Answer refused)
                Expect.equal (lineOf failed) [ FeedbackError, "Rückgängig nicht möglich Geht nicht" ] "abgelehnt rot"
                let lost = undoing () |> breaksOn command ReviewUndoLast (Some discarded)
                Expect.equal (cardOf lost, lineOf lost) (Some other.Id, [ FeedbackWarning, unclearSentence command ]) "gelb, die Karte bleibt"
                let _, sent, _ = run ReviewRetryLast lost
                Expect.equal (writes sent) [ RunRestoreDiscardedDuplicate id ] "nicht angekommen: noch einmal"
                let came = undoing () |> breaksOn command ReviewUndoLast (Some waiting)
                Expect.equal (cardOf came, lineOf came) (Some other.Id, [ FeedbackWarning, unclearSentence command ]) "angekommen: ebenso"
                let back, sent, _ = run ReviewRetryLast came
                Expect.isEmpty (writes sent) "angekommen: kein Aufruf"
                Expect.equal (reviewCardOf back) (Some waiting) "die Karte steht wieder da"

        // Fund aus dem Review zu ledger-v8ejy: die Zeile blieb rot, und jedes „Erneut“ wurde wieder abgelehnt.
        testCase "Verwerfen Rückgängig kam an, der zweite Versuch wird abgelehnt: „Erneut“ holt die Karte, egal was zuerst antwortet" <| fun () ->
            let command = commandNamed "Verwerfen Rückgängig"
            for listHasIt in [ true; false ] do
                for readFirst in [ true; false ] do
                    let where = $"Liste {listHasIt}, erst gelesen {readFirst}"
                    let start = walking [ waiting; other ]
                    let start = if listHasIt then start else { start with SelectedFilter = None; Entries = NotAsked }
                    let broke = start |> step ReviewDiscard |> step (ReviewDiscarded (id, Ok ())) |> step ReviewUndoLast |> step (command.Answer broken)
                    let reading = Components.Ledger.State.entryRefreshAnswer broke id (Ok (Some waiting))
                    let again, sent, _ = run ReviewRetryLast broke
                    Expect.equal (writes sent) [ RunRestoreDiscardedDuplicate id ] $"{where}: noch einmal"
                    let told, sent, _ = (if readFirst then step reading again else again) |> run (command.Answer refused)
                    let after, _, _ = serve { Stored = waiting; Reads = true } sent told
                    Expect.equal (lineOf after |> List.map fst, lineButton after) ([ FeedbackOk ], Some "Erneut") $"{where}: nicht rot"
                    let back, sent, _ = run ReviewRetryLast after
                    Expect.isEmpty (writes sent) $"{where}: kein dritter Aufruf"
                    Expect.equal (reviewCardOf back) (Some waiting) $"{where}: die Karte steht wieder da"

        testCase "Mit offenen „Details“ steht „Gegenbuchung zurückholen“ gelb am Feld und geht mit dem Lesen" <| fun () ->
            let command = commandNamed "Gegenbuchung zurückholen"
            let broke, sent, _ = walking [ takenOver; other ] |> step ReviewShowDetails |> run (command.Answer broken)
            Expect.equal (shown broke) [ FeedbackWarning, unclearSentence command ] "am Feld"
            let after, _, _ = serve { Stored = takenOver; Reads = true } sent broke
            Expect.isEmpty (shown after) "weg"

        testCase "Ein offener Entwurf auf der Karte übersteht Abbruch und Neulesen und hält sie fest" <| fun () ->
            for name, start, tap in [ "Passt, weiter", row, ReviewConfirm; "Gegenbuchung zurückholen", takenOver, StartRevokeCounterpartTakeover id ] do
                let command = commandNamed name
                for editor, _, opened, typing, draftOf in editors do
                    let sending = walking [ start; other ] |> step tap
                    let editing =
                        { sending with
                            MemoEdit = opened.MemoEdit; AmountEdit = opened.AmountEdit; PayeeEdit = opened.PayeeEdit; SplitEditor = opened.SplitEditor }
                    let broke, sent, _ = run (command.Answer broken) editing
                    let typed = step typing broke
                    // „Gegenbuchung zurückholen“ kam hier nicht an (eine wartende Buchung nähme keine Eingabe mehr an); das Memo
                    // vom Server zeigt, dass gelesen wurde.
                    let stored = if name = "Passt, weiter" then arrived command row else { start with Memo = Some "vom Server" }
                    let after, _, _ = serve { Stored = stored; Reads = true } sent typed
                    Expect.notEqual (draftOf after) "zu" $"{name}, {editor}: offen"
                    Expect.equal (draftOf after, cardOf after) (draftOf typed, Some id) $"{name}, {editor}: Entwurf und Karte"
                    Expect.equal (reviewCardOf after) (Some stored) $"{name}, {editor}: die Buchung dahinter ist neu"
    ]

/// Was am Server aussteht: der Aufruf der Entscheidung oder ein Lesen mit dem Stand bei seinem Start.
type private WalkPending =
    | Write
    | Reading of Msg

type private WalkWorld = { Arrived: bool; Waiting: WalkPending list }

[<Tests>]
let walkOrderTests =
    testCase "Durchgehen: in jeder Reihenfolge von Tipp, Abbruch, Antwort und Lesen sagt die Zeile die Wahrheit, und die Karte springt nicht" <| fun () ->
        let mutable visited, refusedAfterArrival = 0, 0
        for name, tap, start, _ in decisions do
            let command = commandNamed name
            let storedIn (world: WalkWorld) = if world.Arrived then arrived command start else start
            let succeeded : Msg =
                match name with
                | "Passt, weiter" -> ReviewConfirmed (id, Ok { Previous = unreviewed; Change = ReviewMarkChanged })
                | "Ist neu" -> ReviewConfirmedNew (id, Ok ())
                | "Verwerfen" -> ReviewDiscarded (id, Ok ())
                | _ -> CounterpartTakeoverRevoked (id, Ok ())
            let unchanged = ReviewConfirmed (id, Ok { Previous = { IsApproved = true; ClearedState = ReviewCleared }; Change = ReviewMarkUnchanged })
            /// Schickt eine Nachricht und merkt, was daraus zum Server geht. Liste, Kontostände und Vorschläge bleiben aus.
            let rec send (msg: Msg) (model: Model, world: WalkWorld) : Model * WalkWorld =
                match msg with
                | _ when not (List.isEmpty (writes [ msg ])) -> model, { world with Waiting = world.Waiting @ [ Write ] }
                | RunReviewRefresh entryId when entryId = id ->
                    model, { world with Waiting = world.Waiting @ [ Reading (Components.Ledger.State.reviewRefreshAnswer model id (Ok (Some (storedIn world)))) ] }
                | RunRefreshEntry entryId when entryId = id ->
                    model, { world with Waiting = world.Waiting @ [ Reading (Components.Ledger.State.entryRefreshAnswer model id (Ok (Some (storedIn world)))) ] }
                | RunReviewRefresh _ | RunRefreshEntry _ | RefreshEntries | RunRefreshEntries | LoadBalances | LoadCategories
                | RunRefreshTotals | LoadHistory _ | RunReviewSuggestions _ | RunReviewMatch _ | ReviewFieldFlashEnded _ -> model, world
                | _ ->
                    let model', sent, _ = run msg model
                    sent |> List.fold (fun state next -> send next state) (model', world)
            let rec walk (depth: int) (path: string list) (skipped: bool) (model: Model, world: WalkWorld) =
                visited <- visited + 1
                let shown () = name + ": " + String.concat " → " (List.rev path)
                Expect.isLessThanOrEqual (world.Waiting |> List.filter ((=) Write) |> List.length) 1 $"höchstens ein Aufruf zugleich: {shown ()}"
                let tones = lineOf model |> List.map fst
                if not world.Arrived then
                    Expect.isFalse (tones = [ FeedbackOk ] && not skipped) $"grün nur, wenn es ankam: {shown ()}"
                    if not skipped then Expect.equal (cardOf model) (Some id) $"die Karte bleibt, solange nichts ankam: {shown ()}"
                if List.isEmpty world.Waiting then
                    if world.Arrived then Expect.notEqual tones [ FeedbackError ] $"nicht rot, wenn es ankam: {shown ()}"
                    if cardOf model = Some id then
                        Expect.equal (reviewCardOf model) (Some (storedIn world)) $"die Karte zeigt den Stand des Servers: {shown ()}"
                if depth > 0 then
                    for step', msg in [ "Tipp", tap; "Erneut", ReviewRetryLast; "Später", ReviewSkip ] do
                        // An einer anderen Karte ist der Knopf eine andere Entscheidung, nach dem Erfolg beginnt nichts Neues.
                        let applies =
                            match step' with
                            | "Tipp" -> cardOf model = Some id && not world.Arrived
                            | "Später" -> cardOf model = Some id && not skipped
                            | _ -> true
                        if applies then
                            let model', world' = send msg (model, world)
                            if step' = "Erneut" && world.Arrived && List.isEmpty world.Waiting then
                                Expect.isFalse (List.contains Write world'.Waiting) $"„Erneut“ sendet nichts, wenn es ankam: {shown ()}"
                            if (model', world') <> (model, world) then
                                walk (depth - 1) (step' :: path) (skipped || step' = "Später") (model', world')
                    world.Waiting
                    |> List.iteri (fun i waiting ->
                        let rest = { world with Waiting = List.removeAt i world.Waiting }
                        match waiting with
                        | Reading answer -> walk (depth - 1) ("gelesen" :: path) skipped (send answer (model, rest))
                        | Write ->
                            let answered =
                                if not world.Arrived then succeeded
                                elif name = "Passt, weiter" then unchanged
                                else command.Answer refused
                            if world.Arrived && name <> "Passt, weiter" then refusedAfterArrival <- refusedAfterArrival + 1
                            for how, msg, world' in
                                [ "Antwort", answered, { rest with Arrived = true }
                                  "verloren, angekommen", command.Answer broken, { rest with Arrived = true }
                                  "verloren", command.Answer broken, rest ] do
                                walk (depth - 1) (how :: path) skipped (send msg (model, world')))
            walk 7 [] false (walking [ start; other ], { Arrived = false; Waiting = [] })
        Expect.isGreaterThan visited 3000 "die Aufzählung läuft wirklich"
        Expect.isGreaterThan refusedAfterArrival 100 "der Server lehnt einen zweiten Versuch ab"

// ============================================
// Sammelaktionen (ledger-v8ejy)
// ============================================

type private Batch =
    { Name: string
      Answer: CallFailure -> Msg
      Run: BatchRun
      Title: string
      Unclear: string
      Categories: bool }

let private batches : Batch list =
    [ { Name = "Geprüft"; Answer = (fun f -> ReviewMarkBatchDone (Error f)); Run = ReviewMarkBatchRun; Title = "Nicht geprüft"; Unclear = "die Buchungen geprüft sind"; Categories = false }
      { Name = "Geprüft Rückgängig"; Answer = (fun f -> ReviewMarkBatchRestored ([], Error f)); Run = ReviewMarkBatchRun; Title = "Rückgängig nicht möglich"; Unclear = "die Prüfvermerke zurückgesetzt sind"; Categories = false }
      { Name = "Kategorie"; Answer = (fun f -> CategoryBatchDone (Some home.CategoryId, Error f)); Run = CategoryBatchRun; Title = "Kategorie nicht geändert"; Unclear = "die Kategorien geändert sind"; Categories = true }
      { Name = "Kategorie Rückgängig"; Answer = (fun f -> CategoryBatchRestored [ Some home, Error f ]); Run = CategoryBatchRun; Title = "Rückgängig nicht möglich"; Unclear = "die Kategorien zurückgesetzt sind"; Categories = true } ]

let private batchNamed (name: string) = batches |> List.find (fun b -> b.Name = name)
let private batchSentence (batch: Batch) = $"Ob {batch.Unclear}, ist unklar: keine Verbindung zum Server."

/// Beide Buchungen gewählt, die Sammelaktion läuft.
let private picked (batch: Batch) : Model =
    { listed () with Selection = Picked (Set.ofList [ id; other.Id ]); SelectionMode = true; BatchRunning = Some batch.Run }

let private withdrawn (externals: ExternalMsg list) = externals |> List.exists (function WithdrawFeedback _ -> true | _ -> false)

[<Tests>]
let batchTests =
    testList "Kassenbuch, Sammelaktionen: Ablehnung rot, Abbruch gelb" [

        for batch in batches do
            testCase $"{batch.Name}: abgelehnt rot, nichts lädt, die Auswahl bleibt" <| fun () ->
                let after, sent, external = run (batch.Answer refused) (picked batch)
                Expect.equal external (PostFeedback { Tone = FeedbackError; Action = batch.Title; Detail = Some "Geht nicht"; Act = None }) "rot"
                Expect.isEmpty sent "nichts"
                Expect.equal (after.Selection, after.BatchRunning) ((picked batch).Selection, None) "Auswahl steht, Aktion frei"

            testCase $"{batch.Name}: abgebrochen gelb ohne Zahl, die Liste lädt neu, die Auswahl bleibt, danach geht die Meldung" <| fun () ->
                let broke, sent, external = run (batch.Answer broken) (picked batch)
                Expect.equal (said external) [ FeedbackWarning, batchSentence batch ] "gelb"
                Expect.contains sent RefreshEntries "die Liste"
                Expect.equal (List.contains LoadCategories sent) batch.Categories "Beträge der Kategorien nur bei Kategorien"
                let stored = { row with NeedsReview = false; CategoryId = Some homeId; CategoryName = Some "Haushalt" }
                let after, _, externals = serve { Stored = stored; Reads = true } sent broke
                Expect.equal (after.Entries |> RemoteData.withDefault [] |> List.head) stored "Stand des Servers"
                Expect.equal (after.Selection, after.SelectionMode) ((picked batch).Selection, true) "die Auswahl steht noch"
                Expect.isTrue (withdrawn externals) "die Meldung geht"

            // Die Meldung der gescheiterten Liste hätte die gelbe sonst ersetzt, und die Zeilen selbst tragen keinen Hinweis.
            testCase $"{batch.Name}: scheitert das Lesen, bleibt die gelbe Meldung, ein späteres nimmt sie weg" <| fun () ->
                let broke, sent, external = run (batch.Answer broken) (picked batch)
                let failed, _, externals = serve { Stored = row; Reads = false } sent broke
                Expect.equal (externals |> List.filter ((<>) NoOp) |> List.distinct) [ external ] "dieselbe Meldung"
                let _, _, externals = serve { Stored = row; Reads = true } [ RefreshEntries ] failed
                Expect.isTrue (withdrawn externals) "weg"

            testCase $"{batch.Name}: ein Lesen von vor dem Abbruch und „Weitere laden“ allein nehmen die Meldung nicht weg" <| fun () ->
                let refreshing = picked batch |> step RefreshEntries
                let early = Components.Ledger.State.refreshRequest refreshing |> Option.map (fun (_, toMsg) -> toMsg (Ok (pageOf [ row; other ])))
                let _, _, external = refreshing |> step (batch.Answer broken) |> run early.Value
                Expect.equal external NoOp "früheres Nachladen"
                let paging = { picked batch with HasMoreEntries = true } |> step (batch.Answer broken) |> step LoadMoreEntries
                let more = Components.Ledger.State.entriesPageAnswer paging 1 (Ok (pageOf [ entryOf 3 ]))
                let _, _, external = run more paging
                Expect.equal external NoOp "nur eine weitere Seite"

        testCase "Bricht beim „Rückgängig“ der Kategorie der zweite von drei Aufrufen ab, geht der dritte nicht hinaus" <| fun () ->
            let calls = ResizeArray<int>()
            let call (n: int) : Async<Result<string, string>> =
                async {
                    calls.Add n
                    if n = 2 then
                        return raise (Fable.Remoting.Client.ProxyRequestException ({ StatusCode = 0; ResponseBody = "" }, "Http error (0)", ""))
                    return Ok $"Antwort {n}"
                }
            let answer = Retry.sendingEach call [ 1; 2; 3 ] (fun results -> results) |> Tests.CmdTiming.firstDispatchedAfter 10000 |> fst
            Expect.equal answer [ 1, Ok "Antwort 1"; 2, Error broken ] "eine Antwort mit beiden Ergebnissen"
            Expect.equal (List.ofSeq calls) [ 1; 2 ] "der dritte wird nicht gesendet"

        testCase "Eine Ablehnung hält die übrigen Aufrufe nicht auf" <| fun () ->
            let call (n: int) : Async<Result<int, string>> = async { return if n = 2 then Error "Geht nicht" else Ok n }
            let answer = Retry.sendingEach call [ 1; 2; 3 ] (fun results -> results) |> Tests.CmdTiming.firstDispatchedAfter 10000 |> fst
            Expect.equal answer [ 1, Ok 1; 2, Error refused; 3, Ok 3 ] "alle drei"

        testCase "Die Ergebnisse vor dem Abbruch sind eingetragen, die Meldung ist gelb, eine neue Auswahl bleibt" <| fun () ->
            let first : CategoryBatchOutcome =
                { Changed = [ { EntryId = id; Previous = None } ]; UnchangedCount = 0; Skipped = [] }
            let answer rest = CategoryBatchRestored ([ Some home, Ok first ] @ rest)
            let start = { picked (batchNamed "Kategorie Rückgängig") with Selection = Picked (Set.singleton other.Id) }
            let categoriesOf (model: Model) = model.Entries |> RemoteData.withDefault [] |> List.map (fun e -> e.CategoryId)
            for name, rest in [ "Abbruch", [ None, Error broken ]; "Ablehnung davor", [ None, Error refused; None, Error broken ] ] do
                let after, sent, external = run (answer rest) start
                Expect.equal (categoriesOf after) [ Some homeId; other.CategoryId ] $"{name}: der erste ist eingetragen"
                Expect.equal (said external) [ FeedbackWarning, batchSentence (batchNamed "Kategorie Rückgängig") ] $"{name}: gelb"
                Expect.equal (after.Selection, after.BatchRunning) (start.Selection, None) $"{name}: Auswahl"
                Expect.containsAll sent [ RefreshEntries; LoadCategories ] $"{name}: lädt neu"

        testCase "Eine Buchung mit eigenem unklarem Stand: die Liste nach der Sammelaktion nimmt beide Hinweise weg" <| fun () ->
            for batch in batches do
                let own = picked batch |> step (MemoSet (id, Error broken))
                let early = Components.Ledger.State.entryRefreshAnswer own id (Ok (Some row))
                let broke, sent, _ = run (batch.Answer broken) own
                let read, _, external = run early broke
                Expect.isEmpty (shown read) $"{batch.Name}: ihr eigenes Lesen gilt weiter für das Memo"
                Expect.equal external NoOp $"{batch.Name}: aber nicht für die Sammelaktion"
                let after, _, externals = serve { Stored = row; Reads = true } sent broke
                Expect.isEmpty (shown after) $"{batch.Name}: beide weg"
                Expect.isTrue (withdrawn externals) $"{batch.Name}: samt Meldung"

        testCase "Gelingt die Sammelaktion danach, liest BB, was noch unklar ist: „ohne Änderung“ heißt, dass der erste Versuch ankam" <| fun () ->
            let none : ReviewMarkBatchOutcome = { Changed = []; UnchangedCount = 2; FailedCount = 0; HeldCount = 0 }
            let own = picked (batchNamed "Geprüft") |> step (EntryCategorySet (id, Some home.CategoryId, Error broken))
            let _, sent, _ = run (ReviewMarkBatchDone (Ok none)) own
            Expect.contains sent (RunRefreshEntry id) "die einzelne Buchung"
            let broke, sent, _ = run ((batchNamed "Geprüft").Answer broken) (picked (batchNamed "Geprüft"))
            let failed, _, _ = serve { Stored = row; Reads = false } sent broke
            let again, sent, _ = run (ReviewMarkBatchDone (Ok none)) { failed with BatchRunning = Some ReviewMarkBatchRun }
            let after, _, _ = serve { Stored = { row with NeedsReview = false }; Reads = true } sent again
            Expect.isFalse (after.Entries |> RemoteData.withDefault [] |> List.head).NeedsReview "die Liste zeigt den ersten Versuch"
            let _, sent, _ = run (ReviewMarkBatchDone (Ok none)) (picked (batchNamed "Geprüft"))
            Expect.isEmpty sent "ohne unklaren Stand lädt nichts"

        // Fund aus dem Review zu ledger-v8ejy: die alte gelbe Meldung ersetzte den Erfolg samt „Rückgängig“.
        testCase "Antwortet der zweite Versuch und scheitert das Lesen danach, kommt die alte gelbe Meldung nicht wieder" <| fun () ->
            for batch in batches do
                let broke, sent, _ = run (batch.Answer broken) (picked batch)
                let failed, _, _ = serve { Stored = row; Reads = false } sent broke
                let again, sent, _ = run (batch.Answer refused) (batch |> picked |> fun m -> { failed with BatchRunning = m.BatchRunning })
                let _, _, externals = serve { Stored = row; Reads = false } sent again
                Expect.isFalse (externals |> List.collect said |> List.contains (FeedbackWarning, batchSentence batch)) batch.Name

        testCase "Steht „Neu laden“ da, liest BB nach dem Abbruch einer Sammelaktion trotzdem die Liste" <| fun () ->
            for batch in batches do
                let broke = picked batch |> step (batch.Answer broken) |> step RefreshEntries
                let _, toMsg = (Components.Ledger.State.refreshRequest broke).Value
                let answer = toMsg (Ok (pageOf [ row; other ]))
                // Während des Lesens ändert ein Einzelbefehl eine Zeile, die Antwort gilt nicht mehr.
                let changed = { broke with Entries = Success [ row; { other with CategoryId = Some homeId } ]; OrderStale = true }
                let _, sent, _ = run answer changed
                Expect.contains sent RefreshEntries batch.Name

        testCase "Das offene Detail einer Buchung, die mit der Prüfung die Liste verlässt, zeigt den neuen Stand" <| fun () ->
            let batch = batchNamed "Geprüft"
            let open' = { picked batch with DetailFor = Some row; OnlyNeedsReview = true; Entries = Success [ other ] }
            let broke, sent, _ = run (batch.Answer broken) open'
            let after, _, _ = serve { Stored = { row with NeedsReview = false }; Reads = true } (sent |> List.filter ((<>) RefreshEntries)) broke
            Expect.equal (after.DetailFor |> Option.map (fun d -> d.NeedsReview)) (Some false) "geprüft"

        testCase "Die Rückfrage für die Auswahl: gelb mit eigenem Satz, die Meldung geht mit der Liste" <| fun () ->
            for answer in [ QuestionBatchDone (BatchAsk lenaUser, Error broken); QuestionBatchUndone (Error broken) ] do
                let broke, sent, external = run answer (picked (batchNamed "Geprüft"))
                Expect.equal (said external |> List.map fst) [ FeedbackWarning ] "gelb"
                Expect.equal (sent |> List.filter ((=) RefreshEntries) |> List.length) 1 "die Liste, einmal"
                let _, _, externals = serve { Stored = row; Reads = true } sent broke
                Expect.isTrue (withdrawn externals) "die Meldung geht"
    ]

// ============================================
// „Neue Buchung“ (ledger-v8ejy)
// ============================================

let private bookingId = Guid.Parse "0195e800-0000-7000-8000-0000000000c1"
let private booking = { entryOf 7 with Id = bookingId; Payee = Some "Bäckerei Lange"; Amount = eur -8.6m }

/// Das ausgefüllte Formular im Kassenbuch, „Buchung anlegen“ läuft.
let private booking' () : Model =
    let form =
        { Components.Ledger.Capture.emptyForm (DateTime(2026, 12, 30)) with
            AmountText = "8,60"; AccountId = Some row.AccountId; Payee = "Bäckerei Lange" }
    let defaults : LedgerBookingDefaults =
        { Today = DateTime(2026, 12, 30); ImportAccountId = None; LastUsedAccountId = None; QuickAddAccountId = None; Recent = [] }
    { listed () with
        Capture = Some { Components.Ledger.Capture.opening with EntryId = Some bookingId; Defaults = Success defaults; Form = form } }
    |> step SubmitCapture

let private submitFailure (model: Model) =
    model.Capture |> Option.bind (fun c -> c.SubmitFailure) |> Option.map (fun line -> line.Tone, FailureLine.sentence line)

let private bookingUnclear = "Ob die Buchung angelegt ist, ist unklar: keine Verbindung zum Server."

[<Tests>]
let captureTests =
    testList "Neue Buchung: Ablehnung rot, Abbruch gelb" [

        testCase "abgelehnt steht rot im Formular, abgebrochen gelb, es bleibt offen und bedienbar" <| fun () ->
            for failure, expected in [ refused, (FeedbackError, "Nicht angelegt: Geht nicht"); broken, (FeedbackWarning, bookingUnclear) ] do
                let after, _, external = run (CaptureSubmitted (Error failure)) (booking' ())
                Expect.equal (submitFailure after) (Some expected) "im Formular"
                Expect.equal external NoOp "keine Meldung daneben"
                Expect.isFalse after.Capture.Value.Saving "bedienbar"
                Expect.equal after.Capture.Value.Form.AmountText "8,60" "die Eingaben"

        testCase "Ist das Formular nicht zu sehen, meldet es die Leiste, die gelbe Meldung geht mit dem Lesen, das Formular behält sie" <| fun () ->
            let away = booking' () |> Components.Ledger.State.captureShownAt Components.Ledger.Capture.OffPage
            let _, _, external = run (CaptureSubmitted (Error refused)) away
            Expect.equal (said external) [ FeedbackError, "Nicht angelegt · Geht nicht" ] "rot"
            // Steht die Buchung schon da, klänge „Nicht angelegt“, als fehle sie (Roman, 2026-12-30).
            let already = CallRefused "Diese Buchung steht schon im Kassenbuch. Für eine weitere das Formular schließen und neu öffnen."
            let _, _, external = run (CaptureSubmitted (Error already)) away
            Expect.equal
                (said external)
                [ FeedbackError, "Diese Buchung steht schon im Kassenbuch · Für eine weitere das Formular schließen und neu öffnen." ]
                "schon da: ohne „Nicht angelegt“"
            let broke, sent, external = run (CaptureSubmitted (Error broken)) away
            Expect.equal (said external) [ FeedbackWarning, bookingUnclear ] "gelb"
            let after, _, externals = serve { Stored = booking; Reads = true } sent broke
            Expect.isTrue (withdrawn externals) "weg"
            Expect.equal (submitFailure after) (Some (FeedbackWarning, bookingUnclear)) "im Formular bleibt sie"

        testCase "Kam sie trotz Abbruch an, steht sie nach dem Neuladen in der Liste, der zweite Versuch trägt dieselbe Id und legt nichts an" <| fun () ->
            // Der Server bucht je Id einmal und lehnt danach ab (`addLedgerBooking`, geprüft in `LedgerBookingCaptureTests`).
            let stored = ResizeArray [ bookingId ]
            let broke, sent, _ = run (CaptureSubmitted (Error broken)) (booking' ())
            Expect.containsAll sent [ RefreshEntries; LoadBalances; LoadCategories; RunRefreshEntry bookingId ] "liest neu"
            Expect.equal (sent |> List.filter ((=) LoadBalances) |> List.length) 1 "die Kontostände einmal"
            let read, _, _ = serve { Stored = booking; Reads = true } sent broke
            Expect.contains (read.Entries |> RemoteData.withDefault [] |> List.map (fun e -> e.Id)) bookingId "in der Liste"
            Expect.equal (submitFailure read) (Some (FeedbackWarning, bookingUnclear)) "das Formular bleibt offen und gelb"
            let again, sent, _ = run SubmitCapture read
            Expect.equal (submitFailure again) None "der Hinweis geht mit dem neuen Versuch"
            let answer =
                match sent with
                | [ RunSubmitCapture request ] when request.EntryId |> Option.exists stored.Contains ->
                    Error (CallRefused "Diese Buchung steht schon im Kassenbuch. Für eine weitere das Formular schließen und neu öffnen.")
                | other -> failtestf "ein Aufruf mit derselben Id erwartet, war %A" other
            let told, sent, _ = run (CaptureSubmitted answer) again
            let line = told.Capture.Value.SubmitFailure.Value
            let sheet = Components.Ledger.View.failureSheetLine (Components.Ledger.View.captureRefusedTitle line) line
            Expect.equal
                (sheet.Tone, $"{sheet.Action} {sheet.Detail.Value}", Components.Ledger.View.captureRefusedText line)
                (Feedback.Tone.Error, bookingAlreadyRecordedText, bookingAlreadyRecordedText)
                "am Handy und am PC der Satz des Servers, ohne „Nicht angelegt“"
            Expect.contains sent RefreshEntries "die Liste lädt noch einmal, falls das Lesen davor scheiterte"
    ]

// ============================================
// Reihenfolgen von Abbruch und Lesen (ledger-v8ejy, Doktrin Punkt 20)
// ============================================

/// Ein laufendes Lesen, wie es der Test selbst notiert.
type private Reading =
    { Started: int
      OfList: bool
      /// Bringt es, was der Hinweis meint?
      Covers: bool
      Answer: bool -> Msg }

/// Stand einer Reihenfolge: das Modell und daneben, was der Test über Abbrüche und Lesen weiß.
type private Way =
    { Model: Model
      Clock: int
      LastBreak: int option
      LastListStart: int
      Pending: Reading list
      /// Orakel: seit dem letzten Abbruch kam ein später begonnenes, nicht überholtes Lesen erfolgreich an.
      Read: bool
      /// Die gelbe Meldung in Leiste oder Toast, bis `WithdrawFeedback` sie nennt.
      Note: FeedbackNote option }

type private Step =
    | Breaks
    | Starts of Msg
    | Arrives of int * ok: bool

/// Was der Hinweis meint: eine Buchung oder die Auswahl.
type private Target =
    | Entry of LedgerEntryView
    | Whole

let private third = entryOf 3

/// Zwei Zeilen je Seite, die dritte Buchung steht auf der zweiten.
let private rowsUpTo (pages: int) = [ row; other; third ] |> List.truncate (2 * pages)

let rec private take (target: Target) (way: Way) (msg: Msg) : Way =
    let model, cmd, external = Components.Ledger.State.update msg way.Model
    let note =
        match external with
        | WithdrawFeedback (note, _) when way.Note = Some note -> None
        | PostFeedback note when note.Action.StartsWith "Ob " -> Some note
        | _ -> way.Note
    let brings (rows: LedgerEntryView list) =
        match target with
        | Entry entry -> rows |> List.exists (fun e -> e.Id = entry.Id)
        | Whole -> true
    dispatched cmd
    |> List.fold
        (fun way sent ->
            let starts ofList covers answer =
                let clock = way.Clock + 1
                { way with
                    Clock = clock
                    LastListStart = (if ofList then clock else way.LastListStart)
                    Pending = way.Pending @ [ { Started = clock; OfList = ofList; Covers = covers; Answer = answer } ] }
            let answered value ok = if ok then Ok value else Error "keine Verbindung zum Server"
            match sent with
            | RefreshEntries -> take target way sent
            | RunRefreshEntries ->
                match Components.Ledger.State.refreshRequest way.Model with
                | Some (query, answer) ->
                    let rows = rowsUpTo (query.PageSize / pageSize)
                    starts true (brings rows) (answered { pageOf rows with TotalCount = 3 } >> answer)
                | None -> way
            | RunLoadEntriesPage page ->
                let rows = rowsUpTo (page + 1) |> List.skip (2 * page)
                starts true (target <> Whole && brings rows) (answered { pageOf rows with TotalCount = 3 } >> Components.Ledger.State.entriesPageAnswer way.Model page)
            | RunRefreshEntry entryId ->
                let entry = [ row; other; third ] |> List.find (fun e -> e.Id = entryId)
                starts false (target = Entry entry) (answered (Some entry) >> Components.Ledger.State.entryRefreshAnswer way.Model entryId)
            | _ -> way)
        { way with Model = model; Note = note }

let private follow (target: Target) (answer: Msg) (way: Way) (step: Step) : Way =
    match step with
    | Starts msg -> take target way msg
    | Breaks ->
        let clock = way.Clock + 1
        take target { way with Clock = clock; LastBreak = Some clock; Read = false } answer
    | Arrives (index, ok) ->
        let reading = way.Pending.[index]
        let overtaken = reading.OfList && reading.Started < way.LastListStart
        let counts = ok && reading.Covers && not overtaken && (way.LastBreak |> Option.exists (fun at -> reading.Started > at))
        take target { way with Pending = List.removeAt index way.Pending; Read = way.Read || counts } (reading.Answer ok)

/// Geht jede Reihenfolge dieser Länge durch und vergleicht nach jedem Schritt mit dem Orakel. Liefert die Zahl der Reihenfolgen.
let private walkAll (name: string) (depth: int) (target: Target) (answer: Msg) (start: Model) : int =
    let mutable count = 0
    let rec walk (left: int) (path: Step list) (way: Way) =
        if left = 0 then count <- count + 1
        else
            let steps =
                [ yield Breaks
                  yield Starts RefreshEntries
                  yield Starts LoadMoreEntries
                  match target with
                  | Entry entry -> yield Starts (RunRefreshEntry entry.Id)
                  | Whole -> ()
                  for index in 0 .. way.Pending.Length - 1 do
                      yield Arrives (index, true)
                      yield Arrives (index, false) ]
            for step in steps do
                let next =
                    match step with
                    // Ein weiteres Lesen der Buchung geht direkt hinaus, etwa beim Öffnen des Details.
                    | Starts (RunRefreshEntry _) ->
                        let entry = match target with Entry entry -> entry | Whole -> row
                        let clock = way.Clock + 1
                        let toMsg = Components.Ledger.State.entryRefreshAnswer way.Model entry.Id
                        { way with
                            Clock = clock
                            Pending =
                                way.Pending
                                @ [ { Started = clock; OfList = false; Covers = true
                                      Answer = fun ok -> toMsg (if ok then Ok (Some entry) else Error "keine Verbindung zum Server") } ] }
                    | _ -> follow target answer way step
                if next.LastBreak.IsSome then
                    let hint = next.Note.IsSome || (shown next.Model |> List.exists (fun (tone, _) -> tone = FeedbackWarning))
                    if hint = next.Read then
                        failtestf "%s: nach %A steht der gelbe Hinweis: %b, erwartet %b" name (List.rev (step :: path)) hint (not next.Read)
                walk (left - 1) (step :: path) next
    walk depth [] { Model = start; Clock = 0; LastBreak = None; LastListStart = 0; Pending = []; Read = false; Note = None }
    count

/// Die erste Seite ist geladen, eine zweite gibt es.
let private paged () : Model = { listed () with TotalCount = 3; HasMoreEntries = true }

[<Tests>]
let orderTests =
    testList "Kassenbuch: nur ein nach dem letzten Abbruch begonnenes Lesen nimmt den gelben Hinweis weg" [
        for command in commands do
            testCase $"{command.Name}: in jeder Reihenfolge von Abbruch, Lesen der Buchung, der Liste und „Weitere laden“" <| fun () ->
                Expect.isGreaterThan (walkAll command.Name 4 (Entry row) (command.Answer broken) (paged ())) 1000 "Reihenfolgen"

        testCase "Bei einer Buchung auf der nächsten Seite zählt „Weitere laden“ nur, wenn es nach dem Abbruch begann" <| fun () ->
            let model = { paged () with DetailFor = Some third }
            let count = walkAll "Memo auf Seite 2" 5 (Entry third) (MemoSet (third.Id, Error broken)) model
            Expect.isGreaterThan count 1000 "Reihenfolgen"

        for batch in batches do
            testCase $"{batch.Name} für die Auswahl: nur die ganze Liste zählt, nicht „Weitere laden“" <| fun () ->
                Expect.isGreaterThan (walkAll batch.Name 5 Whole (batch.Answer broken) (paged ())) 1000 "Reihenfolgen"
    ]
