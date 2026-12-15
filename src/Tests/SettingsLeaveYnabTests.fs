module Tests.SettingsLeaveYnabTests

// Umschalten auf „ohne YNAB“ in der Karte YNAB Verbindung (ynab-sync-f21nv), wie „Bank trennen“ der Karte Comdirect.
// Die Aufzählung geht jede Reihenfolge von Knopf, Abbrechen, Bestätigen und den Antworten des Servers (umgeschaltet,
// schon umgeschaltet, letzter Spiegel-Lauf gescheitert, nicht festgehalten, verloren) durch das echte `update` (Doktrin Punkt 20, Vorbild `moveWays`). Das Orakel führt Phase,
// den Grund des letzten Fehlschlags, die erwarteten Aufrufe und das Neulesen selbst, es glaubt nicht dem Modell.

open System
open Expecto
open Shared.Domain
open Types
open Components.Settings.Types

module SettingsState = Components.Settings.State

let private never<'T> : Async<'T> = Async.FromContinuations(fun _ -> ())

type private Calls =
    { /// Die Aufrufe von `leaveYnab` mit ihrem Schalter „mit letztem Abgleich“.
      Leaves: ResizeArray<bool>
      mutable Reloads: int }

let private portsWith (calls: Calls) : SettingsState.SettingsPorts =
    { TestComdirectConnection = fun () -> failtest "kein Verbindungstest"
      ConfirmComdirectTan = fun () -> failtest "keine TAN"
      SaveComdirectCredentials = fun _ -> failtest "kein Speichern"
      SaveSyncSettings = fun _ -> failtest "kein Speichern"
      DisconnectBank = fun () -> failtest "kein Trennen"
      LeaveYnab = fun withLastMirror -> calls.Leaves.Add withLastMirror; never
      GetSettings = fun () -> calls.Reloads <- calls.Reloads + 1; never
      GetBudgetAccounts = fun () -> never
      SaveIngCredentials = fun _ -> failtest "keine ING-Zugangsdaten"
      TestIngConnection = fun () -> failtest "kein ING-Test"
      SaveIngImportAccounts = fun _ -> failtest "keine ING-Konten"
      Persons = Components.Settings.Persons.livePorts }

let private view : AppSettingsView =
    { Comdirect = None
      Ynab = Some { HasToken = true; DefaultBudgetId = Some (YnabBudgetId "b"); DefaultAccountId = None; QuickAddAccountId = None }
      Sync = { DaysToFetch = 14; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 120 }
      Ing = None
      WithoutYnabSince = None }

let private loaded () : Model =
    let model, _ = SettingsState.init ()
    let next, _, _ = SettingsState.update (SettingsLoaded (Ok view)) model
    next

let private since = DateTime(2027, 1, 10, 8, 30, 0, DateTimeKind.Utc)
let private stayed = [ { Name = "Strom"; Reason = "Strom hat noch 25,00 €. Erst verschieben, dann deaktivieren." } ]
let private mirrorFailed = LastMirrorFailed "Letzter Abgleich mit YNAB gescheitert, nicht umgeschaltet: YNAB antwortet nicht"
let private notSwitched = NotSwitched "BB konnte das Umschalten nicht festhalten. Noch einmal versuchen."

/// Was das Orakel über die Karte weiß.
type private Phase =
    | Ready of failure: LeaveFailure option
    | Asking of failure: LeaveFailure option
    | Running of withLastMirror: bool
    | Done of since: DateTime * stayed: StayedActive list

type private Walk = {
    Model: Model
    Phase: Phase
    /// Die erwarteten Aufrufe von `leaveYnab`, in ihrer Folge.
    Leaves: bool list
    Reloads: int
}

let private fail (path: string list) (text: string) =
    failtest $"""{text}: {String.concat " > " (List.rev path)}"""

/// Nach dem Orakel: nur ein gescheiterter letzter Spiegel-Lauf schaltet den nächsten Lauf auf „ohne letzten Abgleich“.
let private afterMirrorFailure (failure: LeaveFailure option) : bool =
    match failure with
    | Some (LeaveFailure.Refused (LastMirrorFailed _)) -> true
    | _ -> false

