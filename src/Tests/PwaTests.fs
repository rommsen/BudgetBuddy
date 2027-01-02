module Tests.PwaTests

// infrastructure-bnbdc (ADR 0057): die installierte PWA übernimmt einen neuen Deploy.
// Reine Entscheidungslogik (`Pwa.shouldCheck`, `Pwa.decide`), die Zustandsübergänge in
// `State.update` und der Schnappschuss `State.isInputActive`. Die Interop-Aufrufe
// (`Pwa.checkForUpdate`, `Pwa.applyUpdate`) laufen nur im Browser; hier zählt, dass `update`
// sie genau dann als Cmd auslöst, wenn die Tabelle es verlangt.

open System
open Expecto
open Types
open Components.Ledger.Types

let private minute = 60000L
let private t0 = 1_000_000_000L

// ============================================
// Modelle
// ============================================

let private baseModel () : State.Model =
    let settingsModel, _ = Components.Settings.State.init ()
    let rulesModel, _ = Components.Rules.State.init ()
    let ledgerModel, _ = Components.Ledger.State.init ()
    {
        CurrentPage = Ledger
        Feedback = None
        Pwa = Pwa.initialState
        Settings = settingsModel
        Fetch = Components.Fetch.Types.init
        Rules = rulesModel
        Ledger = ledgerModel
        Budget = Components.Budget.State.init ()
        Overview = Components.Overview.Types.init
        Reports = Components.Reports.Types.initAt (System.DateTime(2026, 12, 1))
        Wealth = Components.Reports.WealthTypes.initAt (System.DateTime(2026, 12, 1))
        Trend = Components.Reports.TrendTypes.initAt (System.DateTime(2026, 12, 1))
        Factsheets = Components.Factsheets.Types.initAt (System.DateTime(2026, 12, 1)); SettingsReturn = Types.Page.Overview; Linking = State.noLinking; BudgetFace = BudgetFace.init
    }

let private withLedger (f: Components.Ledger.Types.Model -> Components.Ledger.Types.Model) (m: State.Model) =
    { m with Ledger = f m.Ledger }

let private waiting (m: State.Model) = { m with Pwa = { m.Pwa with UpdateWaiting = true } }

/// Ein offenes Formular "Neue Buchung" mit geladener Vorbelegung und vorbelegtem Konto, sonst leer
/// (ledger-ea70s: der Schutz vor dem Neuladen kam von Quick Add hierher).
let private blankCapture : Components.Ledger.Capture.CaptureState =
    let today = DateTime(2026, 10, 24)
    { Components.Ledger.Capture.opening with
        Defaults =
            Success
                { Today = today
                  ImportAccountId = None
                  LastUsedAccountId = None
                  QuickAddAccountId = None
                  Recent = [] }
        Form = { Components.Ledger.Capture.emptyForm today with AccountId = Some (Guid.Parse "0195e900-0000-7000-8000-000000000001") } }

let private withCapture (change: Components.Ledger.Capture.CaptureState -> Components.Ledger.Capture.CaptureState) (m: State.Model) =
    { m with Ledger = { m.Ledger with Capture = Some (change blankCapture) } }

let private anEntry : Shared.Domain.LedgerEntryView = {
    UserName = None
    Id = Guid.Parse "0195f900-0000-7000-8000-000000000001"
    AccountId = Guid.Parse "0195e900-0000-7000-8000-000000000001"
    Date = DateTime(2026, 10, 1)
    Amount = { Amount = -10m; Currency = "EUR" }
    Payee = Some "Payee 1"
    Memo = None
    CategoryName = None
    CategoryId = None
    CategoryGroupName = None
    Splits = []
    Origin = Shared.Domain.MirroredFromYnab
    Removal = None
    NeedsReview = true
    OpenQuestion = None; Flag = Shared.Domain.NoFlag
    IsTransfer = false
    TransferAccountId = None
    Reconciled = false
    SplitCategoryGroupNames = Map.empty
    AmountLockReason = None
    SplitLockReason = None
    ExternalLinks = []
    PossibleDuplicate = None; CategoryFromOrderId = false; ReplacedCounterpartDate = None
}

let private noticeToasts (m: State.Model) =
    m.Feedback |> Option.toList |> List.filter FeedbackSlot.isUpdateNotice

// ============================================
// Tests
// ============================================

[<Tests>]
let shouldCheckTests =
    testList "Pwa.shouldCheck" [
        testCase "ohne letzte Prüfung ist eine Prüfung fällig" <| fun () ->
            Expect.isTrue (Pwa.shouldCheck None t0) "None ergibt true"
        testCase "4 Minuten 59 Sekunden nach der letzten Prüfung noch nicht" <| fun () ->
            Expect.isFalse (Pwa.shouldCheck (Some t0) (t0 + 4L * minute + 59000L)) "innerhalb der Drosselung"
        testCase "genau 5 Minuten nach der letzten Prüfung ist sie fällig" <| fun () ->
            Expect.isTrue (Pwa.shouldCheck (Some t0) (t0 + 5L * minute)) "Grenze zählt als fällig"
        testCase "eine rückwärts springende Uhr löst keine Prüfung aus" <| fun () ->
            Expect.isFalse (Pwa.shouldCheck (Some t0) (t0 - 10L * minute)) "now < last ergibt false"
    ]

