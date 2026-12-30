module LedgerMemoClientTests

// ledger-fa1fp: Memo bearbeiten im Kassenbuch-Detail, Client-Seite (ADR 0062), dazu die vier
// kleineren Punkte des Detail-Feinschliffs (Kategorie am Handy kurz, Fußtext im Picker,
// Styleguide). Der Reducer und die reinen Bausteine der Ansicht laufen ohne Proxy: `Start...`
// setzt den Zustand, der Aufruf steckt hinter `Run...` (ADR 0020). Feliz-Elemente lassen sich
// unter .NET nicht inspizieren; die Verdrahtung der Ansicht prüfen Quelltext-Zusicherungen,
// den Fokus im echten Memo-Feld prüft der `[fokus]`-Test in `scripts/ledger-memo.test.mjs`.

open System
open Expecto
open Shared.Domain
open Types
open Components.Ledger.Types

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private entryOf (n: int) : LedgerEntryView =
    { UserName = None; Id = Guid.Parse $"0195f700-0000-7000-8000-{n:D12}"
      AccountId = Guid.Parse "0195e700-0000-7000-8000-000000000001"
      Date = DateTime.Today
      Amount = eur -10m
      Payee = Some $"Payee fa1fp {n}"
      Memo = None
      CategoryName = Some "Haushalt"
      CategoryId = Some (Guid.Parse "0195d700-0000-7000-8000-000000000001")
      CategoryGroupName = Some "Alltag"
      Reconciled = false
      SplitCategoryGroupNames = Map.empty
      Splits = []
      Origin = MirroredFromYnab
      Removal = None
      NeedsReview = false
      Flag = NoFlag
      OpenQuestion = None
      IsTransfer = false
      TransferAccountId = None
      AmountLockReason = None
      SplitLockReason = None
      ExternalLinks = []
      PossibleDuplicate = None; CategoryFromOrderId = false; ReplacedCounterpartDate = None }

let private withMemo (n: int) (memo: string) = { entryOf n with Memo = Some memo }
let private idOf (n: int) = (entryOf n).Id

let private modelWith (rows: LedgerEntryView list) : Model =
    let model, _ = Components.Ledger.State.init ()
    { model with
        Entries = Success rows
        NextPage = 1
        TotalCount = List.length rows
        TotalAmount = eur (rows |> List.sumBy (fun e -> e.Amount.Amount))
        HasMoreEntries = false
        DetailFor = rows |> List.tryHead
        DetailForm = DetailPanel }

let private update = Components.Ledger.State.update

let private run (msg: Msg) (model: Model) : Model * Msg list * ExternalMsg =
    let model', cmd, external = update msg model
    let sent = ResizeArray<Msg>()
    for sub in cmd do
        sub sent.Add
    model', List.ofSeq sent, external

let private rowOf (n: int) (model: Model) =
    match model.Entries with
    | Success entries -> entries |> List.find (fun e -> e.Id = idOf n)
    | _ -> failtest "Entries sollte geladen sein"

let private outcome (previous: string option) (current: string option) : MemoOutcome =
    { PreviousMemo = previous; CurrentMemo = current; MemoChange = MemoChanged }

// ============================================
// Reine Bausteine
// ============================================

