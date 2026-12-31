module Tests.SettingsFeedbackTests

// banking-import-vwhfm (Regel R3, ADR 0098): die Seite Einstellungen meldet jedes Ergebnis am Ort, auf allen
// Breiten, ohne Toast. Je Zeile der Tabelle aus der Task der neue Platz und Text, dazu die „nächste Aktion“, die
// die Rückmeldung wegnimmt, und das Leuchten.

open System
open Expecto
open Shared.Domain
open Types
open Components.Settings.Types

module SettingsState = Components.Settings.State

let private loadedView : AppSettingsView =
    { Comdirect = Some { HasClientId = true; HasClientSecret = true; HasUsername = true; HasPassword = true; AccountId = Some "konto" }
      DefaultAccountId = None; QuickAddAccountId = None
      Sync = { DaysToFetch = 14; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 120 }; Ing = None; Consors = None }

let private loaded () : Model =
    let model, _ = SettingsState.init ()
    let next, _ = SettingsState.update (SettingsLoaded (Ok loadedView)) model
    next

let private run (msg: Msg) (model: Model) =
    SettingsState.update msg model

let private accountId = YnabAccountId (Guid.Parse "00000000-0000-0000-0003-000000000001")

/// Der Ort und der Text der einen Rückmeldung.
let private expectFeedback (model: Model) (place: FeedbackPlace) (note: SettingsNote) =
    Expect.equal model.Feedback (Some (place, note)) $"Rückmeldung an {place}"

