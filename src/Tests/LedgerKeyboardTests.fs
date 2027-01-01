module LedgerKeyboardTests

// ledger-rjb8w: Taste G und Tastaturfokus in der Kassenbuch-Liste (PC). Fokus und Befehle sind
// rein und laufen ohne Proxy. Der Reducer setzt `StartSetReviewMark` ab, das den Proxy erst im
// folgenden `RunSetReviewMark` anfasst; hier wird nur die Nachricht eingesammelt.

open System
open System.IO
open Expecto
open Shared.Domain
open Types
open Components.Ledger.Types
open Client.DesignSystem

module ListKeys = Client.DesignSystem.ListKeys

let private entry (n: int) (needsReview: bool) : LedgerEntryView =
    { LedgerSelectionTests.entryOf n (-10m * decimal n) needsReview false with NeedsReview = needsReview }

let private idOf (n: int) = (entry n true).Id

let private rows (count: int) = [ for n in 1..count -> entry n true ]

let private modelWith (loaded: LedgerEntryView list) : Model =
    let model, _ = Components.Ledger.State.init ()
    { model with
        Entries = Success loaded
        NextPage = 1
        TotalCount = List.length loaded
        NeedsReviewCount = List.length loaded
        HasMoreEntries = false }

let private focusOn (n: int) (model: Model) = { model with FocusedRow = Some (idOf n) }

let private run (msg: Msg) (model: Model) : Model * Msg list =
    let model', cmd, _ = Components.Ledger.State.update msg model
    let sent = ResizeArray<Msg>()
    for sub in cmd do
        sub sent.Add
    model', List.ofSeq sent

let private step (msg: Msg) (model: Model) : Model = run msg model |> fst

let private okOutcome : ReviewMarkOutcome =
    { Previous = { IsApproved = false; ClearedState = ReviewUncleared }
      Change = ReviewMarkChanged }

let private repoRoot =
    Directory.GetParent(Directory.GetParent(__SOURCE_DIRECTORY__).FullName).FullName

let private ids (model: Model) =
    model.Entries |> RemoteData.withDefault [] |> List.map (fun e -> e.Id)

[<Tests>]
let moveTests =
    testList "Tastaturfokus: Pfeiltasten (ledger-rjb8w)" [

        testCase "ohne Fokus setzt Pfeil ab die erste Zeile" <| fun () ->
            let model = modelWith (rows 3) |> step (MoveFocus 1)
            Expect.equal model.FocusedRow (Some (idOf 1)) "erste Zeile"

        // design-system-gcpws, Bug (Tasten-Sweep T1): ↑ ohne Fokus markierte die erste statt der letzten Zeile (§7.8 Punkt 1).
        testCase "ohne Fokus setzt Pfeil auf die letzte Zeile" <| fun () ->
            let model = modelWith (rows 3) |> step (MoveFocus -1)
            Expect.equal model.FocusedRow (Some (idOf 3)) "letzte Zeile"

        testCase "Pfeil ab und auf bewegen den Fokus um eine Zeile" <| fun () ->
            let down = modelWith (rows 3) |> focusOn 1 |> step (MoveFocus 1)
            Expect.equal down.FocusedRow (Some (idOf 2)) "ab"
            let up = down |> step (MoveFocus -1)
            Expect.equal up.FocusedRow (Some (idOf 1)) "auf"

        testCase "am Listenende und am Listenanfang bleibt der Fokus stehen" <| fun () ->
            let last = modelWith (rows 3) |> focusOn 3 |> step (MoveFocus 1)
            Expect.equal last.FocusedRow (Some (idOf 3)) "Ende"
            let first = modelWith (rows 3) |> focusOn 1 |> step (MoveFocus -1)
            Expect.equal first.FocusedRow (Some (idOf 1)) "Anfang"

        testCase "bei laufender Auswahl und im Auswahl-Modus bewegen die Pfeiltasten den Fokus weiter" <| fun () ->
            let picked = { (modelWith (rows 3) |> focusOn 1) with Selection = Picked (Set.singleton (idOf 1)) }
            Expect.equal (step (MoveFocus 1) picked).FocusedRow (Some (idOf 2)) "mit Auswahl"
            let mode = { (modelWith (rows 3) |> focusOn 1) with SelectionMode = true }
            Expect.equal (step (MoveFocus 1) mode).FocusedRow (Some (idOf 2)) "im Modus"

        testCase "bei offenem Filter-Popover bewegt sich der Fokus nicht" <| fun () ->
            let model = { (modelWith (rows 3) |> focusOn 1) with OpenPopover = Some ChipId.CategoryChip }
            Expect.equal (step (MoveFocus 1) model).FocusedRow (Some (idOf 1)) "Popover hat die Tastatur"
    ]

