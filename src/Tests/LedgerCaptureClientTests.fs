module LedgerCaptureClientTests

// "Neue Buchung" im Kassenbuch, Client-`update` unter .NET (ledger-at63w): Vorbelegung, Zuletzt-Chips,
// Kategorie zum Payee, Sperre während "Buchung anlegen" (alle Reihenfolgen, Doktrin Punkt 20),
// sichtbare Fehler und die Rückmeldung mit "Rückgängig". Die `Run*`-Nachrichten mit `Client.Api`
// werden nur als ausgehende Nachricht geprüft, nie ausgeführt.

open System
open Expecto
open Shared.Domain
open Types
open Components.Ledger.Types
open Client.DesignSystem

let private bar = Guid.Parse "0195c000-0000-7000-8000-0000000000b1"
let private tagesgeld = Guid.Parse "0195c000-0000-7000-8000-0000000000b2"
let private giro = Guid.Parse "0195c000-0000-7000-8000-0000000000b3"
let private barY = YnabAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000000c1")
let private tagesgeldY = YnabAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000000c2")
let private giroY = YnabAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000000c3")
let private food = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000000d1")
let private fuel = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000000d2")
let private today = DateTime(2026, 11, 8)

let private template : LedgerBookingTemplate =
    { AccountId = tagesgeld; Payee = "Wochenmarkt"; Target = Some (BookOnCategory food); Amount = 23m; IsOutflow = true; Memo = Some "Obst" }

let private defaults : LedgerBookingDefaults =
    { Today = today; ImportAccountId = Some giro; LastUsedAccountId = Some tagesgeld; QuickAddAccountId = None; Recent = [ template ] }

let private account id name ynab : LedgerAccountView =
    { Id = id; Name = name; Kind = LedgerBankAccount; OnBudget = true; YnabAccountId = Some ynab; Closed = false }

/// Die Sicht „Übertragsziele“ (ledger-fb961): Ziel und Konto-Auswahl von „Neue Buchung“, mit Kassenbuch-Konto-Id.
let private budget : TransferTargetView list =
    [ for id, ynab, name in [ bar, barY, "Bar"; tagesgeld, tagesgeldY, "Tagesgeld ING"; giro, giroY, "Girokonto" ] ->
        { AccountId = LedgerAccountId id; Name = name; Balance = { Amount = 0m; Currency = "EUR" }; YnabAccountId = Some ynab } ]

/// Die Ablehnung des Servers, wie das Formular sie hält.
let private closedAccount : FailureLine = { Tone = FeedbackError; Title = "Nicht angelegt"; Reason = "Das Konto ist geschlossen." }

let private baseModel (filter: AccountFilter option) : Model =
    let model, _ = Components.Ledger.State.init ()
    { model with
        Accounts =
            Success
                { Accounts = [ account bar "Bar" barY; account tagesgeld "Tagesgeld ING" tagesgeldY; account giro "Girokonto" giroY ]
                  DefaultAccountId = Some giro }
        TransferTargets = Success budget
        SelectedFilter = filter }

let private depot = Guid.Parse "0195c000-0000-7000-8000-0000000000b4"
let private haushalt = Guid.Parse "0195c000-0000-7000-8000-0000000000b5"

/// Ein BB-eigenes Konto (ohne YNAB-Id, ledger-zhcmq).
let private ownAccount id name onBudget : LedgerAccountView =
    { Id = id; Name = name; Kind = LedgerBankAccount; OnBudget = onBudget; YnabAccountId = None; Closed = false }

/// Wie `baseModel`, dazu ein BB-eigenes Konto im Budget (Haushaltskasse, auch in der Sicht „Übertragsziele“) und eines
/// außerhalb (Depot Direkt), in der Kontenliste nach Name wie vom Server.
let private ownModel (filter: AccountFilter option) : Model =
    let model = baseModel filter
    { model with
        Accounts =
            Success
                { Accounts =
                    [ account bar "Bar" barY
                      ownAccount depot "Depot Direkt" false
                      account giro "Girokonto" giroY
                      ownAccount haushalt "Haushaltskasse" true
                      account tagesgeld "Tagesgeld ING" tagesgeldY ]
                  DefaultAccountId = Some giro }
        TransferTargets =
            Success (budget @ [ { AccountId = LedgerAccountId haushalt; Name = "Haushaltskasse"; Balance = { Amount = 0m; Currency = "EUR" }; YnabAccountId = None } ]) }

let private run (msg: Msg) (model: Model) : Model * Msg list * ExternalMsg =
    let model', cmd, external = Components.Ledger.State.update msg model
    let sent = ResizeArray<Msg>()
    for sub in cmd do
        sub sent.Add
    model', List.ofSeq sent, external

let private step (msg: Msg) (model: Model) : Model =
    let model', _, _ = run msg model
    model'

/// Das Formular nach "+ Buchung" und der geladenen Vorbelegung.
let private opened (filter: AccountFilter option) : Model =
    baseModel filter |> step OpenCapture |> step (CaptureDefaultsLoaded (Ok defaults))

let private formOf (model: Model) : Components.Ledger.Capture.CaptureForm =
    match model.Capture with
    | Some c -> c.Form
    | None -> failtest "Formular erwartet"

let private captureOf (model: Model) : Components.Ledger.Capture.CaptureState =
    match model.Capture with
    | Some c -> c
    | None -> failtest "Formular erwartet"

