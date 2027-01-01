module Tests.SettingsIngCardTests

// banking-import-n4z2a: die Karte ING in den Einstellungen. Client-`update` unter .NET: Zugangsdaten speichern,
// Verbindungstest und „Konten speichern“, je Erfolg und Ablehnung, mit der Rückmeldung am Platz (Regel R3, ADR 0098),
// dazu die Sperren während eines Aufrufs als Aufzählung aller Reihenfolgen (Test-Doktrin Punkt 20).

open System
open Expecto
open Elmish
open Shared.Domain
open Types
open Components.Settings.Types

module SettingsState = Components.Settings.State

let private ibanGiro = "DE00 0000 0000 0000 0047 11"
let private ibanExtra = "DE00000000000000000815"
let private ibanDepot = "DE00000000000000000999"
let private ynabA = Guid.Parse "00000000-0000-0000-0004-00000000000a"
let private ynabB = Guid.Parse "00000000-0000-0000-0004-00000000000b"
let private today = DateTime(2026, 12, 2)

let private ingView : IngSettingsView =
    { HasUser = true; HasPin = true; Accounts = []; LoginBlock = None; SidecarConfigured = true; Depots = [] }

let private settingsWith (ing: IngSettingsView) : AppSettingsView =
    { Comdirect = None
      DefaultAccountId = None; QuickAddAccountId = None
      Sync = { DaysToFetch = 14; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 360 }
      Ing = Some ing
      Consors = None }

let private loadedWith (ing: IngSettingsView) : Model =
    let model, _ = SettingsState.init ()
    let next, _ = SettingsState.update (SettingsLoaded (Ok (settingsWith ing))) model
    next

let private run (msg: Msg) (model: Model) = SettingsState.update msg model

let private runAll (msgs: Msg list) (model: Model) : Model =
    msgs |> List.fold (fun m msg -> let next, _ = run msg m in next) model

let private ingOf (model: Model) : IngSettingsView =
    match model.Settings with
    | Success settings -> settings.Ing.Value
    | other -> failtest $"Einstellungen nicht geladen: {other}"

let private bankAccounts : IngBankAccount list =
    [ { Iban = ibanGiro; ProductName = "Girokonto"; StatementsAllowed = true }
      { Iban = ibanDepot; ProductName = "Depot"; StatementsAllowed = false }
      { Iban = ibanExtra; ProductName = "Extra-Konto"; StatementsAllowed = true } ]

/// Die Antwort des Verbindungstests ohne Depot.
let private connected : IngConnectionTest = { BankAccounts = bankAccounts; OfferedDepots = [] }

/// Eine Wahl nur mit Konten.
let private accountsOnly (choices: IngImportAccountChoice list) : IngImportSelection =
    { ImportAccounts = choices; ImportDepots = [] }

let private wrongPassword : BankLoginBlock = { Kind = WrongPassword; Codes = [ "9942" ]; RejectedAt = DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc) }
let private refused : BankLoginBlock = { Kind = LoginRefused; Codes = [ "9800"; "9931" ]; RejectedAt = DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc) }

let private importAccount : IngImportAccount =
    { Iban = "DE00000000000000004711"; Label = "Girokonto"; Kind = IngGiro; YnabAccountId = YnabAccountId ynabA; StartDate = today }
let private chosenDepot : ChosenDepot = { DepotLabel = "Direkt-Depot"; DepotKey = "5678"; DepotAccountName = "Depot Kinder" }

/// Gesendete Zugangsdaten ohne Eingabe (Kennung und PIN leer).
let private noInput : IngCredentials = { UserId = ""; Pin = "" }

/// Die Karte nach einem gelungenen Verbindungstest, mit beiden Konten gewählt und je einem YNAB-Ziel.
let private picked () : Model =
    loadedWith ingView
    |> runAll [ TestIngConnection
                IngConnectionTested (today, Ok connected)
                SetIngAccountYnab (ibanGiro, string ynabA)
                SetIngAccountYnab (ibanExtra, string ynabB) ]

