module Tests.SettingsConsorsCardTests

// banking-import-nqgt0: die Karte Consors in den Einstellungen (ADR 0126). Client-`update` unter .NET mit Ports als
// Funktionswerten: Zugangsdaten, Verbindungstest, „Mit TAN anmelden“ und „Depot speichern“, je Erfolg, Ablehnung und verlorene
// Antwort. Dieselben Verhaltensfälle wie bei der Karte ING (`SettingsIngCardTests`), dazu die TAN. Die Sperren und das stille
// Nachlesen laufen als Aufzählung aller Reihenfolgen gegen ein eigenes Orakel (Test-Doktrin Punkt 20).

open System
open Expecto
open Elmish
open Shared.Domain
open Types
open Components.Settings.Types

module SettingsState = Components.Settings.State

let private consorsView : ConsorsSettingsView =
    { HasUser = true; HasPin = true; Depot = None; LoginBlock = None; TanNeeded = false; SidecarConfigured = true }

let private ingView : IngSettingsView =
    { HasUser = true; HasPin = true; Accounts = []; LoginBlock = None; SidecarConfigured = true; Depots = [] }

let private settingsWith (consors: ConsorsSettingsView) : AppSettingsView =
    { Comdirect = None
      DefaultAccountId = None; QuickAddAccountId = None
      Sync = { DaysToFetch = 14; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 360 }
      Ing = Some ingView
      Consors = Some consors }

let private wrongPassword : BankLoginBlock = { Kind = WrongPassword; Codes = [ "9942" ]; RejectedAt = DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc) }
let private refused : BankLoginBlock = { Kind = LoginRefused; Codes = [ "9800" ]; RejectedAt = DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc) }

let private savedDepot : ChosenDepot = { DepotLabel = "Depot"; DepotKey = "4321"; DepotAccountName = "Consors-Depot" }
let private tanNeeded = { consorsView with TanNeeded = true }

let private offer key : DepotOffer = { Key = key; Product = "Depot"; LedgerAccountName = None }

/// Eine erkennbare TAN: kein anderer Text der Tests enthält sie.
let private tan = "739164"

let private never<'T> : Async<'T> = Async.FromContinuations(fun _ -> ())

