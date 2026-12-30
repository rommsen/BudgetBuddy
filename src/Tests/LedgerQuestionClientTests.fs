module LedgerQuestionClientTests

// Rückfrage an einen Nutzer im Kassenbuch (ledger-p2hd0): Bausteine von Detail, Zeile und Leiste, Reducer für eine
// Buchung und für die Auswahl. Der Proxy-Aufruf steckt hinter `Run...` und läuft unter .NET nicht.

open System
open Expecto
open Shared.Domain
open Server.Users
open Types
open Components.Ledger.Types
open Components.Ledger.View

let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }
let private account = Guid.Parse "0195e900-0000-7000-8000-00000000f2a6"
let private idOf (n: int) = Guid.Parse $"0195f2a6-0000-7000-8000-{n:D12}"

let private entryOf (n: int) : LedgerEntryView =
    { UserName = None; Id = idOf n; AccountId = account; Date = DateTime(2026, 12, n); Amount = eur -10m; Payee = Some $"Payee {n}"
      Memo = None; CategoryName = None; CategoryId = None; CategoryGroupName = None; Reconciled = false
      SplitCategoryGroupNames = Map.empty; Splits = []; Origin = MirroredFromYnab; Removal = None; NeedsReview = false
      Flag = NoFlag; OpenQuestion = None; IsTransfer = false; TransferAccountId = None; AmountLockReason = None
      SplitLockReason = None; ExternalLinks = []; PossibleDuplicate = None; CategoryFromOrderId = false; ReplacedCounterpartDate = None }

let private asking (question: Guid -> OpenQuestionView) (n: int) = { entryOf n with OpenQuestion = Some (question (idOf n)) }
let private lenaQuestion (n: int) = asking toLena n
let private myQuestion (n: int) = asking toMe n

let private modelWith (rows: LedgerEntryView list) : Model =
    let model, _ = Components.Ledger.State.init ()
    { model with
        Entries = Success rows
        NextPage = 1
        TotalCount = List.length rows
        TotalAmount = eur (rows |> List.sumBy (fun e -> e.Amount.Amount))
        HasMoreEntries = false
        Users = withLena
        QuestionCounts =
            rows
            |> List.choose (fun e -> e.OpenQuestion)
            |> List.countBy (fun q -> q.AskedUserId)
            |> countsOf
        DetailFor = List.tryHead rows
        DetailForm = DetailPanel }

let private closed (model: Model) = { model with DetailFor = None }
let private selecting (ids: int list) (model: Model) : Model =
    { closed model with Selection = Picked (ids |> List.map idOf |> Set.ofList); SelectionMode = true }

let private run (msg: Msg) (model: Model) : Model * Msg list * ExternalMsg =
    let model', cmd, external = Components.Ledger.State.update msg model
    let sent = ResizeArray<Msg>()
    for sub in cmd do
        sub sent.Add
    model', List.ofSeq sent, external

let private step (msg: Msg) (model: Model) : Model =
    let model', _, _ = run msg model
    model'

let private rowOf (n: int) (model: Model) =
    model.Entries |> RemoteData.withDefault [] |> List.find (fun e -> e.Id = idOf n)

/// Eine wartende Buchung (ADR 0093).
let private heldEntry (n: int) : LedgerEntryView =
    { entryOf n with
        PossibleDuplicate =
            Some { Reason = "Gleicher Betrag, gleicher Tag."; MatchDate = DateTime(2026, 12, 1); MatchAmount = eur -10m
                   MatchPayee = None; MatchCategoryName = None; MatchEntryId = None } }

/// Was die Seite am Server zu diesen Buchungen meldet.
let private pageOf (rows: LedgerEntryView list) : LedgerEntryPage =
    { Entries = rows; TotalCount = List.length rows; TotalAmount = eur (rows |> List.sumBy (fun e -> e.Amount.Amount))
      DeletedCount = 0; NeedsReviewCount = 0; WithoutCategoryCount = 0
      QuestionCounts = rows |> List.choose (fun e -> e.OpenQuestion) |> List.countBy (fun q -> q.AskedUserId) |> countsOf }

/// Startet die Lesebefehle aus `msgs` und liefert ihre Antworten mit dem Stand `server`.
let private startReads (server: LedgerEntryView list) (model: Model) (msgs: Msg list) : Model * Msg list =
    msgs
    |> List.fold
        (fun (m, answers) msg ->
            match msg with
            | RunRefreshEntry id ->
                m, answers @ [ Components.Ledger.State.entryRefreshAnswer m id (Ok (server |> List.tryFind (fun e -> e.Id = id))) ]
            | RunRereadQuestion id ->
                m, answers @ [ Components.Ledger.State.questionRereadAnswer m id (Ok (server |> List.tryFind (fun e -> e.Id = id))) ]
            | RunRefreshTotals ->
                match Components.Ledger.State.totalsRequest m with
                | Some (started, _, answer) -> started, answers @ [ answer (Ok (pageOf server)) ]
                | None -> m, answers
            | _ -> m, answers)
        (model, [])