[<Tests>]
let ingCardTests =
    testList "Einstellungen: Karte ING" [

        // banking-import-ckk0h: ohne Importkonto und ohne Depot ruft BB nichts ab, der Kopf sagte trotzdem „Eingerichtet“.
        test "Der Kopf nennt Eingerichtet erst mit Importkonto oder Depot, sonst Nichts gewählt, Nicht eingerichtet oder Gesperrt; eine Sperre geht vor" {
            let withAccount = { ingView with Accounts = [ importAccount ] }
            for name, view, status, text in
                [ "nur ein Importkonto", withAccount, IngReady, "Eingerichtet"
                  "nur ein Depot", { ingView with Depots = [ chosenDepot ] }, IngReady, "Eingerichtet"
                  "Importkonto und Depot", { withAccount with Depots = [ chosenDepot ] }, IngReady, "Eingerichtet"
                  "ohne Auswahl", ingView, IngNothingChosen, "Nichts gewählt"
                  "ohne PIN", { withAccount with HasPin = false }, IngNotSetUp, "Nicht eingerichtet"
                  "ohne Kennung", { withAccount with HasUser = false }, IngNotSetUp, "Nicht eingerichtet"
                  "ohne alles", { ingView with HasUser = false; HasPin = false }, IngNotSetUp, "Nicht eingerichtet"
                  "gesperrt", { withAccount with LoginBlock = Some refused }, IngBlocked, "Gesperrt"
                  "gesperrt ohne Auswahl", { ingView with LoginBlock = Some refused }, IngBlocked, "Gesperrt" ] do
                Expect.equal (ingStatus view) status name
                Expect.equal (ingStatusText status) text $"{name}: Wort im Kopf"
        }

        testList "Zugangsdaten speichern" [
            test "Gelungen: das Formular schließt, „✓ Zugangsdaten gespeichert“ über den Knöpfen, Passwort-Feld geleert" {
                let editing = loadedWith { ingView with HasUser = false; HasPin = false } |> runAll [ StartEditing IngSection; UpdateIngUserIdInput "1234567890"; UpdateIngPinInput "geheim1" ]
                let saving, cmd = run SaveIngCredentials editing
                Expect.equal saving.IngCall (Some IngSavingCredentials) "der Aufruf läuft"
                Expect.isNonEmpty cmd "Speichern ruft den Server"
                let saved, reload = run (IngCredentialsSaved ({ UserId = "1234567890"; Pin = "geheim1" }, Ok ())) saving
                Expect.isNone saved.EditingSection "das Formular ist zu"
                Expect.equal saved.Feedback (Some (IngLine, SettingsNote.Done "Zugangsdaten gespeichert")) "Zeile über den Knöpfen"
                Expect.equal saved.IngPinInput "" "das Passwort steht nach dem Speichern nirgends mehr im Modell"
                Expect.equal saved.IngUserIdInput "" "die Kennung auch nicht"
                Expect.isTrue ((ingOf saved).HasUser && (ingOf saved).HasPin) "Benutzername und Passwort gesetzt"
                Expect.equal (ingStatus (ingOf saved)) IngNothingChosen "noch kein Konto oder Depot gewählt"
                Expect.isNonEmpty reload "die ING-Einstellungen werden neu gelesen (Sperre)"
                Expect.isNone saved.IngCall "kein Aufruf mehr"
            }

            test "Eine neue PIN hebt die Sperre auf; ohne PIN bleibt sie bis zum neuen Lesen" {
                let blocked = loadedWith { ingView with LoginBlock = Some wrongPassword }
                let withPin = blocked |> runAll [ StartEditing IngSection; UpdateIngPinInput "neu-geheim"; SaveIngCredentials; IngCredentialsSaved ({ UserId = ""; Pin = "neu-geheim" }, Ok ()) ]
                Expect.isNone (ingOf withPin).LoginBlock "neue PIN: keine Sperre"
                let withoutPin = blocked |> runAll [ StartEditing IngSection; UpdateIngUserIdInput "1234567890"; SaveIngCredentials; IngCredentialsSaved ({ UserId = "1234567890"; Pin = "" }, Ok ()) ]
                Expect.equal (ingOf withoutPin).LoginBlock (Some wrongPassword) "ohne PIN entscheidet der Server"
                let reloaded = withoutPin |> runAll [ BankViewsReloaded (withoutPin.BankViewsRead, Ok (settingsWith ingView)) ]
                Expect.isNone (ingOf reloaded).LoginBlock "das neue Lesen bringt den Stand des Servers"
                Expect.equal reloaded.Feedback withoutPin.Feedback "das Lesen ist keine Aktion, die Zeile bleibt"
            }

            // Kriterium 3: GIVEN der Server meldet „PIN zu kurz“ WHEN gespeichert THEN rot am Feld Passwort.
            test "PIN zu kurz: rot am Feld Passwort, kein Toast, das Formular bleibt offen" {
                let editing = loadedWith ingView |> runAll [ StartEditing IngSection; UpdateIngPinInput "abc"; SaveIngCredentials ]
                let rejected, _ =
                    run (IngCredentialsSaved ({ UserId = ""; Pin = "abc" }, Error (SaveFailure.Refused (SettingsError.IngSettingsInvalid [ "Das Passwort hat mindestens 5 Zeichen." ])))) editing
                Expect.equal (ingFaultsAt IngPinField rejected) [ "Das Passwort hat mindestens 5 Zeichen." ] "am Feld Passwort"
                Expect.isEmpty (ingFaultsAt IngUserIdField rejected) "nicht am Benutzernamen"
                Expect.isNone rejected.Feedback "keine weitere Rückmeldung"
                Expect.equal rejected.EditingSection (Some IngSection) "das Formular bleibt offen"
                Expect.isNone rejected.IngCall "der Aufruf ist zu Ende"
            }

            test "Der Platz folgt den Sätzen der echten Validierung (Benutzerkennung, PIN zu kurz, PIN zu lang)" {
                let placesOf credentials =
                    match Server.Validation.validateIngCredentials credentials with
                    | Error messages -> messages |> List.map SettingsState.ingCredentialFaultPlace
                    | Ok _ -> failtest "abgelehnt erwartet"
                Expect.equal (placesOf { UserId = " "; Pin = "abc" }) [ IngUserIdField; IngPinField ] "fehlende Kennung, kurze PIN"
                Expect.equal (placesOf { UserId = "123"; Pin = String('x', 65) }) [ IngPinField ] "lange PIN"
                Expect.equal (SettingsState.ingCredentialFaultPlace "Das Passwort hat mindestens 5 Zeichen.") IngPinField "rein"
                Expect.equal (SettingsState.ingCredentialFaultPlace "Etwas anderes.") IngCredentialsForm "ohne Feld über dem Knopf"
            }

            test "Schlüssel fehlt: der Satz des Servers allein über „Zugangsdaten speichern“, ohne „Verschlüsselung gescheitert“" {
                let text = Server.Ing.IngSettings.encryptionKeyMissingText
                let rejected = loadedWith ingView |> runAll [ StartEditing IngSection; SaveIngCredentials; IngCredentialsSaved (noInput, Error (SaveFailure.Refused (SettingsError.EncryptionFailed text))) ]
                Expect.equal (ingFaultsAt IngCredentialsForm rejected) [ text ] "ohne Vorsatz"
            }

            test "Datenbankfehler: der Satz allein über „Zugangsdaten speichern“, ohne Vorsatz" {
                let rejected =
                    loadedWith ingView
                    |> runAll [ StartEditing IngSection; SaveIngCredentials
                                IngCredentialsSaved (noInput, Error (SaveFailure.Refused (SettingsError.DatabaseError ("save", "Die Datenbank ist gesperrt.")))) ]
                Expect.equal (ingFaultsAt IngCredentialsForm rejected) [ "Die Datenbank ist gesperrt." ] "ohne Vorsatz"
            }

            test "Die nächste Aktion nimmt die Fehler am Feld weg" {
                let rejected =
                    loadedWith ingView
                    |> runAll [ StartEditing IngSection; SaveIngCredentials
                                IngCredentialsSaved (noInput, Error (SaveFailure.Refused (SettingsError.IngSettingsInvalid [ ingUserIdMissingText ]))) ]
                Expect.isNonEmpty rejected.IngFaults "vorher da"
                let typed = rejected |> runAll [ UpdateIngUserIdInput "1" ]
                Expect.isEmpty typed.IngFaults "Tippen ist die nächste Aktion"
            }

            test "Abbrechen verwirft Kennung und Passwort" {
                let cancelled = loadedWith ingView |> runAll [ StartEditing IngSection; UpdateIngUserIdInput "1"; UpdateIngPinInput "geheim1"; CancelEditing ]
                Expect.equal (cancelled.IngUserIdInput, cancelled.IngPinInput) ("", "") "nichts bleibt im Modell"
            }
        ]

        testList "Verbindungstest" [
            test "Gelungen: Konten mit Umsatzabruf zur Wahl, die ersten zwei mit Häkchen und heutigem Stichtag" {
                let tested, _ = loadedWith ingView |> runAll [ TestIngConnection ] |> run (IngConnectionTested (today, Ok connected))
                let drafts = tested.IngPick |> Option.defaultValue []
                Expect.equal (drafts |> List.map (fun d -> d.Iban)) [ ibanGiro; ibanExtra ] "das Depot ohne HKCAZ fehlt"
                Expect.isTrue (drafts |> List.forall (fun d -> d.Chosen && d.StartDate = Some today && d.YnabAccountId = "")) "vorbelegt"
                Expect.equal (ingVerifiedText drafts.Length 0) "Verbunden. Die ING liefert 2 Konten mit Umsätzen." "Satz der Skizze"
                // Die Konten laden schon seit dem Lesen der Einstellungen (Karte „Konten“, ynab-sync-km6rx).
                Expect.equal tested.IngYnabAccounts Loading "die Konten mit Saldo laden"
                Expect.isNone tested.IngCall "kein Aufruf mehr"
            }

            test "Gespeicherte Konten kommen mit Ziel und Stichtag, ein neues ohne Häkchen" {
                let saved : IngImportAccount =
                    { Iban = "DE00000000000000004711"; Label = "Girokonto"; Kind = IngGiro; YnabAccountId = YnabAccountId ynabA; StartDate = DateTime(2026, 11, 1) }
                let drafts = ingDraftsOf today [ saved ] bankAccounts
                Expect.equal (drafts |> List.map (fun d -> d.Chosen, d.YnabAccountId, d.StartDate))
                    [ true, string ynabA, Some (DateTime(2026, 11, 1)); false, "", Some today ] "IBAN mit Leerraum gleich"
            }

            test "Erfolg hebt eine Sperre der anderen Ablehnung auf" {
                let tested = loadedWith { ingView with LoginBlock = Some refused } |> runAll [ TestIngConnection; IngConnectionTested (today, Ok connected) ]
                Expect.isNone (ingOf tested).LoginBlock "keine Sperre mehr"
            }

            test "Abgelehnt: die Sperre ist ein Zustand der Karte, keine Meldung" {
                let tested = loadedWith ingView |> runAll [ TestIngConnection; IngConnectionTested (today, Error (SettingsError.IngLoginRejected wrongPassword)) ]
                Expect.equal (ingOf tested).LoginBlock (Some wrongPassword) "gelber Hinweis"
                Expect.equal (ingStatus (ingOf tested)) IngBlocked "Kopf „Gesperrt“"
                Expect.isNone tested.Feedback "kein roter Text daneben"
                Expect.isNone tested.IngPick "keine Kontenliste"
                Expect.isFalse (testOffered (ingOf tested).LoginBlock) "bei Passwort falsch nur „Bearbeiten“"
                Expect.isTrue (testOffered (Some refused)) "bei der anderen Ablehnung auch „Verbindung testen“"
            }

            test "Gescheitert: rot im Block der Karte" {
                let tested = loadedWith ingView |> runAll [ TestIngConnection; IngConnectionTested (today, Error (SettingsError.IngConnectionFailed "Die ING ist gerade nicht erreichbar. Später noch einmal versuchen.")) ]
                Expect.equal tested.Feedback (Some (IngTestBlock, SettingsNote.Failed "Die ING ist gerade nicht erreichbar. Später noch einmal versuchen.")) "im Block"
            }

            test "Ohne Kennung und PIN ist „Verbindung testen“ gesperrt und ruft nichts" {
                let model = loadedWith { ingView with HasPin = false }
                Expect.isTrue (ingTestLocked model) "gesperrt"
                let after, cmd = run TestIngConnection model
                Expect.isEmpty cmd "kein Aufruf"
                Expect.isNone after.IngCall "nichts läuft"
            }

            test "Ein unlesbarer Sperr-Wert bekommt einen Satz ohne Code und Datum" {
                let unreadable = Server.Ing.FintsSettings.unreadableLoginBlock
                Expect.isTrue (isUnreadableBlock unreadable) "erkannt"
                Expect.isFalse ((ingBlockText unreadable).Contains "9942") "kein erfundener Code"
                Expect.equal (ingBlockText wrongPassword) (ingLoginRejectedText wrongPassword) "sonst der Satz des Servers"
            }
        ]

        testList "Konten speichern" [
            test "Gelungen: Liste zu, „✓ 2 Konten gespeichert“, die Konten stehen im Lesen mit Art aus der Bezeichnung" {
                let saving, cmd = run SaveIngAccounts (picked ())
                Expect.isNonEmpty cmd "Speichern ruft den Server"
                let sent = ingChoicesOf (saving.IngPick |> Option.defaultValue [])
                Expect.equal (sent |> List.map (fun c -> c.Iban, c.YnabAccountId, c.StartDate))
                    [ ibanGiro, string ynabA, Some today; ibanExtra, string ynabB, Some today ] "beide Konten"
                let saved, _ = run (IngAccountsSaved (saving.IngPick.Value, [], accountsOnly sent, Ok ())) saving
                Expect.isNone saved.IngPick "Liste zu"
                Expect.equal saved.Feedback (Some (IngLine, SettingsNote.Done "2 Konten gespeichert")) "Zeile über den Knöpfen"
                Expect.equal ((ingOf saved).Accounts |> List.map (fun a -> a.Label, a.Kind, a.Iban))
                    [ "Girokonto", IngGiro, "DE00000000000000004711"; "Extra-Konto", IngExtra, ibanExtra ] "gespeichert"
            }

            // banking-import-ckk0h
            test "Der Kopf wechselt nach „Konten speichern“ ohne Neuladen: mit Konto oder Depot „Eingerichtet“, ohne Auswahl wieder „Nichts gewählt“" {
                let saveChosen (ing: IngSettingsView) (accounts: string list) (depots: string list) =
                    let answer : IngConnectionTest =
                        { connected with OfferedDepots = [ { Key = "5678"; Product = "Direkt-Depot"; LedgerAccountName = Some "Depot Kinder" } ] }
                    let opened =
                        loadedWith ing
                        |> runAll [ TestIngConnection; IngConnectionTested (today, Ok answer)
                                    SetIngAccountYnab (ibanGiro, string ynabA); SetIngAccountYnab (ibanExtra, string ynabB) ]
                    let accountToggles = opened.IngPick.Value |> List.filter (fun d -> d.Chosen <> List.contains d.Iban accounts) |> List.map (fun d -> ToggleIngAccount d.Iban)
                    let depotToggles = opened.IngDepotPick |> List.filter (fun d -> d.Chosen <> List.contains d.Key depots) |> List.map (fun d -> ToggleIngDepot d.Key)
                    let saving = opened |> runAll (accountToggles @ depotToggles @ [ SaveIngAccounts ])
                    Expect.equal saving.IngCall (Some IngSavingAccounts) "der Aufruf läuft"
                    let selection = ingSelectionOf saving.IngPick.Value saving.IngDepotPick
                    let saved = saving |> runAll [ IngAccountsSaved (saving.IngPick.Value, saving.IngDepotPick, selection, Ok ()) ]
                    ingStatus (ingOf saving), ingStatus (ingOf saved)
                let allChosen = { ingView with Accounts = [ importAccount ]; Depots = [ chosenDepot ] }
                Expect.equal (saveChosen ingView [ ibanGiro ] []) (IngNothingChosen, IngReady) "ein Konto gewählt"
                Expect.equal (saveChosen ingView [] [ "5678" ]) (IngNothingChosen, IngReady) "ein Depot gewählt"
                Expect.equal (saveChosen allChosen [] [ "5678" ]) (IngReady, IngReady) "das Konto abgewählt, das Depot bleibt"
                Expect.equal (saveChosen allChosen [] []) (IngReady, IngNothingChosen) "alles abgewählt"
            }

            // Bug (Review zu banking-import-n4z2a): die gespeicherten Konten kamen aus `model.IngPick`. War die Liste beim
            // Eintreffen der Antwort schon zu (Abbrechen während des Speicherns, „Bearbeiten“ einer anderen Karte), zeigte
            // die Karte nach Erfolg „Noch keine“. Die Nachricht trägt jetzt die Entwürfe vom Start des Speicherns.
            test "Abbrechen während des Speicherns: nach Erfolg stehen die gesendeten Konten im Lesen" {
                let start = picked ()
                let drafts = start.IngPick.Value
                let sent = ingChoicesOf drafts
                let cancelled = start |> runAll [ SaveIngAccounts; CancelEditing ]
                Expect.isNone cancelled.IngPick "die Liste ist zu, bevor die Antwort kommt"
                let saved, _ = run (IngAccountsSaved (drafts, [], accountsOnly sent, Ok ())) cancelled
                Expect.equal ((ingOf saved).Accounts |> List.map (fun a -> a.Label, a.Iban))
                    [ "Girokonto", "DE00000000000000004711"; "Extra-Konto", ibanExtra ] "beide Konten"
            }

            test "Ein abgewähltes Konto geht nicht mit, Einzahl im Satz" {
                let one = picked () |> runAll [ ToggleIngAccount ibanExtra ]
                Expect.equal (ingChoicesOf one.IngPick.Value |> List.map (fun c -> c.Iban)) [ ibanGiro ] "nur das Girokonto"
                Expect.equal (ingAccountsSavedText 1 0) "1 Konto gespeichert" "Einzahl"
            }

            test "Abgelehnt: jeder Grund am Konto, das er nennt, als eigener Satz; die Liste bleibt offen" {
                let saving = picked () |> runAll [ SaveIngAccounts ]
                let sent = ingChoicesOf saving.IngPick.Value
                let error =
                    SettingsError.IngSettingsInvalid
                        [ "Konto 2: das Konto ist schon das Importkonto der Comdirect."
                          "Konto 1: der Stichtag fehlt."
                          "Höchstens 2 ING-Konten, gewählt sind 3." ]
                let rejected, _ = run (IngAccountsSaved (saving.IngPick.Value, [], accountsOnly sent, Error (SaveFailure.Refused error))) saving
                Expect.equal (ingFaultsAt (IngAccountChoice ibanExtra) rejected) [ "Das Konto ist schon das Importkonto der Comdirect." ] "am Extra-Konto"
                Expect.equal (ingFaultsAt (IngAccountChoice ibanGiro) rejected) [ "Der Stichtag fehlt." ] "am Girokonto"
                Expect.equal (ingFaultsAt IngAccountsForm rejected) [ "Höchstens 2 ING-Konten, gewählt sind 3." ] "über dem Knopf"
                Expect.isSome rejected.IngPick "die Liste bleibt offen"
            }

            test "Der Platz folgt den Sätzen der echten Validierung" {
                let known : IngBankAccount list = bankAccounts
                let choices : IngImportAccountChoice list =
                    [ { Iban = ibanGiro; YnabAccountId = string ynabA; StartDate = Some today }
                      { Iban = ibanExtra; YnabAccountId = "keine-guid"; StartDate = None } ]
                match Server.Validation.validateIngImportAccounts known None (Set.ofList [ ynabA ]) choices with
                | Error messages ->
                    let faults = SettingsState.ingAccountFaults (accountsOnly choices) (SettingsError.IngSettingsInvalid messages)
                    Expect.equal faults
                        [ IngAccountChoice ibanExtra, "Das Konto fehlt oder ist keine gültige Id."
                          IngAccountChoice ibanExtra, "Der Stichtag fehlt." ]
                        "beide Gründe am Extra-Konto, je als eigener Satz"
                | Ok _ -> failtest "abgelehnt erwartet"
            }
        ]

        // banking-import-h6qw5: Depots im selben Formular wie die Konten, ein Knopf „Konten speichern“.
        testList "Depots wählen" [
            let offers : DepotOffer list =
                [ { Key = "1234"; Product = "Direkt-Depot"; LedgerAccountName = None }
                  { Key = "5678"; Product = "Direkt-Depot"; LedgerAccountName = Some "Depot Kinder" } ]
            let withDepots : IngConnectionTest = { connected with OfferedDepots = offers }
            let opened () =
                loadedWith ingView |> runAll [ TestIngConnection; IngConnectionTested (today, Ok withDepots) ]
            let depot key (model: Model) = model.IngDepotPick |> List.find (fun d -> d.Key = key)

            test "Nach dem Verbindungstest stehen die Depots ohne Häkchen da, der Name ist mit dem Produktnamen vorbelegt" {
                let model = opened ()
                Expect.equal (model.IngDepotPick |> List.map (fun d -> d.Key, d.Chosen, d.Name)) [ "1234", false, "Direkt-Depot"; "5678", false, "Direkt-Depot" ] "vorbelegt"
                Expect.isFalse (model.IngDepotPick |> List.exists depotNameShown) "ohne Häkchen kein Feld"
                Expect.equal (ingVerifiedText 2 model.IngDepotPick.Length) "Verbunden. Die ING liefert 2 Konten mit Umsätzen und 2 Depots." "Satz mit Depots"
                Expect.equal (ingVerifiedText 2 1) "Verbunden. Die ING liefert 2 Konten mit Umsätzen und 1 Depot." "Einzahl"
                Expect.equal (ingVerifiedText 1 0) "Verbunden. Die ING liefert 1 Konto mit Umsätzen." "ohne Depot der heutige Satz"
            }

            test "Ein schon gewähltes Depot kommt mit Häkchen, damit Speichern es nicht abwählt" {
                let chosen : ChosenDepot = { DepotLabel = "Direkt-Depot"; DepotKey = "5678"; DepotAccountName = "Depot Kinder" }
                let model =
                    loadedWith { ingView with Depots = [ chosen ] }
                    |> runAll [ TestIngConnection; IngConnectionTested (today, Ok withDepots) ]
                Expect.equal (model.IngDepotPick |> List.map (fun d -> d.Key, d.Chosen)) [ "1234", false; "5678", true ] "nur das gewählte"
            }

            test "Das Häkchen setzt und nimmt die Wahl; das Feld steht nur bei einem Depot ohne Konto im Kassenbuch" {
                // Bug aus dem Review zu banking-import-nqgt0: ein Tipp während des Speicherns ging still verloren.
                let saving = { opened () with IngCall = Some IngSavingAccounts }
                Expect.equal (saving |> runAll [ ToggleIngDepot "1234" ]).IngDepotPick saving.IngDepotPick "gesperrt, solange ein Aufruf läuft"
                let model = opened () |> runAll [ ToggleIngDepot "1234"; ToggleIngDepot "5678" ]
                Expect.isTrue (depot "1234" model).Chosen "gewählt"
                Expect.isTrue (depotNameShown (depot "1234" model)) "ohne Konto: Feld"
                Expect.isTrue (depot "5678" model).Chosen "gewählt"
                Expect.isFalse (depotNameShown (depot "5678" model)) "mit Konto: kein Feld"
                let again = model |> runAll [ ToggleIngDepot "1234" ]
                Expect.isFalse (depot "1234" again).Chosen "abgewählt"
                Expect.isFalse (depotNameShown (depot "1234" again)) "abgewählt: kein Feld"
            }

            test "Speichern schickt Konten und gewählte Depots mit dem Namen aus dem Feld in einem Aufruf" {
                let model =
                    opened ()
                    |> runAll [ SetIngAccountYnab (ibanGiro, string ynabA); ToggleIngAccount ibanExtra
                                ToggleIngDepot "1234"; SetIngDepotName ("1234", "Mein Depot") ]
                let selection = ingSelectionOf model.IngPick.Value model.IngDepotPick
                Expect.equal (selection.ImportAccounts |> List.map (fun c -> c.Iban)) [ ibanGiro ] "das gewählte Konto"
                Expect.equal selection.ImportDepots [ { ChoiceKey = "1234"; ChoiceName = "Mein Depot" } ] "das gewählte Depot mit Namen"
                let saving, cmd = run SaveIngAccounts model
                Expect.equal saving.IngCall (Some IngSavingAccounts) "ein Aufruf läuft"
                Expect.isNonEmpty cmd "Speichern ruft den Server"
            }

            test "Gelungen: das gewählte Depot steht im Lesen mit dem Namen des Kontos" {
                let model = opened () |> runAll [ ToggleIngDepot "1234"; SetIngDepotName ("1234", " Mein Depot "); ToggleIngDepot "5678" ]
                let selection = ingSelectionOf model.IngPick.Value model.IngDepotPick
                let saved, _ = run (IngAccountsSaved (model.IngPick.Value, model.IngDepotPick, selection, Ok ())) model
                Expect.equal
                    (ingOf saved).Depots
                    [ { DepotLabel = "Direkt-Depot"; DepotKey = "1234"; DepotAccountName = "Mein Depot" }
                      { DepotLabel = "Direkt-Depot"; DepotKey = "5678"; DepotAccountName = "Depot Kinder" } ]
                    "beide Depots, das vorhandene mit seinem Konto"
                Expect.isEmpty saved.IngDepotPick "Liste zu"
                Expect.equal saved.Feedback (Some (IngLine, SettingsNote.Done "2 Konten und 2 Depots gespeichert")) "Rückmeldung nennt die Depots"
            }

            test "Die Rückmeldung nach dem Speichern nennt die Depots in Einzahl und Mehrzahl, ohne Depot der Satz über die Konten" {
                Expect.equal (ingAccountsSavedText 1 1) "1 Konto und 1 Depot gespeichert" "Einzahl"
                Expect.equal (ingAccountsSavedText 2 3) "2 Konten und 3 Depots gespeichert" "Mehrzahl"
                Expect.equal (ingAccountsSavedText 0 1) "Gespeichert: kein Konto und 1 Depot" "nur ein Depot"
                Expect.equal (ingAccountsSavedText 2 0) "2 Konten gespeichert" "ohne Depot"
                Expect.equal (ingAccountsSavedText 0 0) "Gespeichert: kein Konto" "nichts"
            }

            // Review zu banking-import-h6qw5: die Depots blieben im Modell, wenn die Kontenliste ohne Speichern schloss.
            test "Bearbeiten, Abbrechen und ein neuer Verbindungstest leeren die Depots mit der Kontenliste" {
                for name, msg in [ "Bearbeiten", StartEditing IngSection; "Abbrechen", CancelEditing; "Verbindung testen", TestIngConnection ] do
                    let model = opened () |> runAll [ ToggleIngDepot "1234"; msg ]
                    Expect.isNone model.IngPick $"{name}: Kontenliste zu"
                    Expect.isEmpty model.IngDepotPick $"{name}: Depots leer"
            }

            // Bug (Review zu banking-import-h6qw5): das Feld „Name im Kassenbuch“ blieb während „Konten speichern“
            // bedienbar; was dort getippt wurde, ging mit dem Schließen der Liste still verloren.
            test "Während „Konten speichern“ ist das Feld „Name im Kassenbuch“ schreibgeschützt" {
                let model = opened () |> runAll [ SetIngAccountYnab (ibanGiro, string ynabA); ToggleIngAccount ibanExtra; ToggleIngDepot "1234" ]
                let field (m: Model) = Components.Settings.View.ingDepotNameInput m (depot "1234" m) ignore
                Expect.isFalse (field model).ReadOnly "vor dem Speichern bedienbar"
                let saving, _ = run SaveIngAccounts model
                Expect.isSome saving.IngCall "der Aufruf läuft"
                Expect.isTrue (field saving).ReadOnly "während des Speicherns schreibgeschützt"
            }

            test "Abgelehnt: der Grund steht am Depot, das er nennt, als eigener Satz" {
                let model = opened () |> runAll [ ToggleIngDepot "1234"; SetIngDepotName ("1234", "") ]
                let selection = ingSelectionOf model.IngPick.Value model.IngDepotPick
                let error =
                    SettingsError.IngSettingsInvalid
                        [ "Depot …1234: Kein Name für das Depot angegeben."; "Höchstens 3 Depots, gewählt sind 4." ]
                let rejected, _ = run (IngAccountsSaved (model.IngPick.Value, model.IngDepotPick, selection, Error (SaveFailure.Refused error))) model
                Expect.equal (ingFaultsAt (IngDepotChoice "1234") rejected) [ "Kein Name für das Depot angegeben." ] "am Depot"
                Expect.equal (ingFaultsAt IngAccountsForm rejected) [ "Höchstens 3 Depots, gewählt sind 4." ] "über dem Knopf"
            }
        ]

        test "Lesen: „Girokonto …4711“ und das Ziel mit Namen, solange geladen ein Platzhalter" {
            Expect.equal (ingAccountLabel "Girokonto" ibanGiro) "Girokonto …4711" "letzte vier"
            let accounts : YnabAccount list =
                [ { Id = YnabAccountId ynabA; Name = "ING Girokonto"; Balance = { Amount = 97.84m; Currency = "EUR" }; OnBudget = true; Closed = false } ]
            Expect.equal (ingTargetName (Success accounts) (YnabAccountId ynabA)) "ING Girokonto" "Name"
            Expect.equal (ingTargetName Loading (YnabAccountId ynabA)) "…" "lädt"
        }

        // Review zu banking-import-n4z2a: nach einem Ladefehler gab es keinen Weg zurück außer einem neuen Verbindungstest
        // (ein Anmeldeversuch bei der ING).
        test "„Erneut laden“ nach einem Ladefehler lädt nur die YNAB-Konten, die Kontenliste bleibt offen" {
            let failed = loadedWith ingView |> runAll [ TestIngConnection; IngConnectionTested (today, Ok connected); IngYnabAccountsLoaded (Error "weg") ]
            Expect.equal failed.IngYnabAccounts (Failure "weg") "Ladefehler"
            let reloading, cmd = run ReloadIngYnabAccounts failed
            Expect.equal reloading.IngYnabAccounts Loading "lädt"
            Expect.isNonEmpty cmd "ein Aufruf"
            Expect.isNone reloading.IngCall "kein Verbindungstest"
            Expect.equal reloading.IngPick failed.IngPick "die Wahl bleibt"
            let loaded = reloading |> runAll [ IngYnabAccountsLoaded (Ok []) ]
            let _, none = run ReloadIngYnabAccounts loaded
            Expect.isEmpty none "geladen: kein zweiter Aufruf"
        }

        // ynab-sync-km6rx: vorher luden die Konten nur mit gespeicherten Importkonten; die Karte „Konten“ braucht sie immer.
        test "Gelesene Einstellungen laden die Konten, mit und ohne gespeicherte Importkonten" {
            let model, _ = SettingsState.init ()
            let account : IngImportAccount =
                { Iban = ibanExtra; Label = "Extra-Konto"; Kind = IngExtra; YnabAccountId = YnabAccountId ynabB; StartDate = today }
            let withAccounts, cmd = run (SettingsLoaded (Ok (settingsWith { ingView with Accounts = [ account ] }))) model
            Expect.equal withAccounts.IngYnabAccounts Loading "lädt"
            Expect.isNonEmpty cmd "Aufruf"
            let without, alsoLoading = run (SettingsLoaded (Ok (settingsWith ingView))) model
            Expect.equal without.IngYnabAccounts Loading "auch ohne Importkonten für die Karte „Konten“"
            Expect.isNonEmpty alsoLoading "Aufruf"
        }
    ]