[<Tests>]
let reviewKeyTests =
    testList "Tastaturfokus: Taste G (ledger-rjb8w)" [

        testCase "G auf der Fokuszeile löst setReviewMark Reviewed aus und springt auf die nächste Zeile" <| fun () ->
            let model, sent = modelWith (rows 3) |> focusOn 1 |> run (ReviewKeyPressed Reviewed)
            Expect.equal sent [ RunSetReviewMark (idOf 1, Reviewed) ] "Befehl für die Fokuszeile"
            Expect.equal model.ReviewMarkRows.[idOf 1] ReviewMarkSending "Zeile sendet"
            Expect.equal model.FocusedRow (Some (idOf 2)) "Fokus auf der nächsten Zeile"

        testCase "Umschalt+G löst Unreviewed aus" <| fun () ->
            let model, sent = modelWith (rows 3) |> focusOn 2 |> run (ReviewKeyPressed Unreviewed)
            Expect.equal sent [ RunSetReviewMark (idOf 2, Unreviewed) ] "Ungeprüft"
            Expect.equal model.FocusedRow (Some (idOf 3)) "Fokus weiter"

        testCase "G verhält sich wie der Klick auf die Schaltfläche (gleicher Zeilenzustand und Befehl)" <| fun () ->
            let start = modelWith (rows 3) |> focusOn 1
            let viaKey, keySent = run (ReviewKeyPressed Reviewed) start
            let viaClick, clickSent = run (StartSetReviewMark (idOf 1, Reviewed)) start
            Expect.equal viaKey.ReviewMarkRows viaClick.ReviewMarkRows "Zeilenzustand"
            Expect.equal keySent clickSent "Befehl"

        testCase "mit aktivem Chip rückt der Fokus auf die Zeile, die nachrückt" <| fun () ->
            let start = { (modelWith (rows 3) |> focusOn 1) with OnlyNeedsReview = true }
            let model = start |> step (ReviewKeyPressed Reviewed) |> step (ReviewMarkSet (idOf 1, Reviewed, Ok okOutcome))
            Expect.equal (ids model) [ idOf 2; idOf 3 ] "Zeile 1 ist weg"
            Expect.equal model.FocusedRow (Some (idOf 2)) "Fokus auf der nachgerückten Zeile"

        testCase "Fokus auf der letzten Zeile, G, Zeile verschwindet: Fokus auf der neuen letzten Zeile" <| fun () ->
            let start = { (modelWith (rows 3) |> focusOn 3) with OnlyNeedsReview = true }
            let pressed = start |> step (ReviewKeyPressed Reviewed)
            Expect.equal pressed.FocusedRow (Some (idOf 3)) "am Ende bleibt der Fokus stehen"
            let model = pressed |> step (ReviewMarkSet (idOf 3, Reviewed, Ok okOutcome))
            Expect.equal (ids model) [ idOf 1; idOf 2 ] "Zeile 3 ist weg"
            Expect.equal model.FocusedRow (Some (idOf 2)) "neue letzte Zeile, kein Fokus ins Leere"

        testCase "verschwindet die einzige Zeile, bleibt kein Fokus ins Leere" <| fun () ->
            let start = { (modelWith (rows 1) |> focusOn 1) with OnlyNeedsReview = true }
            let model = start |> step (ReviewKeyPressed Reviewed) |> step (ReviewMarkSet (idOf 1, Reviewed, Ok okOutcome))
            Expect.equal model.FocusedRow None "leere Liste"

        testCase "bei laufender Auswahl löst G nichts aus" <| fun () ->
            let start = { (modelWith (rows 3) |> focusOn 1) with Selection = Picked (Set.singleton (idOf 2)) }
            let model, sent = run (ReviewKeyPressed Reviewed) start
            Expect.isEmpty sent "kein Befehl"
            Expect.equal model start "Modell unverändert"

        testCase "im Auswahl-Modus ohne gewählte Zeile löst G nichts aus" <| fun () ->
            let start = { (modelWith (rows 3) |> focusOn 1) with SelectionMode = true }
            let model, sent = run (ReviewKeyPressed Reviewed) start
            Expect.isEmpty sent "kein Befehl"
            Expect.equal model start "Modell unverändert"

        testCase "ohne Fokuszeile, auf einer gelöschten Zeile und während eines Aufrufs löst G nichts aus" <| fun () ->
            let noFocus = modelWith (rows 3)
            Expect.isEmpty (run (ReviewKeyPressed Reviewed) noFocus |> snd) "ohne Fokus"
            let deleted = { modelWith [ { entry 1 true with Removal = Some RemovedDeleted } ] with FocusedRow = Some (idOf 1) }
            Expect.isEmpty (run (ReviewKeyPressed Reviewed) deleted |> snd) "gelöscht"
            let sending = modelWith (rows 3) |> focusOn 1 |> step (ReviewKeyPressed Reviewed) |> focusOn 1
            Expect.isEmpty (run (ReviewKeyPressed Reviewed) sending |> snd) "läuft schon"
    ]