/// Ein Aufruf, dessen Antwort ausbleibt (im Browser Status 0).
let private lost (_: 'a) : Async<'b> = async { return failwith "Http error (0)" }

/// Was die Ports der Karte bekamen, in der Reihenfolge der Aufrufe.
type private Calls =
    { mutable Saved: ConsorsCredentials list
      mutable Tests: int
      mutable Tans: string list
      mutable Depots: DepotChoice option list
      mutable Reads: int
      /// Wie oft das TAN-Feld den Fokus bekam.
      mutable Focused: int }

let private newCalls () = { Saved = []; Tests = 0; Tans = []; Depots = []; Reads = 0; Focused = 0 }

/// Ports, die zählen und nie antworten: die Antworten schickt der Test selbst. Jeder andere Aufruf ist ein Fehler.
let private portsWith (calls: Calls) : SettingsState.SettingsPorts =
    { TestComdirectConnection = fun () -> failtest "kein Verbindungstest der Comdirect"
      ConfirmComdirectTan = fun () -> failtest "keine TAN der Comdirect"
      SaveComdirectCredentials = fun _ -> failtest "keine Zugangsdaten der Comdirect"
      SaveSyncSettings = fun _ -> failtest "kein Speichern der Sync-Einstellungen"
      DisconnectBank = fun () -> failtest "kein Trennen"
      GetSettings = fun () -> calls.Reads <- calls.Reads + 1; never
      GetBudgetAccounts = fun () -> never
      SaveIngCredentials = fun _ -> never
      TestIngConnection = fun () -> never
      SaveIngImportAccounts = fun _ -> failtest "keine ING-Konten"
      SaveConsorsCredentials = fun sent -> calls.Saved <- calls.Saved @ [ sent ]; never
      TestConsorsConnection = fun () -> calls.Tests <- calls.Tests + 1; never
      ConnectConsorsWithTan = fun sent -> calls.Tans <- calls.Tans @ [ sent ]; never
      SaveConsorsDepot = fun sent -> calls.Depots <- calls.Depots @ [ sent ]; never
      FocusConsorsTan = fun () -> calls.Focused <- calls.Focused + 1
      Persons = Components.Settings.Persons.livePorts
      ExpectedIncomes = Components.Settings.ExpectedIncomes.livePorts
      Users = Components.Settings.Users.livePorts
      Notifications = Components.Settings.Notifications.livePorts }

let private stepsWith (ports: SettingsState.SettingsPorts) (msgs: Msg list) (model: Model) : Model =
    msgs |> List.fold (fun m msg -> SettingsState.updateWith ports msg m |> fst) model

/// Für Tests, die keine Aufrufe zählen.
let private steps (msgs: Msg list) (model: Model) : Model = stepsWith (portsWith (newCalls ())) msgs model

let private loadedWith (consors: ConsorsSettingsView) : Model =
    let model, _ = SettingsState.init ()
    model |> steps [ SettingsLoaded (Ok (settingsWith consors)) ]

let private viewOf (model: Model) : ConsorsSettingsView =
    match consorsSettingsView model with
    | Some view -> view
    | None -> failtest $"Consors nicht geladen: {model.Settings}"

let private bodyOf (model: Model) : ConsorsBody = consorsBody (viewOf model) model

let private noInput : ConsorsCredentials = { UserId = ""; Pin = "" }
let private connected offers = ConsorsConnectionAnswered (Ok (ConsorsConnected (offers, HoldingsNotAsked)))
let private refusedWith error = Error (SaveFailure.Refused error)

/// Die Karte mit offener Depotwahl nach „Verbindung testen“.
let private picking (saved: ChosenDepot option) (offers: DepotOffer list) : Model =
    loadedWith { consorsView with Depot = saved } |> steps [ TestConsorsConnection; connected offers ]

let private draftsOf (model: Model) = model.ConsorsPick |> Option.defaultValue []

[<Tests>]
let consorsStatusTests =
    testList "Einstellungen: Karte Consors, Status und was sie zeigt" [
        test "Der Kopf nennt Eingerichtet erst mit Depot, sonst Nichts gewählt, Nicht eingerichtet, TAN nötig oder Gesperrt; eine Sperre geht vor" {
            let chosen = { consorsView with Depot = Some savedDepot }
            for name, view, status, text, body in
                [ "eingerichtet", chosen, ConsorsReady, "Eingerichtet", ConsorsReadBody
                  // banking-import-ckk0h: ohne Depot ruft BB nichts ab, der Kopf sagte trotzdem „Eingerichtet“.
                  "ohne Depot", consorsView, ConsorsNothingChosen, "Nichts gewählt", ConsorsReadBody
                  "ohne PIN", { chosen with HasPin = false }, ConsorsNotSetUp, "Nicht eingerichtet", ConsorsReadBody
                  "ohne Kennung", { chosen with HasUser = false }, ConsorsNotSetUp, "Nicht eingerichtet", ConsorsReadBody
                  "ohne alles", { consorsView with HasUser = false; HasPin = false }, ConsorsNotSetUp, "Nicht eingerichtet", ConsorsReadBody
                  "TAN nötig", { chosen with TanNeeded = true }, ConsorsTanOpen, "TAN nötig", ConsorsTanBody
                  "TAN nötig ohne Depot", tanNeeded, ConsorsTanOpen, "TAN nötig", ConsorsTanBody
                  "gesperrt", { chosen with LoginBlock = Some refused }, ConsorsBlocked refused, "Gesperrt", ConsorsReadBody
                  "gesperrt ohne Depot", { consorsView with LoginBlock = Some refused }, ConsorsBlocked refused, "Gesperrt", ConsorsReadBody
                  // Nur nach einem Schreibfehler auf dem Server.
                  "beides", { tanNeeded with LoginBlock = Some wrongPassword }, ConsorsBlocked wrongPassword, "Gesperrt", ConsorsReadBody ] do
                Expect.equal (consorsStatus view) status name
                Expect.equal (consorsStatusText status) text $"{name}: Wort im Kopf"
                Expect.equal (bodyOf (loadedWith view)) body $"{name}: Inhalt"
        }

        // Kriterium 412 px: der Wechsel in die Consorsbank-App und ein Neuladen. Der Inhalt hängt nur an der Sicht des Servers.
        test "Nach einem Neuladen steht das TAN-Feld wieder da, leer" {
            let reloaded = loadedWith tanNeeded
            Expect.equal (bodyOf reloaded) ConsorsTanBody "TAN-Feld"
            Expect.equal reloaded.ConsorsTanInput "" "ohne Eingabe"
        }

        test "Der Satz der Sperre ist der des Servers, ein unlesbarer Sperr-Wert nennt keinen Code" {
            Expect.equal (consorsBlockText wrongPassword) (consorsLoginRejectedText wrongPassword) "Passwort falsch"
            // Ohne „in den Einstellungen“: dort steht Roman schon. Im Sheet „Abrufen“ sagt der Satz es weiter.
            Expect.equal
                (consorsBlockText refused)
                "Die Consorsbank hat die Anmeldung abgelehnt (Code 9800). Prüfe den Zugang im Online-Banking und tippe danach auf „Verbindung testen“. Bis dahin ruft BB das Depot nicht ab."
                "andere Ablehnung"
            let unreadable = consorsBlockText Server.Ing.FintsSettings.unreadableLoginBlock
            Expect.isFalse (unreadable.Contains "9942") "kein erfundener Code"
            Expect.isFalse (unreadable.Contains "ING") "nennt Consors, nicht die ING"
            Expect.stringContains unreadable "Consorsbank" "nennt die Bank"
        }

        test "„Verbindung testen“ fehlt nach einer 9942 und ist ohne Kennung und PIN gesperrt" {
            Expect.isFalse (testOffered (Some wrongPassword)) "9942: nur „Bearbeiten“"
            Expect.isTrue (testOffered (Some refused)) "andere Ablehnung"
            for view in [ { consorsView with HasPin = false }; { consorsView with HasUser = false } ] do
                let calls = newCalls ()
                let model = loadedWith view
                Expect.isTrue (consorsTestLocked model) "gesperrt"
                let after = model |> stepsWith (portsWith calls) [ TestConsorsConnection ]
                Expect.equal (calls.Tests, after.ConsorsCall) (0, None) "ruft nichts"
            Expect.isFalse (consorsTestLocked (loadedWith consorsView)) "eingerichtet: frei"
        }
    ]

[<Tests>]
let consorsCredentialTests =
    testList "Einstellungen: Karte Consors, Zugangsdaten speichern" [
        test "Gelungen: das Formular schließt, „✓ Zugangsdaten gespeichert“, kein Geheimnis bleibt im Modell" {
            let calls = newCalls ()
            let ports = portsWith calls
            let sent : ConsorsCredentials = { UserId = "123456789001"; Pin = "geheim1" }
            let saving =
                loadedWith { consorsView with HasUser = false; HasPin = false }
                |> stepsWith ports [ StartEditing ConsorsSection; UpdateConsorsUserIdInput sent.UserId; UpdateConsorsPinInput sent.Pin; SaveConsorsCredentials ]
            Expect.equal calls.Saved [ sent ] "genau die Eingaben"
            Expect.equal saving.ConsorsCall (Some ConsorsSavingCredentials) "der Aufruf läuft"
            let saved = saving |> stepsWith ports [ ConsorsCredentialsSaved (sent, Ok ()) ]
            Expect.isNone saved.EditingSection "das Formular ist zu"
            Expect.equal saved.Feedback (Some (ConsorsLine, SettingsNote.Done "Zugangsdaten gespeichert")) "Zeile über den Knöpfen"
            Expect.equal (saved.ConsorsUserIdInput, saved.ConsorsPinInput) ("", "") "Felder geleert"
            Expect.equal (consorsStatus (viewOf saved)) ConsorsNothingChosen "noch kein Depot gewählt"
            Expect.equal calls.Reads 1 "die Sicht wird neu gelesen (Sperre und „TAN nötig“)"
            Expect.isNone saved.ConsorsCall "kein Aufruf mehr"
        }

        test "Eine neue PIN hebt Sperre und „TAN nötig“ auf; ohne PIN entscheidet das neue Lesen" {
            for label, view in [ "Sperre", { consorsView with LoginBlock = Some wrongPassword }; "TAN nötig", tanNeeded ] do
                let withPin : ConsorsCredentials = { UserId = ""; Pin = "neu-geheim" }
                let changed =
                    loadedWith view
                    |> steps [ StartEditing ConsorsSection; UpdateConsorsPinInput withPin.Pin; SaveConsorsCredentials; ConsorsCredentialsSaved (withPin, Ok ()) ]
                Expect.equal (consorsStatus (viewOf changed)) ConsorsNothingChosen $"{label}: neue PIN"
                let withUser : ConsorsCredentials = { UserId = "123456789002"; Pin = "" }
                let waiting =
                    loadedWith view
                    |> steps [ StartEditing ConsorsSection; UpdateConsorsUserIdInput withUser.UserId; SaveConsorsCredentials; ConsorsCredentialsSaved (withUser, Ok ()) ]
                Expect.equal (viewOf waiting) view $"{label}: ohne PIN bleibt der Stand bis zum Lesen"
                let reread = waiting |> steps [ BankViewsReloaded (waiting.BankViewsRead, Ok (settingsWith consorsView)) ]
                Expect.equal (viewOf reread) consorsView $"{label}: das Lesen bringt den Stand des Servers"
                Expect.equal reread.Feedback waiting.Feedback $"{label}: Lesen ist keine Aktion"
        }

        test "Der Platz folgt den Sätzen der echten Validierung: Kennung und Passwort am Feld, alles andere über dem Knopf" {
            let faultsOf (sent: ConsorsCredentials) =
                match Server.Validation.validateConsorsCredentials sent with
                | Error messages ->
                    let rejected =
                        loadedWith consorsView
                        |> steps [ StartEditing ConsorsSection; SaveConsorsCredentials
                                   ConsorsCredentialsSaved (sent, refusedWith (SettingsError.ConsorsSettingsInvalid messages)) ]
                    Expect.equal rejected.EditingSection (Some ConsorsSection) "das Formular bleibt offen"
                    Expect.isNone rejected.Feedback "keine weitere Rückmeldung"
                    Expect.isNone rejected.ConsorsCall "der Aufruf ist zu Ende"
                    rejected.ConsorsFaults
                | Ok _ -> failtest "abgelehnt erwartet"
            Expect.equal
                (faultsOf { UserId = " "; Pin = "abc" })
                [ ConsorsUserIdField, consorsUserIdMissingText; ConsorsPinField, "Das Passwort hat mindestens 5 Zeichen." ]
                "fehlende Kennung, kurze PIN"
            Expect.equal (faultsOf { UserId = "12a"; Pin = "geheim1" }) [ ConsorsUserIdField, consorsUserIdInvalidText ] "Kennung mit Buchstaben"
            for error, text in
                [ SettingsError.EncryptionFailed Server.Consors.ConsorsDepot.encryptionKeyMissingText, Server.Consors.ConsorsDepot.encryptionKeyMissingText
                  SettingsError.DatabaseError ("save", "Die Datenbank ist gesperrt."), "Die Datenbank ist gesperrt." ] do
                let rejected =
                    loadedWith consorsView
                    |> steps [ StartEditing ConsorsSection; SaveConsorsCredentials; ConsorsCredentialsSaved (noInput, refusedWith error) ]
                Expect.equal rejected.ConsorsFaults [ ConsorsCredentialsForm, text ] "ohne Vorsatz über „Zugangsdaten speichern“"
        }

        test "Die nächste Aktion nimmt die Fehler weg, Abbrechen verwirft Kennung und Passwort" {
            let rejected =
                loadedWith consorsView
                |> steps [ StartEditing ConsorsSection; UpdateConsorsUserIdInput "12a"; UpdateConsorsPinInput "geheim1"; SaveConsorsCredentials
                           ConsorsCredentialsSaved ({ UserId = "12a"; Pin = "geheim1" }, refusedWith (SettingsError.ConsorsSettingsInvalid [ consorsUserIdInvalidText ])) ]
            Expect.isNonEmpty rejected.ConsorsFaults "vorher da"
            Expect.isEmpty (rejected |> steps [ UpdateConsorsUserIdInput "123" ]).ConsorsFaults "Tippen ist die nächste Aktion"
            let cancelled = rejected |> steps [ CancelEditing ]
            Expect.equal (cancelled.ConsorsUserIdInput, cancelled.ConsorsPinInput, cancelled.EditingSection) ("", "", None) "nichts bleibt im Modell"
        }

        // Wie `ingLateAnswerTests`: gesendet mit oder ohne PIN, während des Speicherns wird in kein, ein oder beide Felder
        // getippt, dann kommt `Ok`.
        test "Getipptes nach dem Senden bleibt im offenen Formular, ein unverändertes Feld wird geleert, nur die gesendete PIN hebt die Sperre auf" {
            for sentPin in [ ""; "geheim1" ] do
                for typedUser in [ None; Some "987654321001" ] do
                    for typedPin in [ None; Some "neu-geheim" ] do
                        let label = $"PIN gesendet: {sentPin <> String.Empty}, getippt: {typedUser}, {typedPin}"
                        let sent : ConsorsCredentials = { UserId = "123456789001"; Pin = sentPin }
                        let saved =
                            loadedWith { consorsView with LoginBlock = Some wrongPassword }
                            |> steps [ StartEditing ConsorsSection; UpdateConsorsUserIdInput sent.UserId; UpdateConsorsPinInput sentPin; SaveConsorsCredentials
                                       yield! typedUser |> Option.map UpdateConsorsUserIdInput |> Option.toList
                                       yield! typedPin |> Option.map UpdateConsorsPinInput |> Option.toList
                                       ConsorsCredentialsSaved (sent, Ok ()) ]
                        Expect.equal saved.ConsorsUserIdInput (typedUser |> Option.defaultValue "") $"Kennung: {label}"
                        Expect.equal saved.ConsorsPinInput (typedPin |> Option.defaultValue "") $"PIN: {label}"
                        Expect.equal (viewOf saved).LoginBlock (if sentPin = "" then Some wrongPassword else None) $"Sperre: {label}"
                        let stillTyping = typedUser.IsSome || typedPin.IsSome
                        Expect.equal saved.EditingSection (if stillTyping then Some ConsorsSection else None) $"Formular: {label}"
        }
    ]

/// Jede Antwort auf „Mit TAN anmelden“ und was danach dasteht.
let private tanAnswers : (string * Msg) list =
    let answered result = ConsorsConnectionAnswered result
    [ "angenommen ohne Depot", connected [ offer "4321" ]
      "angenommen, Bestand geholt", answered (Ok (ConsorsConnected ([ offer "4321" ], HoldingsRecorded)))
      "angenommen, Bestand gescheitert", answered (Ok (ConsorsConnected ([ offer "4321" ], HoldingsFailed "Die Consorsbank hat keinen Bestand geliefert.")))
      "abgelehnt", answered (Ok ConsorsTanRejected)
      "verlangt wieder eine", answered (Ok ConsorsTanNeeded)
      "keine TAN", answered (Error (SettingsError.ConsorsSettingsInvalid [ consorsTanInvalidText ]))
      "Anmeldung abgelehnt", answered (Error (SettingsError.ConsorsLoginRejected wrongPassword))
      "Bank nicht erreichbar", answered (Error (SettingsError.ConsorsConnectionFailed "Die Consorsbank ist gerade nicht erreichbar."))
      "Antwort verloren", ConsorsConnectionAnswerLost "Http error (0)" ]

[<Tests>]
let consorsTanTests =
    testList "Einstellungen: Karte Consors, Mit TAN anmelden" [
        test "Ein leeres Feld sperrt den Knopf, eine TAN gibt ihn frei, ein Doppeltipp schickt genau einen Aufruf mit ihr" {
            let calls = newCalls ()
            let ports = portsWith calls
            let start = loadedWith tanNeeded
            for blank in [ ""; "   " ] do
                let empty = start |> stepsWith ports [ UpdateConsorsTanInput blank ]
                Expect.isTrue (consorsTanLocked empty) "gesperrt"
                Expect.isNone (empty |> stepsWith ports [ ConnectConsorsWithTan ]).ConsorsCall "ruft nichts"
            let typed = start |> stepsWith ports [ UpdateConsorsTanInput tan ]
            Expect.isFalse (consorsTanLocked typed) "frei"
            let sending = typed |> stepsWith ports [ ConnectConsorsWithTan; ConnectConsorsWithTan ]
            Expect.equal calls.Tans [ tan ] "ein Aufruf"
            Expect.equal sending.ConsorsCall (Some ConsorsSendingTan) "er läuft"
            Expect.isTrue (consorsTanLocked sending) "gesperrt"
            Expect.equal calls.Tests 0 "kein Test ohne TAN daneben"
        }

        test "Während des Aufrufs nimmt das Feld nichts an" {
            let sending = loadedWith tanNeeded |> steps [ UpdateConsorsTanInput tan; ConnectConsorsWithTan ]
            let field (model: Model) = Components.Settings.View.consorsTanInput model ignore
            Expect.isTrue (field sending).ReadOnly "schreibgeschützt"
            Expect.isFalse (field (loadedWith tanNeeded)).ReadOnly "sonst bedienbar"
            Expect.equal (sending |> steps [ UpdateConsorsTanInput "111111" ]).ConsorsTanInput tan "Tippen ändert nichts"
        }

        // Bug aus dem Review zu banking-import-nqgt0: die Antwort leert das Feld und sperrt damit den Knopf, der den Fokus hatte.
        test "Steht nach dem Versuch ein Fehler am TAN-Feld, bekommt es den Fokus, sonst nie" {
            let invalid = Error (SettingsError.ConsorsSettingsInvalid [ "Die TAN besteht aus 4 bis 9 Ziffern." ])
            for label, answer, focused in
                [ "abgelehnt", Ok ConsorsTanRejected, 1
                  "weiter nötig", Ok ConsorsTanNeeded, 1
                  "keine TAN", invalid, 1
                  "angemeldet", Ok (ConsorsConnected ([], HoldingsRecorded)), 0
                  "gesperrt", Error (SettingsError.ConsorsLoginRejected wrongPassword), 0 ] do
                let calls = newCalls ()
                let ports = portsWith calls
                let sending = loadedWith tanNeeded |> stepsWith ports [ UpdateConsorsTanInput tan; ConnectConsorsWithTan ]
                let _, cmd = SettingsState.updateWith ports (ConsorsConnectionAnswered answer) sending
                cmd |> List.iter (fun run -> run ignore)
                Expect.equal calls.Focused focused label
            let calls = newCalls ()
            let testing = loadedWith consorsView |> stepsWith (portsWith calls) [ TestConsorsConnection ]
            let _, cmd = SettingsState.updateWith (portsWith calls) (ConsorsConnectionAnswered (Ok ConsorsTanNeeded)) testing
            cmd |> List.iter (fun run -> run ignore)
            Expect.equal calls.Focused 0 "nach „Verbindung testen“ öffnet nur das Feld"
        }

        // Kriterium: „Das Feld ist nach jedem Versuch leer“, und die TAN steht in keiner Meldung.
        test "Nach jeder Antwort ist das Feld leer, die TAN steht nirgends im Modell und geht nicht noch einmal hinaus" {
            for label, answer in tanAnswers do
                let calls = newCalls ()
                let ports = portsWith calls
                let answered = loadedWith tanNeeded |> stepsWith ports [ UpdateConsorsTanInput tan; ConnectConsorsWithTan; answer ]
                Expect.equal answered.ConsorsTanInput "" $"{label}: Feld leer"
                Expect.isFalse ((sprintf "%A" answered).Contains tan) $"{label}: nirgends im Modell"
                Expect.isNone answered.ConsorsCall $"{label}: der Aufruf ist zu Ende"
                let again = answered |> stepsWith ports [ ConnectConsorsWithTan ]
                Expect.equal calls.Tans [ tan ] $"{label}: kein zweites Senden"
                Expect.isNone again.ConsorsCall $"{label}: nichts läuft"
        }

        test "Abgelehnt, ungültig oder wieder verlangt: rot am Feld, „TAN nötig“ bleibt" {
            for answer, text in
                [ Ok ConsorsTanRejected, consorsTanRejectedText
                  Ok ConsorsTanNeeded, consorsTanStillNeededText
                  Error (SettingsError.ConsorsSettingsInvalid [ consorsTanInvalidText ]), consorsTanInvalidText ] do
                let model = loadedWith tanNeeded |> steps [ UpdateConsorsTanInput tan; ConnectConsorsWithTan; ConsorsConnectionAnswered answer ]
                Expect.equal model.ConsorsFaults [ ConsorsTanField, text ] "am Feld"
                Expect.isNone model.Feedback "keine zweite Meldung"
                Expect.equal (bodyOf model) ConsorsTanBody "das Feld steht weiter da"
                Expect.isEmpty (model |> steps [ UpdateConsorsTanInput "1" ]).ConsorsFaults "Tippen nimmt den Fehler weg"
        }

        test "Angenommen ohne gewähltes Depot: die Depotwahl öffnet" {
            let model = loadedWith tanNeeded |> steps [ UpdateConsorsTanInput tan; ConnectConsorsWithTan; connected [ offer "4321" ] ]
            Expect.equal (draftsOf model |> List.map (fun d -> d.Key)) [ "4321" ] "Depotwahl"
            Expect.equal (consorsStatus (viewOf model)) ConsorsNothingChosen "angemeldet, noch kein Depot gewählt"
        }

        test "Angenommen mit gewähltem Depot: Lesen mit „✓ …“ zum Bestand, die Sicht wird nachgelesen; scheitert der Bestand, steht der Grund rot" {
            let after holdings =
                let calls = newCalls ()
                let model =
                    loadedWith { tanNeeded with Depot = Some savedDepot }
                    |> stepsWith (portsWith calls)
                        [ UpdateConsorsTanInput tan; ConnectConsorsWithTan
                          ConsorsConnectionAnswered (Ok (ConsorsConnected ([ offer "4321" ], holdings))) ]
                Expect.equal (bodyOf model) ConsorsReadBody "keine Depotwahl, das Depot ist gewählt"
                Expect.equal (consorsStatus (viewOf model)) ConsorsReady "Eingerichtet"
                Expect.equal calls.Reads 1 "nachgelesen"
                model.Feedback
            Expect.equal (after HoldingsRecorded) (Some (ConsorsLine, SettingsNote.Done consorsHoldingsRecordedText)) "Bestand geholt"
            Expect.equal
                (after (HoldingsFailed "Die Consorsbank hat keinen Bestand geliefert."))
                (Some (ConsorsTestBlock, SettingsNote.Failed "Die Consorsbank hat keinen Bestand geliefert."))
                "Bestand gescheitert"
        }

        test "Anmeldung abgelehnt: die Karte zeigt die Sperre statt „TAN nötig“, ohne rote Meldung" {
            let model =
                loadedWith tanNeeded
                |> steps [ UpdateConsorsTanInput tan; ConnectConsorsWithTan; ConsorsConnectionAnswered (Error (SettingsError.ConsorsLoginRejected refused)) ]
            Expect.equal (viewOf model) { consorsView with LoginBlock = Some refused } "die Sperre räumt „TAN nötig“ weg, wie auf dem Server"
            Expect.isNone model.Feedback "der gelbe Hinweis der Karte reicht"
        }

        test "Ein anderer Fehler steht rot über den Knöpfen, die Sicht wird nachgelesen, „TAN nötig“ bleibt bis dahin" {
            let calls = newCalls ()
            let model =
                loadedWith tanNeeded
                |> stepsWith (portsWith calls)
                    [ UpdateConsorsTanInput tan; ConnectConsorsWithTan
                      ConsorsConnectionAnswered (Error (SettingsError.ConsorsConnectionFailed "Die Consorsbank ist gerade nicht erreichbar.")) ]
            Expect.equal model.Feedback (Some (ConsorsTestBlock, SettingsNote.Failed "Die Consorsbank ist gerade nicht erreichbar.")) "rot"
            Expect.equal (bodyOf model) ConsorsTanBody "das Feld steht weiter da"
            Expect.equal calls.Reads 1 "die Anmeldung kann trotz Fehler gelungen sein"
        }

        test "„Bearbeiten“ und ein Stand ohne „TAN nötig“ leeren das Feld, das Bearbeiten einer anderen Karte nicht" {
            let typed = loadedWith tanNeeded |> steps [ UpdateConsorsTanInput tan ]
            Expect.equal (typed |> steps [ StartEditing ConsorsSection ]).ConsorsTanInput "" "Bearbeiten"
            for gone in [ consorsView; { consorsView with LoginBlock = Some refused } ] do
                let reread = typed |> steps [ RereadBankViews ]
                Expect.equal (reread |> steps [ BankViewsReloaded (reread.BankViewsRead, Ok (settingsWith gone)) ]).ConsorsTanInput "" "still gelesen"
                Expect.equal (typed |> steps [ SettingsLoaded (Ok (settingsWith gone)) ]).ConsorsTanInput "" "neu geladen"
            Expect.equal (typed |> steps [ StartEditing SyncSection; CancelEditing ]).ConsorsTanInput tan "andere Karte"
        }
    ]

[<Tests>]
let consorsConnectionTests =
    testList "Einstellungen: Karte Consors, Verbindung testen" [
        test "Gelungen: die Depotwahl öffnet und eine Sperre fällt" {
            let model = loadedWith { consorsView with LoginBlock = Some refused } |> steps [ TestConsorsConnection; connected [ offer "4321" ] ]
            Expect.isSome model.ConsorsPick "Depotwahl"
            Expect.equal (consorsStatus (viewOf model)) ConsorsNothingChosen "keine Sperre, noch kein Depot gewählt"
        }

        test "„TAN nötig“ ist eine Antwort: das TAN-Feld steht da, ohne Fehler" {
            let model = loadedWith consorsView |> steps [ TestConsorsConnection; ConsorsConnectionAnswered (Ok ConsorsTanNeeded) ]
            Expect.equal (bodyOf model) ConsorsTanBody "TAN-Feld"
            Expect.isEmpty model.ConsorsFaults "kein Fehler am Feld"
            Expect.isNone model.Feedback "keine Meldung"
        }

        test "Abgelehnt: die Sperre ist ein Zustand der Karte; gescheitert: rot über den Knöpfen" {
            let blocked = loadedWith consorsView |> steps [ TestConsorsConnection; ConsorsConnectionAnswered (Error (SettingsError.ConsorsLoginRejected wrongPassword)) ]
            Expect.equal (viewOf blocked).LoginBlock (Some wrongPassword) "gelber Hinweis"
            Expect.isNone blocked.Feedback "kein roter Text daneben"
            let failed = loadedWith consorsView |> steps [ TestConsorsConnection; ConsorsConnectionAnswered (Error (SettingsError.DatabaseError ("connect_consors", "Der Grund steht im Server-Log."))) ]
            Expect.equal failed.Feedback (Some (ConsorsTestBlock, SettingsNote.Failed "Der Grund steht im Server-Log.")) "ohne technischen Vorsatz"
        }

        // Review zu banking-import-nqgt0: ein grünes ✓ stand über „Nach „Verbindung testen“ wählst du hier …“ und schickte
        // Roman zu dem Schritt, der gerade ohne Ergebnis lief.
        test "Liefert die Bank kein Depot, steht das gelb da und nichts öffnet" {
            let model = picking None []
            Expect.isNone model.ConsorsPick "keine leere Wahl, die ein gewähltes Depot abwählte"
            Expect.equal
                model.Feedback
                (Some (ConsorsTestBlock, SettingsNote.Uncertain "Verbunden, aber die Consorsbank liefert kein Depot. Prüfe im Online-Banking, ob dieser Zugang ein Depot hat."))
                "Satz"
        }
    ]

[<Tests>]
let consorsDepotTests =
    testList "Einstellungen: Karte Consors, Depot wählen" [
        test "Das eine Depot kommt mit Häkchen und dem Namen „Consors-Depot“; der Satz zählt die Depots" {
            Expect.equal
                (draftsOf (picking None [ offer "4321" ]))
                [ { Key = "4321"; Product = "Depot"; LedgerAccountName = None; Chosen = true; Name = "Consors-Depot" } ]
                "vorbelegt wie in der Skizze"
            Expect.equal (consorsVerifiedText 1) "Verbunden. Die Consorsbank liefert 1 Depot." "Einzahl"
            Expect.equal (consorsVerifiedText 2) "Verbunden. Die Consorsbank liefert 2 Depots." "Mehrzahl"
        }

        test "Mehrere Depots kommen ohne Häkchen, ein gewähltes trägt seins; ein gewähltes, das fehlt, setzt keins an ein fremdes" {
            let chosen saved offers = draftsOf (picking saved offers) |> List.map (fun d -> d.Key, d.Chosen)
            Expect.equal (chosen None [ offer "4321"; offer "8765" ]) [ "4321", false; "8765", false ] "Roman wählt"
            Expect.equal (chosen (Some savedDepot) [ offer "8765"; offer "4321" ]) [ "8765", false; "4321", true ] "das gewählte"
            Expect.equal (chosen (Some savedDepot) [ offer "8765" ]) [ "8765", false ] "ein anderes Depot"
        }

        test "Ein neues Häkchen nimmt das alte weg, ein zweiter Tipp wählt ab; ohne Häkchen geht `None` hinaus" {
            let start = picking None [ offer "4321"; offer "8765" ]
            let chosen keys = start |> steps (keys |> List.map ToggleConsorsDepot) |> draftsOf |> List.filter (fun d -> d.Chosen) |> List.map (fun d -> d.Key)
            Expect.equal (chosen [ "4321" ]) [ "4321" ] "eins"
            Expect.equal (chosen [ "4321"; "8765" ]) [ "8765" ] "das neue statt des alten"
            Expect.equal (chosen [ "4321"; "4321" ]) [] "abgewählt"
            let calls = newCalls ()
            start |> stepsWith (portsWith calls) [ SaveConsorsDepot ] |> ignore
            start |> stepsWith (portsWith calls) [ ToggleConsorsDepot "8765"; SetConsorsDepotName ("8765", "Altersvorsorge"); SaveConsorsDepot; SaveConsorsDepot ] |> ignore
            Expect.equal calls.Depots [ None; Some { ChoiceKey = "8765"; ChoiceName = "Altersvorsorge" } ] "je ein Aufruf mit der Wahl"
        }

        // Bug aus dem Review zu banking-import-nqgt0: ein Tipp während des Speicherns ging mit dem Schließen der Wahl still verloren.
        test "Während „Depot speichern“ läuft, ändert ein Tipp auf das Häkchen nichts" {
            let saving = picking None [ offer "4321"; offer "8765" ] |> steps [ ToggleConsorsDepot "4321"; SaveConsorsDepot ]
            Expect.equal (saving |> steps [ ToggleConsorsDepot "8765" ] |> draftsOf) (draftsOf saving) "die Wahl bleibt"
        }

        test "Ab zwei Depots sagt der Satz darunter, dass BB genau eines abruft" {
            let extra = "BB ruft genau ein Depot ab."
            Expect.isFalse ((consorsDepotNoteText 1).Contains extra) "eins"
            Expect.stringStarts (consorsDepotNoteText 2) extra "zwei"
            Expect.stringContains (consorsDepotNoteText 2) (consorsDepotNoteText 1) "der Rest bleibt"
        }

        test "Gespeichert: die Wahl schließt, das Depot steht im Lesen mit dem Namen des Kontos, auch nach Abbrechen während des Speicherns" {
            let withAccount = { offer "4321" with LedgerAccountName = Some "Mein Depot" }
            for label, offers, name, meanwhile, account in
                [ "neues Konto", [ offer "4321" ], " Consors ", [], "Consors"
                  "vorhandenes Konto", [ withAccount ], "egal", [], "Mein Depot"
                  "abgebrochen", [ offer "4321" ], "Consors", [ CancelEditing ], "Consors" ] do
                let saving = picking None offers |> steps [ SetConsorsDepotName ("4321", name); SaveConsorsDepot ]
                Expect.equal saving.ConsorsCall (Some ConsorsSavingDepot) $"{label}: der Aufruf läuft"
                let drafts = draftsOf saving
                let saved = saving |> steps (meanwhile @ [ ConsorsDepotSaved (drafts, consorsChoiceOf drafts, Ok ()) ])
                Expect.isNone saved.ConsorsPick $"{label}: Wahl zu"
                Expect.equal (viewOf saved).Depot (Some { savedDepot with DepotAccountName = account }) $"{label}: im Lesen"
                Expect.equal (consorsStatus (viewOf saving), consorsStatus (viewOf saved)) (ConsorsNothingChosen, ConsorsReady) $"{label}: der Kopf wechselt ohne Neuladen"
                Expect.equal saved.Feedback (Some (ConsorsLine, SettingsNote.Done "Depot gespeichert")) $"{label}: Zeile"
            let cleared = picking (Some savedDepot) [ offer "4321" ] |> steps [ ToggleConsorsDepot "4321" ]
            let saved = cleared |> steps [ SaveConsorsDepot; ConsorsDepotSaved (draftsOf cleared, None, Ok ()) ]
            Expect.isNone (viewOf saved).Depot "abgewählt"
            Expect.equal (consorsStatus (viewOf cleared), consorsStatus (viewOf saved)) (ConsorsReady, ConsorsNothingChosen) "der Kopf sagt ohne Neuladen wieder „Nichts gewählt“"
            Expect.equal saved.Feedback (Some (ConsorsLine, SettingsNote.Done "Gespeichert: kein Depot")) "Zeile ohne Depot"
        }

        test "Abgelehnt: der Grund steht am Depot als eigener Satz, ein Fehler ohne Depot über dem Knopf, die Wahl bleibt offen" {
            let saving = picking None [ offer "4321" ] |> steps [ SetConsorsDepotName ("4321", ""); SaveConsorsDepot ]
            let drafts = draftsOf saving
            let choice = consorsChoiceOf drafts
            let known : Server.Validation.ListedDepot list = [ { ListedNumber = "0000004321"; ListedProduct = "Depot" } ]
            let messages =
                match Server.Validation.validateDepotChoices global.Ledger.Depot.ConsorsBank known [] [] (Option.toList choice) with
                | Error messages -> messages
                | Ok _ -> failtest "abgelehnt erwartet"
            let rejected = saving |> steps [ ConsorsDepotSaved (drafts, choice, refusedWith (SettingsError.ConsorsSettingsInvalid messages)) ]
            Expect.equal rejected.ConsorsFaults [ ConsorsDepotChoice "4321", "Kein Name für das Depot angegeben." ] "am Depot"
            Expect.equal rejected.ConsorsPick saving.ConsorsPick "die Wahl bleibt"
            let failed = saving |> steps [ ConsorsDepotSaved (drafts, choice, refusedWith (SettingsError.DatabaseError ("save", "Die Datenbank ist gesperrt."))) ]
            Expect.equal failed.ConsorsFaults [ ConsorsDepotForm, "Die Datenbank ist gesperrt." ] "über „Depot speichern“"
        }

        test "Während des Speicherns ist das Feld „Name im Kassenbuch“ schreibgeschützt" {
            let field (model: Model) = Components.Settings.View.consorsDepotNameInput model (draftsOf model).Head ignore
            let start = picking None [ offer "4321" ]
            Expect.isFalse (field start).ReadOnly "vorher bedienbar"
            Expect.isTrue (field (start |> steps [ SaveConsorsDepot ])).ReadOnly "während des Aufrufs"
        }

        // Ohne geladenen Stand kennt BB das gewählte Depot nicht: eine Wahl ohne sein Häkchen wählte es beim Speichern ab.
        test "Kommt die Antwort, während die Einstellungen laden, öffnet keine Wahl" {
            let model = loadedWith { consorsView with Depot = Some savedDepot } |> steps [ TestConsorsConnection; LoadSettings; connected [ offer "4321"; offer "8765" ] ]
            Expect.isNone model.ConsorsPick "keine Wahl"
            Expect.equal model.Feedback (Some (ConsorsLine, SettingsNote.Done (consorsVerifiedText 2))) "der Satz steht da"
        }

        test "Bearbeiten, Abbrechen und ein neuer Verbindungstest schließen die Wahl" {
            for name, msg in [ "Bearbeiten", StartEditing ConsorsSection; "Abbrechen", CancelEditing; "Verbindung testen", TestConsorsConnection ] do
                Expect.isNone (picking None [ offer "4321" ] |> steps [ msg ]).ConsorsPick name
        }
    ]

/// Führt die Effekte eines Cmd aus und gibt die erste Nachricht zurück, höchstens nach 5 s.
let private firstDispatched (cmd: Cmd<'msg>) : 'msg =
    let collected = new System.Collections.Concurrent.BlockingCollection<'msg>()
    cmd |> List.iter (fun effect -> effect collected.Add)
    let mutable msg = Unchecked.defaultof<'msg>
    if collected.TryTake(&msg, 5000) then msg else failtest "keine Nachricht innerhalb von 5 s"

[<Tests>]
let consorsLostAnswerTests =
    /// Schickt `msg` mit Ports, deren Antwort verloren geht, und verarbeitet, was ankommt.
    let losing (msg: Msg) (model: Model) : Model * Calls =
        let calls = newCalls ()
        let ports =
            { portsWith calls with
                SaveConsorsCredentials = lost
                TestConsorsConnection = fun () -> calls.Tests <- calls.Tests + 1; lost ()
                ConnectConsorsWithTan = fun sent -> calls.Tans <- calls.Tans @ [ sent ]; lost ()
                SaveConsorsDepot = lost }
        let sent, cmd = SettingsState.updateWith ports msg model
        let answered, _ = SettingsState.updateWith ports (firstDispatched cmd) sent
        Expect.isNone answered.ConsorsCall "kein Aufruf läuft mehr"
        Expect.isEmpty answered.ConsorsFaults "nichts Rotes"
        Expect.equal calls.Reads 1 "der Stand wird neu gelesen"
        answered, calls
    testList "Einstellungen: Karte Consors, verlorene Antworten" [
        test "Verbindung testen und Mit TAN anmelden: gelb mit dem eigenen Satz, kein zweiter Versuch" {
            let tested, testCalls = loadedWith consorsView |> losing TestConsorsConnection
            Expect.equal tested.Feedback (Some (ConsorsTestBlock, SettingsNote.Uncertain consorsTestAnswerLostText)) "Test"
            Expect.equal testCalls.Tests 1 "ein Test"
            let sent, tanCalls = loadedWith tanNeeded |> steps [ UpdateConsorsTanInput tan ] |> losing ConnectConsorsWithTan
            Expect.equal sent.Feedback (Some (ConsorsTestBlock, SettingsNote.Uncertain consorsTanAnswerLostText)) "TAN"
            Expect.equal tanCalls.Tans [ tan ] "BB schickt sie nicht noch einmal"
            // Kam die TAN an, steht nach dem Lesen die eingerichtete Karte da, der gelbe Satz bleibt.
            let reread = sent |> steps [ BankViewsReloaded (sent.BankViewsRead, Ok (settingsWith consorsView)) ]
            Expect.equal (bodyOf reread) ConsorsReadBody "eingerichtet"
            Expect.equal reread.Feedback sent.Feedback "Lesen ist keine Aktion"
        }

        test "Speichern: gelb am offenen Formular, Eingaben und Wahl bleiben" {
            let editing = loadedWith consorsView |> steps [ StartEditing ConsorsSection; UpdateConsorsUserIdInput "123456789001"; UpdateConsorsPinInput "geheim1" ]
            let saved, _ = editing |> losing SaveConsorsCredentials
            Expect.equal saved.Feedback (Some (FormField ConsorsSection, SettingsNote.Uncertain saveAnswerMissingText)) "Zugangsdaten"
            Expect.equal (saved.EditingSection, saved.ConsorsUserIdInput, saved.ConsorsPinInput) (Some ConsorsSection, "123456789001", "geheim1") "Formular bleibt"
            let choosing = picking None [ offer "4321" ]
            let depot, _ = choosing |> losing SaveConsorsDepot
            Expect.equal depot.Feedback (Some (FormField ConsorsSection, SettingsNote.Uncertain saveAnswerMissingText)) "Depot"
            Expect.equal depot.ConsorsPick choosing.ConsorsPick "Wahl bleibt"
        }
    ]

[<Tests>]
let bankViewsTests =
    testList "Einstellungen: Sicht von ING und Consors still nachlesen" [
        // Kriterium „Karte nach einem Abruf“: `IngSettingsReloaded` übernahm nur `Ing`.
        test "Das Lesen übernimmt beide Sichten und sonst nichts, eine offene Eingabe und die Rückmeldung bleiben" {
            let calls = newCalls ()
            let ports = portsWith calls
            let blockedIng = { ingView with LoginBlock = Some refused }
            let answer : AppSettingsView =
                { settingsWith tanNeeded with Ing = Some blockedIng; Sync = { DaysToFetch = 90; AutoFetchEnabled = false; AutoFetchIntervalMinutes = 60 } }
            let editing =
                loadedWith consorsView
                |> stepsWith ports [ StartEditing ConsorsSection; UpdateConsorsUserIdInput "123456789001"; UpdateConsorsPinInput "geheim1"; SaveConsorsCredentials
                                     ConsorsCredentialsSaved ({ UserId = "123456789001"; Pin = "geheim1" }, refusedWith (SettingsError.DatabaseError ("save", "Datenbank gesperrt."))) ]
            let reading = editing |> stepsWith ports [ RereadBankViews ]
            Expect.equal calls.Reads 1 "ein Lesen"
            Expect.equal reading.Settings editing.Settings "der Stand bleibt sichtbar, kein Ladezustand"
            let read = reading |> stepsWith ports [ BankViewsReloaded (reading.BankViewsRead, Ok answer) ]
            Expect.equal read.Settings (Success { settingsWith tanNeeded with Ing = Some blockedIng }) "nur ING und Consors"
            Expect.equal { read with Settings = editing.Settings; BankViewsRead = editing.BankViewsRead; BankViewsOutdated = editing.BankViewsOutdated } editing "Formular, Eingaben und Fehler bleiben"
        }

        test "Eine getippte TAN übersteht das Lesen, solange die Bank eine verlangt; ein Lesefehler ändert nichts" {
            let typed = loadedWith tanNeeded |> steps [ UpdateConsorsTanInput tan; RereadBankViews ]
            for answer in [ Ok (settingsWith tanNeeded); Error "keine Verbindung zum Server" ] do
                let read = typed |> steps [ BankViewsReloaded (typed.BankViewsRead, answer) ]
                Expect.equal (read.ConsorsTanInput, bodyOf read) (tan, ConsorsTanBody) "Feld mit Eingabe"
        }

        test "Die Antwort eines überholten Lesens fällt weg" {
            let first = loadedWith consorsView |> steps [ RereadBankViews ]
            let second = first |> steps [ RereadBankViews ]
            let late = second |> steps [ BankViewsReloaded (first.BankViewsRead, Ok (settingsWith tanNeeded)) ]
            Expect.equal (viewOf late) consorsView "nur das jüngste zählt"
        }

        // Diese drei Antworten stoßen selbst kein Lesen an. Bei der Rückkehr in die App liest BB auch die Sicht der ING.
        test "Ein Lesen von davor nimmt weder ein gespeichertes Depot noch ein Ergebnis der ING zurück, BB liest dann noch einmal" {
            let before = { settingsWith consorsView with Ing = Some { ingView with LoginBlock = Some refused } }
            let choice : DepotChoice = { ChoiceKey = "4321"; ChoiceName = "Consors-Depot" }
            let drafts = consorsDepotDraftsOf None [ offer "4321" ]
            let ingSelection : IngImportSelection = { ImportAccounts = []; ImportDepots = [ choice ] }
            for label, answer in
                [ "Depot der Consorsbank gespeichert", ConsorsDepotSaved (drafts, Some choice, Ok ())
                  "ING verbunden", IngConnectionTested (DateTime(2026, 12, 31), Ok { BankAccounts = []; OfferedDepots = [] })
                  "Konten der ING gespeichert", IngAccountsSaved ([], drafts, ingSelection, Ok ()) ] do
                let calls = newCalls ()
                let ports = portsWith calls
                let model, _ = SettingsState.init ()
                let reading = model |> stepsWith ports [ SettingsLoaded (Ok before); RereadBankViews ]
                let answered = reading |> stepsWith ports [ answer ]
                Expect.notEqual answered.Settings reading.Settings $"{label}: die Antwort ändert die Sicht"
                let late = answered |> stepsWith ports [ BankViewsReloaded (reading.BankViewsRead, Ok before) ]
                Expect.equal late.Settings answered.Settings $"{label}: bleibt"
                Expect.equal calls.Reads 2 $"{label}: noch ein Lesen"
        }

        test "Das zweite Lesen nach einem überholten geht wirklich hinaus, nach dem stillen Lesen und nach dem Laden der Seite" {
            let fresh = settingsWith tanNeeded
            let ports = { portsWith (newCalls ()) with GetSettings = fun () -> async { return fresh } }
            let old = Ok (settingsWith consorsView)
            let outdated = { loadedWith consorsView with BankViewsOutdated = true }
            for label, model, msg in
                [ "still gelesen", outdated, BankViewsReloaded (outdated.BankViewsRead, old)
                  "geladen", { outdated with Settings = Loading }, SettingsLoaded old ] do
                let after, cmd = SettingsState.updateWith ports msg model
                Expect.equal (firstDispatched cmd) (BankViewsReloaded (after.BankViewsRead, Ok fresh)) label
        }

        // Review zu banking-import-nqgt0: „Einstellungen speichern“, sofort „Bearbeiten“ bei Consors, und die Antwort schloss das
        // fremde Formular. Das Getippte lag dann unsichtbar im Modell.
        test "Die Antwort auf das Speichern einer Karte schließt nur deren Formular" {
            let sync : SyncSettings = { DaysToFetch = 30; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 360 }
            let comdirect : ComdirectSettings = { ClientId = ""; ClientSecret = ""; Username = ""; Password = ""; AccountId = Some "konto" }
            for label, own, answer in
                [ "Sync-Einstellungen", SyncSection, SyncSettingsSaved (sync, Ok ())
                  "Comdirect", ComdirectSection, ComdirectCredentialsSaved (comdirect, Ok ()) ] do
                let typing = loadedWith consorsView |> steps [ StartEditing own; StartEditing ConsorsSection; UpdateConsorsUserIdInput "123456789001" ]
                let kept = typing |> steps [ answer ]
                Expect.equal (kept.EditingSection, kept.ConsorsUserIdInput) (Some ConsorsSection, "123456789001") $"{label}: Consors bleibt offen"
                Expect.isNone (loadedWith consorsView |> steps [ StartEditing own; answer ]).EditingSection $"{label}: das eigene schließt"
        }

        // „TAN eingeben“ im Sheet und die Einträge in „Zu tun“.
        test "Der Sprung rollt die Karte einmal ins Bild und schließt nur ein Formular ohne Eingabe" {
            let open' = { offer "4321" with LedgerAccountName = None }
            let start = loadedWith tanNeeded
            let editing = start |> steps [ StartEditing ConsorsSection; ConsorsCardRevealed ]
            // „TAN nötig“ kommt aus einem Abruf, während die Depotwahl offen ist.
            let choosing =
                let model = picking None [ open' ] |> steps [ RereadBankViews ]
                model |> steps [ BankViewsReloaded (model.BankViewsRead, Ok (settingsWith tanNeeded)) ]
            for label, model, expected in
                [ "TAN-Feld", start, ConsorsTanBody
                  "leeres Formular", editing, ConsorsTanBody
                  "getippte Kennung", editing |> steps [ UpdateConsorsUserIdInput "1" ], ConsorsCredentialsBody
                  "getipptes Passwort", editing |> steps [ UpdateConsorsPinInput "1" ], ConsorsCredentialsBody
                  "speichert gerade", editing |> steps [ SaveConsorsCredentials ], ConsorsCredentialsBody
                  "unveränderte Depotwahl", choosing, ConsorsTanBody
                  "geänderter Name", choosing |> steps [ SetConsorsDepotName ("4321", "Mein Depot") ], ConsorsPickBody [ { (draftsOf choosing).Head with Name = "Mein Depot" } ] ] do
                let jumped = model |> steps [ RevealConsorsCardRequested ]
                Expect.isTrue jumped.RevealConsorsCard $"{label}: rollt"
                Expect.isFalse jumped.RevealIngCard $"{label}: nicht die Karte ING"
                Expect.equal (bodyOf jumped) expected label
                Expect.isFalse (jumped |> steps [ ConsorsCardRevealed ]).RevealConsorsCard $"{label}: einmal"
        }

        test "Ein offenes Formular einer anderen Karte bleibt beim Sprung stehen" {
            let jumped = loadedWith tanNeeded |> steps [ StartEditing SyncSection; RevealConsorsCardRequested ]
            Expect.equal jumped.EditingSection (Some SyncSection) "Sync-Einstellungen"
        }

        test "„Bearbeiten“ der Karte Consors rollt sie ins Bild, ein abgewiesenes nicht" {
            Expect.isTrue (loadedWith consorsView |> steps [ StartEditing ConsorsSection ]).RevealConsorsCard "rollt"
            Expect.isFalse (loadedWith consorsView |> steps [ StartEditing SyncSection ]).RevealConsorsCard "„Bearbeiten“ einer anderen Karte nicht"
            let busy = loadedWith consorsView |> steps [ TestConsorsConnection; StartEditing ConsorsSection ]
            Expect.equal (busy.RevealConsorsCard, busy.EditingSection) (false, None) "während eines Aufrufs"
        }
    ]

// ============================================
// Sperren während eines Aufrufs (Doktrin Punkt 20)
// ============================================

/// Welcher Aufruf nach der Aufzählung läuft. Eigener Merker, nicht `ConsorsCall`.
type private Pending =
    | PendingSave
    | PendingTest
    | PendingTan
    | PendingDepot

type private Shown =
    | ShownReady
    | ShownTan
    | ShownBlocked

/// Was die Aufzählung über die Karte weiß.
type private Oracle =
    { Pending: Pending option
      Editing: bool
      /// Das Formular der Sync-Einstellungen ist offen.
      OtherEditing: bool
      PickOpen: bool
      /// Der Stand des Servers, soweit die Karte ihn kennt.
      Status: Shown
      /// Was im Feld „TAN aus der Consorsbank-App“ steht.
      Tan: string }

let private viewShowing (status: Shown) : ConsorsSettingsView =
    match status with
    | ShownReady -> consorsView
    | ShownTan -> tanNeeded
    | ShownBlocked -> { consorsView with LoginBlock = Some refused }

let private sentPin : ConsorsCredentials = { UserId = ""; Pin = "geheim1" }

/// Die Ereignisse in diesem Stand: Name, Nachrichten, ob eines einen Aufruf startet, und der Stand danach.
let private lockEvents (model: Model) (oracle: Oracle) : (string * Msg list * bool * Oracle) list =
    let idle = oracle.Pending.IsNone
    let starting condition pending after = if condition then { after with Pending = Some pending } else oracle
    let ended (after: Oracle) = { after with Pending = None }
    let tanShown = oracle.Status = ShownTan && not oracle.Editing && not oracle.PickOpen
    let answered result = [ ConsorsConnectionAnswered result ]
    let failure = SettingsError.ConsorsConnectionFailed "weg"
    let quietly status = [ RereadBankViews; BankViewsReloaded (model.BankViewsRead + 1, Ok (settingsWith (viewShowing status))) ]
    [ "Bearbeiten", [ StartEditing ConsorsSection ], false, (if idle then { oracle with Editing = true; OtherEditing = false; PickOpen = false; Tan = "" } else oracle)
      "Andere Karte bearbeiten", [ StartEditing SyncSection ], false, { oracle with Editing = false; OtherEditing = true; PickOpen = false }
      "Abbrechen", [ CancelEditing ], false, { oracle with Editing = false; OtherEditing = false; PickOpen = false }
      "PIN tippen", [ UpdateConsorsPinInput sentPin.Pin ], false, oracle
      "Speichern", [ SaveConsorsCredentials ], idle, starting idle PendingSave oracle
      "Testen", [ TestConsorsConnection ], idle && not oracle.Editing, starting (idle && not oracle.Editing) PendingTest { oracle with PickOpen = false }
      if tanShown then "TAN tippen", [ UpdateConsorsTanInput tan ], false, (if idle then { oracle with Tan = tan } else oracle)
      "Mit TAN anmelden", [ ConnectConsorsWithTan ], idle && tanShown && oracle.Tan <> "", starting (idle && tanShown && oracle.Tan <> "") PendingTan oracle
      "Häkchen", [ ToggleConsorsDepot "4321" ], false, oracle
      "Depot speichern", [ SaveConsorsDepot ], idle && oracle.PickOpen, starting (idle && oracle.PickOpen) PendingDepot oracle
      // Ein Abruf endete oder Roman kam zurück: der Server meldet einen anderen Stand. Eine getippte TAN bleibt, solange
      // das Feld bleibt.
      "still gelesen: TAN nötig", quietly ShownTan, false, { oracle with Status = ShownTan }
      "still gelesen: eingerichtet", quietly ShownReady, false, { oracle with Status = ShownReady; Tan = "" }
      match oracle.Pending with
      | Some PendingSave ->
          "Gespeichert", [ ConsorsCredentialsSaved (sentPin, Ok ()) ], false, ended { oracle with Editing = false; Status = ShownReady; Tan = "" }
          "Nicht gespeichert", [ ConsorsCredentialsSaved (sentPin, refusedWith failure) ], false, ended oracle
          "Speichern verloren", [ ConsorsCredentialsSaved (sentPin, Error (SaveFailure.AnswerMissing "weg")) ], false, ended oracle
      | Some PendingDepot ->
          let choice = Some { ChoiceKey = "4321"; ChoiceName = "Consors-Depot" }
          "Depot gespeichert", [ ConsorsDepotSaved (consorsDepotDraftsOf None [ offer "4321" ], choice, Ok ()) ], false, ended { oracle with PickOpen = false }
          "Depot abgelehnt", [ ConsorsDepotSaved ([], choice, refusedWith failure) ], false, ended oracle
          "Depot verloren", [ ConsorsDepotSaved ([], choice, Error (SaveFailure.AnswerMissing "weg")) ], false, ended oracle
      | Some (PendingTest | PendingTan) ->
          let after = { oracle with Tan = "" }
          "Verbunden", [ connected [ offer "4321" ] ], false, ended { after with Status = ShownReady; PickOpen = true }
          "Bestand geholt", answered (Ok (ConsorsConnected ([], HoldingsRecorded))), false, ended { after with Status = ShownReady }
          "TAN nötig", answered (Ok ConsorsTanNeeded), false, ended { after with Status = ShownTan }
          "TAN abgelehnt", answered (Ok ConsorsTanRejected), false, ended { after with Status = ShownTan }
          "Gesperrt", answered (Error (SettingsError.ConsorsLoginRejected refused)), false, ended { after with Status = ShownBlocked }
          "Gescheitert", answered (Error failure), false, ended after
          "Antwort verloren", [ ConsorsConnectionAnswerLost "weg" ], false, ended after
      | None -> () ]

[<Tests>]
let consorsLockTests =
    testList "Einstellungen: Karte Consors, Sperren in jeder Reihenfolge" [
        test "Nie zwei Aufrufe, die TAN geht nur aus ihrem Feld und einmal hinaus, die Karte zeigt immer genau einen Inhalt" {
            let calls = newCalls ()
            let ports = portsWith calls
            let counted () = calls.Saved.Length, calls.Tests, calls.Tans.Length, calls.Depots.Length
            let total () = let a, b, c, d = counted () in a + b + c + d
            let seen = System.Collections.Generic.HashSet<Oracle * Model>(HashIdentity.Structural)
            let sentTans = ref 0
            let rec visit (path: string list) (oracle: Oracle) (model: Model) =
                // Die Nummer des Lesens wächst mit jedem Schritt; hier zählt nur, was die Karte zeigt.
                if seen.Add(oracle, { model with BankViewsRead = 0 }) then
                    for name, msgs, starts, after in lockEvents model oracle do
                        let trail = String.concat " → " (List.rev (name :: path))
                        let before, tansBefore = total (), calls.Tans.Length
                        let next = model |> stepsWith ports msgs
                        Expect.equal (total () - before) (if starts then 1 else 0) $"Aufrufe: {trail}"
                        if calls.Tans.Length > tansBefore then
                            Expect.equal (List.last calls.Tans) oracle.Tan $"die TAN aus dem Feld: {trail}"
                            sentTans.Value <- sentTans.Value + 1
                        Expect.equal next.ConsorsCall.IsSome after.Pending.IsSome $"läuft ein Aufruf? {trail}"
                        Expect.equal next.ConsorsTanInput after.Tan $"TAN im Feld: {trail}"
                        let expectedBody =
                            if after.Editing then "Formular"
                            elif after.PickOpen then "Depotwahl"
                            elif after.Status = ShownTan then "TAN"
                            else "Lesen"
                        let body =
                            match bodyOf next with
                            | ConsorsCredentialsBody -> "Formular"
                            | ConsorsPickBody _ -> "Depotwahl"
                            | ConsorsTanBody -> "TAN"
                            | ConsorsReadBody -> "Lesen"
                        Expect.equal body expectedBody $"Inhalt: {trail}"
                        Expect.equal (next.EditingSection = Some SyncSection) after.OtherEditing $"das fremde Formular: {trail}"
                        if after.Pending.IsSome then
                            Expect.isTrue (consorsTestLocked next && consorsTanLocked next) $"gesperrt während eines Aufrufs: {trail}"
                        visit (name :: path) after next
            visit [] { Pending = None; Editing = false; OtherEditing = false; PickOpen = false; Status = ShownReady; Tan = "" } (loadedWith consorsView)
            Expect.isGreaterThan seen.Count 500 "genug verschiedene Stände"
            Expect.isGreaterThan sentTans.Value 0 "die Aufzählung schickt TANs"
        }
    ]

// ============================================
// Stilles Lesen neben Aufrufen (Doktrin Punkt 20)
// ============================================

/// Der Server der Aufzählung: was gilt, unabhängig vom Client.
type private Bank = { TanOpen: bool; Locked: bool }

/// Ein Aufruf der Karte unterwegs: gesendet oder vom Server verarbeitet, mit der Antwort.
type private Flight =
    | Sent of withTan: bool
    | Processed of answer: Msg

type private Race =
    { Bank: Bank
      Flight: Flight option
      /// Stille Lesevorgänge: Nummer und was der Server las (`None`: noch nicht gelesen).
      Reads: (int * Bank option) list
      /// Das Laden der Einstellungen (Betreten der Seite).
      Load: Bank option option
      Attempts: int
      Returns: int
      Loads: int }

let private viewFor (bank: Bank) : ConsorsSettingsView =
    { consorsView with
        TanNeeded = bank.TanOpen
        LoginBlock = if bank.Locked then Some refused else None }

[<Tests>]
let consorsRaceTests =
    testList "Einstellungen: Karte Consors, stilles Lesen neben Aufrufen in jeder Reihenfolge" [
        // Ein Lesen, das vor dem Ende von „Mit TAN anmelden“ begann, trägt noch „TAN nötig“. Käme es danach an, stünde das
        // TAN-Feld wieder da, obwohl die Anmeldung gelang (Rückkehr aus der Consorsbank-App, während der Aufruf läuft).
        //
        // Nicht dabei: Die Antwort geht verloren, während der Server noch mit der Bank spricht. BB liest dann zu früh und zeigt
        // das TAN-Feld, bis Roman wieder in die App kommt oder abruft. Hingenommen: die Karte sagt gelb, dass der Ausgang offen
        // ist, und eine neue TAN hinter dem laufenden Aufruf weist der Server ab, ohne die Bank zu fragen (`BankLoginGate`).
        test "Sind alle Antworten da, zeigt die Karte den Stand des Servers" {
            let calls = newCalls ()
            let ports = portsWith calls
            let seen = System.Collections.Generic.HashSet<Race * Model>(HashIdentity.Structural)
            let ends = ref 0
            /// Schickt Nachrichten und merkt jedes neue stille Lesen.
            let send (msgs: Msg list) (race: Race) (model: Model) =
                msgs
                |> List.fold
                    (fun (race, model: Model) msg ->
                        let readsBefore = calls.Reads
                        let next = model |> stepsWith ports [ msg ]
                        let race = if calls.Reads > readsBefore && msg <> LoadSettings then { race with Reads = (next.BankViewsRead, None) :: race.Reads } else race
                        race, next)
                    (race, model)
            let rec visit (path: string list) (race: Race) (model: Model) =
                if seen.Add(race, model) then
                    let go name (race: Race, model: Model) = visit (name :: path) race model
                    let loaded = consorsSettingsView model |> Option.isSome
                    let tanShown = loaded && bodyOf model = ConsorsTanBody
                    let readShown = loaded && bodyOf model = ConsorsReadBody
                    if race.Flight.IsNone && race.Attempts < 2 then
                        let started = { race with Attempts = race.Attempts + 1 }
                        if tanShown then
                            go "Mit TAN anmelden" (send [ UpdateConsorsTanInput tan; ConnectConsorsWithTan ] { started with Flight = Some (Sent true) } model)
                        if readShown then
                            go "Verbindung testen" (send [ TestConsorsConnection ] { started with Flight = Some (Sent false) } model)
                    match race.Flight with
                    | Some (Sent withTan) ->
                        let processed bank result = { race with Bank = bank; Flight = Some (Processed (ConsorsConnectionAnswered result)) }
                        let free = { TanOpen = false; Locked = false }
                        go "Server: angemeldet" (processed free (Ok (ConsorsConnected ([ offer "4321" ], (if withTan then HoldingsRecorded else HoldingsNotAsked)))), model)
                        go "Server: TAN nötig" (processed { TanOpen = true; Locked = false } (Ok (if withTan then ConsorsTanRejected else ConsorsTanNeeded)), model)
                        go "Server: gesperrt" (processed { TanOpen = false; Locked = true } (Error (SettingsError.ConsorsLoginRejected refused)), model)
                        // Die Anmeldung gelang, danach lehnte die Bank den Auftrag ab (`provesLogin` auf dem Server).
                        go "Server: angemeldet, Auftrag abgelehnt" (processed free (Error (SettingsError.ConsorsConnectionFailed "abgelehnt")), model)
                    | Some (Processed answer) ->
                        go "Antwort" (send [ answer ] { race with Flight = None } model)
                        go "Antwort verloren" (send [ ConsorsConnectionAnswerLost "weg" ] { race with Flight = None } model)
                    | None -> ()
                    if race.Returns < 1 then go "Rückkehr in die App" (send [ RereadBankViews ] { race with Returns = race.Returns + 1 } model)
                    if race.Loads < 1 then go "Seite betreten" (send [ LoadSettings ] { race with Loads = race.Loads + 1; Load = Some None } model)
                    match race.Load with
                    | Some None -> go "Server lädt" ({ race with Load = Some (Some race.Bank) }, model)
                    | Some (Some bank) -> go "geladen" (send [ SettingsLoaded (Ok (settingsWith (viewFor bank))) ] { race with Load = None } model)
                    | None -> ()
                    for number, snapshot in race.Reads do
                        let others = race.Reads |> List.filter (fun (other, _) -> other <> number)
                        match snapshot with
                        | None -> go $"Server liest {number}" ({ race with Reads = (number, Some race.Bank) :: others }, model)
                        | Some bank ->
                            go $"Leseantwort {number}" (send [ BankViewsReloaded (number, Ok (settingsWith (viewFor bank))) ] { race with Reads = others } model)
                    if race.Flight.IsNone && race.Reads.IsEmpty && race.Load.IsNone then
                        ends.Value <- ends.Value + 1
                        let trail = String.concat " → " (List.rev path)
                        let view = viewOf model
                        Expect.equal { TanOpen = view.TanNeeded; Locked = view.LoginBlock.IsSome } race.Bank $"Stand des Servers: {trail}"
            for start in [ { TanOpen = true; Locked = false }; { TanOpen = false; Locked = false } ] do
                visit [] { Bank = start; Flight = None; Reads = []; Load = None; Attempts = 0; Returns = 0; Loads = 0 } (loadedWith (viewFor start))
            Expect.isGreaterThan ends.Value 100 "die Aufzählung erreicht genug Enden"
        }
    ]