// ============================================
// Sperren während eines Aufrufs (Doktrin Punkt 20)
// ============================================

/// Welcher Aufruf nach der Aufzählung läuft. Eigener Merker, nicht `IngCall`: der Test glaubt dem Code nicht.
type private Pending =
    | PendingSave
    | PendingTest
    | PendingAccounts

/// Was die Aufzählung über die Karte weiß.
type private Oracle = { Pending: Pending option; Editing: bool; PickOpen: bool }

/// Was „Konten speichern“ in der Aufzählung geschickt hat, fest: Entwurf und Wahl des Girokontos.
let private sentDrafts : IngAccountDraft list =
    [ { Iban = ibanGiro; ProductName = "Girokonto"; Chosen = true; YnabAccountId = string ynabA; StartDate = Some today; StartDateInvalid = false } ]

let private sentChoices : IngImportAccountChoice list =
    [ { Iban = ibanGiro; YnabAccountId = string ynabA; StartDate = Some today } ]

/// Ein Depot ohne Konto im Kassenbuch in der Antwort des Verbindungstests der Aufzählung.
let private connectedWithDepot : IngConnectionTest =
    { connected with OfferedDepots = [ { Key = "1234"; Product = "Direkt-Depot"; LedgerAccountName = None } ] }

/// Was „Konten speichern“ in der Aufzählung an Depots geschickt hat, fest: Entwurf und Wahl dieses Depots.
let private sentDepotDrafts : DepotDraft list =
    [ { Key = "1234"; Product = "Direkt-Depot"; LedgerAccountName = None; Chosen = true; Name = " Mein Depot " } ]

