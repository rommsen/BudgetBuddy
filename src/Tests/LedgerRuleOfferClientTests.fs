module LedgerRuleOfferClientTests

// ledger-hg5m5: Regel aus der Buchung, Kassenbuch-Seite. Der feste Eintrag „Regel anlegen“ meldet Payee und Kategorie
// nach oben, das Angebot nach einer Kategorie-Änderung fragt den Server und verschwindet mit ×, „Rückgängig“ oder
// einem Wechsel der Buchung. Der Aufruf an den Server steckt hinter `RunCheckRuleOffer` und läuft hier nicht.

open System
open Expecto
open Shared.Domain
open Types
open Components.Ledger.Types
open Components.Ledger.EntryRules

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private lebensmittel = YnabCategoryId (Guid.Parse "0195c100-0000-7000-8000-000000000001")
let private haushalt = YnabCategoryId (Guid.Parse "0195c100-0000-7000-8000-000000000002")
let private guidOf (YnabCategoryId g) = g

let private entryOf (n: int) (payee: string option) : LedgerEntryView =
    { UserName = None; Id = Guid.Parse $"0195f600-0000-7000-8000-{n:D12}"
      AccountId = Guid.Parse "0195e600-0000-7000-8000-000000000001"
      Date = DateTime.Today
      Amount = eur -10m
      Payee = payee
      Memo = None
      CategoryName = Some "Haushalt"
      CategoryId = Some (guidOf haushalt)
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

let private rewe = entryOf 1 (Some "Rewe")
let private other = entryOf 2 (Some "Aldi")
let private noPayee = entryOf 3 None

/// Zeilen geladen, Detail offen auf der ersten. Ohne geladene Kategorien: keine Karte „Budget nach dem Wechsel“ und
/// damit kein schlafender Ablauf-Befehl.
let private modelWith (rows: LedgerEntryView list) : Model =
    let model, _ = Components.Ledger.State.init ()
    { model with
        Entries = Success rows
        NextPage = 1
        TotalCount = List.length rows
        TotalAmount = eur -30m
        HasMoreEntries = false
        DetailFor = List.tryHead rows
        DetailForm = DetailPanel }

let private update = Components.Ledger.State.update

let private run (msg: Msg) (model: Model) : Model * Msg list * ExternalMsg =
    let model', cmd, external = update msg model
    let sent = ResizeArray<Msg>()
    for sub in cmd do
        sub sent.Add
    model', List.ofSeq sent, external

let private step (msg: Msg) (model: Model) : Model = let m, _, _ = update msg model in m

let private changed : CategoryChangeOutcome =
    { Previous = Some { CategoryId = haushalt; CategoryName = "Haushalt" }
      Change = CategoryChanged
      PreviousTransferAccountId = None; LinkedCounterpartDate = None; ChangedEntries = None }

/// Roman ändert im Detail die Kategorie der Buchung auf Lebensmittel, das Speichern gelingt.
let private changedTo (entry: LedgerEntryView) (model: Model) : Model * Msg list =
    let started = step (StartSetEntryCategory (entry.Id, Some lebensmittel)) model
    let after, sent, _ = run (EntryCategorySet (entry.Id, Some lebensmittel, Ok changed)) started
    after, sent

/// Was die Buchung „Rewe“ den Regeln zeigt.
let private subject (memo: string) : RuleSubject = { Payee = "Rewe"; Memo = memo; Amount = rewe.Amount }

let private reweCheck = RunCheckRuleOffer (rewe.Id, subject "", lebensmittel)

let private shownEntry (model: Model) = detailEntryOf model |> Option.get

[<Tests>]
let seedTests =
    testList "Regel aus der Buchung: Vorbelegung" [
        test "Payee und Kategorie der Buchung belegen das Formular vor" {
            Expect.equal (ruleSeedFor { rewe with Payee = Some "  Rewe  " }) (Some ("Rewe", Some haushalt)) "Payee getrimmt, Kategorie"
        }
        test "Ohne Kategorie, bei Aufteilung oder Übertrag bleibt die Kategorie leer" {
            Expect.equal (ruleSeedFor { rewe with CategoryId = None; CategoryName = None }) (Some ("Rewe", None)) "ohne"
            let split : TransactionSplit = { Target = ToCategory (lebensmittel, "Lebensmittel"); Amount = eur -10m; Memo = None }
            Expect.equal (ruleSeedFor { rewe with Splits = [ split; split ] }) (Some ("Rewe", None)) "Aufteilung"
            Expect.equal (ruleSeedFor { rewe with IsTransfer = true }) (Some ("Rewe", None)) "Übertrag"
        }
        test "Ohne Payee gibt es keinen Eintrag" {
            Expect.isNone (ruleSeedFor noPayee) "ohne"
            Expect.isNone (ruleSeedFor { rewe with Payee = Some "   " }) "nur Leerzeichen"
        }
        test "Regel anlegen meldet Buchung, Payee und Kategorie nach oben, ohne Payee nichts" {
            let model = modelWith [ rewe; noPayee ]
            let _, _, external = run (RuleFromEntryRequested rewe.Id) model
            Expect.equal external (OpenRuleForEntry (rewe.Id, subject "", Some haushalt)) "Formular öffnen"
            let _, _, none = run (RuleFromEntryRequested noPayee.Id) model
            Expect.equal none NoOp "ohne Payee"
        }
    ]

[<Tests>]
let offerTests =
    testList "Regel aus der Buchung: Angebot nach einer Kategorie-Änderung" [
        // GIVEN eine Buchung mit Payee „Rewe“ WHEN Roman im Detail die Kategorie auf „Lebensmittel“ ändert und das
        // Speichern gelingt THEN fragt das Kassenbuch den Server und zeigt das Angebot, wenn keine Regel passt.
        test "Nach der Änderung fragt das Detail den Server und zeigt danach das Angebot" {
            let asked, sent = changedTo rewe (modelWith [ rewe; other ])
            Expect.contains sent reweCheck "Frage an den Server mit Payee, Memo und neuer Kategorie"
            Expect.isNone (ruleOfferFor asked (shownEntry asked)) "vor der Antwort kein Angebot"
            let answered = step (RuleOfferChecked (rewe.Id, subject "", lebensmittel, Ok RuleVerdict.OfferNewRule)) asked
            Expect.equal (ruleOfferFor answered (shownEntry answered)) (Some "Rewe") "Angebot"
            Expect.equal (ruleOfferText "Rewe") "Regel für „Rewe“ anlegen?" "Satz"
        }
        // Der Server prüft, ob eine Regel auf Payee und Memo schon passt (`MemoContains`); ohne das Memo der Buchung
        // böte das Detail an, obwohl eine Memo-Regel die Buchung schon kategorisiert.
        test "Die Frage an den Server trägt das Memo der Buchung" {
            let withMemo = { rewe with Memo = Some "Miete Mai" }
            let _, sent = changedTo withMemo (modelWith [ withMemo ])
            Expect.contains sent (RunCheckRuleOffer (rewe.Id, subject "Miete Mai", lebensmittel)) "Memo in der Frage"
        }
        test "Gibt schon eine Regel die neue Kategorie, kein Angebot" {
            let asked, _ = changedTo rewe (modelWith [ rewe ])
            let covered = step (RuleOfferChecked (rewe.Id, subject "", lebensmittel, Ok RuleVerdict.AlreadyFits)) asked
            Expect.isNone (ruleOfferFor covered (shownEntry covered)) "passt schon"
            Expect.isNone covered.RuleOffer "kein Rest"
        }
        test "Ohne Antwort des Servers kein Angebot" {
            let asked, _ = changedTo rewe (modelWith [ rewe ])
            Expect.isNone (step (RuleOfferChecked (rewe.Id, subject "", lebensmittel, Error "Netz weg")) asked).RuleOffer "kein Angebot"
        }
        // Eine Regel kann auf das Memo passen, gefragt wird deshalb auch ohne Payee (categorization-gkrpn).
        test "Ohne Payee und auf der Karte des Durchgehens gibt es kein „Regel anlegen?“, ohne neue Kategorie keine Frage" {
            let asked, sent = changedTo noPayee (modelWith [ noPayee ])
            let bare : RuleSubject = { Payee = ""; Memo = ""; Amount = noPayee.Amount }
            Expect.contains sent (RunCheckRuleOffer (noPayee.Id, bare, lebensmittel)) "ohne Payee"
            let answered = step (RuleOfferChecked (noPayee.Id, bare, lebensmittel, Ok RuleVerdict.OfferNewRule)) asked
            Expect.isNone answered.RuleOffer "ohne Payee kein Angebot"
            let removed =
                let started = step (StartSetEntryCategory (rewe.Id, None)) (modelWith [ rewe ])
                let _, sent, _ = run (EntryCategorySet (rewe.Id, None, Ok changed)) started
                sent
            Expect.isFalse (removed |> List.exists (function RunCheckRuleOffer _ -> true | _ -> false)) "Kategorie entfernt"
            // Die Buchung trägt die neue Kategorie schon, wie nach dem Speichern.
            let onCard =
                { modelWith [ { rewe with CategoryId = Some (guidOf lebensmittel) } ] with
                    Review = Some { reviewStarting with Queue = Success [ rewe.Id ]; DetailShown = false } }
            Expect.isSome (Components.Ledger.State.ruleOfferCheckFor onCard rewe.Id (Some lebensmittel)) "Karte ohne Detail"
            let waiting = { onCard with RuleOffer = Some (RuleOfferChecking (rewe.Id, lebensmittel, subject "")) }
            Expect.isNone (step (RuleOfferChecked (rewe.Id, subject "", lebensmittel, Ok RuleVerdict.OfferNewRule)) waiting).RuleOffer "auf der Karte nichts"
            let withDetail = { onCard with Review = onCard.Review |> Option.map (fun r -> { r with DetailShown = true }) }
            Expect.isSome (Components.Ledger.State.ruleOfferCheckFor withDetail rewe.Id (Some lebensmittel)) "Details offen"
        }
        test "Kein Angebot bei Aufteilung oder Übertrag" {
            let split : TransactionSplit = { Target = ToCategory (lebensmittel, "Lebensmittel"); Amount = eur -5m; Memo = None }
            let splitEntry = { rewe with CategoryId = Some (guidOf lebensmittel); Splits = [ split; split ] }
            Expect.isNone (Components.Ledger.State.ruleOfferCheckFor (modelWith [ splitEntry ]) rewe.Id (Some lebensmittel)) "Aufteilung"
            let transfer = { rewe with IsTransfer = true; CategoryId = Some (guidOf lebensmittel) }
            Expect.isNone (Components.Ledger.State.ruleOfferCheckFor (modelWith [ transfer ]) rewe.Id (Some lebensmittel)) "Übertrag"
        }
        test "Kein Angebot nach der Sammelaktion Kategorie setzen" {
            let model = modelWith [ rewe; other ]
            let outcome : CategoryBatchOutcome = { Changed = []; UnchangedCount = 0; Skipped = [] }
            let after, sent, _ = run (CategoryBatchDone (Some lebensmittel, Ok outcome)) model
            Expect.isNone after.RuleOffer "kein Angebot"
            Expect.isFalse (sent |> List.exists (function RunCheckRuleOffer _ -> true | _ -> false)) "keine Frage"
        }
        test "Anlegen im Angebot öffnet das vorbelegte Formular und nimmt das Angebot weg" {
            let asked, _ = changedTo rewe (modelWith [ rewe ])
            let shown = step (RuleOfferChecked (rewe.Id, subject "", lebensmittel, Ok RuleVerdict.OfferNewRule)) asked
            let after, _, external = run (RuleFromEntryRequested rewe.Id) shown
            Expect.equal external (OpenRuleForEntry (rewe.Id, subject "", Some lebensmittel)) "neue Kategorie vorbelegt"
            Expect.isNone after.RuleOffer "Angebot weg"
        }
    ]

/// Was das Angebot beendet: ×, „Rückgängig“ und der Wechsel zu einer anderen Buchung (danach zurück zur ersten).
type private Ending =
    | Dismiss
    | Undo
    | OtherEntry

let private endingMsgs (ending: Ending) : Msg list =
    match ending with
    | Dismiss -> [ RuleOfferDismissed ]
    | Undo -> [ StartUndoCategory (rewe.Id, changed.Previous) ]
    | OtherEntry -> [ OpenDetail other; OpenDetail rewe ]

let private answer = RuleOfferChecked (rewe.Id, subject "", lebensmittel, Ok RuleVerdict.OfferNewRule)

/// Alle Reihenfolgen, in denen die Antwort des Servers und eine Teilmenge der Enden ankommen.
let private orders : (Ending list * Msg list list) list =
    let subsets = [ []; [ Dismiss ]; [ Undo ]; [ OtherEntry ]; [ Dismiss; OtherEntry ]; [ Undo; OtherEntry ]; [ Dismiss; Undo; OtherEntry ] ]
    let rec insertAll x list =
        match list with
        | [] -> [ [ x ] ]
        | head :: tail -> (x :: list) :: (insertAll x tail |> List.map (fun rest -> head :: rest))
    let rec permutations list =
        match list with
        | [] -> [ [] ]
        | head :: tail -> permutations tail |> List.collect (insertAll head)
    subsets
    |> List.collect (fun endings ->
        permutations (Choice1Of2 () :: (endings |> List.map Choice2Of2))
        |> List.map (fun order ->
            endings,
            order |> List.map (function Choice1Of2 () -> [ answer ] | Choice2Of2 e -> endingMsgs e)))

[<Tests>]
let endingTests =
    testList "Regel aus der Buchung: das Angebot in jeder Reihenfolge" [
        // Orakel: das Angebot steht genau dann, wenn nichts es beendet hat; eine späte Antwort bringt es nicht zurück.
        test "Das Angebot steht nur ohne ×, Rückgängig und Wechsel der Buchung, gleich in welcher Reihenfolge" {
            let asked, _ = changedTo rewe (modelWith [ rewe; other ])
            for endings, order in orders do
                let final = order |> List.concat |> List.fold (fun m msg -> step msg m) asked
                let expected = if List.isEmpty endings then Some "Rewe" else None
                let entry = detailEntryOf final |> Option.get
                Expect.equal (ruleOfferFor final entry) expected $"%A{endings} in %A{order}"
        }
    ]

// ============================================
// Neuer Preis (categorization-gkrpn, ADR 0128)
// ============================================

let private videoRule = RuleId (Guid.Parse "0195c420-0000-7000-8000-000000000001")

/// Die Buchung über 9,99 €, deren Regel nur bei 8,99 € gilt.
let private video = { entryOf 4 (Some "Appshop Zahlung") with Amount = eur -9.99m; Memo = Some "Monatsabo" }
let private videoSubject : RuleSubject = { Payee = "Appshop Zahlung"; Memo = "Monatsabo"; Amount = video.Amount }
let private newPrice = RuleVerdict.AdjustAmount (videoRule, "Videoabo", eur 8.99m, eur 9.99m)
let private priceAnswer = RuleOfferChecked (video.Id, videoSubject, lebensmittel, Ok newPrice)

/// Dieselbe Buchung als Karte im Durchgehen, ohne „Details“.
let private asCard (model: Model) : Model =
    { model with Review = Some { reviewStarting with Queue = Success [ video.Id; other.Id ]; Snapshots = Map.ofList [ video.Id, video; other.Id, other ] } }

/// Die zwei Orte des Angebots: das Detail im Kassenbuch und die Karte.
let private places : (string * (unit -> Model)) list =
    [ "Detail", fun () -> modelWith [ video; other ]
      "Karte", fun () -> asCard (modelWith [ video; other ]) ]

let private offered (start: unit -> Model) : Model =
    let asked, _ = changedTo video (start ())
    step priceAnswer asked

let private priceOf (model: Model) = detailEntryOf model |> Option.bind (ruleAmountFor model)
let private stepOf (model: Model) = priceOf model |> Option.map (fun offer -> offer.Step)

let private moveTo (amount: decimal) : RuleAmountMove = if amount = 8.99m then BackToOldAmount (eur amount) else ToNewAmount (eur amount)
let private saved (amount: decimal) : Msg = RuleAmountSet (video.Id, videoRule, moveTo amount, Ok ())
let private failed (amount: decimal) (error: RuleAmountError) : Msg = RuleAmountSet (video.Id, videoRule, moveTo amount, Error error)

[<Tests>]
let newPriceTests =
    testList "Neuer Preis: BB bietet an, den Betrag der Regel zu ändern" [
        for place, start in places do
            test $"{place}: weicht nur der Betrag ab, steht das Angebot mit altem und neuem Betrag da, nie daneben „Regel anlegen?“" {
                let _, sent = changedTo video (start ())
                Expect.contains sent (RunCheckRuleOffer (video.Id, videoSubject, lebensmittel)) "BB fragt den Server"
                let model = offered start
                let offer = priceOf model |> Option.get
                Expect.equal (ruleAmountAskText offer) "„Videoabo“ gilt nur bei 8,99\u00a0€. Auf 9,99\u00a0€ ändern?" "Satz"
                Expect.isNone (ruleOfferFor model (shownEntry model)) "nicht beides"
            }
            test $"{place}: „Ändern“ und „Rückgängig“ schicken den ganzen gewünschten Betrag, eine Sperre hält den zweiten Tipp" {
                let model = offered start
                let changing, sent, _ = run StartRuleAmountChange model
                Expect.equal sent [ RunSetRuleAmount (video.Id, videoRule, moveTo 9.99m) ] "neuer Betrag"
                for msg in [ StartRuleAmountChange; StartUndoRuleAmount; RuleOfferDismissed ] do
                    let after, again, _ = run msg changing
                    Expect.isEmpty again $"{msg} schickt nichts"
                    Expect.equal after.RuleOffer changing.RuleOffer $"{msg} ändert nichts"
                let changedRule = step (saved 9.99m) changing
                Expect.equal (priceOf changedRule |> Option.map ruleAmountDoneText) (Some "„Videoabo“ gilt jetzt bei 9,99\u00a0€.") "Satz danach"
                let undoing, sentUndo, _ = run StartUndoRuleAmount changedRule
                Expect.equal sentUndo [ RunSetRuleAmount (video.Id, videoRule, moveTo 8.99m) ] "alter Betrag"
                let back = step (saved 8.99m) undoing
                Expect.equal (stepOf back) (Some AmountOffered) "das Angebot steht wieder da"
            }
            test $"{place}: ein Fehler steht an derselben Stelle, der offene Konflikt mit dem Satz des Servers und ohne „Erneut“" {
                let sentence = "Noch offen, welche Regel gewinnt: „Markt“ (Essen) passt auch auf 2 Buchungen."
                for error, expected in
                    [ AmountUndecided sentence, { Tone = FeedbackError; Text = $"Betrag nicht geändert. {sentence}"; CanRetry = false }
                      AmountCallFailed (Client.CallRefused "Datenbankfehler"), { Tone = FeedbackError; Text = "Betrag nicht geändert: Datenbankfehler"; CanRetry = true }
                      AmountCallFailed (Client.CallBroken "keine Verbindung zum Server"),
                      { Tone = FeedbackWarning; Text = "Ob der Betrag geändert ist, ist unklar: keine Verbindung zum Server."; CanRetry = true } ] do
                    let changing = step StartRuleAmountChange (offered start)
                    let after, sent, external = run (failed 9.99m error) changing
                    Expect.equal (stepOf after) (Some (AmountChangeFailed expected)) "an derselben Stelle"
                    Expect.equal external NoOp "keine Meldung daneben"
                    Expect.isEmpty sent "nichts geht von selbst hinaus"
                    Expect.isNone (step RuleOfferDismissed after).RuleOffer "× nimmt sie weg"
                    if expected.CanRetry then
                        let _, again, _ = run StartRuleAmountChange after
                        Expect.equal again [ RunSetRuleAmount (video.Id, videoRule, moveTo 9.99m) ] "„Erneut“ ist derselbe Aufruf"
            }
            test $"{place}: scheitert „Rückgängig“, steht der Satz da, und „Erneut“ setzt wieder den alten Betrag" {
                let changedRule = offered start |> step StartRuleAmountChange |> step (saved 9.99m)
                let after = changedRule |> step StartUndoRuleAmount |> step (failed 8.99m (AmountUndecided "Noch offen."))
                Expect.equal (stepOf after) (Some (AmountUndoFailed { Tone = FeedbackError; Text = "Betrag nicht zurückgesetzt. Noch offen."; CanRetry = false })) "Satz des Servers"
                let lost = changedRule |> step StartUndoRuleAmount |> step (failed 8.99m (AmountCallFailed (Client.CallBroken "keine Verbindung zum Server")))
                match stepOf lost with
                | Some (AmountUndoFailed failure) ->
                    Expect.equal failure.Text "Ob der Betrag zurückgesetzt ist, ist unklar: keine Verbindung zum Server." "unklar"
                | other -> failtest $"{other}"
                let _, again, _ = run StartUndoRuleAmount lost
                Expect.equal again [ RunSetRuleAmount (video.Id, videoRule, moveTo 8.99m) ] "„Erneut“"
            }
            // Review von categorization-a008q: das Angebot hing nur an Buchung, Kategorie und Payee.
            test $"{place}: ändert sich der Betrag, das Memo oder der Payee der Buchung, verschwindet das Angebot, und eine späte Antwort zum alten Stand zählt nicht" {
                for name, edit in
                    [ "Betrag", AmountSet (video.Id, Ok { PreviousAmount = video.Amount; AmountChange = AmountChanged; CurrentAmount = eur -10.99m; CounterpartEntryId = None })
                      "Memo", MemoSet (video.Id, Ok { PreviousMemo = video.Memo; MemoChange = MemoChanged; CurrentMemo = None })
                      "Payee", PayeeSet (video.Id, Ok { PreviousPayee = video.Payee; PayeeChange = PayeeChanged; CurrentPayee = Some "Anderer" }) ] do
                    Expect.isNone (step edit (offered start)).RuleOffer $"{name}: Angebot weg"
                    let asked, _ = changedTo video (start ())
                    for verdict in [ newPrice; RuleVerdict.OfferNewRule ] do
                        let late = asked |> step edit |> step (RuleOfferChecked (video.Id, videoSubject, lebensmittel, Ok verdict))
                        Expect.isNone late.RuleOffer $"{name}: späte Antwort {verdict}"
            }
            // Review von categorization-gkrpn: die Kategorie ging zurück, die Regel galt danach still beim neuen Betrag.
            test $"{place}: Solange der Betrag der Regel läuft, geht die Kategorie nicht zurück" {
                let changing = offered start |> step StartRuleAmountChange
                let undoing = changing |> step (saved 9.99m) |> step StartUndoRuleAmount
                for name, model in [ "„Ändern“", changing; "„Rückgängig“", undoing ] do
                    for msg in StartUndoCategory (video.Id, changed.Previous) :: (if place = "Karte" then [ ReviewKey KeyUndo; ReviewUndoField ] else []) do
                        let after, sent, _ = run msg model
                        Expect.isEmpty sent $"{name} läuft, {msg} schickt nichts"
                        Expect.equal after.RuleOffer model.RuleOffer $"{name} läuft, {msg} lässt das Angebot stehen"
            }
            test $"{place}: ×, eine andere Kategorie und der Wechsel der Buchung nehmen das Angebot weg" {
                for name, msg in
                    [ "×", RuleOfferDismissed
                      "Kategorie", StartSetEntryCategory (video.Id, Some haushalt)
                      "Rückgängig", StartUndoCategory (video.Id, changed.Previous)
                      "Wechsel", (if place = "Karte" then ReviewSkip else OpenDetail other) ] do
                    Expect.isNone (step msg (offered start)).RuleOffer name
            }
        test "Mit offenen „Details“ steht der neue Preis dort und nicht zugleich auf der Karte" {
            let card = offered (snd places.[1])
            Expect.isSome (cardRulesFor card (shownEntry card)).NewPrice "auf der Karte"
            let inDetail = { card with Review = card.Review |> Option.map (fun r -> { r with DetailShown = true }) }
            Expect.isNone (cardRulesFor inDetail (shownEntry inDetail)).NewPrice "nicht auf der Karte"
            Expect.isSome (priceOf inDetail) "im Detail"
        }
        test "Ohne Payee kommt das Angebot auch, wenn die Regel auf das Memo passt" {
            let bare = { video with Payee = None }
            let bareSubject = { videoSubject with Payee = "" }
            let asked, sent = changedTo bare (modelWith [ bare ])
            Expect.contains sent (RunCheckRuleOffer (bare.Id, bareSubject, lebensmittel)) "gefragt"
            Expect.isSome (step (RuleOfferChecked (bare.Id, bareSubject, lebensmittel, Ok newPrice)) asked |> priceOf) "Angebot"
        }
        test "Gehört die Antwort zu einer Änderung, deren Karte schon weg ist, meldet sich nur ein Fehler" {
            let gone = offered (snd places.[1]) |> step StartRuleAmountChange |> step ReviewSkip
            let refused = AmountCallFailed (Client.CallRefused "Datenbankfehler")
            Expect.equal (step (saved 9.99m) gone).Review gone.Review "gelungen: still"
            let after = step (failed 9.99m refused) gone
            let line = after.Review |> Option.bind (fun r -> r.Last) |> Option.map reviewLastLine
            Expect.equal line (Some { Tone = FeedbackError; Action = "Betrag nicht geändert"; Detail = "Datenbankfehler"; Button = None }) "Zeile unter dem Knopf"
            let inLedger = offered (snd places.[0]) |> step StartRuleAmountChange |> step CloseDetail
            let _, _, external = run (failed 9.99m refused) inLedger
            Expect.equal external (ShowToast ("Betrag nicht geändert: Datenbankfehler", ToastError)) "im Kassenbuch der Toast"
            // „Rückgängig“ scheiterte: die Regel gilt weiter beim neuen Betrag.
            let undone = offered (snd places.[1]) |> step StartRuleAmountChange |> step (saved 9.99m) |> step StartUndoRuleAmount |> step ReviewSkip
            let undoLine = (step (failed 8.99m refused) undone).Review |> Option.bind (fun r -> r.Last) |> Option.map (fun last -> (reviewLastLine last).Action)
            Expect.equal undoLine (Some "Betrag nicht zurückgesetzt") "Zeile nach „Rückgängig“"
        }
        test "Auf der Karte nimmt Z nach „Ändern“ erst den Betrag der Regel zurück" {
            let changedRule = offered (snd places.[1]) |> step StartRuleAmountChange |> step (saved 9.99m)
            let _, sent, _ = run (ReviewKey KeyUndo) changedRule
            Expect.equal sent [ RunSetRuleAmount (video.Id, videoRule, moveTo 8.99m) ] "der Betrag ist die jüngste Aktion"
            let _, before, _ = run (ReviewKey KeyUndo) (offered (snd places.[1]))
            Expect.isTrue (before |> List.exists (function RunUndoCategory _ -> true | _ -> false)) "vorher die Kategorie"
        }
        test "Z nimmt den Betrag der Regel nur zurück, solange er die jüngste Aktion der Karte ist" {
            let withLine (model: Model) : Model =
                let line = { EntryId = other.Id; Kind = LastConfirmed; Payee = None; Outcome = LastDone; Act = Some (LastUndo (UndoSkipped other.Id)) }
                { model with Review = model.Review |> Option.map (fun r -> { r with Clock = r.Clock + 1; LastStamp = r.Clock + 1; Last = Some line }) }
            let change = step StartRuleAmountChange >> step (saved 9.99m)
            let card = offered (snd places.[1])
            Expect.isTrue (card |> withLine |> change |> ruleAmountUndoIsLatest) "nach der Zeile geändert"
            Expect.isFalse (card |> change |> withLine |> ruleAmountUndoIsLatest) "danach kam etwas Jüngeres"
        }
        test "Der Aufruf ändert nur den Betrag der Regel und trennt Konflikt, Ablehnung und verlorene Antwort" {
            let collision : RuleCollision =
                { RuleId = videoRule; RuleName = "Markt"; CategoryId = haushalt; CategoryName = "Essen"; SharedEntries = 2; LatestPayee = None; LatestDate = DateTime.Today }
            let undecided = RulesError.PrecedenceUndecided [ collision ]
            let seen = ResizeArray<RuleChange>()
            let answerOf (result: unit -> RulesResult<Rule>) =
                let call change = async { seen.Add change; return result () }
                [ Tests.CmdTiming.firstDispatchedAfter 5000 (Components.Ledger.State.setRuleAmountCmd call (video.Id, videoRule, moveTo 9.99m)) |> fst ]
            let rule : Rule =
                { Id = videoRule; Name = "Videoabo"; Pattern = "appshop"; PatternType = Contains; TargetField = Combined; CategoryId = lebensmittel
                  CategoryName = "Streaming"; PayeeOverride = Some "X"; Amount = Some (eur 9.99m); Enabled = true; CreatedAt = DateTime.Today; UpdatedAt = DateTime.Today }
            Expect.equal (answerOf (fun () -> Ok rule)) [ saved 9.99m ] "gelungen"
            Expect.equal
                (Seq.head seen)
                { Id = videoRule; Name = None; Pattern = None; PatternType = None; TargetField = None; CategoryId = None
                  PayeeOverride = PayeeOverrideChange.Keep; Amount = RuleAmountChange.Set (eur 9.99m); Enabled = None; Precedence = [] }
                "nur der Betrag, kein Vorrang"
            Expect.equal (answerOf (fun () -> Error undecided)) [ failed 9.99m (AmountUndecided (rulesErrorToString undecided)) ] "Konflikt"
            Expect.equal (answerOf (fun () -> Error (RulesError.DatabaseError ("x", "Kaputt.")))) [ failed 9.99m (AmountCallFailed (Client.CallRefused "Kaputt.")) ] "abgelehnt"
            match answerOf (fun () -> failwith "weg") with
            | [ RuleAmountSet (_, _, _, Error (AmountCallFailed (Client.CallBroken _))) ] -> ()
            | other -> failtest $"{other}"
        }
    ]