[<Tests>]
let memoBuildingBlockTests =
    testList "Memo bearbeiten: Aktion, Entwurf und Hinweis (reine Bausteine)" [

        testCase "ohne Memo steht Memo hinzufügen, mit Memo Bearbeiten" <| fun () ->
            Expect.equal (memoActionFor (entryOf 1)).Label "Memo hinzufügen" "ohne Memo"
            Expect.equal (memoActionFor (withMemo 1 "Lampe")).Label "Bearbeiten" "mit Memo"
            Expect.equal (memoActionFor (withMemo 1 "   ")).Label "Memo hinzufügen" "Leerraum ist kein Memo"
            Expect.isNone (memoActionFor (entryOf 1)).DisabledReason "aktiv"

        testCase "gelöschte Buchungen: die Aktion ist gesperrt und nennt den Grund" <| fun () ->
            let deleted = { entryOf 1 with Removal = Some RemovedDeleted }
            Expect.equal (memoActionFor deleted).DisabledReason (Some (memoRemovedReason RemovedDeleted)) "gelöscht"

        testCase "der Entwurf: zu lang ist ein Problem, gleiches Memo ist keine Änderung" <| fun () ->
            Expect.isNone (memoDraftProblem "kurz") "kurz geht"
            Expect.equal (memoDraftProblem (String('a', ynabMemoMaxLength + 1))) (Some memoTooLongReason) "zu lang"
            Expect.isFalse (memoDraftChangesEntry " Lampe " (withMemo 1 "Lampe")) "gleich bis auf Leerraum"
            Expect.isFalse (memoDraftChangesEntry "" (entryOf 1)) "leer bleibt leer"
            Expect.isTrue (memoDraftChangesEntry "Neu" (withMemo 1 "Lampe")) "anderer Text"
            Expect.isTrue (memoDraftChangesEntry "" (withMemo 1 "Lampe")) "Leeren ist eine Änderung"
            Expect.isFalse (memoDraftChangesEntry (String('a', ynabMemoMaxLength + 1)) (entryOf 1)) "zu lang zählt nicht"

        testCase "Meldungstexte zum Memo: gesetzt, geändert, entfernt" <| fun () ->
            Expect.equal (memoToastText None (Some "x")) "Memo gesetzt" "gesetzt"
            Expect.equal (memoToastText (Some "a") (Some "b")) "Memo geändert" "geändert"
            Expect.equal (memoToastText (Some "a") None) "Memo entfernt" "entfernt"

        testCase "Hinweis Memo nicht geändert nach gescheitertem Befehl; in der Leiste hat die Rückfrage Vorrang" <| fun () ->
            let failedRow = Some (MemoCommandFailed { Tone = FeedbackError; Title = "Memo nicht geändert"; Reason = "Netz" })
            let hint = memoHintFor failedRow |> Option.get
            Expect.equal (hint.Title, hint.Reason) ("Memo nicht geändert", "Netz") "Titel und Grund"
            Expect.isNone (memoHintFor None) "ohne Befehlsfehler kein Hinweis"
            match Components.Ledger.View.detailNoticeWithMemo None None None failedRow NotAsked (withMemo 1 "Lampe") with
            | Some (Components.Ledger.View.MemoNotice _) -> ()
            | other -> failtest $"erwartet MemoNotice, war {other}"
            match Components.Ledger.View.detailNoticeWithMemo None None (Some (QuestionFailed (Client.CallRefused "abgelehnt"))) failedRow NotAsked (withMemo 1 "Lampe") with
            | Some (Components.Ledger.View.QuestionNotice _) -> ()
            | other -> failtest $"die Rückfrage hat Vorrang, war {other}"

        testCase "Toast Rückgängig wird zur Nachricht StartUndoMemo" <| fun () ->
            match State.toastActionMsg (UndoMemo (idOf 1, Some "alt")) with
            | State.LedgerMsg (StartUndoMemo (id, previous)) ->
                Expect.equal (id, previous) (idOf 1, Some "alt") "Übersetzung"
            | other -> failtest $"erwartet StartUndoMemo, war {other}"
    ]

// ============================================
// Reducer
// ============================================