let private sentSelection : IngImportSelection =
    { ImportAccounts = sentChoices; ImportDepots = [ { ChoiceKey = "1234"; ChoiceName = " Mein Depot " } ] }

/// IBAN ohne Leerraum, eigene Fassung des Orakels.
let private compactIban (iban: string) = iban.Replace(" ", "").ToUpperInvariant()

/// Ein Ereignis: Name, Nachricht, ob es einen Aufruf startet, und der Stand danach.
let private events (oracle: Oracle) : (string * Msg * bool * Oracle) list =
    let idle = oracle.Pending.IsNone
    [ "Bearbeiten", StartEditing IngSection, false,
      (if idle then { oracle with Editing = true; PickOpen = false } else oracle)
      "Abbrechen", CancelEditing, false, { oracle with Editing = false; PickOpen = false }
      "Tippen", UpdateIngPinInput "geheim1", false, oracle
      "Speichern", SaveIngCredentials, idle, (if idle then { oracle with Pending = Some PendingSave } else oracle)
      "Testen", TestIngConnection, idle && not oracle.Editing,
      (if idle && not oracle.Editing then { oracle with Pending = Some PendingTest; PickOpen = false } else oracle)
      "Konten speichern", SaveIngAccounts, idle && oracle.PickOpen,
      (if idle && oracle.PickOpen then { oracle with Pending = Some PendingAccounts } else oracle)
      "Häkchen", ToggleIngAccount ibanGiro, false, oracle
      "Depot-Häkchen", ToggleIngDepot "1234", false, oracle
      "Depotname", SetIngDepotName ("1234", "Anderer Name"), false, oracle
      match oracle.Pending with
      | Some PendingSave ->
          "Gespeichert", IngCredentialsSaved ({ UserId = ""; Pin = "geheim1" }, Ok ()), false, { oracle with Pending = None; Editing = false }
          "Nicht gespeichert", IngCredentialsSaved ({ UserId = ""; Pin = "geheim1" }, Error (SaveFailure.Refused (SettingsError.IngSettingsInvalid [ "Das Passwort hat mindestens 5 Zeichen." ]))), false,
          { oracle with Pending = None }
      | Some PendingTest ->
          "Verbunden", IngConnectionTested (today, Ok connectedWithDepot), false, { oracle with Pending = None; PickOpen = true }
          "Nicht verbunden", IngConnectionTested (today, Error (SettingsError.IngConnectionFailed "weg")), false, { oracle with Pending = None }
      | Some PendingAccounts ->
          "Konten gespeichert", IngAccountsSaved (sentDrafts, sentDepotDrafts, sentSelection, Ok ()), false, { oracle with Pending = None; PickOpen = false }
          "Konten abgelehnt", IngAccountsSaved (sentDrafts, sentDepotDrafts, sentSelection, Error (SaveFailure.Refused (SettingsError.IngSettingsInvalid [ "Konto 1: der Stichtag fehlt." ]))), false,
          { oracle with Pending = None }
      | None -> () ]

