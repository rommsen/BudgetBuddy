module LedgerReviewSplitClientTests

// Aufteilen auf der Karte des Durchgehens (ledger-cyd1t): der Textlink „Aufteilen“ unter dem Feld „Kategorie“, das
// Feld „Aufgeteilt“ und Taste A öffnen das Detail der Karte mit offenem Split-Editor, in einem Schritt.
//
//  * reine Funktionen: `reviewSplitLink` je Sperrgrund und Kartenart, Taste A in `reviewKeyAction`;
//  * `ReviewOpenSplit` durch das echte `update`: frei öffnet es Detail und Editor, sonst bleibt das Model gleich;
//  * Esc: erst der Editor, dann das Detail, dann die Ansicht (Regressionstest, Doktrin Punkt 8);
//  * die Zustandsfolge als Aufzählung aller Reihenfolgen (Doktrin Punkt 20) mit eigenem Orakel.

open System
open Expecto
open Shared.Domain
open Types
open Components.Ledger.Types

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private account = Guid.Parse "0195e811-0000-7000-8000-0000000000aa"
let private foodId = Guid.Parse "0195d811-0000-7000-8000-0000000000f1"
let private homeId = Guid.Parse "0195d811-0000-7000-8000-0000000000f2"

let private entryOf (n: int) : LedgerEntryView =
    { Id = Guid.Parse $"0195f811-0000-7000-8000-{n:D12}"
      AccountId = account
      Date = DateTime(2026, 11, n)
      Amount = eur -42.80m
      Payee = Some $"Payee cyd1t {n}"
      Memo = None
      CategoryName = Some "Lebensmittel"
      CategoryId = Some foodId
      CategoryGroupName = Some "Alltag"
      Reconciled = false
      SplitCategoryGroupNames = Map.empty
      Splits = []
      Origin = ImportedFromComdirect
      Removal = None
      NeedsReview = true
      Flag = NoFlag
      IsTransfer = false
      TransferAccountId = None
      ReviewMarkWriteBackFailure = None
      CategorizationWriteBackFailure = None
      FlagWriteBackFailure = None
      MemoWriteBackFailure = None
      AmountWriteBackFailure = None
      AmountLockReason = None
      LinkedToYnab = true
      AwaitsYnab = false
      PushToYnabFailure = None
      SplitLocks = None
      ExternalLinks = []
      PayeeWriteBackFailure = None
      PossibleDuplicate = None
      CategoryFromOrderId = false; ReplacedCounterpartDate = None }

let private splitLines : TransactionSplit list =
    [ { Target = ToCategory (YnabCategoryId foodId, "Lebensmittel"); Amount = eur -30.00m; Memo = None }
      { Target = ToCategory (YnabCategoryId homeId, "Haushalt"); Amount = eur -12.80m; Memo = None } ]

/// Eine aufgeteilte Buchung: ihr Entwurf lässt sich sofort speichern.
let private splitEntry (n: int) : LedgerEntryView =
    { entryOf n with CategoryId = None; CategoryName = None; CategoryGroupName = None; Splits = splitLines }

let private held (e: LedgerEntryView) : LedgerEntryView =
    { e with
        LinkedToYnab = false
        AwaitsYnab = true
        PossibleDuplicate =
            Some { Reason = "Gleicher Betrag, gleicher Tag, gleicher Payee, aber eine andere Bank-Referenz."
                   MatchDate = DateTime(2026, 11, 1)
                   MatchAmount = eur -42.80m
                   MatchPayee = Some "Markt"
                   MatchCategoryName = Some "Lebensmittel"
                   MatchEntryId = None } }

let private locks (split: string option) (change: string option) : SplitLocks option =
    Some { CannotSplitReason = split; CannotChangeReason = change; ReplacementPending = false }

let private categories : YnabCategory list =
    [ { Id = YnabCategoryId foodId; Name = "Lebensmittel"; GroupName = "Alltag"; Available = Some (eur 120m); Hidden = false }
      { Id = YnabCategoryId homeId; Name = "Haushalt"; GroupName = "Alltag"; Available = Some (eur 50m); Hidden = false } ]

let private run (msg: Msg) (model: Model) : Model * Msg list * ExternalMsg =
    let model', cmd, external = Components.Ledger.State.update msg model
    let sent = ResizeArray<Msg>()
    for sub in cmd do
        try sub sent.Add with _ -> ()
    model', List.ofSeq sent, external

let private step (msg: Msg) (model: Model) : Model =
    let model', _, _ = run msg model
    model'

/// Das Durchgehen am Handy über `rows`, Karte auf der ersten; die Liste ist geladen.
let private reviewing (rows: LedgerEntryView list) : Model =
    let model, _ = Components.Ledger.State.init ()
    let model =
        { model with
            Entries = Success rows
            TotalCount = List.length rows
            Categories = Success categories
            CategoriesLoadedAt = Some DateTime.Now
            LenaFlagColor = Success (Some "purple")
            DetailForm = DetailSheet }
    let opened = step ReviewOpened model
    step (ReviewQueueLoaded (opened.ReviewGeneration, Ok rows)) opened

