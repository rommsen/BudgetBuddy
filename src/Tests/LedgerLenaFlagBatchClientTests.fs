module LedgerLenaFlagBatchClientTests

// ledger-y54gr: Lena fragen in der Auswahl-Leiste, Client-Seite (ADR 0053 Punkt 2, ADR 0056).
// Der Reducer und die reinen Bausteine laufen ohne Proxy: `Start...` setzt den Zustand, der
// Aufruf steckt hinter `Run...` (ADR 0020). Feliz-Elemente lassen sich unter .NET nicht
// inspizieren; die Verdrahtung der Leiste prüfen Quelltext-Zusicherungen.

open System
open Expecto
open Shared.Domain
open Types
open Components.Ledger.Types

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private entryOf (n: int) : LedgerEntryView =
    { Id = Guid.Parse $"0195f700-0000-7000-8000-{n:D12}"
      AccountId = Guid.Parse "0195e700-0000-7000-8000-000000000001"
      Date = DateTime.Today
      Amount = eur -10m
      Payee = Some $"Payee y54gr {n}"
      Memo = None
      CategoryName = None
      CategoryId = None
      CategoryGroupName = None
      Reconciled = false
      SplitCategoryGroupNames = Map.empty
      Splits = []
      Origin = MirroredFromYnab
      Removal = None
      NeedsReview = false
      Flag = NoFlag
      IsTransfer = false
      TransferAccountId = None
      ReviewMarkWriteBackFailure = None
      CategorizationWriteBackFailure = None
      FlagWriteBackFailure = None
      MemoWriteBackFailure = None
      AmountWriteBackFailure = None
      AmountLockReason = None
      PayeeWriteBackFailure = None
      LinkedToYnab = true
      AwaitsYnab = false
      PushToYnabFailure = None; SplitLocks = None; ExternalLinks = []
      PossibleDuplicate = None; CategoryFromOrderId = false; ReplacedCounterpartDate = None }

let private lenaEntry (n: int) = { entryOf n with Flag = AskLena }
let private idOf (n: int) = (entryOf n).Id

let private modelWith (rows: LedgerEntryView list) : Model =
    let model, _ = Components.Ledger.State.init ()
    { model with
        Entries = Success rows
        NextPage = 1
        TotalCount = List.length rows
        TotalAmount = eur (rows |> List.sumBy (fun e -> e.Amount.Amount))
        HasMoreEntries = false
        LenaFlagColor = Success (Some "purple")
        AskLenaCount = rows |> List.filter (fun e -> e.Flag = AskLena) |> List.length }

let private selecting (ids: int list) (model: Model) : Model =
    { model with Selection = Picked (ids |> List.map idOf |> Set.ofList); SelectionMode = true }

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

let private noFlagState : FlagState = { Color = None; Name = None }
let private lenaState : FlagState = { Color = Some "purple"; Name = Some "Lena" }
let private markedState : FlagState = { Color = Some "red"; Name = Some "Markiert" }

let private change (n: int) (previous: FlagState) (writeBack: FlagWriteBack) : FlagBatchChange =
    { EntryId = idOf n; Previous = previous; WriteBack = writeBack }

let private outcome (changes: FlagBatchChange list) : FlagBatchOutcome =
    { Changed = changes; UnchangedCount = 0; FailedCount = 0; HeldCount = 0 }