[<Tests>]
let memoReducerTests =
    testList "Memo bearbeiten: Reducer" [

        testCase "StartMemoEdit öffnet das Feld mit dem heutigen Memo, ohne Memo leer" <| fun () ->
            let model, msgs, _ = run (StartMemoEdit (idOf 1)) (modelWith [ withMemo 1 "Lampe" ])
            Expect.equal model.MemoEdit (Some { MemoEntryId = idOf 1; MemoDraft = "Lampe" }) "Feld offen"
            Expect.isEmpty msgs "noch kein Aufruf"
            let empty, _, _ = run (StartMemoEdit (idOf 1)) (modelWith [ entryOf 1 ])
            Expect.equal (empty.MemoEdit |> Option.map (fun e -> e.MemoDraft)) (Some "") "leerer Entwurf"

        testCase "bei gelöschter Buchung oder laufendem Aufruf öffnet das Feld nicht" <| fun () ->
            let deleted = modelWith [ { entryOf 1 with Removal = Some RemovedDeleted } ]
            let m1, _, _ = run (StartMemoEdit (idOf 1)) deleted
            Expect.isNone m1.MemoEdit "gelöscht"
            let sending = { modelWith [ entryOf 1 ] with MemoRows = Map.ofList [ idOf 1, MemoSending ] }
            let m2, _, _ = run (StartMemoEdit (idOf 1)) sending
            Expect.isNone m2.MemoEdit "Aufruf läuft"

        testCase "MemoEditChanged ändert den Entwurf, CancelMemoEdit schließt ohne Änderung" <| fun () ->
            let opened, _, _ = run (StartMemoEdit (idOf 1)) (modelWith [ withMemo 1 "Lampe" ])
            let typed, _, _ = run (MemoEditChanged "Lampe neu") opened
            Expect.equal (typed.MemoEdit |> Option.map (fun e -> e.MemoDraft)) (Some "Lampe neu") "Entwurf"
            let cancelled, _, _ = run CancelMemoEdit typed
            Expect.isNone cancelled.MemoEdit "geschlossen"
            Expect.equal (rowOf 1 cancelled).Memo (Some "Lampe") "Memo unverändert"

        // design-system-x045q: das Feld ist mehrzeilig, YNAB-Memos sind einzeilig. Eingefügte Umbrüche werden im
        // Entwurf zu je einem Leerzeichen, Zähler und Grund sehen schon den bereinigten Text.
        testCase "MemoEditChanged macht aus jedem Zeilenumbruch ein Leerzeichen, ohne Umbruch bleibt der Text" <| fun () ->
            let opened, _, _ = run (StartMemoEdit (idOf 1)) (modelWith [ entryOf 1 ])
            let draftAfter (text: string) =
                let typed, _, _ = run (MemoEditChanged text) opened
                typed.MemoEdit |> Option.map (fun e -> e.MemoDraft)
            Expect.equal (draftAfter "Lampe\nneu") (Some "Lampe neu") "\\n"
            Expect.equal (draftAfter "Lampe\r\nneu") (Some "Lampe neu") "\\r\\n"
            Expect.equal (draftAfter "Lampe\rneu") (Some "Lampe neu") "\\r"
            Expect.equal (draftAfter "a\n\nb\r\nc\r") (Some "a  b c ") "mehrere Umbrüche, je einer ein Leerzeichen"
            Expect.equal (draftAfter "Lampe  neu") (Some "Lampe  neu") "ohne Umbruch gleich"

        testCase "Esc schließt erst das Memo-Feld, das Detail bleibt; der zweite Esc schließt das Detail" <| fun () ->
            let opened, _, _ = run (StartMemoEdit (idOf 1)) (modelWith [ entryOf 1 ])
            let first, _, _ = run EscapePressed opened
            Expect.isNone first.MemoEdit "Feld zu"
            Expect.isSome first.DetailFor "Detail bleibt"
            let second, _, _ = run EscapePressed first
            Expect.isNone second.DetailFor "Detail zu"

        testCase "ein anderes Detail oder Schließen verwirft den Entwurf" <| fun () ->
            let opened, _, _ = run (StartMemoEdit (idOf 1)) (modelWith [ entryOf 1; entryOf 2 ])
            let other, _, _ = run (OpenDetail (rowOf 2 opened)) opened
            Expect.isNone other.MemoEdit "anderes Detail"
            let closed, _, _ = run CloseDetail opened
            Expect.isNone closed.MemoEdit "geschlossen"

        testCase "StartSaveMemo sperrt die Zeile und stößt den Aufruf mit dem Entwurf an" <| fun () ->
            let opened, _, _ = run (StartMemoEdit (idOf 1)) (modelWith [ entryOf 1 ])
            let typed, _, _ = run (MemoEditChanged "Werkzeug") opened
            let model, msgs, _ = run (StartSaveMemo (idOf 1)) typed
            Expect.equal (model.MemoRows |> Map.tryFind (idOf 1)) (Some MemoSending) "läuft"
            Expect.equal msgs [ RunSetMemo (idOf 1, "Werkzeug") ] "Aufruf"

        testCase "zu langer Entwurf und laufender Aufruf: Speichern tut nichts" <| fun () ->
            let opened, _, _ = run (StartMemoEdit (idOf 1)) (modelWith [ entryOf 1 ])
            let tooLong, _, _ = run (MemoEditChanged (String('a', ynabMemoMaxLength + 1))) opened
            let m1, msgs1, _ = run (StartSaveMemo (idOf 1)) tooLong
            Expect.equal m1 tooLong "unverändert"
            Expect.isEmpty msgs1 "kein Aufruf"
            let typed, _, _ = run (MemoEditChanged "ok") opened
            let busy = { typed with MemoRows = Map.ofList [ idOf 1, MemoSending ] }
            let m2, msgs2, _ = run (StartSaveMemo (idOf 1)) busy
            Expect.equal m2 busy "unverändert"
            Expect.isEmpty msgs2 "kein zweiter Aufruf"

        testCase "unverändertes Memo: Speichern schließt das Feld ohne Aufruf" <| fun () ->
            let opened, _, _ = run (StartMemoEdit (idOf 1)) (modelWith [ withMemo 1 "Lampe" ])
            let padded, _, _ = run (MemoEditChanged "  Lampe ") opened
            let model, msgs, _ = run (StartSaveMemo (idOf 1)) padded
            Expect.isNone model.MemoEdit "Feld zu"
            Expect.isEmpty msgs "kein Aufruf"
            Expect.isEmpty model.MemoRows "keine Sperre"

        testCase "MemoSet Ok: Memo in Zeile und Detail, Feld zu, „✓ Gesetzt“ mit Rückgängig unter „Memo“, Historie neu" <| fun () ->
            let opened, _, _ = run (StartMemoEdit (idOf 1)) (modelWith [ entryOf 1 ])
            let model', msgs, external = run (MemoSet (idOf 1, Ok (outcome None (Some "Werkzeug")))) opened
            Expect.equal (rowOf 1 model').Memo (Some "Werkzeug") "Zeile"
            Expect.equal (model'.DetailFor |> Option.bind (fun d -> d.Memo)) (Some "Werkzeug") "Detail zieht mit"
            Expect.isNone model'.MemoEdit "Feld zu"
            Expect.isEmpty model'.MemoRows "Sperre gelöst"
            Expect.contains msgs (LoadHistory (idOf 1)) "die Historie holt die neue Zeile"
            Expect.equal external NoOp "kein Toast (ledger-enjex)"
            Expect.equal
                (model'.DetailNote |> Option.map (fun n -> n.Field, n.Tone, n.Text, n.Undo))
                (Some (AtMemo, FeedbackOk, "Gesetzt", Some (UndoMemo (idOf 1, None))))
                "unter „Memo“, Rückgängig kennt das alte Memo"

        testCase "MemoSet Ok beim Leeren: Memo weg, „✓ Entfernt“ mit dem alten Text zum Zurückholen; Ändern heißt „✓ Geändert“" <| fun () ->
            let model', _, external = run (MemoSet (idOf 1, Ok (outcome (Some "Lampe") None))) (modelWith [ withMemo 1 "Lampe" ])
            Expect.isNone (rowOf 1 model').Memo "kein Memo"
            Expect.equal external NoOp "kein Toast"
            Expect.equal
                (model'.DetailNote |> Option.map (fun n -> n.Text, n.Undo))
                (Some ("Entfernt", Some (UndoMemo (idOf 1, Some "Lampe"))))
                "altes Memo"
            let edited, _, _ = run (MemoSet (idOf 1, Ok (outcome (Some "Lampe") (Some "Kabel")))) (modelWith [ withMemo 1 "Lampe" ])
            Expect.equal (edited.DetailNote |> Option.map (fun n -> n.Text)) (Some "Geändert") "geändert"

        testCase "MemoSet ohne Änderung: kein Toast, kein Historie-Abruf" <| fun () ->
            let unchanged = { PreviousMemo = Some "x"; CurrentMemo = Some "x"; MemoChange = MemoUnchanged }
            let model', msgs, external = run (MemoSet (idOf 1, Ok unchanged)) (modelWith [ withMemo 1 "x" ])
            Expect.equal external NoOp "kein Toast"
            Expect.isEmpty msgs "kein Abruf"
            Expect.equal (rowOf 1 model').Memo (Some "x") "Memo gleich"

        testCase "MemoSet Error: der Befehlsfehler steht an der Zeile, das Feld bleibt mit dem Entwurf offen" <| fun () ->
            let opened, _, _ = run (StartMemoEdit (idOf 1)) (modelWith [ entryOf 1 ])
            let typed, _, _ = run (MemoEditChanged "Entwurf") opened
            let model', _, external = run (MemoSet (idOf 1, Error (Client.CallRefused "Buchung nicht gefunden"))) typed
            Expect.equal (model'.MemoRows |> Map.tryFind (idOf 1)) (Some (MemoCommandFailed { Tone = FeedbackError; Title = "Memo nicht geändert"; Reason = "Buchung nicht gefunden" })) "Zeilenzustand"
            Expect.equal (model'.MemoEdit |> Option.map (fun e -> e.MemoDraft)) (Some "Entwurf") "Entwurf bleibt"
            Expect.isNone (rowOf 1 model').Memo "Memo unverändert"
            Expect.equal external NoOp "nur im Editor (`Problem`), kein Toast (ledger-enjex)"
            Expect.isNone model'.DetailNote "keine zweite Meldung unter dem Feld"

        testCase "Weitertippen nach einem Befehlsfehler nimmt den Hinweis zurück" <| fun () ->
            let opened, _, _ = run (StartMemoEdit (idOf 1)) (modelWith [ entryOf 1 ])
            let failed, _, _ = run (MemoSet (idOf 1, Error (Client.CallRefused "Netz"))) opened
            let typed, _, _ = run (MemoEditChanged "weiter") failed
            Expect.isEmpty typed.MemoRows "kein Fehlerzustand mehr"

        testCase "Rückgängig: StartUndoMemo sperrt und stößt RunUndoMemo an; MemoRestored stellt das alte Memo her" <| fun () ->
            let model, msgs, _ = run (StartUndoMemo (idOf 1, Some "alt")) (modelWith [ withMemo 1 "neu" ])
            Expect.equal (model.MemoRows |> Map.tryFind (idOf 1)) (Some MemoSending) "läuft"
            Expect.equal msgs [ RunUndoMemo (idOf 1, Some "alt") ] "Aufruf"
            let restored, _, external = run (MemoRestored (idOf 1, Ok (outcome (Some "neu") (Some "alt")))) model
            Expect.equal (rowOf 1 restored).Memo (Some "alt") "altes Memo"
            Expect.isEmpty restored.MemoRows "Sperre gelöst"
            Expect.equal external NoOp "im offenen Detail kein Rücknahme-Toast (ledger-enjex)"
            let _, _, closedExternal =
                run (MemoRestored (idOf 1, Ok (outcome (Some "neu") (Some "alt")))) { model with DetailFor = None }
            match closedExternal with
            | ShowToast ("Memo zurückgesetzt", ToastSuccess) -> ()
            | other -> failtest $"Detail zu: erwartet Toast ohne Rückgängig, war {other}"

        testCase "Rückgängig auf kein Memo: das Memo ist danach weg" <| fun () ->
            let restored, _, _ = run (MemoRestored (idOf 1, Ok (outcome (Some "neu") None))) (modelWith [ withMemo 1 "neu" ])
            Expect.isNone (rowOf 1 restored).Memo "kein Memo"

        testCase "die Tastatur der Liste ist gesperrt, solange das Memo-Feld offen ist" <| fun () ->
            let opened, _, _ = run (StartMemoEdit (idOf 1)) (modelWith [ entryOf 1; entryOf 2 ])
            let focused = { opened with FocusedRow = Some (idOf 2) }
            let model, _, _ = run (ReviewKeyPressed Reviewed) focused
            Expect.equal model.ReviewMarkRows focused.ReviewMarkRows "G schaltet nichts"
    ]

// ============================================
// Ansicht: Kategorie am Handy kurz, Fußtext im Picker, Styleguide
// ============================================

[<Tests>]
let memoDetailNoteTests =
    let saved (model: Model) =
        let m, _, _ = run (MemoSet (idOf 1, Ok (outcome None (Some "Werkzeug")))) model
        m
    testList "Memo: Bestätigung am Feld im Detail (ledger-enjex)" [

        testCase "Sheet am Handy und Panel am PC zeigen dieselbe Bestätigung, ohne Toast" <| fun () ->
            let panel = saved (modelWith [ entryOf 1 ])
            let sheet = saved { modelWith [ entryOf 1 ] with DetailForm = DetailSheet }
            Expect.isSome panel.DetailNote "Panel"
            Expect.equal sheet.DetailNote panel.DetailNote "Sheet gleich"

        testCase "Rückgängig am Feld ist dieselbe Nachricht wie früher im Toast; Schließen übergibt an die Leiste" <| fun () ->
            let model = saved { modelWith [ entryOf 1 ] with DetailForm = DetailSheet }
            let kind = model.DetailNote.Value.Undo.Value
            Expect.equal (detailNoteUndoMsg kind) (Some (StartUndoMemo (idOf 1, None))) "am Feld"
            Expect.equal (State.toastActionMsg kind) (State.LedgerMsg (StartUndoMemo (idOf 1, None))) "wie der Toast"
            let closed, _, external = update CloseDetail model
            Expect.isNone closed.DetailNote "am Feld weg"
            match external with
            | PostFeedback note ->
                Expect.equal (note.Tone, note.Action, note.Detail) (FeedbackOk, "Memo gesetzt", Some "Payee fa1fp 1") "Leiste"
                Expect.equal (note.Act |> Option.map (fun a -> a.Kind)) (Some kind) "Rückgängig in der Leiste"
            | other -> failtest $"erwartet Leiste, war {other}"

        testCase "Rückgängig gelingt: Bestätigung weg, kein Toast" <| fun () ->
            let model = saved (modelWith [ entryOf 1 ])
            let restoring, _, _ = run (StartUndoMemo (idOf 1, None)) model
            let restored, _, external = run (MemoRestored (idOf 1, Ok (outcome (Some "Werkzeug") None))) restoring
            Expect.isNone restored.DetailNote "Bestätigung weg"
            Expect.equal external NoOp "kein Toast"

        testCase "Rückgängig gescheitert: rot unter „Memo“, ohne Zeile in der Hinweisleiste und ohne Toast" <| fun () ->
            let model = saved (modelWith [ entryOf 1 ])
            let restoring, _, _ = run (StartUndoMemo (idOf 1, None)) model
            let failed, _, external = run (MemoRestored (idOf 1, Error (Client.CallRefused "YNAB weg"))) restoring
            Expect.equal external NoOp "kein Toast"
            Expect.isEmpty failed.MemoRows "keine zweite rote Zeile"
            Expect.equal
                (failed.DetailNote |> Option.map (fun n -> n.Field, n.Tone, n.Text))
                (Some (AtMemo, FeedbackError, "Rückgängig nicht möglich: YNAB weg"))
                "rot am Feld"
            let _, _, closedExternal = run (MemoRestored (idOf 1, Error (Client.CallRefused "YNAB weg"))) { restoring with DetailFor = None }
            match closedExternal with
            | PostFeedback note -> Expect.equal (note.Tone, note.Action) (FeedbackError, "Rückgängig nicht möglich") "Detail zu: Leiste rot"
            | other -> failtest $"erwartet Leiste, war {other}"

        testCase "Memo nicht geändert bei schon geschlossenem Editor: rot unter „Memo“; bei geschlossenem Detail rot in der Leiste" <| fun () ->
            let failed, _, external = run (MemoSet (idOf 1, Error (Client.CallRefused "Netz"))) (modelWith [ entryOf 1 ])
            Expect.equal external NoOp "kein Toast"
            Expect.equal (failed.DetailNote |> Option.map (fun n -> n.Tone, n.Text)) (Some (FeedbackError, "Nicht geändert: Netz")) "rot am Feld"
            let _, _, closedExternal = run (MemoSet (idOf 1, Error (Client.CallRefused "Netz"))) { modelWith [ entryOf 1 ] with DetailFor = None }
            match closedExternal with
            | PostFeedback note ->
                Expect.equal (note.Tone, note.Action, note.Detail) (FeedbackError, "Memo nicht geändert", Some "Netz") "Leiste rot"
            | other -> failtest $"erwartet Leiste, war {other}"

        testCase "Speichern eines neuen Memos nimmt die stehende Bestätigung weg" <| fun () ->
            let model = saved (modelWith [ entryOf 1 ])
            let opened, _, _ = run (StartMemoEdit (idOf 1)) model
            let typed, _, _ = run (MemoEditChanged "Lampe") opened
            let saving, _, _ = run (StartSaveMemo (idOf 1)) typed
            Expect.isNone saving.DetailNote "weg"
    ]

[<Tests>]
let detailFeinschliffTests =
    testList "Detail-Feinschliff: Kategorie kurz am Handy, Fußtext, Styleguide" [

        testCase "Handy-Detail zeigt die Kategorie kurz, PC-Detail voll qualifiziert" <| fun () ->
            let entry = entryOf 1
            Expect.equal (Components.Ledger.View.detailCategoryLabel DetailSheet inBudget entry) "Haushalt" "Handy: der Blattname"
            Expect.equal (Components.Ledger.View.detailCategoryLabel DetailPanel inBudget entry) "Alltag: Haushalt" "PC: Gruppe und Name"

        testCase "ohne bekannte Gruppe sind beide Formen gleich, eine aufgeteilte Buchung heißt Aufgeteilt" <| fun () ->
            let noGroup = { entryOf 1 with CategoryGroupName = None }
            Expect.equal (Components.Ledger.View.detailCategoryLabel DetailPanel inBudget noGroup) "Haushalt" "PC ohne Gruppe"
            let split = { entryOf 1 with CategoryName = None; CategoryId = None; Splits = [ { Target = Uncategorized; Amount = eur -5m; Memo = None }; { Target = Uncategorized; Amount = eur -5m; Memo = None } ] }
            Expect.equal (Components.Ledger.View.detailCategoryLabel DetailSheet inBudget split) "Aufgeteilt" "Split heißt im Detail Aufgeteilt (ledger-zfj78)"

        testCase "die Split-Zeilen im Detail bleiben voll qualifiziert, auch am Handy (ADR 0045)" <| fun () ->
            let id = Guid.Parse "0195d700-0000-7000-8000-000000000002"
            let split = { Target = ToCategory (YnabCategoryId id, "Möbel"); Amount = eur -23.40m; Memo = None }
            Expect.equal
                (Components.Ledger.View.splitTargetLabel (Map.ofList [ id, "Wohnen" ]) split)
                "Wohnen: Möbel"
                "unabhängig von der Form des Details"
    ]

// ============================================
// Eine offene Eingabe hält jede zweite auf (ledger-t5qsd)
// ============================================

let private steps (msgs: Msg list) (model: Model) : Model =
    msgs |> List.fold (fun m msg -> let next, _, _ = run msg m in next) model

/// Die vier Eingaben an der Buchung 1: Name, öffnende Nachricht, Tippen, Abbrechen, Grund am gesperrten Feld. Der Entwurf
/// der Payee-Auswahl steht nicht im Modell, dort steht der Fehler einer abgelehnten Eingabe.
let private inputs : (string * Msg * Msg list * Msg * string) list =
    [ "Memo", StartMemoEdit (idOf 1), [ MemoEditChanged "Entwurf" ], CancelMemoEdit, "Erst das Memo speichern oder abbrechen"
      "Betrag", OpenAmountEdit (idOf 1), [ AmountDraftChanged "12,50" ], CancelAmountEdit, "Erst den Betrag speichern oder abbrechen"
      "Payee", OpenPayeeEdit (idOf 1), [ StartSavePayee (idOf 1, Some "  ") ], CancelPayeeEdit, "Erst den Payee speichern oder abbrechen"
      "Aufteilung", OpenSplitEditor (idOf 1), [ AddSplitLine ], CloseSplitEditor, "Erst die Aufteilung speichern oder abbrechen" ]

/// Welche Eingaben offen sind, in der Reihenfolge von `inputs`.
let private openOnes (model: Model) =
    [ model.MemoEdit.IsSome; model.AmountEdit.IsSome; model.PayeeEdit.IsSome; model.SplitEditor.IsSome ]

let private splitOf (n: int) : LedgerEntryView =
    { entryOf n with
        CategoryId = None
        CategoryName = None
        Splits =
            [ { Amount = eur -4m; Target = Uncategorized; Memo = None }
              { Amount = eur -6m; Target = Uncategorized; Memo = None } ] }

[<Tests>]
let secondInputTests =
    let memoTyped = [ StartMemoEdit (idOf 1); MemoEditChanged "Entwurf" ]
    testList "Detail: eine offene Eingabe hält jede zweite auf (ledger-t5qsd)" [

        // Bug (Review zu ledger-qbt3r): `OpenAmountEdit` und `OpenPayeeEdit` setzten `MemoEdit = None`, das getippte Memo
        // war ohne Meldung weg.
        for name, open' in [ "Betrag", OpenAmountEdit (idOf 1); "Payee", OpenPayeeEdit (idOf 1) ] do
            testCase $"{name} öffnen lässt das getippte Memo stehen" <| fun () ->
                let typed = modelWith [ withMemo 1 "Lampe" ] |> steps memoTyped
                let after, msgs, _ = run open' typed
                Expect.equal (after.MemoEdit |> Option.map (fun e -> e.MemoDraft)) (Some "Entwurf") "Entwurf"
                Expect.equal (openOnes after, msgs) ([ true; false; false; false ], []) "nur das Memo ist offen, kein Aufruf"

        // Bug: der Split-Editor verdeckte das offene Memo; × und Esc verwarfen zuerst das unsichtbare Memo, erst der zweite
        // Druck schloss den Editor.
        testCase "Aufteilen öffnet sich nicht über einem getippten Memo, × schließt das Memo und danach das Detail" <| fun () ->
            let typed = modelWith [ withMemo 1 "Lampe" ] |> steps memoTyped
            let after, msgs, _ = run (OpenSplitEditor (idOf 1)) typed
            Expect.equal (after, msgs) (typed, []) "nichts geschieht"
            let closeStep model = Components.Ledger.State.detailCloseStep model (rowOf 1 model)
            Expect.equal (closeStep after) CancelMemoEdit "× am sichtbaren Memo"
            Expect.equal (closeStep (steps [ CancelMemoEdit ] after)) CloseDetail "danach das Detail"

        // Bug: ein zweites Öffnen (Memo-Feld der Karte „Fragen an dich“ neben dem offenen Panel) setzte den Entwurf auf den
        // gespeicherten Text zurück.
        testCase "das Memo noch einmal öffnen lässt den Entwurf stehen" <| fun () ->
            let typed = modelWith [ withMemo 1 "Lampe" ] |> steps memoTyped
            let after, msgs, _ = run (StartMemoEdit (idOf 1)) typed
            Expect.equal (after, msgs) (typed, []) "nichts geschieht"

        // Bug (Review zu ledger-t5qsd): die Bestätigung mit „Rückgängig“ steht unter dem wieder geöffneten Memo. Die Antwort auf
        // die Rücknahme schloss das Feld und verwarf den Entwurf.
        testCase "„Rückgängig“ neben dem wieder geöffneten Memo nimmt das alte Memo zurück und lässt den Entwurf stehen" <| fun () ->
            let typed = modelWith [ withMemo 1 "neu" ] |> steps memoTyped
            let restoring, msgs, _ = run (StartUndoMemo (idOf 1, Some "alt")) typed
            Expect.equal msgs [ RunUndoMemo (idOf 1, Some "alt") ] "die Rücknahme geht hinaus"
            let restored = restoring |> steps [ MemoRestored (idOf 1, Ok (outcome (Some "neu") (Some "alt"))) ]
            Expect.equal (rowOf 1 restored).Memo (Some "alt") "zurückgenommen"
            Expect.equal (restored.MemoEdit |> Option.map (fun e -> e.MemoDraft)) (Some "Entwurf") "Entwurf"

        testCase "„Rückgängig“ neben dem wieder geöffneten Betrag lässt den Entwurf stehen" <| fun () ->
            let typed = modelWith [ entryOf 1 ] |> steps [ OpenAmountEdit (idOf 1); AmountDraftChanged "12,50" ]
            let back : AmountOutcome =
                { PreviousAmount = eur -10m; CurrentAmount = eur -8m; AmountChange = AmountChanged; CounterpartEntryId = None }
            let restored = typed |> steps [ StartUndoAmount (idOf 1, -8m); AmountRestored (idOf 1, Ok back) ]
            Expect.equal (rowOf 1 restored).Amount (eur -8m) "zurückgenommen"
            Expect.equal (restored.AmountEdit |> Option.map (fun e -> e.AmountDraft)) (Some "12,50") "Entwurf"

        testCase "jede offene Eingabe hält jede öffnende Nachricht auf, nach dem Abbrechen öffnen alle wieder" <| fun () ->
            for index, (name, open', typing, cancel, _) in List.indexed inputs do
                let editing = modelWith [ withMemo 1 "Lampe" ] |> steps (open' :: typing)
                Expect.equal (openOnes editing) (List.init 4 ((=) index)) $"{name} ist offen"
                for second, (other, openOther, _, _, _) in List.indexed inputs do
                    let after, msgs, external = run openOther editing
                    Expect.equal after editing $"{name} offen, {other}: Feld und Entwurf bleiben"
                    Expect.equal (msgs, external) ([], NoOp) $"{name} offen, {other}: kein Aufruf"
                    let reopened = editing |> steps [ cancel; openOther ]
                    Expect.equal (openOnes reopened) (List.init 4 ((=) second)) $"nach {name} öffnet {other}"

        testCase "nach dem Speichern des Memos öffnen alle vier wieder" <| fun () ->
            let saved =
                modelWith [ withMemo 1 "Lampe" ]
                |> steps (memoTyped @ [ StartSaveMemo (idOf 1); MemoSet (idOf 1, Ok (outcome (Some "Lampe") (Some "Entwurf"))) ])
            for index, (name, open', _, _, _) in List.indexed inputs do
                Expect.equal (openOnes (steps [ open' ] saved)) (List.init 4 ((=) index)) name

        testCase "die gesperrten Felder nennen die offene Eingabe, Betrag, Payee, Memo und Kategorie schicken nichts" <| fun () ->
            for entry in [ entryOf 1; splitOf 1 ] do
                let isSplit = not (List.isEmpty entry.Splits)
                let free = modelWith [ entry ]
                let hints model =
                    [ Components.Ledger.View.payeeLockHint model entry
                      Components.Ledger.View.splitActionLockHint model entry
                      Components.Ledger.View.memoLockHint model entry ]
                Expect.equal (hints free) [ None; None; None ] "ohne Eingabe frei"
                Expect.isNone (Components.Ledger.View.categoryHeldTitle free entry) "Kategorie frei"
                for name, open', typing, _, reason in inputs do
                    let editing = free |> steps (open' :: typing)
                    Expect.equal (inputHeldTitle editing) (Some reason) $"{name}: Grund"
                    Expect.equal (hints editing) [ Some reason; Some reason; Some reason ] $"{name}: Payee, Aufteilen, Memo"
                    Expect.equal (Components.Ledger.View.payeeHeldTitle editing entry) (Some reason) $"{name}: Payee-Zeile"
                    Expect.isNone (Components.Ledger.View.amountEditMsg editing entry) $"{name}: Betrag"
                    Expect.isNone (Components.Ledger.View.payeeEditMsg editing entry) $"{name}: Payee"
                    Expect.isNone (Components.Ledger.View.memoActionMsg editing entry) $"{name}: Memo"
                    // Nur bei einer aufgeteilten Buchung öffnet die Kategorie-Zeile den Split-Editor.
                    Expect.equal (Components.Ledger.View.categoryHeldTitle editing entry) (if isSplit then Some reason else None) $"{name}: Kategorie"
                    Expect.equal
                        (Components.Ledger.View.categoryArrowMsg editing entry)
                        (if isSplit then None else Some (OpenCategoryPicker entry.Id))
                        $"{name}: Kategorie-Auswahl"

        testCase "die eigene Sperre eines Felds hat Vorrang vor der offenen Eingabe" <| fun () ->
            let memoOpen entry = modelWith [ entry ] |> steps memoTyped
            let transfer = { entryOf 1 with IsTransfer = true; SplitLockReason = Some "Übertrag" }
            Expect.equal (Components.Ledger.View.payeeLockHint (memoOpen transfer) transfer) (Some payeeTransferReason) "Payee eines Übertrags"
            Expect.isNone (Components.Ledger.View.payeeHeldTitle (memoOpen transfer) transfer) "Payee-Zeile eines Übertrags"
            Expect.equal (Components.Ledger.View.splitActionLockHint (memoOpen transfer) transfer) (Some "Übertrag") "Aufteilen eines Übertrags"
            let reconciled = { splitOf 1 with Reconciled = true; SplitLockReason = Some "Abgeglichen" }
            Expect.equal (Components.Ledger.View.splitActionLockHint (memoOpen reconciled) reconciled) (Some "Abgeglichen") "Ändern, abgeglichen"
            Expect.isNone (Components.Ledger.View.categoryHeldTitle (memoOpen reconciled) reconciled) "Kategorie, abgeglichen"
            let deleted = { entryOf 1 with Removal = Some RemovedDeleted }
            // Erst nach dem Öffnen gelöscht: der Grund der Löschung steht vor dem der offenen Eingabe.
            let model = memoOpen (entryOf 1)
            Expect.equal (Components.Ledger.View.payeeLockHint model deleted) (payeeLockFor deleted) "Payee, gelöscht"
            Expect.equal (Components.Ledger.View.memoLockHint model deleted) (memoActionFor deleted).DisabledReason "Memo, gelöscht"
    ]
