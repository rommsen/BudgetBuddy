module LedgerQuestionWalkTests

// „Fragen an dich“, eine nach der anderen (ledger-g6jy5): dieselbe Karte wie das Durchgehen mit eigener Schlange.
//
//  * Einzelfälle durch das echte `update`: Schlange, „Erledigt“, „Später“, „<Fragender> fragen“, Kategorie und Memo auf der
//    Karte, Details, Wischen, Tasten, Ende;
//  * alle Reihenfolgen von „Erledigt“, „Später“, Rückfrage, „Rückgängig“, „Erneut“ und den Antworten (Doktrin Punkt 20). Das
//    Orakel ist ein eigener kleiner Server, der die Fragen führt.
// Das normale Durchgehen prüft `LedgerReviewClientTests`. Das Gerät gehört Roman, gefragt hat Lena.

open System
open Expecto
open Shared.Domain
open Types
open Components.Ledger.Types
open Components.Ledger.View

let private update = Components.Ledger.State.update

/// Ein Schritt durch das echte `update`; die Folgenachrichten werden gesammelt, nicht ausgeführt.
let private run (msg: Msg) (model: Model) : Model * Msg list * ExternalMsg =
    let model', cmd, external = update msg model
    let sent = ResizeArray<Msg>()
    for sub in cmd do
        try sub sent.Add with _ -> ()
    model', List.ofSeq sent, external

let private step (msg: Msg) (model: Model) : Model =
    let model', _, _ = run msg model
    model'

let private asked (n: int) : LedgerEntryView =
    let entry = questionEntry n
    { entry with OpenQuestion = Some (toMe entry.Id) }

let private a, b, c = asked 1, asked 2, asked 3

/// Die Seite „Fragen an dich“, bevor der Server antwortet. `listed`: was das Kassenbuch vorher geladen hat.
let private openedWith (users: QuestionUsers) (listed: RemoteData<LedgerEntryView list>) : Model =
    let model, _ = Components.Ledger.State.init ()
    { model with Users = users; DetailForm = DetailSheet; Categories = Success []; Entries = listed } |> step QuestionsOpened

let private answeredWith (answer: LedgerEntryView list) (opened: Model) : Model =
    opened |> step (ReviewQueueLoaded (opened.ReviewGeneration, [], Ok answer))

/// „Fragen an dich“ mit der Antwort des Servers.
let private walkingAs (users: QuestionUsers) (answer: LedgerEntryView list) : Model = openedWith users NotAsked |> answeredWith answer

let private openedOver (listed: RemoteData<LedgerEntryView list>) : Model = openedWith withLena listed
let private walkingOver (listed: RemoteData<LedgerEntryView list>) (answer: LedgerEntryView list) : Model = openedOver listed |> answeredWith answer

let private walking (answer: LedgerEntryView list) : Model = walkingAs withLena answer

let private cardId (model: Model) : Guid option = reviewCardOf model |> Option.map (fun e -> e.Id)
let private questionIdOf (e: LedgerEntryView) : Guid = (Option.get e.OpenQuestion).QuestionId

/// „Erledigt“ an dieser Buchung ist gelungen.
let private resolved (e: LedgerEntryView) : Msg =
    QuestionAnswered (e.Id, ResolveQuestion (questionIdOf e), Ok (questionOutcome e.Id e.OpenQuestion None))

/// Die Frage ging an Lena zurück.
let private askedBack (e: LedgerEntryView) : Msg =
    QuestionAnswered (e.Id, AskUser lenaUser, Ok (questionOutcome e.Id e.OpenQuestion (Some (toLena e.Id))))

let private lineOf (model: Model) =
    model.Review
    |> Option.bind (fun r -> r.Last)
    |> Option.map (fun last ->
        let line = reviewLastLine last
        line.Tone, line.Action, line.Detail, line.Button)

