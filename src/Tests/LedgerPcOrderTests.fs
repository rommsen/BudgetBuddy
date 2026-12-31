module LedgerPcOrderTests

// ledger-cnaz3: das Kassenbuch am PC nach Prototyp Version 17. Rein und ohne Proxy: Tasten L und „/“,
// Umschalt+Pfeil und die Pfeile aus der Suche (`keyCommandFor`), Strg- und Umschalt-Klick, das Panel, das der
// Auswahl folgt, die Zusammenfassung der Auswahl, Kopfzeile und Kopf-Aktionen, die Leiste unten. Was nur der
// Browser zeigt (Kästchen, Panel, Tastenleiste), prüfen `[flow:mehrfachauswahl]` und `[tastatur]` in
// `scripts/ledger-selection.test.mjs` und der Layout-Sweep.

open System
open Expecto
open Shared.Domain
open Types
open Components.Ledger.Types
open Components.Ledger.View

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private entry (n: int) (amount: decimal) : LedgerEntryView =
    LedgerSelectionTests.entryOf n amount true false

let private idOf (n: int) = (entry n 0m).Id

let private rows (count: int) = [ for n in 1..count -> entry n (-10m * decimal n) ]

let private modelWith (loaded: LedgerEntryView list) : Model =
    let model, _ = Components.Ledger.State.init ()
    { model with
        Entries = Success loaded
        NextPage = 1
        TotalCount = List.length loaded
        TotalAmount = eur (loaded |> List.sumBy (fun e -> e.Amount.Amount))
        HasMoreEntries = false
        Users = withLena }

/// Am PC steht das Detail im Panel (die Ansicht meldet es mit `DetailFormChanged`).
let private asPanel (model: Model) = { model with DetailForm = DetailPanel }

/// Ein Schritt ohne die Befehle auszuführen: manche greifen auf das DOM zu (Fokus in die Suche).
let private step (msg: Msg) (model: Model) : Model =
    let model', _, _ = Components.Ledger.State.update msg model
    model'

let private picked (ns: int list) = Picked (ns |> List.map idOf |> Set.ofList)

