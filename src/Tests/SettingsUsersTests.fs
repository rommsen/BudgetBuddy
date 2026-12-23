module Tests.SettingsUsersTests

// infrastructure-hndrc: „Wer bist du?“ und die Karte „Nutzer“. Wann BB fragt, ist eine reine Funktion; Wahl, Anlegen und
// Umbenennen laufen durch das echte `update` mit Ersatz-Ports, damit kein Fable.Remoting-Proxy angefasst wird.

open System
open Expecto
open Shared.Domain
open Types
open Components.Settings.Users

module SettingsState = Components.Settings.State
module SettingsTypes = Components.Settings.Types

let private roman : User = { Id = Server.Users.romanUserId; Name = "Roman" }
let private lena : User = { Id = Server.Users.lenaUserId; Name = "Lena" }
let private unknown = UserId (Guid.NewGuid ())

let private loadedFor device = { initFor device with Users = Success [ roman; lena ] }

type private Calls =
    { mutable Loads: int
      mutable Added: string list
      mutable Renamed: (UserId * string) list
      mutable Remembered: UserId list
      mutable Focused: UserId list }

let private newCalls () = { Loads = 0; Added = []; Renamed = []; Remembered = []; Focused = [] }

let private never<'T> : Async<'T> = Async.FromContinuations(fun _ -> ())

let private portsWith (calls: Calls) : UsersPorts =
    { LoadUsers = fun () -> calls.Loads <- calls.Loads + 1; never
      AddUser = fun name -> calls.Added <- calls.Added @ [ name ]; never
      RenameUser = fun id name -> calls.Renamed <- calls.Renamed @ [ id, name ]; never
      RememberDevice = fun id -> calls.Remembered <- calls.Remembered @ [ id ]
      FocusRename = fun id -> calls.Focused <- calls.Focused @ [ id ] }

/// `update` und die Effekte seines Cmd. Die Ports antworten nie, die Antworten schickt der Test.
let private step (calls: Calls) (model: Model) (msg: Msg) : Model =
    let next, cmd = updateWith (portsWith calls) msg model
    cmd |> List.iter (fun effect -> effect ignore)
    next

