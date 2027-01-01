module Tests.SettingsComdirectLockTests

// banking-import-bf3v9 (Bestandsreview G1): die Aufrufe der Karte Comdirect waren an keinen Laufzustand gebunden.
// „Verbindung testen“ ging bei offener TAN und während des Tests ein zweites Mal raus und entwertete die erste Push-TAN
// (ADR 0071), „Ich habe bestätigt“ und „Zugangsdaten speichern“ gingen bei einem Doppeltipp doppelt raus, eine verlorene
// Antwort von `confirmComdirectTan` hieß „Comdirect-Zugangsdaten ungültig“, und die Konto-Id kam beim Eintreffen der
// Antwort aus dem Feld statt aus dem Gesendeten.
//
// Review-Fund zu banking-import-bf3v9: „Zugangsdaten speichern“ und „Verbindung testen“ sperrten sich nicht
// gegenseitig. Während des Speicherns forderte ein Test eine Push-TAN mit den alten Zugangsdaten an, das Speichern
// trennte danach die Verbindung; umgekehrt ließ sich speichern, während Test oder TAN liefen oder eine TAN offen war.
// Und die View sperrte den Test beim Trennen der Bank, das `update` nicht; eine gelungene TAN-Bestätigung während des
// Trennens gab die Sperre frei.
//
// Review-Fund zu banking-import-kqj13: bei offener Rückfrage „Bank trennen?“ blieb „Verbindung testen“ bedienbar, ein
// Test startete neben der Rückfrage, und „Trennen“ trennte dann während des Anmeldeaufrufs. Die Rückfrage (öffnen,
// abbrechen, bestätigen) gehört deshalb zur Aufzählung: solange sie offen ist, warten Test, TAN und Speichern
// (Styleguide §5 `confirmDanger`), und Rückfrage wie „Trennen“ werden abgewiesen, solange ein Anmeldeaufruf läuft.
//
// Die Aufzählung geht jede Reihenfolge von Test, TAN, Speichern, Änderung der Konto-Id und allen Antworten (gelungen,
// abgelehnt, verloren) durch das echte `update` (Doktrin Punkt 20, Vorbild `moveWays`), einmal ab einer freien Karte
// und einmal ab einem laufenden Trennen der Bank. Das Orakel führt die offenen Aufrufe, die offene TAN und die
// eingegebene Konto-Id selbst, es glaubt nicht dem Modell.

open Expecto
open Shared.Domain
open Types
open Components.Settings.Types

module SettingsState = Components.Settings.State

let private never<'T> : Async<'T> = Async.FromContinuations(fun _ -> ())

type private Calls =
    { mutable Tests: int
      mutable Confirms: int
      mutable Saves: int
      mutable Disconnects: int
      /// Was „Zugangsdaten speichern“ zuletzt an den Server gab.
      mutable LastSaved: ComdirectSettings option }

let private newCalls () = { Tests = 0; Confirms = 0; Saves = 0; Disconnects = 0; LastSaved = None }

/// Ports, die zählen und sich das Gesendete merken. Die Asyncs enden nie: die Antworten schickt der Test selbst.
let private portsWith (calls: Calls) : SettingsState.SettingsPorts =
    { TestComdirectConnection = fun () -> calls.Tests <- calls.Tests + 1; never
      ConfirmComdirectTan = fun () -> calls.Confirms <- calls.Confirms + 1; never
      SaveComdirectCredentials = fun sent -> calls.Saves <- calls.Saves + 1; calls.LastSaved <- Some sent; never
      SaveSyncSettings = fun _ -> failtest "kein Speichern der Sync-Einstellungen"
      DisconnectBank = fun () -> calls.Disconnects <- calls.Disconnects + 1; never
      GetSettings = fun () -> failtest "kein Neulesen"
      // Gelesene Einstellungen laden die Konten der Karte „Konten“ (ynab-sync-km6rx); die Antwort bleibt aus.
      GetBudgetAccounts = fun () -> never
      SaveIngCredentials = fun _ -> failtest "keine ING-Zugangsdaten"
      TestIngConnection = fun () -> failtest "kein ING-Test"
      SaveIngImportAccounts = fun _ -> failtest "keine ING-Konten"
      SaveConsorsCredentials = fun _ -> failtest "keine Consors-Zugangsdaten"
      TestConsorsConnection = fun () -> failtest "kein Consors-Test"
      ConnectConsorsWithTan = fun _ -> failtest "keine TAN für Consors"
      SaveConsorsDepot = fun _ -> failtest "kein Consors-Depot"
      FocusConsorsTan = ignore
      Persons = Components.Settings.Persons.livePorts
      ExpectedIncomes = Components.Settings.ExpectedIncomes.livePorts
      Users = Components.Settings.Users.livePorts
      Notifications = Components.Settings.Notifications.livePorts }