let private cardId (model: Model) = reviewCardOf model |> Option.map (fun e -> e.Id)
let private indexOf (model: Model) = model.Review |> Option.map (fun r -> r.Index) |> Option.defaultValue -1
let private detailShown (model: Model) = model.Review |> Option.exists (fun r -> r.DetailShown)

let private reconciled = "Abgeglichene Buchungen lassen sich nicht aufteilen"
let private tracking = "Auf einem Tracking-Konto lassen sich Buchungen nicht aufteilen"
let private transfer = "Ein Übertrag zwischen Budget-Konten lässt sich nicht aufteilen"
let private replacement = "Der Ersatz ist in YNAB noch nicht bestätigt. Erneut senden oder den Spiegel abwarten."
let private foreign = "Eine Split-Buchung mit einer import_id aus YNAB lässt sich nur aufteilen, nicht ändern oder aufheben"

// ledger-cyd1t
[<Tests>]
let linkTests =
    testList "Aufteilen auf der Karte: der Link" [

        testCase "frei ohne Sperre, auf einer aufgeteilten Buchung ebenso" <| fun () ->
            Expect.equal (reviewSplitLink (entryOf 1)) SplitLinkFree "unaufgeteilt"
            Expect.equal (reviewSplitLink (splitEntry 1)) SplitLinkFree "aufgeteilt"
            Expect.equal (reviewSplitLink { entryOf 1 with SplitLocks = locks None None }) SplitLinkFree "Sperren ohne Grund"

        testCase "gesperrt mit genau dem Text aus dem Detail, ein Fall je Sperrgrund auf der Normalkarte" <| fun () ->
            let cases =
                [ "in YNAB gelöscht", { entryOf 1 with Removal = Some RemovedInYnab }
                  "in YNAB gelöscht, aufgeteilt", { splitEntry 1 with Removal = Some RemovedInYnab }
                  "Tracking-Konto", { entryOf 1 with SplitLocks = locks (Some tracking) (Some tracking) }
                  "Abgleich", { entryOf 1 with SplitLocks = locks (Some reconciled) (Some reconciled) }
                  "Übertrag", { entryOf 1 with SplitLocks = locks (Some transfer) (Some transfer) }
                  "Ersatz offen", { splitEntry 1 with SplitLocks = Some { CannotSplitReason = Some replacement; CannotChangeReason = Some replacement; ReplacementPending = true } }
                  "fremde import_id, aufgeteilt", { splitEntry 1 with SplitLocks = locks None (Some foreign) } ]
            for name, entry in cases do
                let text = splitLockReason entry
                Expect.isSome text $"{name}: das Detail sperrt"
                Expect.equal (reviewSplitLink entry) (SplitLinkLocked text.Value) $"{name}: derselbe Grund wie im Detail"

        testCase "fremde import_id sperrt auf einer unaufgeteilten Buchung nichts" <| fun () ->
            Expect.equal (reviewSplitLink { entryOf 1 with SplitLocks = locks None (Some foreign) }) SplitLinkFree "Aufteilen bleibt"

        testCase "auf der Duplikat-Karte versteckt, gleich welche Sperre" <| fun () ->
            let cases =
                [ "wartend", held (entryOf 1)
                  "wartend und gelöscht", held { entryOf 1 with Removal = Some RemovedInYnab }
                  "wartend auf Tracking-Konto", held { entryOf 1 with SplitLocks = locks (Some tracking) (Some tracking) }
                  "wartend, aufgeteilt", held (splitEntry 1) ]
            for name, entry in cases do
                Expect.equal (reviewSplitLink entry) SplitLinkHidden name
            // Im Detail sperrt die wartende Buchung mit ihrem eigenen Grund (ADR 0093 Punkt 6).
            Expect.equal (splitLockReason (held (entryOf 1))) (Some possibleDuplicateLockedText) "Detail"

        testCase "Taste A: auf der Normalkarte das Aufteilen, auf der Duplikat-Karte und in der Endansicht nichts" <| fun () ->
            let cases =
                [ "a", Some (NormalCard, true), Some KeyOpenSplit
                  "A", Some (NormalCard, true), Some KeyOpenSplit
                  "a", Some (NormalCard, false), Some KeyOpenSplit
                  "A", Some (NormalCard, false), Some KeyOpenSplit
                  "a", Some (DuplicateCard, false), None
                  "A", Some (DuplicateCard, false), None
                  "a", None, None
                  "A", None, None ]
            for key, card, expected in cases do
                Expect.equal (reviewKeyAction card false key) expected $"{key} auf {card}"
                Expect.equal (reviewKeyAction card true key) expected $"{key} auf {card} mit Rückgängig"

        testCase "A aus einem Feld, mit Strg, bei offenem Detail oder über dem Regel-Formular wirkt nicht" <| fun () ->
            let model = reviewing [ entryOf 1 ]
            let key = Components.Ledger.View.reviewKeyFor
            Expect.equal (key model "BODY" false false "a") (Some KeyOpenSplit) "frei"
            Expect.equal (key model "INPUT" false false "a") None "im Feld"
            Expect.equal (key model "BODY" false true "a") None "mit Strg"
            Expect.equal (key (step ReviewShowDetails model) "BODY" false false "a") None "Detail offen"
            Expect.equal (key { model with CategoryPickerFor = cardId model } "BODY" false false "a") None "Kategorieauswahl"
            Expect.isNone (Components.Ledger.View.reviewKeyRoute model true "BODY" false false "a") "Regel-Formular"
    ]