[<Tests>]
let keyTests =
    testList "Kassenbuch am PC: Tasten" [

        testCase "L fragt den anderen Nutzer, „/“ springt in die Suche" <| fun () ->
            let key k = keyCommandFor "BODY" false false false false false k
            Expect.equal (key "l") (Some AskKeyPressed) "l"
            Expect.equal (key "L") (Some AskKeyPressed) "L"
            Expect.equal (key "/") (Some FocusSearch) "/"
            for tag in [ "INPUT"; "TEXTAREA" ] do
                Expect.isNone (keyCommandFor tag false false false false false "l") $"l im Feld {tag}"
                Expect.isNone (keyCommandFor tag false false false false false "/") $"/ im Feld {tag}"
            Expect.isNone (keyCommandFor "BODY" false false true false false "l") "Strg+L bleibt dem Browser"

        testCase "Umschalt+Pfeil erweitert die Auswahl, ohne Umschalt bewegt er" <| fun () ->
            Expect.equal (keyCommandFor "BODY" false false false false true "ArrowDown") (Some (ExtendSelection 1)) "⇧+↓"
            Expect.equal (keyCommandFor "BODY" false false false false true "ArrowUp") (Some (ExtendSelection -1)) "⇧+↑"
            Expect.equal (keyCommandFor "BODY" false false false false false "ArrowDown") (Some (MoveFocus 1)) "↓"

        testCase "aus der Suche wirken nur die Pfeile und Esc, jede andere Taste gehört dem Feld" <| fun () ->
            let inSearch shift k = keyCommandFor "INPUT" false true false false shift k
            Expect.equal (inSearch false "ArrowDown") (Some (MoveFocus 1)) "↓"
            Expect.equal (inSearch false "ArrowUp") (Some (MoveFocus -1)) "↑"
            Expect.equal (inSearch true "ArrowDown") (Some (ExtendSelection 1)) "⇧+↓"
            for k in [ "g"; "G"; "l"; "j"; "k"; "/"; " "; "Enter"; "a" ] do
                Expect.isNone (inSearch false k) $"{k} schreibt in die Suche"
            // design-system-gcpws (§7.8 Punkt 6): Esc schließt eine Stufe auch aus der Suche.
            Expect.equal (inSearch false "Escape") (Some EscapePressed) "Esc"
            Expect.isNone (keyCommandFor "INPUT" false true true false false "ArrowDown") "Strg+↓ bleibt dem Feld"
            Expect.isNone (keyCommandFor "INPUT" false false false false false "ArrowDown") "in einem anderen Feld nichts"

        testCase "die Taste L fragt Lena für die markierte Zeile, mit Auswahl für die Auswahl" <| fun () ->
            let focused = { modelWith (rows 3) with FocusedRow = Some (idOf 2) }
            let asked = step AskKeyPressed focused
            Expect.equal (asked.QuestionRows |> Map.tryFind (idOf 2)) (Some QuestionSending) "die markierte Zeile wird gefragt"
            let selecting = { focused with Selection = picked [ 1; 3 ] }
            let batch = step AskKeyPressed selecting
            Expect.equal batch.BatchRunning (Some QuestionBatchRun) "die Auswahl wird gefragt"
            Expect.isTrue (Map.isEmpty batch.QuestionRows) "nicht die markierte Zeile"

        testCase "L nimmt keine Frage zurück und tut ohne Markierung nichts" <| fun () ->
            let asked = { modelWith [ { entry 1 -10m with OpenQuestion = Some (toLena (idOf 1)) } ] with FocusedRow = Some (idOf 1) }
            Expect.isTrue (Map.isEmpty (step AskKeyPressed asked).QuestionRows) "schon gefragt: nichts"
            Expect.equal (step AskKeyPressed (modelWith (rows 2))) (modelWith (rows 2)) "ohne Markierung nichts"

        // Ab drei Nutzern folgt die Taste dem Knopf „Fragen“: sie öffnet die Auswahl, statt jemanden zu fragen (ledger-p2hd0).
        testCase "ab drei Nutzern öffnet L die Auswahl, für die markierte Zeile im Detail, mit Auswahl in der Leiste" <| fun () ->
            let focused = { modelWith (rows 3) with Users = withLenaAndMax; FocusedRow = Some (idOf 2) } |> asPanel
            let opened = step AskKeyPressed focused
            Expect.equal (opened.DetailFor |> Option.map (fun e -> e.Id)) (Some (idOf 2)) "Detail der markierten Zeile"
            Expect.equal opened.AskMenu (Some AskMenuInDetail) "Auswahl im Detail offen"
            Expect.isTrue (Map.isEmpty opened.QuestionRows) "noch niemand gefragt"
            Expect.isNone (step AskKeyPressed opened).AskMenu "L schließt sie wieder"
            Expect.isNone (step (OpenDetail (entry 3 -30m)) opened).AskMenu "eine andere Buchung schließt sie"
            Expect.isNone (step CloseDetail opened).AskMenu "das Schließen des Details auch"
            let selecting = step AskKeyPressed { focused with Selection = picked [ 1; 3 ] }
            Expect.equal (selecting.AskMenu, selecting.BatchRunning) (Some AskMenuInSelection, None) "Auswahl der Leiste offen"
            Expect.isNone (step ClearSelection selecting).AskMenu "ohne Auswahl der Buchungen ist sie zu"
            let asked = step (StartQuestionBatch (BatchAsk maxUser)) selecting
            Expect.equal (asked.AskMenu, asked.BatchRunning) (None, Some QuestionBatchRun) "die Wahl fragt und schließt"

        // Bug aus dem Review zu ledger-p2hd0: mit offener Auswahl wanderte die Markierung dahinter weiter, G prüfte die Zeile.
        testCase "die offene Auswahl „Fragen“ hält die Listentasten an, nur L schließt sie" <| fun () ->
            let focused = { modelWith (rows 3) with Users = withLenaAndMax; FocusedRow = Some (idOf 2) } |> asPanel
            for place, opened in
                [ "Detail", step AskKeyPressed focused
                  "Leiste", step AskKeyPressed { focused with Selection = picked [ 1; 3 ] } ] do
                Expect.isSome opened.AskMenu place
                for name, key in
                    [ "J", MoveFocus 1; "K", MoveFocus -1; "G", ReviewKeyPressed Reviewed; "Enter", OpenFocusedDetail
                      "Leertaste", ToggleFocusedSelected; "Umschalt-Pfeil", ExtendSelection 1 ] do
                    Expect.equal (step key opened) opened $"{place}: {name}"
                Expect.isNone (step AskKeyPressed opened).AskMenu $"{place}: L schließt"

        // Bug aus dem Review zu ledger-p2hd0: der Knopf ist während eines Sammelaufrufs gesperrt, L öffnete trotzdem.
        testCase "bei laufendem Sammelaufruf öffnet L die Auswahl nicht" <| fun () ->
            let selecting = { modelWith (rows 3) with Users = withLenaAndMax; Selection = picked [ 1; 3 ] }
            for run in [ CategoryBatchRun; QuestionBatchRun ] do
                let running = { selecting with BatchRunning = Some run }
                Expect.equal (step AskKeyPressed running) running $"{run}"

        // Bug aus dem Review zu ledger-cnaz3: ohne Lena-Farbe oder auf einer gesperrten Zeile verwarf L still. Der Knopf
        // nennt den Grund, die Taste jetzt auch, als Rückmeldung.
        testCase "L meldet den Grund, wenn „fragen“ gesperrt ist" <| fun () ->
            let reasonOf (model: Model) =
                let model', _, external = Components.Ledger.State.update AskKeyPressed model
                Expect.isTrue (Map.isEmpty model'.QuestionRows) "nichts gesendet"
                Expect.isNone model'.BatchRunning "kein Sammelaufruf"
                match external with
                | ShowToast (text, _) -> Some text
                | _ -> None
            let noUsers = { modelWith (rows 2) with Users = noQuestionUsers; FocusedRow = Some (idOf 1) }
            Expect.equal (reasonOf noUsers) (Some questionUsersMissingReason) "Zeile ohne Nutzer"
            Expect.equal (reasonOf { noUsers with Selection = picked [ 1; 2 ] }) (Some questionUsersMissingReason) "Auswahl ohne Nutzer"
            let deleted = modelWith [ { entry 1 -10m with Removal = Some RemovedDeleted } ]
            Expect.equal (reasonOf { deleted with FocusedRow = Some (idOf 1) }) (Some (questionRemovedReason RemovedDeleted)) "gelöscht"
            let _, _, fine = Components.Ledger.State.update AskKeyPressed { modelWith (rows 2) with FocusedRow = Some (idOf 1) }
            Expect.equal fine NoOp "frei keine Meldung"

        // Den Fokus in die Suche setzt ein DOM-Effekt, den .NET nicht ausführen kann; hier nur die Sperre (§7.8 Punkt 6).
        testCase "„/“ bei offenem Popover setzt keinen Befehl ab" <| fun () ->
            let blockedModel = { modelWith (rows 2) with OpenPopover = Some DateChip }
            let model, blocked, external = Components.Ledger.State.update FocusSearch blockedModel
            Expect.isEmpty blocked "das Popover hat die Tasten"
            Expect.equal model blockedModel "nichts ändert sich"
            Expect.equal external NoOp "keine Rückmeldung"
    ]

[<Tests>]
let selectionTests =
    testList "Kassenbuch am PC: Strg-, Umschalt-Klick und Umschalt+Pfeil (§7.7)" [

        testCase "ein Klick ohne Taste öffnet das Detail, Strg/Cmd und Umschalt wählen" <| fun () ->
            let e = entry 2 -20m
            let click = Components.Ledger.State.rowClickMsg None false (fun _ -> CloseDetail) e
            Expect.equal (click { CtrlOrMeta = false; Shift = false }) (OpenDetail e) "ohne Taste"
            Expect.equal (click { CtrlOrMeta = true; Shift = false }) (ClickRowWithModifier (e.Id, ToggleRow)) "Strg/Cmd"
            Expect.equal (click { CtrlOrMeta = false; Shift = true }) (ClickRowWithModifier (e.Id, RangeToRow)) "Umschalt"
            Expect.equal (click { CtrlOrMeta = true; Shift = true }) (ClickRowWithModifier (e.Id, ToggleRow)) "beide: Strg gewinnt"

        // ledger-dxxj7: ein zweiter Klick ohne Taste auf die Zeile, deren Detail im Panel offen ist, schickt den
        // Schließschritt wie „‹ Übersicht“ und ✕.
        testCase "Klick auf die offene Zeile schließt, eine andere öffnet, Strg/Cmd und Umschalt wählen weiter" <| fun () ->
            let e = entry 2 -20m
            let other = entry 3 -30m
            let closeStep (x: LedgerEntryView) = if x.Id = e.Id then CancelMemoEdit else OpenDetail x
            let plain = ({ CtrlOrMeta = false; Shift = false }: Client.DesignSystem.Table.RowClickKeys)
            Expect.equal (Components.Ledger.State.rowClickMsg (Some e.Id) false closeStep e plain) CancelMemoEdit "offene Zeile: der Schließschritt"
            Expect.equal (Components.Ledger.State.rowClickMsg (Some e.Id) false closeStep other plain) (OpenDetail other) "andere Zeile öffnet"
            Expect.equal
                (Components.Ledger.State.rowClickMsg (Some e.Id) false closeStep e { CtrlOrMeta = true; Shift = false })
                (ClickRowWithModifier (e.Id, ToggleRow))
                "Strg/Cmd wählt"
            Expect.equal
                (Components.Ledger.State.rowClickMsg (Some e.Id) false closeStep e { CtrlOrMeta = false; Shift = true })
                (ClickRowWithModifier (e.Id, RangeToRow))
                "Umschalt wählt"
            Expect.equal (Components.Ledger.State.rowClickMsg (Some e.Id) true closeStep e plain) (OpenDetail e) "bei laufender Auswahl kein Schließen"

        testCase "Ein zweiter Klick auf die offene Zeile schließt das Detail, das Panel zeigt die Übersicht" <| fun () ->
            let model = modelWith (rows 3) |> asPanel |> step (OpenDetail (entry 2 -20m))
            Expect.equal (model.DetailFor |> Option.map (fun d -> d.Id)) (Some (idOf 2)) "offen"
            let plain = ({ CtrlOrMeta = false; Shift = false }: Client.DesignSystem.Table.RowClickKeys)
            let clicked = step (EntryRowClicked (entry 2 -20m, plain)) model
            Expect.isNone clicked.DetailFor "zu"
            Expect.equal (panelContentFor clicked) PanelEmpty "Übersicht im Panel"
            // Mit offenem Memo ist der erste Schritt das Memo, wie beim ✕.
            let memo = { model with MemoEdit = Some { MemoEntryId = idOf 2; MemoDraft = "" } }
            let memoClicked = step (EntryRowClicked (entry 2 -20m, plain)) memo
            Expect.isNone memoClicked.MemoEdit "das Memo ist zu"
            Expect.equal (memoClicked.DetailFor |> Option.map (fun d -> d.Id)) (Some (idOf 2)) "das Detail bleibt"
            // Im Sheet (Kompaktliste ohne Panel) bleibt es beim Öffnen.
            let sheet = step (EntryRowClicked (entry 2 -20m, plain)) { model with DetailForm = DetailSheet }
            Expect.equal (sheet.DetailFor |> Option.map (fun d -> d.Id)) (Some (idOf 2)) "Sheet bleibt offen"
            // Bei laufender Auswahl setzt der Klick nur die Fokuszeile.
            let selecting = { model with Selection = picked [ 3 ] }
            Expect.equal (Components.Ledger.State.rowClickFor selecting (entry 2 -20m) plain) (OpenDetail (entry 2 -20m)) "Auswahl"

        // ledger-dxxj7: im Durchgehen hält das Detail die Karte (`DetailFor`), ein Klick auf ihre Zeile schließt nichts.
        testCase "Im Durchgehen öffnet ein Klick auf die Zeile der Karte das Detail, statt es zu schließen" <| fun () ->
            let model = modelWith (rows 3) |> asPanel |> step (OpenDetail (entry 2 -20m))
            let reviewing = { model with Review = Some { Components.Ledger.Types.reviewStarting with Queue = Success [ idOf 2 ] } }
            let plain = ({ CtrlOrMeta = false; Shift = false }: Client.DesignSystem.Table.RowClickKeys)
            Expect.equal (Components.Ledger.State.rowClickFor reviewing (entry 2 -20m) plain) (OpenDetail (entry 2 -20m)) "kein Schließschritt"

        testCase "Enter auf der offenen Zeile lässt das Detail offen" <| fun () ->
            let model = { (modelWith (rows 3) |> asPanel |> step (OpenDetail (entry 2 -20m))) with FocusedRow = Some (idOf 2) }
            let after = step OpenFocusedDetail model
            Expect.equal (after.DetailFor |> Option.map (fun d -> d.Id)) (Some (idOf 2)) "bleibt offen"

        testCase "Strg-Klick nimmt eine Zeile in die Auswahl und wieder heraus" <| fun () ->
            let one = modelWith (rows 4) |> step (ClickRowWithModifier (idOf 2, ToggleRow))
            Expect.equal one.Selection (picked [ 2 ]) "dazu"
            let two = one |> step (ClickRowWithModifier (idOf 4, ToggleRow))
            Expect.equal two.Selection (picked [ 2; 4 ]) "einzeln, keine Spanne"
            Expect.equal (two |> step (ClickRowWithModifier (idOf 2, ToggleRow))).Selection (picked [ 4 ]) "heraus"

        testCase "Umschalt-Klick wählt den Bereich ab der zuletzt gewählten Zeile" <| fun () ->
            let model = modelWith (rows 5) |> step (ClickRowWithModifier (idOf 2, ToggleRow)) |> step (ClickRowWithModifier (idOf 4, RangeToRow))
            Expect.equal model.Selection (picked [ 2; 3; 4 ]) "2 bis 4"
            Expect.equal model.SelectionAnchor (Some (idOf 2)) "der Anker bleibt"
            let back = model |> step (ClickRowWithModifier (idOf 1, RangeToRow))
            Expect.equal back.Selection (picked [ 1; 2; 3; 4 ]) "auch nach oben"

        testCase "Umschalt-Klick ohne Anker wählt nur die Zeile" <| fun () ->
            let model = modelWith (rows 3) |> step (ClickRowWithModifier (idOf 3, RangeToRow))
            Expect.equal model.Selection (picked [ 3 ]) "nur die Zeile"

        testCase "ist eine Buchung im Panel offen, nimmt Strg-Klick sie mit in die Auswahl" <| fun () ->
            let opened = modelWith (rows 4) |> asPanel |> step (OpenDetail (entry 1 -10m))
            let model = opened |> step (ClickRowWithModifier (idOf 3, ToggleRow))
            Expect.equal model.Selection (picked [ 1; 3 ]) "offene und geklickte Zeile"
            let range = opened |> step (ClickRowWithModifier (idOf 3, RangeToRow))
            Expect.equal range.Selection (picked [ 1; 2; 3 ]) "Bereich ab der offenen Zeile"

        testCase "Umschalt+↓ nimmt die markierte und die nächste Zeile in die Auswahl" <| fun () ->
            let start = { modelWith (rows 4) with FocusedRow = Some (idOf 1) }
            let once = step (ExtendSelection 1) start
            Expect.equal once.Selection (picked [ 1; 2 ]) "1 und 2"
            Expect.equal once.FocusedRow (Some (idOf 2)) "die Markierung rückt"
            let twice = step (ExtendSelection 1) once
            Expect.equal twice.Selection (picked [ 1; 2; 3 ]) "dazu 3"
            let up = step (ExtendSelection -1) { modelWith (rows 4) with FocusedRow = Some (idOf 3) }
            Expect.equal up.Selection (picked [ 2; 3 ]) "nach oben"

        // Bug aus dem Review zu ledger-cnaz3: stand die Markierung auf einer ausgegrauten Zeile, fand `movedFocus` sie in
        // den wählbaren Zeilen nicht und sprang mit Umschalt+↓ auf die erste Zeile der Liste.
        testCase "Umschalt+↓ auf einer ausgegrauten Zeile wählt die nächste wählbare darunter" <| fun () ->
            let greyed = { modelWith (rows 5) with FilteredOut = Set.ofList [ idOf 3; idOf 4 ]; FocusedRow = Some (idOf 3) }
            let down = step (ExtendSelection 1) greyed
            Expect.equal down.Selection (picked [ 5 ]) "die nächste wählbare, nicht die erste"
            Expect.equal down.FocusedRow (Some (idOf 5)) "die Markierung rückt dorthin"
            let up = step (ExtendSelection -1) greyed
            Expect.equal up.Selection (picked [ 2 ]) "nach oben die nächste wählbare"
            let atEnd = step (ExtendSelection 1) { greyed with FilteredOut = Set.ofList [ idOf 5 ]; FocusedRow = Some (idOf 5) }
            Expect.equal atEnd.Selection NoSelection "darunter keine wählbare: nichts"
            Expect.equal atEnd.FocusedRow (Some (idOf 5)) "die Markierung bleibt"

        testCase "Umschalt+↓ ohne Markierung wählt die erste Zeile, bei offenem Popover nichts" <| fun () ->
            Expect.equal (step (ExtendSelection 1) (modelWith (rows 3))).Selection (picked [ 1 ]) "erste Zeile"
            let blocked = { modelWith (rows 3) with OpenPopover = Some CategoryChip; FocusedRow = Some (idOf 1) }
            Expect.equal (step (ExtendSelection 1) blocked).Selection NoSelection "das Popover hat die Tasten"
    ]

[<Tests>]
let panelTests =
    testList "Kassenbuch am PC: das Panel folgt der Auswahl (ADR 0087 Punkt 17)" [

        testCase "bei genau einer gewählten Buchung zeigt das Panel ihr Detail" <| fun () ->
            let model = modelWith (rows 3) |> asPanel |> step (ClickRowCheckbox (idOf 2, false))
            Expect.equal (model.DetailFor |> Option.map (fun d -> d.Id)) (Some (idOf 2)) "Detail der gewählten"
            Expect.equal (panelContentFor model) PanelDetail "Panel: Detail"
            Expect.equal model.History Loading "die Historie lädt"

        testCase "ab zwei gewählten wird das Panel zur Zusammenfassung, das Detail schließt" <| fun () ->
            let model =
                modelWith (rows 3) |> asPanel |> step (ClickRowCheckbox (idOf 2, false)) |> step (ClickRowCheckbox (idOf 3, false))
            Expect.isNone model.DetailFor "Detail zu"
            Expect.equal (panelContentFor model) PanelSelectionSummary "Zusammenfassung"
            let back = model |> step (ClickRowCheckbox (idOf 3, false))
            Expect.equal (back.DetailFor |> Option.map (fun d -> d.Id)) (Some (idOf 2)) "zurück auf eine: wieder ihr Detail"

        testCase "Esc schließt das Detail der einen gewählten, die Auswahl bleibt" <| fun () ->
            let model = modelWith (rows 3) |> asPanel |> step (ClickRowCheckbox (idOf 2, false)) |> step EscapePressed
            Expect.isNone model.DetailFor "Detail zu"
            Expect.equal model.Selection (picked [ 2 ]) "Auswahl bleibt"
            Expect.equal (panelContentFor model) PanelEmpty "leeres Panel"

        testCase "mit Sheet (unter 1024 px) schließt eine beginnende Auswahl das Detail wie bisher" <| fun () ->
            let opened = modelWith (rows 3) |> step (OpenDetail (entry 1 -10m))
            let model = opened |> step (ClickRowCheckbox (idOf 2, false))
            Expect.isNone model.DetailFor "Detail zu (ADR 0053 Punkt 2 bleibt am Handy)"

        testCase "ohne Auswahl und Detail ist das Panel leer" <| fun () ->
            Expect.equal (panelContentFor (modelWith (rows 2))) PanelEmpty "leer"
    ]

[<Tests>]
let summaryTests =
    testList "Kassenbuch am PC: Zusammenfassung der Auswahl (Prototyp selSummary)" [

        let category (n: int) (name: string) (amount: decimal) (needsReview: bool) =
            { entry n amount with CategoryName = Some name; NeedsReview = needsReview }

        testCase "Summe, Ausgaben, Einnahmen und Anzahl zu prüfen" <| fun () ->
            let summary =
                selectionSummaryOf inBudget [
                    category 1 "Lebensmittel" -42.80m true
                    category 2 "Gehalt" 3950m false
                    category 3 "Lebensmittel" -18.40m true
                ]
            Expect.equal summary.Count 3 "Anzahl"
            Expect.equal summary.Sum 3888.80m "Summe"
            Expect.equal summary.Outflows -61.20m "Ausgaben"
            Expect.equal summary.Inflows 3950m "Einnahmen"
            Expect.equal summary.ToReview 2 "zu prüfen"

        testCase "nach Kategorie: zusammengefasst, von der größten Ausgabe zur größten Einnahme" <| fun () ->
            let summary =
                selectionSummaryOf inBudget [
                    category 1 "Geschenke" -34.99m false
                    category 2 "Lebensmittel" -42.80m false
                    category 3 "Gehalt" 3950m false
                    { entry 4 -18.40m with CategoryName = None }
                    category 5 "Lebensmittel" -8.60m false
                ]
            Expect.equal
                (summary.ByCategory |> List.map (fun l -> l.Label, l.Amount, l.Tone = Client.DesignSystem.MultiSelect.SummaryNeedsYou))
                [ "Lebensmittel", -51.40m, false
                  "Geschenke", -34.99m, false
                  "ohne Kategorie", -18.40m, true
                  "Gehalt", 3950m, false ]
                "Reihenfolge und Summen"

        testCase "eine Split-Buchung geht mit ihren Zeilen ein" <| fun () ->
            let split (target: SplitTarget) (amount: decimal) = { Target = target; Amount = eur amount; Memo = None }
            let catId = YnabCategoryId (Guid.Parse "0195f900-1111-7000-8000-000000000001")
            let otherId = YnabCategoryId (Guid.Parse "0195f900-1111-7000-8000-000000000002")
            let splitEntry =
                { entry 1 -100m with
                    Splits = [ split (ToCategory (catId, "Drogerie")) -60m; split (ToCategory (otherId, "Haushalt")) -30m; split Uncategorized -10m ] }
            let summary = selectionSummaryOf inBudget [ splitEntry; category 2 "Haushalt" -5m false ]
            Expect.equal
                (summary.ByCategory |> List.map (fun l -> l.Label, l.Amount))
                [ "Drogerie", -60m; "Haushalt", -35m; "ohne Kategorie", -10m ]
                "Zeilen statt Buchung"
            Expect.equal summary.Outflows -105m "Ausgaben je Buchung"

        testCase "gelöschte Buchungen zählen, gehen aber in keine Summe ein" <| fun () ->
            let summary = selectionSummaryOf inBudget [ category 1 "Strom" -95m false; { category 2 "Strom" -10m false with Removal = Some RemovedDeleted } ]
            Expect.equal summary.Count 2 "Anzahl"
            Expect.equal summary.Sum -95m "Summe ohne die gelöschte"

        testCase "Kopf und der Satz, wenn nicht alle gewählten geladen sind" <| fun () ->
            Expect.equal (selectionSummaryTitle 3) "3 Buchungen ausgewählt" "Kopf"
            Expect.isNone (selectionPartialNote 3 3) "alle geladen"
            Expect.equal (selectionPartialNote 34 12) (Some "Ausgaben, Einnahmen und Kategorien aus den 12 geladenen Buchungen.") "nur die geladenen"

        testCase "„Frage zurücknehmen“ nur, wenn an einer gewählten Buchung eine Frage an jemand anderen offen ist" <| fun () ->
            let model = modelWith [ entry 1 -1m; { entry 2 -1m with OpenQuestion = Some (toLena (idOf 2)) }; { entry 3 -1m with OpenQuestion = Some (toMe (idOf 3)) } ]
            Expect.isFalse (selectionOffersWithdraw { model with Selection = picked [ 1; 3 ] }) "keine oder an mich"
            Expect.isTrue (selectionOffersWithdraw { model with Selection = picked [ 1; 2 ] }) "eine gefragt"

        // Bug aus dem Review zu ledger-cnaz3: unter „alle“ sah die Zusammenfassung nur die geladenen Buchungen. War die
        // gefragte noch nicht geladen, fehlte „Rückfrage zurücknehmen“, obwohl der Zähler sie kennt.
        testCase "„Frage zurücknehmen“ unter „alle“ auch für eine gefragte, die noch nicht geladen ist" <| fun () ->
            let all = { modelWith (rows 2) with Selection = AllExcept Set.empty; TotalCount = 40 }
            Expect.isTrue (selectionOffersWithdraw { all with QuestionCounts = countsOf [ lenaUser.Id, 1 ] }) "der Zähler kennt eine gefragte"
            Expect.isFalse (selectionOffersWithdraw { all with QuestionCounts = countsOf [ withLena.Me.Value, 2 ] }) "nur Fragen an mich"

        // Bug aus dem Review zu ledger-cnaz3: unter „alle“ lieferte `singleSelectedEntry` nie eine Buchung. Blieb nach
        // dem Abwählen genau eine übrig, zeigte die Leiste eine Buchung, das Panel aber weder Detail noch Zusammenfassung.
        testCase "unter „alle“ mit genau einer übrigen geladenen Buchung ist sie die eine gewählte" <| fun () ->
            let all = { modelWith (rows 3) with Selection = AllExcept (Set.ofList [ idOf 1; idOf 2 ]) }
            Expect.equal (singleSelectedEntry all |> Option.map (fun e -> e.Id)) (Some (idOf 3)) "die übrige"
            Expect.isNone (singleSelectedEntry { all with TotalCount = 5 }) "es fehlen noch nicht geladene"
            let unloaded = { modelWith (rows 3) with Selection = AllExcept (Set.ofList [ idOf 1; idOf 2; idOf 3 ]); TotalCount = 4 }
            Expect.isNone (singleSelectedEntry unloaded) "die eine übrige ist nicht geladen"

        testCase "unter „alle“ zeigt das Panel das Detail, wenn nach dem Abwählen eine übrig bleibt" <| fun () ->
            let all = modelWith (rows 2) |> asPanel |> step ToggleSelectAll
            Expect.equal (panelContentFor all) PanelSelectionSummary "zwei: Zusammenfassung"
            let one = all |> step (ClickRowCheckbox (idOf 1, false))
            Expect.equal (one.DetailFor |> Option.map (fun d -> d.Id)) (Some (idOf 2)) "eine übrig: ihr Detail"
            Expect.equal (panelContentFor one) PanelDetail "Detail im Panel"

        testCase "die gewählten Buchungen kommen aus der Liste, unter AllExcept ohne die Ausnahmen" <| fun () ->
            let model = { modelWith (rows 3) with Selection = AllExcept (Set.singleton (idOf 2)) }
            Expect.equal (selectedEntries model |> List.map (fun e -> e.Id)) [ idOf 1; idOf 3 ] "ohne Ausnahme"
    ]

[<Tests>]
let barTests =
    testList "Kassenbuch am PC: die Leiste unten" [

        testCase "ohne Auswahl die Tastenleiste, bei einer Buchung alle Aktionen, ab zwei nur Anzahl, Summe, Aufheben" <| fun () ->
            let model = modelWith (rows 3)
            Expect.equal (desktopBarFor model) KeysBar "ohne Auswahl"
            Expect.equal (desktopBarFor { model with Selection = picked [ 1 ] }) SingleSelectionBar "eine"
            Expect.equal (desktopBarFor { model with Selection = picked [ 1; 2 ] }) CompactSelectionBar "zwei"
            Expect.equal (desktopBarFor { model with Entries = Success [] }) NoDesktopBar "leere Liste: nichts"
    ]

[<Tests>]
let headerTests =
    testList "Kassenbuch am PC: Kopf" [

        testCase "„n durchgehen“ steht nur bei n > 0, zwischen „Abrufen“ und „+ Buchung“" <| fun () ->
            let pc (actions: LedgerHeaderAction list) =
                actions |> List.filter (fun a -> a <> FetchIcon && a <> RulesIcon)
            Expect.equal
                (pc (headerActionsFor true 4))
                [ RulesCompactButton; RulesButton; FetchButton; ReviewButton 4; CaptureBooking ]
                "Regeln, Abrufen, 4 durchgehen, + Buchung"
            Expect.equal (pc (headerActionsFor true 0)) [ RulesCompactButton; RulesButton; FetchButton; CaptureBooking ] "ohne Zu prüfen kein Knopf"
            Expect.equal (reviewButtonLabel 4) "4 durchgehen" "Text"

        // categorization-eap1c: die Regeln gelten für alle Konten, bei einem Depot ergeben sie keinen Sinn. Solange die Konten
        // laden, ist die Art des gewählten Kontos offen, der Knopf darf nicht kurz an einem Depot aufblitzen.
        testCase "„Regeln“ steht als erste Aktion im Kopf, nur bei einem Wertpapierkonto fehlt es, auf Buchungen wie auf Positionen" <| fun () ->
            let bank = Guid.Parse "0195e900-0000-7000-8000-000000000001"
            let depot = Guid.Parse "0195e900-0000-7000-8000-000000000003"
            let account id kind : LedgerAccountView =
                { Id = id; Name = "Konto"; YnabAccountId = None; Closed = false; Kind = kind; OnBudget = true }
            let loaded = Success { Accounts = [ account bank LedgerBankAccount; account depot LedgerSecuritiesAccount ]; DefaultAccountId = None }
            let actions accounts filter positions =
                let model = { modelWith (rows 1) with Accounts = accounts; SelectedFilter = filter; PositionsShown = positions }
                headerActionsFor (Components.Ledger.State.offersRules model) 0
            // Drei Formen je Breite, alle vor „Abrufen“ (ledger-s7chc).
            let rules = [ RulesIcon; RulesCompactButton; RulesButton ]
            Expect.equal (List.truncate 3 (actions loaded (Some (OneAccount bank)) false)) rules "Bankkonto"
            Expect.equal (List.truncate 3 (actions loaded (Some AllAccounts) false)) rules "Alle im Budget"
            Expect.equal (List.truncate 3 (actions Loading (Some AllAccounts) false)) rules "Alle im Budget, Konten laden"
            for positions in [ false; true ] do
                Expect.equal
                    (actions loaded (Some (OneAccount depot)) positions)
                    [ FetchIcon; FetchButton; CaptureBooking ]
                    $"Depot, Positionen offen: {positions}"
            for accounts in [ NotAsked; Loading; Failure "weg" ] do
                Expect.equal (actions accounts (Some (OneAccount depot)) false) [ FetchIcon; FetchButton; CaptureBooking ] $"Art des Kontos offen: %A{accounts}"

        // Fehler (Review categorization-eap1c): beim Öffnen des Kassenbuchs ist noch nichts gewählt, die gemerkte Sicht löst
        // erst `AccountsLoaded` auf. „Regeln“ stand bis dahin an einem gemerkten Depot.
        testCase "Beim Öffnen gilt für „Regeln“ die gemerkte Sicht, an einem gemerkten Depot blitzt der Knopf nicht auf" <| fun () ->
            let depot = Guid.Parse "0195e900-0000-7000-8000-000000000003"
            let loaded =
                Success
                    { Accounts = [ { Id = depot; Name = "Depot"; YnabAccountId = None; Closed = false; Kind = LedgerSecuritiesAccount; OnBudget = true } ]
                      DefaultAccountId = None }
            let offers accounts remembered =
                Components.Ledger.State.offersRules
                    { modelWith (rows 1) with Accounts = accounts; SelectedFilter = None; RememberedFilter = remembered }
            for accounts in [ NotAsked; Loading; Failure "weg"; loaded ] do
                Expect.isFalse (offers accounts (Some (OneAccount depot))) $"gemerktes Depot: %A{accounts}"
                Expect.isTrue (offers accounts (Some AllAccounts)) $"gemerkt „Alle im Budget“: %A{accounts}"
            Expect.isFalse (offers Loading None) "ohne gemerkte Sicht ist das Standardkonto offen"

        testCase "die Zahl kommt in „Alle Konten“ aus dem Kassenbuch, sonst von der Übersicht" <| fun () ->
            Expect.equal (headerReviewCount false true true 3 7) 3 "Alle Konten, geladen"
            Expect.equal (headerReviewCount false true false 3 7) 7 "Alle Konten, lädt noch"
            Expect.equal (headerReviewCount false false true 1 7) 7 "ein Konto: das ganze Kassenbuch"

        // ledger-qj7tk: auf dem Tab „Positionen“ eines Wertpapierkontos steht kein „n durchgehen“.
        testCase "auf dem Tab „Positionen“ ist die Zahl 0, der Kopf zeigt kein „n durchgehen“" <| fun () ->
            Expect.equal (headerReviewCount true false true 1 7) 0 "Positionen"
            Expect.isFalse
                (headerActionsFor false (headerReviewCount true false true 1 7) |> List.exists (function ReviewButton _ -> true | _ -> false))
                "kein Knopf"

        testCase "die Zeile unter dem Titel: Konto oder Alle im Budget mit der Summe nur der Konten im Budget" <| fun () ->
            let accounts: LedgerAccountView list =
                [ { Id = Guid.Parse "0195e900-0000-7000-8000-000000000001"; Name = "Girokonto"; YnabAccountId = None; Closed = false; Kind = LedgerBankAccount; OnBudget = true }
                  { Id = Guid.Parse "0195e900-0000-7000-8000-000000000002"; Name = "Bar"; YnabAccountId = None; Closed = false; Kind = LedgerBankAccount; OnBudget = true }
                  { Id = Guid.Parse "0195e900-0000-7000-8000-000000000003"; Name = "Direkt-Depot"; YnabAccountId = None; Closed = false; Kind = LedgerSecuritiesAccount; OnBudget = false } ]
            let balances =
                Success [
                    { AccountId = accounts.[0].Id; Balance = eur 2418.07m }
                    { AccountId = accounts.[1].Id; Balance = eur 244.33m }
                    { AccountId = accounts.[2].Id; Balance = eur 18150.40m } ]
            let all = ledgerHeaderLine accounts balances (Some AllAccounts)
            Expect.equal all { Account = "Alle im Budget"; Balance = Some (eur 2662.40m) } "ohne das Konto außerhalb (ledger-qj7tk)"
            let one = ledgerHeaderLine accounts balances (Some (OneAccount accounts.[1].Id))
            Expect.equal one { Account = "Bar"; Balance = Some (eur 244.33m) } "ein Konto"
            let loading = ledgerHeaderLine accounts Loading (Some AllAccounts)
            Expect.isNone loading.Balance "beim Laden kein Saldo"
    ]

[<Tests>]
let filterBarTests =
    testList "Kassenbuch am PC: Filterleiste" [

        testCase "Umschalter mit Zahl, Kategorie mit Namen" <| fun () ->
            let model = { modelWith (rows 1) with NeedsReviewCount = 4; QuestionCounts = countsOf [ withLena.Me.Value, 2; lenaUser.Id, 1 ]; WithoutCategoryCount = 1 }
            Expect.equal (pcChipLabel model [] NeedsReviewChip, pcChipCount model NeedsReviewChip) ("Zu prüfen", Some 4) "Zu prüfen 4"
            let questionChips = chipOrder model.Users None |> List.filter (function QuestionChip _ -> true | _ -> false)
            Expect.equal
                (questionChips |> List.map (fun chip -> pcChipLabel model [] chip, pcChipCount model chip))
                [ "An dich", Some 2; "An Lena", Some 1 ]
                "An dich 2, An Lena 1"
            Expect.equal (pcChipLabel model [] WithoutCategoryChip, pcChipCount model WithoutCategoryChip) ("Ohne Kategorie", Some 1) "Ohne Kategorie 1"
            Expect.equal (pcChipLabel model [] CategoryChip) "Kategorie" "ohne Auswahl"
            Expect.equal (pcChipLabel model [ "Strom" ] CategoryChip) "Kategorie: Strom" "eine"
            Expect.equal (pcChipLabel model [ "Strom"; "Wasser"; "Gas" ] CategoryChip) "Kategorie: Strom +2" "mehrere"
            Expect.isNone (pcChipCount model DateChip) "Zeitraum ohne Zahl"

        // ledger-gssdy: Roman 2026-12-14, die Zahl am Chip steht nur über 0.
        testCase "Umschalter zeigen ihre Zahl nur über 0" <| fun () ->
            let zero = { modelWith (rows 1) with NeedsReviewCount = 0; QuestionCounts = Map.empty; WithoutCategoryCount = 0 }
            let one = { zero with NeedsReviewCount = 1; QuestionCounts = countsOf [ lenaUser.Id, 1 ]; WithoutCategoryCount = 1 }
            for chip in [ NeedsReviewChip; QuestionChip lenaUser.Id; WithoutCategoryChip ] do
                Expect.isNone (pcChipCount zero chip) $"{chip} bei 0 ohne Zahl"
                Expect.equal (pcChipCount one chip) (Some 1) $"{chip} bei 1 mit Zahl"

        testCase "„Filter löschen“ steht, sobald ein Filter, ein Umschalter oder die Suche gesetzt ist" <| fun () ->
            let none = noFilters
            Expect.isFalse (clearFiltersChipVisible false none) "nichts gesetzt"
            Expect.isTrue (clearFiltersChipVisible true none) "Zu prüfen"
            Expect.isTrue (clearFiltersChipVisible false { none with QuestionFor = Some lenaUser.Id }) "An Lena"
            Expect.isTrue (clearFiltersChipVisible false { none with WithoutCategory = true }) "Ohne Kategorie"
            Expect.isTrue (clearFiltersChipVisible false { none with Search = Some "rewe" }) "Suche"
            Expect.isTrue (clearFiltersChipVisible false { none with AmountDirection = OnlyOutflows }) "Richtung"
    ]

// ============================================
// Die Auswahl hält nur sichtbare, wählbare Buchungen (ledger-cnaz3, Verifier-FAIL Iteration 1)
// ============================================

// Fehler aus Iteration 1: `ClickRowWithModifier` nahm die im Panel offene Buchung ungeprüft als erste gewählte mit,
// auch wenn sie ausgegraut war (per Bearbeitung aus dem Filter gefallen) oder gar nicht in der geladenen Liste stand
// (über `#/ledger/entry/<id>` geöffnet). Ebenso blieb eine gewählte Buchung gewählt, wenn sie im Detail aus dem Filter
// fiel. Dann zeigte die Leiste eine Auswahl ohne sichtbares Häkchen, und eine Sammelaktion („Alle geprüft“,
// „Kategorie setzen“, „Lena fragen“) traf auch diese Buchung.

let private withoutCategory (model: Model) = { model with Filters = { model.Filters with WithoutCategory = true } }

/// Die Kategorie, die eine Buchung im Detail bekommt: bei aktivem Chip „Ohne Kategorie“ fällt sie aus dem Filter.
let private categorySet (n: int) : Msg =
    let outcome : CategoryChangeOutcome =
        { Previous = None; Change = CategoryChanged; PreviousTransferAccountId = None; LinkedCounterpartDate = None; ChangedEntries = None }
    EntryCategorySet (idOf n, Some (YnabCategoryId (Guid.Parse "0195c100-0000-7000-8000-000000000002")), Ok outcome)

/// „Frage zurücknehmen“ im Detail: bei aktivem Chip „An Lena“ fällt die Buchung aus dem Filter.
let private lenaWithdrawn (n: int) : Msg =
    let question = toLena (idOf n)
    QuestionAnswered (idOf n, WithdrawQuestion question.QuestionId, Ok (questionOutcome (idOf n) (Some question) None))

/// Vier Buchungen ohne Kategorie bei aktivem Chip „Ohne Kategorie“, Buchung 1 im Panel offen und dort mit einer
/// Kategorie versehen: sie steht ausgegraut, das Detail bleibt offen.
let private greyedOpen () : Model =
    modelWith (rows 4) |> withoutCategory |> asPanel |> step (OpenDetail (entry 1 -10m)) |> step (categorySet 1)

[<Tests>]
let visibleSelectionTests =
    testList "Kassenbuch am PC: die Auswahl hält nur sichtbare Buchungen" [

        testCase "ausgegraute offene Buchung plus Strg-Klick: nur die geklickte ist gewählt" <| fun () ->
            let start = greyedOpen ()
            Expect.isTrue (start.FilteredOut.Contains (idOf 1)) "Vorbedingung: 1 ist ausgegraut"
            Expect.equal (start.DetailFor |> Option.map (fun d -> d.Id)) (Some (idOf 1)) "Vorbedingung: 1 ist offen"
            let model = start |> step (ClickRowWithModifier (idOf 3, ToggleRow))
            Expect.equal model.Selection (picked [ 3 ]) "die ausgegraute 1 kommt nicht mit"

        testCase "ausgegraute offene Buchung plus Umschalt-Klick: kein Bereich ab ihr" <| fun () ->
            let model = greyedOpen () |> step (ClickRowWithModifier (idOf 3, RangeToRow))
            Expect.equal model.Selection (picked [ 3 ]) "ohne brauchbaren Anker nur die geklickte Zeile"

        testCase "nicht geladene Route-Buchung plus Strg-Klick: nur die geklickte ist gewählt" <| fun () ->
            let routed = entry 9 -90m
            let start =
                { modelWith (rows 3) with SelectedFilter = Some AllAccounts; PendingRouteEntry = Some routed.Id }
                |> asPanel
                |> step (RouteEntryLoaded (routed.Id, Ok (Some routed)))
            Expect.equal (start.DetailFor |> Option.map (fun d -> d.Id)) (Some routed.Id) "Vorbedingung: Route-Buchung offen"
            let model = start |> step (ClickRowWithModifier (idOf 2, ToggleRow))
            Expect.equal model.Selection (picked [ 2 ]) "die nicht geladene Buchung kommt nicht mit"
            let range = start |> step (ClickRowWithModifier (idOf 2, RangeToRow))
            Expect.equal range.Selection (picked [ 2 ]) "auch Umschalt nimmt sie nicht"

        testCase "einzeln gewählte Buchung, im Detail ausgegraut: die Auswahl endet, das Detail bleibt" <| fun () ->
            let chosen = modelWith (rows 3) |> withoutCategory |> asPanel |> step (ClickRowCheckbox (idOf 1, false))
            Expect.equal (chosen.DetailFor |> Option.map (fun d -> d.Id)) (Some (idOf 1)) "Vorbedingung: ihr Detail"
            let model = chosen |> step (categorySet 1)
            Expect.equal model.Selection NoSelection "keine Auswahl ohne Häkchen"
            Expect.isFalse (hasSelection model) "keine Leiste"
            Expect.equal (model.DetailFor |> Option.map (fun d -> d.Id)) (Some (idOf 1)) "das Detail bleibt offen"
            Expect.isNone (Components.Ledger.State.reviewMarkBatchSelection model) "keine Sammelaktion"

        testCase "nicht geladene Route-Buchung plus Leertaste: nichts gewählt, danach nur die geklickte" <| fun () ->
            // Fehler aus Iteration 2: `RouteEntryLoaded` setzt `FocusedRow` auf die Route-Buchung, auch wenn sie nicht
            // in `Entries` steht. Die Leertaste (`ToggleFocusedSelected` → `ClickRowCheckbox`) nahm sie in `Picked`
            // (Anzahl 0), ein Strg-Klick danach ergab „1 ausgewählt“ bei `BatchPicked [2; 9]`.
            let routed = entry 9 -90m
            let start =
                { modelWith (rows 3) with SelectedFilter = Some AllAccounts; PendingRouteEntry = Some routed.Id }
                |> asPanel
                |> step (RouteEntryLoaded (routed.Id, Ok (Some routed)))
            let spaced = start |> step ToggleFocusedSelected
            Expect.equal spaced.Selection NoSelection "die Leertaste wählt die nicht geladene Buchung nicht"
            for name, msg in [ "Strg-Klick", ClickRowWithModifier (idOf 2, ToggleRow); "Kästchen", ClickRowCheckbox (idOf 2, false) ] do
                let model = spaced |> step msg
                Expect.equal model.Selection (picked [ 2 ]) $"{name}: nur die geklickte"
                Expect.equal (Components.Ledger.State.reviewMarkBatchSelection model) (Some (BatchPicked [ idOf 2 ])) $"{name}: Sammelauftrag"

        testCase "nicht geladene oder ausgegraute Buchung: langes Drücken und Tippen wählen sie nicht" <| fun () ->
            let greyed = modelWith (rows 3) |> withoutCategory |> step (categorySet 1)
            Expect.equal (greyed |> step (StartSelectionMode (idOf 1))).Selection NoSelection "ausgegraut: langes Drücken"
            Expect.equal (greyed |> step (ToggleRowSelected (idOf 1))).Selection NoSelection "ausgegraut: Tippen"
            let unknown = (entry 9 0m).Id
            Expect.equal (modelWith (rows 3) |> step (StartSelectionMode unknown)).Selection NoSelection "nicht geladen: langes Drücken"
            Expect.equal (modelWith (rows 3) |> step (ToggleRowSelected unknown)).Selection NoSelection "nicht geladen: Tippen"
            Expect.equal (modelWith (rows 3) |> step (ClickRowCheckbox (unknown, false))).Selection NoSelection "nicht geladen: Kästchen"
            Expect.equal (modelWith (rows 3) |> step (ClickRowWithModifier (unknown, ToggleRow))).Selection NoSelection "nicht geladen: Strg-Klick"

        testCase "Umschalt-Klick über eine ausgegraute Zeile lässt sie aus" <| fun () ->
            let start = modelWith (rows 4) |> withoutCategory |> step (categorySet 2)
            let model = start |> step (ClickRowCheckbox (idOf 1, false)) |> step (ClickRowCheckbox (idOf 4, true))
            Expect.equal model.Selection (picked [ 1; 3; 4 ]) "2 ist ausgegraut und bleibt draußen"

        testCase "alle gewählt, eine abgewählt und dann ausgegraut: Anzahl und Summe zählen sie nicht doppelt ab" <| fun () ->
            let model =
                modelWith (rows 3) |> withoutCategory |> step ToggleHeaderCheckbox
                |> step (ClickRowCheckbox (idOf 2, false)) |> step (categorySet 2)
            let totals = selectionTotals model
            Expect.equal totals.Count 2 "1 und 3"
            Expect.equal totals.Amount.Amount -40m "-10 und -30"
    ]

// Aufzählung (Test-Doktrin Punkt 20): aus vier Lagen jede Folge von bis zu drei Klicks, Tasten und Bearbeitungen durch das
// echte `update`. Nach jedem Schritt gilt: jede gewählte Buchung ist geladen und nicht ausgegraut, und Anzahl, Liste der
// Zusammenfassung und Sammelauftrag meinen genau sie. Welche Buchungen ausgegraut sind, führt die Aufzählung selbst mit,
// sie glaubt nicht `FilteredOut`.

type private SelectionStart = {
    Name: string
    Model: unit -> Model
    /// Die ausgegrauten Buchungen der Lage.
    Greyed: Set<int>
    /// Bearbeitung, die eine Buchung im Detail aus dem Filter wirft; ohne Filter keine.
    EditOut: (int -> Msg) option
}

let private lenaRows () = rows 4 |> List.map (fun e -> { e with OpenQuestion = Some (toLena e.Id) })

let private selectionStarts : SelectionStart list =
    let routed = entry 9 -90m
    [ { Name = "ausgegraute offene Buchung"; Model = greyedOpen; Greyed = Set.singleton 1; EditOut = Some categorySet }
      { Name = "Route-Buchung nicht geladen"
        Model =
          fun () ->
              { modelWith (rows 4) with SelectedFilter = Some AllAccounts; PendingRouteEntry = Some routed.Id }
              |> asPanel
              |> step (RouteEntryLoaded (routed.Id, Ok (Some routed)))
        Greyed = Set.empty
        EditOut = None }
      { Name = "gewählt und im Detail ausgegraut"
        Model = fun () -> modelWith (rows 4) |> withoutCategory |> asPanel |> step (ClickRowCheckbox (idOf 1, false))
        Greyed = Set.empty
        EditOut = Some categorySet }
      { Name = "Chip An Lena, offene Buchung"
        Model =
          fun () ->
              { modelWith (lenaRows ()) with Filters = { noFilters with QuestionFor = Some lenaUser.Id } }
              |> asPanel
              |> step (OpenDetail (lenaRows ()).Head)
        Greyed = Set.empty
        EditOut = Some lenaWithdrawn } ]

/// Alle Schritte einer Lage, mit den Buchungen, die der Schritt ausgraut.
let private selectionSteps (start: SelectionStart) : (string * Msg * Set<int>) list =
    [ for n in 1..4 do
        yield $"Strg-Klick {n}", ClickRowWithModifier (idOf n, ToggleRow), Set.empty
        yield $"Umschalt-Klick {n}", ClickRowWithModifier (idOf n, RangeToRow), Set.empty
        yield $"Kästchen {n}", ClickRowCheckbox (idOf n, false), Set.empty
        yield $"Umschalt-Kästchen {n}", ClickRowCheckbox (idOf n, true), Set.empty
      yield "Umschalt+↓", ExtendSelection 1, Set.empty
      yield "Leertaste", ToggleFocusedSelected, Set.empty
      yield "Kopf-Kästchen", ToggleHeaderCheckbox, Set.empty
      match start.EditOut with
      | Some edit ->
          for n in 1..2 do
              yield $"Bearbeitung wirft {n} hinaus", edit n, Set.singleton n
      | None -> () ]

let private checkSelection (path: string list) (greyed: Set<int>) (model: Model) =
    let visible = [ 1..4 ] |> List.filter (fun n -> not (greyed.Contains n)) |> List.map idOf |> Set.ofList
    let where = String.Join(" → ", List.rev path)
    let expected =
        match model.Selection with
        | NoSelection -> Set.empty
        | Picked ids ->
            Expect.isTrue (Set.isSubset ids visible) $"{where}: gewählt ist nur Sichtbares, {ids}"
            ids
        | AllExcept excluded -> Set.difference visible excluded
    Expect.equal (selectionTotals model).Count (Set.count expected) $"{where}: Anzahl"
    Expect.equal (selectedEntries model |> List.map (fun e -> e.Id) |> Set.ofList) expected $"{where}: Zusammenfassung"
    match model.Selection, Components.Ledger.State.reviewMarkBatchSelection model with
    | Picked _, Some (BatchPicked ids) -> Expect.equal (Set.ofList ids) expected $"{where}: Sammelauftrag"
    | Picked _, other -> failtestf "%s: Sammelauftrag %A" where other
    | _ -> ()

[<Tests>]
let visibleSelectionWalk =
    testList "Kassenbuch am PC: Aufzählung, die Auswahl hält nur sichtbare Buchungen" [
        for start in selectionStarts ->
            testCase start.Name <| fun () ->
                let rec walk depth path greyed model =
                    checkSelection path greyed model
                    if depth > 0 then
                        for name, msg, out in selectionSteps start do
                            walk (depth - 1) (name :: path) (Set.union greyed out) (step msg model)
                walk 3 [ start.Name ] start.Greyed (start.Model ())
    ]
