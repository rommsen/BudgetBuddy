module Tests.SettingsComdirectLockTests

// banking-import-bf3v9 (Bestandsreview G1): die Aufrufe der Karte Comdirect waren an keinen Laufzustand gebunden.
// „Verbindung testen“ ging bei offener TAN und während des Tests ein zweites Mal raus und entwertete die erste Push-TAN
// (ADR 0071), „TAN bestätigt“ und „Zugangsdaten speichern“ gingen bei einem Doppeltipp doppelt raus, eine verlorene
// Antwort von `confirmComdirectTan` hieß „Comdirect-Zugangsdaten ungültig“, und die Konto-Id kam beim Eintreffen der
// Antwort aus dem Feld statt aus dem Gesendeten.
//
// Die Aufzählung geht jede Reihenfolge von Test, TAN, Speichern, Änderung der Konto-Id und allen Antworten (gelungen,
// abgelehnt, verloren) durch das echte `update` (Doktrin Punkt 20, Vorbild `moveWays`). Das Orakel führt die offenen
// Aufrufe und die offene TAN selbst, es glaubt nicht dem Modell.

open Expecto
open Shared.Domain
open Types
open Components.Settings.Types

module SettingsState = Components.Settings.State

let private never<'T> : Async<'T> = Async.FromContinuations(fun _ -> ())

type private Calls = { mutable Tests: int; mutable Confirms: int; mutable Saves: int; mutable SyncSaves: int }

let private newCalls () = { Tests = 0; Confirms = 0; Saves = 0; SyncSaves = 0 }

/// Ports, die zählen. Die Asyncs enden nie: die Antworten schickt der Test selbst.
let private portsWith (calls: Calls) : SettingsState.SettingsPorts =
    { TestComdirectConnection = fun () -> calls.Tests <- calls.Tests + 1; never
      ConfirmComdirectTan = fun () -> calls.Confirms <- calls.Confirms + 1; never
      SaveComdirectCredentials = fun _ -> calls.Saves <- calls.Saves + 1; never
      SaveSyncSettings = fun _ -> calls.SyncSaves <- calls.SyncSaves + 1; never }