/// Alle Ereignisse in diesem Zustand: Name, Nachricht und die Phase danach nach dem Orakel, samt erwartetem Aufruf.
let private events (walk: Walk) : (string * Msg * (Walk -> Walk)) list =
    [ "Knopf",
      RequestLeaveYnab,
      (fun w ->
          match w.Phase with
          | Ready failure -> { w with Phase = Asking failure }
          | _ -> w)
      "Abbrechen",
      AbortLeaveYnab,
      (fun w ->
          match w.Phase with
          | Asking failure -> { w with Phase = Ready failure }
          | _ -> w)
      "Bestätigen",
      ConfirmLeaveYnab,
      (fun w ->
          match w.Phase with
          | Asking failure ->
              let withLastMirror = not (afterMirrorFailure failure)
              { w with Phase = Running withLastMirror; Leaves = w.Leaves @ [ withLastMirror ] }
          | _ -> w)
      match walk.Phase with
      | Running _ ->
          "Spiegel scheitert",
          LeaveYnabFinished (Error (LeaveFailure.Refused mirrorFailed)),
          (fun w -> { w with Phase = Ready (Some (LeaveFailure.Refused mirrorFailed)) })
          "nicht festgehalten",
          LeaveYnabFinished (Error (LeaveFailure.Refused notSwitched)),
          (fun w -> { w with Phase = Ready (Some (LeaveFailure.Refused notSwitched)) })
          "Antwort fehlt",
          LeaveYnabFinished (Error LeaveFailure.AnswerMissing),
          (fun w -> { w with Phase = Ready (Some LeaveFailure.AnswerMissing); Reloads = w.Reloads + 1 })
          "Erfolg",
          LeaveYnabFinished (Ok (SwitchedToWithoutYnab (since, stayed))),
          (fun w -> { w with Phase = Done (since, stayed); Reloads = w.Reloads + 1 })
          "schon umgeschaltet",
          LeaveYnabFinished (Ok (AlreadyWithoutYnab since)),
          (fun w -> { w with Phase = Done (since, []); Reloads = w.Reloads + 1 })
      | _ -> () ]

let private expectedState (phase: Phase) : LeaveYnabState =
    match phase with
    | Ready failure -> LeaveReady failure
    | Asking failure -> LeaveAsking failure
    | Running withLastMirror -> LeaveRunning withLastMirror
    | Done (at, shown) -> LeaveDone (at, shown)

/// Die Karte nach dem Orakel: Knopftext und Rückfrage nach dem letzten Fehlschlag, der Satz des Servers rot, die
/// fehlende Antwort gelb.
let private expectedCard (phase: Phase) : LeaveYnabCard =
    let offer failure asking =
        let withoutMirror = afterMirrorFailure failure
        ShowOffer
            { ButtonText = (if withoutMirror then "Ohne letzten Abgleich umschalten" else "Ohne YNAB weiter")
              Busy = false
              Note =
                match failure with
                | Some (LeaveFailure.Refused (LastMirrorFailed text))
                | Some (LeaveFailure.Refused (NotSwitched text)) -> Some (SettingsNote.Failed text)
                | Some LeaveFailure.AnswerMissing ->
                    Some (SettingsNote.Uncertain "Die Antwort des Servers fehlt. Lade die Seite neu, um zu sehen, ob umgeschaltet ist.")
                | None -> None
              Asking = asking
              WithLastMirror = not withoutMirror }
    match phase with
    | Done (at, shown) -> ShowSwitched (at, shown)
    | Ready failure -> offer failure false
    | Asking failure -> offer failure true
    | Running withLastMirror ->
        ShowOffer
            { ButtonText = (if withLastMirror then "Ohne YNAB weiter" else "Ohne letzten Abgleich umschalten")
              Busy = true
              Note = None
              Asking = false
              WithLastMirror = withLastMirror }

let private check (calls: Calls) (path: string list) (walk: Walk) =
    let model = walk.Model
    if model.LeaveYnab <> expectedState walk.Phase then fail path $"Zustand %A{model.LeaveYnab}"
    if List.ofSeq calls.Leaves <> walk.Leaves then fail path $"Aufrufe %A{List.ofSeq calls.Leaves}"
    if calls.Reloads <> walk.Reloads then fail path $"Neulesen {calls.Reloads}"
    let card = leaveYnabCard model
    if card <> Some (expectedCard walk.Phase) then fail path $"Karte %A{card}"