[<Tests>]
let reconcileTests =
    testList "Tastaturfokus: Nachladen und Filterwechsel (ledger-rjb8w)" [

        testCase "der Fokus bleibt beim Nachladen einer Seite" <| fun () ->
            let page2 : LedgerEntryPage =
                { Entries = [ entry 4 true ]; TotalCount = 4; TotalAmount = { Amount = 0m; Currency = "EUR" }
                  DeletedCount = 0; NeedsReviewCount = 4; QuestionCounts = Map.empty; WithoutCategoryCount = 0 }
            let model = { (modelWith (rows 3) |> focusOn 2) with NextPage = 1 } |> step (EntriesPageLoaded (0, 1, Ok page2))
            Expect.equal model.FocusedRow (Some (idOf 2)) "Fokus bleibt"

        testCase "fällt die Fokuszeile nach einem Filterwechsel aus der Liste, springt er auf die erste Zeile" <| fun () ->
            let page : LedgerEntryPage =
                { Entries = [ entry 7 true; entry 8 true ]; TotalCount = 2; TotalAmount = { Amount = 0m; Currency = "EUR" }
                  DeletedCount = 0; NeedsReviewCount = 2; QuestionCounts = Map.empty; WithoutCategoryCount = 0 }
            let model =
                modelWith (rows 3) |> focusOn 2
                |> step ToggleOnlyNeedsReview
                |> (fun m -> m |> step (EntriesPageLoaded (m.EntriesGeneration, 0, Ok page)))
            Expect.equal model.FocusedRow (Some (idOf 7)) "erste Zeile der neuen Liste"

        testCase "ohne Fokus setzt das Laden keinen" <| fun () ->
            Expect.equal (reconcileFocus (rows 2) None) None "bleibt leer"
    ]