// ledger-cyd1t
[<Tests>]
let openTests =
    testList "Aufteilen auf der Karte: ReviewOpenSplit" [

        testCase "auf einer freien Normalkarte Detail und Editor der Karte in einem Schritt" <| fun () ->
            let model = reviewing [ entryOf 1; entryOf 2 ]
            let opened, sent, external = run ReviewOpenSplit model
            Expect.isTrue (detailShown opened) "Detail offen"
            Expect.equal (opened.SplitEditor |> Option.map (fun e -> e.EntryId)) (Some (entryOf 1).Id) "Editor der Karte"
            Expect.equal (cardId opened) (Some (entryOf 1).Id) "dieselbe Karte"
            Expect.equal (indexOf opened) 0 "Stelle bleibt"
            Expect.equal external NoOp "nichts nach außen"
            Expect.contains sent (LoadHistory (entryOf 1).Id) "Historie wie bei „Details“"

        testCase "über die Taste A dasselbe" <| fun () ->
            let opened = reviewing [ entryOf 1 ] |> step (ReviewKey KeyOpenSplit)
            Expect.isTrue (detailShown opened) "Detail offen"
            Expect.isSome opened.SplitEditor "Editor offen"

        testCase "gesperrt, Duplikat-Karte, offene Auswahl oder laufender Aufruf: das Model bleibt gleich" <| fun () ->
            let normal = reviewing [ entryOf 1; entryOf 2 ]
            let card = (entryOf 1).Id
            let cases =
                [ "gelöscht", reviewing [ { entryOf 1 with Removal = Some RemovedInYnab } ]
                  "Tracking-Konto", reviewing [ { entryOf 1 with SplitLocks = locks (Some tracking) (Some tracking) } ]
                  "fremde import_id, aufgeteilt", reviewing [ { splitEntry 1 with SplitLocks = locks None (Some foreign) } ]
                  "Duplikat-Karte", reviewing [ held (entryOf 1) ]
                  "Kategorieauswahl offen", step ReviewOpenCategory normal
                  "Payee-Auswahl offen", { normal with PayeeEdit = Some { PayeeEntryId = card; PayeeFieldError = None } }
                  "Kategorie läuft", step (StartSetEntryCategory (card, Some (YnabCategoryId homeId))) normal
                  "Editor schon offen", step ReviewOpenSplit normal
                  "Endansicht", step ReviewSkip (reviewing [ entryOf 1 ]) ]
            for name, model in cases do
                let after, sent, external = run ReviewOpenSplit model
                Expect.equal after model $"{name}: Model unverändert"
                Expect.isEmpty sent $"{name}: nichts gesendet"
                Expect.equal external NoOp $"{name}: nichts nach außen"
            // Gegenprobe: die Vorbereitung selbst ist frei, nur der jeweilige Zustand sperrt.
            Expect.isSome (step ReviewOpenSplit normal).SplitEditor "frei öffnet"

        testCase "steht das Detail schon (am PC das Panel), öffnet nur der Editor darin" <| fun () ->
            let details = { reviewing [ entryOf 1 ] with DetailForm = DetailPanel } |> step ReviewShowDetails
            let opened, sent, _ = run ReviewOpenSplit details
            Expect.isTrue (detailShown opened) "Detail bleibt"
            Expect.equal (opened.SplitEditor |> Option.map (fun e -> e.EntryId)) (Some (entryOf 1).Id) "Editor der Karte"
            Expect.isFalse (sent |> List.exists (function LoadHistory _ -> true | _ -> false)) "die Historie lädt nicht neu"

        testCase "solange „Passt“ der Karte läuft, öffnet nichts" <| fun () ->
            let confirming = reviewing [ entryOf 1; entryOf 2 ] |> step ReviewConfirm
            Expect.isSome confirming.Review.Value.Confirming "Passt läuft"
            Expect.equal (step ReviewOpenSplit confirming) confirming "Model unverändert"
    ]