let rec private walk (depth: int) (path: string list) (model: Model) (oracle: Oracle) (count: int ref) =
    if depth > 0 then
        for name, msg, starts, after in events oracle do
            let next, cmd = SettingsState.update msg model
            let trail = String.concat " → " (List.rev (name :: path))
            let isStart = match msg with SaveIngCredentials | TestIngConnection | SaveIngAccounts -> true | _ -> false
            if isStart then
                Expect.equal (not (List.isEmpty cmd)) starts $"Aufruf gestartet? {trail}"
            Expect.equal next.IngCall.IsSome after.Pending.IsSome $"läuft ein Aufruf? {trail}"
            Expect.equal (next.EditingSection = Some IngSection) after.Editing $"Formular offen? {trail}"
            Expect.equal next.IngPick.IsSome after.PickOpen $"Kontenliste offen? {trail}"
            Expect.isFalse (next.EditingSection = Some IngSection && next.IngPick.IsSome) $"nie Formular und Liste zugleich: {trail}"
            if after.Pending.IsSome then
                Expect.isTrue (ingTestLocked next) $"„Verbindung testen“ gesperrt während eines Aufrufs: {trail}"
            // Nach einem gelungenen „Konten speichern“ zeigt das Lesen genau die gesendeten Konten, auch wenn die Liste
            // inzwischen zu ist (Bug aus dem Review zu banking-import-n4z2a).
            match msg with
            | IngAccountsSaved (_, _, sent, Ok ()) ->
                let shown = (ingOf next).Accounts |> List.map (fun a -> compactIban a.Iban)
                Expect.equal shown (sent.ImportAccounts |> List.map (fun c -> compactIban c.Iban)) $"angezeigte Konten = gesendete: {trail}"
                let shownDepots = (ingOf next).Depots |> List.map (fun d -> d.DepotKey, d.DepotAccountName)
                Expect.equal shownDepots (sent.ImportDepots |> List.map (fun c -> c.ChoiceKey, c.ChoiceName.Trim())) $"angezeigte Depots = gesendete: {trail}"
            | _ -> ()
            count.Value <- count.Value + 1
            walk (depth - 1) (name :: path) next after count