[<Tests>]
let decideTests =
    let state w r n : Pwa.PwaState = { LastCheckMs = None; UpdateWaiting = w; Reloading = r; NoticeShown = n }
    testList "Pwa.decide" [
        testCase "ohne wartenden Worker immer Nothing" <| fun () ->
            for busy in [ false; true ] do
                for r in [ false; true ] do
                    for n in [ false; true ] do
                        Expect.equal (Pwa.decide (state false r n) busy) Pwa.Nothing "kein Worker, nichts zu tun"
        testCase "Worker wartet, keine Eingabe: sofort neu laden" <| fun () ->
            Expect.equal (Pwa.decide (state true false false) false) Pwa.ReloadNow "ReloadNow"
        testCase "Worker wartet, Eingabe läuft: Hinweis zeigen" <| fun () ->
            Expect.equal (Pwa.decide (state true false false) true) Pwa.ShowNotice "ShowNotice"
        testCase "Hinweis steht schon und Eingabe läuft: kein zweiter Hinweis" <| fun () ->
            Expect.equal (Pwa.decide (state true false true) true) Pwa.Nothing "Nothing"
        testCase "Hinweis steht, Eingabe ist vorbei: beim nächsten Zurückholen wird neu geladen" <| fun () ->
            Expect.equal (Pwa.decide (state true false true) false) Pwa.ReloadNow "ReloadNow"
        testCase "Neuladen läuft: nie ein zweiter Reload, nie ein Hinweis" <| fun () ->
            for busy in [ false; true ] do
                for n in [ false; true ] do
                    Expect.equal (Pwa.decide (state true true n) busy) Pwa.Nothing "keine Schleife"
    ]