// Die festgehaltene Karte (ledger-cyd1t): „Später“ und „Passt“ lehnen bei offenem Split-Editor oder laufender Kategorie ab.
[<Tests>]
let heldTests =
    testList "Aufteilen auf der Karte: die festgehaltene Karte" [

        // Regressionstest (Doktrin Punkt 8): `ReviewSkip` lehnte bei offenem Editor oder laufender Kategorie ab, aber S
        // (`reviewLeaveOf`) und ein Wisch nach links (Fläche eingerastet) ließen die Karte trotzdem hinausfliegen; sie kam
        // ohne Wirkung zurück. Nach rechts galt dasselbe für „Passt“.
        testCase "solange die Karte festgehalten ist, fliegt sie weder über S noch über einen Wisch hinaus" <| fun () ->
            let normal = reviewing [ entryOf 1; entryOf 2 ]
            let card = (entryOf 1).Id
            let cases =
                [ "Kategorie läuft", step (StartSetEntryCategory (card, Some (YnabCategoryId homeId))) normal
                  "Editor offen", step ReviewOpenSplit normal ]
            for name, model in cases do
                Expect.isTrue (reviewCardHeld model card) $"{name}: festgehalten"
                Expect.equal (Components.Ledger.View.reviewLeaveOf model KeySkip) None $"{name}: S fliegt nicht"
                let surface = reviewStageSurface model (reviewCardOf model).Value
                Expect.equal (surface -200.0 0.0) (Client.DesignSystem.ReviewCard.SurfaceSkip false) $"{name}: links rastet nicht ein"
                Expect.equal (surface 200.0 0.0) (Client.DesignSystem.ReviewCard.SurfaceConfirm false) $"{name}: rechts rastet nicht ein"
                Expect.equal (indexOf (step ReviewSkip model)) 0 $"{name}: Später lehnt ab"
                Expect.isNone (step ReviewConfirm model).Review.Value.Confirming $"{name}: Passt lehnt ab"
            // Intakt: die freie Karte fliegt und rastet ein wie bisher.
            Expect.isFalse (reviewCardHeld normal card) "frei"
            Expect.equal (Components.Ledger.View.reviewLeaveOf normal KeySkip) (Some Client.DesignSystem.ReviewCard.LeaveSkip) "S fliegt"
            let surface = reviewStageSurface normal (reviewCardOf normal).Value
            Expect.equal (surface -200.0 0.0) (Client.DesignSystem.ReviewCard.SurfaceSkip true) "links eingerastet"
            Expect.equal (surface 200.0 0.0) (Client.DesignSystem.ReviewCard.SurfaceConfirm true) "rechts eingerastet"
    ]

// ledger-cyd1t
[<Tests>]
let escapeTests =
    testList "Aufteilen auf der Karte: Esc" [

        // Regressionstest (Doktrin Punkt 8): vorher galt bei offenem Editor keine Taste des Durchgehens (Esc tat nichts),
        // und `KeyLeave` übersprang den Editor und schloss Detail samt Entwurf in einem Schritt.
        // Seit ledger-k7e3s schließt Esc nach „Aufteilen“ auf der Karte Editor und Detail in einem Schritt (Test in
        // `backToCardTests`); die dreistufige Kette gilt für den Editor, der im Detail geöffnet wurde.
        testCase "Esc schließt erst den Editor, dann das Detail, erst das dritte verlässt das Durchgehen" <| fun () ->
            let fromCard = reviewing [ entryOf 1 ] |> step ReviewOpenSplit
            let key = Components.Ledger.View.reviewKeyFor
            Expect.equal (key fromCard "BODY" false false "Escape") (Some KeyLeave) "Esc bei offenem Editor"
            Expect.equal (key fromCard "INPUT" false false "Escape") (Some KeyLeave) "Esc aus einem Feld des Editors"
            Expect.equal (key fromCard "BODY" false false "a") None "andere Tasten nicht"
            Expect.equal (key fromCard "BODY" false true "Escape") None "mit Strg nicht"
            let opened = reviewing [ entryOf 1 ] |> step ReviewShowDetails |> step (OpenSplitEditor (entryOf 1).Id)
            Expect.isSome opened.SplitEditor "Editor im Detail offen"
            let first, _, external = run (ReviewKey KeyLeave) opened
            Expect.isNone first.SplitEditor "Editor zu"
            Expect.isTrue (detailShown first) "Detail bleibt"
            Expect.equal external NoOp "Ansicht bleibt"
            let second, _, external = run (ReviewKey KeyLeave) first
            Expect.isFalse (detailShown second) "Detail zu"
            Expect.equal (cardId second) (Some (entryOf 1).Id) "Karte steht"
            Expect.equal external NoOp "Ansicht bleibt"
            let _, _, external = run (ReviewKey KeyLeave) second
            Expect.equal external LeaveReview "zurück zur Übersicht"

        testCase "Esc bei offener Auswahl im Editor schließt nur die Auswahl" <| fun () ->
            let opened = reviewing [ entryOf 1 ] |> step ReviewOpenSplit |> step (OpenSplitTargetPicker 1)
            Expect.notEqual opened.SplitEditor.Value.Picker Components.Ledger.SplitEditor.NoSplitPicker "Auswahl offen"
            let closed = step (ReviewKey KeyLeave) opened
            Expect.isSome closed.SplitEditor "Editor bleibt"
            Expect.equal closed.SplitEditor.Value.Picker Components.Ledger.SplitEditor.NoSplitPicker "Auswahl zu"

        testCase "während Speichern läuft, schließt Esc nichts" <| fun () ->
            let saving = reviewing [ splitEntry 1 ] |> step ReviewOpenSplit |> step StartSaveSplits
            Expect.equal (step (ReviewKey KeyLeave) saving) saving "Model unverändert"
    ]