/// Beantwortet alle offenen Lesebefehle samt denen, die daraus folgen. `next` wählt, welche Antwort als nächste ankommt.
let rec private settle (next: Msg list -> Msg) (server: LedgerEntryView list) (model: Model, answers: Msg list) : Model =
    match answers with
    | [] -> model
    | _ ->
        let answer = next answers
        let after, msgs, _ = run answer model
        let started, more = startReads server after msgs
        settle next server (started, (answers |> List.filter (fun a -> not (obj.ReferenceEquals (a, answer)))) @ more)

let private rejected = Error (Client.CallRefused "Inzwischen steht an der Buchung eine andere Frage.")

[<Tests>]
let actionTests =
    testList "Rückfrage: Bausteine im Detail und in der Zeile" [

        testCase "der Knopf: zwei Nutzer mit Namen, ab drei Auswahl, bei einer Frage an andere Zurücknehmen" <| fun () ->
            let action users entry =
                let a = questionActionFor users entry
                a.Label, a.Target, a.DisabledReason
            Expect.equal (action withLena (entryOf 1)) ("Lena fragen", TargetAsk (AskOne lenaUser), None) "zwei Nutzer"
            Expect.equal (action withLenaAndMax (entryOf 1)) ("Fragen", TargetAsk (AskFromMenu [ lenaUser; maxUser ]), None) "drei Nutzer"
            for users in [ withLena; withLenaAndMax ] do
                Expect.equal
                    (action users (lenaQuestion 1))
                    ("Frage zurücknehmen", TargetWithdraw (toLena (idOf 1)).QuestionId, None)
                    "Frage an Lena"
            Expect.equal (action withLena (myQuestion 1)) ("Lena fragen", TargetAsk (AskOne lenaUser), None) "wer gefragt ist, kann zurückfragen"
            Expect.equal (action withLena { entryOf 1 with Flag = Marked }) ("Lena fragen", TargetAsk (AskOne lenaUser), None) "Markiert ändert nichts"

        testCase "gesperrt ohne geladene Nutzer und an einer gelöschten Buchung, Zurücknehmen braucht die Nutzer nicht" <| fun () ->
            let me = { noQuestionUsers with Me = withLena.Me }
            Expect.equal (questionActionFor me (entryOf 1)).DisabledReason (Some questionUsersMissingReason) "Nutzer laden"
            Expect.isNone (questionActionFor me (lenaQuestion 1)).DisabledReason "Zurücknehmen"
            let gone = { lenaQuestion 1 with Removal = Some RemovedDeleted }
            Expect.equal (questionActionFor withLena gone).DisabledReason (Some (questionRemovedReason RemovedDeleted)) "gelöscht"
            let model = modelWith [ entryOf 1 ]
            Expect.equal (askActionMsg model (entryOf 1)) (Some (StartQuestion (idOf 1, AskUser lenaUser))) "frei"
            Expect.equal (askActionMsg { model with Users = withLenaAndMax } (entryOf 1)) (Some (ToggleAskMenu AskMenuInDetail)) "Auswahl"
            Expect.isNone (askActionMsg { model with Users = me } (entryOf 1)) "ohne Nutzer"
            Expect.isNone (askActionMsg { model with QuestionRows = Map.ofList [ idOf 1, QuestionSending ] } (entryOf 1)) "Aufruf läuft"

        testCase "Satz und Marke sagen, wer wen fragt" <| fun () ->
            let text users question = questionText users question, questionMarkText users question
            Expect.equal (text withLena (toMe (idOf 1))) ("Lena fragt dich", "an dich") "an mich"
            Expect.equal (text withLena (toLena (idOf 1))) ("Du hast Lena gefragt", "an Lena") "von mir"
            Expect.equal (text withLenaAndMax (questionBetween maxUser lenaUser (idOf 1))) ("Max hat Lena gefragt", "an Lena") "unter anderen"

        testCase "Hinweisleiste nach einem gescheiterten Befehl: die Kategorie hat Vorrang vor der Rückfrage" <| fun () ->
            let failed = Some (QuestionFailed (Client.CallRefused "abgelehnt"))
            match detailNoticeWithQuestion None None failed NotAsked (entryOf 1) with
            | Some (QuestionNotice hint) -> Expect.equal (hint.Title, hint.Reason) ("Frage nicht geändert", "abgelehnt") "Hinweis"
            | other -> failtest $"QuestionNotice erwartet, war {other}"
            match detailNoticeWithQuestion None (Some (CategoryCommandFailed { Tone = FeedbackError; Title = "Kategorie nicht geändert"; Reason = "weg" })) failed NotAsked (entryOf 1) with
            | Some (CategoryNotice _) -> ()
            | other -> failtest $"Kategorie zuerst, war {other}"

        testCase "Filter: ein Chip je Nutzer, der eigene zuerst, ohne geladene Nutzer keiner" <| fun () ->
            let labelsWith selected users = questionFilterUsers users selected |> List.map (questionFilterLabel users)
            let labels = labelsWith None
            Expect.equal (labels withLena) [ "An dich"; "An Lena" ] "zwei"
            Expect.equal (labels withLenaAndMax) [ "An dich"; "An Lena"; "An Max" ] "drei"
            let me = { noQuestionUsers with Me = withLena.Me }
            Expect.isEmpty (labels me) "Nutzer laden"
            // Bug aus dem Review zu ledger-p2hd0: ein gesetzter Filter (aus der Übersicht) hatte ohne Nutzer am PC keinen Chip.
            Expect.equal (labelsWith (Some lenaUser.Id) me) [ "Fragen" ] "der gesetzte Filter steht immer da"
            Expect.equal (labelsWith withLena.Me me) [ "An dich" ] "auch der eigene"
            Expect.equal (labelsWith (Some lenaUser.Id) withLena) [ "An dich"; "An Lena" ] "mit Nutzern nicht doppelt"

        // Bug aus dem Review zu ledger-p2hd0: ein Ladefehler der Nutzer hieß „noch nicht geladen“, das Warten half nie.
        testCase "scheiterte das Laden der Nutzer, nennen Knopf und Taste L den Fehler statt des Ladens" <| fun () ->
            let failed = { noQuestionUsers with Me = withLena.Me; Load = UsersFailed }
            Expect.equal questionUsersFailedReason "Die Nutzer konnten nicht geladen werden. Lade BB neu." "Text"
            Expect.equal (questionActionFor failed (entryOf 1)).DisabledReason (Some questionUsersFailedReason) "Knopf"
            Expect.equal (askBlockedReason failed) (Some questionUsersFailedReason) "Auswahl"
            let model = { modelWith [ entryOf 1; entryOf 2 ] with Users = failed; FocusedRow = Some (idOf 1) }
            for name, model in [ "Zeile", model; "Auswahl", { model with Selection = Picked (set [ idOf 1; idOf 2 ]) } ] do
                let _, _, external = run AskKeyPressed model
                Expect.equal external (ShowToast (questionUsersFailedReason, ToastInfo)) $"L, {name}"
    ]