[<Tests>]
let updateTests =
    testList "State.update (PWA)" [
        testCase "PwaForegrounded innerhalb der Drosselung löst keinen Cmd aus und lässt LastCheckMs stehen" <| fun () ->
            let model = { baseModel () with Pwa = { Pwa.initialState with LastCheckMs = Some t0 } }
            let after, cmd = State.update (State.PwaForegrounded (t0 + 4L * minute)) model
            Expect.equal after.Pwa.LastCheckMs (Some t0) "LastCheckMs bleibt"
            Expect.isEmpty cmd "keine Prüfung"
        testCase "PwaForegrounded außerhalb der Drosselung setzt LastCheckMs und löst genau eine Prüfung aus" <| fun () ->
            let model = { baseModel () with Pwa = { Pwa.initialState with LastCheckMs = Some t0 } }
            let now = t0 + 5L * minute
            let after, cmd = State.update (State.PwaForegrounded now) model
            Expect.equal after.Pwa.LastCheckMs (Some now) "LastCheckMs neu"
            Expect.equal (List.length cmd) 1 "genau eine Prüfung"
            Expect.isFalse after.Pwa.Reloading "ohne wartenden Worker kein Neuladen"
        testCase "PwaForegrounded mit wartendem Worker und ruhigem Modell lädt neu, auch innerhalb der Drosselung" <| fun () ->
            let model = { waiting (baseModel ()) with Pwa = { Pwa.initialState with UpdateWaiting = true; LastCheckMs = Some t0 } }
            let after, cmd = State.update (State.PwaForegrounded (t0 + minute)) model
            Expect.isTrue after.Pwa.Reloading "Reloading"
            Expect.equal (List.length cmd) 1 "applyUpdate"
        testCase "PwaUpdateWaiting im Ruhezustand setzt Reloading und löst applyUpdate aus" <| fun () ->
            let after, cmd = State.update State.PwaUpdateWaiting (baseModel ())
            Expect.isTrue after.Pwa.UpdateWaiting "UpdateWaiting"
            Expect.isTrue after.Pwa.Reloading "Reloading"
            Expect.equal (List.length cmd) 1 "genau ein Cmd"
            Expect.isNone after.Feedback "kein Hinweis"
        testCase "PwaUpdateWaiting mit offenem Detail zeigt den Hinweis und lädt nicht" <| fun () ->
            let model = baseModel () |> withLedger (fun l -> { l with DetailFor = Some anEntry })
            let after, cmd = State.update State.PwaUpdateWaiting model
            Expect.isFalse after.Pwa.Reloading "Reloading bleibt false"
            Expect.isTrue after.Pwa.NoticeShown "NoticeShown"
            Expect.equal (List.length (noticeToasts after)) 1 "ein Hinweis-Toast"
            Expect.isEmpty cmd "kein Cmd, vor allem kein Auto-Dismiss nach 5 s"
        // ledger-ea70s: der Schutz von Quick Add gilt jetzt für "Neue Buchung".
        testCase "PwaUpdateWaiting mit eingetipptem Betrag in Neue Buchung zeigt den Hinweis und lädt nicht" <| fun () ->
            let model = baseModel () |> withCapture (fun c -> { c with Form = { c.Form with AmountText = "4,50" } })
            let after, _ = State.update State.PwaUpdateWaiting model
            Expect.isFalse after.Pwa.Reloading "Reloading bleibt false"
            Expect.equal (List.length (noticeToasts after)) 1 "ein Hinweis-Toast"
            Expect.equal (after.Ledger.Capture |> Option.map (fun c -> c.Form.AmountText)) (Some "4,50") "Betrag bleibt"
        testCase "ein zweites PwaUpdateWaiting fügt keinen zweiten Hinweis hinzu" <| fun () ->
            let model = baseModel () |> withLedger (fun l -> { l with DetailFor = Some anEntry })
            let once, _ = State.update State.PwaUpdateWaiting model
            let twice, cmd = State.update State.PwaUpdateWaiting once
            Expect.equal (List.length (noticeToasts twice)) 1 "weiterhin ein Hinweis"
            Expect.isEmpty cmd "kein Cmd"
        testCase "Der Hinweis lässt sich schließen; danach kann er wieder erscheinen" <| fun () ->
            let model = baseModel () |> withLedger (fun l -> { l with DetailFor = Some anEntry })
            let shown, _ = State.update State.PwaUpdateWaiting model
            let toast = List.head (noticeToasts shown)
            let closing, _ = State.update (State.StartDismissToast toast.Id) shown
            Expect.isTrue (closing.Feedback |> Option.exists (fun t -> t.Id = toast.Id && t.ToastExiting)) "Toast geht ab"
            Expect.isFalse closing.Pwa.NoticeShown "NoticeShown wieder false"
            let removed, _ = State.update (State.ToastExited toast.Id) closing
            Expect.isNone removed.Feedback "Hinweis verlässt den Platz"
            let again, _ = State.update State.PwaUpdateWaiting removed
            Expect.equal (List.length (noticeToasts again)) 1 "neuer Hinweis bei laufender Eingabe"
        testCase "Der Hinweis-Toast hat keinen Auto-Dismiss: nach PwaUpdateWaiting ist kein Zeitgeber geplant" <| fun () ->
            // Ein normaler Toast liefert einen Cmd (StartDismissToast nach 5 s), der Hinweis nicht.
            let normal, normalCmd = State.update (State.ShowToast ("x", ToastInfo)) (baseModel ())
            Expect.equal (List.length normalCmd) 1 "normaler Toast plant den Abgang"
            Expect.isSome normal.Feedback "eine Meldung"
            let busy = baseModel () |> withLedger (fun l -> { l with SortSheetOpen = true })
            let _, noticeCmd = State.update State.PwaUpdateWaiting busy
            Expect.isEmpty noticeCmd "der Hinweis plant keinen Abgang"
        testCase "Ein Klick auf 'Neu laden' setzt Reloading und löst applyUpdate aus" <| fun () ->
            let model = baseModel () |> withLedger (fun l -> { l with DetailFor = Some anEntry })
            let shown, _ = State.update State.PwaUpdateWaiting model
            let toast = List.head (noticeToasts shown)
            Expect.equal (State.toastActionMsg ReloadForUpdate) State.PwaApplyUpdate "Übersetzung"
            let clicked, _ = State.update (State.FeedbackActClicked toast.Id) shown
            Expect.isFalse clicked.Pwa.NoticeShown "Hinweis geschlossen"
            let applied, cmd = State.update State.PwaApplyUpdate clicked
            Expect.isTrue applied.Pwa.Reloading "Reloading"
            Expect.equal (List.length cmd) 1 "applyUpdate"
        testCase "PwaApplyUpdate bei laufendem Neuladen löst keinen zweiten Reload aus" <| fun () ->
            let model = { baseModel () with Pwa = { Pwa.initialState with Reloading = true } }
            let _, cmd = State.update State.PwaApplyUpdate model
            Expect.isEmpty cmd "kein zweiter Reload"
        // ledger-awf5b: über das echte Root-`update` übernommen, hielt „12,50“ das Neuladen zurück.
        testCase "PwaUpdateWaiting nach übernommenem Betragsfilter mit Komma lädt neu" <| fun () ->
            let typed, _ = State.update (State.LedgerMsg (SetAmountMinDraft "12,50")) (baseModel ())
            let version = typed.Ledger.AmountVersion
            let committed, _ = State.update (State.LedgerMsg (CommitAmountFilter (Some 12.5m, None, version))) typed
            Expect.equal committed.Ledger.Filters.AmountMin (Some 12.5m) "Filter übernommen"
            let after, cmd = State.update State.PwaUpdateWaiting committed
            Expect.isTrue after.Pwa.Reloading "Reloading"
            Expect.equal (List.length cmd) 1 "applyUpdate"
            Expect.isEmpty (noticeToasts after) "kein Hinweis-Toast"
        testCase "Erste Installation: ohne PwaUpdateWaiting bleibt UpdateWaiting false" <| fun () ->
            // Beim ersten Installieren feuert onNeedRefresh nicht (Kommentar in Pwa.fs); ein
            // Vordergrund-Ereignis allein setzt UpdateWaiting nie.
            let after, _ = State.update (State.PwaForegrounded t0) (baseModel ())
            Expect.isFalse after.Pwa.UpdateWaiting "UpdateWaiting bleibt false"
    ]