[<Tests>]
let keyBindingTests =
    testList "Tastaturfokus: Tastenbelegung (ledger-rjb8w)" [

        testCase "Pfeile, J und K bewegen, g und G prüfen" <| fun () ->
            let key k = keyCommandFor "BODY" false false false false false k
            Expect.equal (key "ArrowDown") (Some (MoveFocus 1)) "ab"
            Expect.equal (key "j") (Some (MoveFocus 1)) "j"
            Expect.equal (key "ArrowUp") (Some (MoveFocus -1)) "auf"
            Expect.equal (key "k") (Some (MoveFocus -1)) "k"
            Expect.equal (key "g") (Some (ReviewKeyPressed Reviewed)) "g"
            Expect.equal (key "G") (Some (ReviewKeyPressed Unreviewed)) "Umschalt+G"

        testCase "ein Tastenereignis aus einem Eingabefeld löst keinen Befehl aus" <| fun () ->
            for tag in [ "INPUT"; "input"; "TEXTAREA"; "SELECT" ] do
                for k in [ "g"; "G"; "j"; "ArrowDown" ] do
                    Expect.isNone (keyCommandFor tag false false false false false k) $"{tag} {k}"
            Expect.isNone (keyCommandFor "DIV" true false false false false "g") "contenteditable"

        testCase "Strg, Meta und Alt lösen keinen Befehl aus" <| fun () ->
            Expect.isNone (keyCommandFor "BODY" false false true false false "g") "Strg oder Meta"
            Expect.isNone (keyCommandFor "BODY" false false false true false "g") "Alt"

        testCase "Enter öffnet das Detail, Esc schließt eine Stufe, Leertaste wählt aus (ledger-q1hw2, ledger-w4vte)" <| fun () ->
            Expect.equal (keyCommandFor "BODY" false false false false false "Enter") (Some OpenFocusedDetail) "Enter"
            Expect.equal (keyCommandFor "BODY" false false false false false "Escape") (Some EscapePressed) "Esc"
            Expect.equal (keyCommandFor "BODY" false false false false false " ") (Some ToggleFocusedSelected) "Leertaste"
            Expect.isNone (keyCommandFor "BODY" false false false false false "a") "a bleibt frei"

        testCase "Leertaste löst in Feldern, mit Strg, Meta oder Alt und auf Knöpfen nichts aus (ledger-w4vte)" <| fun () ->
            for tag in [ "INPUT"; "TEXTAREA"; "SELECT" ] do
                Expect.isNone (keyCommandFor tag false false false false false " ") $"Leertaste im Feld {tag}"
            Expect.isNone (keyCommandFor "DIV" true false false false false " ") "contenteditable"
            Expect.isNone (keyCommandFor "BODY" false false true false false " ") "Strg oder Meta"
            Expect.isNone (keyCommandFor "BODY" false false false true false " ") "Alt"
            // Die native Wirkung des Knopfs gewinnt: sonst kippte die Auswahl nach einem Mausklick zweimal.
            for tag in [ "BUTTON"; "button"; "A"; "SUMMARY" ] do
                Expect.isNone (keyCommandFor tag false false false false false " ") $"Leertaste auf {tag}"

        testCase "Enter auf einem Knopf oder Link löst kein Detail aus, damit er nicht doppelt wirkt" <| fun () ->
            for tag in [ "BUTTON"; "button"; "A"; "SUMMARY" ] do
                Expect.isNone (keyCommandFor tag false false false false false "Enter") $"Enter auf {tag}"
            // Esc bleibt auf einem Knopf wirksam: der Fokus nach einem Mausklick liegt oft dort.
            Expect.equal (keyCommandFor "BUTTON" false false false false false "Escape") (Some EscapePressed) "Esc auf Knopf"
            // design-system-gcpws (§7.8 Punkt 6): Esc wirkt auch aus einem Feld, als eigene Nachricht, damit „Neue
            // Buchung“ erst das Feld verlässt (Roman, 2026-11-15). Welche Stufe, entscheidet die Kette in `update`.
            for tag in [ "INPUT"; "TEXTAREA"; "SELECT" ] do
                Expect.equal (keyCommandFor tag false false false false false "Escape") (Some EscapePressedInField) $"Esc im Feld {tag}"

        // Die Seiten stehen nie zugleich im DOM, ihre Tasten kollidieren nicht. `Modal` hängt über `PageKeys.OnDocument`
        // am Dokument, solange ein Dialog offen ist, und nimmt nur Esc, und nur, wenn niemand die Taste schon genommen
        // hat (design-system-m4e7q).
        testCase "nur Kassenbuch, Regeln, Budget-Seite und Modal hören auf Tasten am Dokument, kein anderes Kürzel kollidiert" <| fun () ->
            // Repo-weite Invariante ohne Verhaltenszugang (Doktrin Punkt 7): ein Dokument-Handler
            // in einer dritten Datei fängt dieselben Tasten ab. Gegenbeweis unten. Die Einbindung
            // in die Seite prüfen die [tastatur]-Tests in scripts/ledger-selection.test.mjs.
            let listensToKeys (text: string) =
                text.Contains "addEventListener (\"keydown\"" || text.Contains "addEventListener(\"keydown\""
            Expect.isTrue (listensToKeys "document.addEventListener (\"keydown\", handler)") "Gegenbeweis: mit Leerzeichen erkannt"
            Expect.isTrue (listensToKeys "document.addEventListener(\"keydown\", handler)") "Gegenbeweis: ohne Leerzeichen erkannt"
            Expect.isFalse (listensToKeys "document.addEventListener (\"keyup\", handler)") "Gegenbeweis: andere Ereignisse zählen nicht"
            let clientDir = Path.Combine(repoRoot, "src", "Client")
            let listeners =
                Directory.GetFiles(clientDir, "*.fs", SearchOption.AllDirectories)
                |> Array.filter (fun f -> listensToKeys (File.ReadAllText f))
                |> Array.map (fun f -> Path.GetRelativePath(clientDir, f).Replace('\\', '/'))
                |> Array.sort
            // categorization-n3sxw: die Seite „Regeln“ hört nur, solange sie offen ist; die Tasten der Buchungen hängen
            // dann nicht im DOM.
            // design-system-gcpws: die Budget-Seite, Kategorien und Targets prüfen hängen über `PageKeys.OnDocument` am Dokument.
            // design-system-m4e7q: `Modal` merkt sich in der Capture-Phase nur, ob zuletzt ein Esc kam (Rücksprung auf den
            // Auslöser), und nimmt keine Taste.
            Expect.equal
                listeners
                [| "Components/Ledger/View.fs"; "Components/Rules/View.fs"; "DesignSystem/Modal.fs"; "DesignSystem/PageKeys.fs" |]
                "die einzigen Dokument-Handler"
            // Wer `PageKeys.OnDocument` einhängt, hört ebenfalls am Dokument, ohne `addEventListener` im eigenen Text.
            let usesPageKeys (text: string) = text.Contains "OnDocument"
            Expect.isTrue (usesPageKeys "PageKeys.OnDocument onEscape") "Gegenbeweis: qualifizierter Aufruf erkannt"
            Expect.isTrue (usesPageKeys "OnDocument onKey") "Gegenbeweis: Aufruf nach open erkannt"
            Expect.isFalse (usesPageKeys "PageKeys.focusOf selector target") "Gegenbeweis: andere Funktionen aus PageKeys zählen nicht"
            let pageKeysUsers =
                Directory.GetFiles(clientDir, "*.fs", SearchOption.AllDirectories)
                |> Array.map (fun f -> Path.GetRelativePath(clientDir, f).Replace('\\', '/'), File.ReadAllText f)
                |> Array.filter (fun (path, text) -> path <> "DesignSystem/PageKeys.fs" && usesPageKeys text)
                |> Array.map fst
                |> Array.sort
            // design-system-m4e7q: `Modal` nimmt nur Esc, und nur, wenn kein Handler davor es genommen hat.
            // budgeting-rp097: die Reports hören nur bei offenem Panel und nehmen nur Esc (`drillEscapeTarget`).
            // budgeting-s0shb: die Ausgabenentwicklung hört nur mit offenem Menü oder offenen Einzelheiten und nimmt nur Esc
            // (`escapeTarget`).
            // factsheets-rxszj: die Steckbriefe hören nur mit gewähltem Steckbrief oder offenem Formular und nehmen nur Esc.
            // budgeting-hv4t8: die Erklärung zur Überziehung hört nur, solange ihr Popover offen ist, und nimmt nur Esc, und
            // nur, wenn niemand die Taste schon genommen hat; die Budget-Seite lässt Esc dann liegen (`LayerOpen`).
            // ledger-qj7tk: der Tab „Positionen“ hört nur, solange er offen ist; die Tasten der Buchungen hängen dann
            // nicht im DOM (`positionKeys` statt `KeyboardNavigation`).
            Expect.equal
                pageKeysUsers
                [| "Components/Budget/CategoriesView.fs"
                   "Components/Budget/TargetCheckView.fs"
                   "Components/Budget/View.fs"
                   "Components/Factsheets/View.fs"
                   "Components/Ledger/View.fs"
                   "Components/Reports/TrendView.fs"
                   "Components/Reports/View.fs"
                   "DesignSystem/Explanation.fs"
                   "DesignSystem/Modal.fs" |]
                "die einzigen Nutzer von PageKeys.OnDocument"

        // ledger-hg5m5, Bug: Am PC steht das Regel-Formular im Detail-Panel. Hatte ein Segment im Formular den Fokus
        // (ein Knopf, kein Feld), wechselte ↑↓/J/K die Buchung und der Entwurf war weg, g/G setzte den Prüfvermerk
        // der verdeckten Zeile, Esc schloss Detail samt Formular statt einer Stufe.
        testCase "über dem offenen Regel-Formular wirken die Tasten der Liste nicht, Esc führt zur Buchung zurück" <| fun () ->
            for k in [ "ArrowDown"; "ArrowUp"; "j"; "k"; "g"; "G"; "Enter"; " " ] do
                Expect.isNone (ledgerKeyFor true "BODY" false false false false false k) $"{k} bei offenem Formular"
                Expect.isNone (ledgerKeyFor true "DIV" false false false false false k) $"{k} auf dem Segment"
            Expect.equal (ledgerKeyFor true "BUTTON" false false false false false "Escape") (Some EntryFormBack) "Esc auf einem Segment"
            Expect.equal (ledgerKeyFor true "INPUT" false false false false false "Escape") (Some EntryFormBack) "Esc im Feld des Formulars"
            Expect.isNone (ledgerKeyFor true "BODY" false false true false false "Escape") "Esc mit Strg oder Meta"

        testCase "ohne Regel-Formular gelten die Tasten der Liste unverändert" <| fun () ->
            Expect.equal (ledgerKeyFor false "BODY" false false false false false "ArrowDown") (Some (PageAction (MoveFocus 1))) "Pfeil ab"
            Expect.equal (ledgerKeyFor false "BODY" false false false false false "g") (Some (PageAction (ReviewKeyPressed Reviewed))) "g"
            Expect.equal (ledgerKeyFor false "BUTTON" false false false false false "Escape") (Some (PageAction EscapePressed)) "Esc"
            Expect.equal (ledgerKeyFor false "INPUT" false false false false false "Escape") (Some (PageAction EscapePressedInField)) "Esc im Feld"
    ]

