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
          DocumentsUrl = None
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
      mutable Removed: Guid list
      mutable Focused: FocusMove list }

let private newCalls () = { Loads = 0; Added = []; Renamed = []; Removed = []; Focused = [] }

let private never<'T> : Async<'T> = Async.FromContinuations(fun _ -> ())

/// Ports, die sich das Gesendete merken. Die Schreib-Asyncs enden nie (die Antworten schickt der Test), das Lesen
/// liefert `reloaded`.
let private portsWith (calls: Calls) (reloaded: PersonRow list) : PersonsPorts =
    { LoadRows = fun () -> calls.Loads <- calls.Loads + 1; async { return Ok reloaded }
      AddPerson = fun name -> calls.Added <- calls.Added @ [ name ]; never
      RenamePerson = fun rename -> calls.Renamed <- calls.Renamed @ [ rename ]; never
      RemovePerson = fun id -> calls.Removed <- calls.Removed @ [ id ]; never
      Focus = fun move -> calls.Focused <- calls.Focused @ [ move ] }

/// `update` mit Ersatz-Ports. Die Ports werden schon beim Bauen des Cmd aufgerufen, die Cmds laufen hier nicht.
let private step (ports: PersonsPorts) (model: Model) (msg: Msg) : Model =
    let next, _ = updateWith ports msg model
    next