let private changedOk : Result<CategoryChangeOutcome, string> =
    Ok { Previous = None; Change = CategoryChanged; WriteBack = CategorySent; PreviousTransferAccountId = None; LinkedCounterpartDate = None; OtherSideEntryId = None }

let private unchangedOk : Result<CategoryChangeOutcome, string> =
    Ok { Previous = None; Change = CategoryUnchanged; WriteBack = CategorySent; PreviousTransferAccountId = None; LinkedCounterpartDate = None; OtherSideEntryId = None }

/// Die Zeile unter „Passt, weiter“, wie die Karte sie zeigt.
let private lastLine (model: Model) : ReviewLastLine option =
    model.Review |> Option.bind (fun r -> r.Last) |> Option.map reviewLastLine

/// Die drei Ausgänge ohne Speichern: „Abbrechen“ (Fußleiste), × (Kopf, `detailCloseStep`) und Esc.
let private exitsWithoutSave (model: Model) : (string * Msg) list =
    let entry = (reviewCardOf model).Value
    [ "Abbrechen", CloseSplitEditor
      "×", Components.Ledger.State.detailCloseStep model entry
      "Esc", ReviewKey KeyLeave ]

// ledger-k7e3s: Kam der Editor über „Aufteilen“ auf der Karte, führt jeder Ausgang zurück zur Karte.
[<Tests>]
let backToCardTests =
    testList "Aufteilen auf der Karte: jeder Ausgang führt zur Karte" [

        testCase "Speichern gelingt: kein Detail, die Karte steht, die Zeile zeigt die Bestätigung mit „Rückgängig“" <| fun () ->
            let card = (splitEntry 1).Id
            let saving = reviewing [ splitEntry 1; entryOf 2 ] |> step ReviewOpenSplit |> step StartSaveSplits
            Expect.isTrue (detailShown saving) "während Speichern steht das Detail noch"
            Expect.isSome saving.SplitEditor "während Speichern steht der Editor noch"
            let saved, sent, external = run (SplitsSaved (card, splitLines, changedOk)) saving
            Expect.isFalse (detailShown saved) "Detail zu"
            Expect.isNone saved.SplitEditor "Editor zu"
            Expect.equal (cardId saved) (Some card) "dieselbe Karte"
            Expect.equal (indexOf saved) 0 "Stelle bleibt"
            Expect.equal external NoOp "kein Toast"
            Expect.isNone saved.DetailNote "keine Bestätigung am Feld"
            Expect.contains sent (RunReviewRefresh card) "die Karte liest die Buchung neu wie bei „Details schließen“"
            let line = lastLine saved
            Expect.equal (line |> Option.map (fun l -> l.Button)) (Some (Some "Rückgängig")) "Zeile mit „Rückgängig“"
            Expect.equal (line |> Option.map (fun l -> l.Action)) (Some "Aufgeteilt in 2 Zeilen") "die Bestätigung des Speicherns"
            Expect.equal (saved.Review.Value.Last |> Option.map (fun l -> l.EntryId)) (Some card) "für die Karte"

        testCase "Speichern ändert nichts: die Karte steht ohne Bestätigung" <| fun () ->
            let card = (splitEntry 1).Id
            let saving = reviewing [ splitEntry 1; entryOf 2 ] |> step ReviewOpenSplit |> step StartSaveSplits
            let saved, _, external = run (SplitsSaved (card, splitLines, unchangedOk)) saving
            Expect.isFalse (detailShown saved) "Detail zu"
            Expect.isNone saved.SplitEditor "Editor zu"
            Expect.equal (cardId saved) (Some card) "dieselbe Karte"
            Expect.isNone (lastLine saved) "keine Zeile"
            Expect.isNone saved.DetailNote "keine Bestätigung am Feld"
            Expect.equal external NoOp "kein Toast"

        testCase "Betrag und Aufteilung gespeichert: die Karte steht, die Zeile zeigt die Bestätigung" <| fun () ->
            let card = (splitEntry 1).Id
            let opened = reviewing [ splitEntry 1; entryOf 2 ] |> step ReviewOpenSplit
            let saved, _, external = run (SplitsWithAmountSaved (card, splitLines, eur -50.00m, changedOk)) opened
            Expect.isFalse (detailShown saved) "Detail zu"
            Expect.equal (cardId saved) (Some card) "dieselbe Karte"
            let line = lastLine saved
            Expect.equal (line |> Option.map (fun l -> l.Action)) (Some "Betrag geändert") "die Bestätigung der Betragsänderung"
            Expect.equal (line |> Option.map (fun l -> l.Detail)) (Some "-50,00 €") "mit dem neuen Betrag"
            // ADR 0092 Punkt 3: Betrag und Aufteilung zusammen haben kein „Rückgängig“.
            Expect.equal (line |> Option.map (fun l -> l.Button)) (Some None) "ohne „Rückgängig“"
            Expect.isNone saved.DetailNote "keine Bestätigung am Feld"
            Expect.equal external NoOp "kein Toast"

        // Bug aus dem Review zu ledger-k7e3s: die Folgebefehle wurden vor dem Schließen des Details berechnet, daher
        // ging `LoadHistory` hinaus, obwohl das Detail gerade schloss.
        testCase "nach dem Speichern von der Karte lädt keine Historie, nach Betrag und Aufteilung laden die Salden weiter" <| fun () ->
            let card = (splitEntry 1).Id
            let isHistory = function LoadHistory _ -> true | _ -> false
            let saving = reviewing [ splitEntry 1; entryOf 2 ] |> step ReviewOpenSplit |> step StartSaveSplits
            let _, sent, _ = run (SplitsSaved (card, splitLines, changedOk)) saving
            Expect.isFalse (sent |> List.exists isHistory) "Aufteilung: keine Historie bei geschlossenem Detail"
            let opened = reviewing [ splitEntry 1; entryOf 2 ] |> step ReviewOpenSplit
            let _, sent, _ = run (SplitsWithAmountSaved (card, splitLines, eur -50.00m, changedOk)) opened
            Expect.isFalse (sent |> List.exists isHistory) "Betrag und Aufteilung: keine Historie bei geschlossenem Detail"
            Expect.contains sent LoadBalances "Betrag und Aufteilung: die Salden laden neu"

        testCase "Speichern scheitert: Editor und Detail bleiben, der Fehler steht im Editor" <| fun () ->
            let card = (splitEntry 1).Id
            let saving = reviewing [ splitEntry 1; entryOf 2 ] |> step ReviewOpenSplit |> step StartSaveSplits
            let failed, _, external = run (SplitsSaved (card, splitLines, Error "weg")) saving
            Expect.isTrue (detailShown failed) "Detail bleibt"
            Expect.equal (failed.SplitEditor |> Option.bind (fun e -> e.SaveError)) (Some "Aufteilung nicht gespeichert: weg") "Fehler im Editor"
            Expect.equal external NoOp "kein Toast"
            // Der zweite Versuch gelingt: auch dann schließt das Detail mit.
            let saved = failed |> step StartSaveSplits |> step (SplitsSaved (card, splitLines, changedOk))
            Expect.isFalse (detailShown saved) "nach dem zweiten Versuch Detail zu"
            Expect.isSome (lastLine saved) "Zeile mit der Bestätigung"

        testCase "„Abbrechen“, × und Esc schließen Editor und Detail in einem Schritt" <| fun () ->
            let card = (entryOf 1).Id
            for opener, how in [ "Link oder Feld „Aufgeteilt“", ReviewOpenSplit; "Taste A", ReviewKey KeyOpenSplit ] do
                let opened = reviewing [ entryOf 1; entryOf 2 ] |> step how
                for name, msg in exitsWithoutSave opened do
                    let closed, sent, external = run msg opened
                    Expect.isNone closed.SplitEditor $"{opener}, {name}: Editor zu"
                    Expect.isFalse (detailShown closed) $"{opener}, {name}: Detail zu"
                    Expect.equal (cardId closed) (Some card) $"{opener}, {name}: dieselbe Karte"
                    Expect.equal external NoOp $"{opener}, {name}: Ansicht bleibt"
                    Expect.contains sent (RunReviewRefresh card) $"{opener}, {name}: die Karte liest neu"
                    // Danach verlässt das nächste Esc die Ansicht: ein Druck statt zwei.
                    let _, _, leave = run (ReviewKey KeyLeave) closed
                    Expect.equal leave LeaveReview $"{opener}, {name}: das nächste Esc verlässt das Durchgehen"
                // Taste A wie der Link auch beim Speichern.
                let saved = opened |> step StartSaveSplits |> step (SplitsSaved (card, splitLines, changedOk))
                Expect.isFalse (detailShown saved) $"{opener}: nach dem Speichern Detail zu"

        testCase "über „Details“ oder bei schon offenem Detail: Speichern und jeder Ausgang zeigen das Detail wie bisher" <| fun () ->
            let card = (splitEntry 1).Id
            let normal = reviewing [ splitEntry 1; entryOf 2 ]
            let cases =
                [ "Details, dort Aufteilen", normal |> step ReviewShowDetails |> step (OpenSplitEditor card)
                  "Panel steht schon, dann Aufteilen auf der Karte",
                  { normal with DetailForm = DetailPanel } |> step ReviewShowDetails |> step ReviewOpenSplit ]
            for name, opened in cases do
                Expect.isSome opened.SplitEditor $"{name}: Editor offen"
                for exit, msg in exitsWithoutSave opened do
                    let closed = step msg opened
                    Expect.isNone closed.SplitEditor $"{name}, {exit}: Editor zu"
                    Expect.isTrue (detailShown closed) $"{name}, {exit}: Detail bleibt"
                let saved, _, _ = opened |> step StartSaveSplits |> run (SplitsSaved (card, splitLines, changedOk))
                Expect.isNone saved.SplitEditor $"{name}, Speichern: Editor zu"
                Expect.isTrue (detailShown saved) $"{name}, Speichern: Detail bleibt"
                Expect.isSome saved.DetailNote $"{name}, Speichern: Bestätigung am Feld"
                Expect.isNone (lastLine saved) $"{name}, Speichern: keine Zeile unter „Passt, weiter“"

        testCase "die Herkunft überdauert einen Fehler und endet mit dem Detail" <| fun () ->
            let card = (splitEntry 1).Id
            let failed =
                reviewing [ splitEntry 1; entryOf 2 ]
                |> step ReviewOpenSplit
                |> step StartSaveSplits
                |> step (SplitsSaved (card, splitLines, Error "weg"))
            Expect.equal (failed.Review |> Option.bind (fun r -> r.SplitFromCard)) (Some card) "nach dem Fehler gilt die Herkunft weiter"
            // Detail schließen beendet die Herkunft; danach öffnet „Details“, dort „Aufteilen“ den Rückweg ins Detail.
            let again = failed |> step CloseDetail |> step ReviewShowDetails |> step (OpenSplitEditor card)
            Expect.isNone (again.Review |> Option.bind (fun r -> r.SplitFromCard)) "Herkunft endet mit dem Detail"
            Expect.isTrue (detailShown (step CloseSplitEditor again)) "„Abbrechen“ führt ins Detail"
    ]