/// Ein Aufruf, dessen Antwort ausbleibt (im Browser Status 0).
let private lost (_: 'a) : Async<'b> = async { return failwith "Http error (0)" }

/// Die Ports mit verlorenen Antworten.
let private lostPorts : SettingsState.SettingsPorts =
    { TestComdirectConnection = lost
      ConfirmComdirectTan = lost
      SaveComdirectCredentials = lost
      SaveSyncSettings = lost }

let private view : AppSettingsView =
    { Comdirect = Some { HasClientId = true; HasClientSecret = true; HasUsername = true; HasPassword = true; AccountId = Some "konto-a" }
      Ynab = None
      Sync = { DaysToFetch = 14; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 120 }
      Ing = None }

let private loaded () : Model =
    let model, _ = SettingsState.init ()
    let next, _, _ = SettingsState.update (SettingsLoaded (Ok view)) model
    next

/// Führt die Effekte eines Cmd aus und gibt die erste Nachricht zurück, höchstens nach 5 s.
let private firstDispatched (cmd: Elmish.Cmd<'msg>) : 'msg =
    let collected = new System.Collections.Concurrent.BlockingCollection<'msg>()
    cmd |> List.iter (fun effect -> effect collected.Add)
    let mutable msg = Unchecked.defaultof<'msg>
    if collected.TryTake(&msg, 5000) then msg else failtest "keine Nachricht innerhalb von 5 s"

/// Was die Aufzählung über die Karte weiß. Alles außer `Model` führt das Orakel selbst.
type private Walk = {
    Model: Model
    PendingTest: bool
    PendingConfirm: bool
    /// Die gesendeten Zugangsdaten eines laufenden Speicherns.
    PendingSave: ComdirectSettings option
    /// Der Server hat dem Client eine offene TAN gemeldet (Test mit `TanChallengeStarted`), bis die Bestätigung endet.
    TanOpen: bool
    /// Die Konto-Id, die der Server zuletzt gespeichert hat.
    SavedAccount: string option
    Tests: int
    Confirms: int
    Saves: int
    Edits: int
}

let private fail (path: string list) (text: string) =
    failtest $"""{text}: {String.concat " > " (List.rev path)}"""

let private failure = SettingsError.ComdirectConnectionTestFailed "Bank antwortet nicht"

/// Alle Ereignisse in diesem Zustand: Name, Nachricht, Stand des Orakels danach ohne Aufrufe, und welche Aufrufe
/// erwartet werden (Test, TAN, Speichern).
let private events (walk: Walk) : (string * Msg * (Walk -> Walk)) list =
    [ if walk.Tests < 2 then
          "Verbindung testen", TestComdirectConnection, (fun w -> { w with Tests = w.Tests + 1 })
      if walk.Confirms < 2 then
          "TAN bestätigt", ConfirmComdirectTan, (fun w -> { w with Confirms = w.Confirms + 1 })
      if walk.Saves < 2 then
          "Zugangsdaten speichern", SaveComdirectCredentials, (fun w -> { w with Saves = w.Saves + 1 })
      if walk.Edits < 1 then
          "Konto-ID b", UpdateComdirectAccountIdInput "konto-b", (fun w -> { w with Edits = w.Edits + 1 })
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
      | Some sent ->
          "Gespeichert", ComdirectCredentialsSaved (sent, Ok ()), (fun w -> { w with PendingSave = None; SavedAccount = sent.AccountId })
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
    if comdirectTestLocked model <> (authRunning || walk.TanOpen) then fail path "Sperre „Verbindung testen“"
    if comdirectTanConfirmLocked model <> authRunning then fail path "Sperre „TAN bestätigt“"
    if comdirectCredentialsSaveLocked model <> walk.PendingSave.IsSome then fail path "Sperre „Zugangsdaten speichern“"
    let shownAccount =
        match model.Settings with
        | Success settings -> settings.Comdirect |> Option.bind (fun c -> c.AccountId)
        | _ -> None
    if shownAccount <> walk.SavedAccount then fail path $"gespeicherte Konto-Id %A{shownAccount}"

/// Schickt eine Nachricht durch das echte `update` und gleicht die Aufrufe mit dem Orakel ab.
let private apply (calls: Calls) (path: string list) (msg: Msg) (walk: Walk) : Walk =
    let tests, confirms, saves = calls.Tests, calls.Confirms, calls.Saves
    let model, _, _ = SettingsState.updateWith (portsWith calls) msg walk.Model
    let walk' =
        if calls.Tests > tests then
            if walk.PendingTest then fail path "zweiter Verbindungstest, während der erste läuft"
            if walk.PendingConfirm then fail path "Verbindungstest, während die TAN bestätigt wird"
            if walk.TanOpen then fail path "Verbindungstest bei offener TAN"
            { walk with PendingTest = true }
        elif msg = TestComdirectConnection && not (walk.PendingTest || walk.PendingConfirm || walk.TanOpen) then
            fail path "Verbindungstest abgewiesen, obwohl frei"
        else walk
    let walk' =
        if calls.Confirms > confirms then
            if walk.PendingConfirm then fail path "zweite TAN-Bestätigung, während die erste läuft"
            if walk.PendingTest then fail path "TAN-Bestätigung, während der Verbindungstest läuft"
            { walk' with PendingConfirm = true }
        elif msg = ConfirmComdirectTan && not (walk.PendingTest || walk.PendingConfirm) then
            fail path "TAN-Bestätigung abgewiesen, obwohl frei"
        else walk'
    let walk' =
        if calls.Saves > saves then
            if walk.PendingSave.IsSome then fail path "zweites Speichern, während das erste läuft"
            { walk' with PendingSave = Some (comdirectCredentialsFromForm walk.Model) }
        elif msg = SaveComdirectCredentials && walk.PendingSave.IsNone then
            fail path "Speichern abgewiesen, obwohl frei"
        else walk'
    { walk' with Model = model }

[<Tests>]
let comdirectLockWalkTests =
    testList "Einstellungen: Karte Comdirect in jeder Reihenfolge" [
        test "höchstens ein Aufruf je Aktion, kein Test bei offener TAN, die Konto-Id aus dem Gesendeten" {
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
                  PendingSave = None
                  TanOpen = false
                  SavedAccount = Some "konto-a"
                  Tests = 0
                  Confirms = 0
                  Saves = 0
                  Edits = 0 }
            visit [] start
            Expect.isGreaterThan seen.Count 1000 "die Aufzählung erreicht genug Zustände"
            Expect.isGreaterThan ends 0 "die Aufzählung erreicht Enden"
        }
    ]

[<Tests>]
let comdirectAnswerTests =
    testList "Einstellungen: fehlende Antworten der Karten Comdirect und Sync-Einstellungen" [

        // Früher „Comdirect-Zugangsdaten ungültig: Http error (0)“, obwohl die TAN gelungen sein kann.
        test "fehlt die Antwort auf „TAN bestätigt“, sagt die Karte, dass die TAN gelungen sein kann, und liest den Stand neu" {
            let waiting, _, _ = SettingsState.update (ComdirectAuthStarted (Ok (TanChallengeStarted "c"))) (loaded ())
            let confirming, cmd, _ = SettingsState.updateWith lostPorts ConfirmComdirectTan waiting
            let answer = firstDispatched cmd
            Expect.equal answer (ComdirectTanAnswerLost "Http error (0)") "verlorene Antwort"
            let model, next, _ = SettingsState.update answer confirming
            Expect.equal model.Feedback (Some (BankBlock, SettingsNote.Failed tanAnswerLostText)) "eigener Satz im Block Bankverbindung"
            Expect.isFalse (comdirectTestLocked model) "Verbindung testen wieder frei"
            Expect.contains (next |> List.collect (fun effect -> let got = ResizeArray() in effect got.Add; List.ofSeq got)) LoadBankStatus "der Stand wird neu gelesen"
        }

        test "fehlt die Antwort auf „Zugangsdaten speichern“, steht am Formular „Antwort auf das Speichern fehlt“" {
            let editing = { loaded () with EditingSection = Some ComdirectSection; ComdirectAccountIdInput = "konto-b" }
            let saving, cmd, _ = SettingsState.updateWith lostPorts SaveComdirectCredentials editing
            let answer = firstDispatched cmd
            Expect.equal answer (ComdirectCredentialsSaved (comdirectCredentialsFromForm editing, Error (SaveFailure.AnswerMissing "Http error (0)"))) "verlorene Antwort"
            let model, _, _ = SettingsState.update answer saving
            Expect.equal model.Feedback (Some (FormField ComdirectSection, SettingsNote.Failed saveAnswerMissingText)) "eigener Satz, kein Datenbankfehler"
            Expect.isFalse (comdirectCredentialsSaveLocked model) "wieder frei"
            Expect.equal model.EditingSection (Some ComdirectSection) "das Formular bleibt offen"
        }

        test "fehlt die Antwort auf „Einstellungen speichern“, steht am Formular „Antwort auf das Speichern fehlt“" {
            let editing = { loaded () with EditingSection = Some SyncSection; SyncDaysInput = 30 }
            let saving, cmd, _ = SettingsState.updateWith lostPorts SaveSyncSettings editing
            let answer = firstDispatched cmd
            Expect.equal answer (SyncSettingsSaved ({ view.Sync with DaysToFetch = 30 }, Error (SaveFailure.AnswerMissing "Http error (0)"))) "verlorene Antwort"
            let model, _, _ = SettingsState.update answer saving
            Expect.equal model.Feedback (Some (FormField SyncSection, SettingsNote.Failed saveAnswerMissingText)) "eigener Satz, kein Datenbankfehler"
            Expect.isFalse (syncSaveLocked model) "wieder frei"
        }

        test "fehlt die Antwort auf „Automatisch abrufen“, steht der Satz am Schalter" {
            let saving, cmd, _ = SettingsState.updateWith lostPorts (SetAutoFetchEnabled false) (loaded ())
            let answer = firstDispatched cmd
            let model, _, _ = SettingsState.update answer saving
            Expect.equal (autoFetchErrorAt AutoFetchSwitch model) (Some saveAnswerMissingText) "eigener Satz, kein Datenbankfehler"
            Expect.isFalse (autoFetchSwitchLocked model) "wieder frei"
        }

        test "die gespeicherten Tage kommen aus der Antwort, nicht aus der Eingabe beim Eintreffen" {
            let calls = newCalls ()
            let editing = { loaded () with EditingSection = Some SyncSection; SyncDaysInput = 30 }
            let saving, _, _ = SettingsState.updateWith (portsWith calls) SaveSyncSettings editing
            Expect.isTrue (syncDaysSaving saving) "Spinner im Knopf"
            let moved, _, _ = SettingsState.update (UpdateSyncDaysInput 60) saving
            let saved, _, _ = SettingsState.update (SyncSettingsSaved ({ view.Sync with DaysToFetch = 30 }, Ok ())) moved
            match saved.Settings with
            | Success settings -> Expect.equal settings.Sync.DaysToFetch 30 "das Gesendete"
            | other -> failtestf "geladen erwartet: %A" other
            let again, _, _ = SettingsState.updateWith (portsWith calls) SaveSyncSettings moved
            Expect.equal calls.SyncSaves 1 "während des Speicherns kein zweites"
            Expect.isTrue (syncSaveLocked again) "gesperrt"
        }
    ]
