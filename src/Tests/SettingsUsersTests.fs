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

        testCase "der Nutzer des Geräts trägt den Namen aus der Liste, nach dem Umbenennen der neue" <| fun () ->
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

        // Ein Lesefehler ersetzte die Liste: Name, Auswahl und Felder verschwanden, der Hinweis auf die fehlende Antwort auch.
        testCase "scheitert ein Neulesen, bleibt die Liste mit Hinweis stehen, bis ein Lesen gelingt" <| fun () ->
            let calls = newCalls ()
            let lost = [ NewNameTyped "Kim"; Add; WriteAnswerLost AddWrite ] |> List.fold (step calls) (loadedFor (Some lena.Id))
            Expect.equal (hintText lost) (Some Components.Settings.Persons.answerMissingText) "Antwort fehlt"
            let failed = step calls lost (Loaded (lost.ReadVersion, Error "weg"))
            Expect.equal (failed.Users, deviceUser failed) (Success [ roman; lena ], Some lena) "Liste und Name bleiben"
            Expect.equal (hintText failed) (Some answerAndRereadMissingText) "beides gesagt"
            let typed = step calls failed (NewNameTyped "Kim B")
            Expect.equal (hintText typed) (Some rereadFailedText) "die Liste kann weiter veraltet sein"
            let again = step calls typed Load
            Expect.equal (hintText (step calls again (Loaded (again.ReadVersion, Ok [ roman; lena ])))) None "weg nach dem Lesen"

        testCase "scheitert das erste Lesen, steht der Fehler statt der Liste" <| fun () ->
            let calls = newCalls ()
            let loading = step calls (initFor None) Load
            Expect.equal (step calls loading (Loaded (loading.ReadVersion, Error "weg"))).Users (Failure "weg") "Fehler"

        // Mit gesperrtem Gerätespeicher warf das Merken, und „Wer bist du?“ blieb ohne Meldung stehen.
        testCase "speichert der Browser die Wahl nicht, sagt BB das, bis zur nächsten Aktion" <| fun () ->
            let ports = { portsWith (newCalls ()) with RememberDevice = fun _ -> failwith "gesperrt" }
            let messages = ResizeArray<Msg> ()
            let model, cmd = updateWith ports (ChooseDeviceUser lena.Id) (loadedFor None)
            cmd |> List.iter (fun effect -> try effect messages.Add with _ -> ())
            Expect.equal (List.ofSeq messages) [ DeviceNotRemembered ] "gemeldet"
            let told = step (newCalls ()) model DeviceNotRemembered
            Expect.isTrue told.DeviceNotRemembered "steht da"
            Expect.isFalse (step (newCalls ()) told (ChooseDeviceUser roman.Id)).DeviceNotRemembered "weg mit der nächsten Wahl"

        testCase "tippt man während des Anlegens weiter, gilt die Antwort dem gesendeten Namen" <| fun () ->
            let calls = newCalls ()
            let typedOn = [ NewNameTyped "Kim"; Add; NewNameTyped "Kai" ] |> List.fold (step calls) (loadedFor None)
            Expect.equal (step calls typedOn (Added (Ok unknown))).NewName "Kai" "angelegt: der neue Text bleibt"
            let refused = step calls typedOn (Added (Error [ "vergeben" ]))
            Expect.equal (refused.NewName, refused.AddErrors) ("Kai", []) "abgelehnt: kein fremder Fehler"

        testCase "nach dem Abbrechen steht der Fokus auf dem Stift" <| fun () ->
            let calls = newCalls ()
            let closed = [ StartRename lena.Id; CancelRename ] |> List.fold (step calls) (loadedFor None)
            Expect.equal (closed.Rename, calls.Focused) (None, [ lena.Id ]) "zu, Fokus"

        // Doktrin Punkt 20, wie in der Karte „Personen“: das Orakel führt selbst Buch, ob ein Aufruf offen ist.
        testCase "solange keine Antwort kam, geht je Aktion höchstens ein Aufruf raus, in jeder Reihenfolge" <| fun () ->
            let rec orders (items: Msg list) : Msg list list =
                match items with
                | [] -> [ [] ]
                | _ ->
                    [ for item in List.distinct items do
                        let index = items |> List.findIndex ((=) item)
                        for tail in orders (List.removeAt index items) do
                            item :: tail ]
            let start =
                { loadedFor None with NewName = "Kim"; Rename = Some { UserId = lena.Id; Input = "Helena"; Errors = []; Saving = false } }
            let messages =
                [ Add; Add; SaveRename; SaveRename; StartRename lena.Id; RenameInputTyped "Lene"; CancelRename
                  WriteAnswerLost AddWrite; WriteAnswerLost RenameWrite ]
            for order in orders messages do
                let mutable adding, saving, rename = false, false, Some "Helena"
                let added, renamed = ResizeArray (), ResizeArray ()
                for msg in order do
                    match msg with
                    | Add when not adding -> adding <- true; added.Add "Kim"
                    | SaveRename when not saving ->
                        rename |> Option.iter (fun input -> saving <- true; renamed.Add (lena.Id, input))
                    | StartRename _ when not saving -> rename <- Some "Lena"
                    | RenameInputTyped input when not saving -> rename <- rename |> Option.map (fun _ -> input)
                    | CancelRename when not saving -> rename <- None
                    | WriteAnswerLost AddWrite -> adding <- false
                    | WriteAnswerLost RenameWrite -> saving <- false
                    | _ -> ()
                let calls = newCalls ()
                order |> List.fold (step calls) start |> ignore
                if (calls.Added, calls.Renamed) <> (List.ofSeq added, List.ofSeq renamed) then
                    failtest $"Aufrufe %A{(calls.Added, calls.Renamed)}, erwartet %A{(List.ofSeq added, List.ofSeq renamed)}: %A{order}"

        testCase "die Nutzer werden beim Start der App gelesen, über die Ports der Einstellungen" <| fun () ->
            let messages = ResizeArray ()
            let settings, startCmd = SettingsState.init ()
            startCmd |> List.iter (fun effect -> effect messages.Add)
            Expect.contains messages (SettingsTypes.UsersMsg Load) "beim Start"
            let calls = newCalls ()
            SettingsState.updateWith { SettingsState.livePorts with Users = portsWith calls } (SettingsTypes.UsersMsg Load) settings |> ignore
            Expect.equal calls.Loads 1 "angeschlossen"

        // Bug aus dem Review zu ledger-p2hd0: scheiterte das Lesen beim Start, blieb „fragen“ bis zum Besuch der Einstellungen
        // gesperrt.
        testCase "Kassenbuch, Durchgehen und Übersicht holen eine fehlende Liste nach, eine geladene lesen sie nicht neu" <| fun () ->
            for page in [ Types.Page.Ledger; Types.Page.LedgerEntry (System.Guid.NewGuid()); Types.Page.Review; Types.Page.Overview ] do
                let messages = ResizeArray ()
                State.pageLoadCmd page |> List.iter (fun effect -> effect messages.Add)
                Expect.contains messages (State.SettingsMsg (SettingsTypes.UsersMsg EnsureLoaded)) $"{page}"
            for users, loads in [ NotAsked, 1; Failure "weg", 1; Loading, 0; Success [ roman; lena ], 0 ] do
                let calls = newCalls ()
                step calls { initFor None with Users = users } EnsureLoaded |> ignore
                Expect.equal calls.Loads loads $"{users}"

        testCase "für die Rückfragen heißt ein Ladefehler Fehler, ein gescheitertes Neulesen behält die Liste" <| fun () ->
            let calls = newCalls ()
            let load model = (questionUsers model).Load
            let loading = step calls (initFor (Some roman.Id)) Load
            Expect.equal (load loading) Types.UsersPending "lädt"
            Expect.equal (load (step calls loading (Loaded (loading.ReadVersion, Error "weg")))) Types.UsersFailed "Fehler"
            let ready = step calls (loadedFor (Some roman.Id)) Load
            let kept = questionUsers (step calls ready (Loaded (ready.ReadVersion, Error "weg")))
            Expect.equal (kept.Load, kept.Others) (Types.UsersReady, [ lena ]) "die Liste bleibt"

        testCase "die Liste wird beim Betreten der Einstellungen neu gelesen, eine Aktion nimmt deren Rückmeldung weg" <| fun () ->
            let messages = ResizeArray ()
            State.pageLoadCmd Types.Page.Settings |> List.iter (fun effect -> effect messages.Add)
            Expect.contains messages (State.SettingsMsg (SettingsTypes.UsersMsg Load)) "beim Betreten"
            let settings, _ = SettingsState.init ()
            let withNote =
                { settings with
                    Feedback = Some (SettingsTypes.CardHead SettingsTypes.SyncSection, SettingsTypes.SettingsNote.Done "Gespeichert") }
            let next, _, _ = SettingsState.updateWith SettingsState.livePorts (SettingsTypes.UsersMsg (NewNameTyped "K")) withNote
            Expect.equal (next.Feedback, next.Users.NewName) (None, "K") "Rückmeldung weg, Eingabe da"
    ]
