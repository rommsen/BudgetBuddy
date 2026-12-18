module LedgerCategoryChangeClientTests

// ledger-sfab0: Kategorie ändern im Kassenbuch-Detail, Client-Seite (ADR 0055 und Nachtrag).
// Der Reducer und die reinen Bausteine der Ansicht laufen ohne Proxy: `Start...` setzt den
// Zustand, der Aufruf steckt hinter `Run...` (ADR 0020). Feliz-Elemente lassen sich unter .NET
// nicht inspizieren; die Verdrahtung der Ansicht prüfen Quelltext-Zusicherungen.

open System
open Expecto
open Shared.Domain
open Types
open Components.Ledger.Types
open Client.DesignSystem

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private catId (n: int) = YnabCategoryId (Guid.Parse $"0195c100-0000-7000-8000-{n:D12}")
let private catGuid (n: int) = Guid.Parse $"0195c100-0000-7000-8000-{n:D12}"

let private category (n: int) (group: string) (name: string) (available: decimal) : YnabCategory =
    { Id = catId n
      Name = name
      GroupName = group
      Available = Some (eur available)
      Hidden = false }

let private categories =
    [ category 1 "Alltag" "Lebensmittel" 100m
      category 2 "Alltag" "Haushalt" 50m
      category 3 "Wohnen" "Möbel" 200m ]