[<Tests>]
let ingLockTests =
    testList "Einstellungen: Karte ING, Sperren während eines Aufrufs" [
        test "Aufzählung aller Reihenfolgen bis Tiefe 6: nie zwei Aufrufe, Formular und Liste schließen einander aus" {
            let count = ref 0
            walk 6 [] (loadedWith ingView) { Pending = None; Editing = false; PickOpen = false } count
            Expect.isGreaterThan count.Value 100000 "genug Reihenfolgen"
        }
    ]

// banking-import-gc66m (Bestandsreview G3): im Feld „Ab (Stichtag)“ stand `Invalid = false` fest, `InvalidDate` wurde
// verworfen. Ein falsch getipptes Datum blieb ohne Fehlerzustand stehen, und „Konten speichern“ speicherte still den
// alten Stichtag.
let private draftOf (iban: string) (model: Model) : IngAccountDraft =
    model.IngPick |> Option.defaultValue [] |> List.find (fun d -> d.Iban = iban)

let private invalidEntry = Client.DesignSystem.DateField.InvalidDate "31.02.2026"

[<Tests>]
let ingStartDateTests =
    testList "Einstellungen: Karte ING, ungültiger Stichtag" [
        test "Kaputt: ein ungültig getippter Stichtag an einem gewählten Konto markiert den Entwurf und sperrt „Konten speichern“" {
            let typed = picked () |> runAll [ SetIngAccountStartDate (ibanGiro, invalidEntry) ]
            let draft = draftOf ibanGiro typed
            Expect.isTrue draft.StartDateInvalid "der Entwurf ist als ungültig markiert"
            Expect.equal draft.StartDate (Some today) "der letzte gültige Stichtag bleibt im Entwurf"
            Expect.isTrue (ingAccountsSaveLocked typed.IngPick.Value) "„Konten speichern“ ist gesperrt"
            let after, cmd = run SaveIngAccounts typed
            Expect.isEmpty cmd "„Konten speichern“ ruft den Server nicht"
            Expect.isNone after.IngCall "kein Aufruf läuft"
        }

        test "Intakt: danach ein gültiges Datum, die Markierung ist weg und das Speichern schickt das neue Datum" {
            let day = DateTime(2026, 11, 1)
            let fixedUp =
                picked ()
                |> runAll [ SetIngAccountStartDate (ibanGiro, invalidEntry)
                            SetIngAccountStartDate (ibanGiro, Client.DesignSystem.DateField.ValidDate day) ]
            Expect.isFalse (draftOf ibanGiro fixedUp).StartDateInvalid "keine Markierung"
            Expect.isFalse (ingAccountsSaveLocked fixedUp.IngPick.Value) "nicht gesperrt"
            let saving, cmd = run SaveIngAccounts fixedUp
            Expect.isNonEmpty cmd "Speichern ruft den Server"
            Expect.equal saving.IngCall (Some IngSavingAccounts) "der Aufruf läuft"
            Expect.equal (ingChoicesOf saving.IngPick.Value |> List.map (fun c -> c.Iban, c.StartDate))
                [ ibanGiro, Some day; ibanExtra, Some today ] "das neue Datum geht mit"
        }

        test "Intakt: danach ein leeres Feld, die Markierung ist weg und das Speichern geht wie heute ohne Stichtag" {
            let cleared =
                picked ()
                |> runAll [ SetIngAccountStartDate (ibanGiro, invalidEntry)
                            SetIngAccountStartDate (ibanGiro, Client.DesignSystem.DateField.EmptyDate) ]
            let draft = draftOf ibanGiro cleared
            Expect.isFalse draft.StartDateInvalid "keine Markierung"
            Expect.isNone draft.StartDate "kein Stichtag"
            let saving, cmd = run SaveIngAccounts cleared
            Expect.isNonEmpty cmd "Speichern ruft den Server, der den fehlenden Stichtag ablehnt"
            Expect.equal (ingChoicesOf saving.IngPick.Value |> List.map (fun c -> c.Iban, c.StartDate))
                [ ibanGiro, None; ibanExtra, Some today ] "ohne Stichtag gesendet"
        }

        test "Ein ungültiger Stichtag an einem nicht gewählten Konto sperrt nicht" {
            let unchosen =
                picked () |> runAll [ ToggleIngAccount ibanExtra; SetIngAccountStartDate (ibanExtra, invalidEntry) ]
            Expect.isTrue (draftOf ibanExtra unchosen).StartDateInvalid "markiert"
            Expect.isFalse (ingAccountsSaveLocked unchosen.IngPick.Value) "nicht gesperrt"
            let saving, cmd = run SaveIngAccounts unchosen
            Expect.isNonEmpty cmd "Speichern ruft den Server"
            Expect.equal (ingChoicesOf saving.IngPick.Value |> List.map (fun c -> c.Iban)) [ ibanGiro ] "nur das Girokonto"
        }

        test "Die Sperrfunktion: gesperrt nur, wenn ein gewähltes Konto einen ungültigen Stichtag hat" {
            let draft chosen invalid =
                { Iban = ibanGiro; ProductName = "Girokonto"; Chosen = chosen; YnabAccountId = ""; StartDate = Some today; StartDateInvalid = invalid }
            for name, drafts, expected in
                [ "keine Konten", [], false
                  "gewählt, gültig", [ draft true false ], false
                  "gewählt, ungültig", [ draft true true ], true
                  "nicht gewählt, ungültig", [ draft false true ], false
                  "ein gewähltes ungültig neben einem gültigen", [ draft true false; { draft true true with Iban = ibanExtra } ], true
                  "nur das nicht gewählte ungültig", [ draft true false; { draft false true with Iban = ibanExtra } ], false ] do
                Expect.equal (ingAccountsSaveLocked drafts) expected name
        }

        // Verifier-Fund zu banking-import-gc66m: mit den Hilfetexten lag „Zugangsdaten speichern“ nach „Bearbeiten“ am PC
        // (1280 × 900) 22 px unter dem Rand. „Bearbeiten“ rollt die Karte jetzt ins Bild wie der Sprung aus „Zu tun“.
        test "„Bearbeiten“ der Karte ING rollt die Karte ins Bild, ein abgewiesenes „Bearbeiten“ nicht" {
            let editing = loadedWith ingView |> runAll [ StartEditing IngSection ]
            Expect.equal editing.EditingSection (Some IngSection) "Formular offen"
            Expect.isTrue editing.RevealIngCard "die Karte rollt ins Bild"
            let revealed = editing |> runAll [ IngCardRevealed ]
            Expect.isFalse revealed.RevealIngCard "einmal gerollt"
            let busy = loadedWith ingView |> runAll [ TestIngConnection; StartEditing IngSection ]
            Expect.isNone busy.EditingSection "während eines Aufrufs öffnet das Formular nicht"
            Expect.isFalse busy.RevealIngCard "und nichts rollt"
            let other = loadedWith ingView |> runAll [ StartEditing ComdirectSection ]
            Expect.isFalse other.RevealIngCard "„Bearbeiten“ einer anderen Karte rollt die Karte ING nicht"
        }

        test "Das Feld „Ab (Stichtag)“ hat je Konto eine eigene gültige Id für das Label, auch bei einer IBAN mit Leerzeichen" {
            let giro = ingStartDateFieldId ibanGiro
            let extra = ingStartDateFieldId ibanExtra
            Expect.notEqual giro extra "je Konto eine Id"
            Expect.isFalse (giro |> Seq.exists Char.IsWhiteSpace) "kein Leerraum in der Id"
            Expect.equal giro (ingStartDateFieldId (ibanGiro.Replace(" ", ""))) "dieselbe IBAN, dieselbe Id"
        }
    ]