[<Tests>]
let settingsFeedbackTests =
    testList "Einstellungen: Rückmeldung am Ort statt Toast" [

        test "Einstellungen nicht geladen: kein Toast, die Seite zeigt die Karte mit dem Grund" {
            let model, _ = SettingsState.init ()
            let failed, _ = run (SettingsLoaded (Error "weg")) model
            Expect.equal failed.Settings (Failure "weg") "die Karte auf der Seite liest den Grund"
            Expect.isNone failed.Feedback "keine Meldung"
        }

        // Speichern über ein Formular: der Abschnitt schließt, der Kopf zeigt „✓ Gespeichert“, die Zeile leuchtet.
        for label, section, answer in
            [ "Zugangsdaten", ComdirectSection, ComdirectCredentialsSaved ({ ClientId = ""; ClientSecret = ""; Username = ""; Password = ""; AccountId = Some "konto" }, Ok ())
              "Sync-Zeitraum", SyncSection, SyncSettingsSaved (loadedView.Sync, Ok ()) ] do
            test $"{label} gespeichert: der Abschnitt schließt, im Kopf „✓ Gespeichert“, die Zeile leuchtet" {
                let editing = { loaded () with EditingSection = Some section }
                let saved, cmd = run answer editing
                Expect.isNone saved.EditingSection "Abschnitt geschlossen"
                expectFeedback saved (CardHead section) (SettingsNote.Done "Gespeichert")
                Expect.equal saved.Flash (Some (SectionRow section)) "die geänderte Zeile leuchtet"
                // Die Zugangsdaten der Comdirect lesen daneben sofort den Bankstatus (banking-import-fw53m).
                Tests.CmdTiming.expectAfterIgnoring ((=) LoadBankStatus) SettingsState.flashDurationMs (FlashEnded (SectionRow section)) cmd
            }

        // Fehler beim Speichern über ein Formular: rot am Feld, Abschnitt und Eingaben bleiben.
        for label, section, answer, text in
            [ "Zugangsdaten", ComdirectSection,
              ComdirectCredentialsSaved ({ ClientId = ""; ClientSecret = ""; Username = ""; Password = ""; AccountId = Some "konto" }, Error (SaveFailure.Refused (SettingsError.ComdirectCredentialsInvalid ("general", "PIN ist erforderlich")))),
              "Nicht gespeichert: Comdirect-Zugangsdaten ungültig: PIN ist erforderlich"
              "Sync-Zeitraum", SyncSection,
              SyncSettingsSaved (loadedView.Sync, Error (SaveFailure.Refused (SettingsError.DatabaseError ("validation", "Tage muss zwischen 7 und 90 liegen")))),
              "Nicht gespeichert: Tage muss zwischen 7 und 90 liegen" ] do
            test $"{label} nicht gespeichert: rot am Feld, der Abschnitt bleibt offen, die Eingaben bleiben" {
                let editing =
                    { loaded () with
                        EditingSection = Some section
                        ComdirectClientIdInput = "id-entwurf"
                        SyncDaysInput = 45 }
                let failed, _ = run answer editing
                expectFeedback failed (FormField section) (SettingsNote.Failed text)
                Expect.equal failed.EditingSection (Some section) "Abschnitt offen"
                Expect.equal
                    (failed.ComdirectClientIdInput, failed.SyncDaysInput)
                    ("id-entwurf", 45)
                    "Eingaben bleiben"
                Expect.isNone failed.Flash "nichts leuchtet"
            }

        // Felder, die beim Ändern speichern: „✓ Gespeichert“ oder rot darunter, das Feld zeigt den gespeicherten Stand.
        for label, field, ok, rejected, stored in
            [ "Standard-Konto", DefaultAccountField,
              DefaultAccountSet (accountId, Ok ()),
              DefaultAccountSet (accountId, Error (YnabError.NetworkError "weg")),
              { loadedView with DefaultAccountId = Some accountId }
              "Quick-Add-Konto", QuickAddAccountField,
              QuickAddAccountSet (accountId, Ok ()),
              QuickAddAccountSet (accountId, Error (YnabError.NetworkError "weg")),
              { loadedView with QuickAddAccountId = Some accountId } ] do
            test $"{label}: gespeichert steht darunter „✓ Gespeichert“, abgelehnt rot der Grund und der alte Wert" {
                let saved, _ = run ok (loaded ())
                expectFeedback saved (Field field) (SettingsNote.Done "Gespeichert")
                Expect.equal saved.Settings (Success stored) "der neue Wert gilt, die übrigen bleiben"
                let failed, _ = run rejected (loaded ())
                expectFeedback failed (Field field) (SettingsNote.Failed "Nicht gespeichert: weg")
                Expect.equal failed.Settings (loaded ()).Settings "das Feld zeigt wieder den gespeicherten Wert"
            }

        test "Automatisch abrufen: der Schalter bestätigt unter sich selbst" {
            let off, _ = run (SetAutoFetchEnabled false) (loaded ())
            let saved, _ = run (AutoFetchSaved (autoFetchSettingsToSave off, Ok ())) off
            expectFeedback saved (Field (AutoFetchField AutoFetchSwitch)) (SettingsNote.Done "Gespeichert")
        }

        // Comdirect: das Gelingen zeigt die Plakette, die Zeile leuchtet, sobald der neue Stand gelesen ist.
        for label, msg in
            [ "Bankverbindung aktiv", ComdirectAuthStarted (Ok BankConnectionActive)
              "Ich habe bestätigt", ComdirectTanConfirmed (Ok ())
              "Bank getrennt", BankDisconnectFinished (Ok ()) ] do
            test $"{label}: kein Text, die Zeile Bankverbindung leuchtet mit dem neuen Stand" {
                let answered, _ = run msg (loaded ())
                Expect.isNone answered.Feedback "kein Text"
                Expect.isNone answered.Flash "der Stand ist noch nicht gelesen"
                let reading = beginBankStatusRead answered
                let read, cmd = run (BankStatusLoaded (reading.BankStatusReadVersion, Ok BankConnected)) reading
                Expect.equal read.Flash (Some BankRow) "die Zeile leuchtet"
                Expect.isFalse read.BankFlashPending "nur einmal"
                Tests.CmdTiming.expectAfter SettingsState.flashDurationMs (FlashEnded BankRow) cmd
                let again, _ = run (BankStatusLoaded (reading.BankStatusReadVersion, Ok BankConnected)) { read with Flash = None }
                Expect.isNone again.Flash "ein späteres Lesen leuchtet nicht"
            }

        test "Push-TAN gestartet: kein Toast, der gelbe Hinweis im Abschnitt steht über `isTanPending`" {
            let started, _ = run (ComdirectAuthStarted (Ok (TanChallengeStarted "c"))) (loaded ())
            Expect.isTrue (isTanPending started) "der Hinweis mit „Ich habe bestätigt“"
            Expect.isNone started.Feedback "kein Text"
        }

        for label, msg, text in
            [ "Verbindungstest", ComdirectAuthStarted (Error (SettingsError.ComdirectConnectionTestFailed "Bank antwortet nicht")),
              "Verbindungstest gescheitert: Bank antwortet nicht"
              "TAN", ComdirectTanConfirmed (Error (SettingsError.ComdirectCredentialsInvalid ("tan", "TAN abgelaufen"))),
              "Comdirect-Zugangsdaten ungültig: TAN abgelaufen" ] do
            test $"{label} gescheitert: rot im Block Bankverbindung, auch im Lesen-Modus" {
                let failed, _ = run msg (loaded ())
                Expect.isNone failed.EditingSection "Lesen-Modus"
                expectFeedback failed BankBlock (SettingsNote.Failed text)
            }

        test "Trennen gescheitert: kein Toast, der Grund steht schon im Block" {
            let failed, _ =
                run (BankDisconnectFinished (Error (SyncError.DatabaseError ("disconnect_bank", "Wert liegt noch")))) (loaded ())
            Expect.equal failed.BankDisconnect (DisconnectReady (Some (DisconnectFailure.Refused "Wert liegt noch"))) "im Block"
            Expect.isNone failed.Feedback "keine zweite Meldung"
        }

        test "ein überholtes Ende des Leuchtens ändert nichts" {
            let flashing = { loaded () with Flash = Some BankRow }
            let kept, _ = run (FlashEnded (SectionRow SyncSection)) flashing
            Expect.equal kept.Flash (Some BankRow) "das andere leuchtet weiter"
            let ended, _ = run (FlashEnded BankRow) flashing
            Expect.isNone ended.Flash "abgenommen"
        }
    ]

