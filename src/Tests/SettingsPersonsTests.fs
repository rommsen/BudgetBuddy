module Tests.SettingsPersonsTests

// factsheets-pqk6h: die Karte „Personen“ in den Einstellungen. Zahl der Steckbriefe je Person, Sperre und Texte sind
// reine Funktionen in `Components.Settings.Persons`; Anlegen, Umbenennen und Löschen laufen durch das echte `update`
// mit Ersatz-Ports (`updateWith`), damit kein Fable.Remoting-Proxy angefasst wird.

open System
open Expecto
open Shared.Factsheets
open Types
open Components.Settings.Persons

module SettingsState = Components.Settings.State
module SettingsTypes = Components.Settings.Types

let private guidOf (n: int) = Guid($"00000000-0000-0000-0000-{n:D12}")

let private person (n: int) (name: string) : Person = { Id = guidOf n; Name = name; Position = n }

let private anna = person 1 "Anna Beispiel"
let private bruno = person 2 "Bruno Muster"
let private clara = person 3 "Clara Probe"

let private factsheetFor (personId: Guid option) (n: int) : FactsheetView =
    let now = DateTime(2026, 12, 15)
    { Factsheet =
        { Id = guidOf (100 + n)
          CategoryId = guidOf 900
          Kind = Insurance
          State = Running
          Provider = Some "Ausgedachte Versicherung"
          CustomerNumber = None
          RunsUntil = None
          RenewsByMonths = None
          NoticePeriod = None
          PortalUrl = None
          CancellationUrl = None
          Note = None
          PersonId = personId
          CreatedAt = now
          ChangedAt = now }
      CategoryName = Some "Versicherungen"
      GroupName = Some "Fixkosten"
      Anchor = Active
      Target = None
      PersonName = None
      Deadline = NoDeadline
      FactsheetsOnCategory = 1 }

/// Die Steckbriefe des Lesemodells: Anna an drei, Bruno an einem, Clara an keinem, einer ohne Person.
let private factsheets =
    [ Some anna.Id; Some bruno.Id; Some anna.Id; None; Some anna.Id ] |> List.mapi (fun i id -> factsheetFor id i)

let private rows = personRows [ anna; bruno; clara ] factsheets

let private loaded = { init with Rows = Success rows }

let private rowOf (p: Person) = rows |> List.find (fun r -> r.Person.Id = p.Id)

type private Calls =
    { mutable Loads: int
      mutable Added: string list
      mutable Renamed: PersonRename list
      mutable Removed: Guid list }

let private newCalls () = { Loads = 0; Added = []; Renamed = []; Removed = [] }

let private never<'T> : Async<'T> = Async.FromContinuations(fun _ -> ())

/// Ports, die sich das Gesendete merken. Die Schreib-Asyncs enden nie (die Antworten schickt der Test), das Lesen
/// liefert `reloaded`.
let private portsWith (calls: Calls) (reloaded: PersonRow list) : PersonsPorts =
    { LoadRows = fun () -> calls.Loads <- calls.Loads + 1; async { return Ok reloaded }
      AddPerson = fun name -> calls.Added <- calls.Added @ [ name ]; never
      RenamePerson = fun rename -> calls.Renamed <- calls.Renamed @ [ rename ]; never
      RemovePerson = fun id -> calls.Removed <- calls.Removed @ [ id ]; never }

/// `update` mit Ersatz-Ports. Die Ports werden schon beim Bauen des Cmd aufgerufen, die Cmds laufen hier nicht.
let private step (ports: PersonsPorts) (model: Model) (msg: Msg) : Model =
    let next, _ = updateWith ports msg model
    next

/// `update` und die erste Nachricht seines Cmd (Elmish startet `Cmd.OfAsync` unter .NET per `Async.Start`).
let private reloadAnswer (ports: PersonsPorts) (model: Model) (msg: Msg) : Model * Msg =
    let next, cmd = updateWith ports msg model
    let answer, _ = Tests.CmdTiming.firstDispatchedAfter 3000 cmd
    next, answer