[<Tests>]
let reducerTests =
    testList "Lena fragen für die Auswahl: Reducer (ledger-y54gr)" [

        testCase "Start sperrt die Sammelaktionen und löst den Aufruf mit der Auswahl aus" <| fun () ->
            let model = modelWith [ entryOf 1; entryOf 2 ] |> selecting [ 1; 2 ]
            let model', msgs, _ = run (StartLenaBatch AssignLena) model
            Expect.equal model'.BatchRunning (Some LenaBatchRun) "gesperrt"
            match msgs with
            | [ RunLenaBatch (BatchPicked ids, AssignLena) ] ->
                Expect.equal (Set.ofList ids) (Set.ofList [ idOf 1; idOf 2 ]) "die gewählten Ids"
            | other -> failtest $"RunLenaBatch erwartet, war {other}"

        testCase "ohne Auswahl, ohne Farbe (Lena fragen) oder während eines Sammelaufrufs passiert nichts" <| fun () ->
            let base' = modelWith [ entryOf 1 ]
            let noop name model target =
                let model', msgs, _ = run (StartLenaBatch target) model
                Expect.isEmpty msgs $"{name}: kein Aufruf"
                Expect.equal model'.BatchRunning model.BatchRunning $"{name}: Sperre unverändert"
            noop "ohne Auswahl" base' AssignLena
            noop "ohne Farbe" ({ (selecting [ 1 ] base') with LenaFlagColor = Success None }) AssignLena
            noop "Geprüft läuft" ({ (selecting [ 1 ] base') with BatchRunning = Some ReviewMarkBatchRun }) AssignLena
            noop "Kategorie läuft" ({ (selecting [ 1 ] base') with BatchRunning = Some CategoryBatchRun }) WithdrawLena
            noop "Lena läuft" ({ (selecting [ 1 ] base') with BatchRunning = Some LenaBatchRun }) WithdrawLena

        testCase "Zurücknehmen braucht die Farbe nicht" <| fun () ->
            let model = { (modelWith [ lenaEntry 1 ] |> selecting [ 1 ]) with LenaFlagColor = Success None }
            let _, msgs, _ = run (StartLenaBatch WithdrawLena) model
            Expect.equal (List.length msgs) 1 "Aufruf geht hinaus"

        testCase "die anderen Sammelaktionen sind während des Lena-Aufrufs gesperrt" <| fun () ->
            let model = { (modelWith [ entryOf 1 ] |> selecting [ 1 ]) with BatchRunning = Some LenaBatchRun }
            let _, reviewMsgs, _ = run StartReviewMarkBatch model
            Expect.isEmpty reviewMsgs "Geprüft gesperrt"
            let _, categoryMsgs, _ = run (StartCategoryBatch None) model
            Expect.isEmpty categoryMsgs "Kategorie gesperrt"
            let picker, _, _ = run ToggleBatchCategoryPicker model
            Expect.isFalse picker.BatchCategoryPickerOpen "Picker bleibt zu"

        testCase "Ergebnis: geladene Zeilen tragen Lena, die Auswahl endet, der Zähler wächst, ein Toast mit Rückgängig" <| fun () ->
            let model = { (modelWith [ entryOf 1; entryOf 2; entryOf 3 ] |> selecting [ 1; 2 ]) with BatchRunning = Some LenaBatchRun }
            let result = outcome [ change 1 noFlagState FlagSent; change 2 markedState FlagSent ]
            let model', _, external = run (LenaBatchDone (AssignLena, Ok result)) model
            Expect.equal (rowOf 1 model').Flag AskLena "Zeile 1"
            Expect.equal (rowOf 2 model').Flag AskLena "Zeile 2"
            Expect.equal (rowOf 3 model').Flag NoFlag "unberührt"
            Expect.equal model'.AskLenaCount 2 "Zähler"
            Expect.equal model'.Selection NoSelection "Auswahl endet"
            Expect.isFalse model'.SelectionMode "Auswahl-Modus endet"
            Expect.isNone model'.BatchRunning "Sperre frei"
            match external with
            | PostFeedback { Tone = FeedbackOk; Action = text; Detail = None; Act = Some action } ->
                Expect.equal text "2 Buchungen an Lena gefragt" "Aktion"
                Expect.equal action (({ Label = "Rückgängig"; Kind = UndoFlagBatch result.Changed }): ToastAction) "Rückgängig mit den Vorzuständen"
            | other -> failtest $"Meldung mit Rückgängig erwartet, war {other}"

        testCase "Fehlschlag je Buchung: die Zeile trägt den Grund, der Toast ist eine Warnung" <| fun () ->
            let model = { (modelWith [ entryOf 1; entryOf 2 ] |> selecting [ 1; 2 ]) with BatchRunning = Some LenaBatchRun }
            let result = outcome [ change 1 noFlagState FlagSent; change 2 noFlagState (FlagSendFailed "Keine Verbindung") ]
            let model', _, external = run (LenaBatchDone (AssignLena, Ok result)) model
            Expect.equal (rowOf 1 model').FlagWriteBackFailure None "gesendet"
            Expect.equal (rowOf 2 model').FlagWriteBackFailure (Some "Keine Verbindung") "gescheitert"
            match external with
            | PostFeedback { Tone = FeedbackWarning; Detail = Some detail; Act = Some _ } ->
                Expect.equal detail "Flag nicht in YNAB: Keine Verbindung" "Hinweis mit Grund in der zweiten Zeile"
            | other -> failtest $"gelbe Meldung erwartet, war {other}"

        testCase "ohne Änderung: Info-Toast ohne Rückgängig, die Auswahl endet trotzdem" <| fun () ->
            let model = { (modelWith [ lenaEntry 1 ] |> selecting [ 1 ]) with BatchRunning = Some LenaBatchRun }
            let result : FlagBatchOutcome = { Changed = []; UnchangedCount = 1; FailedCount = 0; HeldCount = 0 }
            let model', _, external = run (LenaBatchDone (AssignLena, Ok result)) model
            Expect.equal model'.Selection NoSelection "Auswahl endet"
            match external with
            | PostFeedback note ->
                Expect.equal note { Tone = FeedbackInfo; Action = "Keine Buchung an Lena gefragt"; Detail = Some "1 ohne Änderung"; Act = None } "Meldung"
            | other -> failtest $"Info-Meldung erwartet, war {other}"

        testCase "Fehler des Aufrufs: Sperre frei, Auswahl bleibt, Fehler-Toast" <| fun () ->
            let model = { (modelWith [ entryOf 1 ] |> selecting [ 1 ]) with BatchRunning = Some LenaBatchRun }
            let model', _, external = run (LenaBatchDone (AssignLena, Error "kaputt")) model
            Expect.isNone model'.BatchRunning "Sperre frei"
            Expect.notEqual model'.Selection NoSelection "Auswahl bleibt"
            match external with
            | PostFeedback note -> Expect.equal note { Tone = FeedbackError; Action = "Flag nicht geändert"; Detail = Some "kaputt"; Act = None } "Meldung"
            | other -> failtest $"rote Meldung erwartet, war {other}"

        testCase "Zurücknehmen bei aktivem Chip: die Zeilen bleiben ausgegraut stehen, der Zähler sinkt" <| fun () ->
            let rows = [ lenaEntry 1; lenaEntry 2; lenaEntry 3 ]
            let model =
                { (modelWith rows |> selecting [ 1; 2 ]) with
                    BatchRunning = Some LenaBatchRun
                    Filters = { (modelWith rows).Filters with OnlyAskLena = true } }
            let result = outcome [ change 1 lenaState FlagSent; change 2 lenaState FlagSent ]
            let model', _, _ = run (LenaBatchDone (WithdrawLena, Ok result)) model
            Expect.equal (rowOf 1 model').Flag NoFlag "Flag weg"
            Expect.isTrue (model'.FilteredOut.Contains (idOf 1)) "Zeile 1 ausgegraut"
            Expect.isTrue (model'.FilteredOut.Contains (idOf 2)) "Zeile 2 ausgegraut"
            Expect.isFalse (model'.FilteredOut.Contains (idOf 3)) "Zeile 3 ist noch Treffer"
            Expect.equal (List.length (match model'.Entries with Success l -> l | _ -> [])) 3 "keine Zeile verschwindet"
            Expect.equal model'.AskLenaCount 1 "Zähler"
            Expect.equal model'.TotalCount 1 "Trefferzahl"

        testCase "Rückgängig stellt je Buchung den Vorzustand her, auch Markiert; der Chip nimmt sie wieder auf" <| fun () ->
            let rows = [ entryOf 1; entryOf 2 ]
            let model =
                { (modelWith rows |> selecting [ 1; 2 ]) with BatchRunning = Some LenaBatchRun }
            let result = outcome [ change 1 noFlagState FlagSent; change 2 markedState FlagSent ]
            let assigned, _, _ = run (LenaBatchDone (AssignLena, Ok result)) model
            let started, msgs, _ = run (StartUndoFlagBatch result.Changed) assigned
            Expect.equal started.BatchRunning (Some LenaBatchRun) "Rücknahme sperrt"
            let items =
                match msgs with
                | [ RunUndoFlagBatch items ] -> items
                | other -> failtest $"RunUndoFlagBatch erwartet, war {other}"
            Expect.equal (items |> List.map (fun i -> i.Previous)) [ noFlagState; markedState ] "Vorzustände"
            let restoredOutcome = outcome [ change 1 lenaState FlagSent; change 2 lenaState FlagSent ]
            let restored, _, external = run (FlagBatchRestored (items, Ok restoredOutcome)) started
            Expect.equal (rowOf 1 restored).Flag NoFlag "ohne Flag zurück"
            Expect.equal (rowOf 2 restored).Flag Marked "Markiert zurück"
            Expect.equal restored.AskLenaCount 0 "Zähler zurück"
            Expect.isNone restored.BatchRunning "Sperre frei"
            match external with
            | PostFeedback note ->
                Expect.equal note { Tone = FeedbackOk; Action = "Zurückgesetzt"; Detail = Some "Flag bei 2 Buchungen"; Act = None } "Meldung"
            | other -> failtest $"Meldung ohne Rückgängig erwartet, war {other}"

        testCase "Rückgängig bei aktivem Chip macht ausgegraute Zeilen wieder zum Treffer" <| fun () ->
            let rows = [ lenaEntry 1; lenaEntry 2 ]
            let baseModel = modelWith rows
            let model =
                { (baseModel |> selecting [ 1 ]) with
                    BatchRunning = Some LenaBatchRun
                    Filters = { baseModel.Filters with OnlyAskLena = true } }
            let withdrawn, _, _ =
                run (LenaBatchDone (WithdrawLena, Ok (outcome [ change 1 lenaState FlagSent ]))) model
            Expect.isTrue (withdrawn.FilteredOut.Contains (idOf 1)) "ausgegraut"
            let items : FlagRestoreItem list = [ { EntryId = idOf 1; Previous = lenaState } ]
            let restored, _, _ =
                run (FlagBatchRestored (items, Ok (outcome [ change 1 noFlagState FlagSent ]))) { withdrawn with BatchRunning = Some LenaBatchRun }
            Expect.equal (rowOf 1 restored).Flag AskLena "wieder Lena"
            Expect.isFalse (restored.FilteredOut.Contains (idOf 1)) "wieder Treffer"
            Expect.equal restored.TotalCount 2 "Trefferzahl zurück"

        testCase "Rückgängig lässt eine neue Auswahl stehen; ein Fehler gibt die Sperre frei" <| fun () ->
            let model = { (modelWith [ entryOf 1; entryOf 2 ] |> selecting [ 2 ]) with BatchRunning = Some LenaBatchRun }
            let items : FlagRestoreItem list = [ { EntryId = idOf 1; Previous = noFlagState } ]
            let restored, _, _ =
                run (FlagBatchRestored (items, Ok (outcome [ change 1 lenaState FlagSent ]))) model
            Expect.notEqual restored.Selection NoSelection "Auswahl bleibt"
            let failed, _, external = run (FlagBatchRestored (items, Error "kaputt")) model
            Expect.isNone failed.BatchRunning "Sperre frei"
            match external with
            | PostFeedback { Tone = FeedbackError; Action = "Rückgängig nicht möglich"; Detail = Some "kaputt" } -> ()
            | other -> failtest $"rote Meldung erwartet, war {other}"

        testCase "Der Toast-Knopf Rückgängig wird zur Nachricht des Kassenbuchs" <| fun () ->
            let changes = [ change 1 noFlagState FlagSent ]
            match State.toastActionMsg (UndoFlagBatch changes) with
            | State.LedgerMsg (StartUndoFlagBatch received) -> Expect.equal received changes "Vorzustände"
            | other -> failtestf "unerwartete Nachricht: %A" other
    ]

[<Tests>]
let textTests =
    testList "Lena fragen für die Auswahl: Texte und Leiste (ledger-y54gr)" [

        testCase "die Leiste zeigt die Aktionen mit der Zahl der Auswahl" <| fun () ->
            Expect.equal (selectionLenaLabel 12) "Lena fragen (12)" "Lena fragen"
            Expect.equal (selectionWithdrawLabel 1) "Rückfrage zurücknehmen (1)" "Zurücknehmen"

        testCase "ohne Farbe ist Lena fragen gesperrt mit Grund, mit Farbe nicht" <| fun () ->
            Expect.equal (selectionLenaDisabledReason (Success None)) (Some lenaColorMissingReason) "Grund"
            Expect.isNone (selectionLenaDisabledReason (Success (Some "purple"))) "frei"

        testCase "Meldung für Zurücknehmen: Zähler in der zweiten Zeile" <| fun () ->
            let result : FlagBatchOutcome = { Changed = [ change 1 lenaState FlagSent ]; UnchangedCount = 2; FailedCount = 1; HeldCount = 0 }
            let note = flagBatchFeedback WithdrawLena result
            Expect.equal note.Action "Rückfrage bei 1 Buchung zurückgenommen" "Aktion"
            Expect.equal note.Detail (Some "2 ohne Änderung, 1 nicht in YNAB") "Zähler"
            Expect.equal note.Tone FeedbackWarning "gelb"
            Expect.equal (flagBatchToastType result) ToastWarning "nicht in YNAB ist eine Warnung"
            Expect.equal (flagBatchToastType { result with FailedCount = 0 }) ToastSuccess "Erfolg"
            Expect.equal (flagBatchToastType ({ Changed = []; UnchangedCount = 3; FailedCount = 0; HeldCount = 0 }: FlagBatchOutcome)) ToastInfo "Info"

        testCase "mehrere Fehlschläge nennen den ersten Grund und die Zahl" <| fun () ->
            let result = outcome [ change 1 noFlagState (FlagSendFailed "weg"); change 2 noFlagState (FlagSendFailed "weg") ]
            Expect.equal (flagBatchFeedback AssignLena result).Detail (Some "Flag nicht in YNAB: weg (bei 2 Buchungen)") "zweite Zeile"
    ]