[<Tests>]
let inputActiveTests =
    let active name (change: State.Model -> State.Model) =
        testCase $"isInputActive ist true bei: {name}" <| fun () ->
            Expect.isTrue (State.isInputActive (change (baseModel ()))) name
    let session status : Shared.Domain.SyncSession =
        { Id = Shared.Domain.SyncSessionId (Guid.NewGuid())
          StartedAt = DateTime(2026, 10, 24)
          CompletedAt = None
          Status = status
          Trigger = Shared.Domain.Manual
          Counts = Shared.Domain.emptyFetchCounts
          Banks = [] }
    testList "State.isInputActive" [
        active "Zuweisungen in der Schlange der Budget-Seite" (fun m ->
            let write : Components.Budget.Types.AssignWrite =
                { CategoryId = Guid.NewGuid()
                  Month = "2026-11-01"
                  Assigned = { Amount = 1m; Currency = "EUR" }
                  State = Components.Budget.Types.WriteWaiting }
            { m with Budget = { m.Budget with AssignQueue = [ write ] } })
        // factsheets-grmc9 (ADR 0057 Punkt 3): Das Formular eines Steckbriefs zählte nicht als Eingabe, ein Neuladen beim
        // Zurückkehren in die App nahm halb ausgefüllte Felder und ein laufendes Speichern mit.
        let factsheetForm (status: Components.Factsheets.Types.FormStatus) (provider: string) (m: State.Model) =
            let form = Components.Factsheets.Types.newForm (Guid.NewGuid()) (Some (Guid.NewGuid()))
            { m with Factsheets = { m.Factsheets with Panel = Components.Factsheets.Types.Form { form with Provider = provider; Status = status } } }
        active "ein geändertes Steckbrief-Formular" (factsheetForm Components.Factsheets.Types.Editing "Beispiel AG")
        active "ein Steckbrief-Formular, das speichert" (factsheetForm Components.Factsheets.Types.Saving "")
        active "ein Steckbrief-Formular, das löscht" (factsheetForm Components.Factsheets.Types.Deleting "")
        testCase "ein unverändertes Steckbrief-Formular ist keine Eingabe" <| fun () ->
            Expect.isFalse (State.isInputActive (factsheetForm Components.Factsheets.Types.Editing "" (baseModel ()))) "offen, unverändert"
        testCase "frisch initialisiertes Modell: keine Eingabe" <| fun () ->
            Expect.isFalse (State.isInputActive (baseModel ())) "ruhig"
        testCase "nur geladene Daten: keine Eingabe" <| fun () ->
            let model =
                baseModel ()
                |> withLedger (fun l -> { l with Entries = Success [ anEntry ]; TotalCount = 1 })
            Expect.isFalse (State.isInputActive model) "Daten zählen nicht"
        testCase "ein Entwurf, der dem Filter entspricht, ist keine Eingabe" <| fun () ->
            let model =
                baseModel ()
                |> withLedger (fun l ->
                    { l with
                        Filters = { l.Filters with Search = Some "Miete"; AmountMin = Some 12.5m }
                        SearchDraft = "Miete"
                        AmountMinDraft = formatAmountDraft 12.5m })
            Expect.isFalse (State.isInputActive model) "Entwurf = Filter"
        active "Kassenbuch: DetailFor" (withLedger (fun l -> { l with DetailFor = Some anEntry }))
        active "Kassenbuch: OpenPopover" (withLedger (fun l -> { l with OpenPopover = Some CategoryChip }))
        active "Kassenbuch: SortSheetOpen" (withLedger (fun l -> { l with SortSheetOpen = true }))
        active "Kassenbuch: SelectionMode" (withLedger (fun l -> { l with SelectionMode = true }))
        active "Kassenbuch: nicht leere Selection" (withLedger (fun l -> { l with Selection = Picked (Set.singleton anEntry.Id) }))
        active "Kassenbuch: SearchDraft weicht ab" (withLedger (fun l -> { l with SearchDraft = "Mie" }))
        active "Kassenbuch: FilterSheetOpen" (withLedger (fun l -> { l with FilterSheetOpen = true }))
        active "Kassenbuch: AmountMinDraft weicht ab" (withLedger (fun l -> { l with AmountMinDraft = "5" }))
        active "Kassenbuch: AmountMaxDraft weicht ab" (withLedger (fun l -> { l with AmountMaxDraft = "9" }))
        // ledger-awf5b: ein übernommener Betragsfilter mit Komma galt als laufende Eingabe, weil der Entwurf
        // als Text gegen `formatAmountDraft` (immer mit Punkt) verglichen wurde.
        testCase "ein übernommener Betragsfilter mit Komma ist keine Eingabe" <| fun () ->
            let withDrafts minDraft maxDraft =
                baseModel ()
                |> withLedger (fun l ->
                    { l with
                        Filters = { l.Filters with AmountMin = Some 12.5m; AmountMax = Some 12.5m }
                        AmountMinDraft = minDraft
                        AmountMaxDraft = maxDraft })
            Expect.isFalse (State.isInputActive (withDrafts "12,50" "12.5")) "AmountMinDraft 12,50"
            Expect.isFalse (State.isInputActive (withDrafts "12.5" "12,50")) "AmountMaxDraft 12,50"
            Expect.isFalse (State.isInputActive (withDrafts "12,5" "12,5")) "12,5 gegen 12.5"
            Expect.isFalse (State.isInputActive (withDrafts " 12,50 " " 12,50 ")) "mit Leerzeichen"
        active "Kassenbuch: AmountMinDraft 5 bei Filter 12,5" (withLedger (fun l ->
            { l with Filters = { l.Filters with AmountMin = Some 12.5m }; AmountMinDraft = "5" }))
        active "Kassenbuch: AmountMaxDraft 5 bei Filter 12,5" (withLedger (fun l ->
            { l with Filters = { l.Filters with AmountMax = Some 12.5m }; AmountMaxDraft = "5" }))
        active "Kassenbuch: AmountMinDraft unlesbar bei gesetzter Grenze" (withLedger (fun l ->
            { l with Filters = { l.Filters with AmountMin = Some 12.5m }; AmountMinDraft = "abc" }))
        active "Kassenbuch: AmountMaxDraft unlesbar bei gesetzter Grenze" (withLedger (fun l ->
            { l with Filters = { l.Filters with AmountMax = Some 12.5m }; AmountMaxDraft = "abc" }))
        testCase "leere Betragsentwürfe ohne Grenze sind keine Eingabe" <| fun () ->
            let model =
                baseModel ()
                |> withLedger (fun l ->
                    { l with
                        Filters = { l.Filters with AmountMin = None; AmountMax = None }
                        AmountMinDraft = "  "
                        AmountMaxDraft = "" })
            Expect.isFalse (State.isInputActive model) "leer gegen keine Grenze"
        // ledger-r8h19, ledger-sjbvc: je Fall des laufenden Sammellaufs ein Eintrag.
        active "Kassenbuch: Sammellauf Geprüft" (withLedger (fun l -> { l with BatchRunning = Some ReviewMarkBatchRun }))
        active "Kassenbuch: Sammellauf Kategorie" (withLedger (fun l -> { l with BatchRunning = Some CategoryBatchRun }))
        active "Kassenbuch: Sammellauf Rückfrage" (withLedger (fun l -> { l with BatchRunning = Some QuestionBatchRun }))
        active "Einstellungen: EditingSection" (fun m ->
            { m with Settings = { m.Settings with EditingSection = Some Components.Settings.Types.ComdirectSection } })
        // banking-import-nqgt0: ein Neuladen verwürfe die getippte TAN oder die Antwort auf sie; die Bank nimmt sie kein zweites
        // Mal.
        active "Einstellungen: getippte TAN für Consors" (fun m -> { m with Settings = { m.Settings with ConsorsTanInput = "1" } })
        active "Einstellungen: ein Aufruf der Karte Consors läuft" (fun m ->
            { m with Settings = { m.Settings with ConsorsCall = Some Components.Settings.Types.ConsorsSendingTan } })
        active "Einstellungen: offene Depotwahl der Karte Consors" (fun m -> { m with Settings = { m.Settings with ConsorsPick = Some [] } })
        // Neue Buchung (ledger-ea70s): eine angefangene Eingabe schützt vor dem Neuladen wie vorher Quick Add.
        active "Neue Buchung: Betrag ausgefüllt" (withCapture (fun c -> { c with Form = { c.Form with AmountText = "4,50" } }))
        active "Neue Buchung: Payee ausgefüllt" (withCapture (fun c -> { c with Form = { c.Form with Payee = "Bäcker" } }))
        active "Neue Buchung: Memo ausgefüllt" (withCapture (fun c -> { c with Form = { c.Form with Memo = "x" } }))
        active "Neue Buchung: Ziel selbst gewählt" (withCapture (fun c ->
            { c with Form = { c.Form with Target = Some (Shared.Domain.BookOnCategory (Shared.Domain.YnabCategoryId (Guid.NewGuid()))); TargetChosen = true } }))
        active "Neue Buchung: Buchung anlegen läuft" (withCapture (fun c -> { c with Saving = true }))
        testCase "Neue Buchung: ein offenes Formular mit nur der Vorbelegung ist keine Eingabe" <| fun () ->
            Expect.isFalse (State.isInputActive (withCapture id (baseModel ()))) "vorbelegt, sonst leer"
        testCase "Neue Buchung: ein Betrag nur aus Leerzeichen ist keine Eingabe" <| fun () ->
            let model = withCapture (fun c -> { c with Form = { c.Form with AmountText = "  " } }) (baseModel ())
            Expect.isFalse (State.isInputActive model) "leer"
        active "Abrufen: das Sheet ist offen" (fun m -> { m with Fetch = { m.Fetch with IsOpen = true } })
        active "Regeln: EditingRule" (fun m ->
            let rule : Shared.Domain.Rule =
                { Id = Shared.Domain.RuleId (Guid.NewGuid())
                  Name = "Amazon"
                  Pattern = "amazon"
                  PatternType = Shared.Domain.Contains
                  TargetField = Shared.Domain.Combined
                  CategoryId = Shared.Domain.YnabCategoryId (Guid.NewGuid())
                  CategoryName = "Shopping"
                  PayeeOverride = None
                  Amount = None
                  Enabled = true
                  CreatedAt = DateTime.UtcNow
                  UpdatedAt = DateTime.UtcNow }
            { m with Rules = { m.Rules with Panel = Some { Editor = Components.Rules.Types.Editing rule; Draft = Components.Rules.Types.RuleDraft.fromRule rule; Save = Components.Rules.Types.NotSaving; Test = Components.Rules.Types.NothingToTest; Entry = None; EntryCheck = Components.Rules.Types.NoEntryCheck; PickerOpen = false; Conflicts = []; Reversed = []; Origin = Components.Rules.Types.FromRulesPage } } })
        testCase "Abrufen: ein geschlossenes Sheet nach beendetem Abruf ist keine Eingabe" <| fun () ->
            let m = baseModel ()
            let m' = { m with Fetch = { m.Fetch with Session = Success (Some (session Shared.Domain.Completed)) } }
            Expect.isFalse (State.isInputActive m') "Completed"
        // Je Phase bei geschlossenem Sheet: hält sie einen Abruf, den ein Neuladen verlöre (Push-TAN, Ergebnis)?
        // Review zu banking-import-bf3v9: nach der Frist des Nachlesens („Der Abruf läuft noch.“) pollt das Sheet nicht
        // mehr und hält weder Push-TAN noch Ergebnis. Die Phase `FetchStillRunning` galt trotzdem als laufender Abruf
        // und hielt bei geschlossenem Sheet bis zum nächsten Öffnen den Hinweis „Neue Version“ zurück.
        // Review zu banking-import-gjm4f: ein geschlossenes Sheet, das den Satz zur verschwundenen Sitzung zurückhält
        // (`FetchGoneUnseen`), ist keine Eingabe.
        let recovering : Components.Fetch.Types.StartRecovery =
            { Cause = Components.Fetch.Types.RunningSession; ReadsLeft = 1; ReadPlanned = false; Before = None }
        let phases =
            [ Components.Fetch.Types.FetchIdle, false
              Components.Fetch.Types.FetchOrdered, true
              Components.Fetch.Types.FetchStarting None, true
              Components.Fetch.Types.FetchConfirmingTan, true
              Components.Fetch.Types.FetchRecovering recovering, true
              Components.Fetch.Types.FetchStillRunning, false
              Components.Fetch.Types.FetchGoneUnseen, false
              // banking-import-nqgt0: der Lauf ist zu Ende, das Sheet liest noch die Banken seiner Sitzung.
              Components.Fetch.Types.FetchReadingBanks ("weg", None), true ]
        let caseName (phase: Components.Fetch.Types.FetchPhase) =
            (Microsoft.FSharp.Reflection.FSharpValue.GetUnionFields(phase, typeof<Components.Fetch.Types.FetchPhase>) |> fst).Name
        testCase "Abrufen: die Tabelle der Phasen kennt jede Phase" <| fun () ->
            let all =
                Microsoft.FSharp.Reflection.FSharpType.GetUnionCases typeof<Components.Fetch.Types.FetchPhase>
                |> Array.map (fun case -> case.Name) |> Set.ofArray
            Expect.equal (phases |> List.map (fst >> caseName) |> Set.ofList) all "jede Phase steht in der Tabelle"
        for phase, expected in phases do
            let verdict = if expected then "eine Eingabe" else "keine Eingabe"
            testCase $"Abrufen: ein geschlossenes Sheet in {caseName phase} ist {verdict}" <| fun () ->
                let m = baseModel ()
                let m' = { m with Fetch = { m.Fetch with Phase = phase } }
                Expect.equal (State.isInputActive m') expected "Sheet zu"
    ]

// ============================================
// Tipp auf eine Nachricht (ledger-fkbqw)
// ============================================

[<Tests>]
let tapTests =
    testList "Tipp auf eine Nachricht bei offener App" [
        let messagesOf cmd =
            let messages = ResizeArray<State.Msg> ()
            cmd |> List.iter (fun effect -> effect messages.Add)
            List.ofSeq messages
        let modelOn page = { baseModel () with CurrentPage = page }
        let tapped model = State.update (State.NotificationTapped "#/fragen") model

        testCase "führt über die normale Navigation zu „Fragen an dich“" <| fun () ->
            let model = modelOn Types.Page.Ledger
            let next, cmd = tapped model
            Expect.equal (messagesOf cmd) [ State.NavigateTo Types.Page.Questions ] "wie ein Tipp in BB"
            Expect.equal next.CurrentPage Types.Page.Ledger "die Seite wechselt erst mit der Adresse"

        // banking-import-r9tfx
        testCase "die Bankmeldung führt zur Übersicht mit „Abrufen“" <| fun () ->
            let _, cmd = State.update (State.NotificationTapped Server.Notifications.bankLossTarget) (modelOn Types.Page.Ledger)
            Expect.equal (messagesOf cmd) [ State.NavigateTo Types.Page.Overview ] "Übersicht"

        // Bug (Review zu ledger-fkbqw): mit einer Karte galt immer „Eingabe läuft“, und der Tipp tat nichts.
        testCase "steht die Seite schon da, holt BB die neuen Fragen dazu, auch mitten in einer Eingabe" <| fun () ->
            let model = modelOn Types.Page.Questions
            let editing = { model with Settings = { model.Settings with EditingSection = Some Components.Settings.Types.ComdirectSection } }
            Expect.isTrue (State.isInputActive editing) "eine Eingabe läuft"
            for model in [ model; editing ] do
                let next, cmd = tapped model
                Expect.equal (messagesOf cmd) [ State.LedgerMsg Components.Ledger.Types.NewQuestionsNeeded ] "nur nachladen"
                Expect.equal next.CurrentPage Types.Page.Questions "Seite bleibt"

        // Bug (Bestandsreview 2026-12-24, ledger-qbt3r): der Tipp wechselte sofort die Seite, das schloss das Detail und
        // verwarf den Entwurf in Memo, Betrag, Payee oder Aufteilung ohne Meldung.
        testCase "mit offener Eingabe bleibt die Seite, eine neutrale Meldung mit „Ansehen“ wechselt und verwirft den Entwurf" <| fun () ->
            let entry = QuestionFixture.questionEntry 1
            let inputs : (string * (Components.Ledger.Types.Model -> Components.Ledger.Types.Model)) list =
                [ "Memo", fun m -> { m with MemoEdit = Some { MemoEntryId = entry.Id; MemoDraft = "Entwurf" } }
                  "Betrag", fun m -> { m with AmountEdit = Some (amountEditFor entry) }
                  "Payee", fun m -> { m with PayeeEdit = Some { PayeeEntryId = entry.Id; PayeeFieldError = None } }
                  "Aufteilung", fun m -> { m with SplitEditor = Some (Components.Ledger.SplitEditor.startState entry) } ]
            let bank = Server.Notifications.bankLossTarget
            let taps =
                [ Types.Page.Ledger, "#/fragen", Types.Page.Questions
                  Types.Page.LedgerEntry entry.Id, "#/fragen", Types.Page.Questions
                  Types.Page.Review, "#/fragen", Types.Page.Questions
                  Types.Page.Ledger, bank, Types.Page.Overview
                  Types.Page.Review, bank, Types.Page.Overview
                  Types.Page.Questions, bank, Types.Page.Overview ]
            for input, openInput in inputs do
                for page, route, target in taps do
                    let name = $"{input}, {page} nach {route}"
                    let editing = modelOn page |> withLedger (fun m -> openInput { m with DetailFor = Some entry })
                    let stayed, cmd = State.update (State.NotificationTapped route) editing
                    Expect.isFalse (messagesOf cmd |> List.exists (function State.NavigateTo _ -> true | _ -> false)) $"{name}: kein Wechsel"
                    Expect.equal stayed.Ledger editing.Ledger $"{name}: der Entwurf bleibt"
                    let message = stayed.Feedback.Value
                    Expect.equal (message.Tone, message.Action, message.Detail) (FeedbackInfo, "Seite nicht gewechselt", Some "Eine Eingabe ist noch offen.") name
                    Expect.equal (message.Act |> Option.map (fun act -> act.Label)) (Some "Ansehen") $"{name}: Knopf"
                    let clicked, cmd = State.update (State.FeedbackActClicked message.Id) stayed
                    let left, cmd = messagesOf cmd |> List.exactlyOne |> fun msg -> State.update msg clicked
                    Expect.equal (messagesOf cmd) [ State.NavigateTo target ] $"{name}: „Ansehen“ wechselt"
                    let ledger = left.Ledger
                    Expect.isTrue
                        (ledger.MemoEdit.IsNone && ledger.AmountEdit.IsNone && ledger.PayeeEdit.IsNone && ledger.SplitEditor.IsNone)
                        $"{name}: der Entwurf ist verworfen"

        // Bug (Bestandsreview 2026-12-24, ledger-k479r): bei offenem Durchgehen tat „Jetzt durchgehen“ nichts, die neuen Buchungen
        // fehlten, und am Ende stand „Alles geprüft“.
        testCase "„Jetzt durchgehen“ lädt die Schlange neu, wenn das Durchgehen schon dasteht; mit offener Eingabe erst über „Neu laden“" <| fun () ->
            let opens model = State.fetchExternalCmd model Components.Fetch.Types.OpenReview |> messagesOf
            let reopened = State.LedgerMsg Components.Ledger.Types.ReviewOpened
            Expect.contains (opens (modelOn Types.Page.Review)) reopened "wie beim Betreten"
            Expect.isFalse (opens (modelOn Types.Page.Ledger) |> List.contains reopened) "von anderswo führt der Weg über die Seite"
            let entry = QuestionFixture.questionEntry 1
            let editing =
                modelOn Types.Page.Review
                |> withLedger (fun m -> { m with DetailFor = Some entry; MemoEdit = Some { MemoEntryId = entry.Id; MemoDraft = "Entwurf" } })
            let kept = opens editing |> List.exactlyOne |> fun msg -> State.update msg editing |> fst
            Expect.equal kept.Ledger editing.Ledger "Karte und Entwurf bleiben"
            let message = kept.Feedback.Value
            Expect.equal
                (message.Tone, message.Action, message.Detail)
                (FeedbackInfo, "Durchgehen nicht neu geladen", Some "Neu laden verwirft die offene Eingabe.")
                "Meldung"
            // ledger-nhaa2: „Ansehen“ führte nirgendwohin, der Knopf lädt die Schlange.
            Expect.equal (message.Act |> Option.map (fun act -> act.Label)) (Some "Neu laden") "Knopf"
            Expect.isTrue (FeedbackSlot.belongsInEntrySheet message) "auch im Sheet der Buchung"
            let clicked, cmd = State.update (State.FeedbackActClicked message.Id) kept
            let left, cmd = messagesOf cmd |> List.exactlyOne |> fun msg -> State.update msg clicked
            Expect.contains (messagesOf cmd) reopened "„Neu laden“ lädt die Schlange neu"
            Expect.isNone left.Ledger.MemoEdit "der Entwurf ist verworfen"

        testCase "endet die Eingabe, bleibt „Ansehen“ ohne den Grund, der nicht mehr stimmt" <| fun () ->
            let editing = modelOn Types.Page.Review |> withLedger (fun m -> { m with MemoEdit = Some { MemoEntryId = Guid.NewGuid (); MemoDraft = "Entwurf" } })
            let kept, _ = tapped editing
            Expect.equal (State.shownFeedback kept) kept.Feedback "mit Eingabe steht der Grund da"
            let ended = kept |> withLedger (fun m -> { m with MemoEdit = None })
            let shown = (State.shownFeedback ended).Value
            Expect.equal (shown.Action, shown.Detail, shown.Act) ("Seite nicht gewechselt", None, kept.Feedback.Value.Act) "ohne Eingabe"

        testCase "eine andere Meldung behält ihren Grund ohne offene Eingabe und gehört nicht ins Sheet der Buchung" <| fun () ->
            let failed = FeedbackSlot.message (Guid.NewGuid ()) FeedbackError "Nicht geprüft" (Some "Datenbankfehler")
            let model = { modelOn Types.Page.Review with Feedback = Some failed }
            Expect.equal (State.shownFeedback model) (Some failed) "Grund bleibt"
            Expect.isFalse (FeedbackSlot.belongsInEntrySheet failed) "nur in der Leiste"

        testCase "„Neue Buchung“, eine Eingabe auf einer verlassenen Seite und eine Nachricht zur gezeigten Seite melden nichts" <| fun () ->
            let memo m = { m with MemoEdit = Some { MemoEntryId = Guid.NewGuid (); MemoDraft = "Entwurf" } }
            let capture = modelOn Types.Page.Ledger |> withCapture (fun c -> { c with Form = { c.Form with AmountText = "5" } })
            for name, model in [ "Neue Buchung", capture; "verlassen", modelOn Types.Page.Budget |> withLedger memo ] do
                let next, cmd = tapped model
                Expect.equal (messagesOf cmd) [ State.NavigateTo Types.Page.Questions ] $"{name}: wechselt sofort"
                Expect.isNone next.Feedback $"{name}: keine Meldung"
            let next, cmd = tapped (modelOn Types.Page.Questions |> withLedger memo)
            Expect.equal (messagesOf cmd) [ State.LedgerMsg Components.Ledger.Types.NewQuestionsNeeded ] "Fragen an dich lädt nach"
            Expect.isNone next.Feedback "keine Meldung"
    ]