// ============================================
// Verlorene Antworten und späte Antwort (banking-import-fw53m)
// ============================================

let private never<'T> : Async<'T> = Async.FromContinuations(fun _ -> ())

/// Ein Aufruf, dessen Antwort ausbleibt (im Browser Status 0).
let private lost (_: 'a) : Async<'b> = async { return failwith "Http error (0)" }

type private IngCalls = { mutable Tests: int; mutable Reloads: int }

/// Ports der Karte ING mit verlorenen Antworten; das Neulesen zählt und antwortet nie.
let private lostIngPorts (calls: IngCalls) : SettingsState.SettingsPorts =
    { SettingsState.livePorts with
        SaveIngCredentials = lost
        TestIngConnection = fun () -> calls.Tests <- calls.Tests + 1; lost ()
        SaveIngImportAccounts = lost
        GetSettings = fun () -> calls.Reloads <- calls.Reloads + 1; never
        GetBudgetAccounts = fun () -> never }

/// Führt die Effekte eines Cmd aus und gibt die erste Nachricht zurück, höchstens nach 5 s.
let private firstDispatched (cmd: Cmd<'msg>) : 'msg =
    let collected = new System.Collections.Concurrent.BlockingCollection<'msg>()
    cmd |> List.iter (fun effect -> effect collected.Add)
    let mutable msg = Unchecked.defaultof<'msg>
    if collected.TryTake(&msg, 5000) then msg else failtest "keine Nachricht innerhalb von 5 s"

/// Ports, deren „Konten speichern“ die gesendete Wahl festhält und nie antwortet.
let private capturingSavePorts (sent: IngImportSelection option ref) : SettingsState.SettingsPorts =
    { lostIngPorts { Tests = 0; Reloads = 0 } with
        SaveIngImportAccounts = fun selection -> sent.Value <- Some selection; never }

[<Tests>]
let ingSaveSelectionTests =
    testList "Einstellungen: Karte ING, was „Konten speichern“ schickt" [
        test "Der Aufruf trägt die Konten und die gewählten Depots mit dem Namen aus dem Feld" {
            let offers : DepotOffer list =
                [ { Key = "1234"; Product = "Direkt-Depot"; LedgerAccountName = None }
                  { Key = "5678"; Product = "Direkt-Depot"; LedgerAccountName = None } ]
            let model =
                loadedWith ingView
                |> runAll [ TestIngConnection
                            IngConnectionTested (today, Ok { connected with OfferedDepots = offers })
                            SetIngAccountYnab (ibanGiro, string ynabA); ToggleIngAccount ibanExtra
                            ToggleIngDepot "5678"; SetIngDepotName ("5678", "Depot Kinder") ]
            let sent = ref None
            let saving, _ = SettingsState.updateWith (capturingSavePorts sent) SaveIngAccounts model
            Expect.equal saving.IngCall (Some IngSavingAccounts) "der Aufruf läuft"
            let selection = Expect.wantSome sent.Value "der Port wurde gerufen"
            Expect.equal (selection.ImportAccounts |> List.map (fun c -> c.Iban)) [ ibanGiro ] "das gewählte Konto"
            Expect.equal selection.ImportDepots [ { ChoiceKey = "5678"; ChoiceName = "Depot Kinder" } ] "das gewählte Depot"
        }
    ]

[<Tests>]
let ingLostAnswerTests =
    testList "Einstellungen: Karte ING, verlorene Antworten" [
        test "fehlt die Antwort auf „Verbindung testen“, steht der Satz gelb am Testergebnis, die ING-Sicht wird neu gelesen, kein zweiter Test" {
            let calls = { Tests = 0; Reloads = 0 }
            let ports = lostIngPorts calls
            let testing, cmd = SettingsState.updateWith ports TestIngConnection (loadedWith ingView)
            let answer = firstDispatched cmd
            Expect.equal answer (IngTestAnswerLost "Die Antwort des Servers ließ sich nicht lesen. BB neu laden.") "eigene Nachricht, kein Fehler des Servers"
            Expect.equal calls.Reloads 0 "vor der Antwort kein Neulesen"
            let model, _ = SettingsState.updateWith ports answer testing
            Expect.equal model.Feedback (Some (IngTestBlock, SettingsNote.Uncertain ingTestAnswerLostText)) "gelb am Platz des Testergebnisses"
            Expect.equal calls.Reloads 1 "die ING-Sicht wird neu gelesen"
            Expect.equal calls.Tests 1 "BB testet nicht von selbst noch einmal"
            Expect.isNone model.IngCall "kein Aufruf läuft mehr"
            // Eine Sperre aus diesem Versuch steht nach dem Neulesen, der gelbe Satz bleibt.
            let reloaded, _ = SettingsState.updateWith ports (BankViewsReloaded (model.BankViewsRead, Ok (settingsWith { ingView with LoginBlock = Some wrongPassword }))) model
            Expect.equal (ingOf reloaded).LoginBlock (Some wrongPassword) "die Sperre ist sichtbar"
            Expect.equal reloaded.Feedback model.Feedback "das Lesen ist keine Aktion"
        }

        test "fehlt die Antwort auf „Zugangsdaten speichern“, steht gelb der Satz zum Speichern, Formular und Eingaben bleiben, die ING-Sicht wird neu gelesen" {
            let calls = { Tests = 0; Reloads = 0 }
            let ports = lostIngPorts calls
            let editing = loadedWith ingView |> runAll [ StartEditing IngSection; UpdateIngUserIdInput "1234567890"; UpdateIngPinInput "geheim1" ]
            let saving, cmd = SettingsState.updateWith ports SaveIngCredentials editing
            let answer = firstDispatched cmd
            Expect.equal answer (IngCredentialsSaved ({ UserId = "1234567890"; Pin = "geheim1" }, Error (SaveFailure.AnswerMissing "Die Antwort des Servers ließ sich nicht lesen. BB neu laden."))) "verlorene Antwort"
            let model, _ = SettingsState.updateWith ports answer saving
            Expect.equal model.Feedback (Some (FormField IngSection, SettingsNote.Uncertain saveAnswerMissingText)) "gelb am Formular"
            Expect.isEmpty model.IngFaults "kein roter Fehler"
            Expect.equal model.EditingSection (Some IngSection) "das Formular bleibt offen"
            Expect.equal (model.IngUserIdInput, model.IngPinInput) ("1234567890", "geheim1") "die Eingaben bleiben"
            Expect.isNone model.IngCall "kein Aufruf läuft mehr"
            Expect.equal calls.Reloads 1 "die ING-Sicht wird neu gelesen"
        }

        // Bug (Review zu banking-import-ckk0h): die Karte las nicht nach und sagte weiter „Nichts gewählt“, obwohl gespeichert war.
        test "fehlt die Antwort auf „Konten speichern“, steht gelb der Satz zum Speichern, die Liste bleibt, der Kopf zeigt nach dem Neulesen den Stand des Servers" {
            let calls = { Tests = 0; Reloads = 0 }
            let ports = lostIngPorts calls
            let start = picked ()
            let saving, cmd = SettingsState.updateWith ports SaveIngAccounts start
            let answer = firstDispatched cmd
            match answer with
            | IngAccountsSaved (_, _, _, Error (SaveFailure.AnswerMissing _)) -> ()
            | other -> failtest $"verlorene Antwort erwartet: %A{other}"
            let model, _ = SettingsState.updateWith ports answer saving
            Expect.equal model.Feedback (Some (FormField IngSection, SettingsNote.Uncertain saveAnswerMissingText)) "gelb an der Liste"
            Expect.isEmpty model.IngFaults "kein roter Fehler"
            Expect.equal model.IngPick start.IngPick "die Liste mit der Wahl bleibt"
            Expect.isNone model.IngCall "kein Aufruf läuft mehr"
            Expect.equal calls.Reloads 1 "die ING-Sicht wird neu gelesen"
            let stored = { ingView with Accounts = [ importAccount ] }
            let reloaded, _ = SettingsState.updateWith ports (BankViewsReloaded (model.BankViewsRead, Ok (settingsWith stored))) model
            Expect.equal (ingStatus (ingOf model), ingStatus (ingOf reloaded)) (IngNothingChosen, IngReady) "der Kopf vor und nach dem Lesen"
            Expect.equal (reloaded.IngPick, reloaded.Feedback) (model.IngPick, model.Feedback) "Wahl und Satz bleiben"
        }

        test "lehnt der Server ab, bleibt es rot wie bisher (Zugangsdaten und Konten)" {
            let rejected =
                loadedWith ingView
                |> runAll [ StartEditing IngSection; SaveIngCredentials
                            IngCredentialsSaved (noInput, Error (SaveFailure.Refused (SettingsError.DatabaseError ("save", "Die Datenbank ist gesperrt.")))) ]
            Expect.equal (ingFaultsAt IngCredentialsForm rejected) [ "Die Datenbank ist gesperrt." ] "rot über dem Knopf"
            Expect.isNone rejected.Feedback "kein gelber Satz"
            let saving = picked () |> runAll [ SaveIngAccounts ]
            let sent = ingChoicesOf saving.IngPick.Value
            let refused, _ =
                run (IngAccountsSaved (saving.IngPick.Value, [], accountsOnly sent, Error (SaveFailure.Refused (SettingsError.IngSettingsInvalid [ "Höchstens 2 ING-Konten, gewählt sind 3." ])))) saving
            Expect.equal (ingFaultsAt IngAccountsForm refused) [ "Höchstens 2 ING-Konten, gewählt sind 3." ] "rot über dem Knopf"
            Expect.isNone refused.Feedback "kein gelber Satz"
        }
    ]

/// Was nach dem Senden in welches Feld getippt wird.
type private TypedAfter = { UserId: string option; Pin: string option }

[<Tests>]
let ingLateAnswerTests =
    testList "Einstellungen: Karte ING, späte Antwort auf „Zugangsdaten speichern“" [
        // Aufzählung durch das echte `update` (Doktrin Punkt 20): gesendet wird mit oder ohne PIN, während des Speicherns
        // wird in kein, ein oder beide Felder getippt, dann kommt `Ok`. Getipptes bleibt samt offenem Formular, ein
        // unverändertes Feld wird geleert, und nur eine gesendete PIN hebt die Sperre auf.
        test "Getipptes nach dem Senden bleibt im offenen Formular, ein unverändertes Feld wird geleert, nur die gesendete PIN hebt die Sperre auf" {
            let count = ref 0
            for sentPin in [ ""; "geheim1" ] do
                for typed in
                    [ { UserId = None; Pin = None }
                      { UserId = Some "9876543210"; Pin = None }
                      { UserId = None; Pin = Some "neu-geheim" }
                      { UserId = Some "9876543210"; Pin = Some "neu-geheim" } ] do
                    let pinSent = sentPin <> ""
                    let label = $"PIN gesendet: %b{pinSent}, getippt: %A{typed}"
                    let editing =
                        loadedWith { ingView with LoginBlock = Some wrongPassword }
                        |> runAll [ StartEditing IngSection; UpdateIngUserIdInput "1234567890"; UpdateIngPinInput sentPin ]
                    let saving, _ = run SaveIngCredentials editing
                    let sent : IngCredentials = { UserId = "1234567890"; Pin = sentPin }
                    let typing =
                        saving
                        |> runAll [ yield! typed.UserId |> Option.map UpdateIngUserIdInput |> Option.toList
                                    yield! typed.Pin |> Option.map UpdateIngPinInput |> Option.toList ]
                    let saved, _ = run (IngCredentialsSaved (sent, Ok ())) typing
                    Expect.equal saved.IngUserIdInput (typed.UserId |> Option.defaultValue "") $"Kennung: {label}"
                    Expect.equal saved.IngPinInput (typed.Pin |> Option.defaultValue "") $"PIN: {label}"
                    let expectedBlock = if pinSent then None else Some wrongPassword
                    Expect.equal (ingOf saved).LoginBlock expectedBlock $"Sperre: {label}"
                    // Bug (banking-import-fw53m, Review): das Formular schloss auch mit Getipptem. Der Text lag dann
                    // unsichtbar im Feld, das nächste „Bearbeiten“ zeigte ihn und „Zugangsdaten speichern“ schickte ihn
                    // ungefragt mit. Mit Getipptem bleibt das Formular offen, sonst schließt es.
                    let typedAnything = typed.UserId.IsSome || typed.Pin.IsSome
                    let expectedSection = if typedAnything then Some IngSection else None
                    Expect.equal saved.EditingSection expectedSection $"Formular: {label}"
                    count.Value <- count.Value + 1
            Expect.equal count.Value 8 "alle Fälle"
        }
    ]