/// Was die Aufzählung zustellen kann: eine Nachricht der Oberfläche oder die Antwort auf einen offenen Aufruf.
type private Pending = { Ok: Msg; Error: Msg }

let private pendingOf (msg: Msg) : Pending option =
    match msg with
    | RunSaveSplits (id, lines) ->
        Some { Ok = SplitsSaved (id, lines, Ok { Previous = None; Change = CategoryChanged; WriteBack = CategorySent; PreviousTransferAccountId = None; LinkedCounterpartDate = None; OtherSideEntryId = None })
               Error = SplitsSaved (id, lines, Error "weg") }
    | RunReviewConfirm id ->
        let outcome : ReviewMarkOutcome =
            { Previous = { IsApproved = false; ClearedState = ReviewUncleared }; Change = ReviewMarkChanged; WriteBack = ReviewMarkSent }
        Some { Ok = ReviewConfirmed (id, Ok outcome); Error = ReviewConfirmed (id, Error "weg") }
    | _ -> None

let private sheetContents (model: Model) : int =
    [ model.SplitEditor.IsSome
      model.CategoryPickerFor.IsSome
      model.PayeeEdit.IsSome
      model.MemoEdit.IsSome
      model.AmountEdit.IsSome ]
    |> List.filter id
    |> List.length