[<Tests>]
let tests =
    testList "Einstellungen: Personen" [
        testList "rein" [
            testCase "die Zahl rechts in der Zeile hat Einzahl und Mehrzahl, ohne Steckbrief steht nichts" <| fun () ->
                Expect.equal (factsheetCountText 0) None "kein „keiner“"
                Expect.equal (factsheetCountText 1) (Some "1 Steckbrief") "Einzahl"
                Expect.equal (factsheetCountText 4) (Some "4 Steckbriefe") "Mehrzahl"

            testCase "die Zeilen zählen die Steckbriefe je Person aus dem Lesemodell, in der Reihenfolge des Servers" <| fun () ->
                Expect.equal (rows |> List.map (fun r -> r.Person.Name, r.Factsheets))
                    [ "Anna Beispiel", 3; "Bruno Muster", 1; "Clara Probe", 0 ]
                    "ein Steckbrief ohne Person zählt bei niemandem"

            testCase "Löschen ist gesperrt, solange mindestens ein Steckbrief auf die Person zeigt" <| fun () ->
                Expect.isTrue (removeBlocked (rowOf anna)) "drei Steckbriefe"
                Expect.isTrue (removeBlocked (rowOf bruno)) "ein Steckbrief"
                Expect.isFalse (removeBlocked (rowOf clara)) "keiner"

            testCase "der Hinweis zum gesperrten Löschen nennt Name und Zahl" <| fun () ->
                Expect.equal (removeBlockedText (rowOf anna))
                    "Anna Beispiel steht an 3 Steckbriefen. Erst dort eine andere Person wählen, dann löschen." "Mehrzahl"
                Expect.equal (removeBlockedText (rowOf bruno))
                    "Bruno Muster steht an 1 Steckbrief. Erst dort eine andere Person wählen, dann löschen." "Einzahl"

            testCase "die Knöpfe heißen nach der Person" <| fun () ->
                Expect.equal (renameLabel "Clara Probe") "Clara Probe umbenennen" "Umbenennen"
                Expect.equal (removeLabel "Clara Probe") "Clara Probe löschen" "Löschen"

            testCase "scheitert eines der beiden Lesen, scheitert die Liste" <| fun () ->
                let ok = loadRowsWith (fun () -> async { return Ok [ anna ] }) (fun () -> async { return Ok factsheets }) |> Async.RunSynchronously
                Expect.equal ok (Ok [ { Person = anna; Factsheets = 3 } ]) "beide gelesen"
                let noPersons =
                    loadRowsWith (fun () -> async { return Error "Personen fehlen" }) (fun () -> failtest "kein Lesemodell ohne Personen")
                    |> Async.RunSynchronously
                Expect.equal noPersons (Error "Personen fehlen") "Personen gescheitert"
                let noOverview =
                    loadRowsWith (fun () -> async { return Ok [ anna ] }) (fun () -> async { return Error "Lesemodell fehlt" })
                    |> Async.RunSynchronously
                Expect.equal noOverview (Error "Lesemodell fehlt") "ohne Zahl keine Liste"
        ]

        testList "Löschen" [
            testCase "ein Tipp auf das gesperrte Löschen zeigt den Hinweis und ruft den Server nicht" <| fun () ->
                let calls = newCalls ()
                let next = step (portsWith calls rows) loaded (Remove anna.Id)
                Expect.isEmpty calls.Removed "kein Aufruf"
                Expect.equal (hintView next)
                    (Some (HintAttention "Anna Beispiel steht an 3 Steckbriefen. Erst dort eine andere Person wählen, dann löschen."))
                    "Hinweis in Gelb"

            testCase "die nächste Aktion nimmt den Hinweis wieder weg" <| fun () ->
                let ports = portsWith (newCalls ()) rows
                let next = [ Remove anna.Id; SetNewName "D" ] |> List.fold (step ports) loaded
                Expect.equal (hintView next) None "weg"

            testCase "Löschen ohne Steckbriefe ruft den Server und zeigt danach den neuen Stand" <| fun () ->
                let calls = newCalls ()
                let without = rows |> List.filter (fun r -> r.Person.Id <> clara.Id)
                let ports = portsWith calls without
                let removing = step ports loaded (Remove clara.Id)
                Expect.equal calls.Removed [ clara.Id ] "ein Aufruf mit Claras Id"
                Expect.equal removing.Removing (Some clara.Id) "läuft"
                let afterAnswer, answer = reloadAnswer ports removing (Removed (Ok ()))
                Expect.equal afterAnswer.Removing None "fertig"
                let shown = step ports afterAnswer answer
                Expect.equal shown.Rows (Success without) "Clara steht nicht mehr da"

            testCase "lehnt der Server das Löschen ab, steht sein Grund da und die Liste wird neu gelesen" <| fun () ->
                let calls = newCalls ()
                let ports = portsWith calls rows
                let removing = step ports loaded (Remove clara.Id)
                let next = step ports removing (Removed (Error "Auf die Person zeigt noch 1 Steckbrief. Erst dort „läuft auf“ ändern."))
                Expect.equal (hintView next)
                    (Some (HintFailed "Auf die Person zeigt noch 1 Steckbrief. Erst dort „läuft auf“ ändern.")) "Grund"
                Expect.equal calls.Loads 1 "neu gelesen"
        ]

        testList "Anlegen" [
            testCase "abgelehnter Name: Fehler am Feld, die Eingabe bleibt" <| fun () ->
                let calls = newCalls ()
                let ports = portsWith calls rows
                let adding = [ SetNewName "Anna Beispiel"; Add ] |> List.fold (step ports) loaded
                Expect.equal calls.Added [ "Anna Beispiel" ] "gesendet"
                let next = step ports adding (Added (Error [ "Diesen Namen hat schon eine andere Person." ]))
                Expect.equal next.NewName "Anna Beispiel" "Eingabe bleibt"
                Expect.equal next.AddErrors [ "Diesen Namen hat schon eine andere Person." ] "am Feld"
                Expect.isFalse next.Adding "frei"
                Expect.equal calls.Loads 0 "kein Neulesen"

            testCase "nach dem Anlegen ist das Feld leer und die neue Person steht in der Liste" <| fun () ->
                let calls = newCalls ()
                let dora = person 4 "Dora Erfunden"
                let withDora = rows @ [ { Person = dora; Factsheets = 0 } ]
                let ports = portsWith calls withDora
                let adding = [ SetNewName "Dora Erfunden"; Add ] |> List.fold (step ports) loaded
                let afterAnswer, answer = reloadAnswer ports adding (Added (Ok dora.Id))
                Expect.equal afterAnswer.NewName "" "Feld leer"
                let shown = step ports afterAnswer answer
                Expect.equal shown.Rows (Success withDora) "neue Person sichtbar"

            testCase "Tippen nimmt den Fehler am Feld weg" <| fun () ->
                let next = step (portsWith (newCalls ()) rows) { loaded with AddErrors = [ "x" ] } (SetNewName "Do")
                Expect.isEmpty next.AddErrors "weg"
        ]

        testList "Umbenennen" [
            testCase "Umbenennen beginnt mit dem heutigen Namen und sendet Id und neuen Namen" <| fun () ->
                let calls = newCalls ()
                let ports = portsWith calls rows
                let started = step ports loaded (StartRename bruno.Id)
                Expect.equal (started.Rename |> Option.map (fun r -> r.Input)) (Some "Bruno Muster") "vorbelegt"
                let saving = [ SetRenameInput "Bruno Neu"; SaveRename ] |> List.fold (step ports) started
                Expect.equal calls.Renamed [ { Id = bruno.Id; Name = "Bruno Neu" } ] "gesendet"
                Expect.isTrue (saving.Rename |> Option.exists (fun r -> r.Saving)) "läuft"

            testCase "abgelehnter neuer Name: Fehler am Feld, die Eingabe bleibt" <| fun () ->
                let ports = portsWith (newCalls ()) rows
                let saving = [ StartRename bruno.Id; SetRenameInput ""; SaveRename ] |> List.fold (step ports) loaded
                let next = step ports saving (Renamed (Error [ "Der Name einer Person hat 1 bis 80 Zeichen." ]))
                Expect.equal next.Rename
                    (Some { PersonId = bruno.Id; Input = ""; Errors = [ "Der Name einer Person hat 1 bis 80 Zeichen." ]; Saving = false })
                    "offen mit Fehler"

            testCase "Abbrechen schließt das Umbenennen ohne Aufruf" <| fun () ->
                let calls = newCalls ()
                let ports = portsWith calls rows
                let next = [ StartRename bruno.Id; SetRenameInput "Egal"; CancelRename ] |> List.fold (step ports) loaded
                Expect.equal next.Rename None "zu"
                Expect.isEmpty calls.Renamed "kein Aufruf"

            testCase "nach dem Umbenennen steht der neue Name in der Liste" <| fun () ->
                let renamed = rows |> List.map (fun r -> if r.Person.Id = bruno.Id then { r with Person = { bruno with Name = "Bruno Neu" } } else r)
                let ports = portsWith (newCalls ()) renamed
                let saving = [ StartRename bruno.Id; SetRenameInput "Bruno Neu"; SaveRename ] |> List.fold (step ports) loaded
                let afterAnswer, answer = reloadAnswer ports saving (Renamed (Ok ()))
                Expect.equal afterAnswer.Rename None "zu"
                let shown = step ports afterAnswer answer
                Expect.equal shown.Rows (Success renamed) "neuer Name sichtbar"
        ]

        testCase "fehlt die Antwort auf ein Schreiben, wird alles frei, der Hinweis steht da und die Liste wird neu gelesen" <| fun () ->
            let calls = newCalls ()
            let ports = portsWith calls rows
            let busy = [ SetNewName "Dora"; Add; Remove clara.Id ] |> List.fold (step ports) loaded
            let next = step ports busy WriteAnswerLost
            Expect.isFalse next.Adding "Anlegen frei"
            Expect.equal next.Removing None "Löschen frei"
            Expect.equal (hintView next) (Some (HintAttention answerMissingText)) "Hinweis"
            Expect.equal calls.Loads 1 "neu gelesen"

        // Doktrin Punkt 20: jede Reihenfolge von Doppeltipps auf Anlegen, Löschen und Speichern ohne Antwort. Das Orakel
        // zählt selbst: je Art höchstens ein Aufruf, solange keine Antwort kam, und das gesperrte Löschen nie.
        testCase "solange keine Antwort kam, geht je Aktion höchstens ein Aufruf raus, in jeder Reihenfolge" <| fun () ->
            let messages = [ Add; Add; Remove clara.Id; Remove clara.Id; Remove anna.Id; SaveRename; SaveRename ]
            let rec permutations (items: Msg list) : Msg list list =
                match items with
                | [] -> [ [] ]
                | _ ->
                    items
                    |> List.mapi (fun i item ->
                        let rest = items |> List.indexed |> List.filter (fun (j, _) -> j <> i) |> List.map snd
                        permutations rest |> List.map (fun p -> item :: p))
                    |> List.concat
                    |> List.distinct
            let start = { loaded with NewName = "Dora"; Rename = Some { PersonId = bruno.Id; Input = "Bruno Neu"; Errors = []; Saving = false } }
            for order in permutations messages do
                let calls = newCalls ()
                let ports = portsWith calls rows
                order |> List.fold (step ports) start |> ignore
                Expect.equal calls.Added [ "Dora" ] $"ein Anlegen: %A{order}"
                Expect.equal calls.Removed [ clara.Id ] $"ein Löschen, Anna nie: %A{order}"
                Expect.equal calls.Renamed [ { Id = bruno.Id; Name = "Bruno Neu" } ] $"ein Umbenennen: %A{order}"

        // Erster Stand lud die Personen in `Settings.State.init`, also beim Start der App auf jeder Seite (Lesemodell der
        // Steckbriefe samt Kategorien und Targets); der Layout-Sweep fand unbeantwortete Aufrufe auf fremden Seiten.
        testCase "die Personen werden beim Betreten der Einstellungen gelesen, nicht beim Start der App" <| fun () ->
            let collect (cmd: Elmish.Cmd<'m>) =
                let collected = ResizeArray<'m>()
                cmd |> List.iter (fun effect -> effect collected.Add)
                List.ofSeq collected
            let _, startCmd = SettingsState.init ()
            Expect.isFalse (collect startCmd |> List.contains (SettingsTypes.PersonsMsg Load)) "nicht beim Start"
            Expect.contains (collect (State.pageLoadCmd Types.Page.Settings)) (State.SettingsMsg (SettingsTypes.PersonsMsg Load))
                "beim Betreten der Einstellungen"

        testCase "eine Aktion in der Karte Personen nimmt die Rückmeldung der Einstellungen weg" <| fun () ->
            let settings, _ = SettingsState.init ()
            let withNote =
                { settings with
                    Feedback = Some (SettingsTypes.CardHead SettingsTypes.LenaSection, SettingsTypes.SettingsNote.Done "Gespeichert") }
            let next, _, _ =
                SettingsState.updateWith SettingsState.livePorts (SettingsTypes.PersonsMsg (SetNewName "D")) withNote
            Expect.equal next.Feedback None "weg"
            Expect.equal next.Persons.NewName "D" "an die Karte weitergereicht"
    ]
