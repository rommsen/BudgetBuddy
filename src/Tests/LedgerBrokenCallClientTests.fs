module LedgerBrokenCallClientTests

// ledger-y73w7: Lehnt BB eine Änderung an einer Buchung ab, steht es rot. Bricht der Aufruf ab, kann sie angekommen sein:
// dann steht gelb „Ob …, ist unklar: <Grund>.“, BB liest die Buchung neu, und der gelbe Hinweis geht mit diesem Lesen.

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
    step (ReviewQueueLoaded (opened.ReviewGeneration, Ok [ row; other ])) opened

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
      { Name = "Anlegen Rückgängig"; Answer = (fun f -> CapturedDiscarded (id, Error f)); Unclear = "die Buchung zurückgenommen ist"; Reads = Money } ]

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
    | "Geprüft" | "Geprüft per Wisch" -> { entry with NeedsReview = false }
    | "Geprüft Rückgängig" | "Als ungeprüft markieren" -> { entry with NeedsReview = true }
    | "Kategorie" | "Kategorie Rückgängig" -> { entry with CategoryId = Some homeId; CategoryName = Some "Haushalt" }
    | "Übertrag" | "Übertrag Rückgängig" -> { entry with IsTransfer = true; TransferAccountId = Some toB; CategoryId = None }
    | "Memo" | "Memo Rückgängig" -> { entry with Memo = Some "Grillfest" }
    | "Betrag" | "Betrag Rückgängig" -> { entry with Amount = eur -45m }
    | "Payee" | "Payee Rückgängig" -> { entry with Payee = Some "Rewe" }
    | "Aufteilung" | "Aufteilung mit Betrag" -> { entry with Splits = lines; CategoryId = None }
    | "Aufteilung Rückgängig" -> { entry with Splits = [] }
    | "Löschen" | "Anlegen Rückgängig" -> { entry with Removal = Some RemovedDeleted }
    | _ -> entry

/// Die Buchung vor dem Befehl, so dass seine Änderung an ihr zu sehen ist.
let private startOf (command: Command) : LedgerEntryView =
    match command.Name with
    | "Geprüft Rückgängig" | "Als ungeprüft markieren" -> { row with NeedsReview = false }
    | "Aufteilung Rückgängig" -> { row with Splits = lines; CategoryId = None; CategoryName = None }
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
                // „Löschen Rückgängig“ hat einen eigenen Test: die gelöschte Buchung steht nicht in der Liste.
                if command.Name <> "Löschen Rückgängig" then Expect.notEqual (arrived command start) start "die Änderung ist zu sehen"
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