// ledger-cyd1t
[<Tests>]
let sequenceTests =
    testList "Aufteilen auf der Karte: Zustandsfolge" [

        // Doktrin Punkt 20: alle Reihenfolgen aus Aufteilen (auf der Karte und im Detail), Details, Speichern, Antworten
        // (Ok und Fehler), Schließen von Editor und Detail, Esc, Passt, Später und Wisch (rechts und links) bis zur Tiefe 7.
        // Das Orakel führt die offenen Aufrufe und die Herkunft des Editors (ledger-k7e3s: über „Aufteilen“ auf der Karte
        // bei geschlossenem Detail) selbst und fragt den getesteten Code nur nach dem sichtbaren Zustand.
        testCase "höchstens ein Sheet-Inhalt, die Stelle bleibt bei offenem Editor und belegter Zeile, jeder Ausgang führt dorthin, woher der Editor kam" <| fun () ->
            let card = (splitEntry 1).Id
            let start = reviewing [ splitEntry 1; entryOf 2 ]
            let ui =
                [ "Aufteilen", ReviewOpenSplit
                  "Details", ReviewShowDetails
                  "Aufteilen im Detail", OpenSplitEditor card
                  "Speichern", StartSaveSplits
                  "Editor schließen", CloseSplitEditor
                  "Esc", ReviewKey KeyLeave
                  "Detail schließen", CloseDetail
                  "Passt", ReviewConfirm
                  "Später", ReviewSkip
                  "Wisch rechts", ReviewSwiped (200.0, 0.0)
                  "Wisch links", ReviewSwiped (-200.0, 0.0) ]
            // Der Schlüssel trägt die verbleibende Tiefe: ein Zustand, der zuerst tief im Baum erreicht wurde, wird von
            // einer flacheren Stelle aus noch einmal weiter verfolgt.
            let visited = Collections.Generic.HashSet<Model * Msg list * bool * int> HashIdentity.Structural
            let mutable savedOk = 0
            let mutable savedFromCard = 0
            let mutable leftFromCard = 0
            let mutable failedFromCard = 0
            let rec go (left: int) (path: string list) (model: Model) (pending: Pending list) (fromCard: bool) =
                let answers =
                    [ for i, p in List.indexed pending do
                          yield $"Antwort {i} Ok", p.Ok, Some i
                          yield $"Antwort {i} Fehler", p.Error, Some i ]
                // „Aufteilen“ im Detail und „Details schließen“ gibt es nur, solange das Detail steht. „Aufteilen“ im Detail
                // bleibt außen vor, solange „Passt“ läuft: `OpenSplitEditor` prüft das heute nicht, und die Antwort führt
                // dann mit offenem Editor zur nächsten Karte (bekannte Lücke aus ledger-cyd1t, Kann-Sammlung ledger).
                let confirming = pending |> List.exists (fun p -> match p.Ok with ReviewConfirmed _ -> true | _ -> false)
                let offered (m: Msg) =
                    if m = CloseDetail then detailShown model
                    elif m = OpenSplitEditor card then detailShown model && not confirming
                    else true
                let shownUi = [ for n, m in ui do if offered m then yield n, m, None ]
                for name, msg, answered in shownUi @ answers do
                    let path' = name :: path
                    let shown = String.concat ", " (List.rev path')
                    let after, sent, _ = run msg model
                    let remaining = match answered with Some i -> List.removeAt i pending | None -> pending
                    let open' = remaining @ (sent |> List.choose pendingOf)
                    Expect.isLessThanOrEqual (sheetContents after) 1 $"zwei Sheet-Inhalte: {shown}"
                    let editorOpen = model.SplitEditor.IsSome
                    // Belegt ist die Zeile, solange die Aufzählung selbst eine Antwort auf Speichern offen hält.
                    let rowBusy = pending |> List.exists (fun p -> match p.Ok with SplitsSaved (id, _, _) -> id = card | _ -> false)
                    if (editorOpen || rowBusy) && indexOf model = 0 then
                        Expect.equal (indexOf after) (indexOf model) $"Stelle wechselt bei offenem Editor oder belegter Zeile: {shown}"
                    match msg with
                    | SplitsSaved (_, _, Ok _) ->
                        if detailShown model then savedOk <- savedOk + 1
                        if fromCard then savedFromCard <- savedFromCard + 1
                        Expect.isNone after.SplitEditor $"nach Erfolg ist der Editor zu: {shown}"
                        // Kam der Editor über „Aufteilen“ auf der Karte, steht danach die Karte mit der Zeile; wer das
                        // Detail während des Speicherns schloss, ebenso; sonst steht das Detail.
                        Expect.equal (detailShown after) (detailShown model && not fromCard) $"nach Erfolg steht das Detail nur, wenn der Editor dort geöffnet wurde: {shown}"
                        if fromCard then
                            Expect.equal (after.Review |> Option.bind (fun r -> r.Last) |> Option.map (fun l -> l.EntryId)) (Some card) $"nach Erfolg steht die Bestätigung in der Zeile: {shown}"
                        Expect.equal (cardId after) (Some card) $"nach Erfolg dieselbe Karte: {shown}"
                    | SplitsSaved (_, _, Error _) ->
                        if fromCard && editorOpen then failedFromCard <- failedFromCard + 1
                        // Nach einem Fehler bleibt der Entwurf: der Editor bleibt, wie er war, das Detail ebenso, auch
                        // wenn der Editor von der Karte kam.
                        Expect.equal after.SplitEditor.IsSome editorOpen $"nach einem Fehler bleibt der Editor, wie er war: {shown}"
                        Expect.equal (detailShown after) (detailShown model) $"nach einem Fehler steht das Detail wie vorher: {shown}"
                        Expect.equal (cardId after) (cardId model) $"nach einem Fehler dieselbe Karte: {shown}"
                    | CloseSplitEditor
                    | ReviewKey KeyLeave when editorOpen && not rowBusy ->
                        if fromCard then leftFromCard <- leftFromCard + 1
                        Expect.isNone after.SplitEditor $"Ausgang schließt den Editor: {shown}"
                        Expect.equal (detailShown after) (not fromCard) $"Ausgang führt zur Karte genau dann, wenn der Editor von der Karte kam: {shown}"
                        Expect.equal (cardId after) (cardId model) $"nach dem Ausgang dieselbe Karte: {shown}"
                    | _ -> ()
                    // Die Herkunft nach dem Orakel: gesetzt, wenn „Aufteilen“ den Editor bei geschlossenem Detail öffnet,
                    // gelöscht, wenn ein anderer Weg ihn öffnet oder Editor, Detail oder Karte enden.
                    let fromCard' =
                        if model.SplitEditor.IsNone && after.SplitEditor.IsSome then
                            msg = ReviewOpenSplit && not (detailShown model)
                        else
                            fromCard && after.SplitEditor.IsSome && detailShown after && cardId after = cardId model
                    let key = after, (open' |> List.map (fun p -> p.Ok)), fromCard', left
                    if left > 1 && visited.Add key then go (left - 1) path' after open' fromCard'
            go 7 [] start [] false
            Expect.isGreaterThan savedOk 0 "die Aufzählung stellte nie eine erfolgreiche Antwort bei offenem Detail zu"
            Expect.isGreaterThan savedFromCard 0 "die Aufzählung stellte nie eine erfolgreiche Antwort nach „Aufteilen“ auf der Karte zu"
            Expect.isGreaterThan leftFromCard 0 "die Aufzählung verließ nie einen Editor, der von der Karte kam"
            Expect.isGreaterThan failedFromCard 0 "die Aufzählung stellte nie einen Fehler nach „Aufteilen“ auf der Karte zu"
    ]