let rec private explore (calls: Calls) (depth: int) (path: string list) (walk: Walk) (count: int ref) =
    check calls path walk
    count.Value <- count.Value + 1
    if depth > 0 then
        for name, msg, next in events walk do
            // Jeder Zweig mit eigenen Ports: die Zähler gelten nur für diesen Weg.
            let branch = { Leaves = ResizeArray(calls.Leaves); Reloads = calls.Reloads }
            let model, _, _ = SettingsState.updateWith (portsWith branch) msg walk.Model
            explore branch (depth - 1) (name :: path) { next walk with Model = model } count

/// Ein Aufruf, dessen Antwort ausbleibt (im Browser Status 0).
let private lost (_: 'a) : Async<'b> = async { return failwith "Http error (0)" }

/// Führt die Effekte eines Cmd aus und gibt die erste Nachricht zurück, höchstens nach 5 s.
let private firstDispatched (cmd: Elmish.Cmd<'msg>) : 'msg =
    let collected = new System.Collections.Concurrent.BlockingCollection<'msg>()
    cmd |> List.iter (fun effect -> effect collected.Add)
    let mutable msg = Unchecked.defaultof<'msg>
    if collected.TryTake(&msg, 5000) then msg else failtest "keine Nachricht innerhalb von 5 s"

[<Tests>]
let leaveYnabWays =
    testList "Einstellungen: Umschalten auf „ohne YNAB“ in jeder Reihenfolge" [
        testCase "Knopf, Rückfrage, Abbrechen, Bestätigen, jede Antwort des Servers, fehlende Antwort und zweite Rückfrage in jeder Reihenfolge" <| fun () ->
            let count = ref 0
            let calls = { Leaves = ResizeArray(); Reloads = 0 }
            explore calls 7 [] { Model = loaded (); Phase = Ready None; Leaves = []; Reloads = 0 } count
            Expect.isGreaterThan count.Value 1000 "die Aufzählung deckt viele Wege ab"

        // Review zu ynab-sync-f21nv: das stille Neulesen ersetzte den ganzen Stand der Seite, nicht nur „ohne YNAB seit“.
        testCase "nach dem Erfolg übernimmt das Neulesen nur „ohne YNAB seit“, ein gescheitertes Neulesen lässt den Stand" <| fun () ->
            let calls = { Leaves = ResizeArray(); Reloads = 0 }
            let ports = portsWith calls
            let step msg model = let next, _, _ = SettingsState.updateWith ports msg model in next
            let done' =
                loaded ()
                |> step RequestLeaveYnab
                |> step ConfirmLeaveYnab
                |> step (LeaveYnabFinished (Ok (SwitchedToWithoutYnab (since, stayed))))
            let older = { view with Sync = { view.Sync with DaysToFetch = 30 }; WithoutYnabSince = None }
            let reread = step (LeaveYnabSettingsReloaded (Ok older)) done'
            match reread.Settings with
            | Success settings ->
                Expect.equal settings.Sync view.Sync "der übrige Stand der Seite bleibt"
                Expect.equal settings.WithoutYnabSince (Some since) "ein Neulesen ohne Zeitpunkt nimmt ihn nicht weg"
            | other -> failtestf "Einstellungen erwartet: %A" other
            Expect.equal (leaveYnabCard reread) (Some (ShowSwitched (since, stayed))) "Stand mit aktiv gebliebenen"
            let failedRead = step (LeaveYnabSettingsReloaded (Error "Http error (0)")) done'
            Expect.equal (leaveYnabCard failedRead) (Some (ShowSwitched (since, stayed))) "ein gescheitertes Neulesen lässt den Stand"

        // Review zu ynab-sync-hvgyk: nach dem Umschalten zeigte die Karte „Konten“ bis zum Neuladen „Konten werden
        // geladen…“, weil nur `SettingsLoaded` die Konten lud.
        testCase "nach dem Umschalten lädt die Seite die Konten für die Karte „Konten“" <| fun () ->
            let calls = { Leaves = ResizeArray(); Reloads = 0 }
            let accountReads = ref 0
            let ports = { portsWith calls with GetBudgetAccounts = fun () -> accountReads.Value <- accountReads.Value + 1; never }
            let running = { loaded () with LeaveYnab = LeaveRunning true }
            Expect.equal running.IngYnabAccounts NotAsked "vorher nicht geladen"
            let next, _, _ = SettingsState.updateWith ports (LeaveYnabFinished (Ok (SwitchedToWithoutYnab (since, stayed)))) running
            Expect.equal next.IngYnabAccounts Loading "die Konten werden geladen"
            Expect.equal accountReads.Value 1 "einmal gelesen"
            Expect.equal calls.Reloads 1 "die Einstellungen werden weiter still neu gelesen"

        // Review zu ynab-sync-f21nv: ohne „ohne YNAB seit“ in den Einstellungen zeigte `LeaveDone` den Knopf dauerhaft
        // drehend. Der Zeitpunkt kommt jetzt aus dem Ergebnis.
        testCase "umgeschaltet zeigt die Karte den Stand aus dem Ergebnis, auch wenn die Einstellungen ihn nicht tragen" <| fun () ->
            let model = { loaded () with LeaveYnab = LeaveDone (since, stayed) }
            Expect.equal (leaveYnabCard model) (Some (ShowSwitched (since, stayed))) "Stand statt drehendem Knopf"

        // Review zu ynab-sync-f21nv: eine verlorene Antwort war ein roter Fehler mit dem Knopf „ohne letzten Abgleich“.
        testCase "geht die Antwort auf das Umschalten verloren, steht der Satz gelb, der Knopf bleibt, und die Seite liest neu" <| fun () ->
            let msg = firstDispatched (SettingsState.leaveYnabCmd (lost true))
            Expect.equal msg (LeaveYnabFinished (Error LeaveFailure.AnswerMissing)) "fehlende Antwort"
            let calls = { Leaves = ResizeArray(); Reloads = 0 }
            let running = { loaded () with LeaveYnab = LeaveRunning true }
            let next, _, _ = SettingsState.updateWith (portsWith calls) msg running
            Expect.equal calls.Reloads 1 "still neu gelesen"
            Expect.equal
                (leaveYnabCard next)
                (Some (
                    ShowOffer
                        { ButtonText = "Ohne YNAB weiter"
                          Busy = false
                          Note = Some (SettingsNote.Uncertain "Die Antwort des Servers fehlt. Lade die Seite neu, um zu sehen, ob umgeschaltet ist.")
                          Asking = false
                          WithLastMirror = true }
                ))
                "gelb, Knopf „Ohne YNAB weiter“"

        testCase "läuft BB schon ohne YNAB, zeigt die Karte den Stand ohne Knopf" <| fun () ->
            let model, _ = SettingsState.init ()
            let next, _, _ = SettingsState.update (SettingsLoaded (Ok { view with WithoutYnabSince = Some since })) model
            Expect.equal (leaveYnabCard next) (Some (ShowSwitched (since, []))) "nur der Stand"

        testCase "„Bearbeiten“ schließt die offene Rückfrage, der Grund des Fehlschlags bleibt" <| fun () ->
            let calls = { Leaves = ResizeArray(); Reloads = 0 }
            let ports = portsWith calls
            let step msg model = let next, _, _ = SettingsState.updateWith ports msg model in next
            let failure = Some (LeaveFailure.Refused mirrorFailed)
            let asking = { loaded () with LeaveYnab = LeaveAsking failure }
            Expect.equal (step (StartEditing YnabSection) asking).LeaveYnab (LeaveReady failure) "Rückfrage zu"

        testCase "der Tag in „Ohne YNAB seit“ folgt dem Berliner Kalender" <| fun () ->
            Expect.equal (withoutYnabSinceText (DateTime(2027, 1, 9, 23, 30, 0, DateTimeKind.Utc))) "Ohne YNAB seit 10.01.2027" "Winterzeit"
            Expect.equal (withoutYnabSinceText (DateTime(2027, 7, 1, 21, 59, 0, DateTimeKind.Utc))) "Ohne YNAB seit 01.07.2027" "Sommerzeit"
    ]
