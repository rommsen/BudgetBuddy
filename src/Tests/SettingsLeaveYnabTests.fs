module Tests.SettingsLeaveYnabTests

// Umschalten auf „ohne YNAB“ in der Karte YNAB Verbindung (ynab-sync-f21nv), wie „Bank trennen“ der Karte Comdirect.
// Die Aufzählung geht jede Reihenfolge von Knopf, Abbrechen, Bestätigen und den Antworten des Servers (gelungen,
// gescheitert, verloren) durch das echte `update` (Doktrin Punkt 20, Vorbild `moveWays`). Das Orakel führt Phase,
// den Grund des letzten Fehlschlags, die erwarteten Aufrufe und das Neulesen selbst, es glaubt nicht dem Modell.

open System
open Expecto
open Shared.Domain
open Types
open Components.Settings.Types

module SettingsState = Components.Settings.State

let private never<'T> : Async<'T> = Async.FromContinuations(fun _ -> ())

type private Calls =
    { /// Die Aufrufe von `leaveYnab` mit ihrem Schalter „mit letztem Abruf“.
      Leaves: ResizeArray<bool>
      mutable Reloads: int }

let private portsWith (calls: Calls) : SettingsState.SettingsPorts =
    { TestComdirectConnection = fun () -> failtest "kein Verbindungstest"
      ConfirmComdirectTan = fun () -> failtest "keine TAN"
      SaveComdirectCredentials = fun _ -> failtest "kein Speichern"
      SaveSyncSettings = fun _ -> failtest "kein Speichern"
      DisconnectBank = fun () -> failtest "kein Trennen"
      LeaveYnab = fun withLastMirror -> calls.Leaves.Add withLastMirror; never
      GetSettings = fun () -> calls.Reloads <- calls.Reloads + 1; never }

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
let private refusal = "Letzter Abruf aus YNAB gescheitert, nicht umgeschaltet: YNAB antwortet nicht"

/// Was das Orakel über die Karte weiß.
type private Phase =
    | Ready of failure: string option
    | Asking of failure: string option
    | Running of withLastMirror: bool
    | Done

type private Walk = {
    Model: Model
    Phase: Phase
    /// Die erwarteten Aufrufe von `leaveYnab`, in ihrer Folge.
    Leaves: bool list
    Reloads: int
}

let private fail (path: string list) (text: string) =
    failtest $"""{text}: {String.concat " > " (List.rev path)}"""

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
              let withLastMirror = failure.IsNone
              { w with Phase = Running withLastMirror; Leaves = w.Leaves @ [ withLastMirror ] }
          | _ -> w)
      match walk.Phase with
      | Running _ ->
          "Lauf scheitert", LeaveYnabFinished (Error refusal), (fun w -> { w with Phase = Ready (Some refusal) })
          "Antwort fehlt",
          LeaveYnabFinished (Error LeaveYnabAnswerMissingText),
          (fun w -> { w with Phase = Ready (Some LeaveYnabAnswerMissingText); Reloads = w.Reloads + 1 })
          "Erfolg",
          LeaveYnabFinished (Ok { WithoutYnabSince = since; AlreadyWithoutYnab = false; StayedActive = stayed }),
          (fun w -> { w with Phase = Done; Reloads = w.Reloads + 1 })
      | _ -> () ]

let private expectedState (phase: Phase) : LeaveYnabState =
    match phase with
    | Ready failure -> LeaveReady failure
    | Asking failure -> LeaveAsking failure
    | Running withLastMirror -> LeaveRunning withLastMirror
    | Done -> LeaveDone stayed

let private check (calls: Calls) (path: string list) (walk: Walk) =
    let model = walk.Model
    if model.LeaveYnab <> expectedState walk.Phase then fail path $"Zustand %A{model.LeaveYnab}"
    if List.ofSeq calls.Leaves <> walk.Leaves then fail path $"Aufrufe %A{List.ofSeq calls.Leaves}"
    if calls.Reloads <> walk.Reloads then fail path $"Neulesen {calls.Reloads}"
    let card = leaveYnabCard model
    match walk.Phase, card with
    | Done, Some (ShowSwitched (s, shown)) when s = since && shown = stayed -> ()
    | Ready None, Some (ShowOffer (text, false, None, false, true)) when text = LeaveYnabButtonText -> ()
    | Ready (Some reason), Some (ShowOffer (text, false, Some shownReason, false, false))
        when text = LeaveWithoutMirrorButtonText && shownReason = reason -> ()
    | Asking None, Some (ShowOffer (text, false, None, true, true)) when text = LeaveYnabButtonText -> ()
    | Asking (Some reason), Some (ShowOffer (text, false, Some shownReason, true, false))
        when text = LeaveWithoutMirrorButtonText && shownReason = reason -> ()
    | Running true, Some (ShowOffer (text, true, None, false, true)) when text = LeaveYnabButtonText -> ()
    | Running false, Some (ShowOffer (text, true, None, false, false)) when text = LeaveWithoutMirrorButtonText -> ()
    | _ -> fail path $"Karte %A{card}"