[<Tests>]
let reducerTests =
    testList "Rückfrage: Reducer für eine Buchung" [

        testCase "Fragen sperrt die Zeile, schließt die Auswahl und stößt den Aufruf an" <| fun () ->
            let model = { modelWith [ entryOf 1 ] with Users = withLenaAndMax; AskMenu = Some AskMenuInDetail }
            let sending, msgs, _ = run (StartQuestion (idOf 1, AskUser maxUser)) model
            Expect.equal (sending.QuestionRows |> Map.tryFind (idOf 1)) (Some QuestionSending) "läuft"
            Expect.isNone sending.AskMenu "Auswahl zu"
            Expect.equal msgs [ RunQuestion (idOf 1, AskUser maxUser) ] "Aufruf"
            let again, msgs, _ = run (StartQuestion (idOf 1, AskUser lenaUser)) sending
            Expect.equal (again, msgs) (sending, []) "ein zweiter Aufruf wartet nicht, er fällt weg"

        testCase "was am Server abgelehnt würde, startet nicht" <| fun () ->
            let question (e: LedgerEntryView) = e.OpenQuestion.Value.QuestionId
            let me : User = { Id = withLena.Me.Value; Name = "Roman" }
            for name, row, command in
                [ "denselben fragen", lenaQuestion 1, AskUser lenaUser
                  "sich selbst fragen", entryOf 1, AskUser me
                  "eine Frage an andere erledigen", lenaQuestion 1, ResolveQuestion (question (lenaQuestion 1))
                  "die eigene zurücknehmen", myQuestion 1, WithdrawQuestion (question (myQuestion 1))
                  "eine andere Frage als die offene", lenaQuestion 1, WithdrawQuestion (Guid.NewGuid())
                  "an einer wartenden Buchung", heldEntry 1, AskUser lenaUser
                  "an einer gelöschten Buchung", { entryOf 1 with Removal = Some RemovedDeleted }, AskUser lenaUser ] do
                let after, msgs, _ = run (StartQuestion (idOf 1, command)) (modelWith [ row ])
                Expect.isTrue (Map.isEmpty after.QuestionRows && List.isEmpty msgs) name

        testCase "gefragt: Zeile, Detail und Zähler folgen, im Detail leuchtet nur der Knopf, sonst meldet der Toast mit Rückgängig" <| fun () ->
            let answer = QuestionAnswered (idOf 1, AskUser lenaUser, Ok (lenaAsked (idOf 1)))
            let asked, _, external = run answer (modelWith [ entryOf 1; entryOf 2 ])
            Expect.equal (rowOf 1 asked).OpenQuestion (Some (toLena (idOf 1))) "Zeile"
            Expect.equal asked.DetailFor.Value.OpenQuestion (Some (toLena (idOf 1))) "Detail"
            Expect.equal asked.QuestionCounts (countsOf [ lenaUser.Id, 1 ]) "Zähler"
            Expect.equal external NoOp "kein Toast"
            Expect.equal
                (asked.DetailNote |> Option.map (fun n -> n.Field, n.Text, n.Undo, n.Flashing))
                (Some (AtAsk, "", None, true))
                "der Knopf ist das Rückgängig"
            match run answer (closed (modelWith [ entryOf 1 ])) with
            | _, _, ShowToastWithAction ("Lena gefragt", ToastSuccess, { Kind = UndoQuestion undo }) ->
                Expect.equal undo (undoLenaAsked (idOf 1)) "Rückgängig"
            | _, _, other -> failtestf "Toast erwartet: %A" other

        testCase "hat die Frage eine andere ersetzt, steht unter dem Knopf der Satz mit Rückgängig, beim Schließen in der Leiste" <| fun () ->
            let before, after = toMe (idOf 1), toLena (idOf 1)
            let outcome = questionOutcome (idOf 1) (Some before) (Some after)
            let asked = modelWith [ myQuestion 1 ] |> step (QuestionAnswered (idOf 1, AskUser lenaUser, Ok outcome))
            let note = asked.DetailNote.Value
            Expect.equal (note.Field, note.Text, note.Undo) (AtAsk, "Lena gefragt", Some (UndoQuestion outcome.Undo.Value)) "Satz und Rückgängig"
            Expect.equal asked.QuestionCounts (countsOf [ lenaUser.Id, 1 ]) "die Zahl wandert von mir zu Lena"
            match run CloseDetail asked with
            | _, _, PostFeedback note -> Expect.equal (note.Action, note.Act.IsSome) ("Lena gefragt", true) "Leiste"
            | _, _, other -> failtestf "Leiste erwartet: %A" other

        testCase "Erledigt und Zurücknehmen: die Frage ist zu, im Detail steht der Satz mit Rückgängig an ihrem Platz" <| fun () ->
            for row, command, field, text in
                [ myQuestion 1, ResolveQuestion, AtQuestion, "Frage erledigt"
                  lenaQuestion 1, WithdrawQuestion, AtAsk, "Frage zurückgenommen" ] do
                let command = command row.OpenQuestion.Value.QuestionId
                let model = modelWith [ row ]
                let outcome = questionOutcome (idOf 1) row.OpenQuestion None
                let done', _, external = run (QuestionAnswered (idOf 1, command, Ok outcome)) (step (StartQuestion (idOf 1, command)) model)
                Expect.isNone (rowOf 1 done').OpenQuestion text
                Expect.equal (done'.QuestionCounts, external) (Map.empty, NoOp) "Zähler, kein Toast"
                let note = done'.DetailNote.Value
                Expect.equal (note.Field, note.Tone, note.Text) (field, FeedbackOk, text) "Bestätigung"
                let undo = note.Undo |> Option.bind detailNoteUndoMsg |> Option.get
                Expect.equal undo (StartUndoQuestion outcome.Undo.Value) "Rückgängig"
                Expect.equal (note.Undo |> Option.map State.toastActionMsg) (Some (State.LedgerMsg undo)) "dieselbe Nachricht aus der Leiste"
                let undoing, msgs, _ = run undo done'
                Expect.equal msgs [ RunUndoQuestion outcome.Undo.Value ] "Aufruf"
                let back, _, external = run (QuestionUndone (outcome.Undo.Value, Ok (questionOutcome (idOf 1) None row.OpenQuestion))) undoing
                Expect.equal (rowOf 1 back).OpenQuestion row.OpenQuestion "dieselbe Frage"
                Expect.equal (back.QuestionCounts, back.DetailNote, external) (model.QuestionCounts, None, NoOp) "Zähler, ohne Meldung"

        // ledger-xh9mz: höchstens ein gefüllter Knopf im Detail.
        testCase "Geprüft ist nur bei einer Frage an mich ein Rahmenknopf: nach Erledigt gefüllt, nach Rückgängig wieder Rahmenknopf" <| fun () ->
            let unreviewed (row: LedgerEntryView) : LedgerEntryView = { row with NeedsReview = true }
            let primary (model: Model) = (detailReviewButtonFor model (rowOf 1 model)).Primary
            Expect.isTrue (primary (modelWith [ unreviewed (entryOf 1) ])) "ohne Frage"
            Expect.isTrue (primary (modelWith [ unreviewed (lenaQuestion 1) ])) "Frage an Lena"
            let row = unreviewed (myQuestion 1)
            let model = modelWith [ row ]
            let command = ResolveQuestion row.OpenQuestion.Value.QuestionId
            Expect.equal (detailResolveMsg model row) (Some (StartQuestion (idOf 1, command))) "Erledigt steht im Detail"
            let button = detailReviewButtonFor model row
            Expect.equal (button.Primary, button.Label, button.Msg) (false, "Geprüft", StartSetReviewMark (idOf 1, Reviewed)) "Rahmenknopf, dieselbe Wirkung"
            let outcome = questionOutcome (idOf 1) row.OpenQuestion None
            let sending = model |> step (StartQuestion (idOf 1, command))
            Expect.isFalse (primary sending) "unterwegs"
            let resolved = sending |> step (QuestionAnswered (idOf 1, command, Ok outcome))
            Expect.isTrue (primary resolved) "nach Erledigt"
            Expect.isNone (detailResolveMsg resolved (rowOf 1 resolved)) "Erledigt ist weg"
            let undone =
                resolved
                |> step (StartUndoQuestion outcome.Undo.Value)
                |> step (QuestionUndone (outcome.Undo.Value, Ok (questionOutcome (idOf 1) None row.OpenQuestion)))
            Expect.isFalse (primary undone) "nach Rückgängig"

        testCase "nichts geändert: die Zeile zeigt den Stand der Antwort, ohne Meldung" <| fun () ->
            let unchanged : QuestionOutcome = { Question = Some (toLena (idOf 1)); Undo = None }
            let after, _, external = run (QuestionAnswered (idOf 1, AskUser lenaUser, Ok unchanged)) (modelWith [ entryOf 1 ])
            Expect.equal (rowOf 1 after).OpenQuestion unchanged.Question "Stand"
            Expect.equal (after.DetailNote, external) (None, NoOp) "keine Meldung"

        // Hat ein anderes Gerät umgefragt, lehnt der Server ab: die Zeile muss danach die neue Frage zeigen.
        testCase "abgelehnt: rot am Platz der Aktion, und das Neulesen trägt die neue Frage samt Zähler ein" <| fun () ->
            let command = ResolveQuestion (toMe (idOf 1)).QuestionId
            let sending = modelWith [ myQuestion 1 ] |> step (StartQuestion (idOf 1, command))
            let failed, msgs, external = run (QuestionAnswered (idOf 1, command, rejected)) sending
            Expect.equal external NoOp "kein Toast"
            let note = failed.DetailNote.Value
            Expect.equal (note.Field, note.Tone) (AtQuestion, FeedbackError) "rot am Block"
            Expect.stringContains note.Text "Inzwischen steht an der Buchung eine andere Frage." "Grund"
            Expect.isTrue (Map.isEmpty failed.QuestionRows) "Sperre frei"
            Expect.contains msgs (RunRereadQuestion (idOf 1)) "liest die Buchung neu"
            Expect.isFalse (msgs |> List.contains RunRefreshTotals) "die Zähler erst danach"
            let reread = Components.Ledger.State.questionRereadAnswer failed (idOf 1)
            let fresh, msgs, _ = run (reread (Ok (Some (lenaQuestion 1)))) failed
            Expect.equal msgs [ RunRefreshTotals ] "dann die Zähler"
            let _, msgs, _ = run (reread (Error "Netz")) failed
            Expect.equal msgs [ RunRefreshTotals ] "auch wenn das Lesen scheitert"
            Expect.equal (rowOf 1 fresh).OpenQuestion (Some (toLena (idOf 1))) "die neue Frage"
            Expect.equal fresh.QuestionCounts (countsOf [ lenaUser.Id, 1 ]) "Zähler"

        // Bug aus dem Review zu ledger-p2hd0: kamen die Summen vor der neu gelesenen Buchung an, zählte der Client die Frage
        // noch einmal dazu, und „An Lena“ zeigte 2 statt 1.
        testCase "die Zähler stimmen nach dem Neulesen, gleich ob Buchung oder Summen zuerst ankommen" <| fun () ->
            let command = ResolveQuestion (toMe (idOf 1)).QuestionId
            let server = [ lenaQuestion 1; entryOf 2 ]
            for name, next in [ "ältere Antwort zuerst", List.head; "jüngere Antwort zuerst", List.last ] do
                let sending =
                    { modelWith [ myQuestion 1; entryOf 2 ] with SelectedFilter = Some AllAccounts } |> step (StartQuestion (idOf 1, command))
                let failed, msgs, _ = run (QuestionAnswered (idOf 1, command, rejected)) sending
                let settled = startReads server failed msgs |> settle next server
                Expect.equal (rowOf 1 settled).OpenQuestion (Some (toLena (idOf 1))) name
                Expect.equal settled.QuestionCounts (countsOf [ lenaUser.Id, 1 ]) $"{name}: Zähler"

        // Derselbe Bug über das Neulesen nach einer Buchungsänderung: hier lief die Summenabfrage aus anderem Grund.
        testCase "liest die Buchung nach den Summen eine fremde Frage, holt der Client die Summen noch einmal" <| fun () ->
            let server = [ lenaQuestion 1 ]
            let model = { modelWith [ entryOf 1 ] with SelectedFilter = Some AllAccounts }
            let settled = startReads server model [ RunRefreshEntry (idOf 1); RunRefreshTotals ] |> settle List.last server
            Expect.equal settled.QuestionCounts (countsOf [ lenaUser.Id, 1 ]) "Zähler"

        // Zweiter Teil des Bugs: antwortet eine Summenabfrage, während der Befehl läuft, kennt sie dessen Frage vielleicht
        // schon. Je Lesezeitpunkt am Server und Folge der Antworten muss danach dieselbe Zahl dastehen.
        testCase "eine Summenabfrage während eines Befehls zählt die Frage nicht doppelt, einzeln und für eine Auswahl" <| fun () ->
            let before, after = [ entryOf 1; entryOf 2 ], [ lenaQuestion 1; entryOf 2 ]
            let batch : QuestionBatchOutcome =
                { Changed = [ batchChange (lenaAsked (idOf 1)) ]; UnchangedCount = 0; FailedCount = 0; HeldCount = 0 }
            let unchanged : QuestionOutcome = { Question = None; Undo = None }
            for name, start, answer, final in
                [ "einzeln", StartQuestion (idOf 1, AskUser lenaUser), QuestionAnswered (idOf 1, AskUser lenaUser, Ok (lenaAsked (idOf 1))), after
                  "ohne Änderung", StartQuestion (idOf 1, AskUser lenaUser), QuestionAnswered (idOf 1, AskUser lenaUser, Ok unchanged), before
                  "Auswahl", StartQuestionBatch (BatchAsk lenaUser), QuestionBatchDone (BatchAsk lenaUser, Ok batch), after ] do
                for read, server in [ "vor dem Schreiben gelesen", before; "nach dem Schreiben gelesen", final ] do
                    for totalsFirst in [ true; false ] do
                        let model = { modelWith before with SelectedFilter = Some AllAccounts }
                        let model = if name = "Auswahl" then selecting [ 1 ] model else model
                        let started, answers = startReads server (step start model) [ RunRefreshTotals ]
                        let order = if totalsFirst then answers @ [ answer ] else answer :: answers
                        let settled =
                            order
                            |> List.fold
                                (fun m msg ->
                                    let next, msgs, _ = run msg m
                                    startReads final next msgs |> settle List.head final)
                                started
                        let label = $"{name}, {read}, Summen zuerst: {totalsFirst}"
                        Expect.equal settled.QuestionCounts (pageOf final).QuestionCounts label
                        Expect.isFalse settled.TotalsPending $"{label}: keine Abfrage offen"

        // Derselbe Bug über „Weitere laden“: die Seite bringt neue Zähler, die geladene Zeile bleibt alt.
        testCase "lädt während eines Befehls eine weitere Seite, zählt die Frage danach nur einmal" <| fun () ->
            let server = [ lenaQuestion 1; entryOf 2; entryOf 3 ]
            let sending = { modelWith [ entryOf 1; entryOf 2 ] with SelectedFilter = Some AllAccounts } |> step (StartQuestion (idOf 1, AskUser lenaUser))
            let page = Components.Ledger.State.entriesPageAnswer sending 1 (Ok { pageOf server with Entries = [ entryOf 3 ] })
            let answered, msgs, _ = sending |> step page |> run (QuestionAnswered (idOf 1, AskUser lenaUser, Ok (lenaAsked (idOf 1))))
            let settled = startReads server answered msgs |> settle List.head server
            Expect.equal settled.QuestionCounts (countsOf [ lenaUser.Id, 1 ]) "Zähler"

        // Bug aus dem Review zu ledger-p2hd0: beide Auswahlen standen übereinander.
        testCase "die Auswahl „Fragen“ und der Kategorie-Picker schließen einander" <| fun () ->
            let model = { modelWith [ entryOf 1; entryOf 2 ] with Users = withLenaAndMax }
            let selection = model |> selecting [ 1; 2 ]
            let picking = selection |> step ToggleBatchCategoryPicker
            Expect.isTrue picking.BatchCategoryPickerOpen "Picker der Auswahl offen"
            let asking = picking |> step (ToggleAskMenu AskMenuInSelection)
            Expect.equal (asking.AskMenu, asking.BatchCategoryPickerOpen) (Some AskMenuInSelection, false) "Fragen schließt ihn"
            let picking = asking |> step ToggleBatchCategoryPicker
            Expect.equal (picking.AskMenu, picking.BatchCategoryPickerOpen) (None, true) "der Picker schließt Fragen"
            let picking = model |> step (OpenCategoryPicker (idOf 1))
            Expect.equal picking.CategoryPickerFor (Some (idOf 1)) "Picker im Detail offen"
            let asking = picking |> step (ToggleAskMenu AskMenuInDetail)
            Expect.equal (asking.AskMenu, asking.CategoryPickerFor) (Some AskMenuInDetail, None) "Fragen schließt ihn im Detail"
            let picking = asking |> step (OpenCategoryPicker (idOf 1))
            Expect.equal (picking.AskMenu, picking.CategoryPickerFor) (None, Some (idOf 1)) "und umgekehrt"

        // Unsicherer Ausgang steht gelb: die Frage kann gespeichert sein.
        testCase "ohne Antwort: gelb im Detail, sonst in der Leiste, und die Buchung liest neu" <| fun () ->
            let lost = QuestionAnswered (idOf 1, AskUser lenaUser, Error (Client.CallBroken "Netz"))
            let inDetail, msgs, external = run lost (modelWith [ entryOf 1 ])
            Expect.equal (inDetail.DetailNote |> Option.map (fun n -> n.Tone), external) (Some FeedbackWarning, NoOp) "gelb im Detail"
            Expect.contains msgs (RunRereadQuestion (idOf 1)) "liest neu"
            match run lost (closed (modelWith [ entryOf 1 ])) with
            | model, _, PostFeedback note ->
                Expect.equal (note.Tone, note.Action) (FeedbackWarning, "Keine Antwort vom Server") "gelb in der Leiste"
                Expect.equal (model.QuestionRows |> Map.tryFind (idOf 1)) (Some (QuestionFailed (Client.CallBroken "Netz"))) "Hinweis an der Buchung"
            | _, _, other -> failtestf "Meldung erwartet: %A" other
            let undoLost = run (QuestionUndone (undoLenaAsked (idOf 1), Error (Client.CallBroken "Netz"))) (modelWith [ lenaQuestion 1 ])
            let model, msgs, _ = undoLost
            Expect.equal model.DetailNote.Value.Tone FeedbackWarning "auch beim Rückgängig"
            Expect.contains msgs (RunRereadQuestion (idOf 1)) "liest neu"

        testCase "Rückgängig abgelehnt steht rot im Detail, eine neue Aktion nimmt die Meldung weg" <| fun () ->
            let failed, _, external = run (QuestionUndone (undoLenaAsked (idOf 1), rejected)) (modelWith [ lenaQuestion 1 ])
            Expect.equal external NoOp "kein Toast"
            Expect.equal failed.DetailNote.Value.Tone FeedbackError "rot"
            Expect.stringStarts failed.DetailNote.Value.Text "Rückgängig nicht möglich" "Text"
            let started = failed |> step (StartQuestion (idOf 1, WithdrawQuestion (toLena (idOf 1)).QuestionId))
            Expect.isNone started.DetailNote "weg"

        testCase "der Filter gilt für höchstens einen Nutzer, lädt ab Seite 0 neu und steht in der Anfrage" <| fun () ->
            let model = { modelWith [ entryOf 1 ] with SelectedFilter = Some AllAccounts }
            let mine, msgs, _ = run (ToggleQuestionFilter withLena.Me.Value) model
            Expect.equal mine.Filters.QuestionFor withLena.Me "An dich"
            Expect.isNonEmpty msgs "lädt neu"
            let (UserId lenaId) = lenaUser.Id
            let hers = mine |> step (ToggleQuestionFilter lenaUser.Id)
            Expect.equal hers.Filters.QuestionFor (Some lenaUser.Id) "An Lena statt An dich"
            Expect.equal (Components.Ledger.State.buildPageQuery hers AllAccounts 0).QuestionFor (Some lenaId) "Anfrage"
            Expect.isNone (hers |> step (ToggleQuestionFilter lenaUser.Id)).Filters.QuestionFor "aus"
            Expect.equal (hers |> step ClearAllFilters).Filters noFilters "Filter löschen nimmt ihn mit"

        testCase "bei aktivem Filter bleibt eine zurückgenommene Buchung ausgegraut stehen, Rückgängig macht sie wieder zum Treffer" <| fun () ->
            let model = { modelWith [ lenaQuestion 1; lenaQuestion 2 ] with Filters = { noFilters with QuestionFor = Some lenaUser.Id } }
            let outcome = questionOutcome (idOf 1) (Some (toLena (idOf 1))) None
            let withdrawn = model |> step (QuestionAnswered (idOf 1, WithdrawQuestion (toLena (idOf 1)).QuestionId, Ok outcome))
            Expect.equal (withdrawn.FilteredOut, withdrawn.TotalCount) (Set.singleton (idOf 1), 1) "ausgegraut"
            let back = withdrawn |> step (QuestionUndone (outcome.Undo.Value, Ok (questionOutcome (idOf 1) None (Some (toLena (idOf 1))))))
            Expect.equal (back.FilteredOut, back.TotalCount) (Set.empty, 2) "wieder Treffer"

        testCase "die Nutzer der Einstellungen kommen im Kassenbuch und in der Übersicht an" <| fun () ->
            let root = RootModelFixture.rootModel Ledger
            let users : User list = [ { Id = withLena.Me.Value; Name = "Roman" }; lenaUser; maxUser ]
            let settings = root.Settings
            let onDevice = { root with Settings = { settings with Users = { settings.Users with Device = withLena.Me } } }
            let loaded = Components.Settings.Users.Loaded (onDevice.Settings.Users.ReadVersion, Ok users)
            let after, _ = State.update (State.SettingsMsg (Components.Settings.Types.UsersMsg loaded)) onDevice
            Expect.equal (after.Ledger.Users, after.Overview.Me) (withLenaAndMax, withLenaAndMax.Me) "beide"
    ]

[<Tests>]
let batchTests =
    let answer (changes: QuestionOutcome list) : QuestionBatchOutcome =
        { Changed = changes |> List.map batchChange; UnchangedCount = 0; FailedCount = 0; HeldCount = 0 }
    let running (model: Model) = { model with BatchRunning = Some QuestionBatchRun }
    testList "Rückfrage: Reducer für die Auswahl" [

        testCase "der Start sperrt die Sammelaktionen und schickt die Auswahl, ohne Auswahl oder während eines Laufs nichts" <| fun () ->
            let model = modelWith [ entryOf 1; entryOf 2 ] |> selecting [ 1; 2 ]
            let started, msgs, _ = run (StartQuestionBatch (BatchAsk lenaUser)) model
            Expect.equal started.BatchRunning (Some QuestionBatchRun) "Sperre"
            Expect.equal msgs [ RunQuestionBatch (BatchPicked [ idOf 1; idOf 2 ], BatchAsk lenaUser) ] "Aufruf"
            for name, blocked in [ "läuft schon", started; "ohne Auswahl", { model with Selection = NoSelection } ] do
                let _, msgs, _ = run (StartQuestionBatch BatchWithdraw) blocked
                Expect.isEmpty msgs name

        testCase "Ergebnis: jede Zeile trägt die Frage aus der Antwort, die Auswahl endet, eine Meldung mit gemeinsamem Rückgängig" <| fun () ->
            let model = modelWith [ entryOf 1; entryOf 2; entryOf 3 ] |> selecting [ 1; 2 ] |> running
            let outcome = { answer [ lenaAsked (idOf 1); lenaAsked (idOf 2) ] with UnchangedCount = 1; HeldCount = 1 }
            let after, _, external = run (QuestionBatchDone (BatchAsk lenaUser, Ok outcome)) model
            Expect.equal ([ 1; 2; 3 ] |> List.map (fun n -> (rowOf n after).OpenQuestion.IsSome)) [ true; true; false ] "Zeilen"
            Expect.equal (after.Selection, after.SelectionMode, after.BatchRunning) (NoSelection, false, None) "Auswahl endet"
            Expect.equal after.QuestionCounts (countsOf [ lenaUser.Id, 2 ]) "Zähler"
            match external with
            | PostFeedback note ->
                Expect.equal (note.Tone, note.Action) (FeedbackWarning, "Lena zu 2 Buchungen gefragt") "Meldung"
                Expect.equal note.Detail (Some "1 ohne Änderung, 1 vielleicht doppelt") "Zahlen"
                let undos = outcome.Changed |> List.map (fun c -> c.Undo)
                Expect.equal (note.Act |> Option.map (fun a -> State.toastActionMsg a.Kind)) (Some (State.LedgerMsg (StartUndoQuestionBatch undos))) "Rückgängig"
            | other -> failtestf "Meldung erwartet: %A" other

        testCase "Meldungen: Einzahl, nichts geändert ohne Rückgängig, Zurücknehmen" <| fun () ->
            let texts command outcome =
                let note = questionBatchFeedback command outcome
                note.Tone, note.Action, note.Act.IsSome
            let one = answer [ lenaAsked (idOf 1) ]
            Expect.equal (texts (BatchAsk lenaUser) one) (FeedbackOk, "Lena zu 1 Buchung gefragt", true) "eine"
            Expect.equal (texts (BatchAsk lenaUser) (answer [])) (FeedbackInfo, "Lena zu keiner Buchung gefragt", false) "keine"
            Expect.equal (texts BatchWithdraw one) (FeedbackOk, "Frage bei 1 Buchung zurückgenommen", true) "zurückgenommen"
            Expect.equal (texts BatchWithdraw (answer [])) (FeedbackInfo, "Keine Frage zurückgenommen", false) "nichts zurückzunehmen"

        testCase "Rückgängig stellt die Zeilen her, lässt eine neue Auswahl stehen und nennt inzwischen geänderte gelb" <| fun () ->
            let model = modelWith [ lenaQuestion 1; entryOf 2 ] |> selecting [ 2 ]
            let undos = [ undoLenaAsked (idOf 1) ]
            let started, msgs, _ = run (StartUndoQuestionBatch undos) model
            Expect.equal (started.BatchRunning, msgs) (Some QuestionBatchRun, [ RunUndoQuestionBatch undos ]) "Aufruf"
            let undone = answer [ questionOutcome (idOf 1) (Some (toLena (idOf 1))) None ]
            let after, _, external = run (QuestionBatchUndone (Ok undone)) started
            Expect.isNone (rowOf 1 after).OpenQuestion "zurück"
            Expect.notEqual after.Selection NoSelection "die neue Auswahl bleibt"
            Expect.equal external (PostFeedback { Tone = FeedbackOk; Action = "Zurückgesetzt"; Detail = Some "Frage bei 1 Buchung"; Act = None }) "Meldung"
            match run (QuestionBatchUndone (Ok { undone with FailedCount = 1 })) started with
            | _, msgs, PostFeedback note ->
                Expect.equal (note.Tone, note.Detail) (FeedbackWarning, Some "Frage bei 1 Buchung, 1 inzwischen geändert") "gelb"
                Expect.contains msgs RefreshEntries "die Liste zeigt die neue Frage nach dem Nachladen"
            | _, _, other -> failtestf "Meldung erwartet: %A" other

        testCase "abgelehnt rot, ohne Antwort gelb mit Nachladen, die Sperre ist frei und die Auswahl bleibt" <| fun () ->
            let model = modelWith [ entryOf 1 ] |> selecting [ 1 ] |> running
            for answer in [ (fun failure -> QuestionBatchDone (BatchAsk lenaUser, Error failure)); (fun failure -> QuestionBatchUndone (Error failure)) ] do
                for failure, tone, reloads in [ Client.CallRefused "weg", FeedbackError, false; (Client.CallBroken "Netz"), FeedbackWarning, true ] do
                    let after, msgs, external = run (answer failure) model
                    Expect.equal (after.BatchRunning, after.Selection) (None, model.Selection) "Sperre frei, Auswahl bleibt"
                    Expect.equal (msgs |> List.contains RefreshEntries) reloads "Nachladen"
                    match external with
                    | PostFeedback note -> Expect.equal note.Tone tone "Ton"
                    | other -> failtestf "Meldung erwartet: %A" other
    ]