// R3: die Rückmeldung bleibt bis zur nächsten Aktion. Über das echte `update`, je Nachricht, mit der Liste
// der Aktionen als Orakel. Nachrichten, deren Cmd `Client.Api` direkt berührt, prüft `isNextAction` allein.
[<Tests>]
let settingsNextActionTests =
    let standing = { loaded () with Feedback = Some (CardHead ComdirectSection, SettingsNote.Done "Gespeichert") }
    testList "Einstellungen: die nächste Aktion nimmt die Rückmeldung weg" [
        for label, msg in
            [ "Tippen in der Client-ID", UpdateComdirectClientIdInput "a"
              "Schieben der Tage", UpdateSyncDaysInput 20
              "Bearbeiten", StartEditing SyncSection
              "Abbrechen", CancelEditing
              "Schalter", SetAutoFetchEnabled false
              "Intervall", SetAutoFetchInterval 240
              "Speichern der Tage", SaveSyncSettings
              "Bank trennen", RequestBankDisconnect
              // Die Rückfrage hat keinen Rückfall mehr (Review-Fund zu banking-import-kqj13): sie schließt nur der Nutzer.
              "Abbrechen der Rückfrage", AbortBankDisconnect
              // Sonst stünde unter dem TAN-Feld noch der Fehler des Verbindungstests davor (banking-import-nqgt0).
              "Consors: Tippen in der Kennung", UpdateConsorsUserIdInput "1"
              "Consors: Tippen im Passwort", UpdateConsorsPinInput "1"
              "Consors: Tippen der TAN", UpdateConsorsTanInput "1"
              "Consors: Zugangsdaten speichern", SaveConsorsCredentials
              "Consors: Verbindung testen", TestConsorsConnection
              "Consors: Mit TAN anmelden", ConnectConsorsWithTan
              "Consors: Häkchen", ToggleConsorsDepot "4321"
              "Consors: Name im Kassenbuch", SetConsorsDepotName ("4321", "Depot")
              "Consors: Depot speichern", SaveConsorsDepot
              "ING: Tippen in der Kennung", UpdateIngUserIdInput "1"
              "ING: Tippen im Passwort", UpdateIngPinInput "1"
              "ING: Zugangsdaten speichern", SaveIngCredentials
              "ING: Verbindung testen", TestIngConnection
              "ING: Häkchen am Konto", ToggleIngAccount "DE00"
              "ING: Häkchen am Depot", ToggleIngDepot "1234"
              "ING: Name im Kassenbuch", SetIngDepotName ("1234", "Depot")
              "ING: Konten speichern", SaveIngAccounts ] do
            test $"{label} ist eine Aktion" {
                Expect.isTrue (isNextAction msg) "Aktion"
                let next, _ = run msg standing
                Expect.isNone next.Feedback "weg"
            }

        for label, msg in
            [ "Ende des Leuchtens", FlashEnded BankRow
              "Stand der Bank gelesen", BankStatusLoaded (standing.BankStatusReadVersion, Ok BankConnected) ] do
            test $"{label} ist keine Aktion" {
                Expect.isFalse (isNextAction msg) "keine Aktion"
                let next, _ = run msg standing
                Expect.equal next.Feedback standing.Feedback "bleibt"
            }

        // Diese Nachrichten rufen `Client.Api` direkt; unter .NET geht nur die reine Funktion.
        test "Aktualisieren, Speichern, Testen und Auswählen sind Aktionen, Laden im Hintergrund nicht" {
            for msg in
                [ LoadSettings; SaveComdirectCredentials
                  SetDefaultAccount accountId; SetQuickAddAccount accountId
                  TestComdirectConnection; ConfirmComdirectTan; ConfirmBankDisconnect ] do
                Expect.isTrue (isNextAction msg) $"%A{msg}"
            for msg in [ LoadBankStatus ] do
                Expect.isFalse (isNextAction msg) $"%A{msg}"
        }
    ]

// §8: kein englisches Wort mehr in einem Fehler, den die Seite zeigt.
[<Tests>]
let settingsErrorTextTests =
    testList "Einstellungen: Fehlertexte deutsch" [
        test "jeder Fall von SettingsError ist ein deutscher Satz ohne technischen Vorsatz" {
            let cases =
                [ SettingsError.ComdirectCredentialsInvalid ("general", "x"), "Comdirect-Zugangsdaten ungültig: x"
                  SettingsError.ComdirectConnectionTestFailed "x", "Verbindungstest gescheitert: x"
                  SettingsError.EncryptionFailed "x", "Verschlüsselung gescheitert: x"
                  SettingsError.DatabaseError ("validation", "x"), "x"
                  SettingsError.DatabaseError ("save_sync_settings", "x"), "Datenbankfehler beim Speichern: x"
                  SettingsError.NotConfigured "Comdirect-Zugangsdaten", "Comdirect-Zugangsdaten nicht gespeichert" ]
            for error, text in cases do
                Expect.equal (SettingsState.settingsErrorToString error) text $"%A{error}"
        }
    ]