let rec private explore (calls: Calls) (depth: int) (path: string list) (walk: Walk) (count: int ref) =
    check calls path walk
    count.Value <- count.Value + 1
    if depth > 0 then
        for name, msg, next in events walk do
            // Jeder Zweig mit eigenen Ports: die Zähler gelten nur für diesen Weg.
            let branch = { Leaves = ResizeArray(calls.Leaves); Reloads = calls.Reloads }
            let model, _, _ = SettingsState.updateWith (portsWith branch) msg walk.Model
            explore branch (depth - 1) (name :: path) { next walk with Model = model } count

[<Tests>]
let leaveYnabWays =
    testList "Einstellungen: Umschalten auf „ohne YNAB“ in jeder Reihenfolge" [
        testCase "Knopf, Rückfrage, Abbrechen, Bestätigen, Fehlschlag, zweite Rückfrage und Erfolg in jeder Reihenfolge" <| fun () ->
            let count = ref 0
            let calls = { Leaves = ResizeArray(); Reloads = 0 }
            explore calls 8 [] { Model = loaded (); Phase = Ready None; Leaves = []; Reloads = 0 } count
            Expect.isGreaterThan count.Value 1000 "die Aufzählung deckt viele Wege ab"

        testCase "nach dem Erfolg zeigen die neu gelesenen Einstellungen den Stand, die aktiv gebliebenen bleiben im Modell" <| fun () ->
            let calls = { Leaves = ResizeArray(); Reloads = 0 }
            let ports = portsWith calls
            let step msg model = let next, _, _ = SettingsState.updateWith ports msg model in next
            let done' =
                loaded ()
                |> step RequestLeaveYnab
                |> step ConfirmLeaveYnab
                |> step (LeaveYnabFinished (Ok { WithoutYnabSince = since; AlreadyWithoutYnab = false; StayedActive = stayed }))
            let reread = step (LeaveYnabSettingsReloaded (Ok { view with WithoutYnabSince = Some since })) done'
            Expect.equal (leaveYnabCard reread) (Some (ShowSwitched (since, stayed))) "Stand mit aktiv gebliebenen"
            let failedRead = step (LeaveYnabSettingsReloaded (Error "Http error (0)")) done'
            Expect.equal (leaveYnabCard failedRead) (Some (ShowSwitched (since, stayed))) "ein gescheitertes Neulesen lässt den Stand"

        testCase "läuft BB schon ohne YNAB, zeigt die Karte den Stand ohne Knopf" <| fun () ->
            let model, _ = SettingsState.init ()
            let next, _, _ = SettingsState.update (SettingsLoaded (Ok { view with WithoutYnabSince = Some since })) model
            Expect.equal (leaveYnabCard next) (Some (ShowSwitched (since, []))) "nur der Stand"

        testCase "„Bearbeiten“ schließt die offene Rückfrage, der Grund des Fehlschlags bleibt" <| fun () ->
            let calls = { Leaves = ResizeArray(); Reloads = 0 }
            let ports = portsWith calls
            let step msg model = let next, _, _ = SettingsState.updateWith ports msg model in next
            let asking = { loaded () with LeaveYnab = LeaveAsking (Some refusal) }
            Expect.equal (step (StartEditing YnabSection) asking).LeaveYnab (LeaveReady (Some refusal)) "Rückfrage zu"

        testCase "der Tag in „Ohne YNAB seit“ folgt dem Berliner Kalender" <| fun () ->
            Expect.equal (withoutYnabSinceText (DateTime(2027, 1, 9, 23, 30, 0, DateTimeKind.Utc))) "Ohne YNAB seit 10.01.2027" "Winterzeit"
            Expect.equal (withoutYnabSinceText (DateTime(2027, 7, 1, 21, 59, 0, DateTimeKind.Utc))) "Ohne YNAB seit 01.07.2027" "Sommerzeit"
    ]