[<Tests>]
let tests =
    testList "Nutzer: „Wer bist du?“ und Karte in den Einstellungen" [
        testCase "BB fragt nur mit geladener Liste, ohne gemerkten oder mit unbekanntem Nutzer" <| fun () ->
            let asks model = (usersToChoose model).IsSome
            Expect.equal (usersToChoose (loadedFor None)) (Some [ roman; lena ]) "nichts gemerkt"
            Expect.isTrue (asks (loadedFor (Some unknown))) "unbekannte Id"
            Expect.isFalse (asks (loadedFor (Some lena.Id))) "Lena gemerkt"
            for users in [ NotAsked; Loading; Failure "weg"; Success [] ] do
                Expect.isFalse (asks { initFor None with Users = users }) $"{users}: BB bleibt lesbar"

        testCase "der gemerkte Text ist eine Guid oder gilt nicht" <| fun () ->
            Expect.equal (DeviceUser.parse (Some (Server.Users.userIdText lena.Id))) (Some lena.Id) "Lena"
            Expect.equal (DeviceUser.parse (Some "Lena")) None "unlesbar"
            Expect.equal (DeviceUser.parse None) None "nichts gemerkt"

        testCase "eine Wahl merkt den Nutzer einmal, dieselbe Wahl tut nichts" <| fun () ->
            let calls = newCalls ()
            step calls (loadedFor None) (ChooseDeviceUser lena.Id) |> ignore
            step calls (loadedFor (Some lena.Id)) (ChooseDeviceUser lena.Id) |> ignore
            Expect.equal calls.Remembered [ lena.Id ] "gemerkt"

        testCase "der Name in der Seitenleiste ist der des Geräts, nach dem Umbenennen der neue" <| fun () ->
            let calls = newCalls ()
            let model = loadedFor (Some lena.Id)
            Expect.equal (deviceUser model) (Some lena) "Lena"
            let model = [ StartRename lena.Id; RenameInputTyped "Helena"; SaveRename; Renamed (Ok ()) ] |> List.fold (step calls) model
            Expect.equal calls.Renamed [ lena.Id, "Helena" ] "gesendet"
            Expect.equal (calls.Loads, calls.Focused) (1, [ lena.Id ]) "neu gelesen, Fokus auf dem Stift"
            let model = step calls model (Loaded (model.ReadVersion, Ok [ roman; { lena with Name = "Helena" } ]))
            Expect.equal (deviceUser model |> Option.map (fun user -> user.Name)) (Some "Helena") "neuer Name"

        testCase "eine Ablehnung steht am Feld und lässt die Eingabe stehen, Tippen nimmt sie weg" <| fun () ->
            let calls = newCalls ()
            let refused =
                [ StartRename roman.Id; RenameInputTyped "Lena"; SaveRename; SaveRename; Renamed (Error [ "vergeben" ]) ]
                |> List.fold (step calls) (loadedFor (Some roman.Id))
            Expect.equal refused.Rename (Some { UserId = roman.Id; Input = "Lena"; Errors = [ "vergeben" ]; Saving = false }) "Fehler an der Zeile"
            Expect.equal calls.Renamed.Length 1 "ein laufendes Speichern reicht"
            Expect.equal ((step calls refused (RenameInputTyped "Lenas")).Rename |> Option.map (fun r -> r.Errors)) (Some []) "weg beim Tippen"
            let added = [ NewNameTyped "Lena"; Add; Add; Added (Error [ "vergeben" ]) ] |> List.fold (step calls) refused
            Expect.equal (added.NewName, added.AddErrors, added.Adding) ("Lena", [ "vergeben" ], None) "am Feld „Neuer Nutzer“"
            Expect.equal calls.Added [ "Lena" ] "einmal gesendet"

        testCase "nach dem Anlegen ist das Feld leer und die Liste wird neu gelesen" <| fun () ->
            let calls = newCalls ()
            let model = [ NewNameTyped "Kim"; Add; Added (Ok unknown) ] |> List.fold (step calls) (loadedFor (Some roman.Id))
            Expect.equal (model.NewName, model.Adding, calls.Loads) ("", None, 1) "leer und neu gelesen"

        testCase "eine verlorene Antwort gibt das Speichern frei, liest neu und sagt es bis zur nächsten Aktion" <| fun () ->
            let calls = newCalls ()
            let lost =
                [ StartRename lena.Id; SaveRename; WriteAnswerLost RenameWrite ] |> List.fold (step calls) (loadedFor (Some roman.Id))
            Expect.equal (lost.Rename |> Option.map (fun r -> r.Saving), lost.AnswerMissing, calls.Loads) (Some false, true, 1) "frei, Hinweis, neu gelesen"
            Expect.isFalse (step calls lost CancelRename).AnswerMissing "weg mit der nächsten Aktion"

        testCase "eine späte ältere Antwort überschreibt die Liste nicht, ein laufendes erstes Lesen reicht" <| fun () ->
            let calls = newCalls ()
            let model = [ Load; Load ] |> List.fold (step calls) (initFor None)
            Expect.equal calls.Loads 1 "ein Lesen"
            let model = [ Loaded (model.ReadVersion, Ok [ roman; lena ]); Load; Loaded (model.ReadVersion, Ok [ roman ]) ] |> List.fold (step calls) model
            Expect.equal model.Users (Success [ roman; lena ]) "die alte Antwort fällt weg"

        testCase "die Nutzer werden beim Start der App gelesen, über die Ports der Einstellungen" <| fun () ->
            let messages = ResizeArray ()
            let settings, startCmd = SettingsState.init ()
            startCmd |> List.iter (fun effect -> effect messages.Add)
            Expect.contains messages (SettingsTypes.UsersMsg Load) "beim Start"
            let calls = newCalls ()
            SettingsState.updateWith { SettingsState.livePorts with Users = portsWith calls } (SettingsTypes.UsersMsg Load) settings |> ignore
            Expect.equal calls.Loads 1 "angeschlossen"
    ]