// design-system-gcpws: das Kassenbuch bildet seine eigenen Tasten (J/K, G, L, Enter, Leertaste) vor der gemeinsamen
// Regel ab; alles andere folgt `ListKeys.actionFor` und damit dem Orakel aus §7.8 (`ListKeysTests.oracle`).
[<Tests>]
let commonRuleTests =
    let own = [ "j"; "J"; "k"; "K"; "g"; "G"; "l"; "L"; "Enter"; " " ]
    let expectedFor (focus: ListKeys.Focus) (action: ListKeys.Action) : Msg option =
        match action with
        | ListKeys.FirstRow | ListKeys.StepRow ListKeys.Forward -> Some (MoveFocus 1)
        | ListKeys.LastRow | ListKeys.StepRow ListKeys.Backward -> Some (MoveFocus -1)
        | ListKeys.ExtendSelection ListKeys.Forward -> Some (ExtendSelection 1)
        | ListKeys.ExtendSelection ListKeys.Backward -> Some (ExtendSelection -1)
        | ListKeys.FocusSearch -> Some FocusSearch
        | ListKeys.ClosePanel | ListKeys.ClearSelection ->
            Some (if focus = ListKeys.InTextField then EscapePressedInField else EscapePressed)
        | _ -> None
    testList "Kassenbuch: Tasten nach der gemeinsamen Regel" [
        testCase "jede Taste außer den eigenen folgt der gemeinsamen Regel, mit Mehrfachauswahl und ohne Tippen in die Suche" <| fun () ->
            let mismatches =
                [ for tag in [ "BODY"; "INPUT"; "BUTTON"; "TEXTAREA" ] do
                    for inSearch in [ false; true ] do
                        for ctrlOrMeta in [ false; true ] do
                            for alt in [ false; true ] do
                                for shift in [ false; true ] do
                                    for key in ListKeysTests.keys do
                                        let command = ctrlOrMeta || alt
                                        let focus =
                                            if inSearch then ListKeys.InSearch
                                            elif tag = "INPUT" || tag = "TEXTAREA" then ListKeys.InTextField
                                            else ListKeys.Elsewhere
                                        let isOwn = not command && focus = ListKeys.Elsewhere && List.contains key own
                                        if not isOwn then
                                            let expected =
                                                expectedFor focus (
                                                    ListKeysTests.oracle
                                                        { MultiSelect = true; Tabs = false; Search = true; TypeToSearch = false }
                                                        { Key = key; Focus = focus; Command = command; Shift = shift; Handled = false
                                                          LayerOpen = false; RowSelected = true; PanelOpen = true; SelectionActive = true }
                                                )
                                            let actual = keyCommandFor tag false inSearch ctrlOrMeta alt shift key
                                            if actual <> expected then tag, inSearch, ctrlOrMeta, alt, shift, key, actual, expected ]
            Expect.isEmpty (List.truncate 5 mismatches) $"{List.length mismatches} Abweichungen"

        // design-system-gcpws: „Neue Buchung“ im Panel schloss mit Esc nicht, die Kette kannte das Formular nicht.
        testCase "Esc schließt „Neue Buchung“ im Panel, eine offene Auswahl darin zuerst" <| fun () ->
            let opened = modelWith (rows 3) |> step OpenCapture
            Expect.isSome opened.Capture "Formular offen"
            let picking = opened |> step (OpenCapturePicker Components.Ledger.Capture.CaptureAccountPicker)
            let first = picking |> step EscapePressed
            Expect.isSome first.Capture "die Auswahl schließt zuerst, das Formular bleibt"
            Expect.isNone (first.Capture |> Option.bind (fun c -> c.Picker)) "Auswahl zu"
            Expect.isNone (first |> step EscapePressed).Capture "dann schließt das Formular"

        // Review 2026-11-15 zu design-system-gcpws: Esc im Betrag verwarf „Neue Buchung“ samt Entwurf ohne Rückfrage.
        // Roman: erst das Feld verlassen, dann das Formular.
        testCase "Esc im Feld lässt „Neue Buchung“ offen, erst das nächste Esc schließt sie" <| fun () ->
            let opened = modelWith (rows 3) |> step OpenCapture
            let fromField, sent = run EscapePressedInField opened
            Expect.isSome fromField.Capture "kaputt-Szenario: Esc im Feld schließt das Formular nicht"
            Expect.equal sent [ BlurFocusedField ] "es verlässt nur das Feld"
            Expect.isNone (fromField |> step EscapePressed).Capture "intakt: Esc außerhalb des Felds schließt es"
            // Eine offene Auswahl im Formular schließt Esc auch aus ihrem Suchfeld.
            let picking = opened |> step (OpenCapturePicker Components.Ledger.Capture.CaptureAccountPicker)
            let closedPicker = picking |> step EscapePressedInField
            Expect.isSome closedPicker.Capture "Formular bleibt"
            Expect.isNone (closedPicker.Capture |> Option.bind (fun c -> c.Picker)) "Auswahl zu"
            // Ohne „Neue Buchung“ schließt Esc aus einem Feld weiter das Detail (ADR 0096).
            let detail = modelWith (rows 3) |> step (OpenDetail (entry 1 true))
            Expect.isNone (detail |> step EscapePressedInField).DetailFor "Detail zu"
    ]