let private entryOf (n: int) : LedgerEntryView =
    { Id = Guid.Parse $"0195f500-0000-7000-8000-{n:D12}"
      AccountId = Guid.Parse "0195e500-0000-7000-8000-000000000001"
      Date = DateTime.Today
      Amount = eur -10m
      Payee = Some $"Payee {n}"
      Memo = None
      CategoryName = Some "Lebensmittel"
      CategoryId = Some (catGuid 1)
      CategoryGroupName = Some "Alltag"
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

let private idOf (n: int) = (entryOf n).Id

/// Ein Modell mit geladenen Zeilen und Kategorien, Detail offen auf Zeile 1.
let private modelWith (rows: LedgerEntryView list) : Model =
    let model, _ = Components.Ledger.State.init ()
    { model with
        Entries = Success rows
        NextPage = 1
        TotalCount = List.length rows
        TotalAmount = eur (rows |> List.sumBy (fun e -> e.Amount.Amount))
        HasMoreEntries = false
        Categories = Success categories
        CategoriesLoadedAt = Some DateTime.Now
        DetailFor = rows |> List.tryHead
        DetailForm = DetailPanel }

let private defaultModel () = modelWith [ entryOf 1; entryOf 2 ]

let private update = Components.Ledger.State.update

/// Führt nur reine Folgebefehle aus (`Cmd.ofMsg`) und sammelt ihre Nachrichten. Nicht für
/// Schritte mit Karte, deren Ablauf-Befehl wirklich schläft.
let private run (msg: Msg) (model: Model) : Model * Msg list * ExternalMsg =
    let model', cmd, external = update msg model
    let sent = ResizeArray<Msg>()
    for sub in cmd do
        sub sent.Add
    model', List.ofSeq sent, external

let private entriesOf (model: Model) =
    match model.Entries with
    | Success entries -> entries
    | _ -> failtest "Entries sollte geladen sein"

let private rowOf (n: int) (model: Model) = entriesOf model |> List.find (fun e -> e.Id = idOf n)

let private availableOf (n: int) (model: Model) : decimal =
    match model.Categories with
    | Success cs -> (cs |> List.find (fun c -> c.Id = catId n)).Available.Value.Amount
    | _ -> failtest "Kategorien sollten geladen sein"

let private changed (previous: CategoryChoice option) (writeBack: CategoryWriteBack) : CategoryChangeOutcome =
    { Previous = previous; Change = CategoryChanged; WriteBack = writeBack; PreviousTransferAccountId = None; LinkedCounterpartDate = None; OtherSideEntryId = None }

let private lebensmittel : CategoryChoice = { CategoryId = catId 1; CategoryName = "Lebensmittel" }

[<Tests>]
let openingTests =
    testList "Kategorie im Detail: Picker öffnen (ledger-sfab0)" [

        testCase "Pfeil-Klick öffnet den Picker für eine änderbare Buchung und lädt Kategorien und Vorschläge je einmal" <| fun () ->
            let model, sent, _ = run (OpenCategoryPicker (idOf 1)) (defaultModel ())
            Expect.equal model.CategoryPickerFor (Some (idOf 1)) "Picker offen"
            Expect.equal (sent |> List.filter ((=) EnsureCategoriesFresh) |> List.length) 1 "EnsureCategoriesFresh genau einmal"
            let loads = sent |> List.choose (function RunLoadCategorySuggestions (id, payee, current) -> Some (id, payee, current) | _ -> None)
            Expect.equal loads [ (idOf 1, "Payee 1", Some (catId 1)) ] "Vorschläge genau einmal, mit Payee und aktueller Kategorie"

        testCase "Ohne Payee gibt es keinen Vorschlags-Aufruf" <| fun () ->
            let rows = [ { entryOf 1 with Payee = None }; entryOf 2 ]
            let _, sent, _ = run (OpenCategoryPicker (idOf 1)) (modelWith rows)
            Expect.isEmpty (sent |> List.filter (function RunLoadCategorySuggestions _ -> true | _ -> false)) "kein Aufruf"

        testCase "Bei einer in YNAB gelöschten Buchung bleibt der Picker zu" <| fun () ->
            let rows = [ { entryOf 1 with Removal = Some RemovedInYnab }; entryOf 2 ]
            let model, sent, _ = run (OpenCategoryPicker (idOf 1)) (modelWith rows)
            Expect.isNone model.CategoryPickerFor "zu"
            Expect.isEmpty sent "kein Folgebefehl"

        // ledger-qvjvs: ein Übertrag zwischen Budget-Konten ist nicht mehr gesperrt. Der Picker
        // öffnet und lädt die Konten des Budgets für den Abschnitt "Übertrag auf Konto".
        testCase "Bei einem Übertrag ohne Kategorie öffnet der Picker und lädt die Konten, mit Kategorie ebenso" <| fun () ->
            let transfer = { entryOf 1 with IsTransfer = true; CategoryId = None; CategoryName = None; CategoryGroupName = None }
            let opened', sent, _ = run (OpenCategoryPicker (idOf 1)) (modelWith [ transfer; entryOf 2 ])
            Expect.equal opened'.CategoryPickerFor (Some (idOf 1)) "Übertrag ohne Kategorie öffnet den Picker"
            Expect.contains sent RunLoadTransferTargets "lädt die Konten"
            let tracking = { entryOf 1 with IsTransfer = true }
            let opened, _, _ = run (OpenCategoryPicker (idOf 1)) (modelWith [ tracking; entryOf 2 ])
            Expect.isSome opened.CategoryPickerFor "Übertrag mit Kategorie bleibt änderbar"

        testCase "Bei einer Split-Buchung bleibt der Picker zu" <| fun () ->
            let split =
                { entryOf 1 with
                    CategoryId = None
                    CategoryName = None
                    Splits = [ { Target = Uncategorized; Amount = eur -10m; Memo = None } ] }
            let model, _, _ = run (OpenCategoryPicker (idOf 1)) (modelWith [ split; entryOf 2 ])
            Expect.isNone model.CategoryPickerFor "zu"

        testCase "Für eine Buchung, die nicht im Detail steht, öffnet der Picker nicht" <| fun () ->
            let model, _, _ = run (OpenCategoryPicker (idOf 2)) (defaultModel ())
            Expect.isNone model.CategoryPickerFor "zu"

        testCase "Die Sperre nennt in jedem gesperrten Fall einen Hinweistext" <| fun () ->
            Expect.isNone (categoryLockHint (categoryLockFor (entryOf 1))) "änderbar: kein Text"
            let deleted = categoryLockHint (categoryLockFor { entryOf 1 with Removal = Some RemovedInYnab })
            let transfer = categoryLockHint (categoryLockFor { entryOf 1 with IsTransfer = true; CategoryId = None })
            let splitEntry = { entryOf 1 with Splits = [ { Target = Uncategorized; Amount = eur -1m; Memo = None } ] }
            Expect.isSome deleted "gelöscht"
            Expect.isNone transfer "Übertrag: änderbar, kein Hinweis (ledger-qvjvs)"
            // Seit ledger-pafkp öffnet der Pfeil bei einer Split-Buchung den Editor, der Hinweis "Split bearbeiten folgt" entfällt.
            Expect.isNone (categoryLockHint (categoryLockFor splitEntry)) "Split: der Pfeil wirkt, kein Hinweis"
            Expect.equal (categoryLockFor splitEntry) CategoryOpensSplitEditor "Split öffnet den Editor"

        testCase "Der Pfeil schaltet den Picker, bei gesperrter Buchung tut er nichts" <| fun () ->
            let model = defaultModel ()
            Expect.equal (Components.Ledger.View.categoryArrowMsg model (entryOf 1)) (Some (OpenCategoryPicker (idOf 1))) "öffnet"
            let open' = { model with CategoryPickerFor = Some (idOf 1) }
            Expect.equal (Components.Ledger.View.categoryArrowMsg open' (entryOf 1)) (Some CloseCategoryPicker) "schließt"
            Expect.isNone (Components.Ledger.View.categoryArrowMsg model { entryOf 1 with Removal = Some RemovedInYnab }) "gesperrt"

        testCase "Vorschläge: die Antwort gilt für den offenen Picker, ein Fehler lässt den Abschnitt weg" <| fun () ->
            let opened, _, _ = update (OpenCategoryPicker (idOf 1)) (defaultModel ())
            let loaded, _, _ = update (CategorySuggestionsLoaded (idOf 1, Ok [ catId 2; catId 3 ])) opened
            Expect.equal loaded.CategorySuggestions [ catId 2; catId 3 ] "Vorschläge gesetzt"
            let failed, _, _ = update (CategorySuggestionsLoaded (idOf 1, Error "kaputt")) loaded
            Expect.isEmpty failed.CategorySuggestions "Fehler: Abschnitt fehlt"
            let empty, _, _ = update (CategorySuggestionsLoaded (idOf 1, Ok [])) loaded
            Expect.isEmpty empty.CategorySuggestions "leere Antwort: Abschnitt fehlt"
            let stale, _, _ = update (CategorySuggestionsLoaded (idOf 2, Ok [ catId 2 ])) opened
            Expect.isEmpty stale.CategorySuggestions "Antwort für eine andere Buchung gilt nicht"
            let closed, _, _ = update CloseCategoryPicker loaded
            let late, _, _ = update (CategorySuggestionsLoaded (idOf 1, Ok [ catId 2 ])) closed
            Expect.isEmpty late.CategorySuggestions "Antwort nach dem Schließen gilt nicht"

        testCase "Die Fußzeile kommt aus availableAgeLabel und fehlt ohne Abruf" <| fun () ->
            let now = DateTime(2026, 10, 24, 12, 0, 0)
            let model = defaultModel ()
            Expect.isNone (Components.Ledger.View.categoryStandLabel { model with CategoriesLoadedAt = None } now) "kein Stand, keine Zeile"
            let label =
                Components.Ledger.View.categoryStandLabel { model with CategoriesLoadedAt = Some (now.AddMinutes -3.0) } now
            Expect.equal label (Some (availableAgeLabel (now.AddMinutes -3.0) now)) "aus availableAgeLabel"
            Expect.equal label (Some "Stand vor 3 Min") "Beschriftung"
    ]

[<Tests>]
let changeTests =
    testList "Kategorie im Detail: ändern, Karte, Toast (ledger-sfab0)" [

        testCase "Auswahl im Picker setzt die Zeile auf Sendet und ruft setEntryCategory genau einmal" <| fun () ->
            let opened, _, _ = update (OpenCategoryPicker (idOf 1)) (defaultModel ())
            let model, sent, _ = run (StartSetEntryCategory (idOf 1, Some (catId 3))) opened
            Expect.equal (model.CategoryRows |> Map.tryFind (idOf 1)) (Some CategorySending) "sendet"
            Expect.isNone model.CategoryPickerFor "Picker zu"
            Expect.equal sent [ RunSetEntryCategory (idOf 1, Some (catId 3)) ] "genau ein Aufruf"
            // ledger-r8h19: ersetzt den Teilstring-Test der Verdrahtung in LedgerRecentCategoriesTests.
            Expect.equal (List.tryHead model.RecentCategories) (Some (catGuid 3)) "rückt an die Spitze von Zuletzt verwendet"
            // Ein zweiter Klick während des Aufrufs tut nichts.
            let again, sentAgain, _ = run (StartSetEntryCategory (idOf 1, Some (catId 2))) model
            Expect.equal again model "unverändert"
            Expect.isEmpty sentAgain "kein zweiter Aufruf"

        testCase "CategoryChanged setzt Kategorie in Liste und Detail, schreibt Available fort und zeigt die Karte" <| fun () ->
            let model, _, external =
                update (EntryCategorySet (idOf 1, Some (catId 3), Ok (changed (Some lebensmittel) CategorySent))) (defaultModel ())
            let row = rowOf 1 model
            Expect.equal row.CategoryId (Some (catGuid 3)) "Liste: Id"
            Expect.equal row.CategoryName (Some "Möbel") "Liste: Name"
            Expect.equal row.CategoryGroupName (Some "Wohnen") "Liste: Gruppe"
            Expect.equal (model.DetailFor |> Option.map (fun d -> d.CategoryId)) (Some (Some (catGuid 3))) "Detail trägt dieselbe Kategorie"
            Expect.equal (availableOf 1 model) 110m "alte Kategorie bekommt den Betrag zurück (Ausgabe -10)"
            Expect.equal (availableOf 3 model) 190m "neue Kategorie verliert den Betrag"
            Expect.isNone model.CategoryPickerFor "Picker zu"
            Expect.isFalse (model.CategoryRows |> Map.containsKey (idOf 1)) "Zeilenzustand zurückgesetzt"
            match model.CategoryCard with
            | Some card ->
                Expect.equal card.EntryId (idOf 1) "Karte gehört zur Buchung"
                Expect.equal
                    (card.Lines |> List.map (fun l -> l.Label))
                    [ "Alltag: Lebensmittel"; "Wohnen: Möbel" ]
                    "zwei Zeilen, alte zuerst"
                Expect.isTrue (card.Lines |> List.forall (fun l -> l.OldText.IsSome && l.NewText.IsSome)) "alt und neu je Zeile"
            | None -> failtest "die Karte sollte stehen"
            // ledger-p5y9s: im offenen Detail kein Toast, die Bestätigung steht unter „Kategorie“.
            Expect.equal external NoOp "kein Toast"
            match model.DetailNote with
            | Some note ->
                Expect.equal (note.EntryId, note.Field, note.Tone, note.Text) (idOf 1, AtCategory, FeedbackOk, "Geändert") "✓ Geändert unter Kategorie"
                Expect.equal note.Undo (Some (UndoCategory (idOf 1, Some lebensmittel))) "Rücknahme kennt den alten Stand"
                Expect.isTrue note.Flashing "das Feld leuchtet"
                Expect.equal (note.BarAction, note.BarDetail) ("Kategorie geändert", Some "Payee 1") "Leiste nach dem Schließen"
            | None -> failtest "Bestätigung am Feld erwartet"

        testCase "CategoryUnchanged erzeugt weder Karte noch Toast und lässt Available stehen" <| fun () ->
            let outcome = { Previous = Some lebensmittel; Change = CategoryUnchanged; WriteBack = CategoryNotSent; PreviousTransferAccountId = None; LinkedCounterpartDate = None; OtherSideEntryId = None }
            let model, _, external = update (EntryCategorySet (idOf 1, Some (catId 1), Ok outcome)) (defaultModel ())
            Expect.isNone model.CategoryCard "keine Karte"
            Expect.equal external NoOp "kein Toast"
            Expect.equal (availableOf 1 model) 100m "Available unverändert"
            Expect.isFalse (model.CategoryRows |> Map.containsKey (idOf 1)) "Zeilenzustand zurückgesetzt"

        testCase "Ohne Kategorie: am Feld steht „Entfernt“, die Leiste nach dem Schließen sagt „Kategorie entfernt“" <| fun () ->
            let model, _, external = update (EntryCategorySet (idOf 1, None, Ok (changed (Some lebensmittel) CategorySent))) (defaultModel ())
            let row = rowOf 1 model
            Expect.isNone row.CategoryId "ohne Kategorie"
            Expect.isNone row.CategoryName "ohne Namen"
            Expect.equal external NoOp "kein Toast"
            match model.DetailNote with
            | Some note ->
                Expect.equal (note.Text, note.BarAction) ("Entfernt", "Kategorie entfernt") "Text"
                Expect.equal note.Undo (Some (UndoCategory (idOf 1, Some lebensmittel))) "Rücknahme"
            | None -> failtest "Bestätigung am Feld erwartet"
            Expect.equal (availableOf 1 model) 110m "die alte Kategorie bekommt den Betrag zurück"

        testCase "Die Karte zeigt nur die Zeilen mit Zahlen für Buchungen des laufenden Monats" <| fun () ->
            let old = { entryOf 1 with Date = DateTime.Today.AddMonths -2 }
            let model, _, _ =
                update (EntryCategorySet (idOf 1, Some (catId 3), Ok (changed (Some lebensmittel) CategorySent))) (modelWith [ old; entryOf 2 ])
            Expect.equal (availableOf 1 model) 100m "ältere Buchung schreibt Available nicht fort"
            match model.CategoryCard with
            | Some card ->
                Expect.isTrue (card.Lines |> List.forall (fun l -> l.OldText.IsNone && l.NewText.IsNone)) "nur die Namen"
            | None -> failtest "die Karte zeigt die Namen"

        // infrastructure-t5m2b, Iteration 2: der Zeitgeber selbst lief bisher in keinem Test ab.
        testCase "Der Zeitgeber der Karte meldet nach ihrer Dauer den Ablauf mit ihrer Version" <| fun () ->
            let model, cmd, _ =
                Components.Ledger.State.update (EntryCategorySet (idOf 1, Some (catId 3), Ok (changed (Some lebensmittel) CategorySent))) (defaultModel ())
            // Das offene Detail lädt daneben sofort seine Historie neu (ledger-nc708) und fragt nach dem Regel-Angebot
            // (ledger-hg5m5); gemessen wird der Zeitgeber.
            // (ledger-hg5m5) und beendet das Leuchten des Felds (ledger-p5y9s); gemessen wird der Zeitgeber der Karte.
            let reload = function LoadHistory _ | RunCheckRuleOffer _ | DetailNoteFlashEnded _ -> true | _ -> false
            Tests.CmdTiming.expectAfterIgnoring reload categoryCardDurationMs (CategoryCardExpired model.CategoryCard.Value.Version) cmd

        testCase "Die Karte läuft ab, aber nur die mit ihrer Version" <| fun () ->
            let model, _, _ =
                update (EntryCategorySet (idOf 1, Some (catId 3), Ok (changed (Some lebensmittel) CategorySent))) (defaultModel ())
            let version = model.CategoryCard.Value.Version
            let other, _, _ = update (CategoryCardExpired (version + 1)) model
            Expect.isSome other.CategoryCard "eine andere Version schließt nicht"
            let expired, _, _ = update (CategoryCardExpired version) model
            Expect.isNone expired.CategoryCard "Ablauf schließt"
            Expect.equal categoryCardDurationMs 6000 "sechs Sekunden"

        testCase "Die Karte endet mit dem Detail, beim Wechsel der Buchung und bei der nächsten Änderung" <| fun () ->
            let model, _, _ =
                update (EntryCategorySet (idOf 1, Some (catId 3), Ok (changed (Some lebensmittel) CategorySent))) (defaultModel ())
            let closed, _, _ = update CloseDetail model
            Expect.isNone closed.CategoryCard "Detail zu"
            let switched, _, _ = update (OpenDetail (entryOf 2)) model
            Expect.isNone switched.CategoryCard "andere Buchung im Detail"
            let esc, _, _ = update EscapePressed model
            Expect.isNone esc.CategoryCard "Esc schließt das Detail und mit ihm die Karte"
            let next, _, _ = update (StartSetEntryCategory (idOf 1, Some (catId 2))) model
            Expect.isNone next.CategoryCard "nächste Änderung"

        testCase "Schlägt der Versand nach YNAB fehl, bleibt die Kategorie, die Zeile trägt den Grund und das Feld warnt gelb" <| fun () ->
            let model, _, external =
                update (EntryCategorySet (idOf 1, Some (catId 3), Ok (changed (Some lebensmittel) (CategorySendFailed "HTTP 500")))) (defaultModel ())
            let row = rowOf 1 model
            Expect.equal row.CategoryId (Some (catGuid 3)) "Kategorie bleibt in BB"
            Expect.equal row.CategorizationWriteBackFailure (Some "HTTP 500") "Fehlschlag an der Zeile"
            Expect.equal external NoOp "kein Toast"
            match model.DetailNote with
            | Some note ->
                Expect.equal (note.Tone, note.Text) (FeedbackWarning, "Geändert, nicht in YNAB: HTTP 500") "gelb am Feld"
                Expect.equal note.Undo (Some (UndoCategory (idOf 1, Some lebensmittel))) "mit Rückgängig"
            | None -> failtest "Warnung am Feld erwartet"
            match categoryHintFor false None row with
            | Some hint ->
                Expect.equal hint.Title "Kategorie nicht in YNAB" "Titel"
                Expect.equal hint.Reason "HTTP 500" "Grund"
                Expect.equal hint.RetryLabel (Some "Erneut senden") "Knopf"
            | None -> failtest "Hinweis erwartet"

        testCase "Ein Befehlsfehler lässt die Kategorie stehen und steht rot unter dem Feld, ohne Toast" <| fun () ->
            let model, _, external = update (EntryCategorySet (idOf 1, Some (catId 3), Error "nicht erreichbar")) (defaultModel ())
            Expect.equal (rowOf 1 model).CategoryId (Some (catGuid 1)) "unverändert"
            Expect.equal external NoOp "kein Toast, keine Leiste"
            match model.DetailNote with
            | Some note ->
                Expect.equal (note.Field, note.Tone, note.Text) (AtCategory, FeedbackError, "Nicht geändert: nicht erreichbar") "rot unter Kategorie"
                Expect.isNone note.Undo "ohne Rückgängig"
                Expect.isFalse note.Flashing "ein Fehler leuchtet nicht"
            | None -> failtest "Fehler am Feld erwartet"
            // Kein zweites Rot in der Hinweisleiste darüber.
            Expect.isFalse (model.CategoryRows |> Map.containsKey (idOf 1)) "kein Befehlsfehler an der Zeile"

        testCase "Ein Befehlsfehler bei geschlossenem Detail geht in die Leiste und bleibt an der Zeile" <| fun () ->
            let closed = { defaultModel () with DetailFor = None }
            let model, _, external = update (EntryCategorySet (idOf 1, Some (catId 3), Error "nicht erreichbar")) closed
            Expect.equal (model.CategoryRows |> Map.tryFind (idOf 1)) (Some (CategoryCommandFailed "nicht erreichbar")) "Befehlsfehler"
            Expect.equal external (PostFeedback (failedFeedback "Kategorie nicht geändert" "nicht erreichbar")) "rot in der Leiste"
            Expect.isNone model.DetailNote "kein Feld"
    ]

[<Tests>]
let undoTests =
    testList "Kategorie im Detail: Rückgängig und Erneut senden (ledger-sfab0)" [

        testCase "toastActionMsg übersetzt UndoCategory in StartUndoCategory mit dem alten Stand" <| fun () ->
            match State.toastActionMsg (UndoCategory (idOf 1, Some lebensmittel)) with
            | State.LedgerMsg (StartUndoCategory (id, previous)) ->
                Expect.equal id (idOf 1) "Buchung"
                Expect.equal previous (Some lebensmittel) "alter Stand"
            | other -> failtestf "unerwartete Nachricht: %A" other
            match State.toastActionMsg (UndoCategory (idOf 1, None)) with
            | State.LedgerMsg (StartUndoCategory (_, None)) -> ()
            | other -> failtestf "unerwartete Nachricht: %A" other

        testCase "Rückgängig ruft denselben Schreibweg mit der alten Kategorie auf" <| fun () ->
            let model, sent, _ = run (StartUndoCategory (idOf 1, Some lebensmittel)) (defaultModel ())
            Expect.equal (model.CategoryRows |> Map.tryFind (idOf 1)) (Some CategorySending) "sendet"
            Expect.equal sent [ RunUndoCategory (idOf 1, Some lebensmittel) ] "ein Aufruf"
            // Dass der Aufruf die alte Kategorie sendet, prüft `[flow:kategorie-aendern]`
            // (scripts/ledger-category-change.test.mjs, "Rückgängig sendet die alte Kategorie").

        testCase "Nach der Änderung und Rücknahme trägt die Zeile wieder die alte Kategorie, Available ist zurück, ohne Karte und ohne Aktion" <| fun () ->
            let afterChange, _, _ =
                update (EntryCategorySet (idOf 1, Some (catId 3), Ok (changed (Some lebensmittel) CategorySent))) (defaultModel ())
            let restoring, _, _ = update (StartUndoCategory (idOf 1, Some lebensmittel)) afterChange
            Expect.isSome restoring.CategoryCard "vor der Rücknahme steht die Karte noch"
            let outcome = changed (Some { CategoryId = catId 3; CategoryName = "Möbel" }) CategorySent
            let model, _, external = update (EntryCategoryRestored (idOf 1, Some lebensmittel, Ok outcome)) restoring
            let row = rowOf 1 model
            Expect.equal row.CategoryId (Some (catGuid 1)) "alte Kategorie"
            Expect.equal row.CategoryName (Some "Lebensmittel") "alter Name"
            Expect.equal (availableOf 1 model) 100m "Available vertauscht zurück"
            Expect.equal (availableOf 3 model) 200m "Available vertauscht zurück"
            Expect.isNone model.CategoryCard "keine neue Karte, die alte mit den überholten Zahlen endet"
            // ledger-p5y9s: der alte Wert steht im Feld, die Bestätigung ist weg, kein Rücknahme-Toast.
            Expect.isSome restoring.DetailNote "während der Rücknahme steht die Bestätigung noch"
            Expect.isNone model.DetailNote "Bestätigung weg"
            Expect.equal external NoOp "kein Rücknahme-Toast"

        testCase "Rücknahme auf ohne Kategorie setzt die Zeile auf keine Kategorie" <| fun () ->
            let afterChange, _, _ =
                update (EntryCategorySet (idOf 1, Some (catId 3), Ok (changed None CategorySent))) { defaultModel () with Categories = Success categories }
            let outcome = changed (Some { CategoryId = catId 3; CategoryName = "Möbel" }) CategorySent
            let model, _, external = update (EntryCategoryRestored (idOf 1, None, Ok outcome)) afterChange
            Expect.isNone (rowOf 1 model).CategoryId "ohne Kategorie"
            Expect.equal external NoOp "kein Rücknahme-Toast im offenen Detail"
            let closed, _, closedExternal = update (EntryCategoryRestored (idOf 1, None, Ok outcome)) { afterChange with DetailFor = None }
            Expect.isNone closed.DetailNote "kein Feld"
            Expect.equal closedExternal (ShowToast ("Kategorie zurückgesetzt: ohne Kategorie", ToastSuccess)) "Detail zu: Leiste wie bisher"

        testCase "Erneut senden ruft retryCategorizationWriteBack und räumt den Fehlschlag bei CategorySent" <| fun () ->
            let failing = { entryOf 1 with CategorizationWriteBackFailure = Some "HTTP 500" }
            let started, sent, _ = run (StartRetryCategorization (idOf 1)) (modelWith [ failing; entryOf 2 ])
            Expect.equal (started.CategoryRows |> Map.tryFind (idOf 1)) (Some CategorySending) "sendet"
            Expect.equal sent [ RunRetryCategorization (idOf 1) ] "ein Aufruf"
            let sentOk, _, external = update (CategorizationRetried (idOf 1, Ok CategorySent)) started
            Expect.isNone (rowOf 1 sentOk).CategorizationWriteBackFailure "Fehlschlag weg"
            Expect.isFalse (sentOk.CategoryRows |> Map.containsKey (idOf 1)) "Zeilenzustand weg"
            Expect.equal external NoOp "kein Toast"
            let again, _, warn = update (CategorizationRetried (idOf 1, Ok (CategorySendFailed "noch immer"))) started
            Expect.equal (rowOf 1 again).CategorizationWriteBackFailure (Some "noch immer") "neuer Grund"
            // ledger-p5y9s (Zeile 2707): die Hinweisleiste im offenen Detail zeigt den neuen Grund, keine Meldung.
            Expect.equal warn NoOp "im offenen Detail keine Meldung"
            let _, _, closedWarn = update (CategorizationRetried (idOf 1, Ok (CategorySendFailed "noch immer"))) { started with DetailFor = None }
            match closedWarn with
            | ShowToast (_, ToastWarning) -> ()
            | other -> failtestf "Warnung erwartet: %A" other
            let broken, _, _ = update (CategorizationRetried (idOf 1, Error "Netz")) started
            Expect.equal (broken.CategoryRows |> Map.tryFind (idOf 1)) (Some (CategoryCommandFailed "Netz")) "Befehlsfehler"
            Expect.equal (rowOf 1 broken).CategorizationWriteBackFailure (Some "HTTP 500") "offener Fehlschlag bleibt"

        testCase "Die Hinweisleiste nennt Grund und Knopf, auch nach dem Neuladen ohne Zeilenzustand, und der Knopf sendet erneut" <| fun () ->
            let failing = { entryOf 1 with CategorizationWriteBackFailure = Some "HTTP 500" }
            let notice = Components.Ledger.View.detailNoticeWithCategory false None None NotAsked failing
            match notice with
            | Some (Components.Ledger.View.CategoryNotice hint) ->
                Expect.equal hint.Reason "HTTP 500" "Grund"
                Expect.equal hint.RetryLabel (Some "Erneut senden") "Knopf"
                Expect.equal
                    (Components.Ledger.View.detailNoticeActionMsg failing.Id (Components.Ledger.View.CategoryNotice hint))
                    (Some (StartRetryCategorization failing.Id))
                    "Knopf ruft den Neuversand"
            | other -> failtestf "Hinweis erwartet: %A" other
            Expect.isNone (Components.Ledger.View.detailNoticeWithCategory false None None NotAsked (entryOf 1)) "ohne Fehlschlag keine Leiste"
            // Der Prüfvermerk-Hinweis behält den Vorrang (höchstens eine Leiste).
            let both = { failing with ReviewMarkWriteBackFailure = Some "Prüfvermerk" }
            match Components.Ledger.View.detailNoticeWithCategory false None None NotAsked both with
            | Some (Components.Ledger.View.ReviewMarkNotice _) -> ()
            | other -> failtestf "Vorrang des Prüfvermerks: %A" other
    ]

let private filteredModel (filters: Filters) (rows: LedgerEntryView list) : Model =
    { modelWith rows with Filters = filters }

[<Tests>]
let listTests =
    testList "Kategorie im Detail: Zeile bleibt stehen (ledger-sfab0, ADR 0055 Nachtrag)" [

        testCase "Filter-Nichttreffer: Zeile bleibt, wird ausgegraut, Versatz und Zähler gehen mit, kein OrderStale" <| fun () ->
            let model0 = filteredModel { noFilters with CategoryIds = Set.singleton (catGuid 1) } [ entryOf 1; entryOf 2 ]
            let model, _, _ = update (EntryCategorySet (idOf 1, Some (catId 3), Ok (changed (Some lebensmittel) CategorySent))) model0
            Expect.hasLength (entriesOf model) 2 "beide Zeilen bleiben gerendert"
            Expect.isTrue (model.FilteredOut.Contains (idOf 1)) "Merkmal: passt nicht mehr zum Filter"
            Expect.equal model.LocallyRemoved 1 "Versatz steigt"
            Expect.equal model.TotalCount 1 "Treffer sinkt"
            Expect.equal model.TotalAmount.Amount -10m "Summe ohne die Zeile"
            Expect.isFalse model.OrderStale "Datumsortierung: nicht veraltet"
            let query = Components.Ledger.State.buildPageQuery model None 1
            Expect.equal query.LocallyRemoved 1 "die nächste Seitenanfrage nutzt den erhöhten Versatz"
            Expect.equal filteredOutNote "passt nicht mehr zum Filter" "Vermerk"

        testCase "Rücknahme macht die Zeile wieder zum Treffer: Merkmal, Versatz und Zähler kehren zurück" <| fun () ->
            let model0 = filteredModel { noFilters with CategoryIds = Set.singleton (catGuid 1) } [ entryOf 1; entryOf 2 ]
            let out, _, _ = update (EntryCategorySet (idOf 1, Some (catId 3), Ok (changed (Some lebensmittel) CategorySent))) model0
            let outcome = changed (Some { CategoryId = catId 3; CategoryName = "Möbel" }) CategorySent
            let model, _, _ = update (EntryCategoryRestored (idOf 1, Some lebensmittel, Ok outcome)) out
            Expect.isFalse (model.FilteredOut.Contains (idOf 1)) "Merkmal weg"
            Expect.equal model.LocallyRemoved 0 "Versatz zurück"
            Expect.equal model.TotalCount 2 "Treffer zurück"
            Expect.equal model.TotalAmount.Amount -20m "Summe zurück"

        testCase "Chip Ohne Kategorie: eine Zeile mit neuer Kategorie fällt heraus" <| fun () ->
            let blank = { entryOf 1 with CategoryId = None; CategoryName = None; CategoryGroupName = None }
            let model0 = filteredModel { noFilters with WithoutCategory = true } [ blank; entryOf 2 ]
            let model, _, _ = update (EntryCategorySet (idOf 1, Some (catId 2), Ok (changed None CategorySent))) model0
            Expect.isTrue (model.FilteredOut.Contains (idOf 1)) "passt nicht mehr"
            Expect.equal model.LocallyRemoved 1 "Versatz"

        testCase "Ohne Filterwirkung ändert sich an der Liste nichts" <| fun () ->
            let model, _, _ =
                update (EntryCategorySet (idOf 1, Some (catId 3), Ok (changed (Some lebensmittel) CategorySent))) (defaultModel ())
            Expect.isEmpty model.FilteredOut "nichts ausgegraut"
            Expect.equal model.LocallyRemoved 0 "Versatz unverändert"
            Expect.equal model.TotalCount 2 "Zähler unverändert"
            Expect.isFalse model.OrderStale "nicht veraltet"

        testCase "Der Filter-Treffer-Test trifft Kategorie-Auswahl und Chip nach Oder" <| fun () ->
            let withCat = entryOf 1
            let without = { entryOf 1 with CategoryId = None }
            let both = { noFilters with CategoryIds = Set.singleton (catGuid 1); WithoutCategory = true }
            Expect.isTrue (rowMatchesFilters both withCat) "Kategorie trifft"
            Expect.isTrue (rowMatchesFilters both without) "Chip trifft"
            Expect.isFalse (rowMatchesFilters both { entryOf 1 with CategoryId = Some (catGuid 3) }) "keins von beiden"
            Expect.isTrue (rowMatchesFilters noFilters withCat) "ohne Kategorie-Filter passt jede Zeile"
            Expect.isFalse
                (rowMatchesFilters { noFilters with WithoutCategory = true } { without with IsTransfer = true })
                "ein Übertrag ist nicht ohne Kategorie"

        // Bug aus dem Review zu ledger-d9z3n: `rowMatchesFilters` kannte Suche, Betrag und Richtung nicht. Eine Zeile,
        // die nach einer Bearbeitung nicht mehr zur Suche oder zum Betragsfilter passte, blieb hell stehen.
        testCase "Der Filter-Treffer-Test sucht wie der Server Teiltext in Payee, Memo und Kategoriename" <| fun () ->
            let search text = { noFilters with Search = Some text }
            let entry = { entryOf 1 with Payee = Some "REWE Markt"; Memo = Some "Wocheneinkauf"; CategoryName = Some "Möbel" }
            Expect.isTrue (rowMatchesFilters (search "rewe") entry) "Payee, ohne Groß- und Kleinschreibung"
            Expect.isTrue (rowMatchesFilters (search "einkauf") entry) "Memo"
            Expect.isTrue (rowMatchesFilters (search "MÖB") entry) "Kategoriename, auch mit Umlaut"
            Expect.isFalse (rowMatchesFilters (search "aldi") entry) "nirgends enthalten"
            Expect.isFalse
                (rowMatchesFilters (search "rewe") { entry with Payee = Some "Aldi" })
                "nach geändertem Payee kein Treffer mehr"
            let split =
                { entryOf 2 with
                    Payee = Some "Bauhaus"
                    CategoryName = None
                    CategoryId = None
                    Splits =
                        [ { Target = ToCategory (catId 2, "Haushalt"); Amount = eur -4m; Memo = None }
                          { Target = ToCategory (catId 3, "Garten"); Amount = eur -6m; Memo = None } ] }
            Expect.isTrue (rowMatchesFilters (search "garten") split) "Kategoriename einer Split-Zeile"

        testCase "Der Filter-Treffer-Test prüft die Höhe ohne Vorzeichen und die Richtung" <| fun () ->
            let between = { noFilters with AmountMin = Some 5m; AmountMax = Some 50m }
            let outflow = { entryOf 1 with Amount = eur -12m }
            let inflow = { entryOf 1 with Amount = eur 12m }
            Expect.isTrue (rowMatchesFilters between outflow) "Ausgabe über 12 € liegt zwischen 5 und 50"
            Expect.isTrue (rowMatchesFilters between inflow) "Einnahme über 12 € ebenso"
            Expect.isFalse (rowMatchesFilters between { outflow with Amount = eur -60m }) "nach geändertem Betrag zu hoch"
            Expect.isFalse (rowMatchesFilters { noFilters with AmountMin = Some 20m } outflow) "unter dem Mindestbetrag"
            Expect.isTrue (rowMatchesFilters { noFilters with AmountMax = Some 12m } outflow) "die Grenze zählt mit"
            Expect.isTrue (rowMatchesFilters { noFilters with AmountDirection = OnlyOutflows } outflow) "Ausgabe bei Ausgaben"
            Expect.isFalse (rowMatchesFilters { noFilters with AmountDirection = OnlyOutflows } inflow) "Einnahme bei Ausgaben"
            Expect.isTrue (rowMatchesFilters { noFilters with AmountDirection = OnlyInflows } inflow) "Einnahme bei Einnahmen"
            Expect.isFalse
                (rowMatchesFilters { noFilters with AmountDirection = OnlyInflows } { inflow with Amount = eur 0m })
                "0 € ist keine Einnahme"

        testCase "Der Filter-Treffer-Test verknüpft Suche, Betrag und Kategorie mit Und" <| fun () ->
            let filters = { noFilters with Search = Some "payee"; AmountMax = Some 50m; CategoryIds = Set.singleton (catGuid 1) }
            Expect.isTrue (rowMatchesFilters filters (entryOf 1)) "alles passt"
            Expect.isFalse (rowMatchesFilters filters { entryOf 1 with CategoryId = Some (catGuid 3) }) "Kategorie passt nicht"
            Expect.isFalse (rowMatchesFilters filters { entryOf 1 with Amount = eur -80m }) "Betrag passt nicht"

        testCase "OrderStale: bei Sortierung nach Kategorie gesetzt, mit Neuladen der Zähler, auch bei Filter-Nichttreffer" <| fun () ->
            let model0 =
                { modelWith [ entryOf 1; entryOf 2 ] with
                    Sort = { Field = SortByCategory; Direction = SortAsc }
                    Categories = NotAsked
                    SelectedFilter = Some AllAccounts }
            let model, sent, _ =
                run (EntryCategorySet (idOf 1, Some (catId 3), Ok (changed (Some lebensmittel) CategorySent))) model0
            Expect.isTrue model.OrderStale "veraltet"
            Expect.contains sent RunRefreshTotals "Treffer und Summe werden neu geladen"
            let withFilter =
                { model0 with Filters = { noFilters with CategoryIds = Set.singleton (catGuid 1) } }
            let both, _, _ = update (EntryCategorySet (idOf 1, Some (catId 3), Ok (changed (Some lebensmittel) CategorySent))) withFilter
            Expect.isTrue both.OrderStale "auch wenn die Zeile zugleich aus dem Filter fällt"
            Expect.isTrue (both.FilteredOut.Contains (idOf 1)) "und ausgegraut"

        testCase "OrderStale: bei Sortierung nach Datum nicht, die Rücknahme löscht es nicht" <| fun () ->
            let byDate, _, _ =
                update (EntryCategorySet (idOf 1, Some (catId 3), Ok (changed (Some lebensmittel) CategorySent))) (defaultModel ())
            Expect.isFalse byDate.OrderStale "Datum"
            let model0 =
                { defaultModel () with Sort = { Field = SortByCategory; Direction = SortAsc }; Categories = NotAsked }
            let stale, _, _ = update (EntryCategorySet (idOf 1, Some (catId 3), Ok (changed (Some lebensmittel) CategorySent))) model0
            let outcome = changed (Some { CategoryId = catId 3; CategoryName = "Möbel" }) CategorySent
            let undone, _, _ = update (EntryCategoryRestored (idOf 1, Some lebensmittel, Ok outcome)) stale
            Expect.isTrue undone.OrderStale "bleibt gesetzt"

        testCase "Im Stale-Zustand ruht das Nachladen, Neu laden setzt ab Seite 1 neu auf" <| fun () ->
            let stale =
                { defaultModel () with OrderStale = true; HasMoreEntries = true; LocallyRemoved = 2; FilteredOut = Set.singleton (idOf 1) }
            let after, sent, _ = run LoadMoreEntries stale
            Expect.equal after stale "unverändert"
            Expect.isEmpty sent "keine Seitenanfrage"
            let reloaded, sentReload, _ = run LoadEntries stale
            Expect.isFalse reloaded.OrderStale "Neu laden löscht die Leiste"
            Expect.equal reloaded.LocallyRemoved 0 "Versatz zurück"
            Expect.isEmpty reloaded.FilteredOut "ausgegraute Zeilen verschwinden"
            Expect.equal reloaded.Selection NoSelection "Auswahl bleibt leer"
            Expect.equal sentReload [ RunLoadEntriesPage 0 ] "Seite 1 mit der aktiven Sortierung"

        testCase "TotalsRefreshed ersetzt nur Treffer und Summe, und nur für die zuletzt gestartete Abfrage" <| fun () ->
            let page : LedgerEntryPage =
                { Entries = []; TotalCount = 7; TotalAmount = eur -70m; DeletedCount = 1; NeedsReviewCount = 2; AskLenaCount = 0; WithoutCategoryCount = 0 }
            let stale = { defaultModel () with OrderStale = true }
            let started, answer = Components.Ledger.State.startTotalsRefresh stale
            let model, _, _ = update (answer (Ok page)) started
            Expect.equal model.TotalCount 7 "Treffer"
            Expect.equal model.TotalAmount (eur -70m) "Summe"
            Expect.hasLength (entriesOf model) 2 "Zeilen unverändert"
            // ledger-mmh7k: eine später gestartete Abfrage macht die frühere Antwort alt.
            let restarted, _ = Components.Ledger.State.startTotalsRefresh started
            let superseded, _, _ = update (answer (Ok page)) restarted
            Expect.equal superseded.TotalCount 2 "die ältere Antwort greift nicht"

        testCase "Die ausgegraute Zeile ist von Alle auswählen ausgenommen und nicht wählbar" <| fun () ->
            let model0 = { defaultModel () with FilteredOut = Set.singleton (idOf 1); TotalCount = 1 }
            let all, _, _ = update ToggleSelectAll model0
            let shown = selectionForRows all
            Expect.isFalse (isSelected shown (idOf 1)) "ausgegraut: nicht gewählt"
            Expect.isTrue (isSelected shown (idOf 2)) "die andere ist gewählt"
            Expect.equal (selectionTotals all).Count 1 "Anzahl ohne die ausgegraute Zeile"
            let toggled, _, _ = update (ToggleRowSelected (idOf 1)) model0
            Expect.equal toggled.Selection NoSelection "Kästchen und Tipp tun nichts"
            let clicked, _, _ = update (ClickRowCheckbox (idOf 1, false)) model0
            Expect.equal clicked.Selection NoSelection "Klick auf das Kästchen tut nichts"

        testCase "Esc schließt zuerst den Picker, dann das Detail" <| fun () ->
            let opened, _, _ = update (OpenCategoryPicker (idOf 1)) (defaultModel ())
            let first, _, _ = update EscapePressed opened
            Expect.isNone first.CategoryPickerFor "Picker zu"
            Expect.isSome first.DetailFor "Detail bleibt"
            let second, _, _ = update EscapePressed first
            Expect.isNone second.DetailFor "Detail zu"

        testCase "Bei offenem Picker ruhen die Listentasten" <| fun () ->
            let opened, _, _ = update (OpenCategoryPicker (idOf 1)) (defaultModel ())
            let focused = { opened with FocusedRow = Some (idOf 1) }
            let moved, _, _ = update (MoveFocus 1) focused
            Expect.equal moved.FocusedRow (Some (idOf 1)) "Fokus bleibt"
    ]

[<Tests>]
let viewTests =
    testList "Kategorie im Detail: Ansicht (ledger-sfab0)" [

        testCase "Der Picker geht am PC als Popover im Panel auf, am Handy und in der Kompaktliste als Sheet über dem Detail" <| fun () ->
            Expect.equal (Components.Ledger.View.categoryPickerPlacement DetailPanel) Components.Ledger.View.PickerPopover "PC"
            Expect.equal (Components.Ledger.View.categoryPickerPlacement DetailSheet) Components.Ledger.View.PickerSheet "Handy"

        testCase "Die Karte nimmt die Zeilen aus dem Modell, nur für die geänderte Buchung" <| fun () ->
            // ledger-r8h19: die Lage unter dem Kategorie-Feld messen `[flow:kategorie-aendern]` in
            // scripts/ledger-category-change.test.mjs (PC- und Handy-Hälfte) und der Layout-Sweep
            // (Zustand kassenbuch-kategorie-rueckgaengig).
            let model, _, _ =
                update (EntryCategorySet (idOf 1, Some (catId 3), Ok (changed (Some lebensmittel) CategorySent))) (defaultModel ())
            let lines = Components.Ledger.View.categoryCardLinesFor model (entryOf 1)
            Expect.hasLength lines 2 "zwei Zeilen"
            Expect.isTrue (CategoryPicker.CategoryChangeCard.hasContent lines) "Karte hat Inhalt"
            Expect.isEmpty (Components.Ledger.View.categoryCardLinesFor model (entryOf 2)) "nicht für eine andere Buchung"
            Expect.isEmpty (Components.Ledger.View.categoryCardLinesFor { model with CategoryCard = None } (entryOf 1)) "nach Ablauf weg"

        testCase "Der Tooltip-Text und die Toast-Texte kommen aus reinen Funktionen ohne Beträge" <| fun () ->
            Expect.equal (categoryRestoredToastText None) "Kategorie zurückgesetzt: ohne Kategorie" "zurückgesetzt"

        // Befund vom 2026-10-24: ein Ladefehler sah im Picker aus wie "es gibt keine Kategorien".
        testCase "Der Ladezustand des Pickers leitet sich aus dem Abruf der Kategorien ab (dmw83)" <| fun () ->
            let derive = Components.Ledger.View.categoryLoadState
            Expect.equal (derive NotAsked) Client.DesignSystem.CategoryPicker.PickerLoading "NotAsked lädt"
            Expect.equal (derive Loading) Client.DesignSystem.CategoryPicker.PickerLoading "Loading lädt"
            Expect.equal (derive (Failure "x")) (Client.DesignSystem.CategoryPicker.PickerFailed None) "Failure fehlgeschlagen"
            Expect.equal (derive (Success categories)) Client.DesignSystem.CategoryPicker.PickerReady "Success bereit"

        // Der Root fängt `LoadCategories` ab (ledger-pz028): der Test läuft über sein `update`.
        testCase "LoadCategories nach einem Fehlschlag schaltet auf Loading (dmw83)" <| fun () ->
            let settingsModel, _ = Components.Settings.State.init ()
            let rulesModel, _ = Components.Rules.State.init ()
            let settings : AppSettingsView =
                { Comdirect = None
                  Ynab = Some { HasToken = true; DefaultBudgetId = Some (YnabBudgetId "budget"); DefaultAccountId = None; QuickAddAccountId = None }
                  Sync = { DaysToFetch = 30; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 360 }; Ing = None; WithoutYnabSince = None }
            let root : State.Model =
                { CurrentPage = Page.Ledger
                  Feedback = None
                  Pwa = Pwa.initialState
                  Settings = { settingsModel with Settings = Success settings }
                  Fetch = Components.Fetch.Types.init
                  Rules = rulesModel
                  Ledger = { defaultModel () with Categories = Failure "x" }
                  Budget = Components.Budget.State.init ()
                  Overview = Components.Overview.Types.init
                  Reports = Components.Reports.Types.initAt (System.DateTime(2026, 12, 1))
                  Factsheets = Components.Factsheets.Types.initAt (System.DateTime(2026, 12, 1))
                  SettingsReturn = Page.Overview; Linking = State.noLinking }
            let model, _ = State.update (State.LedgerMsg LoadCategories) root
            Expect.equal model.Ledger.Categories Loading "der Abruf beginnt, der Picker zeigt den Ladehinweis"

        testCase "im Kassenbuch-update setzen LoadCategories und EnsureCategoriesFresh keinen Zustand (ledger-pz028)" <| fun () ->
            let failed = { defaultModel () with Categories = Failure "x" }
            for msg in [ LoadCategories; EnsureCategoriesFresh ] do
                let model, _, _ = update msg failed
                Expect.equal model failed $"{msg}: der Root leitet sie, hier bleibt alles"
    ]

// ============================================
// Übertrag im Detail (ledger-qvjvs)
// ============================================

let private targetId = Guid.Parse "0195e500-0000-7000-8000-0000000000aa"
let private ownYnabId = Guid.Parse "0195e500-0000-7000-8000-0000000000bb"

let private budgetAccounts : YnabAccount list =
    [ { Id = YnabAccountId ownYnabId; Name = "Girokonto"; Balance = eur 0m; OnBudget = true; Closed = false }
      { Id = YnabAccountId targetId; Name = "Tagesgeld ING"; Balance = eur 1950m; OnBudget = true; Closed = false } ]

let private withTargets (model: Model) : Model =
    let ledgerAccounts : LedgerAccountsView =
        { Accounts =
            [ { Id = (entryOf 1).AccountId; Name = "Girokonto"; Kind = LedgerBankAccount; OnBudget = true
                YnabAccountId = Some (YnabAccountId ownYnabId); Closed = false } ]
          DefaultAccountId = Some (entryOf 1).AccountId }
    { model with TransferTargets = Success budgetAccounts; Accounts = Success ledgerAccounts }

let private transferOutcome (previous: CategoryChoice option) (previousAccount: Guid option) (writeBack: CategoryWriteBack) =
    { Previous = previous
      Change = CategoryChanged
      WriteBack = writeBack
      PreviousTransferAccountId = previousAccount |> Option.map YnabAccountId; LinkedCounterpartDate = None; OtherSideEntryId = None }

[<Tests>]
let transferClientTests =
    testList "Übertrag im Detail: Picker, Befehl, Toast (ledger-qvjvs)" [

        testCase "ein Konto im Picker des Details schickt setEntryTransfer, eine Kategorie weiter setEntryCategory" <| fun () ->
            let account = YnabAccountId targetId
            Expect.equal
                (Components.Ledger.View.detailPickerMsg (idOf 1) (CategoryPicker.ChoseAccount account))
                (Some (StartSetEntryTransfer (idOf 1, account, false)))
                "Konto: Übertrag"
            Expect.equal
                (Components.Ledger.View.detailPickerMsg (idOf 1) (CategoryPicker.ChoseCategory (Some (catId 2))))
                (Some (StartSetEntryCategory (idOf 1, Some (catId 2))))
                "Kategorie: setEntryCategory"
            let model, sent, _ = run (StartSetEntryTransfer (idOf 1, account, false)) (withTargets (defaultModel ()))
            Expect.equal (model.CategoryRows |> Map.tryFind (idOf 1)) (Some CategorySending) "sendet"
            Expect.equal sent [ RunSetEntryTransfer (idOf 1, account, false) ] "genau ein Aufruf"
            let again, sentAgain, _ = run (StartSetEntryTransfer (idOf 1, account, false)) model
            Expect.equal again model "zweiter Klick tut nichts"
            Expect.isEmpty sentAgain "kein zweiter Aufruf"

        testCase "der Picker des Details bietet die Konten ohne das eigene, die Auswahl-Leiste keine" <| fun () ->
            let model = withTargets (defaultModel ())
            let detail = Components.Ledger.View.detailPickerProps ignore model (entryOf 1)
            Expect.equal (detail.Accounts |> List.map (fun a -> a.Name)) [ "Tagesgeld ING" ] "Ziel ohne das eigene Konto"
            let batch = Components.Ledger.View.batchPickerProps ignore model
            Expect.isEmpty batch.Accounts "Auswahl-Leiste: keine Konten"

        testCase "nach dem Übertrag mit vorhandener Buchung: am Feld „Mit Buchung vom <dd.MM.> verbunden“ mit Rückgängig" <| fun () ->
            // ledger-g4d0b
            let account = YnabAccountId targetId
            let outcome = { transferOutcome (Some lebensmittel) None CategoryNotSent with LinkedCounterpartDate = Some (DateTime(2026, 12, 9)) }
            let model, _, external = run (EntryTransferSet (idOf 1, account, false, Ok outcome)) (withTargets (defaultModel ()))
            Expect.equal external NoOp "kein Toast"
            match model.DetailNote with
            | Some note ->
                Expect.equal (note.Field, note.Tone, note.Text) (AtCategory, FeedbackOk, "Mit Buchung vom 09.12. verbunden") "✓ verbunden"
                Expect.equal note.Undo (Some (UndoCategory (idOf 1, Some lebensmittel))) "Rückgängig setzt die Kategorie zurück"
            | None -> failtest "Bestätigung am Feld erwartet"

        // Regressionstest (Review nach ledger-g4d0b): nach dem Verbinden, dem Aufheben eines verbundenen Paars und
        // Rückgängig blieb die andere Seite in der geladenen Liste mit alter Kategorie und ohne Übertrag stehen.
        testCase "Verbinden, Aufheben und Rückgängig laden die andere Seite neu, wenn sie geladen ist" <| fun () ->
            let account = YnabAccountId targetId
            let notLoaded = Guid.Parse "0195f500-0000-7000-8000-0000000000ff"
            let withOther (other: Guid) (previousAccount: Guid option) =
                { transferOutcome (Some lebensmittel) previousAccount CategoryNotSent with OtherSideEntryId = Some other }
            let refreshes (sent: Msg list) = sent |> List.choose (function RunRefreshEntry id -> Some id | _ -> None)
            let ways : (string * (Guid -> Msg)) list =
                [ "Verbinden", fun other -> EntryTransferSet (idOf 1, account, false, Ok (withOther other None))
                  "Rückgängig des Aufhebens", fun other -> EntryTransferSet (idOf 1, account, true, Ok (withOther other None))
                  "Aufheben", fun other -> EntryCategorySet (idOf 1, Some (catId 2), Ok (withOther other (Some targetId)))
                  "Rückgängig des Verbindens", fun other -> EntryCategoryRestored (idOf 1, Some lebensmittel, Ok (withOther other (Some targetId))) ]
            for label, msg in ways do
                let _, sent, _ = run (msg (idOf 2)) (withTargets (defaultModel ()))
                Expect.contains (refreshes sent) (idOf 2) $"{label}: geladene andere Seite neu"
                let _, sentNotLoaded, _ = run (msg notLoaded) (withTargets (defaultModel ()))
                Expect.isFalse (refreshes sentNotLoaded |> List.contains notLoaded) $"{label}: nicht geladene Seite nicht"

        testCase "nach dem Übertrag: Zeile ist ein Übertrag, Detail zeigt Übertrag → Konto, am Feld Rückgängig auf die alte Kategorie, kein Toast" <| fun () ->
            let account = YnabAccountId targetId
            let model, sent, external =
                run (EntryTransferSet (idOf 1, account, false, Ok (transferOutcome (Some lebensmittel) None CategorySent))) (withTargets (defaultModel ()))
            let row = rowOf 1 model
            Expect.isTrue row.IsTransfer "Übertrag"
            Expect.isNone row.CategoryId "ohne Kategorie"
            Expect.equal (transferCategoryLabel model row) (Some "Übertrag → Tagesgeld ING") "Zeile Kategorie im Detail"
            Expect.contains sent (RunRefreshEntry (idOf 1)) "lädt die Buchung nach"
            Expect.equal external NoOp "kein Toast"
            match model.DetailNote with
            | Some note ->
                Expect.equal (note.Field, note.Tone, note.Text) (AtCategory, FeedbackOk, "Gegenbuchung angelegt") "✓ Gegenbuchung angelegt"
                Expect.equal note.Undo (Some (UndoCategory (idOf 1, Some lebensmittel))) "Rückgängig setzt die Kategorie zurück"
                Expect.equal note.BarAction "Übertrag auf Tagesgeld ING" "Leiste nach dem Schließen"
            | None -> failtest "Bestätigung am Feld erwartet"

        testCase "ein gescheiterter Push bleibt sichtbar: Fehlschlag an der Zeile, gelb am Feld, kein Toast" <| fun () ->
            let account = YnabAccountId targetId
            let model, _, external =
                run (EntryTransferSet (idOf 1, account, false, Ok (transferOutcome (Some lebensmittel) None (CategorySendFailed "Timeout")))) (withTargets (defaultModel ()))
            Expect.equal (rowOf 1 model).CategorizationWriteBackFailure (Some "Timeout") "Fehlschlag an der Zeile"
            Expect.equal external NoOp "kein Toast"
            Expect.equal
                (model.DetailNote |> Option.map (fun n -> n.Tone, n.Text))
                (Some (FeedbackWarning, "Gegenbuchung angelegt, nicht in YNAB: Timeout"))
                "gelb am Feld"

        testCase "zurück auf eine Kategorie: Rückgängig macht wieder den Übertrag, die Zeile ist kein Übertrag mehr" <| fun () ->
            let transfer =
                { entryOf 1 with IsTransfer = true; TransferAccountId = Some targetId; CategoryId = None; CategoryName = None; CategoryGroupName = None }
            let model, sent, external =
                run (EntryCategorySet (idOf 1, Some (catId 2), Ok (transferOutcome None (Some targetId) CategorySent))) (withTargets (modelWith [ transfer; entryOf 2 ]))
            Expect.isFalse (rowOf 1 model).IsTransfer "kein Übertrag mehr"
            Expect.contains sent (RunRefreshEntry (idOf 1)) "lädt die Buchung nach (Payee aus BB)"
            Expect.equal external NoOp "kein Toast"
            Expect.equal (model.DetailNote |> Option.bind (fun n -> n.Undo)) (Some (UndoTransfer (idOf 1, YnabAccountId targetId))) "Rückgängig: Übertrag"
            match State.toastActionMsg (UndoTransfer (idOf 1, YnabAccountId targetId)) with
            | State.LedgerMsg msg ->
                Expect.equal msg (StartSetEntryTransfer (idOf 1, YnabAccountId targetId, true)) "die Rücknahme geht über setEntryTransfer, ohne neues Rückgängig"
            | other -> failtestf "unerwartete Nachricht: %A" other

        // Regression (Review ledger-qvjvs): ohne bekannten Kontonamen hieß es "Übertrag zurückgesetzt: Übertrag gesetzt".
        // Regression (Review ledger-qvjvs): ohne bekannten Kontonamen hieß es "Übertrag zurückgesetzt: Übertrag gesetzt".
        // Seit ledger-p5y9s gilt der Satz nur noch bei geschlossenem Detail.
        testCase "Rückgängig eines Übertrags ohne bekannten Kontonamen meldet bei geschlossenem Detail nur Übertrag zurückgesetzt" <| fun () ->
            let _, _, external =
                run (EntryTransferSet (idOf 1, YnabAccountId targetId, true, Ok (transferOutcome (Some lebensmittel) None CategorySent))) { defaultModel () with DetailFor = None }
            Expect.equal external (ShowToast ("Übertrag zurückgesetzt", ToastSuccess)) "Toast"

        testCase "Rückgängig eines Übertrags nennt bei geschlossenem Detail das Konto, wenn es bekannt ist" <| fun () ->
            let _, _, external =
                run (EntryTransferSet (idOf 1, YnabAccountId targetId, true, Ok (transferOutcome (Some lebensmittel) None CategorySent))) { withTargets (defaultModel ()) with DetailFor = None }
            Expect.equal external (ShowToast ("Übertrag zurückgesetzt: Tagesgeld ING", ToastSuccess)) "Toast"

        testCase "Rückgängig eines Übertrags im offenen Detail: Bestätigung weg, kein Rücknahme-Toast" <| fun () ->
            let account = YnabAccountId targetId
            let set, _, _ = run (EntryTransferSet (idOf 1, account, false, Ok (transferOutcome (Some lebensmittel) None CategorySent))) (withTargets (defaultModel ()))
            let restoring, _, _ = update (StartSetEntryTransfer (idOf 1, account, true)) set
            Expect.isSome restoring.DetailNote "während der Rücknahme steht die Bestätigung"
            let restored, _, external =
                run (EntryTransferSet (idOf 1, account, true, Ok (transferOutcome (Some lebensmittel) None CategorySent))) restoring
            Expect.isNone restored.DetailNote "Bestätigung weg"
            Expect.equal external NoOp "kein Toast"

        testCase "ein abgelehnter Übertrag nennt den Grund rot am Feld und lässt die Zeile stehen" <| fun () ->
            let account = YnabAccountId targetId
            let model, _, external = run (EntryTransferSet (idOf 1, account, false, Error "Ein Übertrag auf das eigene Konto geht nicht")) (defaultModel ())
            Expect.equal (rowOf 1 model) (entryOf 1) "Zeile unverändert"
            Expect.equal external NoOp "kein Toast"
            Expect.equal
                (model.DetailNote |> Option.map (fun n -> n.Tone, n.Text))
                (Some (FeedbackError, "Nicht gesetzt: Ein Übertrag auf das eigene Konto geht nicht"))
                "rot unter Kategorie"
            let undoFailed, _, _ = run (EntryTransferSet (idOf 1, account, true, Error "YNAB weg")) (defaultModel ())
            Expect.equal (undoFailed.DetailNote |> Option.map (fun n -> n.Text)) (Some "Rückgängig nicht möglich: YNAB weg") "Rücknahme rot am Feld"
    ]

/// Nach einer Kategorie-Änderung im offenen Detail: die Bestätigung steht unter „Kategorie“.
let private changedInDetail (model: Model) : Model =
    let changedModel, _, _ = update (EntryCategorySet (idOf 1, Some (catId 3), Ok (changed (Some lebensmittel) CategorySent))) model
    changedModel

[<Tests>]
let detailNoteTests =
    testList "Bestätigung am Feld im Detail (ledger-p5y9s)" [

        testCase "Sheet am Handy und Panel am PC zeigen dieselbe Bestätigung, ohne Toast" <| fun () ->
            let panel = changedInDetail (defaultModel ())
            let sheet = changedInDetail { defaultModel () with DetailForm = DetailSheet }
            Expect.isSome panel.DetailNote "Panel"
            Expect.equal sheet.DetailNote panel.DetailNote "Sheet gleich"

        testCase "Schließen mit offenem Rückgängig: die Bestätigung wandert in die Leiste und Rückgängig dort löst dieselbe Nachricht aus" <| fun () ->
            let model = changedInDetail { defaultModel () with DetailForm = DetailSheet }
            let closed, _, external = update CloseDetail model
            Expect.isNone closed.DetailNote "am Feld weg"
            match external with
            | PostFeedback note ->
                Expect.equal (note.Tone, note.Action, note.Detail) (FeedbackOk, "Kategorie geändert", Some "Payee 1") "Kategorie geändert / Payee"
                match note.Act with
                | Some act ->
                    Expect.equal act.Label "Rückgängig" "Knopf"
                    Expect.equal
                        (State.toastActionMsg act.Kind)
                        (State.LedgerMsg (StartUndoCategory (idOf 1, Some lebensmittel)))
                        "dieselbe Nachricht wie am Feld"
                | None -> failtest "Rückgängig erwartet"
            | other -> failtestf "Leiste erwartet: %A" other
            Expect.equal
                (model.DetailNote |> Option.bind (fun n -> n.Undo) |> Option.bind detailNoteUndoMsg)
                (Some (StartUndoCategory (idOf 1, Some lebensmittel)))
                "Rückgängig am Feld: dieselbe Nachricht"

        testCase "Esc und der Wechsel auf eine andere Buchung im Panel übergeben ebenfalls an die Leiste (am PC der Toast)" <| fun () ->
            let model = changedInDetail (defaultModel ())
            let esc, _, escExternal = update EscapePressed model
            Expect.isNone esc.DetailNote "Esc: am Feld weg"
            Expect.isTrue (match escExternal with PostFeedback { Act = Some _ } -> true | _ -> false) "Esc: Leiste mit Rückgängig"
            let switched, _, switchExternal = update (OpenDetail (entryOf 2)) model
            Expect.isNone switched.DetailNote "Wechsel: am Feld weg"
            Expect.isTrue (match switchExternal with PostFeedback { Act = Some _ } -> true | _ -> false) "Wechsel: Leiste mit Rückgängig"

        testCase "Verlassen des Kassenbuchs beendet die Bestätigung still: späteres Erfassen oder Durchgehen meldet sie nicht" <| fun () ->
            let model = changedInDetail (defaultModel ())
            let left, _, leftExternal = update LedgerLeft model
            Expect.isNone left.DetailNote "Bestätigung weg"
            Expect.equal leftExternal NoOp "Verlassen meldet nichts"
            let _, _, captureExternal = update OpenCaptureUnfiltered left
            Expect.equal captureExternal NoOp "Erfassen auf der Übersicht: keine Leiste"
            let _, _, reviewExternal = update ReviewOpened left
            Expect.equal reviewExternal NoOp "Durchgehen: keine Leiste"

        testCase "Ohne Rückgängig (Fehler) endet die Bestätigung beim Schließen still" <| fun () ->
            let failed, _, _ = update (EntryCategorySet (idOf 1, Some (catId 3), Error "nicht erreichbar")) (defaultModel ())
            let closed, _, external = update CloseDetail failed
            Expect.isNone closed.DetailNote "weg"
            Expect.equal external NoOp "nichts in der Leiste"

        testCase "Meldet der schließende Schritt selbst etwas, ersetzt das die Bestätigung" <| fun () ->
            let model = { changedInDetail (defaultModel ()) with DetailFor = None }
            let own = ShowToast ("Buchung gelöscht", ToastSuccess)
            let after, external = handOverDetailNote (model, own)
            Expect.isNone after.DetailNote "weg"
            Expect.equal external own "die eigene Meldung bleibt"

        testCase "Kommt die Antwort bei geschlossenem Detail, geht die Meldung mit Rückgängig in die Leiste" <| fun () ->
            let closed = { defaultModel () with DetailFor = None }
            let model, _, external = update (EntryCategorySet (idOf 1, Some (catId 3), Ok (changed (Some lebensmittel) CategorySent))) closed
            Expect.isNone model.DetailNote "kein Feld"
            Expect.equal
                external
                (PostFeedback
                    { Tone = FeedbackOk
                      Action = "Kategorie geändert"
                      Detail = Some "Payee 1"
                      Act = Some { Label = "Rückgängig"; Kind = UndoCategory (idOf 1, Some lebensmittel) } })
                "Leiste"

        testCase "Die nächste Aktion im Detail ersetzt die Bestätigung, das Leuchten endet nur für die eigene" <| fun () ->
            let first = changedInDetail (defaultModel ())
            let version = first.DetailNote.Value.Version
            let started, _, _ = update (StartSetEntryCategory (idOf 1, Some (catId 2))) first
            Expect.isNone started.DetailNote "die neue Aktion nimmt die alte Bestätigung weg"
            let second, _, _ =
                update (EntryCategorySet (idOf 1, Some (catId 2), Ok (changed (Some { CategoryId = catId 3; CategoryName = "Möbel" }) CategorySent))) started
            Expect.equal (second.DetailNote |> Option.map (fun n -> n.Undo)) (Some (Some (UndoCategory (idOf 1, Some { CategoryId = catId 3; CategoryName = "Möbel" })))) "neue Rücknahme"
            Expect.isGreaterThan second.DetailNote.Value.Version version "neue Nummer"
            let stale, _, _ = update (DetailNoteFlashEnded version) second
            Expect.isTrue stale.DetailNote.Value.Flashing "das Ende der alten leuchtet weiter"
            let ended, _, _ = update (DetailNoteFlashEnded second.DetailNote.Value.Version) second
            Expect.isFalse ended.DetailNote.Value.Flashing "eigenes Ende"
            Expect.equal ended.DetailNote.Value.Text "Geändert" "die Bestätigung bleibt ohne Zeitlimit"

        testCase "Der Zeitgeber des Leuchtens meldet nach 0,7 s das Ende mit der Nummer der Bestätigung" <| fun () ->
            let model, cmd, _ =
                Components.Ledger.State.update (EntryCategorySet (idOf 1, Some (catId 3), Ok (changed (Some lebensmittel) CategorySent))) (defaultModel ())
            let other = function DetailNoteFlashEnded _ -> false | _ -> true
            Expect.equal detailNoteFlashMs 700 "0,7 s wie `feedbackFlash`"
            Tests.CmdTiming.expectAfterIgnoring other detailNoteFlashMs (DetailNoteFlashEnded model.DetailNote.Value.Version) cmd

        testCase "Ein zweiter Tipp auf Rückgängig während der Rücknahme schickt nichts" <| fun () ->
            let model = changedInDetail (defaultModel ())
            let undo = model.DetailNote.Value.Undo |> Option.bind detailNoteUndoMsg |> Option.get
            let restoring, sent, _ = run undo model
            Expect.equal sent [ RunUndoCategory (idOf 1, Some lebensmittel) ] "ein Aufruf"
            let again, sentAgain, _ = run undo restoring
            Expect.equal again restoring "unverändert"
            Expect.isEmpty sentAgain "kein zweiter Aufruf"

        testCase "Rückgängig gescheitert: rot unter Kategorie; nach Rückgängig mit YNAB-Fehler gelb am Feld" <| fun () ->
            let model = changedInDetail (defaultModel ())
            let failed, _, external = update (EntryCategoryRestored (idOf 1, Some lebensmittel, Error "YNAB weg")) model
            Expect.equal external NoOp "kein Toast"
            Expect.equal (failed.DetailNote |> Option.map (fun n -> n.Tone, n.Text, n.Undo)) (Some (FeedbackError, "Rückgängig nicht möglich: YNAB weg", None)) "rot"
            let outcome = changed (Some { CategoryId = catId 3; CategoryName = "Möbel" }) (CategorySendFailed "HTTP 500")
            let warned, _, warnExternal = update (EntryCategoryRestored (idOf 1, Some lebensmittel, Ok outcome)) model
            Expect.equal warnExternal NoOp "kein Toast"
            Expect.equal (warned.DetailNote |> Option.map (fun n -> n.Tone, n.Text)) (Some (FeedbackWarning, "Zurückgesetzt, nicht in YNAB: HTTP 500")) "gelb"

        testCase "Kategorie unverändert, aber nicht in YNAB: gelb unter Kategorie" <| fun () ->
            let outcome = { Previous = Some lebensmittel; Change = CategoryUnchanged; WriteBack = CategorySendFailed "HTTP 500"; PreviousTransferAccountId = None; LinkedCounterpartDate = None; OtherSideEntryId = None }
            let model, _, external = update (EntryCategorySet (idOf 1, Some (catId 1), Ok outcome)) (defaultModel ())
            Expect.equal external NoOp "kein Toast"
            Expect.equal (model.DetailNote |> Option.map (fun n -> n.Field, n.Tone, n.Text)) (Some (AtCategory, FeedbackWarning, "Nicht in YNAB: HTTP 500")) "gelb"

        testCase "Rückgängig am Feld löst für Kategorie, Übertrag und Aufteilung dieselbe Nachricht aus wie früher der Toast" <| fun () ->
            let kinds =
                [ UndoCategory (idOf 1, Some lebensmittel)
                  UndoTransfer (idOf 1, YnabAccountId (catGuid 9))
                  UndoSplit (idOf 1, []) ]
            for kind in kinds do
                Expect.equal (detailNoteUndoMsg kind |> Option.map State.LedgerMsg) (Some (State.toastActionMsg kind)) $"%A{kind}"
    ]