[<Tests>]
let walkTests =
    testList "Fragen an dich: Karte für Karte" [

        testCase "die Schlange nimmt nur Fragen an diesen Nutzer, in der Folge des Servers" <| fun () ->
            let toOther = { questionEntry 4 with OpenQuestion = Some (toLena (questionEntry 4).Id) }
            let removed = { asked 5 with Removal = Some RemovedDeleted }
            let model = walking [ b; toOther; a; removed ]
            Expect.equal (reviewQueueOf model) (Some [ b.Id; a.Id ]) "Schlange"
            Expect.equal (cardId model) (Some b.Id) "die erste zuerst"
            let lena = walkingAs { withLena with Me = Some lenaUser.Id; Others = [ romanUser ] } [ b; toOther; a ]
            Expect.equal (reviewQueueOf lena) (Some [ toOther.Id ]) "Lenas Gerät"

        testCase "Erledigt schließt genau diese Frage ohne Prüfvermerk, wartet auf die Antwort und zeigt dann die nächste, zuletzt das Ende" <| fun () ->
            let sent, msgs, _ = run ReviewConfirm (walking [ a; b ])
            Expect.equal msgs [ RunQuestion (a.Id, ResolveQuestion (questionIdOf a)) ] "nur die Frage"
            Expect.equal (cardId sent, sent.Review.Value.Confirming) (Some a.Id, Some a.Id) "die Karte wartet"
            let again, more, _ = run ReviewConfirm sent
            Expect.equal (again, more) (sent, []) "ein zweiter Tipp schickt nichts"
            let next, _, external = run (resolved a) sent
            Expect.equal (cardId next, external) (Some b.Id, NoOp) "die nächste, kein Toast"
            Expect.equal (lineOf next) (Some (FeedbackOk, "Frage erledigt", "Payee 1", Some "Rückgängig")) "Zeile"
            let ended = next |> step ReviewConfirm |> step (resolved b)
            Expect.equal (cardId ended, questionsStillOpen ended) (None, Some 0) "Ende"

        // Tipp auf eine Nachricht bei offener Seite (ledger-fkbqw).
        testCase "neue Fragen kommen hinten dazu, Karte und offene Eingabe bleiben; am Ende steht die neue Karte da" <| fun () ->
            let loaded entries (model: Model) = run (NewQuestionsLoaded (model.ReviewGeneration, Map.empty, Ok entries)) model
            let editing = walking [ a; b ] |> step ReviewSkip |> step (StartMemoEdit b.Id) |> step (MemoEditChanged "Geschenk")
            let more, _, _ = loaded [ a; b; c ] editing
            Expect.equal (reviewQueueOf more) (Some [ a.Id; b.Id; c.Id ]) "hinten"
            Expect.equal (cardId more, more.MemoEdit) (Some b.Id, editing.MemoEdit) "Karte und Entwurf"
            let same, msgs, _ = loaded [ a; b ] editing
            Expect.equal (same, msgs) (editing, []) "nichts Neues, auch „Später“ kommt nicht noch einmal"
            let ended = walking [ a ] |> step ReviewConfirm |> step (resolved a)
            Expect.isNone (cardId ended) "Ende"
            Expect.equal (loaded [ c ] ended |> fun (m, _, _) -> cardId m) (Some c.Id) "nach dem Ende"
            let toOther = { c with OpenQuestion = Some (toLena c.Id) }
            Expect.equal (loaded [ toOther ] ended |> fun (m, _, _) -> cardId m) None "Fragen an andere nicht"
            let late = step (NewQuestionsLoaded (ended.ReviewGeneration - 1, Map.empty, Ok [ c ])) ended
            Expect.equal late ended "eine Antwort von vor dem Öffnen gilt nicht"

        testCase "eine schon erledigte Buchung kommt mit einer neuen Frage noch einmal dran, während eines Befehls nicht" <| fun () ->
            let again = { a with OpenQuestion = a.OpenQuestion |> Option.map (fun q -> { q with QuestionId = Guid.NewGuid () }) }
            let model = walking [ a; b ] |> step ReviewConfirm |> step (resolved a)
            let answer (m: Model) = step (NewQuestionsLoaded (m.ReviewGeneration, Map.empty, Ok [ again; b ])) m
            let more = answer model
            Expect.equal (reviewQueueOf more, cardId more) (Some [ b.Id; a.Id ], Some b.Id) "hinten, die Karte bleibt"
            Expect.equal (more |> step ReviewSkip |> reviewCardOf |> Option.bind (fun e -> e.OpenQuestion)) again.OpenQuestion "mit der neuen Frage"
            let busy = { model with QuestionRows = Map.ofList [ a.Id, QuestionSending ] }
            Expect.equal (reviewQueueOf (answer busy)) (Some [ a.Id; b.Id ]) "der Befehl entscheidet"

        // Bug (Bestandsreview 2026-12-24, ledger-k479r): die Liste war vor „Erledigt, weiter“ gelesen, die erledigte Frage hing
        // noch einmal hinten an der Schlange und stand wieder in der Zeile im Kassenbuch.
        testCase "eine Liste von vor „Erledigt, weiter“ bringt die erledigte Frage nicht zurück, eine neue Frage zur Buchung schon" <| fun () ->
            let model = walkingOver (Success [ a; b ]) [ a; b ]
            let answer = Components.Ledger.State.newQuestionsAnswer model
            let next = model |> step ReviewConfirm |> step (resolved a)
            let late = next |> step (answer (Ok [ a; b ]))
            Expect.equal late next "Schlange, Stelle und Zeile bleiben"
            Expect.equal (reviewQueueOf late, late.Review.Value.Index) (Some [ a.Id; b.Id ], 1) "2 von 2"
            Expect.isNone (late.Entries |> RemoteData.withDefault [] |> List.find (fun e -> e.Id = a.Id)).OpenQuestion "die Zeile ohne Frage"
            let again = { a with OpenQuestion = a.OpenQuestion |> Option.map (fun q -> { q with QuestionId = Guid.NewGuid () }) }
            let asked = next |> step (answer (Ok [ again; b; c ]))
            Expect.equal (reviewQueueOf asked) (Some [ b.Id; a.Id; c.Id ]) "die neue Frage und die neue Buchung hinten"
            let ended = next |> step ReviewConfirm |> step (resolved b)
            Expect.isNone (ended |> step (answer (Ok [ a; b ])) |> cardId) "auch am Ende kommt keine zurück"

        // Bug (Verifier zu ledger-k479r): bei zwei Tipps kurz nacheinander kannte die zweite Abfrage beim Start die Frage nicht, die
        // erst die erste brachte, und holte sie nach „Erledigt“ zurück.
        testCase "bringt eine zweite, ältere Liste eine inzwischen erledigte Frage, die erst nach ihrem Start dazukam, bleibt sie erledigt" <| fun () ->
            let model = walkingOver (Success [ a; c ]) [ a ]
            let answer = Components.Ledger.State.newQuestionsAnswer model
            let ended =
                model
                |> step (answer (Ok [ a; c ]))
                |> step ReviewConfirm
                |> step (resolved a)
                |> step ReviewConfirm
                |> step (resolved c)
            Expect.equal (reviewQueueOf ended, cardId ended) (Some [ a.Id; c.Id ], None) "am Ende"
            Expect.equal (step (answer (Ok [ a; c ])) ended) ended "die zweite Antwort ändert nichts"
            // Nach „Rückgängig“ an einem anderen Gerät ist dieselbe Frage wieder offen, eine Abfrage von danach bringt sie.
            let reopened = step (Components.Ledger.State.newQuestionsAnswer ended (Ok [ c ])) ended
            Expect.equal (cardId reopened) (Some c.Id) "wieder offen"

        testCase "lassen sich neue Fragen nicht laden, steht es da und die Karte bleibt" <| fun () ->
            let model = walking [ a ]
            let next, _, external = run (NewQuestionsLoaded (model.ReviewGeneration, Map.empty, Error "Netz")) model
            Expect.equal next model "unverändert"
            Expect.isTrue (match external with ShowToast (_, ToastError) -> true | _ -> false) "Hinweis"

        testCase "ohne geladene Schlange öffnet der Tipp die Seite neu, während sie lädt nichts" <| fun () ->
            let model = walking [ a ]
            let failed = { model with Review = model.Review |> Option.map (fun r -> { r with Queue = Failure "Netz" }) }
            let sent m = run NewQuestionsNeeded m |> fun (_, msgs, _) -> msgs
            Expect.equal (sent failed) [ QuestionsOpened ] "nach einem Fehler"
            Expect.isEmpty (sent (openedWith withLena NotAsked)) "lädt schon"

        testCase "Erledigt und der Wisch nach rechts brauchen keine Kategorie" <| fun () ->
            let bare = { a with CategoryId = None; CategoryName = None; CategoryGroupName = None }
            let model = walking [ bare ]
            Expect.isTrue (reviewCanFinish model bare) "Hauptknopf frei"
            let _, msgs, _ = run (ReviewSwiped (120.0, 0.0)) model
            Expect.equal msgs [ RunQuestion (a.Id, ResolveQuestion (questionIdOf a)) ] "rechts erledigt"
            Expect.equal
                (reviewStageSurface model bare 120.0 0.0)
                (Client.DesignSystem.ReviewCard.SurfaceConfirm true)
                "die Fläche rastet ein"

        testCase "Später und der Wisch nach links lassen die Frage offen, das Ende nennt sie" <| fun () ->
            for name, msg in [ "Später", ReviewSkip; "Wisch", ReviewSwiped (-120.0, 0.0) ] do
                let skipped, msgs, _ = run msg (walking [ a; b ])
                Expect.equal (cardId skipped) (Some b.Id) name
                Expect.isFalse (msgs |> List.exists (function RunQuestion _ -> true | _ -> false)) $"{name}: kein Befehl"
                let ended = skipped |> step ReviewConfirm |> step (resolved b)
                Expect.equal (questionsStillOpen ended) (Some 1) $"{name}: eine ist offen"

        testCase "<Fragender> fragen gibt die Frage dem zurück, der sie gestellt hat, und zeigt die nächste, auch bei drei Nutzern" <| fun () ->
            let fromMax = { b with OpenQuestion = Some (questionBetween maxUser romanUser b.Id) }
            let first, msgs, _ = run ReviewAsk (walkingAs withLenaAndMax [ a; fromMax ])
            Expect.contains msgs (RunQuestion (a.Id, AskUser lenaUser)) "an Lena"
            Expect.equal (cardId first, first.AskMenu) (Some b.Id, None) "die nächste, keine Auswahl"
            let _, more, _ = run ReviewAsk first
            Expect.contains more (RunQuestion (b.Id, AskUser maxUser)) "an Max"

        testCase "solange die letzte Antwort fehlt, sagt das Ende nichts, scheitert sie, kommt die Karte zurück" <| fun () ->
            let ended = walking [ a ] |> step ReviewAsk
            Expect.equal (cardId ended, questionsStillOpen ended) (None, None) "noch offen, ob sie zurück ist"
            Expect.equal (questionsStillOpen (ended |> step (askedBack a))) (Some 0) "zurückgegeben"
            let failed = ended |> step (QuestionAnswered (a.Id, AskUser lenaUser, Error (Client.CallRefused "Grund")))
            Expect.equal (cardId failed) (Some a.Id) "Karte wieder da"
            Expect.equal (lineOf failed) (Some (FeedbackError, "Frage nicht geändert", "Grund", None)) "rot"

        testCase "ohne Antwort auf Erledigt steht es gelb, das Neulesen entscheidet, ob die Karte bleibt" <| fun () ->
            let lost, msgs, _ =
                walking [ a; b ]
                |> step ReviewConfirm
                |> run (QuestionAnswered (a.Id, ResolveQuestion (questionIdOf a), Error (Client.CallBroken "Netz")))
            Expect.equal (cardId lost, lost.Review.Value.Confirming) (Some a.Id, None) "Karte A, Knopf frei"
            Expect.equal (lineOf lost |> Option.map (fun (tone, _, _, button) -> tone, button)) (Some (FeedbackWarning, Some "Erneut")) "gelb"
            Expect.contains msgs (RunRereadQuestion a.Id) "liest neu"
            let reread (fresh: LedgerEntryView) = lost |> step (Components.Ledger.State.questionRereadAnswer lost a.Id (Ok (Some fresh)))
            Expect.equal (cardId (reread a)) (Some a.Id) "noch offen: A bleibt"
            let gone = reread { a with OpenQuestion = None }
            Expect.equal (cardId gone) (Some b.Id) "war erledigt: B"
            Expect.equal (lineOf (gone |> step ReviewRetryLast)) (Some (FeedbackOk, "Frage erledigt", "Payee 1", None)) "Erneut sagt, dass es erledigt ist"

        testCase "solange Rückgängig läuft, überspringt das Neulesen die zurückgeholte Karte nicht" <| fun () ->
            let undone = walking [ a; b ] |> step ReviewConfirm |> step (resolved a) |> step ReviewUndoLast
            let read = undone |> step (ReviewEntryRefreshed (a.Id, 0, undone.DetailFor, Ok (Some { a with OpenQuestion = None })))
            Expect.equal (cardId read) (Some a.Id) "A bleibt"
            let undo = (questionOutcome a.Id a.OpenQuestion None).Undo.Value
            let back = read |> step (QuestionUndone (undo, Ok (questionOutcome a.Id None a.OpenQuestion)))
            Expect.equal (reviewCardOf back |> Option.bind (fun e -> e.OpenQuestion)) a.OpenQuestion "die Frage steht wieder da"

        // Bug beim Bau (Aufzählung, Tiefe 8): kam die Karte erst nach dem Start des Lesens zurück, kannte die Antwort keinen
        // Stand von vorher, die offene Frage ging verloren und das Ende sagte „Keine Frage mehr offen“.
        testCase "nach verlorener Antwort auf Rückgängig zeigt das Neulesen die wieder offene Frage, auch ohne Stand von vorher" <| fun () ->
            let undone = walking [ a; b ] |> step ReviewConfirm |> step (resolved a) |> step ReviewUndoLast
            Expect.equal (cardId undone) (Some a.Id) "A ist zurück"
            let undo = (questionOutcome a.Id a.OpenQuestion None).Undo.Value
            let lost = undone |> step (QuestionUndone (undo, Error (Client.CallBroken "Netz")))
            Expect.equal (cardId lost) (Some a.Id) "bleibt bis zum Neulesen"
            let reread = lost |> step (QuestionReread (a.Id, lost.BrokenCalls, None, Ok (Some a)))
            Expect.equal (reviewCardOf reread |> Option.bind (fun e -> e.OpenQuestion)) a.OpenQuestion "die Frage ist wieder da"

        testCase "Kategorie und Memo auf der Karte lassen die Frage offen, das Memo meldet sich in der Zeile" <| fun () ->
            let model = walking [ a; b ]
            let editing = model |> step (StartMemoEdit a.Id) |> step (MemoEditChanged "Geschenk")
            Expect.equal (reviewEditorPlace editing.Review.Value) ReviewEditorPlace.OverCard "über der Karte"
            let saving, msgs, _ = run (StartSaveMemo a.Id) editing
            Expect.equal msgs [ RunSetMemo (a.Id, "Geschenk") ] "speichert"
            Expect.isSome saving.MemoEdit "das Feld bleibt bis zur Antwort"
            let saved, _, external = run (MemoSet (a.Id, Ok { PreviousMemo = None; CurrentMemo = Some "Geschenk"; MemoChange = MemoChanged })) saving
            Expect.equal external NoOp "kein Toast"
            Expect.equal (lineOf saved |> Option.map (fun (tone, _, _, button) -> tone, button)) (Some (FeedbackOk, Some "Rückgängig")) "Zeile"
            let card = (reviewCardOf saved).Value
            Expect.equal (card.Id, card.Memo, card.OpenQuestion) (a.Id, Some "Geschenk", a.OpenQuestion) "Karte A mit Memo, Frage offen"
            let _, undo, _ = run ReviewUndoLast saved
            Expect.contains undo (RunUndoMemo (a.Id, None)) "Rückgängig"
            let food = YnabCategoryId (Guid.NewGuid())
            let categorized =
                model
                |> step (StartSetEntryCategory (a.Id, Some food))
                |> step (EntryCategorySet (a.Id, Some food, Ok { Previous = None; Change = CategoryChanged; PreviousTransferAccountId = None; LinkedCounterpartDate = None; ChangedEntries = None }))
            Expect.equal (cardId categorized, (reviewCardOf categorized).Value.OpenQuestion) (Some a.Id, a.OpenQuestion) "Kategorie: Karte bleibt"

        testCase "lehnt der Server das Memo ab, bleibt das Feld mit dem Entwurf offen" <| fun () ->
            let failed, _, external =
                walking [ a ]
                |> step (StartMemoEdit a.Id)
                |> step (MemoEditChanged "Geschenk")
                |> step (StartSaveMemo a.Id)
                |> run (MemoSet (a.Id, Error (Client.CallRefused "Grund")))
            Expect.equal (failed.MemoEdit |> Option.map (fun e -> e.MemoDraft), external) (Some "Geschenk", NoOp) "Entwurf, kein Toast"
            Expect.equal (failed.MemoRows |> Map.tryFind a.Id) (Some (MemoCommandFailed { Tone = FeedbackError; Title = "Memo nicht geändert"; Reason = "Grund" })) "Grund im Feld"

        // Bug (Bestandsreview 2026-12-24, ledger-qbt3r): bei offenem Memo, Betrag oder Payee wechselten „Später“ und die Rückfrage
        // die Karte und verwarfen den Entwurf.
        testCase "eine laufende Kategorie und jede offene Eingabe halten Erledigt, Später und die Rückfrage fest" <| fun () ->
            let sending = walking [ a; b ] |> step (StartSetEntryCategory (a.Id, None))
            let memo = walking [ a; b ] |> step (StartMemoEdit a.Id) |> step (MemoEditChanged "Geschenk")
            let amount = walking [ a; b ] |> step ReviewShowDetails |> step (OpenAmountEdit a.Id)
            let payee = walking [ a; b ] |> step (OpenPayeeEdit a.Id)
            let splitting = walking [ a; b ] |> step ReviewOpenSplit
            Expect.isSome splitting.SplitEditor "Editor offen"
            Expect.isSome amount.AmountEdit "Betrag offen"
            for name, model in [ "Kategorie", sending; "Aufteilen", splitting; "Memo", memo; "Betrag", amount; "Payee", payee ] do
                for msg in [ ReviewConfirm; ReviewSkip; ReviewAsk ] do
                    let held, msgs, _ = run msg model
                    Expect.equal (held, msgs) (model, []) $"{name}: {msg}"
                Expect.isTrue (reviewCardHeld model a.Id && reviewAskHeld model a) $"{name}: Knöpfe gedämpft"

        // Bug (ledger-t5qsd): das Memo-Feld der Karte setzte neben dem offenen Memo im Panel den Entwurf auf den gespeicherten
        // Text zurück, der Payee der Karte verwarf ihn.
        testCase "eine offene Eingabe lässt an der Karte keine zweite aufgehen" <| fun () ->
            let memo = walking [ a; b ] |> step ReviewShowDetails |> step (StartMemoEdit a.Id) |> step (MemoEditChanged "Geschenk")
            let amount = walking [ a; b ] |> step ReviewShowDetails |> step (OpenAmountEdit a.Id) |> step (AmountDraftChanged "12,50")
            let payee = walking [ a; b ] |> step (OpenPayeeEdit a.Id)
            let splitting = walking [ a; b ] |> step ReviewOpenSplit
            for name, editing in [ "Memo", memo; "Betrag", amount; "Payee", payee; "Aufteilung", splitting ] do
                Expect.isTrue (entryInputOpen editing) $"{name}: offen"
                for msg in [ StartMemoEdit a.Id; OpenAmountEdit a.Id; OpenPayeeEdit a.Id; OpenSplitEditor a.Id ] do
                    let after, msgs, _ = run msg editing
                    Expect.equal (after, msgs) (editing, []) $"{name}, {msg}: nichts geschieht"

        // ledger-xh9mz: am PC steht das Detail neben der Karte mit „Erledigt, weiter“, am Handy verdeckt das Sheet sie.
        testCase "neben der Karte fehlt im Detail Erledigt und Geprüft bleibt Rahmenknopf, im Sheet steht Erledigt" <| fun () ->
            let card : LedgerEntryView = { a with NeedsReview = true }
            let gone : LedgerEntryView = { card with OpenQuestion = None }
            let filled (model: Model) (entry: LedgerEntryView) =
                [ if (detailResolveMsg model entry).IsSome then "Erledigt"
                  if (detailReviewButtonFor model entry).Primary then "Geprüft" ]
            let sheet = walking [ card; b ] |> step ReviewShowDetails
            Expect.equal (filled sheet card) [ "Erledigt" ] "Handy"
            Expect.equal (filled sheet gone) [ "Geprüft" ] "Handy, erledigt"
            let panel = sheet |> step (DetailFormChanged DetailPanel)
            Expect.equal (filled panel card, filled panel gone) ([], []) "PC"

        // ledger-nhaa2: im Durchgehen am PC waren „Erledigt“ im Detail und „Passt, weiter“ auf der Karte daneben beide gefüllt.
        testCase "beim Durchgehen am PC steht Erledigt im Detail als Rahmenknopf, im Detail ist kein Knopf gefüllt" <| fun () ->
            let card : LedgerEntryView = { a with NeedsReview = true }
            let gone : LedgerEntryView = { card with OpenQuestion = None }
            let filled (model: Model) (entry: LedgerEntryView) =
                [ if (detailResolveMsg model entry).IsSome && detailResolvePrimary model then "Erledigt"
                  if (detailReviewButtonFor model entry).Primary then "Geprüft" ]
            let model, _ = Components.Ledger.State.init ()
            let opened = { model with Users = withLena; DetailForm = DetailPanel; Categories = Success [] } |> step ReviewOpened
            let walk = opened |> step (ReviewQueueLoaded (opened.ReviewGeneration, [], Ok [ card ])) |> step ReviewShowDetails
            Expect.equal (cardId walk) (Some a.Id) "die Karte steht"
            Expect.isSome (detailResolveMsg walk card) "Erledigt"
            Expect.equal (filled walk card, filled walk gone) ([], []) "PC, mit Frage und nach Erledigt"
            let sheet = walk |> step (DetailFormChanged DetailSheet)
            Expect.equal (filled sheet card, filled sheet gone) ([ "Erledigt" ], [ "Geprüft" ]) "Handy, das Sheet verdeckt die Karte"
            let left = walk |> step ReviewLeft
            Expect.equal (filled left card, filled left gone) ([ "Erledigt" ], [ "Geprüft" ]) "PC außerhalb des Durchgehens"

        testCase "Erledigt unter offenen Details lässt sie stehen, nach dem Schließen geht es weiter" <| fun () ->
            let detailed = walking [ a; b ] |> step ReviewShowDetails |> step (StartQuestion (a.Id, ResolveQuestion (questionIdOf a)))
            let answered = detailed |> step (resolved a)
            let stale = answered |> step (ReviewEntryRefreshed (a.Id, 0, answered.DetailFor, Ok (Some { a with OpenQuestion = None })))
            for name, model in [ "Antwort", answered; "Neulesen", stale ] do
                Expect.equal (cardId model, model.Review.Value.DetailShown) (Some a.Id, true) name
            let closed, msgs, _ = run CloseDetail answered
            Expect.contains msgs (RunReviewRefresh a.Id) "liest neu"
            let next = closed |> step (ReviewEntryRefreshed (a.Id, 0, closed.DetailFor, Ok (Some { a with OpenQuestion = None })))
            Expect.equal (cardId next) (Some b.Id) "die nächste"
            let further, msgs, _ = run ReviewConfirm answered
            Expect.equal (cardId further) (Some b.Id) "der Hauptknopf geht weiter"
            Expect.isFalse (msgs |> List.exists (function RunQuestion _ -> true | _ -> false)) "ohne zweiten Befehl"

        // Am PC steht das Detail als Panel neben der Karte.
        testCase "Erledigt, weiter auf der Karte geht auch mit offenen Details zur nächsten" <| fun () ->
            let answered = walking [ a; b ] |> step ReviewShowDetails |> step ReviewConfirm |> step (resolved a)
            Expect.equal (cardId answered, answered.Review.Value.DetailShown) (Some b.Id, false) "die nächste"

        testCase "eine inzwischen erledigte, umgefragte, gelöschte oder zurückgehaltene Buchung wird übersprungen, eine geprüfte nicht" <| fun () ->
            let duplicate =
                { Reason = "x"; MatchDate = DateTime(2026, 12, 1); MatchAmount = a.Amount; MatchPayee = None; MatchCategoryName = None; MatchEntryId = None }
            let model = walking [ a; b ]
            for name, fresh, stays in
                [ "erledigt", Some { a with OpenQuestion = None }, false
                  "umgefragt", Some { a with OpenQuestion = Some (toLena a.Id) }, false
                  "gelöscht", Some { a with Removal = Some RemovedDeleted }, false
                  "zurückgehalten", Some { a with PossibleDuplicate = Some duplicate }, false
                  "unbekannt", None, false
                  "geprüft", Some { a with NeedsReview = false }, true ] do
                let read = model |> step (ReviewEntryRefreshed (a.Id, 0, model.DetailFor, Ok fresh))
                Expect.equal (cardId read) (Some (if stays then a.Id else b.Id)) name

        // Bug (Review zu ledger-g6jy5): die geladene Liste des Kassenbuchs kannte die Frage noch nicht und verdeckte sie auf der
        // Karte. „Erledigt, weiter“ schickte nichts, und das Ende sagte „Keine Frage mehr offen“.
        testCase "eine veraltete Liste des Kassenbuchs verdeckt die Frage nicht, auch nicht auf der zweiten Karte" <| fun () ->
            let model = walkingOver (Success [ { a with OpenQuestion = None }; { b with OpenQuestion = Some (toLena b.Id) } ]) [ a; b ]
            for name, start, card in [ "erste", model, a; "zweite", step ReviewSkip model, b ] do
                let _, msgs, _ = run ReviewConfirm start
                Expect.equal msgs [ RunQuestion (card.Id, ResolveQuestion (questionIdOf card)) ] name
            let skipped = model |> step ReviewSkip |> step ReviewSkip
            Expect.equal (questionsStillOpen skipped) (Some 2) "das Ende nennt beide"

        testCase "die Schlange trägt keine Frage ein, zu der gerade ein Befehl läuft, und liest geänderte Zähler neu" <| fun () ->
            let opened = openedOver (Success [ { a with OpenQuestion = None } ])
            let answer = ReviewQueueLoaded (opened.ReviewGeneration, [], Ok [ a ])
            let _, msgs, _ = run answer opened
            Expect.contains msgs RunRefreshTotals "Zähler neu"
            let sending = { opened with QuestionRows = Map.ofList [ a.Id, QuestionSending ] }
            let loaded, msgs, _ = run answer sending
            Expect.equal loaded.Entries sending.Entries "die Antwort des Befehls gilt"
            Expect.isFalse (List.contains RunRefreshTotals msgs) "nichts gezählt"

        // Bug (Review zu ledger-g6jy5): die Karte ging von selbst weiter und verwarf dabei Memo oder Payee im Entwurf.
        yield! [ "verlorene Antwort",
                 step ReviewConfirm >> step (QuestionAnswered (a.Id, ResolveQuestion (questionIdOf a), Error (Client.CallBroken "Netz"))),
                 (fun model -> step (Components.Ledger.State.questionRereadAnswer model a.Id (Ok (Some { a with OpenQuestion = None }))) model)
                 "anderswo erledigt", id, (fun model -> step (Components.Ledger.State.reviewRefreshAnswer model a.Id (Ok (Some { a with OpenQuestion = None }))) model)
                 "Antwort, während Erledigt läuft", step ReviewConfirm, step (resolved a) ]
               |> List.map (fun (way, before, answer) ->
                   testCase $"mit offener Eingabe geht die Karte nicht von selbst weiter, der Hauptknopf danach schon: {way}" <| fun () ->
                       for edit, start, isOpen, cancel in
                           [ "Memo", (step (StartMemoEdit a.Id) >> step (MemoEditChanged "Geschenk")), (fun (m: Model) -> m.MemoEdit.IsSome), CancelMemoEdit
                             "Payee", step (OpenPayeeEdit a.Id), (fun (m: Model) -> m.PayeeEdit.IsSome), CancelPayeeEdit ] do
                           let held = walking [ a; b ] |> before |> start |> answer
                           Expect.equal (cardId held, isOpen held) (Some a.Id, true) $"{edit}: Karte und Eingabe bleiben"
                           Expect.equal ((reviewCardOf held).Value.OpenQuestion, held.Review.Value.Confirming) (None, None) $"{edit}: ohne offene Frage"
                           let next, msgs, _ = held |> step cancel |> run ReviewConfirm
                           Expect.equal (cardId next) (Some b.Id) $"{edit}: der Hauptknopf geht weiter"
                           Expect.isFalse (msgs |> List.exists (function RunQuestion _ -> true | _ -> false)) $"{edit}: ohne Befehl")

        testCase "eine gelöschte oder zurückgehaltene Buchung geht auch mit offener Eingabe weiter" <| fun () ->
            let editing = walking [ a; b ] |> step (StartMemoEdit a.Id) |> step (MemoEditChanged "Geschenk")
            let duplicate =
                { Reason = "x"; MatchDate = DateTime(2026, 12, 1); MatchAmount = a.Amount; MatchPayee = None; MatchCategoryName = None; MatchEntryId = None }
            for name, fresh in [ "gelöscht", { a with Removal = Some RemovedDeleted }; "zurückgehalten", { a with PossibleDuplicate = Some duplicate } ] do
                Expect.equal (cardId (editing |> step (ReviewEntryRefreshed (a.Id, 0, editing.DetailFor, Ok (Some fresh))))) (Some b.Id) name

        // Bug (Review zu ledger-g6jy5): der Fehler des Befehls blieb nach einem gelungenen Neulesen der Karte stehen, das Ende
        // zählte die Frage noch als offen.
        testCase "ein gelungenes Neulesen der Karte nimmt den alten Fehler der Frage weg, das Ende zählt richtig" <| fun () ->
            let lost =
                walking [ a ]
                |> step ReviewConfirm
                |> step (QuestionAnswered (a.Id, ResolveQuestion (questionIdOf a), Error (Client.CallBroken "Netz")))
                |> fun lost -> step (Components.Ledger.State.questionRereadAnswer lost a.Id (Error "weg")) lost
            Expect.equal (questionsStillOpen (step ReviewSkip lost)) (Some 1) "unbekannt: zählt als offen"
            let reading, msgs, _ = run (RunReviewRefresh a.Id) lost
            Expect.equal msgs [ RunRereadQuestion a.Id ] "das Neulesen der Karte liest auch die Frage"
            let refreshed (fresh: LedgerEntryView) = reading |> step (Components.Ledger.State.questionRereadAnswer reading a.Id (Ok (Some fresh)))
            Expect.equal (questionsStillOpen (refreshed { a with OpenQuestion = None })) (Some 0) "war erledigt"
            let still = refreshed a
            Expect.isEmpty still.QuestionRows "noch offen: der Fehler ist weg"
            Expect.equal (questionsStillOpen (step ReviewSkip still)) (Some 1) "und zählt einmal"

        testCase "Tasten: Enter erledigt ohne Kategorie, L fragt zurück, die Leiste nennt beides" <| fun () ->
            let bare = { a with CategoryId = None; CategoryName = None }
            let model = walking [ bare; b ]
            Expect.equal (Components.Ledger.View.reviewKeyFor model "BODY" false false "Enter") (Some KeyConfirm) "Enter"
            Expect.equal (Components.Ledger.View.reviewLeaveOf model KeyAsk) (Some Client.DesignSystem.ReviewCard.LeaveQuiet) "L fliegt nach links"
            let keys = Components.Ledger.View.questionKeysFor (fun _ -> true) bare
            Expect.contains keys ("Enter", "erledigt") "Enter in der Leiste"
            Expect.contains keys ("L", "Lena fragen") "L in der Leiste"

        testCase "das Ende sagt nur dann, dass nichts offen ist, wenn es stimmt" <| fun () ->
            for load, count, stillOpen, title, green in
                [ UsersReady, 0, 0, "Keine Frage offen", true
                  // Bug (Review zu ledger-g6jy5): ohne Liste der Nutzer ist offen, ob die Schlange dem Richtigen gilt.
                  UsersFailed, 0, 0, "Keine Frage gefunden", false
                  UsersFailed, 1, 0, "Keine Frage mehr offen", true
                  UsersReady, 1, 0, "Keine Frage mehr offen", true
                  UsersReady, 3, 0, "Keine Frage mehr offen", true
                  UsersReady, 3, 1, "Noch 1 Frage offen", false
                  UsersReady, 3, 2, "Noch 2 Fragen offen", false ] do
                let shown, text, isGreen = questionEndText load count stillOpen
                Expect.equal (shown, isGreen) (title, green) $"{load}, {count}, {stillOpen}"
                Expect.equal (text = questionUsersFailedReason) (load = UsersFailed && count = 0) $"{load}, {count}: Grund"

        testCase "„fragen“ nennt seinen Grund, wenn die Karte keine Frage an dich mehr trägt" <| fun () ->
            for name, busy, question, reason in
                [ "an dich", false, a.OpenQuestion, None
                  "erledigt", false, None, Some "Frage ist erledigt"
                  "umgefragt", false, Some (toLena a.Id), Some "Frage geht an Lena"
                  "Rückgängig läuft", true, None, None ] do
                Expect.equal (questionGoneReason withLena busy { a with OpenQuestion = question }) reason name

        testCase "das normale Durchgehen erledigt mit dem Hauptknopf weiter den Prüfvermerk, auch bei einer Frage an dich" <| fun () ->
            let model, _ = Components.Ledger.State.init ()
            let opened = { model with Users = withLena } |> step ReviewOpened
            let reviewing = opened |> step (ReviewQueueLoaded (opened.ReviewGeneration, [], Ok [ a; questionEntry 2 ]))
            Expect.equal (reviewQueueOf reviewing |> Option.map List.length) (Some 2) "alle zu prüfenden"
            let _, msgs, _ = run ReviewConfirm reviewing
            Expect.equal msgs [ RunReviewConfirm a.Id ] "Prüfvermerk"
            let answered = reviewing |> step (ReviewQuestion (ResolveQuestion (questionIdOf a))) |> step (resolved a)
            Expect.equal (cardId answered) (Some a.Id) "Erledigt lässt die Karte stehen"
    ]