/// Alle Reihenfolgen einer Liste (für die Zustandsregeln, Doktrin Punkt 20).
let rec private permutations (xs: 'a list) : 'a list list =
    match xs with
    | [] -> [ [] ]
    | _ ->
        xs
        |> List.indexed
        |> List.collect (fun (i, x) ->
            let rest = xs |> List.indexed |> List.filter (fun (j, _) -> j <> i) |> List.map snd
            permutations rest |> List.map (fun p -> x :: p))

let private submitCalls (sent: Msg list) : LedgerBookingRequest list =
    sent |> List.choose (function RunSubmitCapture r -> Some r | _ -> None)

let private created : LedgerBookingCreated =
    { EntryId = Guid.Parse "0195c000-0000-7000-8000-0000000000e1"; AccountName = "Bar" }

[<Tests>]
let openTests =
    testList "Neue Buchung: Öffnen und Vorbelegung (ledger-at63w)" [
        testCase "+ Buchung öffnet das Formular, schließt das Detail und lädt die Vorbelegung" <| fun () ->
            let model, sent, _ = run OpenCapture (baseModel None)
            Expect.isSome model.Capture "offen"
            Expect.isNone model.DetailFor "kein Detail"
            Expect.contains sent RunLoadCaptureDefaults "Vorbelegung"

        testCase "das Konto kommt aus dem Kassenbuch-Filter, das Datum ist heute" <| fun () ->
            let form = formOf (opened (Some (OneAccount bar)))
            Expect.equal form.AccountId (Some bar) "Filter-Konto"
            Expect.equal form.Date (DateField.ValidDate today) "heute"

        testCase "ohne Filter-Konto gilt das zuletzt genutzte" <| fun () ->
            Expect.equal (formOf (opened (Some AllAccounts))).AccountId (Some tagesgeld) "zuletzt genutzt"

        // ledger-ea70s: ohne Kontofilter (Alle Konten, Übersicht) das Quick-Add-Konto, sonst das zuletzt genutzte.
        testCase "ohne Filter-Konto gilt das Quick-Add-Konto vor dem zuletzt genutzten" <| fun () ->
            let withQuickAdd = { defaults with QuickAddAccountId = Some bar }
            let form filter =
                baseModel filter |> step OpenCapture |> step (CaptureDefaultsLoaded (Ok withQuickAdd)) |> formOf
            Expect.equal (form (Some AllAccounts)).AccountId (Some bar) "Alle Konten"
            Expect.equal (form None).AccountId (Some bar) "ohne Filter"
            Expect.equal (form (Some (OneAccount tagesgeld))).AccountId (Some tagesgeld) "ein gefiltertes Konto geht vor"

        testCase "ein nicht buchbares Quick-Add-Konto belegt nichts vor, es gilt das zuletzt genutzte" <| fun () ->
            let withImport = { defaults with QuickAddAccountId = Some giro }
            let form = baseModel (Some AllAccounts) |> step OpenCapture |> step (CaptureDefaultsLoaded (Ok withImport)) |> formOf
            Expect.equal form.AccountId (Some tagesgeld) "zuletzt genutzt"

        testCase "auf der Übersicht zählt ein Kontofilter des Kassenbuchs nicht" <| fun () ->
            let withQuickAdd = { defaults with QuickAddAccountId = Some bar }
            let model =
                baseModel (Some (OneAccount tagesgeld))
                |> step OpenCaptureUnfiltered
                |> step (CaptureDefaultsLoaded (Ok withQuickAdd))
            Expect.equal (formOf model).AccountId (Some bar) "Quick-Add-Konto statt des Filters"

        testCase "kommen die Konten nach der Vorbelegung, wird auch das Quick-Add-Konto nachgesetzt" <| fun () ->
            let withQuickAdd = { defaults with QuickAddAccountId = Some bar }
            let model =
                { baseModel None with TransferTargets = NotAsked }
                |> step OpenCapture
                |> step (CaptureDefaultsLoaded (Ok withQuickAdd))
            Expect.isNone (formOf model).AccountId "noch keine wählbaren Konten"
            Expect.equal (formOf (step (TransferTargetsLoaded (0, Ok budget)) model)).AccountId (Some bar) "nachgesetzt"

        testCase "ein Zuletzt-Chip belegt das Konto des Chips, auch über dem Quick-Add-Konto" <| fun () ->
            let withQuickAdd = { defaults with QuickAddAccountId = Some bar }
            let model =
                baseModel None
                |> step OpenCapture
                |> step (CaptureDefaultsLoaded (Ok withQuickAdd))
                |> step (ApplyCaptureTemplate template)
            Expect.equal (formOf model).AccountId (Some tagesgeld) "Konto des Chips"

        testCase "steht der Filter auf dem Import-Konto, wird es nicht vorbelegt" <| fun () ->
            Expect.equal (formOf (opened (Some (OneAccount giro)))).AccountId (Some tagesgeld) "nie das Import-Konto"

        testCase "kommen die Budget-Konten nach der Vorbelegung, wird das Konto nachgesetzt" <| fun () ->
            let model =
                { baseModel (Some (OneAccount bar)) with TransferTargets = NotAsked }
                |> step OpenCapture
                |> step (CaptureDefaultsLoaded (Ok defaults))
            Expect.isNone (formOf model).AccountId "noch keine wählbaren Konten"
            let model' = step (TransferTargetsLoaded (0, Ok budget)) model
            Expect.equal (formOf model').AccountId (Some bar) "nachgesetzt"

        // Regression (Review ledger-at63w): kamen die Kassenbuch-Konten zuletzt (Deep Link), blieb das Konto leer.
        testCase "kommen die Kassenbuch-Konten nach der Vorbelegung, wird das Konto nachgesetzt" <| fun () ->
            let accounts = (baseModel None).Accounts
            let model =
                { baseModel (Some (OneAccount bar)) with Accounts = NotAsked }
                |> step OpenCapture
                |> step (CaptureDefaultsLoaded (Ok defaults))
            Expect.isNone (formOf model).AccountId "noch keine Konten"
            match accounts with
            | Success view ->
                let model' = step (AccountsLoaded (0, Ok view)) model
                Expect.equal (formOf model').AccountId (Some bar) "nachgesetzt"
            | _ -> failtest "Konten erwartet"

        // Bug ledger-h5d5q: ohne Id am Aufruf bucht ein zweiter Tipp nach verlorener Antwort noch einmal.
        testCase "zwei nacheinander geöffnete Formulare haben verschiedene Ids, ein Formular behält seine bis zum Erfolg" <| fun () ->
            /// "+ Buchung" samt den Nachrichten, die beim Öffnen kommen.
            let openWithId model =
                let opened, sent, _ = run OpenCapture model
                let withId = sent |> List.filter (function CaptureIdDrawn _ -> true | _ -> false) |> List.fold (fun m msg -> step msg m) opened
                withId |> step (CaptureDefaultsLoaded (Ok defaults)) |> step (SetCaptureAmount "8,60")
            let submittedId model =
                let sending, sent, _ = run SubmitCapture model
                match submitCalls sent with
                | [ request ] -> sending, request.EntryId
                | other -> failtest $"genau ein Aufruf erwartet: {other}"
            let sending, first = submittedId (openWithId (baseModel None))
            Expect.isSome first "Id am Aufruf"
            let failed = sending |> step (CaptureSubmitted (Error (Client.CallBroken "Antwort fehlt"))) |> step (SetCaptureAmount "9,60")
            let sendingAgain, again = submittedId failed
            Expect.equal again first "dieselbe Id nach dem Fehlschlag, auch mit geändertem Betrag"
            let _, afterSuccess = submittedId (sendingAgain |> step (CaptureSubmitted (Ok created)) |> openWithId)
            Expect.isSome afterSuccess "Id im zweiten Formular"
            Expect.notEqual afterSuccess first "neues Formular, neue Id"

        testCase "ein Detail schließt das Formular" <| fun () ->
            let entry = LedgerSelectionTests.entryOf 1 -5m false false
            let model = step (OpenDetail entry) (opened None)
            Expect.isNone model.Capture "Formular zu"
    ]

let private barTemplate (payee: string) (memo: string option) : LedgerBookingTemplate =
    { AccountId = bar; Payee = payee; Target = Some (BookOnCategory fuel); Amount = 5m; IsOutflow = true; Memo = memo }

/// Vorlagen auf zwei Konten, so wie der Server sie liefert: je Konto neueste zuerst (ledger-sre0f).
let private twoAccounts : LedgerBookingDefaults =
    { defaults with
        Recent =
            [ barTemplate "Anastasia" (Some "Putzen")
              barTemplate "Kiosk" None
              template
              { template with Payee = "Bäckerei Lange"; Amount = 8.60m; Memo = None } ] }

let private recentOf (model: Model) : string list =
    let capture = captureOf model
    match capture.Defaults with
    | Success d -> Components.Ledger.Capture.templatesFor capture.Form.AccountId d |> List.map (fun t -> t.Payee)
    | _ -> failtest "Vorbelegung erwartet"

[<Tests>]
let recentPerAccountTests =
    testList "Neue Buchung: Zuletzt-Chips des gewählten Kontos (ledger-sre0f)" [
        testCase "nur die Vorlagen des gewählten Kontos, in der Reihenfolge vom Server" <| fun () ->
            let shown = Components.Ledger.Capture.templatesFor (Some bar) twoAccounts |> List.map (fun t -> t.Payee)
            Expect.equal shown [ "Anastasia"; "Kiosk" ] "nur Bar"
            let other = Components.Ledger.Capture.templatesFor (Some tagesgeld) twoAccounts |> List.map (fun t -> t.Payee)
            Expect.equal other [ "Wochenmarkt"; "Bäckerei Lange" ] "nur Tagesgeld"

        testCase "ohne gewähltes Konto keine Chips" <| fun () ->
            Expect.isEmpty (Components.Ledger.Capture.templatesFor None twoAccounts) "keine"

        testCase "höchstens fünf" <| fun () ->
            let many = { defaults with Recent = [ for i in 1..7 -> barTemplate $"P{i}" None ] }
            Expect.equal (Components.Ledger.Capture.templatesFor (Some bar) many).Length 5 "fünf"

        testCase "wechselt das Konto im Formular, zeigt Zuletzt sofort dessen Vorlagen, ohne neue Anfrage" <| fun () ->
            let model =
                baseModel (Some (OneAccount bar)) |> step OpenCapture |> step (CaptureDefaultsLoaded (Ok twoAccounts))
            Expect.equal (recentOf model) [ "Anastasia"; "Kiosk" ] "Bar vorbelegt"
            let model', sent, _ = run (ChooseCaptureAccount tagesgeld) model
            Expect.equal (recentOf model') [ "Wochenmarkt"; "Bäckerei Lange" ] "Tagesgeld"
            Expect.isEmpty sent "keine neue Anfrage"

        testCase "ein Chip füllt das Memo der Vorlage, ein zweiter ohne Memo lässt kein altes stehen, das Datum bleibt" <| fun () ->
            let start = baseModel (Some (OneAccount bar)) |> step OpenCapture |> step (CaptureDefaultsLoaded (Ok twoAccounts))
            let first = start |> step (ApplyCaptureTemplate (barTemplate "Anastasia" (Some "Putzen")))
            Expect.equal (formOf first).Memo "Putzen" "Memo der Vorlage"
            let second = first |> step (ApplyCaptureTemplate (barTemplate "Kiosk" None))
            Expect.equal (formOf second).Memo "" "kein altes Memo"
            Expect.equal (formOf second).Date (DateField.ValidDate today) "Datum bleibt"

        testCase "der Text des Chips bleibt Payee und Betrag, ohne Memo" <| fun () ->
            Expect.equal (Components.Ledger.Capture.templateLabel (barTemplate "Anastasia" (Some "Putzen"))) "Anastasia · 5,00" "ohne Memo"

        // Review nach ledger-sre0f: Der Key bestand aus Konto und Chip-Text. Zwei Vorlagen mit gleichem Payee und
        // Betrag, aber anderem Ziel oder anderer Richtung bekamen denselben React-Key.
        testCase "Vorlagen mit gleichem Text, aber anderem Ziel oder anderer Richtung haben verschiedene Keys" <| fun () ->
            let a = barTemplate "Anastasia" None
            let otherTarget = { a with Target = Some (BookAsTransfer (LedgerAccountId (Guid.NewGuid()))) }
            let inflow = { a with IsOutflow = false }
            let keys = [ a; otherTarget; inflow ] |> List.map Components.Ledger.Capture.templateKey
            Expect.equal (List.distinct keys).Length 3 "drei Keys"
            Expect.equal
                (Components.Ledger.Capture.templateLabel otherTarget)
                (Components.Ledger.Capture.templateLabel a)
                "derselbe Text"

        // Review nach ledger-sre0f (Roman, 2026-11-14): Einnahme und Ausgabe mit gleichem Payee und Betrag sahen im
        // Chip gleich aus.
        testCase "eine Einnahme steht im Chip mit Plus, eine Ausgabe ohne Vorzeichen" <| fun () ->
            let outflow = barTemplate "Anastasia" None
            let inflow = { outflow with IsOutflow = false }
            Expect.equal (Components.Ledger.Capture.templateLabel outflow) "Anastasia · 5,00" "Ausgabe"
            Expect.equal (Components.Ledger.Capture.templateLabel inflow) "Anastasia · +5,00" "Einnahme"
    ]

[<Tests>]
let fillTests =
    testList "Neue Buchung: Zuletzt-Chip und Kategorie zum Payee (ledger-at63w)" [
        testCase "ein Zuletzt-Chip füllt Payee, Kategorie, Betrag und Konto" <| fun () ->
            let form = formOf (opened (Some (OneAccount bar)) |> step (ApplyCaptureTemplate template))
            Expect.equal form.Payee "Wochenmarkt" "Payee"
            Expect.equal form.Target (Some (BookOnCategory food)) "Kategorie"
            Expect.equal form.AmountText "23,00" "Betrag"
            Expect.equal form.AccountId (Some tagesgeld) "Konto"
            Expect.isTrue form.IsOutflow "Ausgabe"

        testCase "die Kategorie zum Payee wird übernommen, solange kein Ziel gewählt ist" <| fun () ->
            let model =
                opened None
                |> step (SetCapturePayee "Tankstelle")
            let _, sent, _ = run CommitCapturePayee model
            Expect.equal sent [ RunLoadCapturePayeeCategory "Tankstelle" ] "Abfrage"
            let form = formOf (step (CapturePayeeCategoryLoaded ("Tankstelle", Ok (Some fuel))) model)
            Expect.equal form.Target (Some (BookOnCategory fuel)) "vorbelegt"

        testCase "ein gewähltes Ziel überschreibt die Kategorie zum Payee nicht" <| fun () ->
            let model =
                opened None
                |> step (ChooseCaptureTarget (Some (BookAsTransfer (LedgerAccountId bar))))
                |> step (SetCapturePayee "Tankstelle")
            let _, sent, _ = run CommitCapturePayee model
            Expect.isEmpty sent "keine Abfrage"
            let form = formOf (step (CapturePayeeCategoryLoaded ("Tankstelle", Ok (Some fuel))) model)
            Expect.equal form.Target (Some (BookAsTransfer (LedgerAccountId bar))) "Ziel bleibt"

        testCase "eine Antwort zu einem alten Payee wird verworfen" <| fun () ->
            let model = opened None |> step (SetCapturePayee "Bäckerei")
            let form = formOf (step (CapturePayeeCategoryLoaded ("Tankstelle", Ok (Some fuel))) model)
            Expect.isNone form.Target "kein Ziel"
    ]

[<Tests>]
let submitTests =
    testList "Neue Buchung: Buchung anlegen (ledger-at63w)" [
        testCase "Buchung anlegen schickt den Aufruf mit Konto, Betrag ohne Vorzeichen und Richtung" <| fun () ->
            let model =
                opened (Some (OneAccount bar))
                |> step (SetCaptureAmount "8,60")
                |> step (SetCapturePayee "Bäckerei Lange")
                |> step (SetCaptureDirection false)
            let model', sent, _ = run SubmitCapture model
            Expect.isTrue (captureOf model').Saving "läuft"
            match sent with
            | [ RunSubmitCapture request ] ->
                Expect.equal (request.AccountId, request.Amount, request.IsOutflow, request.PayeeName) (bar, 8.60m, false, "Bäckerei Lange") "Aufruf"
                Expect.equal request.Date today "Datum"
            | other -> failtest $"genau ein Aufruf erwartet: {other}"

        testCase "ohne Betrag und Konto bleiben die Fehler im Formular, kein Aufruf" <| fun () ->
            let model = { opened None with Capture = (opened None).Capture |> Option.map (fun c -> { c with Form = { c.Form with AccountId = None } }) }
            let model', sent, _ = run SubmitCapture model
            Expect.equal sent [ RevealCaptureAmountError ] "kein Aufruf, nur Fokus ins Betragsfeld"
            let capture = captureOf model'
            Expect.equal
                (capture.AmountError, capture.AccountError, capture.SubmitFailure)
                (Some Components.Ledger.Capture.amountEmptyText, Some Components.Ledger.Capture.accountMissingText, None)
                "beide Fehler am Feld, keiner gesammelt"

        // Bug ledger-vf6z5: der Betragsfehler stand gesammelt am Formularende, das Feld bekam weder Fokus noch
        // Markierung (Styleguide §5, Vorbild Sheet "Betrag" aus ledger-q42pg).
        // Review a3f7eb1d..982bdf79: ein leeres Feld meldete „Betrag nicht lesbar, etwa 12,50“, obwohl nichts
        // getippt war. Leer heißt jetzt „Betrag fehlt“, unlesbar bleibt beim Satz mit dem Beispiel.
        testCase "ein leerer oder unlesbarer Betrag schickt keinen Aufruf, nur Fokus und die passende Meldung ins Bild" <| fun () ->
            for text, expected in
                [ "", Components.Ledger.Capture.amountEmptyText
                  "   ", Components.Ledger.Capture.amountEmptyText
                  "abc", Components.Ledger.Capture.amountInvalidText ] do
                let model = opened (Some (OneAccount bar)) |> step (SetCaptureAmount text)
                let model', sent, external = run SubmitCapture model
                Expect.equal sent [ RevealCaptureAmountError ] $"nur der Fokus-Effekt bei '{text}'"
                Expect.equal external NoOp "kein Toast"
                Expect.equal (captureOf model').AmountError (Some expected) $"Fehler am Feld bei '{text}'"
                Expect.isFalse (captureOf model').Saving "bedienbar"

        testCase "ein Betrag von 0 meldet sich am Feld mit Fokus" <| fun () ->
            let model = opened (Some (OneAccount bar)) |> step (SetCaptureAmount "0")
            let model', sent, _ = run SubmitCapture model
            Expect.equal sent [ RevealCaptureAmountError ] "nur der Fokus-Effekt"
            Expect.equal (captureOf model').AmountError (Some Components.Ledger.Capture.amountZeroText) "Fehler am Feld"

        testCase "ein gültiger Betrag ohne Konto gibt keinen Fokus-Effekt" <| fun () ->
            let model =
                { opened None with
                    Capture = (opened None).Capture |> Option.map (fun c -> { c with Form = { c.Form with AccountId = None } }) }
                |> step (SetCaptureAmount "8,60")
            let model', sent, _ = run SubmitCapture model
            Expect.isEmpty sent "kein Aufruf, kein Fokus"
            let capture = captureOf model'
            Expect.equal (capture.AmountError, capture.AccountError) (None, Some Components.Ledger.Capture.accountMissingText) "nur der Kontofehler"

        testCase "Fokus und Meldung ins Bild: ein Effekt, das Modell bleibt" <| fun () ->
            let rejected = opened (Some (OneAccount bar)) |> step SubmitCapture
            let model, cmd, external = Components.Ledger.State.update RevealCaptureAmountError rejected
            Expect.equal model rejected "Modell unverändert"
            Expect.equal (List.length cmd) 1 "genau ein Effekt"
            Expect.equal external NoOp "kein Toast"

        // Bug ledger-h5d5q: das Formular verwarf eine ungültige oder leere Eingabe im Datumsfeld und buchte still das
        // alte Datum. Die Eingabe geht hier als Text durch `classifyDateText`, wie das Feld sie meldet.
        testCase "mit ungültigem oder leerem Datum schickt Buchung anlegen nichts ab, das Feld ist rot, die Eingabe bleibt" <| fun () ->
            for text in [ "31.02.2026"; "2026-11-08"; "" ] do
                let entry = DateField.classifyDateText text
                let model = opened (Some (OneAccount bar)) |> step (SetCaptureAmount "8,60") |> step (SetCaptureDate entry)
                let model', sent, external = run SubmitCapture model
                Expect.equal sent [ RevealCaptureDateError ] $"kein Aufruf, nur Fokus ins Datumsfeld bei '{text}'"
                Expect.equal external NoOp "kein Toast"
                Expect.isFalse (captureOf model').Saving "bedienbar"
                Expect.equal (formOf model').Date entry $"Eingabe bleibt bei '{text}'"
                Expect.isTrue (Components.Ledger.Capture.dateInvalid (formOf model')) $"Feld rot bei '{text}'"

        testCase "fehlen Betrag und Datum, geht der Fokus in das obere Feld, den Betrag" <| fun () ->
            let _, sent, _ = opened (Some (OneAccount bar)) |> step (SetCaptureDate DateField.EmptyDate) |> run SubmitCapture
            Expect.equal sent [ RevealCaptureAmountError ] "Betrag zuerst"

        testCase "ein gültiges Datum nach einer ungültigen Eingabe geht an den Server" <| fun () ->
            let yesterday = today.AddDays -1.0
            let model =
                opened (Some (OneAccount bar))
                |> step (SetCaptureAmount "8,60")
                |> step (SetCaptureDate (DateField.InvalidDate "31.02.2026"))
                |> step (SetCaptureDate (DateField.ValidDate yesterday))
            Expect.isFalse (Components.Ledger.Capture.dateInvalid (formOf model)) "nicht mehr rot"
            let _, sent, _ = run SubmitCapture model
            Expect.equal (submitCalls sent |> List.map (fun r -> r.Date)) [ yesterday ] "Datum am Aufruf"

        testCase "Tippen im Betragsfeld nimmt den Betragsfehler zurück, der Kontofehler bleibt" <| fun () ->
            let rejected =
                { opened None with
                    Capture = (opened None).Capture |> Option.map (fun c -> { c with Form = { c.Form with AccountId = None } }) }
                |> step SubmitCapture
            let typed = captureOf (step (SetCaptureAmount "8") rejected)
            Expect.equal (typed.AmountError, typed.AccountError) (None, Some Components.Ledger.Capture.accountMissingText) "nur der Betragsfehler weg"

        testCase "ein Zuletzt-Chip füllt Betrag und Konto und nimmt beide Fehler zurück" <| fun () ->
            let rejected =
                { opened None with
                    Capture = (opened None).Capture |> Option.map (fun c -> { c with Form = { c.Form with AccountId = None } }) }
                |> step SubmitCapture
            let filled = captureOf (step (ApplyCaptureTemplate template) rejected)
            Expect.equal (filled.AmountError, filled.AccountError) (None, None) "keine Fehler mehr"

        testCase "die Wahl eines Kontos nimmt den Kontofehler zurück, der Betragsfehler bleibt" <| fun () ->
            let rejected =
                { opened None with
                    Capture = (opened None).Capture |> Option.map (fun c -> { c with Form = { c.Form with AccountId = None } }) }
                |> step SubmitCapture
            let chosen = captureOf (step (ChooseCaptureAccount bar) rejected)
            Expect.equal (chosen.AmountError, chosen.AccountError) (Some Components.Ledger.Capture.amountEmptyText, None) "nur der Kontofehler weg"

        testCase "ein Fehler vom Server bleibt im Formular stehen, die Eingaben auch" <| fun () ->
            let model =
                opened (Some (OneAccount bar))
                |> step (SetCaptureAmount "8,60")
                |> step SubmitCapture
                |> step (CaptureSubmitted (Error (Client.CallRefused "Das Konto ist geschlossen.")))
            let capture = captureOf model
            Expect.equal capture.SubmitFailure (Some closedAccount) "Fehler gesammelt über Buchung anlegen"
            Expect.equal (capture.AmountError, capture.AccountError) (None, None) "kein Feldfehler"
            Expect.isFalse capture.Saving "wieder bedienbar"
            Expect.equal capture.Form.AmountText "8,60" "Eingabe bleibt"

        // Bug ledger-h5d5q: ging nur die Antwort verloren, stand die Buchung im Kassenbuch, war aber nirgends zu sehen.
        testCase "nach einem Fehlschlag laden Liste und Kontostände nach, auch bei geschlossenem Formular" <| fun () ->
            let saving = opened (Some (OneAccount bar)) |> step (SetCaptureAmount "8,60") |> step SubmitCapture
            for name, model in [ "offen", saving; "geschlossen", baseModel None ] do
                for failure in [ Client.CallBroken "Antwort fehlt"; Client.CallRefused "Geht nicht" ] do
                    let _, sent, _ = run (CaptureSubmitted (Error failure)) model
                    Expect.equal sent [ RefreshEntries; LoadBalances ] $"{name}, {failure}"

        testCase "Schließen ist gesperrt, solange der Aufruf läuft" <| fun () ->
            let model = opened (Some (OneAccount bar)) |> step (SetCaptureAmount "1") |> step SubmitCapture
            Expect.isSome (step CloseCapture model).Capture "bleibt offen"

        testCase "nach dem Anlegen schließt das Formular, die Rückmeldung bietet Rückgängig" <| fun () ->
            let model = opened (Some (OneAccount bar)) |> step (SetCaptureAmount "1") |> step SubmitCapture
            let model', sent, external = run (CaptureSubmitted (Ok created)) model
            Expect.isNone model'.Capture "zu"
            Expect.contains sent RefreshEntries "Liste lädt im Hintergrund nach"
            match external with
            | PostFeedback note ->
                Expect.equal note.Tone FeedbackOk "✓"
                Expect.equal note.Action "Angelegt" "Aktion (ledger-gwr9j)"
                Expect.equal note.Detail (Some "Bar · -1,00 €") "ohne Payee: Konto · Betrag"
                Expect.equal note.Act (Some { Label = "Rückgängig"; Kind = UndoCapturedBooking created.EntryId }) "Rückgängig"
            | other -> failtest $"Rückmeldung mit Rückgängig erwartet: {other}"

        testCase "nach dem Anlegen mit Payee in einem anderen als dem gezeigten Konto: „Payee · Betrag · Konto“" <| fun () ->
            let model =
                opened (Some (OneAccount giro))
                |> step (ChooseCaptureAccount bar)
                |> step (SetCapturePayee "Bäckerei Kuhn")
                |> step (SetCaptureAmount "4,20")
                |> step SubmitCapture
            match run (CaptureSubmitted (Ok created)) model with
            | _, _, PostFeedback note -> Expect.equal note.Detail (Some "Bäckerei Kuhn · -4,20 € · Bar") "Konto dahinter"
            | _, _, other -> failtest $"Meldung erwartet: {other}"

        testCase "zweite Zeile nach „Angelegt“: Payee · Betrag, Konto nur außerhalb des gezeigten Kontos, ohne Payee Konto · Betrag" <| fun () ->
            let detail = Components.Ledger.Capture.createdDetail
            Expect.equal (detail (Some "Bäckerei Kuhn") "Bar" (Some -4.2m) true) "Bäckerei Kuhn · -4,20 €" "im gezeigten Konto"
            Expect.equal (detail (Some "Bäckerei Kuhn") "Bar" (Some -4.2m) false) "Bäckerei Kuhn · -4,20 € · Bar" "anderes Konto"
            Expect.equal (detail None "Bar" (Some -4.2m) true) "Bar · -4,20 €" "ohne Payee"
            Expect.equal (detail (Some "  ") "Bar" (Some 10m) false) "Bar · +10,00 €" "leerer Payee zählt als ohne"
            Expect.equal (detail (Some "Lohn") "Giro" None true) "Lohn" "ohne lesbaren Betrag"

        testCase "am PC zeigt das Panel danach die neue Buchung" <| fun () ->
            let model = { (opened (Some (OneAccount bar))) with DetailForm = DetailPanel } |> step (SetCaptureAmount "1") |> step SubmitCapture
            let _, sent, _ = run (CaptureSubmitted (Ok created)) model
            Expect.contains sent (OpenRouteEntry created.EntryId) "Detail der neuen Buchung"

        testCase "am Handy öffnet danach kein Detail" <| fun () ->
            let model = { (opened (Some (OneAccount bar))) with DetailForm = DetailSheet } |> step (SetCaptureAmount "1") |> step SubmitCapture
            let _, sent, _ = run (CaptureSubmitted (Ok created)) model
            Expect.isFalse (sent |> List.exists (function OpenRouteEntry _ -> true | _ -> false)) "kein Detail"

        testCase "Fehler beim Anlegen nach geschlossenem Formular: „Nicht angelegt“ rot mit Grund" <| fun () ->
            match run (CaptureSubmitted (Error (Client.CallRefused "Das Konto ist geschlossen."))) (baseModel None) with
            | _, _, PostFeedback note ->
                Expect.equal note { Tone = FeedbackError; Action = "Nicht angelegt"; Detail = Some "Das Konto ist geschlossen."; Act = None } "Meldung"
            | _, _, other -> failtest $"Meldung erwartet: {other}"

        testCase "Rückgängig an der Rückmeldung startet das Verwerfen der Buchung" <| fun () ->
            let id = created.EntryId
            Expect.equal (State.toastActionMsg (UndoCapturedBooking id)) (State.LedgerMsg (StartDiscardCaptured id)) "Nachricht"
            let _, sent, _ = run (StartDiscardCaptured id) (baseModel None)
            Expect.equal sent [ RunDiscardCaptured id ] "Aufruf"

        testCase "nach dem Verwerfen lädt die Liste im Hintergrund nach und das Detail der Buchung schließt" <| fun () ->
            let entry = { LedgerSelectionTests.entryOf 1 -5m false false with Id = created.EntryId }
            let model = { baseModel None with DetailFor = Some entry }
            let model', sent, external = run (CapturedDiscarded (entry.Id, Ok ())) model
            Expect.isNone model'.DetailFor "Detail zu"
            Expect.contains sent RefreshEntries "Liste lädt im Hintergrund nach"
            Expect.equal external NoOp "keine Meldung: die Zeile ist weg, die Leiste ist seit dem Tipp leer (ledger-gwr9j)"

        testCase "Verwerfen gescheitert: „Rückgängig nicht möglich“ rot mit Grund" <| fun () ->
            let id = created.EntryId
            let _, _, external = run (CapturedDiscarded (id, Error (Client.CallRefused "weg"))) (baseModel None)
            Expect.equal external (PostFeedback { Tone = FeedbackError; Action = "Rückgängig nicht möglich"; Detail = Some "weg"; Act = None }) "Meldung"
    ]

/// Alle Reihenfolgen von zwei Tipps auf "Buchung anlegen" und der Antwort (Erfolg oder Fehler),
/// gegen ein eigenes Orakel: ein Aufruf startet nur, wenn keiner läuft und das Formular offen ist;
/// ein Erfolg schließt das Formular, ein Fehler gibt es wieder frei (Doktrin Punkt 20).
[<Tests>]
let lockOrderTests =
    let ways =
        [ for answer in [ CaptureSubmitted (Ok created); CaptureSubmitted (Error (Client.CallRefused "kaputt")) ] do
              yield! permutations [ SubmitCapture; SubmitCapture; answer ] ]
        |> List.distinct
    testList "Neue Buchung: Sperre während Buchung anlegen (ledger-at63w)" [
        testCase "Jede Reihenfolge aus zwei Tipps und der Antwort sendet höchstens einen Aufruf" <| fun () ->
            for way in ways do
                let start = opened (Some (OneAccount bar)) |> step (SetCaptureAmount "8,60")
                // Orakel ohne den getesteten Code.
                let mutable isOpen, sending, expectedCalls = true, false, 0
                let mutable model, calls = start, 0
                for msg in way do
                    match msg with
                    | SubmitCapture ->
                        if isOpen && not sending then
                            sending <- true
                            expectedCalls <- expectedCalls + 1
                    | CaptureSubmitted (Ok _) ->
                        isOpen <- false
                        sending <- false
                    | CaptureSubmitted (Error _) -> sending <- false
                    | _ -> ()
                    let model', sent, _ = run msg model
                    model <- model'
                    calls <- calls + List.length (submitCalls sent)
                Expect.equal calls expectedCalls $"Aufrufe bei {way}"
                Expect.equal model.Capture.IsSome isOpen $"offen oder zu bei {way}"
                Expect.equal (model.Capture |> Option.exists (fun c -> c.Saving)) sending $"Sperre bei {way}"
    ]

/// Regression (Review ledger-at63w): eine späte Antwort der Vorbelegung baute das Formular neu und
/// leerte Romans Eingaben (Öffnen, Schließen, Öffnen; die erste Antwort kommt, Roman tippt, die zweite
/// kommt). Dazu zeigte "Erneut versuchen" kein Laden, und zwei Tipps schickten zwei Anfragen.
[<Tests>]
let defaultsOrderTests =
    testList "Neue Buchung: späte Antworten der Vorbelegung (ledger-at63w)" [
        testCase "eine zweite Antwort der Vorbelegung lässt die Eingaben stehen" <| fun () ->
            let model =
                baseModel (Some (OneAccount bar))
                |> step OpenCapture
                |> step CloseCapture
                |> step OpenCapture
                |> step (CaptureDefaultsLoaded (Ok defaults))
                |> step (SetCaptureAmount "8,60")
                |> step (ChooseCaptureAccount tagesgeld)
                |> step (CaptureDefaultsLoaded (Ok defaults))
            Expect.equal (formOf model).AmountText "8,60" "Betrag bleibt"
            Expect.equal (formOf model).AccountId (Some tagesgeld) "Konto bleibt"

        testCase "ein später Fehler nach geladener Vorbelegung lässt das Formular stehen" <| fun () ->
            let model = opened None |> step (SetCaptureAmount "8,60") |> step (CaptureDefaultsLoaded (Error "weg"))
            Expect.isTrue (RemoteData.isSuccess (captureOf model).Defaults) "Vorbelegung bleibt"
            Expect.equal (formOf model).AmountText "8,60" "Betrag bleibt"

        testCase "Jede Reihenfolge aus zwei Tipps auf Erneut versuchen und der Antwort lädt höchstens einmal" <| fun () ->
            let failed = baseModel None |> step OpenCapture |> step (CaptureDefaultsLoaded (Error "kaputt"))
            let ways =
                [ for answer in [ CaptureDefaultsLoaded (Ok defaults); CaptureDefaultsLoaded (Error "wieder kaputt") ] do
                      yield! permutations [ RetryCaptureDefaults; RetryCaptureDefaults; answer ] ]
                |> List.distinct
            for way in ways do
                // Orakel: "fehlgeschlagen", "lädt" oder "geladen"; nur aus "fehlgeschlagen" startet ein Aufruf.
                let mutable oracle, expectedCalls = "fehlgeschlagen", 0
                let mutable model, calls = failed, 0
                for msg in way do
                    match msg with
                    | RetryCaptureDefaults when oracle = "fehlgeschlagen" ->
                        oracle <- "lädt"
                        expectedCalls <- expectedCalls + 1
                    | CaptureDefaultsLoaded (Ok _) when oracle <> "geladen" -> oracle <- "geladen"
                    | CaptureDefaultsLoaded (Error _) when oracle <> "geladen" -> oracle <- "fehlgeschlagen"
                    | _ -> ()
                    let model', sent, _ = run msg model
                    model <- model'
                    calls <- calls + (sent |> List.filter ((=) RunLoadCaptureDefaults) |> List.length)
                let actual =
                    match (captureOf model).Defaults with
                    | Success _ -> "geladen"
                    | Loading -> "lädt"
                    | Failure _ -> "fehlgeschlagen"
                    | NotAsked -> "nicht angefragt"
                Expect.equal calls expectedCalls $"Aufrufe bei {way}"
                Expect.equal actual oracle $"Zustand bei {way}"
    ]

/// Regression (Review ledger-at63w): ein zweiter Tipp auf "Rückgängig" schickte die Rücknahme noch
/// einmal, die zweite scheiterte und meldete "Rückgängig nicht möglich".
[<Tests>]
let discardOrderTests =
    let id = created.EntryId
    let ways =
        [ for answer in [ CapturedDiscarded (id, Ok ()); CapturedDiscarded (id, Error (Client.CallRefused "kaputt")) ] do
              yield! permutations [ StartDiscardCaptured id; StartDiscardCaptured id; answer ] ]
        |> List.distinct
    testList "Neue Buchung: Sperre während Rückgängig (ledger-at63w)" [
        testCase "Jede Reihenfolge aus zwei Tipps auf Rückgängig und der Antwort nimmt höchstens einmal zurück" <| fun () ->
            for way in ways do
                // Orakel: eine Rücknahme startet nur, wenn keine läuft; die Antwort gibt frei.
                let mutable running, expectedCalls = false, 0
                let mutable model, calls = baseModel None, 0
                for msg in way do
                    match msg with
                    | StartDiscardCaptured _ when not running ->
                        running <- true
                        expectedCalls <- expectedCalls + 1
                    | CapturedDiscarded _ -> running <- false
                    | _ -> ()
                    let model', sent, _ = run msg model
                    model <- model'
                    calls <- calls + (sent |> List.filter (function RunDiscardCaptured _ -> true | _ -> false) |> List.length)
                Expect.equal calls expectedCalls $"Aufrufe bei {way}"
    ]

/// Regression (Review ledger-at63w): die Kategorie zum Payee kommt erst nach dem Verlassen des Felds.
/// Wer danach direkt "Buchung anlegen" tippte, legte ohne die vorgeschlagene Kategorie an.
[<Tests>]
let payeeLookupOrderTests =
    testList "Neue Buchung: Buchung anlegen wartet auf die Kategorie zum Payee (ledger-at63w)" [
        testCase "Jede Reihenfolge aus zwei Tipps und der Antwort zum Payee legt einmal mit der Kategorie an" <| fun () ->
            let start =
                opened (Some (OneAccount bar))
                |> step (SetCaptureAmount "8,60")
                |> step (SetCapturePayee "Tankstelle")
                |> step CommitCapturePayee
            let ways = permutations [ SubmitCapture; SubmitCapture; CapturePayeeCategoryLoaded ("Tankstelle", Ok (Some fuel)) ] |> List.distinct
            for way in ways do
                let mutable model, requests = start, []
                for msg in way do
                    let model', sent, _ = run msg model
                    model <- model'
                    requests <- requests @ submitCalls sent
                match requests with
                | [ request ] -> Expect.equal request.Target (Some (BookOnCategory fuel)) $"Kategorie im Aufruf bei {way}"
                | other -> failtest $"genau ein Aufruf erwartet bei {way}: {other}"
                Expect.isTrue (captureOf model).Saving $"läuft bei {way}"

        testCase "scheitert die Abfrage der Kategorie zum Payee, startet das wartende Anlegen ohne Kategorie (ledger-pz028)" <| fun () ->
            let waiting =
                opened (Some (OneAccount bar))
                |> step (SetCaptureAmount "8,60")
                |> step (SetCapturePayee "Tankstelle")
                |> step CommitCapturePayee
                |> step SubmitCapture
            let model, sent, _ = run (CapturePayeeCategoryLoaded ("Tankstelle", Error "x")) waiting
            match submitCalls sent with
            | [ request ] -> Expect.isNone request.Target "ohne Kategorie, wie bei keinem Treffer"
            | other -> failtest $"genau ein Aufruf erwartet: {other}"
            Expect.isTrue (captureOf model).Saving "läuft"

        testCase "solange die Kategorie zum Payee lädt, ist Buchung anlegen belegt, aber startet nichts" <| fun () ->
            let model =
                opened (Some (OneAccount bar))
                |> step (SetCaptureAmount "8,60")
                |> step (SetCapturePayee "Tankstelle")
                |> step CommitCapturePayee
            let model', sent, _ = run SubmitCapture model
            Expect.isEmpty (submitCalls sent) "kein Aufruf vor der Antwort"
            Expect.isTrue (captureOf model').Saving "Knopf belegt"

        testCase "eine Abfrage zu einem alten Payee hält Buchung anlegen nicht auf" <| fun () ->
            let model =
                opened (Some (OneAccount bar))
                |> step (SetCaptureAmount "8,60")
                |> step (SetCapturePayee "Tankstelle")
                |> step CommitCapturePayee
                |> step (SetCapturePayee "Bäckerei")
            let _, sent, _ = run SubmitCapture model
            Expect.equal (submitCalls sent |> List.map (fun r -> r.PayeeName)) [ "Bäckerei" ] "sofort angelegt"

        testCase "ein falscher Betrag meldet sich sofort, auch wenn die Kategorie noch lädt" <| fun () ->
            let model =
                opened (Some (OneAccount bar))
                |> step (SetCapturePayee "Tankstelle")
                |> step CommitCapturePayee
            let model', sent, _ = run SubmitCapture model
            Expect.equal (captureOf model').AmountError (Some Components.Ledger.Capture.amountEmptyText) "Fehler am Feld"
            Expect.equal sent [ RevealCaptureAmountError ] "Fokus sofort, kein Warten auf die Kategorie"
            Expect.isFalse (captureOf model').Saving "bedienbar"
    ]

/// Die Kontoliste in „Neue Buchung“ (ledger-vf6z5): sie sagte „Konten werden geladen“ bei jeder leeren Liste, auch nach
/// einem Ladefehler oder ohne wählbares Konto.
[<Tests>]
let accountListTests =
    let choice (model: Model) = Components.Ledger.State.captureAccountChoice model (captureOf model)
    testList "Neue Buchung: Kontoliste lädt, scheitert oder ist leer (ledger-vf6z5)" [
        testCase "solange die Konten laden, lädt die Liste" <| fun () ->
            let model = { opened None with Accounts = Loading }
            Expect.equal (choice model) Components.Ledger.Capture.CaptureAccountsLoading "lädt"
            let targets = { opened None with TransferTargets = Loading }
            Expect.equal (choice targets) Components.Ledger.Capture.CaptureAccountsLoading "Budget-Konten laden"

        testCase "nach einem Ladefehler meldet die Liste den Fehler" <| fun () ->
            let model = { opened None with TransferTargets = Failure "Zeitüberschreitung" }
            Expect.equal (choice model) Components.Ledger.Capture.CaptureAccountsFailed "Fehler"
            let accounts = { opened None with Accounts = Failure "Zeitüberschreitung" }
            Expect.equal (choice accounts) Components.Ledger.Capture.CaptureAccountsFailed "Fehler der Konten"

        testCase "ohne wählbares Konto steht kein Konto zum Buchen" <| fun () ->
            let model = { opened None with TransferTargets = Success [] }
            Expect.equal (choice model) Components.Ledger.Capture.NoBookableAccount "leer"

        testCase "mit Konten zeigt die Liste die wählbaren ohne das Import-Konto" <| fun () ->
            match choice (opened None) with
            | Components.Ledger.Capture.BookableAccounts accounts ->
                Expect.equal (accounts |> List.map (fun a -> a.Id) |> Set.ofList) (Set.ofList [ bar; tagesgeld ]) "ohne Girokonto"
            | other -> failtest $"Konten erwartet: {other}"

        // ledger-fb961: die Liste kommt aus Kontenliste und Sicht „Übertragsziele“ statt aus getBudgetAccounts. Ein
        // gespiegeltes Konto außerhalb des Budgets fehlt in der Sicht und damit auch hier. ledger-zhcmq: die offenen
        // BB-eigenen Konten stehen dahinter nach Name, im und außerhalb des Budgets; geschlossene fehlen.
        testCase "die offenen BB-eigenen Konten stehen hinter den gespiegelten nach Name, ohne geschlossene" <| fun () ->
            let outside, ownClosed = Guid.NewGuid(), Guid.NewGuid()
            let withMore =
                { ownModel None with
                    Accounts =
                        match (ownModel None).Accounts with
                        | Success view ->
                            Success
                                { view with
                                    Accounts =
                                        view.Accounts
                                        @ [ { account outside "Bausparvertrag" (YnabAccountId (Guid.NewGuid())) with OnBudget = false }
                                            { ownAccount ownClosed "Altes Sparbuch" true with Closed = true } ] }
                        | other -> other }
            match choice (withMore |> step OpenCapture |> step (CaptureDefaultsLoaded (Ok defaults))) with
            | Components.Ledger.Capture.BookableAccounts accounts ->
                Expect.equal
                    (accounts |> List.map (fun a -> a.Name))
                    [ "Bar"; "Tagesgeld ING"; "Depot Direkt"; "Haushaltskasse" ]
                    "gespiegelte, dahinter die BB-eigenen nach Name; ohne Import-Konto, Bausparvertrag und Altes Sparbuch"
            | other -> failtest $"Konten erwartet: {other}"
    ]

/// BB-eigene Konten in „Neue Buchung“ (ledger-zhcmq): als Übertragsziel, wenn sie im Budget stehen, als Konto der Buchung
/// immer. Auf einem Konto außerhalb des Budgets gibt es keinen Übertrag.
[<Tests>]
let ownAccountTests =
    let openedOwn (filter: AccountFilter option) =
        ownModel filter |> step OpenCapture |> step (CaptureDefaultsLoaded (Ok defaults))
    let pickerLayout (model: Model) =
        let props = Components.Ledger.View.capturePickerProps ignore model (formOf model)
        CategoryPicker.layoutForPicker props ""
    testList "Neue Buchung: BB-eigene Konten (ledger-zhcmq)" [
        testCase "ein BB-eigenes Konto im Budget steht als Übertragsziel im Picker, hinter den gespiegelten" <| fun () ->
            let layout = pickerLayout (openedOwn (Some (OneAccount bar)))
            Expect.equal
                (layout.Accounts |> List.map CategoryPicker.accountLabel)
                [ "→ Tagesgeld ING"; "→ Girokonto"; "→ Haushaltskasse" ]
                "ohne das eigene Konto, BB-eigenes dahinter"

        testCase "mit einem Konto außerhalb des Budgets fehlt der Abschnitt Übertrag auf Konto, auch beim Laden" <| fun () ->
            let model = openedOwn (Some (OneAccount bar)) |> step (ChooseCaptureAccount depot)
            let layout = pickerLayout model
            Expect.isEmpty layout.Accounts "keine Konten"
            Expect.isNone layout.AccountsNotice "kein Hinweis"
            let loading = pickerLayout { model with TransferTargets = Loading }
            Expect.isNone loading.AccountsNotice "auch kein Ladehinweis"
            // Ein Übertragsziel, das vor dem Laden der Kontenliste stehen blieb, ist ohne Abschnitt auch nicht angehakt.
            let stale = { formOf model with Target = Some (BookAsTransfer (LedgerAccountId haushalt)) }
            Expect.isNone
                (Components.Ledger.View.capturePickerProps ignore model stale).CurrentAccount
                "kein angehaktes Konto ohne Abschnitt"

        testCase "ein gewähltes Übertragsziel fällt beim Wechsel auf ein Konto außerhalb des Budgets weg, eine Kategorie ebenso" <| fun () ->
            let withTransfer =
                openedOwn (Some (OneAccount bar)) |> step (ChooseCaptureTarget (Some (BookAsTransfer (LedgerAccountId haushalt))))
            Expect.equal (formOf withTransfer).Target (Some (BookAsTransfer (LedgerAccountId haushalt))) "Ziel gewählt"
            let switched = withTransfer |> step (ChooseCaptureAccount depot)
            Expect.equal (formOf switched).AccountId (Some depot) "Konto gewechselt"
            Expect.isNone (formOf switched).Target "Übertragsziel leer"
            let toOwnInBudget = withTransfer |> step (ChooseCaptureAccount tagesgeld)
            Expect.equal (formOf toOwnInBudget).Target (Some (BookAsTransfer (LedgerAccountId haushalt))) "im Budget bleibt es"
            let withCategory =
                openedOwn (Some (OneAccount bar)) |> step (ChooseCaptureTarget (Some (BookOnCategory food))) |> step (ChooseCaptureAccount depot)
            // Bug ledger-hhgab: die Kategorie blieb stehen, außerhalb des Budgets gibt es keine (ADR 0117).
            Expect.isNone (formOf withCategory).Target "Kategorie leer"
            let categoryInBudget =
                openedOwn (Some (OneAccount bar)) |> step (ChooseCaptureTarget (Some (BookOnCategory food))) |> step (ChooseCaptureAccount haushalt)
            Expect.equal (formOf categoryInBudget).Target (Some (BookOnCategory food)) "im Budget bleibt die Kategorie"

        // ledger-hhgab: weder ein Zuletzt-Chip noch der Payee bringt außerhalb des Budgets eine Kategorie ins Formular.
        testCase "auf einem Konto außerhalb des Budgets füllt weder ein Zuletzt-Chip noch der Payee eine Kategorie" <| fun () ->
            let isOnBudget = Components.Ledger.Types.accountOnBudget (ownModel None).Accounts
            let outside = openedOwn (Some (OneAccount bar)) |> step (ChooseCaptureAccount depot)
            Expect.isTrue (Components.Ledger.Capture.accountOutsideBudget isOnBudget (formOf outside)) "das Feld zeigt den Text"
            Expect.isFalse
                (Components.Ledger.Capture.accountOutsideBudget isOnBudget (formOf (openedOwn (Some (OneAccount bar)))))
                "im Budget der Picker"
            let fromChip = outside |> step (ApplyCaptureTemplate { template with AccountId = depot })
            Expect.equal ((formOf fromChip).Payee, (formOf fromChip).Target) ("Wochenmarkt", None) "Chip ohne Kategorie"
            let typed = outside |> step (SetCapturePayee "Tankstelle")
            let committed, sent, _ = run CommitCapturePayee typed
            Expect.isEmpty sent "keine Abfrage zum Payee"
            Expect.isNone (captureOf committed).PayeeLookup "nichts, worauf das Anlegen wartet"
            // Die Antwort einer Abfrage, die noch im Budget-Konto begann.
            let late = typed |> step (CapturePayeeCategoryLoaded ("Tankstelle", Ok (Some fuel)))
            Expect.isNone (formOf late).Target "späte Antwort ohne Wirkung"

        // Bug nach ledger-hhgab: auf einem Konto außerhalb des Budgets startet keine Abfrage zum Payee, und nach dem Wechsel
        // auf ein Konto im Budget holte sie niemand nach.
        // GIVEN Depot vorbelegt und ein Payee eingegeben, WHEN ein Budget-Konto gewählt wird, THEN kommt die Kategorie zum Payee.
        testCase "nach dem Wechsel vom Depot auf ein Budget-Konto kommt die Kategorie zum schon eingegebenen Payee" <| fun () ->
            let typed = openedOwn (Some (OneAccount depot)) |> step (SetCapturePayee "Tankstelle") |> step CommitCapturePayee
            Expect.equal (formOf typed).AccountId (Some depot) "Depot vorbelegt"
            let switched, sent, _ = run (ChooseCaptureAccount bar) typed
            Expect.equal sent [ RunLoadCapturePayeeCategory "Tankstelle" ] "Abfrage nachgeholt"
            Expect.equal (captureOf switched).PayeeLookup (Some "Tankstelle") "das Anlegen wartet darauf"
            let answered = switched |> step (CapturePayeeCategoryLoaded ("Tankstelle", Ok (Some fuel)))
            Expect.equal (formOf answered).Target (Some (BookOnCategory fuel)) "Kategorie zum Payee"

        // Derselbe Bug auf dem Rückweg: die Kategorie fiel beim Wechsel auf das Depot weg und kam nicht wieder, egal ob
        // sie vom Payee, von Hand oder aus einem Zuletzt-Chip kam und ob die Antwort erst am Depot eintraf.
        testCase "über das Depot zurück auf ein Budget-Konto kommt die Kategorie zum Payee wieder" <| fun () ->
            let start = openedOwn (Some (OneAccount bar)) |> step (SetCapturePayee "Tankstelle")
            let answer = CapturePayeeCategoryLoaded ("Tankstelle", Ok (Some fuel))
            let ways =
                [ "vom Payee", start |> step CommitCapturePayee |> step answer |> step (ChooseCaptureAccount depot)
                  "Antwort erst am Depot", start |> step CommitCapturePayee |> step (ChooseCaptureAccount depot) |> step answer
                  "von Hand gewählt", start |> step (ChooseCaptureTarget (Some (BookOnCategory food))) |> step (ChooseCaptureAccount depot)
                  "Chip im Budget",
                  start
                  |> step (ApplyCaptureTemplate { template with AccountId = bar; Payee = "Tankstelle" })
                  |> step (ChooseCaptureAccount depot)
                  "Chip am Depot",
                  start
                  |> step (ChooseCaptureAccount depot)
                  |> step (ApplyCaptureTemplate { template with AccountId = depot; Payee = "Tankstelle"; Target = None }) ]
            for label, atDepot in ways do
                Expect.isNone (formOf atDepot).Target $"{label}: am Depot ohne Kategorie"
                let back, sent, _ = run (ChooseCaptureAccount bar) atDepot
                Expect.equal sent [ RunLoadCapturePayeeCategory "Tankstelle" ] $"{label}: Abfrage nachgeholt"
                Expect.equal (formOf (step answer back)).Target (Some (BookOnCategory fuel)) $"{label}: Kategorie zum Payee"

        // Dasselbe, wenn das vorbelegte Depot erst nach der Wahl von Hand ankommt (`withDefaultAccount`).
        testCase "räumt ein spät vorbelegtes Depot die gewählte Kategorie ab, kommt danach der Vorschlag zum Payee" <| fun () ->
            let loaded = (ownModel None).TransferTargets |> RemoteData.toOption |> Option.defaultValue []
            let late =
                { ownModel (Some (OneAccount depot)) with TransferTargets = Loading }
                |> step OpenCapture
                |> step (CaptureDefaultsLoaded (Ok defaults))
                |> step (SetCapturePayee "Tankstelle")
                |> step (ChooseCaptureTarget (Some (BookOnCategory food)))
                |> step (TransferTargetsLoaded (0, Ok loaded))
            Expect.equal ((formOf late).AccountId, (formOf late).Target) (Some depot, None) "Depot ohne Kategorie"
            let _, sent, _ = run (ChooseCaptureAccount bar) late
            Expect.equal sent [ RunLoadCapturePayeeCategory "Tankstelle" ] "Abfrage nachgeholt"

        // Das muss weiter gehen: eine Wahl im Budget bleibt, auch „ohne Kategorie“ über das Depot hinweg.
        testCase "ein Kontowechsel holt keine Kategorie, wenn das Formular ein Ziel oder eine eigene Wahl hat oder der Payee fehlt" <| fun () ->
            let start = openedOwn (Some (OneAccount bar)) |> step (SetCapturePayee "Tankstelle")
            let chosen = start |> step (ChooseCaptureTarget (Some (BookOnCategory food)))
            let without = start |> step (ChooseCaptureTarget None)
            for label, model, account in
                [ "gewählte Kategorie, im Budget", chosen, haushalt
                  "ohne Kategorie gewählt, im Budget", without, haushalt
                  "ohne Kategorie gewählt, über das Depot", step (ChooseCaptureAccount depot) without, bar
                  "auf das Depot", start, depot
                  "ohne Payee", openedOwn (Some (OneAccount depot)), bar ] do
                let _, sent, _ = run (ChooseCaptureAccount account) model
                Expect.isEmpty sent label

        testCase "ein BB-eigenes Ziel geht als Übertrag auf seine Kassenbuch-Konto-Id an den Server" <| fun () ->
            let model =
                openedOwn (Some (OneAccount bar))
                |> step (ChooseCaptureTarget (Some (BookAsTransfer (LedgerAccountId haushalt))))
                |> step (SetCaptureAmount "50")
            let _, sent, _ = run SubmitCapture model
            match submitCalls sent with
            | [ request ] ->
                Expect.equal request.AccountId bar "Konto"
                Expect.equal request.Target (Some (BookAsTransfer (LedgerAccountId haushalt))) "Übertrag auf das BB-eigene Konto"
            | other -> failtest $"ein Aufruf erwartet: {other}"

        testCase "eine Buchung ohne Ziel auf einem BB-eigenen Konto außerhalb des Budgets geht an den Server" <| fun () ->
            let model =
                openedOwn None
                |> step (ChooseCaptureAccount depot)
                |> step (SetCaptureDirection false)
                |> step (SetCaptureAmount "1000")
            let _, sent, _ = run SubmitCapture model
            match submitCalls sent with
            | [ request ] ->
                Expect.equal request.AccountId depot "Depot"
                Expect.isNone request.Target "ohne Ziel"
                Expect.isFalse request.IsOutflow "Einnahme"
            | other -> failtest $"ein Aufruf erwartet: {other}"

        // Bug nach ledger-zhcmq: die Regel „Übertragsziel fällt auf einem Konto außerhalb weg“ stand nur in
        // `ChooseCaptureAccount`. Kam das vorbelegte Konto erst spät (Sicht „Übertragsziele“ lud noch) und stand es
        // außerhalb des Budgets, blieb ein in der Zwischenzeit gewähltes Übertragsziel stehen; der Server lehnt das ab.
        // GIVEN Filter auf Depot Direkt (außerhalb), die Sicht lädt noch, WHEN ein Ziel gewählt wird und die Sicht dann
        // ankommt, THEN ist das Konto Depot Direkt und das Ziel leer, ein Übertrag wie eine Kategorie (ledger-hhgab).
        testCase "kommt das vorbelegte Konto außerhalb des Budgets spät an, fällt ein gewähltes Übertragsziel weg, eine Kategorie ebenso" <| fun () ->
            let loaded = (ownModel None).TransferTargets |> RemoteData.toOption |> Option.defaultValue []
            let openedWhileLoading =
                { ownModel (Some (OneAccount depot)) with TransferTargets = Loading }
                |> step OpenCapture
                |> step (CaptureDefaultsLoaded (Ok defaults))
            Expect.isNone (formOf openedWhileLoading).AccountId "noch kein Konto, solange die Sicht lädt"
            let arrive (target: LedgerBookingTarget) =
                openedWhileLoading
                |> step (ChooseCaptureTarget (Some target))
                |> step (TransferTargetsLoaded (0, Ok loaded))
            let transfer = arrive (BookAsTransfer (LedgerAccountId haushalt))
            Expect.equal (formOf transfer).AccountId (Some depot) "vorbelegtes Konto aus dem Filter"
            Expect.isNone (formOf transfer).Target "Übertragsziel leer"
            let category = arrive (BookOnCategory food)
            Expect.isNone (formOf category).Target "Kategorie leer (ledger-hhgab)"
            // Gegenstück: ein vorbelegtes Konto im Budget behält das Übertragsziel.
            let inBudget =
                { ownModel (Some (OneAccount bar)) with TransferTargets = Loading }
                |> step OpenCapture
                |> step (CaptureDefaultsLoaded (Ok defaults))
                |> step (ChooseCaptureTarget (Some (BookAsTransfer (LedgerAccountId haushalt))))
                |> step (TransferTargetsLoaded (0, Ok loaded))
            Expect.equal (formOf inBudget).AccountId (Some bar) "Bar"
            Expect.equal (formOf inBudget).Target (Some (BookAsTransfer (LedgerAccountId haushalt))) "im Budget bleibt das Ziel"
    ]

/// „Neue Buchung“ auf der Übersicht (ledger-s1weh): ab 1024 px ein Dialog in der Mitte, darunter das Sheet. Esc im
/// Dialog schließt eine Stufe, erst die Kontoliste, dann das Formular, nie während „Buchung anlegen“ läuft.
[<Tests>]
let overviewDialogTests =
    let escape (model: Model) = step (Components.Ledger.Types.captureEscapeMsg (captureOf model)) model
    testList "Neue Buchung: Dialog auf der Übersicht am PC (ledger-s1weh)" [
        testCase "ab 1024 px öffnet das Formular als Dialog, darunter als Sheet" <| fun () ->
            Expect.equal (Components.Ledger.View.captureShellFor true) CaptureDialog "PC"
            Expect.equal (Components.Ledger.View.captureShellFor false) CaptureSheet "Handy und schmales Fenster"

        testCase "Esc bei offener Kontoliste schließt nur die Liste" <| fun () ->
            let model = opened None |> step (OpenCapturePicker Components.Ledger.Capture.CaptureAccountPicker) |> escape
            Expect.isNone (captureOf model).Picker "Liste zu"

        // ledger-ea70s: im Sheet ersetzen die Auswahlen den Inhalt; nach Wahl oder Schließen stehen die Eingaben noch da.
        testCase "Auswahl öffnen und schließen oder wählen lässt Betrag, Payee und Memo stehen" <| fun () ->
            let filled =
                opened None
                |> step (SetCaptureAmount "8,60")
                |> step (SetCapturePayee "Bäckerei")
                |> step (SetCaptureMemo "Brötchen")
            let kept (model: Model) =
                let f = formOf model
                f.AmountText, f.Payee, f.Memo
            let closed = filled |> step (OpenCapturePicker Components.Ledger.Capture.CaptureTargetPicker) |> step CloseCapturePicker
            Expect.equal (kept closed) ("8,60", "Bäckerei", "Brötchen") "nach Schließen"
            let chosen =
                filled
                |> step (OpenCapturePicker Components.Ledger.Capture.CaptureTargetPicker)
                |> step (ChooseCaptureTarget (Some (BookOnCategory food)))
            Expect.equal (kept chosen) ("8,60", "Bäckerei", "Brötchen") "nach der Wahl"
            Expect.isNone (captureOf chosen).Picker "zurück im Formular"
            let account =
                filled
                |> step (OpenCapturePicker Components.Ledger.Capture.CaptureAccountPicker)
                |> step (ChooseCaptureAccount bar)
            Expect.equal (kept account) ("8,60", "Bäckerei", "Brötchen") "nach der Kontowahl"
            Expect.isNone (captureOf account).Picker "zurück im Formular"

        testCase "Esc ohne offene Auswahl schließt das Formular" <| fun () ->
            Expect.isNone (escape (opened None)).Capture "Formular zu"

        testCase "Esc während Buchung anlegen läuft lässt das Formular offen" <| fun () ->
            let model = opened (Some (OneAccount bar)) |> step (SetCaptureAmount "1") |> step SubmitCapture
            Expect.isSome (escape model).Capture "bleibt offen"
    ]

/// Review ledger-fb961: der Zuletzt-Chip suchte den Namen des Ziels nur in der Sicht „Übertragsziele“; ein Ziel, das
/// dort fehlt (BB-eigen über die API gesetzt oder geschlossen), stand als „Übertrag → Konto“ da. Jetzt dieselbe Regel wie
/// im Detail (`transferAccountName`): sonst aus den Kassenbuch-Konten.
[<Tests>]
let captureTargetLabelTests =
    let depot = Guid.Parse "0195c000-0000-7000-8000-0000000000b4"
    let withDepot =
        let model = baseModel None
        match model.Accounts with
        | Success view ->
            let depotAccount = { Id = depot; Name = "Depot"; Kind = LedgerBankAccount; OnBudget = true; YnabAccountId = None; Closed = true }
            { model with Accounts = Success { view with Accounts = depotAccount :: view.Accounts } }
        | _ -> failtest "Kontenliste erwartet"
    testList "Neue Buchung: Name des Ziels am Zuletzt-Chip" [
        testCase "ein Ziel außerhalb der Sicht „Übertragsziele“ trägt den Namen aus den Kassenbuch-Konten" <| fun () ->
            Expect.equal
                (Components.Ledger.View.captureTargetLabel withDepot (Some (BookAsTransfer (LedgerAccountId depot))))
                (Some "Übertrag → Depot")
                "Name aus den Kassenbuch-Konten"

        testCase "ein Ziel, das keine Liste kennt, heißt „Konto“" <| fun () ->
            Expect.equal
                (Components.Ledger.View.captureTargetLabel withDepot (Some (BookAsTransfer (LedgerAccountId (Guid.NewGuid())))))
                (Some "Übertrag → Konto")
                "Platzhalter"
    ]

/// ledger-fb961: das Kassenbuch liest seine Übertragsziele nur noch aus der Sicht „Übertragsziele“, ein Feld für Detail,
/// „Neue Buchung“ und Split-Editor (die Aufrufstelle hält das Inventar in `RetryTests`). `getBudgetAccounts` bleibt für
/// die Einstellungen (Karte „Konten“, ING-Kontenauswahl).
[<Tests>]
let transferTargetSourceTests =
    testList "Kassenbuch: Übertragsziele aus einer Sicht (ledger-fb961)" [
        testCase "„Neue Buchung“ lädt die Übertragsziele nur, solange sie noch nicht geladen sind" <| fun () ->
            let _, sent, _ = run OpenCapture (baseModel None)
            Expect.isFalse (sent |> List.contains RunLoadTransferTargets) "geladen: kein neuer Aufruf"
            let _, sentEmpty, _ = run OpenCapture { baseModel None with TransferTargets = NotAsked }
            Expect.contains sentEmpty RunLoadTransferTargets "nicht geladen: einmal laden"
    ]

// ============================================
// Angefangene Eingabe und Detail (ledger-p2pgd)
// ============================================

let private rowOf (n: int) : LedgerEntryView = LedgerSelectionTests.entryOf n -5m false false

/// Das Kassenbuch am PC mit drei Zeilen und dem Formular nach „+ Buchung“ samt Vorbelegung.
let private openedBesideList () : Model =
    let form = opened (Some AllAccounts)
    { form with Entries = Success [ rowOf 1; rowOf 2; rowOf 3 ]; TotalCount = 3; DetailForm = DetailPanel }

/// Jede Eingabe, die als angefangen zählt.
let private startedForms : (string * Msg) list =
    [ "Betrag", SetCaptureAmount "12,50"
      "Payee", SetCapturePayee "Bäckerei Beispiel"
      "Memo", SetCaptureMemo "Brötchen"
      // ledger-h5d5q
      "ungültiges Datum", SetCaptureDate (DateField.InvalidDate "31.02.2026")
      "Ziel", ChooseCaptureTarget (Some (BookOnCategory food)) ]

let private startedWithAmount () : Model = openedBesideList () |> step (SetCaptureAmount "12,50")

/// Jeder Weg zu Buchung 2, mit den Schritten davor.
let private waysToDetail : (string * (Model -> Model * Msg)) list =
    [ "Klick auf die Zeile", fun m -> m, EntryRowClicked (rowOf 2, { CtrlOrMeta = false; Shift = false })
      "Enter", fun m -> { m with FocusedRow = Some (rowOf 2).Id }, OpenFocusedDetail
      "Route", fun m -> { m with PendingRouteEntry = Some (rowOf 2).Id }, RouteEntryLoaded ((rowOf 2).Id, Ok (Some (rowOf 2))) ]

let private detailId (model: Model) = model.DetailFor |> Option.map (fun d -> d.Id)

[<Tests>]
let startedInputTests =
    testList "Neue Buchung: angefangene Eingabe und Detail (ledger-p2pgd)" [
        // Bug G1 (Bestandsreview 2026-12-10): jedes geöffnete Detail schloss das Formular, die Eingabe war weg.
        testCase "mit angefangenem Formular fragt jeder Weg ins Detail nach, das Formular bleibt" <| fun () ->
            for input, typed in startedForms do
                for way, toDetail in waysToDetail do
                    let before, msg = openedBesideList () |> step typed |> toDetail
                    let asked, sent, _ = run msg before
                    Expect.equal asked.Capture before.Capture $"{input}, {way}: Formular unverändert"
                    Expect.isNone asked.DetailFor $"{input}, {way}: kein Detail"
                    Expect.isSome asked.CaptureQuestion $"{input}, {way}: die Frage steht"
                    Expect.isFalse (sent |> List.exists (function LoadHistory _ -> true | _ -> false)) $"{input}, {way}: keine Historie"

        testCase "„Verwerfen“ schließt das Formular und öffnet die gewünschte Buchung samt Historie" <| fun () ->
            for way, toDetail in waysToDetail do
                let before, msg = startedWithAmount () |> toDetail
                let discarded, sent, _ = before |> step msg |> run DiscardCaptureInput
                Expect.isNone discarded.Capture $"{way}: Formular zu"
                Expect.isNone discarded.CaptureQuestion $"{way}: Frage zu"
                Expect.equal (detailId discarded) (Some (rowOf 2).Id) $"{way}: Buchung 2"
                Expect.contains sent (LoadHistory (rowOf 2).Id) $"{way}: Historie"
                Expect.isNone discarded.PendingRouteEntry $"{way}: keine offene Route"

        testCase "„Weiter eingeben“ und Esc schließen nur die Frage, der Fokus geht ins Formular" <| fun () ->
            for way, toDetail in waysToDetail do
                for keep in [ KeepCaptureInput; EscapePressed; EscapePressedInField ] do
                    let before, msg = startedWithAmount () |> toDetail
                    let kept, sent, _ = before |> step msg |> run keep
                    Expect.equal kept.Capture before.Capture $"{way}, {keep}: Formular unverändert"
                    Expect.isNone kept.CaptureQuestion $"{way}, {keep}: Frage zu"
                    Expect.isNone kept.DetailFor $"{way}, {keep}: kein Detail"
                    Expect.isNone kept.PendingRouteEntry $"{way}, {keep}: der Sprung ist erledigt"
                    Expect.equal sent [ FocusCaptureAmount ] $"{way}, {keep}: Fokus"

        testCase "ohne Eingabe öffnet jeder Weg das Detail sofort und schließt das Formular" <| fun () ->
            for way, toDetail in waysToDetail do
                let before, msg = openedBesideList () |> toDetail
                let shown = step msg before
                Expect.isNone shown.Capture $"{way}: Formular zu"
                Expect.isNone shown.CaptureQuestion $"{way}: keine Frage"
                Expect.equal (detailId shown) (Some (rowOf 2).Id) $"{way}: Detail offen"

        testCase "ein nur geleertes Datum zählt nicht als angefangen" <| fun () ->
            for way, toDetail in waysToDetail do
                let before, msg = openedBesideList () |> step (SetCaptureDate DateField.EmptyDate) |> toDetail
                let shown = step msg before
                Expect.isNone shown.CaptureQuestion $"{way}: keine Frage"
                Expect.equal (detailId shown) (Some (rowOf 2).Id) $"{way}: Detail offen"

        testCase "während „Buchung anlegen“ läuft, öffnet das Detail ohne Frage und das Formular bleibt" <| fun () ->
            for way, toDetail in waysToDetail do
                let saving = startedWithAmount () |> step SubmitCapture
                Expect.isTrue (captureOf saving).Saving "läuft"
                let before, msg = toDetail saving
                let shown = step msg before
                Expect.equal shown.Capture before.Capture $"{way}: Formular bleibt"
                Expect.isNone shown.CaptureQuestion $"{way}: keine Frage"
                Expect.equal (detailId shown) (Some (rowOf 2).Id) $"{way}: Detail offen"

        testCase "solange die Frage offen ist, wirken die Tasten der Liste nicht" <| fun () ->
            let asked = startedWithAmount () |> step (OpenDetail (rowOf 2))
            for key in [ MoveFocus 1; ExtendSelection 1; ToggleFocusedSelected; OpenFocusedDetail; ReviewKeyPressed Reviewed; AskKeyPressed ] do
                let after, sent, _ = run key { asked with FocusedRow = Some (rowOf 1).Id }
                Expect.equal after.FocusedRow (Some (rowOf 1).Id) $"{key}: Markierung bleibt"
                Expect.equal after.Selection NoSelection $"{key}: keine Auswahl"
                Expect.equal after.CaptureQuestion asked.CaptureQuestion $"{key}: Frage bleibt"
                Expect.isEmpty sent $"{key}: nichts gestartet"

        // Vor dem Fix lud das Ankreuzen das Detail hinter das Formular, der nächste neue Stand der Buchung schloss es.
        testCase "Einzelauswahl mit angefangenem Formular fragt nicht, das Formular bleibt" <| fun () ->
            for way, msg in [ "Kästchen", ClickRowCheckbox ((rowOf 2).Id, false); "Leertaste", ToggleFocusedSelected ] do
                let before = { startedWithAmount () with FocusedRow = Some (rowOf 2).Id }
                let picked = step msg before
                Expect.equal picked.Selection (Picked (Set.singleton (rowOf 2).Id)) $"{way}: gewählt"
                Expect.equal picked.Capture before.Capture $"{way}: Formular unverändert"
                Expect.isNone picked.CaptureQuestion $"{way}: keine Frage"
                Expect.isNone picked.DetailFor $"{way}: kein Detail hinter dem Formular"

        testCase "nach dem Schließen des Formulars zeigt das Panel bei genau einer gewählten Buchung ihr Detail" <| fun () ->
            let picked = startedWithAmount () |> step (ClickRowCheckbox ((rowOf 2).Id, false))
            let closed, sent, _ = run CloseCapture picked
            Expect.equal (detailId closed) (Some (rowOf 2).Id) "Detail der gewählten Buchung"
            Expect.contains sent (LoadHistory (rowOf 2).Id) "Historie"
            let two = picked |> step (ClickRowCheckbox ((rowOf 3).Id, false)) |> step CloseCapture
            Expect.isNone two.DetailFor "bei zwei gewählten die Zusammenfassung"
            Expect.isNone (startedWithAmount () |> step CloseCapture).DetailFor "ohne Auswahl kein Detail"

        testCase "Einzelauswahl ohne Eingabe schließt das Formular und zeigt das Detail" <| fun () ->
            let picked = openedBesideList () |> step (ClickRowCheckbox ((rowOf 2).Id, false))
            Expect.isNone picked.Capture "Formular zu"
            Expect.equal (detailId picked) (Some (rowOf 2).Id) "Detail"

        testCase "nach einem gescheiterten Anlegen wechselt ein Pfeil das Detail hinter dem Formular nicht, ein Klick fragt" <| fun () ->
            let failed =
                startedWithAmount ()
                |> step SubmitCapture
                |> step (OpenDetail (rowOf 2))
                |> step (CaptureSubmitted (Error (Client.CallRefused "Server nicht erreichbar")))
            let moved = step (MoveFocus 1) failed
            Expect.equal moved.Capture failed.Capture "Pfeil: Formular bleibt"
            let clicked = step (EntryRowClicked (rowOf 2, { CtrlOrMeta = false; Shift = false })) failed
            Expect.isSome clicked.CaptureQuestion "Klick auf dieselbe Buchung fragt"
            Expect.equal clicked.Capture failed.Capture "Klick: Formular bleibt"

        testCase "verlässt man das Kassenbuch bei offener Frage, ist sie bei der Rückkehr zu, das Formular steht noch" <| fun () ->
            for way, toDetail in waysToDetail do
                let before, msg = startedWithAmount () |> toDetail
                let left = before |> step msg |> step LedgerLeft |> step (LeaveRouteEntry OtherPage)
                Expect.isNone left.CaptureQuestion $"{way}: Frage zu"
                Expect.equal left.Capture before.Capture $"{way}: Formular bleibt"

        testCase "ein neues „+ Buchung“ überholt den Sprung zur gerade angelegten Buchung" <| fun () ->
            let jumping =
                startedWithAmount () |> step SubmitCapture |> step (CaptureSubmitted (Ok created))
                |> fun m -> { m with PendingRouteEntry = Some (rowOf 2).Id }
            let typing = jumping |> step OpenCapture |> step (CaptureDefaultsLoaded (Ok defaults)) |> step (SetCaptureAmount "3")
            let after = typing |> step (RouteEntryLoaded ((rowOf 2).Id, Ok (Some (rowOf 2))))
            Expect.isNone after.CaptureQuestion "keine Frage mitten in der Eingabe"
            Expect.equal after.Capture typing.Capture "Formular unverändert"
            Expect.isNone after.DetailFor "kein Detail"

        // Review ledger-p2pgd: „schließt das Formular, kommt das Detail der gewählten Buchung“ griff auch nach dem Anlegen.
        // Kurz stand das falsche Detail im Panel, und es blieb, wenn das Lesen der neuen Buchung scheiterte.
        testCase "nach dem Anlegen öffnet das Detail der angekreuzten Buchung nicht" <| fun () ->
            let saving = startedWithAmount () |> step (ClickRowCheckbox ((rowOf 2).Id, false)) |> step SubmitCapture
            let after, sent, _ = run (CaptureSubmitted (Ok created)) saving
            Expect.isNone after.Capture "Formular zu"
            Expect.isNone after.DetailFor "kein Detail der angekreuzten Buchung"
            Expect.isFalse (sent |> List.contains (LoadHistory (rowOf 2).Id)) "keine Historie dazu"
            Expect.contains sent (OpenRouteEntry created.EntryId) "die neue Buchung kommt"

        // Review ledger-p2pgd: `LedgerLeft` lässt die Auswahl stehen, das Schließen auf der Übersicht lud ihr Detail.
        testCase "auf der Übersicht geschlossen lädt „Neue Buchung“ kein Detail zur Auswahl im Kassenbuch, im Kassenbuch schon" <| fun () ->
            let picked = startedWithAmount () |> step (ClickRowCheckbox ((rowOf 2).Id, false))
            for page, expected in
                [ Overview, None
                  Ledger, Some (rowOf 2).Id
                  LedgerEntry (rowOf 1).Id, Some (rowOf 2).Id ] do
                let root = { RootModelFixture.rootModel page with Ledger = picked }
                let closed, _ = State.update (State.LedgerMsg CloseCapture) root
                Expect.isNone closed.Ledger.Capture $"{page}: Formular zu"
                Expect.equal (detailId closed.Ledger) expected $"{page}: Detail"
                Expect.equal closed.Ledger.Selection picked.Selection $"{page}: Auswahl bleibt"

        // Verifier ledger-p2pgd: hinter dem Formular stand noch das Detail, das während „Buchung anlegen“ geöffnet wurde.
        testCase "nach einem gescheiterten Anlegen zeigt das Panel beim Schließen die angekreuzte Buchung statt des alten Details" <| fun () ->
            let picked =
                startedWithAmount ()
                |> step SubmitCapture
                |> step (OpenDetail (rowOf 2))
                |> step (CaptureSubmitted (Error (Client.CallRefused "Server nicht erreichbar")))
                |> step (ClickRowCheckbox ((rowOf 3).Id, false))
            let closed, sent, _ = run CloseCapture picked
            Expect.equal (detailId closed) (Some (rowOf 3).Id) "Detail der angekreuzten Buchung"
            Expect.contains sent (LoadHistory (rowOf 3).Id) "Historie"

        // Review ledger-p2pgd: „Buchung anlegen“, sofort „n durchgehen“, der Server lehnt ab. Der Fehler stand nur im
        // Formular, das die Seite nicht zeigt.
        testCase "scheitert das Anlegen, meldet BB es dort, wo „Neue Buchung“ nicht zu sehen ist, der Fehler steht immer im Formular" <| fun () ->
            let saving = startedWithAmount () |> step SubmitCapture
            // Der Tab „Positionen“ eines Wertpapierkontos zeigt kein Formular.
            let onPositions =
                let own = ownModel (Some (OneAccount depot))
                let accounts =
                    own.Accounts
                    |> RemoteData.map (fun view ->
                        { view with
                            Accounts =
                                view.Accounts
                                |> List.map (fun a -> if a.Id = depot then { a with Kind = LedgerSecuritiesAccount } else a) })
                { saving with Accounts = accounts; SelectedFilter = Some (OneAccount depot); PositionsShown = true }
            for name, page, ledger, told in
                [ "Durchgehen", Review, saving, true
                  "Budget", Budget, saving, true
                  "Regeln", LedgerRules, saving, true
                  "Positionen", Ledger, onPositions, true
                  "Kassenbuch", Ledger, saving, false
                  "Buchung im Kassenbuch", LedgerEntry (rowOf 1).Id, saving, false
                  "Übersicht", Overview, saving, false ] do
                let root = { RootModelFixture.rootModel page with Ledger = ledger }
                let after, cmd = State.update (State.LedgerMsg (CaptureSubmitted (Error (Client.CallRefused "Das Konto ist geschlossen.")))) root
                let sent = ResizeArray<State.Msg>()
                for sub in cmd do
                    sub sent.Add
                let notes =
                    sent
                    |> Seq.choose (function State.ShowFeedback m -> Some (m.Tone, m.Action, m.Detail) | _ -> None)
                    |> List.ofSeq
                let expected = if told then [ FeedbackError, "Nicht angelegt", Some "Das Konto ist geschlossen." ] else []
                Expect.equal notes expected $"{name}: Meldung"
                let form = captureOf after.Ledger
                Expect.equal form.SubmitFailure (Some closedAccount) $"{name}: Fehler im Formular"
                Expect.isFalse form.Saving $"{name}: wieder frei"

        testCase "„Verwerfen“ öffnet den Stand, den die Liste bei offener Frage nachgeladen hat" <| fun () ->
            let asked = startedWithAmount () |> step (OpenDetail (rowOf 2))
            let reloaded = { rowOf 2 with Payee = Some "Bäckerei Neu" }
            let discarded = { asked with Entries = Success [ rowOf 1; reloaded; rowOf 3 ] } |> step DiscardCaptureInput
            Expect.equal discarded.DetailFor (Some reloaded) "der nachgeladene Stand"

        testCase "führt Zurück im Browser bei offener Frage in die Liste, endet die Frage, das Formular bleibt" <| fun () ->
            let before = { startedWithAmount () with PendingRouteEntry = Some (rowOf 2).Id }
            let asked = before |> step (RouteEntryLoaded ((rowOf 2).Id, Ok (Some (rowOf 2))))
            Expect.isSome asked.CaptureQuestion "die Frage steht"
            let back = step (LeaveRouteEntry LedgerList) asked
            Expect.isNone back.CaptureQuestion "Frage zu"
            Expect.equal back.Capture before.Capture "Formular bleibt"

        testCase "beginnt bei offener Frage aus der Liste ein Sprung zu einer Buchung, endet die Frage" <| fun () ->
            let asked = startedWithAmount () |> step (OpenDetail (rowOf 2))
            // Der Cmd liest über `Client.Api` und läuft hier nicht.
            let jumping, _, _ = Components.Ledger.State.update (OpenRouteEntry (rowOf 3).Id) asked
            Expect.isNone jumping.CaptureQuestion "Frage zu"
            Expect.equal jumping.Capture asked.Capture "Formular bleibt"
            Expect.equal jumping.PendingRouteEntry (Some (rowOf 3).Id) "der Sprung läuft"

        // Der Dialog hält den Fokus nicht fest: mit Tab ist „Abbrechen“ im Formular dahinter erreichbar.
        testCase "schließt das Formular bei offener Frage, endet die Frage" <| fun () ->
            let closed = startedWithAmount () |> step (OpenDetail (rowOf 2)) |> step CloseCapture
            Expect.isNone closed.Capture "Formular zu"
            Expect.isNone closed.CaptureQuestion "Frage zu"
            Expect.isNone closed.DetailFor "kein Detail"
    ]