[<Tests>]
let viewTests =
    testList "Tastaturfokus: Darstellung (ledger-rjb8w)" [

        testCase "die Fokuszeile trägt ein Merkmal, andere Zeilen nicht" <| fun () ->
            let focused = Table.rowClass { Table.defaultRowProps with IsFocused = true }
            let other = Table.rowClass Table.defaultRowProps
            Expect.stringContains focused "bg-surface-hover" "Grund der Fokuszeile"
            Expect.isFalse (other.Contains "bg-surface-hover") "andere Zeilen ohne Grund"

        testCase "der Tastaturhinweis steht nur mit Zeilen und ohne Auswahl da" <| fun () ->
            let model = modelWith (rows 2)
            Expect.isTrue (Components.Ledger.View.keyboardHintVisible model) "mit Zeilen"
            Expect.isFalse (Components.Ledger.View.keyboardHintVisible { model with Selection = Picked (Set.singleton (idOf 1)) }) "mit Auswahl"
            Expect.isFalse (Components.Ledger.View.keyboardHintVisible { model with Entries = Success [] }) "ohne Zeilen"
    ]

[<Tests>]
let selectionRulesTests =
    testList "Auswahl nach ADR 0053 (ledger-w4vte)" [

        testCase "Leertaste nimmt die markierte Zeile in die Auswahl, setzt den Anker, ein zweites Mal heraus" <| fun () ->
            let marked = modelWith (rows 3) |> focusOn 2
            let on = step ToggleFocusedSelected marked
            Expect.equal on.Selection (Picked (Set.singleton (idOf 2))) "gewählt"
            Expect.equal on.SelectionAnchor (Some (idOf 2)) "Anker"
            let off = step ToggleFocusedSelected on
            Expect.isFalse (isSelected off.Selection (idOf 2)) "heraus"

        testCase "Leertaste ohne markierte Zeile ändert nichts" <| fun () ->
            let model = modelWith (rows 3)
            Expect.equal (step ToggleFocusedSelected model) model "unverändert"

        testCase "Leertaste bei offenem Popover oder Sheet ändert nichts" <| fun () ->
            let marked = modelWith (rows 3) |> focusOn 1
            let withPopover = { marked with OpenPopover = Some CategoryChip }
            Expect.equal (step ToggleFocusedSelected withPopover) withPopover "Popover"
            let withSheet =
                { marked with DetailForm = DetailSheet }
                |> step (OpenDetail (entry 1 true))
            Expect.isSome withSheet.DetailFor "Sheet steht"
            Expect.equal (step ToggleFocusedSelected withSheet) withSheet "Sheet"

        testCase "bei offenem Panel wirkt die Leertaste, das Panel zeigt die eine gewählte Buchung" <| fun () ->
            // ledger-cnaz3 (ADR 0087 Punkt 17): bei genau einer gewählten Buchung zeigt das Panel ihr Detail.
            let opened = { modelWith (rows 3) with DetailForm = DetailPanel } |> step (OpenDetail (entry 1 true))
            let model = step ToggleFocusedSelected opened
            Expect.isTrue (isSelected model.Selection (idOf 1)) "gewählt"
            Expect.equal (model.DetailFor |> Option.map (fun d -> d.Id)) (Some (idOf 1)) "Panel bleibt bei der Buchung"

        testCase "jeder Weg, der die Auswahl beginnt, schließt ein offenes Sheet; das Panel zeigt eine gewählte Buchung oder schließt" <| fun () ->
            let ways : (string * Msg) list =
                [ "Kästchen", ClickRowCheckbox (idOf 2, false)
                  "Umschalt-Klick", ClickRowCheckbox (idOf 2, true)
                  "Leertaste", ToggleFocusedSelected
                  "Kopfzeile", ToggleHeaderCheckbox
                  "Alle", ToggleSelectAll
                  "langes Drücken", StartSelectionMode (idOf 2) ]
            for form in [ DetailPanel; DetailSheet ] do
                // Bei offenem Sheet gehört die Tastatur dem Sheet: die Leertaste wirkt dort nicht.
                for name, msg in ways |> List.filter (fun (n, _) -> not (form = DetailSheet && n = "Leertaste")) do
                    let opened = { modelWith (rows 3) with DetailForm = form } |> step (OpenDetail (entry 1 true))
                    Expect.isSome opened.DetailFor $"{name}: Detail steht vorher"
                    let model = step msg opened
                    // Am PC (Panel, ledger-cnaz3): genau eine gewählte Buchung steht im Panel, ab zwei schließt es.
                    match form, singleSelectedEntry model with
                    | DetailPanel, Some selected when not model.SelectionMode ->
                        Expect.equal (model.DetailFor |> Option.map (fun d -> d.Id)) (Some selected.Id) $"{name} ({form}): Detail der gewählten"
                    | _ ->
                        Expect.isNone model.DetailFor $"{name} ({form}): Detail zu"
                        Expect.equal model.History NotAsked $"{name} ({form}): Historie leer"

        testCase "ein Schritt, der die Auswahl nicht von leer auf nicht leer ändert, lässt das Detail stehen" <| fun () ->
            let opened = { modelWith (rows 3) with DetailForm = DetailPanel } |> step (OpenDetail (entry 1 true))
            Expect.isSome (step ClearSelection opened).DetailFor "ClearSelection auf leerer Auswahl"
            // Abwählen: das Detail ist hier von Hand wieder offen, die Auswahl schrumpft nur.
            let two = { opened with Selection = Picked (Set [ idOf 1; idOf 2 ]) }
            Expect.isSome (step (ClickRowCheckbox (idOf 1, false)) two).DetailFor "Abwählen mit Rest"
            let one = { opened with Selection = Picked (Set.singleton (idOf 1)) }
            Expect.isSome (step (ClickRowCheckbox (idOf 1, false)) one).DetailFor "Abwählen der letzten"
            // Eine Auswahl, die schon stand, lässt ein Detail ebenfalls stehen.
            Expect.isSome (step (ClickRowCheckbox (idOf 2, false)) two).DetailFor "Hinzuwählen"

        testCase "mit nicht leerer Auswahl öffnet ein Klick auf die Zeile kein Detail und markiert nur" <| fun () ->
            let selecting = { modelWith (rows 3) with Selection = Picked (Set.singleton (idOf 1)) }
            let model, sent = run (OpenDetail (entry 3 true)) selecting
            Expect.isNone model.DetailFor "kein Detail"
            Expect.isEmpty sent "kein Historie-Abruf"
            Expect.equal model.FocusedRow (Some (idOf 3)) "die Zeile ist markiert"
            Expect.equal model.Selection selecting.Selection "Auswahl unberührt"

        testCase "mit nicht leerer Auswahl öffnet Enter nichts" <| fun () ->
            let selecting = { modelWith (rows 3) with Selection = Picked (Set.singleton (idOf 1)) } |> focusOn 2
            let model, sent = run OpenFocusedDetail selecting
            Expect.isNone model.DetailFor "kein Detail"
            Expect.isEmpty sent "kein Abruf"

        testCase "AllExcept mit allen Ausnahmen zählt als leer: Klick öffnet wieder das Detail" <| fun () ->
            let allOut = { modelWith (rows 2) with Selection = AllExcept (Set [ idOf 1; idOf 2 ]) }
            Expect.isSome (step (OpenDetail (entry 1 true)) allOut).DetailFor "leer, also Detail"

        testCase "Esc-Kette: Popover, dann Detail, dann Auswahl, dann nichts" <| fun () ->
            let opened = { modelWith (rows 3) with DetailForm = DetailPanel } |> step (OpenDetail (entry 1 true))
            // Popover und Auswahl nachträglich: die Auswahl beginnt nicht über den Weg, der das Detail schließt.
            let start =
                { opened with
                    OpenPopover = Some CategoryChip
                    Selection = Picked (Set.singleton (idOf 2))
                    SelectionMode = true }
            let first = step EscapePressed start
            Expect.isNone first.OpenPopover "1. Esc: Popover zu"
            Expect.isSome first.DetailFor "Detail steht noch"
            Expect.equal first.Selection start.Selection "Auswahl steht noch"
            let second = step EscapePressed first
            Expect.isNone second.DetailFor "2. Esc: Detail zu"
            Expect.equal second.Selection start.Selection "Auswahl steht noch"
            let third = step EscapePressed second
            Expect.equal third.Selection NoSelection "3. Esc: Auswahl weg"
            Expect.isFalse third.SelectionMode "Modus aus"
            Expect.equal (step EscapePressed third) third "4. Esc: nichts"

        testCase "Unter 1024 px gehört Esc den Sheets, die die Kette nicht kennt; die Sortierung im Filter-Sheet und der PC bleiben bei der Kette" <| fun () ->
            // design-system-b4k7r: die Seite nahm Esc, Konto, Sortieren und Abrufen blieben offen.
            let closed = modelWith (rows 3)
            let account = { closed with AccountSheetOpen = true }
            let sort = { closed with SortSheetOpen = true }
            let sortInFilter = { sort with FilterSheetOpen = true }
            for name, fetchOpen, model, expected in
                [ "nichts offen", false, closed, false
                  "Konto", false, account, true
                  "Sortieren", false, sort, true
                  "Sortieren im Filter", false, sortInFilter, false
                  "Abrufen", true, closed, true ] do
                Expect.equal (Components.Ledger.State.sheetOwnsEscape false fetchOpen model) expected name
                Expect.isFalse (Components.Ledger.State.sheetOwnsEscape true fetchOpen model) $"{name}, ab 1024 px"

        testCase "Esc hebt auch eine Auswahl am PC ohne Modus auf" <| fun () ->
            let selecting = { modelWith (rows 3) with Selection = Picked (Set.singleton (idOf 1)) }
            Expect.equal (step EscapePressed selecting).Selection NoSelection "aufgehoben"

        testCase "Tastenleiste steht ohne Auswahl, mit Auswahl ist sie aus" <| fun () ->
            // ledger-cnaz3: Prototyp Version 17 `.keys`. Der Text eines Eintrags fasst „⇧ + G“ zu „⇧+G“ zusammen.
            let text =
                Client.DesignSystem.ReviewCard.keyHintText
                    [ Client.DesignSystem.ReviewCard.HintKey "⇧"
                      Client.DesignSystem.ReviewCard.HintWord "+"
                      Client.DesignSystem.ReviewCard.HintKey "G"
                      Client.DesignSystem.ReviewCard.HintWord "ungeprüft" ]
            Expect.equal text "⇧+G ungeprüft" "Taste mit Umschalt ohne Leerzeichen um das Plus"
            let model = modelWith (rows 2)
            Expect.isTrue (Components.Ledger.View.keyboardHintVisible model) "ohne Auswahl steht sie"
            let selecting = { model with Selection = Picked (Set.singleton (idOf 1)) }
            Expect.isFalse (Components.Ledger.View.keyboardHintVisible selecting) "mit Auswahl ersetzt die Leiste den Hinweis"

        // ledger-dxxj7 (Skizze „Kassenbuch am PC“): zu nur die kurze Zeile, „Alle Kürzel“ klappt die übrigen auf.
        testCase "Tastenleiste: die kurze Zeile hat die sechs Kürzel der Skizze, die zweite die vier übrigen" <| fun () ->
            let texts items = items |> List.map Client.DesignSystem.ReviewCard.keyHintText
            Expect.equal
                (texts (Components.Ledger.View.keyboardHintShort withLena))
                [ "↑ ↓ J K bewegen"; "Enter Detail"; "G geprüft"; "L Lena fragen"; "Leertaste auswählen"; "/ suchen" ]
                "die kurze Zeile in dieser Folge"
            Expect.contains (texts (Components.Ledger.View.keyboardHintShort withLenaAndMax)) "L fragen" "ab drei Nutzern ohne Namen"
            Expect.equal
                (texts Components.Ledger.View.keyboardHintMore)
                [ "⇧+G ungeprüft"; "⇧+↑ ⇧+↓ Auswahl erweitern"; "Pfeile wirken auch in der Suche"; "Esc schließen" ]
                "die zweite Zeile"

        testCase "Tastenleiste offen nennt jede belegte Taste" <| fun () ->
            // Orakel: die in `ledgerOwnKey` und `keyCommandFor` belegten Tasten, hier von Hand gelistet.
            let bound = [ "↑"; "↓"; "J"; "K"; "Enter"; "G"; "⇧+G"; "L"; "Leertaste"; "⇧+↑"; "⇧+↓"; "/"; "Esc" ]
            let shown =
                Components.Ledger.View.keyboardHintShort withLena @ Components.Ledger.View.keyboardHintMore
                |> List.collect (fun item -> (Client.DesignSystem.ReviewCard.keyHintText item).Split(' ') |> List.ofArray)
                |> Set.ofList
            for key in bound do
                Expect.isTrue (shown.Contains key) $"{key} steht in der offenen Leiste"

        testCase "„Alle Kürzel“ klappt die zweite Zeile auf und zu, nach dem Start ist sie zu" <| fun () ->
            let model = modelWith (rows 2)
            Expect.isFalse model.KeyHintsExpanded "zu nach dem Start"
            let opened = step KeyHintsToggleClicked model
            Expect.isTrue opened.KeyHintsExpanded "auf"
            Expect.isFalse (step KeyHintsToggleClicked opened).KeyHintsExpanded "wieder zu"

        testCase "Handy-Zeile: bei laufender Auswahl ohne Modus kein Wisch" <| fun () ->
            Expect.equal (Components.Ledger.View.mobileRowMode false false true) Components.Ledger.View.MobilePlainRow "kein Wisch bei Auswahl ohne Modus"
    ]