// ============================================
// Alle Reihenfolgen
// ============================================

/// Ein Aufruf, dessen Antwort aussteht.
type private Pending =
    | Command of entryId: Guid * QuestionCommand
    | Undo of QuestionUndo
    /// Ein Neulesen: die Antwort mit dem Stand des Servers bei seinem Start.
    | Read of Msg

/// Der Server des Orakels: je Buchung die offene Frage, dazu alle je gestellten Fragen für „Rückgängig“.
type private World = { Open: Map<Guid, OpenQuestionView option>; Known: Map<Guid, OpenQuestionView>; Asked: int; Pending: Pending list }

let private entries = [ a; b ]
let private entryIn (world: World) (id: Guid) =
    entries |> List.tryFind (fun e -> e.Id = id) |> Option.map (fun e -> { e with OpenQuestion = world.Open.[id] })

let private isToMe (question: OpenQuestionView option) = question |> Option.exists (fun q -> q.AskedUserId = romanUser.Id)

/// Führt einen Befehl am Server aus: der neue Stand und die Antwort.
let private execute (pending: Pending) (world: World) : World * Result<QuestionOutcome, string> =
    let change id (after: OpenQuestionView option) (world: World) =
        let before = world.Open.[id]
        { world with Open = world.Open |> Map.add id after }, Ok (questionOutcome id before after)
    let openId id = world.Open.[id] |> Option.map (fun q -> q.QuestionId)
    match pending with
    | Command (id, ResolveQuestion question) when openId id = Some question -> change id None world
    | Command (id, AskUser user) ->
        let question = { questionBetween romanUser user id with QuestionId = Guid.Parse $"0195f8ff-0000-7000-8000-{world.Asked:D12}" }
        change id (Some question) { world with Asked = world.Asked + 1; Known = world.Known |> Map.add question.QuestionId question }
    | Undo undo when openId undo.EntryId = undo.ExpectedQuestionId ->
        change undo.EntryId (undo.PreviousQuestionId |> Option.map (fun id -> world.Known.[id])) world
    | _ -> world, Error "abgelehnt"