/// Ein Aufruf, dessen Antwort ausbleibt (im Browser Status 0).
let private lost (_: 'a) : Async<'b> = async { return failwith "Http error (0)" }

/// Die Ports mit verlorenen Antworten.
let private lostPorts : SettingsState.SettingsPorts =
    { TestComdirectConnection = lost
      ConfirmComdirectTan = lost
      SaveComdirectCredentials = lost
      SaveSyncSettings = lost
      DisconnectBank = lost
      GetSettings = lost
      GetBudgetAccounts = lost
      SaveIngCredentials = lost
      TestIngConnection = lost
      SaveIngImportAccounts = lost
      SaveConsorsCredentials = lost
      TestConsorsConnection = lost
      ConnectConsorsWithTan = lost
      SaveConsorsDepot = lost
      FocusConsorsTan = ignore
      Persons = Components.Settings.Persons.livePorts
      ExpectedIncomes = Components.Settings.ExpectedIncomes.livePorts
      Users = Components.Settings.Users.livePorts
      Notifications = Components.Settings.Notifications.livePorts }

let private view : AppSettingsView =
    { Comdirect = Some { HasClientId = true; HasClientSecret = true; HasUsername = true; HasPassword = true; AccountId = Some "konto-a" }
      DefaultAccountId = None
      QuickAddAccountId = None
      Sync = { DaysToFetch = 14; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 120 }
      Ing = None
      Consors = None }

let private loaded () : Model =
    let model, _ = SettingsState.init ()
    let next, _ = SettingsState.update (SettingsLoaded (Ok view)) model
    next

/// Führt die Effekte eines Cmd aus und gibt die erste Nachricht zurück, höchstens nach 5 s.
let private firstDispatched (cmd: Elmish.Cmd<'msg>) : 'msg =
    let collected = new System.Collections.Concurrent.BlockingCollection<'msg>()
    cmd |> List.iter (fun effect -> effect collected.Add)
    let mutable msg = Unchecked.defaultof<'msg>
    if collected.TryTake(&msg, 5000) then msg else failtest "keine Nachricht innerhalb von 5 s"

/// Die Nachrichten, die ein Cmd sofort abschickt (`Cmd.ofMsg`).
let private dispatchedBy (cmd: Elmish.Cmd<'msg>) : 'msg list =
    let got = ResizeArray()
    cmd |> List.iter (fun effect -> effect got.Add)
    List.ofSeq got

/// Ports, deren Speichern der Sync-Einstellungen nie antwortet.
let private portsWithSync () : SettingsState.SettingsPorts =
    { portsWith (newCalls ()) with SaveSyncSettings = fun _ -> never }

/// Was die Aufzählung über die Karte weiß. Alles außer `Model` führt das Orakel selbst.
type private Walk = {
    Model: Model
    PendingTest: bool
    PendingConfirm: bool
    /// Das Trennen der Bank läuft.
    Disconnecting: bool
    /// Die Rückfrage „Bank trennen?“ ist offen.
    Asking: bool
    /// Die Konto-Id, die ein laufendes Speichern gesendet hat.
    PendingSave: string option
    /// Die Konto-Id im Formular.
    AccountInput: string
    /// Der Server hat dem Client eine offene TAN gemeldet (Test mit `TanChallengeStarted`), bis die Bestätigung endet.
    TanOpen: bool
    /// Die Konto-Id, die der Server zuletzt gespeichert hat.
    SavedAccount: string option
    Tests: int
    Confirms: int
    Saves: int
    Edits: int
    Asks: int
    Cuts: int
}

let private fail (path: string list) (text: string) =
    failtest $"""{text}: {String.concat " > " (List.rev path)}"""

let private failure = SettingsError.ComdirectConnectionTestFailed "Bank antwortet nicht"

/// Was das Formular mit dieser Konto-Id sendet: die übrigen Felder sind leer, gesetzte Zugangsdaten bleiben so auf dem
/// Server.
let private sentWith (account: string) : ComdirectSettings =
    { ClientId = ""; ClientSecret = ""; Username = ""; Password = ""; AccountId = Some account }

/// Alle Ereignisse in diesem Zustand: Name, Nachricht, Stand des Orakels danach ohne Aufrufe, und welche Aufrufe
/// erwartet werden (Test, TAN, Speichern).
let private events (walk: Walk) : (string * Msg * (Walk -> Walk)) list =
    [ if walk.Tests < 2 then
          "Verbindung testen", TestComdirectConnection, (fun w -> { w with Tests = w.Tests + 1 })
      if walk.Confirms < 2 then
          "Ich habe bestätigt", ConfirmComdirectTan, (fun w -> { w with Confirms = w.Confirms + 1 })
      if walk.Saves < 2 then
          "Zugangsdaten speichern", SaveComdirectCredentials, (fun w -> { w with Saves = w.Saves + 1 })
      if walk.Asks < 2 && not walk.Asking then
          // Offen nur, wenn weder das Trennen noch ein Anmeldeaufruf läuft.
          "Rückfrage öffnen",
          RequestBankDisconnect,
          (fun w -> { w with Asks = w.Asks + 1; Asking = not (w.Disconnecting || w.PendingTest || w.PendingConfirm) })
      if walk.Asking then
          "Rückfrage abbrechen", AbortBankDisconnect, (fun w -> { w with Asking = false })
      if walk.Asking && walk.Cuts < 1 then
          // Ob „Trennen“ angenommen wird, entscheidet `apply` am Aufruf.
          "Trennen", ConfirmBankDisconnect, (fun w -> { w with Cuts = w.Cuts + 1 })
      if walk.Edits < 1 then
          "Konto-ID b", UpdateComdirectAccountIdInput "konto-b", (fun w -> { w with Edits = w.Edits + 1; AccountInput = "konto-b" })
      if walk.Disconnecting then
          "Trennen: gelungen", BankDisconnectFinished (Ok ()), (fun w -> { w with Disconnecting = false; TanOpen = false })
          "Trennen: gescheitert",
          BankDisconnectFinished (Error (SyncError.DatabaseError ("disconnect_bank", "nicht gelöscht"))),
          (fun w -> { w with Disconnecting = false })
      if walk.PendingTest then
          "Test: verbunden", ComdirectAuthStarted (Ok BankConnectionActive), (fun w -> { w with PendingTest = false; TanOpen = false })
          "Test: TAN", ComdirectAuthStarted (Ok (TanChallengeStarted "c")), (fun w -> { w with PendingTest = false; TanOpen = true })
          "Test: Fehler", ComdirectAuthStarted (Error failure), (fun w -> { w with PendingTest = false; TanOpen = false })
      if walk.PendingConfirm then
          "TAN: gelungen", ComdirectTanConfirmed (Ok ()), (fun w -> { w with PendingConfirm = false; TanOpen = false })
          "TAN: abgelehnt",
          ComdirectTanConfirmed (Error (SettingsError.ComdirectCredentialsInvalid ("tan", "abgelaufen"))),
          (fun w -> { w with PendingConfirm = false; TanOpen = false })
          "TAN: verloren", ComdirectTanAnswerLost "Http error (0)", (fun w -> { w with PendingConfirm = false; TanOpen = false })
      match walk.PendingSave with
      | Some account ->
          let sent = sentWith account
          "Gespeichert", ComdirectCredentialsSaved (sent, Ok ()), (fun w -> { w with PendingSave = None; SavedAccount = Some account })
          "Abgelehnt",
          ComdirectCredentialsSaved (sent, Error (SaveFailure.Refused (SettingsError.ComdirectCredentialsInvalid ("general", "PIN fehlt")))),
          (fun w -> { w with PendingSave = None })
          "Antwort fehlt",
          ComdirectCredentialsSaved (sent, Error (SaveFailure.AnswerMissing "Http error (0)")),
          (fun w -> { w with PendingSave = None })
      | None -> () ]

/// Prüft die Sperren gegen das Orakel.
let private check (path: string list) (walk: Walk) =
    let model = walk.Model
    let authRunning = walk.PendingTest || walk.PendingConfirm
    if comdirectTestLocked model <> (walk.Disconnecting || authRunning || walk.TanOpen || walk.PendingSave.IsSome || walk.Asking) then
        fail path "Sperre „Verbindung testen“"
    if comdirectTanConfirmLocked model <> (walk.Disconnecting || authRunning || walk.Asking) then fail path "Sperre „Ich habe bestätigt“"
    if comdirectCredentialsSaveLocked model <> (walk.PendingSave.IsSome || authRunning || walk.TanOpen || walk.Asking) then
        fail path "Sperre „Zugangsdaten speichern“"
    if bankDisconnectLocked model <> (walk.Disconnecting || authRunning) then fail path "Sperre „Bank trennen“"
    if model.ConfirmingBankDisconnect <> walk.Asking then fail path "Rückfrage offen"
    let shownAccount =
        match model.Settings with
        | Success settings -> settings.Comdirect |> Option.bind (fun c -> c.AccountId)
        | _ -> None
    if shownAccount <> walk.SavedAccount then fail path $"gespeicherte Konto-Id %A{shownAccount}"

/// Schickt eine Nachricht durch das echte `update` und gleicht die Aufrufe mit dem Orakel ab.
let private apply (calls: Calls) (path: string list) (msg: Msg) (walk: Walk) : Walk =
    let tests, confirms, saves, disconnects = calls.Tests, calls.Confirms, calls.Saves, calls.Disconnects
    let model, _ = SettingsState.updateWith (portsWith calls) msg walk.Model
    let walk' =
        if calls.Tests > tests then
            if walk.PendingTest then fail path "zweiter Verbindungstest, während der erste läuft"
            if walk.PendingConfirm then fail path "Verbindungstest, während die TAN bestätigt wird"
            if walk.TanOpen then fail path "Verbindungstest bei offener TAN"
            if walk.PendingSave.IsSome then fail path "Verbindungstest, während die Zugangsdaten speichern"
            if walk.Disconnecting then fail path "Verbindungstest, während die Bank getrennt wird"
            if walk.Asking then fail path "Verbindungstest bei offener Rückfrage „Bank trennen?“"
            { walk with PendingTest = true }
        elif msg = TestComdirectConnection
             && not (walk.PendingTest || walk.PendingConfirm || walk.TanOpen || walk.PendingSave.IsSome || walk.Disconnecting || walk.Asking) then
            fail path "Verbindungstest abgewiesen, obwohl frei"
        else walk
    let walk' =
        if calls.Confirms > confirms then
            if walk.PendingConfirm then fail path "zweite TAN-Bestätigung, während die erste läuft"
            if walk.PendingTest then fail path "TAN-Bestätigung, während der Verbindungstest läuft"
            if walk.Disconnecting then fail path "TAN-Bestätigung, während die Bank getrennt wird"
            if walk.Asking then fail path "TAN-Bestätigung bei offener Rückfrage „Bank trennen?“"
            { walk' with PendingConfirm = true }
        elif msg = ConfirmComdirectTan && not (walk.PendingTest || walk.PendingConfirm || walk.Disconnecting || walk.Asking) then
            fail path "TAN-Bestätigung abgewiesen, obwohl frei"
        else walk'
    let walk' =
        if calls.Saves > saves then
            if walk.PendingSave.IsSome then fail path "zweites Speichern, während das erste läuft"
            if walk.PendingTest then fail path "Speichern, während der Verbindungstest läuft"
            if walk.PendingConfirm then fail path "Speichern, während die TAN bestätigt wird"
            if walk.TanOpen then fail path "Speichern bei offener TAN"
            if walk.Asking then fail path "Speichern bei offener Rückfrage „Bank trennen?“"
            if calls.LastSaved <> Some (sentWith walk.AccountInput) then fail path $"gesendet %A{calls.LastSaved}"
            { walk' with PendingSave = Some walk.AccountInput }
        elif msg = SaveComdirectCredentials
             && not (walk.PendingSave.IsSome || walk.PendingTest || walk.PendingConfirm || walk.TanOpen || walk.Asking) then
            fail path "Speichern abgewiesen, obwohl frei"
        else walk'
    let walk' =
        if calls.Disconnects > disconnects then
            if walk.Disconnecting then fail path "zweites Trennen, während das erste läuft"
            if walk.PendingTest then fail path "Trennen, während der Verbindungstest läuft"
            if walk.PendingConfirm then fail path "Trennen, während die TAN bestätigt wird"
            { walk' with Disconnecting = true; Asking = false }
        elif msg = ConfirmBankDisconnect && not (walk.Disconnecting || walk.PendingTest || walk.PendingConfirm) then
            fail path "Trennen abgewiesen, obwohl frei"
        else walk'
    { walk' with Model = model }

[<Tests>]
let comdirectLockWalkTests =
    testList "Einstellungen: Karte Comdirect in jeder Reihenfolge" [
        test "höchstens ein Aufruf je Aktion, Test und Speichern schließen sich aus, kein Test bei offener TAN, offener Rückfrage oder beim Trennen, kein Trennen während eines Anmeldeaufrufs, die Konto-Id aus dem Gesendeten" {
            let calls = newCalls ()
            let seen = System.Collections.Generic.HashSet<Walk>(HashIdentity.Structural)
            let mutable ends = 0
            let rec visit (path: string list) (walk: Walk) =
                if seen.Add walk then
                    check path walk
                    match events walk with
                    | [] -> ends <- ends + 1
                    | steps ->
                        for name, msg, mark in steps do
                            let path' = name :: path
                            visit path' (apply calls path' msg (mark walk))
            let start =
                { Model = loaded ()
                  PendingTest = false
                  PendingConfirm = false
                  Disconnecting = false
                  PendingSave = None
                  AccountInput = "konto-a"
                  TanOpen = false
                  SavedAccount = Some "konto-a"
                  Tests = 0
                  Confirms = 0
                  Saves = 0
                  Edits = 0
                  Asking = false
                  Asks = 0
                  Cuts = 0 }
            visit [] start
            visit [ "Trennen läuft" ] { start with Model = { start.Model with BankDisconnect = DisconnectRunning }; Disconnecting = true }
            // Eine Rückfrage, die schon offen war, als ein Anmeldeaufruf begann (so nur ohne die Sperren erreichbar):
            // „Trennen“ wird abgewiesen, solange der Aufruf läuft.
            visit
                [ "Rückfrage offen, Test läuft" ]
                { start with
                    Model = { start.Model with ConfirmingBankDisconnect = true; ComdirectConnectionValid = Loading }
                    Asking = true
                    PendingTest = true
                    Tests = 1 }
            Expect.isGreaterThan seen.Count 1000 "die Aufzählung erreicht genug Zustände"
            Expect.isGreaterThan ends 0 "die Aufzählung erreicht Enden"
        }
    ]

[<Tests>]
let comdirectAnswerTests =
    testList "Einstellungen: fehlende Antworten der Karten Comdirect und Sync-Einstellungen" [

        // Früher „Comdirect-Zugangsdaten ungültig: Http error (0)“, obwohl die TAN gelungen sein kann.
        test "fehlt die Antwort auf „Ich habe bestätigt“, sagt die Karte, dass die TAN gelungen sein kann, und liest den Stand neu" {
            let waiting, _ = SettingsState.update (ComdirectAuthStarted (Ok (TanChallengeStarted "c"))) (loaded ())
            let confirming, cmd = SettingsState.updateWith lostPorts ConfirmComdirectTan waiting
            let answer = firstDispatched cmd
            Expect.equal answer (ComdirectTanAnswerLost "Die Antwort des Servers ließ sich nicht lesen. BB neu laden.") "verlorene Antwort"
            let model, next = SettingsState.update answer confirming
            Expect.equal model.Feedback (Some (BankBlock, SettingsNote.Uncertain tanAnswerLostText)) "eigener Satz gelb im Block Bankverbindung"
            Expect.isFalse (comdirectTestLocked model) "Verbindung testen wieder frei"
            Expect.contains (dispatchedBy next) LoadBankStatus "der Stand wird neu gelesen"
        }

        test "fehlt die Antwort auf „Zugangsdaten speichern“, sagt das Formular, dass gespeichert sein kann, und behält die Eingaben" {
            let editing = { loaded () with EditingSection = Some ComdirectSection; ComdirectAccountIdInput = "konto-b" }
            let saving, cmd = SettingsState.updateWith lostPorts SaveComdirectCredentials editing
            let answer = firstDispatched cmd
            Expect.equal answer (ComdirectCredentialsSaved (sentWith "konto-b", Error (SaveFailure.AnswerMissing "Die Antwort des Servers ließ sich nicht lesen. BB neu laden."))) "verlorene Antwort"
            let model, next = SettingsState.update answer saving
            Expect.equal model.Feedback (Some (FormField ComdirectSection, SettingsNote.Uncertain saveAnswerMissingText)) "eigener Satz gelb, kein Datenbankfehler"
            Expect.isFalse (comdirectCredentialsSaveLocked model) "wieder frei"
            Expect.equal model.EditingSection (Some ComdirectSection) "das Formular bleibt offen"
            Expect.equal model.ComdirectAccountIdInput "konto-b" "die Eingabe bleibt"
            // Review zu banking-import-fw53m: das Speichern kann angekommen sein und die Verbindung getrennt haben, die
            // Plakette zeigte aber weiter den alten Stand. Gelesen wird nur der Bankstatus, die Eingaben bleiben.
            Expect.equal (dispatchedBy next) [ LoadBankStatus ] "nur der Bankstatus wird gelesen"
            let reading = beginBankStatusRead model
            Expect.equal (reading.EditingSection, reading.ComdirectAccountIdInput) (Some ComdirectSection, "konto-b") "das Lesen lässt das Formular stehen"
        }

        test "lehnt der Server „Zugangsdaten speichern“ ab, liest die Karte den Bankstatus nicht" {
            let editing = { loaded () with EditingSection = Some ComdirectSection; ComdirectAccountIdInput = "konto-b" }
            let refused = SaveFailure.Refused (SettingsError.DatabaseError ("save", "weg"))
            let _, next = SettingsState.update (ComdirectCredentialsSaved (sentWith "konto-b", Error refused)) editing
            Expect.isEmpty (dispatchedBy next) "nichts gespeichert, nichts getrennt"
        }

        test "fehlt die Antwort auf „Einstellungen speichern“, sagt das Formular, dass gespeichert sein kann, und behält die Eingabe" {
            let editing = { loaded () with EditingSection = Some SyncSection; SyncDaysInput = 30 }
            let saving, cmd = SettingsState.updateWith lostPorts SaveSyncSettings editing
            let answer = firstDispatched cmd
            Expect.equal answer (SyncSettingsSaved ({ view.Sync with DaysToFetch = 30 }, Error (SaveFailure.AnswerMissing "Die Antwort des Servers ließ sich nicht lesen. BB neu laden."))) "verlorene Antwort"
            let model, next = SettingsState.update answer saving
            Expect.equal model.Feedback (Some (FormField SyncSection, SettingsNote.Uncertain saveAnswerMissingText)) "eigener Satz gelb, kein Datenbankfehler"
            Expect.isFalse (syncSaveLocked model) "wieder frei"
            Expect.equal model.SyncDaysInput 30 "die Eingabe bleibt"
            Expect.isEmpty (dispatchedBy next) "kein Neulesen, es verwürfe die Eingabe"
        }

        // Review-Fund zu banking-import-bf3v9: der Satz hieß „Stand prüfen oder wiederholen“, aber es gab keinen Weg, den
        // Stand zu prüfen, und der Schalter sprang auf den alten geladenen Stand, der auf dem Server womöglich nicht mehr galt.
        test "fehlt die Antwort auf „Automatisch abrufen“, steht der Satz am Schalter, BB liest neu und der Schalter zeigt den Stand des Servers" {
            let editing = { loaded () with EditingSection = Some SyncSection; SyncDaysInput = 30 }
            let saving, cmd = SettingsState.updateWith lostPorts (SetAutoFetchEnabled false) editing
            let answer = firstDispatched cmd
            let model, next = SettingsState.update answer saving
            Expect.equal (uncertainAt (Field (AutoFetchField AutoFetchSwitch)) model) (Some autoFetchAnswerMissingText) "eigener Satz gelb, kein Datenbankfehler"
            Expect.isNone (autoFetchErrorAt AutoFetchSwitch model) "kein roter Fehler"
            Expect.isFalse (autoFetchSwitchLocked model) "wieder frei"
            Expect.equal (dispatchedBy next) [ RereadSettings ] "die Einstellungen werden neu gelesen"
            // `RereadSettings` selbst berührt `Client.Api` (Doktrin Punkt 1); den Satz nimmt `updateWith` nur bei einer
            // Aktion des Nutzers weg. Bis zur Antwort steht die Seite auf „Einstellungen werden geladen…“.
            Expect.isFalse (isNextAction RereadSettings) "das Neulesen nimmt den Satz nicht weg"
            let reading = { model with Settings = Loading }
            // Der Server hat gespeichert: der Schalter steht danach auf Aus, die Tage im offenen Formular bleiben.
            let server = { view with Sync = { view.Sync with AutoFetchEnabled = false } }
            let reread, _ = SettingsState.update (SettingsLoaded (Ok server)) reading
            Expect.isFalse reread.AutoFetchEnabledInput "der Schalter zeigt den Stand des Servers"
            Expect.equal reread.SyncDaysInput 30 "die Eingabe im offenen Formular bleibt"
            Expect.equal (uncertainAt (Field (AutoFetchField AutoFetchSwitch)) reread) (Some autoFetchAnswerMissingText) "der Satz bleibt stehen"
        }

        test "lehnt der Server „Automatisch abrufen“ ab, liest BB nicht neu" {
            let saving, _ = SettingsState.updateWith (portsWithSync ()) (SetAutoFetchEnabled false) (loaded ())
            let sent = { view.Sync with AutoFetchEnabled = false }
            let refused = SaveFailure.Refused (SettingsError.DatabaseError ("save", "weg"))
            let model, next = SettingsState.update (AutoFetchSaved (sent, Error refused)) saving
            Expect.isEmpty (dispatchedBy next) "kein Neulesen"
            Expect.equal model.Feedback (Some (Field (AutoFetchField AutoFetchSwitch), SettingsNote.Failed "Datenbankfehler beim Speichern: weg")) "rot am Schalter"
        }

        // Styleguide §2 (Roman, 2026-12-03, banking-import-gjm4f): lehnt der Server ab, ist es ein Fehler (rot); fehlt seine
        // Antwort, ist der Ausgang unsicher (gelb). Je Karte durch das echte `update`.
        for name, place, answered in
            [ "Zugangsdaten speichern", FormField ComdirectSection,
              (fun failure -> ComdirectCredentialsSaved (sentWith "konto-b", Error failure))
              "Einstellungen speichern", FormField SyncSection,
              (fun failure -> SyncSettingsSaved (view.Sync, Error failure))
              "Automatisch abrufen", Field (AutoFetchField AutoFetchSwitch),
              (fun failure -> AutoFetchSaved ({ view.Sync with AutoFetchEnabled = false }, Error failure)) ] do
            test $"„{name}“: eine Ablehnung steht rot, eine fehlende Antwort gelb" {
                let refused, _ = SettingsState.update (answered (SaveFailure.Refused (SettingsError.DatabaseError ("save", "weg")))) (loaded ())
                let lost, _ = SettingsState.update (answered (SaveFailure.AnswerMissing "Http error (0)")) (loaded ())
                match feedbackAt place refused, feedbackAt place lost with
                | Some (SettingsNote.Failed _), Some (SettingsNote.Uncertain _) -> ()
                | other -> failtestf "rot und gelb erwartet: %A" other
            }

        test "„Ich habe bestätigt“: eine Ablehnung steht rot, eine fehlende Antwort gelb" {
            let refused, _ = SettingsState.update (ComdirectTanConfirmed (Error (SettingsError.DatabaseError ("tan", "abgelehnt")))) (loaded ())
            let lost, _ = SettingsState.update (ComdirectTanAnswerLost "Http error (0)") (loaded ())
            match feedbackAt BankBlock refused, feedbackAt BankBlock lost with
            | Some (SettingsNote.Failed _), Some (SettingsNote.Uncertain _) -> ()
            | other -> failtestf "rot und gelb erwartet: %A" other
        }

        test "„Bank trennen“: ein Fehler des Servers steht rot, eine fehlende Antwort gelb" {
            let lostCmd = SettingsState.disconnectBankCmd (fun () -> async { return failwith "Http error (0)" })
            let lost, _ = SettingsState.update (firstDispatched lostCmd) { loaded () with BankDisconnect = DisconnectRunning }
            let refused, _ =
                SettingsState.update
                    (BankDisconnectFinished (Error (SyncError.DatabaseError ("disconnect_bank", "Wert liegt noch"))))
                    { loaded () with BankDisconnect = DisconnectRunning }
            Expect.equal (bankDisconnectNote lost) (Some (SettingsNote.Uncertain bankDisconnectAnswerMissingText)) "gelb"
            Expect.equal (bankDisconnectNote refused) (Some (SettingsNote.Failed "Wert liegt noch")) "rot"
            Expect.equal (bankDisconnectNote (loaded ())) None "ohne Trennen nichts"
        }

        // banking-import-fw53m: nach „Zugangsdaten speichern“ trennt der Server die Verbindung, die Karte zeigte aber
        // weiter „Verbunden“, bis die Seite wieder in den Vordergrund kam.
        test "Kaputt: nach gelungenem „Zugangsdaten speichern“ liest die Karte den Bankstatus und zeigt „Nicht verbunden“" {
            let calls = newCalls ()
            let connected = { loaded () with BankStatus = Success BankConnected; EditingSection = Some ComdirectSection }
            let saving, _ = SettingsState.updateWith (portsWith calls) SaveComdirectCredentials connected
            Expect.equal calls.Saves 1 "gespeichert wird einmal"
            let saved, next = SettingsState.updateWith (portsWith calls) (ComdirectCredentialsSaved (calls.LastSaved.Value, Ok ())) saving
            Expect.contains (dispatchedBy next) LoadBankStatus "der Bankstatus wird gelesen"
            // `LoadBankStatus` selbst liest über `Client.Api` (Doktrin Punkt 1); sein reiner Teil ist `beginBankStatusRead`.
            let reading = beginBankStatusRead saved
            let shown, _ =
                SettingsState.updateWith (portsWith calls) (BankStatusLoaded (reading.BankStatusReadVersion, Ok BankDisconnected)) reading
            Expect.equal shown.BankStatus (Success BankDisconnected) "die Plakette zeigt den Stand nach dem Trennen"
        }

        test "fehlt die Antwort auf „Verbindung testen“, steht der Satz gelb im Block Bankverbindung und der Bankstatus wird gelesen" {
            let testing, cmd = SettingsState.updateWith lostPorts TestComdirectConnection (loaded ())
            let answer = firstDispatched cmd
            Expect.equal answer (ComdirectTestAnswerLost "Die Antwort des Servers ließ sich nicht lesen. BB neu laden.") "eigene Nachricht, kein Fehler des Servers"
            let model, next = SettingsState.updateWith lostPorts answer testing
            Expect.equal model.Feedback (Some (BankBlock, SettingsNote.Uncertain comdirectTestAnswerLostText)) "gelb mit dem festen Satz"
            Expect.equal (dispatchedBy next) [ LoadBankStatus ] "der Bankstatus wird gelesen"
            Expect.isFalse (comdirectAuthCallRunning model) "kein Aufruf läuft mehr"
            let refused, _ =
                SettingsState.update (ComdirectAuthStarted (Error (SettingsError.ComdirectConnectionTestFailed "Comdirect antwortet nicht."))) testing
            Expect.equal
                refused.Feedback
                (Some (BankBlock, SettingsNote.Failed "Verbindungstest gescheitert: Comdirect antwortet nicht."))
                "eine Ablehnung des Servers bleibt rot"
        }

        test "„Ich habe bestätigt“ mit abgelehnter TAN zeigt den Satz zur TAN, nicht „Zugangsdaten ungültig“" {
            let refused, _ = SettingsState.update (ComdirectTanConfirmed (Error SettingsError.ComdirectTanRejected)) (loaded ())
            Expect.equal
                refused.Feedback
                (Some (BankBlock, SettingsNote.Failed "Die TAN wurde abgelehnt oder ist abgelaufen. Teste die Verbindung neu."))
                "rot mit dem Satz"
        }
    ]

// banking-import-gc66m (Entscheidung Roman, 2026-12-12): „Nicht verbunden“ war immer grau, auch wenn Comdirect eingerichtet
// ist und der nächste Abruf eine TAN braucht. Mit Einrichtung ist es jetzt gelb (braucht dich), ohne grau wie bisher.
[<Tests>]
let comdirectBadgeToneTests =
    testList "Einstellungen: Ton der Plakette Bankverbindung" [
        test "verbunden grün, TAN offen gelb, nicht verbunden mit Einrichtung gelb, ohne Einrichtung grau" {
            let tone = Components.BankConnectionBadge.tone
            Expect.equal (tone BankConnected true) Client.DesignSystem.Badge.Success "verbunden"
            Expect.equal (tone BankChallengePending true) Client.DesignSystem.Badge.Warning "TAN offen"
            Expect.equal (tone BankDisconnected true) Client.DesignSystem.Badge.Warning "nicht verbunden, eingerichtet"
            Expect.equal (tone BankDisconnected false) Client.DesignSystem.Badge.Neutral "nicht verbunden, nicht eingerichtet"
        }

        test "eingerichtet heißt wie beim Abruf: Zugangsdaten und Konto-Id gesetzt" {
            Expect.isTrue (comdirectSetUp (loaded ())) "die geladene Karte ist eingerichtet"
            let withComdirect (comdirect: ComdirectSettingsView option) =
                { loaded () with Settings = Success { view with Comdirect = comdirect } }
            let full = view.Comdirect.Value
            Expect.isFalse (comdirectSetUp (withComdirect (Some { full with AccountId = None }))) "ohne Konto-Id"
            Expect.isFalse (comdirectSetUp (withComdirect (Some { full with HasPassword = false }))) "ohne PIN"
            Expect.isFalse (comdirectSetUp (withComdirect None)) "ohne Zugangsdaten"
        }
    ]