/// `update` und die Effekte seines Cmd ausführen (Fokus), Nachrichten daraus verworfen.
let private stepWithEffects (ports: PersonsPorts) (model: Model) (msg: Msg) : Model =
    let next, cmd = updateWith ports msg model
    cmd |> List.iter (fun effect -> effect ignore)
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
                let next = [ Remove anna.Id; NewNameTyped "D" ] |> List.fold (step ports) loaded
                Expect.equal (hintView next) None "weg"

            // Review zu factsheets-pqk6h: lief gerade ein anderes Löschen, schluckte die Sperre den Tipp, der Grund kam nicht.
            testCase "ein Tipp auf das gesperrte Löschen zeigt den Grund auch, während ein anderes Löschen läuft" <| fun () ->
                let ports = portsWith (newCalls ()) rows
                let next = [ Remove clara.Id; Remove anna.Id ] |> List.fold (step ports) loaded
                Expect.equal (hintView next)
                    (Some (HintAttention "Anna Beispiel steht an 3 Steckbriefen. Erst dort eine andere Person wählen, dann löschen."))
                    "Hinweis in Gelb"
                Expect.equal next.Removing (Some clara.Id) "Claras Löschen läuft weiter"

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
                let adding = [ NewNameTyped "Anna Beispiel"; Add ] |> List.fold (step ports) loaded
                Expect.equal calls.Added [ "Anna Beispiel" ] "gesendet"
                let next = step ports adding (Added (Error [ "Diesen Namen hat schon eine andere Person." ]))
                Expect.equal next.NewName "Anna Beispiel" "Eingabe bleibt"
                Expect.equal next.AddErrors [ "Diesen Namen hat schon eine andere Person." ] "am Feld"
                Expect.equal next.Adding None "frei"
                Expect.equal calls.Loads 0 "kein Neulesen"

            testCase "nach dem Anlegen ist das Feld leer und die neue Person steht in der Liste" <| fun () ->
                let calls = newCalls ()
                let dora = person 4 "Dora Erfunden"
                let withDora = rows @ [ { Person = dora; Factsheets = 0 } ]
                let ports = portsWith calls withDora
                let adding = [ NewNameTyped "Dora Erfunden"; Add ] |> List.fold (step ports) loaded
                let afterAnswer, answer = reloadAnswer ports adding (Added (Ok dora.Id))
                Expect.equal afterAnswer.NewName "" "Feld leer"
                let shown = step ports afterAnswer answer
                Expect.equal shown.Rows (Success withDora) "neue Person sichtbar"

            testCase "Tippen nimmt den Fehler am Feld weg" <| fun () ->
                let next = step (portsWith (newCalls ()) rows) { loaded with AddErrors = [ "x" ] } (NewNameTyped "Do")
                Expect.isEmpty next.AddErrors "weg"
        ]

        testList "Umbenennen" [
            testCase "Umbenennen beginnt mit dem heutigen Namen und sendet Id und neuen Namen" <| fun () ->
                let calls = newCalls ()
                let ports = portsWith calls rows
                let started = step ports loaded (StartRename bruno.Id)
                Expect.equal (started.Rename |> Option.map (fun r -> r.Input)) (Some "Bruno Muster") "vorbelegt"
                let saving = [ RenameInputTyped "Bruno Neu"; SaveRename ] |> List.fold (step ports) started
                Expect.equal calls.Renamed [ { Id = bruno.Id; Name = "Bruno Neu" } ] "gesendet"
                Expect.isTrue (saving.Rename |> Option.exists (fun r -> r.Saving)) "läuft"

            testCase "abgelehnter neuer Name: Fehler am Feld, die Eingabe bleibt" <| fun () ->
                let ports = portsWith (newCalls ()) rows
                let saving = [ StartRename bruno.Id; RenameInputTyped ""; SaveRename ] |> List.fold (step ports) loaded
                let next = step ports saving (Renamed (Error [ "Der Name einer Person hat 1 bis 80 Zeichen." ]))
                Expect.equal next.Rename
                    (Some { PersonId = bruno.Id; Input = ""; Errors = [ "Der Name einer Person hat 1 bis 80 Zeichen." ]; Saving = false })
                    "offen mit Fehler"

            testCase "Abbrechen schließt das Umbenennen ohne Aufruf" <| fun () ->
                let calls = newCalls ()
                let ports = portsWith calls rows
                let next = [ StartRename bruno.Id; RenameInputTyped "Egal"; CancelRename ] |> List.fold (step ports) loaded
                Expect.equal next.Rename None "zu"
                Expect.isEmpty calls.Renamed "kein Aufruf"

            testCase "nach dem Umbenennen steht der neue Name in der Liste" <| fun () ->
                let renamed = rows |> List.map (fun r -> if r.Person.Id = bruno.Id then { r with Person = { bruno with Name = "Bruno Neu" } } else r)
                let ports = portsWith (newCalls ()) renamed
                let saving = [ StartRename bruno.Id; RenameInputTyped "Bruno Neu"; SaveRename ] |> List.fold (step ports) loaded
                let afterAnswer, answer = reloadAnswer ports saving (Renamed (Ok ()))
                Expect.equal afterAnswer.Rename None "zu"
                let shown = step ports afterAnswer answer
                Expect.equal shown.Rows (Success renamed) "neuer Name sichtbar"
        ]

        testList "Eingabe während eines Aufrufs" [
            // Review zu factsheets-pqk6h: während „Hinzufügen“ blieb das Feld offen, die Antwort leerte danach auch den
            // neu getippten Namen (Ok) oder hängte die Fehler an den neuen Text (Error).
            testCase "tippt man während des Anlegens weiter, leert die Antwort das Feld nicht" <| fun () ->
                let ports = portsWith (newCalls ()) rows
                let typedOn = [ NewNameTyped "Dora"; Add; NewNameTyped "Emil" ] |> List.fold (step ports) loaded
                let next = step ports typedOn (Added (Ok (guidOf 4)))
                Expect.equal next.NewName "Emil" "der neue Text bleibt"

            testCase "tippt man während des Anlegens weiter, hängt eine Ablehnung nicht am neuen Text" <| fun () ->
                let ports = portsWith (newCalls ()) rows
                let typedOn = [ NewNameTyped "Anna Beispiel"; Add; NewNameTyped "Emil" ] |> List.fold (step ports) loaded
                let next = step ports typedOn (Added (Error [ "Diesen Namen hat schon eine andere Person." ]))
                Expect.equal next.NewName "Emil" "der neue Text bleibt"
                Expect.isEmpty next.AddErrors "die Ablehnung gilt dem alten Namen"

            // Review zu factsheets-pqk6h: während des Speicherns nahm das Feld weiter Eingaben an, die Antwort schloss
            // danach die Zeile, obwohl der alte Text gespeichert war.
            testCase "während das Umbenennen speichert, nimmt das Feld keine Eingabe an" <| fun () ->
                let ports = portsWith (newCalls ()) rows
                let next =
                    [ StartRename bruno.Id; RenameInputTyped "Bruno Neu"; SaveRename; RenameInputTyped "Bruno Anders" ]
                    |> List.fold (step ports) loaded
                Expect.equal (next.Rename |> Option.map (fun r -> r.Input)) (Some "Bruno Neu") "gesendeter Text bleibt"

            // Review zu factsheets-pqk6h: Abbrechen während des Speicherns schloss die Zeile, die Antwort kam ins Leere.
            testCase "Abbrechen während das Umbenennen speichert, wirkt nicht" <| fun () ->
                let ports = portsWith (newCalls ()) rows
                let next = [ StartRename bruno.Id; SaveRename; CancelRename ] |> List.fold (step ports) loaded
                Expect.isTrue (next.Rename |> Option.exists (fun r -> r.Saving)) "die Zeile bleibt im Speichern"
        ]

        testList "Antwort fehlt" [
            testCase "fehlt die Antwort auf das Anlegen, wird nur das Anlegen frei, der Hinweis steht da und die Liste wird neu gelesen" <| fun () ->
                let calls = newCalls ()
                let ports = portsWith calls rows
                let busy = [ NewNameTyped "Dora"; Add; Remove clara.Id ] |> List.fold (step ports) loaded
                let next = step ports busy (WriteAnswerLost AddWrite)
                Expect.equal next.Adding None "Anlegen frei"
                Expect.equal next.Removing (Some clara.Id) "Claras Löschen läuft weiter"
                Expect.equal (hintView next) (Some (HintAttention answerMissingText)) "Hinweis"
                Expect.equal calls.Loads 1 "neu gelesen"

            // Review zu factsheets-pqk6h: eine verlorene Antwort gab alle Sperren frei, ein zweites Löschen konnte
            // rausgehen, während das erste noch lief.
            testCase "fehlt die Antwort auf das Anlegen, bleibt ein laufendes Löschen gesperrt" <| fun () ->
                let calls = newCalls ()
                let ports = portsWith calls rows
                let busy = [ NewNameTyped "Dora"; Add; Remove clara.Id ] |> List.fold (step ports) loaded
                [ WriteAnswerLost AddWrite; Remove clara.Id ] |> List.fold (step ports) busy |> ignore
                Expect.equal calls.Removed [ clara.Id ] "kein zweites Löschen"

            testCase "fehlt die Antwort auf das Löschen, wird nur dieses Löschen frei" <| fun () ->
                let ports = portsWith (newCalls ()) rows
                let busy = [ NewNameTyped "Dora"; Add; Remove clara.Id ] |> List.fold (step ports) loaded
                let other = step ports busy (WriteAnswerLost (RemoveWrite anna.Id))
                Expect.equal other.Removing (Some clara.Id) "fremde Antwort gibt Claras Löschen nicht frei"
                let next = step ports busy (WriteAnswerLost (RemoveWrite clara.Id))
                Expect.equal next.Removing None "Löschen frei"
                Expect.equal next.Adding (Some "Dora") "Anlegen läuft weiter"

            testCase "nach einer verlorenen Antwort ist das Umbenennen wieder frei" <| fun () ->
                let calls = newCalls ()
                let ports = portsWith calls rows
                let saving = [ StartRename bruno.Id; RenameInputTyped "Bruno Neu"; SaveRename ] |> List.fold (step ports) loaded
                let released = step ports saving (WriteAnswerLost RenameWrite)
                Expect.equal (released.Rename |> Option.map (fun r -> r.Saving, r.Input)) (Some (false, "Bruno Neu")) "offen, frei, Text bleibt"
                let typed = [ RenameInputTyped "Bruno Zwei"; SaveRename ] |> List.fold (step ports) released
                Expect.equal calls.Renamed [ { Id = bruno.Id; Name = "Bruno Neu" }; { Id = bruno.Id; Name = "Bruno Zwei" } ] "zweiter Aufruf"
                Expect.isTrue (typed.Rename |> Option.exists (fun r -> r.Saving)) "speichert wieder"
        ]

        testList "Lesen" [
            testCase "neu lesen lässt eine geladene Liste stehen, ohne „wird geladen“" <| fun () ->
                let calls = newCalls ()
                let next = step (portsWith calls rows) loaded Load
                Expect.equal next.Rows (Success rows) "Liste bleibt"
                Expect.equal calls.Loads 1 "gelesen"

            testCase "das erste Lesen zeigt „wird geladen“" <| fun () ->
                let next = step (portsWith (newCalls ()) rows) init Load
                Expect.equal next.Rows Loading "wird geladen"

            // Review zu factsheets-pqk6h: eine späte Antwort auf ein älteres Lesen überschrieb den neuen Stand, eine
            // gerade gelöschte Person stand wieder da.
            testCase "eine späte Antwort auf ein älteres Lesen zeigt eine gelöschte Person nicht wieder" <| fun () ->
                let without = rows |> List.filter (fun r -> r.Person.Id <> clara.Id)
                let ports = portsWith (newCalls ()) without
                let firstRead, firstAnswer = reloadAnswer ports { init with Rows = Success rows } Load
                let removing = step ports firstRead (Remove clara.Id)
                let afterRemove, secondAnswer = reloadAnswer ports removing (Removed (Ok ()))
                let fresh = step ports afterRemove secondAnswer
                Expect.equal fresh.Rows (Success without) "neuer Stand"
                // Die Antwort auf das erste Lesen kommt zuletzt und trägt noch Clara.
                let stale =
                    match firstAnswer with
                    | Loaded (version, _) -> Loaded (version, Ok rows)
                    | other -> failtest $"erwartet Loaded, war %A{other}"
                let next = step ports fresh stale
                Expect.equal next.Rows (Success without) "Clara bleibt weg"

            testCase "verschwindet die Person beim Lesen, schließt ihr Umbenennen" <| fun () ->
                let without = rows |> List.filter (fun r -> r.Person.Id <> bruno.Id)
                let ports = portsWith (newCalls ()) without
                let started, answer = reloadAnswer ports (step ports loaded (StartRename bruno.Id)) Load
                let next = step ports started answer
                Expect.equal next.Rename None "zu"

            testCase "nach dem Löschen einer Person schließt ihr Umbenennen" <| fun () ->
                let ports = portsWith (newCalls ()) rows
                let next = [ StartRename clara.Id; Remove clara.Id; Removed (Ok ()) ] |> List.fold (step ports) loaded
                Expect.equal next.Rename None "zu"

            testCase "nach dem Löschen einer anderen Person bleibt das Umbenennen offen" <| fun () ->
                let ports = portsWith (newCalls ()) rows
                let next = [ StartRename bruno.Id; Remove clara.Id; Removed (Ok ()) ] |> List.fold (step ports) loaded
                Expect.equal (next.Rename |> Option.map (fun r -> r.PersonId)) (Some bruno.Id) "offen"
        ]

        testList "Fokus" [
            testCase "nach dem Löschen geht der Fokus auf das ✕ der nächsten Zeile, sonst der vorigen, sonst ins Feld" <| fun () ->
                Expect.equal (focusAfterRemove rows anna.Id) (FocusRemoveButton bruno.Id) "nächste"
                Expect.equal (focusAfterRemove rows bruno.Id) (FocusRemoveButton clara.Id) "nächste in der Mitte"
                Expect.equal (focusAfterRemove rows clara.Id) (FocusRemoveButton bruno.Id) "letzte: die vorige"
                Expect.equal (focusAfterRemove [ rowOf clara ] clara.Id) FocusNewName "keine Zeile mehr: Feld „Neue Person“"

            testCase "nach dem Löschen wandert der Fokus vom ✕ der gelöschten Zeile weiter" <| fun () ->
                let calls = newCalls ()
                let ports = portsWith calls rows
                [ Remove clara.Id; Removed (Ok ()) ] |> List.fold (stepWithEffects ports) loaded |> ignore
                Expect.equal calls.Focused [ { Target = FocusRemoveButton bruno.Id; From = Some (FocusRemoveButton clara.Id) } ] "auf Brunos ✕"

            testCase "ein abgelehntes Löschen bewegt den Fokus nicht" <| fun () ->
                let calls = newCalls ()
                let ports = portsWith calls rows
                [ Remove clara.Id; Removed (Error "nein") ] |> List.fold (stepWithEffects ports) loaded |> ignore
                Expect.isEmpty calls.Focused "bleibt"

            testCase "nach Abbrechen und nach gelungenem Umbenennen geht der Fokus auf den Stift derselben Zeile" <| fun () ->
                let cancelCalls = newCalls ()
                let cancelPorts = portsWith cancelCalls rows
                [ StartRename bruno.Id; CancelRename ] |> List.fold (stepWithEffects cancelPorts) loaded |> ignore
                Expect.equal cancelCalls.Focused [ { Target = FocusRenameButton bruno.Id; From = None } ] "Abbrechen"
                let saveCalls = newCalls ()
                let savePorts = portsWith saveCalls rows
                [ StartRename bruno.Id; SaveRename; Renamed (Ok ()) ] |> List.fold (stepWithEffects savePorts) loaded |> ignore
                Expect.equal saveCalls.Focused [ { Target = FocusRenameButton bruno.Id; From = None } ] "Speichern"

            testCase "ein abgelehnter Name lässt den Fokus im Feld" <| fun () ->
                let calls = newCalls ()
                let ports = portsWith calls rows
                [ StartRename bruno.Id; SaveRename; Renamed (Error [ "x" ]) ] |> List.fold (stepWithEffects ports) loaded |> ignore
                Expect.isEmpty calls.Focused "bleibt im Feld"
        ]

        testCase "der Hinweis zum gesperrten Löschen gehört zum Knopf der Person, solange er steht" <| fun () ->
            let ports = portsWith (newCalls ()) rows
            let hinted = step ports loaded (Remove anna.Id)
            Expect.equal (hintedPerson hinted) (Some anna.Id) "Annas Knopf"
            Expect.equal (hintedPerson (step ports hinted (NewNameTyped "D"))) None "weg mit dem Hinweis"
            Expect.equal (hintedPerson { loaded with Hint = Some AnswerMissing }) None "fremder Hinweis"

        // Doktrin Punkt 20: Reihenfolgen von Doppeltipps und verlorenen Antworten durch das echte `update`. Das Orakel
        // führt je Art selbst Buch, ob ein Aufruf offen ist, und zählt so die erwarteten Aufrufe. Alle Reihenfolgen aller
        // Nachrichten zusammen wären rund fünf Millionen; die Sperren der drei Arten teilen keinen Zustand. Deshalb eine
        // Aufzählung über alle Arten ohne verlorene Antworten und je Art eine mit den verlorenen Antworten aller Arten
        // (eine fremde darf die eigene Sperre nicht lösen).
        testList "solange keine Antwort kam, geht je Aktion höchstens ein Aufruf raus, in jeder Reihenfolge" [
            let start =
                { loaded with NewName = "Dora"; Rename = Some { PersonId = bruno.Id; Input = "Bruno Neu"; Errors = []; Saving = false } }

            /// Alle verschiedenen Reihenfolgen einer Liste mit Wiederholungen.
            let rec orders (items: Msg list) : Msg list seq =
                match items with
                | [] -> Seq.singleton []
                | _ ->
                    seq {
                        for item in List.distinct items do
                            let index = items |> List.findIndex ((=) item)
                            let rest = items |> List.removeAt index
                            for tail in orders rest do
                                yield item :: tail
                    }

            /// Das Orakel: welche Aufrufe nach dieser Reihenfolge rausgegangen sein müssen.
            let expected (order: Msg list) =
                let mutable adding = false
                let mutable removing: Guid option = None
                let mutable rename: string option = Some "Bruno Neu"
                let mutable saving = false
                let added = ResizeArray<string>()
                let removed = ResizeArray<Guid>()
                let renamed = ResizeArray<PersonRename>()
                for msg in order do
                    match msg with
                    | Add when not adding ->
                        adding <- true
                        added.Add "Dora"
                    | Remove id when id = clara.Id && removing.IsNone ->
                        removing <- Some id
                        removed.Add id
                    | SaveRename when rename.IsSome && not saving ->
                        saving <- true
                        renamed.Add { Id = bruno.Id; Name = rename.Value }
                    | StartRename _ when not saving -> rename <- Some "Bruno Muster"
                    | CancelRename when not saving -> rename <- None
                    | WriteAnswerLost AddWrite -> adding <- false
                    | WriteAnswerLost RenameWrite -> saving <- false
                    | WriteAnswerLost (RemoveWrite id) when removing = Some id -> removing <- None
                    | _ -> ()
                List.ofSeq added, List.ofSeq removed, List.ofSeq renamed

            let enumerate (name: string) (messages: Msg list) =
                testCase name <| fun () ->
                    let mutable count = 0
                    for order in orders messages do
                        count <- count + 1
                        let calls = newCalls ()
                        let ports = portsWith calls rows
                        order |> List.fold (step ports) start |> ignore
                        let expectedCalls = expected order
                        // Der Text mit der Reihenfolge entsteht nur bei einem Fehler (`%A` je Reihenfolge kostet zu viel Zeit).
                        if (calls.Added, calls.Removed, calls.Renamed) <> expectedCalls then
                            failtest $"Aufrufe (Anlegen, Löschen, Umbenennen) %A{(calls.Added, calls.Removed, calls.Renamed)}, erwartet %A{expectedCalls}: %A{order}"
                    Expect.isGreaterThan count 0 "Reihenfolgen geprüft"

            let lostAll = [ WriteAnswerLost AddWrite; WriteAnswerLost RenameWrite; WriteAnswerLost (RemoveWrite clara.Id) ]

            enumerate "über alle Arten, mit Umbenennen beginnen und abbrechen"
                [ Add; Add; Remove clara.Id; Remove clara.Id; Remove anna.Id; SaveRename; SaveRename; StartRename bruno.Id; CancelRename ]
            enumerate "Anlegen mit verlorenen Antworten" ([ Add; Add; Add ] @ lostAll)
            enumerate "Umbenennen mit verlorenen Antworten" ([ SaveRename; SaveRename; StartRename bruno.Id; CancelRename ] @ lostAll)
            enumerate "Löschen mit verlorenen Antworten"
                ([ Remove clara.Id; Remove clara.Id; Remove anna.Id; WriteAnswerLost (RemoveWrite anna.Id) ] @ lostAll)
        ]

        testCase "die Karte Personen ruft die Ports aus SettingsPorts" <| fun () ->
            let calls = newCalls ()
            let ports = { SettingsState.livePorts with Persons = portsWith calls rows }
            let settings, _ = SettingsState.init ()
            SettingsState.updateWith ports (SettingsTypes.PersonsMsg Load) settings |> ignore
            Expect.equal calls.Loads 1 "gelesen über die Ports der Einstellungen"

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
                SettingsState.updateWith SettingsState.livePorts (SettingsTypes.PersonsMsg (NewNameTyped "D")) withNote
            Expect.equal next.Feedback None "weg"
            Expect.equal next.Persons.NewName "D" "an die Karte weitergereicht"
    ]