/// Die Nachricht zur Antwort. `lost`: die Antwort geht verloren.
let private answerOf (pending: Pending) (lost: bool) (result: Result<QuestionOutcome, string>) : Msg =
    let result = if lost then Error (Client.CallBroken "Netz") else Result.mapError Client.CallRefused result
    match pending with
    | Command (id, command) -> QuestionAnswered (id, command, result)
    | Undo undo -> QuestionUndone (undo, result)
    | Read answer -> answer

/// Schickt eine Nachricht und nimmt alles auf, was daraus zum Server geht. Folgenachrichten ohne Server laufen sofort.
let rec private send (msg: Msg) (model: Model, world: World) : Model * World =
    match msg with
    | RunQuestion (id, command) -> model, { world with Pending = world.Pending @ [ Command (id, command) ] }
    | RunUndoQuestion undo -> model, { world with Pending = world.Pending @ [ Undo undo ] }
    // Mit dem Fehler eines Befehls an der Karte geht das Neulesen durch `update` (`RunRereadQuestion`).
    | RunReviewRefresh id when not (model.QuestionRows |> Map.exists (fun row state -> row = id && state <> QuestionSending)) ->
        model, { world with Pending = world.Pending @ [ Read (Components.Ledger.State.reviewRefreshAnswer model id (Ok (entryIn world id))) ] }
    | RunRereadQuestion id ->
        model, { world with Pending = world.Pending @ [ Read (Components.Ledger.State.questionRereadAnswer model id (Ok (entryIn world id))) ] }
    | RunReviewSuggestions _
    | RunRefreshTotals
    | LoadHistory _ -> model, world
    | _ ->
        let model', msgs, external = run msg model
        // Die Nachricht nur im Fehlerfall als Text: `%A` je Schritt machte die Aufzählung zehnmal so langsam.
        if external <> NoOp then failtestf "kein Toast erwartet nach %A: %A" msg external
        msgs |> List.fold (fun state next -> send next state) (model', world)

[<Tests>]
let enumerationTests =
    testCase "Fragen an dich: in jeder Reihenfolge zeigt die Karte nur offene Fragen, trifft jeder Befehl die gezeigte, und das Ende verschweigt keine" <| fun () ->
        let mutable visited, lostThenEnd, undone, retried = 0, 0, 0, 0
        let actions = [ "Erledigt", ReviewConfirm; "Später", ReviewSkip; "Zurückfragen", ReviewAsk; "Rückgängig", ReviewUndoLast; "Erneut", ReviewRetryLast ]
        let rec walk (depth: int) (path: string list) (model: Model, world: World) =
            visited <- visited + 1
            let shown = String.concat " → " (List.rev path)
            let commands = world.Pending |> List.choose (function Command (id, _) -> Some id | Undo undo -> Some undo.EntryId | Read _ -> None)
            Expect.equal (List.distinct commands) commands $"höchstens ein Befehl je Buchung: {shown}"
            let stillOpen = world.Open |> Map.filter (fun _ question -> isToMe question) |> Map.count
            match cardId model, questionsStillOpen model with
            | None, Some 0 -> Expect.equal stillOpen 0 $"das Ende verschweigt keine offene Frage: {shown}"
            | None, Some claimed when List.isEmpty world.Pending -> Expect.equal claimed stillOpen $"Zahl am Ende: {shown}"
            | None, None -> Expect.isNonEmpty commands $"nur solange ein Befehl läuft: {shown}"
            | Some id, _ when List.isEmpty world.Pending ->
                Expect.isTrue (isToMe world.Open.[id]) $"die gezeigte Frage ist am Server offen: {shown}"
                Expect.equal (reviewCardOf model |> Option.bind (fun e -> e.OpenQuestion)) world.Open.[id] $"und dieselbe: {shown}"
            | _ -> ()
            // Niemand fragt in dieser Welt etwas Neues: keine Buchung kommt noch einmal dran, „i von n“ springt nicht.
            Expect.equal (reviewQueueOf model) (Some (entries |> List.map (fun e -> e.Id))) $"die Schlange bleibt: {shown}"
            if List.isEmpty world.Pending then
                for listed in model.Entries |> RemoteData.withDefault [] do
                    Expect.equal listed.OpenQuestion world.Open.[listed.Id] $"die Frage in der Zeile des Kassenbuchs: {shown}"
                Expect.isNone (model.Review |> Option.bind (fun r -> r.Confirming)) $"nichts hängt: {shown}"
            if depth > 0 then
                for name, msg in actions do
                    let model', world' = send msg (model, world)
                    let fresh = world'.Pending |> List.skip world.Pending.Length
                    match msg, fresh |> List.tryPick (function Command (id, command) -> Some (id, command) | _ -> None) with
                    | (ReviewConfirm | ReviewAsk), Some (id, _) -> Expect.equal (Some id) (cardId model) $"{name} trifft die gezeigte Karte: {shown}"
                    | ReviewSkip, sent -> Expect.isNone sent $"Später schickt nichts: {shown}"
                    | ReviewRetryLast, Some _ -> retried <- retried + 1
                    | _ -> ()
                    if fresh |> List.exists (function Undo _ -> true | _ -> false) then undone <- undone + 1
                    if (model', world') <> (model, world) then walk (depth - 1) (name :: path) (model', world')
                world.Pending
                |> List.iteri (fun i pending ->
                    let rest = { world with Pending = List.removeAt i world.Pending }
                    match pending with
                    | Read _ -> walk (depth - 1) ($"gelesen {i}" :: path) (send (answerOf pending false (Error "")) (model, rest))
                    | _ ->
                        let after, result = execute pending rest
                        for name, world', lost in [ "Antwort", after, false; "verloren, ausgeführt", after, true; "verloren", rest, true ] do
                            let next = send (answerOf pending lost result) (model, world')
                            if lost && (cardId model).IsNone then lostThenEnd <- lostThenEnd + 1
                            walk (depth - 1) ($"{name} {i}" :: path) next)
        let world =
            { Open = entries |> List.map (fun e -> e.Id, e.OpenQuestion) |> Map.ofList
              Known = entries |> List.choose (fun e -> e.OpenQuestion) |> List.map (fun q -> q.QuestionId, q) |> Map.ofList
              Asked = 1
              Pending = [] }
        walk 7 [] (walking entries, world)
        // Das Kassenbuch hat vorher geladen und kennt die Fragen noch nicht (Bug aus dem Review zu ledger-g6jy5). Eine Stufe
        // weniger: die Reihenfolgen sind dieselben, nur der Start ist ein anderer.
        walk 6 [ "veraltete Liste" ] (walkingOver (Success (entries |> List.map (fun e -> { e with OpenQuestion = None }))) entries, world)
        // Eine Abfrage neuer Fragen läuft schon, wenn die ersten Schritte kommen (Bug ledger-k479r): ihre Antwort kennt nur den
        // Stand davor, in jeder Reihenfolge.
        let listed = walkingOver (Success entries) entries
        let read = Read (Components.Ledger.State.newQuestionsAnswer listed (Ok entries))
        walk 6 [ "Nachricht" ] (listed, { world with Pending = [ read ] })
        // Die zweite von zwei Abfragen: bei ihrem Start stand nur die erste Buchung in der Schlange, den Rest brachte die andere.
        let second = Read (Components.Ledger.State.newQuestionsAnswer (walkingOver (Success entries) [ List.head entries ]) (Ok entries))
        walk 6 [ "zweite Nachricht" ] (listed, { world with Pending = [ second ] })
        Expect.isGreaterThan visited 50000 "die Aufzählung läuft wirklich"
        Expect.isGreaterThan lostThenEnd 0 "auch am Ende geht eine Antwort verloren"
        Expect.isGreaterThan undone 0 "Rückgängig kommt vor"
        Expect.isGreaterThan retried 0 "Erneut kommt vor"
