module CategoryAdminClientTests

// Die Seite Kategorien im Client (budgeting-pscgb): echtes `update` unter .NET. Die Cmds mit `Api` werden nicht
// ausgeführt, gezählt wird nur, ob ein Cmd entsteht.

open System
open Expecto
open Shared.Budgeting
open Types
open Components.Budget.Categories

let private alltag = Guid.Parse "11111111-0000-0000-0000-000000000001"
let private kinder = Guid.Parse "11111111-0000-0000-0000-000000000002"
let private drogerie = Guid.Parse "22222222-0000-0000-0000-000000000002"
let private tiere = Guid.Parse "11111111-0000-0000-0000-000000000009"

let private groups : ManagedCategoryGroup list =
    [ { Id = alltag; Name = "Alltag"; Active = true; Categories = [ { Id = drogerie; Name = "Drogerie"; Active = true } ] }
      { Id = kinder; Name = "Kinder"; Active = true; Categories = [] } ]

let private loaded : Model = { init () with Groups = Success groups }

/// Die einzeln deaktivierten Kategorien im Abschnitt Deaktiviert, mit ihrer Gruppe.
let private inactiveCategories (groups: ManagedCategoryGroup list) : (ManagedCategoryGroup * ManagedCategory) list =
    inactiveEntries groups |> List.choose (function InactiveCategory (g, c) -> Some (g, c) | InactiveGroup _ -> None)

let private step (model: Model) (msg: Msg) = update msg model
let private model' (m, _, _) = m
let private run (start: Model) (msgs: Msg list) : Model = msgs |> List.fold (fun m msg -> model' (update msg m)) start

/// Wie `Expect.equal`, die Meldung entsteht erst beim Fehlschlag (die Orakel prüfen Tausende Folgen).
let private expectSame (actual: 'a) (expected: 'a) (message: unit -> string) =
    if actual <> expected then failtestf "%s\nerwartet: %A\nbekam: %A" (message ()) expected actual

/// Alle Folgen der Länge 1 bis `n` aus `alphabet`.
let rec private sequences (alphabet: 'a list) (n: int) : 'a list list =
    if n = 0 then [ [] ]
    else
        let shorter = sequences alphabet (n - 1)
        shorter @ [ for s in shorter do if s.Length = n - 1 then for a in alphabet do s @ [ a ] ]
        |> List.distinct
        |> List.filter (fun s -> not s.IsEmpty)

[<Tests>]
let tests =
    testList "Kategorien verwalten im Client" [
        // Doktrin Punkt 20: alle Folgen aus Eingaben und Antworten gegen ein eigenes Orakel. Eine Antwort gibt die
        // Sperre nur frei, wenn das Formular auf genau sie wartet; fremde Antworten ändern das Formular nicht.
        testCase "Speichern und Schließen sind gesperrt, bis die eigene Antwort kommt, in jeder Reihenfolge" <| fun () ->
            let forms =
                [ run loaded [ NewCategory; NameChanged "Haustier" ]
                  run loaded [ EditCategory drogerie; NameChanged "Bad" ]
                  run loaded [ EditGroup kinder; NameChanged "Familie" ]
                  run loaded [ NewCategory; GroupChosen NewGroupChoice; NameChanged "Tiere" ]
                  // budgeting-sn2sn: Deaktivieren aus dem Formular sperrt ebenso.
                  run loaded [ EditCategory drogerie; ActiveToggled false ]
                  // budgeting-nyx75: Gruppe deaktivieren, allein und zusammen mit einem neuen Namen.
                  run loaded [ EditGroup kinder; ActiveToggled false ]
                  run loaded [ EditGroup kinder; ActiveToggled false; NameChanged "Familie" ] ]
            let answers =
                [ CategorySaved (Ok drogerie); CategorySaved (Error (SaveRefused "x"))
                  GroupSaved ("Tiere", Ok tiere); GroupSaved ("Tiere", Error (SaveRefused "x"))
                  ActiveSaved (Ok ()); ActiveSaved (Error (SaveRefused "x"))
                  GroupActiveSaved (Ok ()); GroupActiveSaved (Error (SaveRefused "x")) ]
            let inputs =
                [ Save; CloseForm; NameChanged "X"; GroupChosen (string kinder); GroupChosen NewGroupChoice; ActiveToggled true; ActiveToggled false ]
            // Welcher Aufruf geht beim Speichern hinaus, und kehrt eine neue Gruppe ins Kategorie-Formular zurück?
            let callOf (editor: Editor) =
                match editor with
                | EditingCategory { CategoryId = Some _; Active = a; WasActive = w } when a <> w -> SavingActive
                | EditingCategory _ -> SavingCategory
                | EditingGroup { GroupId = Some _; Active = a; WasActive = w } when a <> w -> SavingGroupActive
                | EditingGroup _ -> SavingGroup
            let fieldsDiffer (editor: Editor) =
                match editor with
                | EditingCategory { CategoryId = Some id; Name = name; GroupId = groupId } ->
                    groups |> List.exists (fun g -> g.Categories |> List.exists (fun c -> c.Id = id && (c.Name <> name.Trim() || Some g.Id <> groupId)))
                | EditingGroup { GroupId = Some id; Name = name } -> groups |> List.exists (fun g -> g.Id = id && g.Name <> name.Trim())
                | _ -> true
            for start in forms do
                for msgs in sequences (Save :: answers @ inputs) 3 do
                    // Orakel ohne den getesteten Code: offen, wartet auf welchen Aufruf, mit welchem Formular.
                    let mutable isOpen, awaiting, sentEditor = true, None, None
                    let mutable model = start
                    for msg in Save :: msgs do
                        let before = model.Form
                        let editor = before |> Option.map (fun f -> f.Editor)
                        let mutable expectSend = false
                        match msg, awaiting with
                        | Save, None when isOpen ->
                            awaiting <- Some (callOf editor.Value)
                            sentEditor <- editor
                            expectSend <- true
                        | CloseForm, None when isOpen ->
                            match editor with
                            | Some (EditingGroup { ReturnTo = Some _ }) -> ()
                            | _ -> isOpen <- false
                        | CategorySaved (Ok _), Some SavingCategory ->
                            isOpen <- false
                            awaiting <- None
                        | GroupSaved (_, Ok _), Some SavingGroup ->
                            match sentEditor with
                            | Some (EditingGroup { ReturnTo = Some _ }) -> ()
                            | _ -> isOpen <- false
                            awaiting <- None
                        | ActiveSaved (Ok ()), Some SavingActive ->
                            if fieldsDiffer sentEditor.Value then
                                awaiting <- Some SavingCategory
                            else
                                isOpen <- false
                                awaiting <- None
                        | GroupActiveSaved (Ok ()), Some SavingGroupActive ->
                            if fieldsDiffer sentEditor.Value then
                                awaiting <- Some SavingGroup
                            else
                                isOpen <- false
                                awaiting <- None
                        | CategorySaved (Error _), Some SavingCategory
                        | GroupSaved (_, Error _), Some SavingGroup
                        | ActiveSaved (Error _), Some SavingActive
                        | GroupActiveSaved (Error _), Some SavingGroupActive -> awaiting <- None
                        | _ -> ()
                        let next, cmd, _ = update msg model
                        model <- next
                        let way () = $"{msgs}, bei {msg}"
                        if msg = Save then expectSame (not cmd.IsEmpty) expectSend (fun () -> $"Aufruf beim Speichern: {way ()}")
                        expectSame model.Form.IsSome isOpen (fun () -> $"offen oder zu: {way ()}")
                        expectSame (model.Form |> Option.bind (fun f -> f.Saving)) awaiting (fun () -> $"Sperre: {way ()}")
                        // Solange gewartet wird, ändert nur die eigene Antwort das Formular.
                        match before with
                        | Some { Saving = Some call } when awaiting = Some call ->
                            expectSame model.Form before (fun () -> $"Formular unverändert: {way ()}")
                        | _ -> ()

        testCase "ein Fehler des Servers bleibt im Formular, die Liste bleibt, eine Eingabe nimmt ihn weg" <| fun () ->
            let saving = run loaded [ NewCategory; NameChanged "Drogerie"; Save ]
            let failed, cmd, external = update (CategorySaved (Error (SaveRefused "In der Gruppe Alltag gibt es schon eine Kategorie Drogerie."))) saving
            Expect.isEmpty cmd "kein Neuladen"
            Expect.equal external NoOp "kein Toast"
            Expect.equal failed.Groups loaded.Groups "Liste unverändert"
            Expect.equal failed.Form.Value.Error (Some (SaveRefused "In der Gruppe Alltag gibt es schon eine Kategorie Drogerie.")) "Meldung im Formular"
            Expect.isFalse failed.Form.Value.IsSaving "wieder bedienbar"
            Expect.isNone (model' (update (NameChanged "Bad") failed)).Form.Value.Error "Eingabe nimmt die Meldung weg"
            let groupFailed = run loaded [ EditGroup kinder; NameChanged "Alltag"; Save; GroupSaved ("Alltag", Error (SaveRefused "Eine Gruppe Alltag gibt es schon.")) ]
            Expect.equal groupFailed.Form.Value.Error (Some (SaveRefused "Eine Gruppe Alltag gibt es schon.")) "auch im Gruppen-Formular"
            Expect.equal groupFailed.Groups loaded.Groups "Liste unverändert"

        // budgeting-wnkgj: danach richten sich roter Rand und `aria-invalid` des Felds.
        testCase "Das Feld Name ist nur nach einer Ablehnung von Name oder Gruppe ungültig, bis zur nächsten Eingabe" <| fun () ->
            let nameError (msgs: Msg list) = (run loaded msgs).Form |> Option.bind nameErrorOf
            let refused = Error (SaveRefused "Den Namen gibt es schon.")
            let lost = Error (SaveLost "keine Verbindung zum Server")
            let newCategory = [ NewCategory; NameChanged "Drogerie"; Save ]
            let editGroup = [ EditGroup kinder; NameChanged "Alltag"; Save ]
            Expect.isNone (nameError newCategory) "vor der Antwort"
            for name, msgs, answer in [ "Kategorie", newCategory, CategorySaved; "Gruppe", editGroup, (fun r -> GroupSaved ("Alltag", r)) ] do
                Expect.equal (nameError (msgs @ [ answer refused ])) (Some "Den Namen gibt es schon.") $"{name}: abgelehnt"
                Expect.isNone (nameError (msgs @ [ answer refused; NameChanged "Bad" ])) $"{name}: nach der nächsten Eingabe"
                Expect.isNone (nameError (msgs @ [ answer lost ])) $"{name}: fehlt nur die Antwort, ist der Name nicht falsch"
            Expect.isNone (nameError [ EditCategory drogerie; ActiveToggled false; Save; ActiveSaved refused ]) "Aktiv der Kategorie abgelehnt: der Satz steht am Schalter"
            Expect.isNone (nameError [ EditGroup kinder; ActiveToggled false; Save; GroupActiveSaved refused ]) "Aktiv der Gruppe abgelehnt: der Satz steht am Schalter"

        testCase "Neue Gruppe im Auswahlfeld öffnet das Gruppen-Formular und kehrt mit der neuen Gruppe zurück" <| fun () ->
            let inGroupForm = run loaded [ NewCategory; NameChanged "Haustier"; GroupChosen NewGroupChoice ]
            match inGroupForm.Form with
            | Some { Editor = EditingGroup { GroupId = None; ReturnTo = Some { Name = "Haustier" } } } -> ()
            | other -> failtestf "Gruppen-Formular erwartet, bekam %A" other
            let back, cmd, external = update (GroupSaved ("Tiere", Ok tiere)) (run inGroupForm [ NameChanged "Tiere"; Save ])
            Expect.equal back.Form.Value.Editor (EditingCategory { CategoryId = None; Name = "Haustier"; GroupId = Some tiere; Active = true; WasActive = true }) "zurück mit neuer Gruppe"
            Expect.isTrue (match back.Groups with Success gs -> gs |> List.exists (fun g -> g.Id = tiere && g.Name = "Tiere") | _ -> false) "die Gruppe steht im Auswahlfeld"
            Expect.isNonEmpty cmd "die Liste lädt still neu"
            Expect.equal external NoOp "kein Toast"
            Expect.equal (back.Mark, back.MarkLit) (Some GroupFieldLit, true) "das Feld Gruppe leuchtet"
            let cancelled = run inGroupForm [ CloseForm ]
            Expect.equal cancelled.Form.Value.Editor (EditingCategory { CategoryId = None; Name = "Haustier"; GroupId = Some alltag; Active = true; WasActive = true }) "Abbrechen kehrt unverändert zurück"

        testCase "gespeichert: das Formular schließt, die Zeile leuchtet ohne Text, eine späte Antwort ohne Formular wird ein Toast" <| fun () ->
            let saved, cmd, external = update (CategorySaved (Ok drogerie)) (run loaded [ EditCategory drogerie; NameChanged "Bad"; Save ])
            Expect.isNone saved.Form "zu"
            Expect.isNonEmpty cmd "Neuladen"
            Expect.equal external NoOp "kein Toast"
            Expect.equal (saved.Mark, saved.MarkLit) (Some (CategoryLit drogerie), true) "die Zeile leuchtet"
            Expect.equal (match saved.Groups with Success gs -> gs |> List.collect (fun g -> g.Categories) |> List.map (fun c -> c.Name) | _ -> []) [ "Bad" ] "neuer Name gleich in der Liste"
            let haustier = Guid.NewGuid()
            let created = run loaded [ NewCategory; NameChanged " Haustier "; GroupChosen (string kinder); Save ]
            let added, _, toast = update (CategorySaved (Ok haustier)) created
            Expect.equal toast NoOp "kein Toast"
            Expect.equal added.Mark (Some (CategoryLit haustier)) "die neue Zeile leuchtet"
            match added.Groups with
            | Success gs ->
                Expect.equal (gs |> List.find (fun g -> g.Id = kinder)).Categories [ { Id = haustier; Name = "Haustier"; Active = true } ] "steht gleich in ihrer Gruppe"
            | other -> failtestf "Liste erwartet, bekam %A" other
            // Schließen ist während des Speicherns gesperrt; ohne Formular ist man nur nach "Zurück".
            let closed = run loaded [ NewCategory; NameChanged "Haustier"; Save; Leave ]
            let _, _, late = update (CategorySaved (Error (SaveRefused "YNAB hat abgelehnt"))) closed
            Expect.equal late (ShowToast ("Nicht gespeichert: YNAB hat abgelehnt", ToastError)) "Fehler ohne Formular"

        // infrastructure-wk8wp. Bug: Ein Abbruch stand rot als „Nicht gespeichert: …“, obwohl der Ausgang offen ist.
        testCase "bricht ein Speichern ab, ist der Ausgang offen: gelb, im Formular und nach „Zurück“ mit ganzem Satz" <| fun () ->
            let lost = SaveLost "Die Antwort des Servers ließ sich nicht lesen. BB neu laden."
            let sentence = "Ob gespeichert wurde, ist unklar: Die Antwort des Servers ließ sich nicht lesen. BB neu laden. Der Stand wird gleich neu gelesen."
            let away = run loaded [ NewCategory; NameChanged "Haustier"; Save; Leave ]
            for msg in [ CategorySaved (Error lost); GroupSaved ("Tiere", Error lost); ActiveSaved (Error lost); GroupActiveSaved (Error lost) ] do
                let _, cmd, external = update msg away
                Expect.equal external (ShowToast (sentence, ToastWarning)) $"{msg}: gelbe Meldung"
                Expect.isNonEmpty cmd $"{msg}: die Liste lädt still neu"
            // Hat der Server doch gespeichert, stünde sonst der alte Stand in der Liste, und eine neue Gruppe fehlte in der Auswahl.
            for name, form, msg in
                [ "Kategorie", [ EditCategory drogerie; NameChanged "Bad"; Save ], CategorySaved (Error lost)
                  "Kategorie aktiv", [ EditCategory drogerie; ActiveToggled false; Save ], ActiveSaved (Error lost)
                  "Gruppe", [ EditGroup kinder; NameChanged "Kids"; Save ], GroupSaved ("Kids", Error lost)
                  "Gruppe aktiv", [ EditGroup kinder; ActiveToggled false; Save ], GroupActiveSaved (Error lost) ] do
                let after, cmd, _ = update msg (run loaded form)
                Expect.equal (after.Form |> Option.bind (fun f -> f.Error)) (Some lost) $"{name}: im Formular"
                Expect.isNonEmpty cmd $"{name}: die Liste lädt still neu"
            let _, refusedCmd, _ = update (CategorySaved (Error (SaveRefused "nein"))) (run loaded [ EditCategory drogerie; NameChanged "Bad"; Save ])
            Expect.isEmpty refusedCmd "eine Ablehnung ändert nichts, kein Neuladen"
            let inForm = model' (update (CategorySaved (Error lost)) (run loaded [ EditCategory drogerie; NameChanged "Bad"; Save ]))
            Expect.equal inForm.Form.Value.Error (Some lost) "im Formular"
            Expect.isFalse inForm.Form.Value.IsSaving "wieder frei"
            Expect.equal (formFailureText lost) sentence "Text im Formular"
            Expect.equal (formFailureText (SaveRefused "doppelt")) "doppelt" "die Ablehnung am Feld ohne Vorsatz"
            Expect.equal (orderFailureText (SaveLost "weg")) "Ob die Reihenfolge gespeichert ist, ist unklar: weg. Der Stand wird gleich neu gelesen." "Reihenfolge"
            Expect.equal (reactivateFailureText (SaveLost "weg")) "Ob aktiviert wurde, ist unklar: weg. Der Stand wird gleich neu gelesen." "Aktivieren"
            Expect.equal (orderFailureText (SaveRefused "nein"), reactivateFailureText (SaveRefused "nein")) ("Reihenfolge nicht gespeichert: nein", "Nicht aktiviert: nein") "Ablehnungen"

        testCase "die Antwort des Servers kommt als Ablehnung an, ein Abbruch als offener Ausgang" <| fun () ->
            let answered (call: unit -> Async<Result<unit, string>>) (expected: Result<unit, SaveFailure>) =
                Tests.CmdTiming.expectAfter 0 (ActiveSaved expected) (saveCmdWith call () ActiveSaved)
            answered (fun () -> async { return Ok () }) (Ok ())
            answered (fun () -> async { return Error "nein" }) (Error (SaveRefused "nein"))
            answered (fun () -> async { return failwith "raw" }) (Error (SaveLost "Die Antwort des Servers ließ sich nicht lesen. BB neu laden."))

        testCase "eine überholte Antwort beim Laden ersetzt nichts, ein Fehler beim stillen Neuladen lässt die Liste" <| fun () ->
            let entered = model' (update Entered loaded)
            let stale = model' (update (Loaded (entered.Generation - 1, Ok [])) entered)
            Expect.equal stale.Groups Loading "überholt"
            let reloadFailed, _, warn = update (Reloaded (loaded.Generation, Error "weg")) loaded
            Expect.equal reloadFailed.Groups loaded.Groups "Liste bleibt"
            Expect.equal warn NoOp "kein Toast"
            Expect.equal reloadFailed.Stale (Some { Reason = "weg"; Rereading = false }) "Hinweis auf der Seite"

        testCase "ohne Gruppe ist Speichern gesperrt" <| fun () ->
            let empty = run { init () with Groups = Success [] } [ NewCategory; NameChanged "Haustier" ]
            Expect.isFalse (canSave empty.Form.Value) "keine Gruppe"
            let _, cmd, _ = update Save empty
            Expect.isEmpty cmd "nichts gesendet"

        testCase "Kategorien verwalten auf der Budget-Seite führt zur Seite Kategorien" <| fun () ->
            let budget = Components.Budget.State.init ()
            let _, _, external = Components.Budget.State.update Components.Budget.Types.OpenCategoryAdmin budget
            Expect.equal external Components.Budget.Types.ShowCategoryAdmin "Sprung"
            Expect.equal (Routing.parseUrl [ "budget"; "categories" ]) BudgetCategories "Route"
            Expect.equal (Routing.toUrlSegments BudgetCategories) [ "budget"; "categories" ] "Rückweg"
    
        // ---------------- budgeting-sn2sn: Deaktivieren und Reihenfolge ----------------

        testCase "Deaktivieren im Formular: zuerst BB, dann zu, die Kategorie wandert in Deaktiviert, mit Hinweis auf YNAB" <| fun () ->
            let toggled = run loaded [ EditCategory drogerie; ActiveToggled false ]
            let saving, cmd, _ = update Save toggled
            Expect.isNonEmpty cmd "sendet"
            Expect.isTrue saving.Form.Value.IsSaving "läuft"
            let done', reload, toast = update (ActiveSaved (Ok ())) saving
            Expect.isNone done'.Form "zu"
            Expect.isNonEmpty reload "lädt still neu"
            Expect.equal toast NoOp "kein Toast"
            Expect.equal (done'.Mark, done'.MarkLit, done'.InactiveOpen) (Some (Deactivated drogerie), true, true) "leuchtet im aufgeklappten Bereich"
            match done'.Groups with
            | Success gs ->
                Expect.isEmpty (activeCategories (gs |> List.find (fun g -> g.Id = alltag))) "nicht mehr in der Karte"
                Expect.equal (inactiveCategories gs |> List.map (fun (g, c) -> g.Name, c.Name)) [ "Alltag", "Drogerie" ] "im Abschnitt"
            | other -> failtestf "Liste erwartet, bekam %A" other

        testCase "Deaktivieren und Umbenennen: erst BB, dann YNAB, am Ende der Hinweis auf YNAB" <| fun () ->
            let saving = run loaded [ EditCategory drogerie; ActiveToggled false; NameChanged "Bad"; Save ]
            let between, cmd, external = update (ActiveSaved (Ok ())) saving
            Expect.isNonEmpty cmd "jetzt Name nach YNAB"
            Expect.equal external NoOp "noch kein Toast"
            Expect.isTrue between.Form.Value.IsSaving "läuft weiter"
            let after, _, toast = update (CategorySaved (Ok drogerie)) between
            Expect.equal toast NoOp "kein Toast"
            Expect.equal (after.Mark, after.InactiveOpen) (Some (Deactivated drogerie), true) "im Bereich Deaktiviert mit dem Satz"

        testCase "abgelehntes Deaktivieren: die Meldung mit Betrag bleibt im Formular, nichts ändert sich" <| fun () ->
            let saving = run loaded [ EditCategory drogerie; ActiveToggled false; Save ]
            let message = "Drogerie hat noch 24,50 €. Erst verschieben, dann deaktivieren."
            let failed, cmd, external = update (ActiveSaved (Error (SaveRefused message))) saving
            Expect.isEmpty cmd "kein weiterer Aufruf"
            Expect.equal external NoOp "kein Toast"
            Expect.equal failed.Form.Value.Error (Some (SaveRefused message)) "im Formular"
            Expect.isFalse failed.Form.Value.IsSaving "wieder bedienbar"
            Expect.equal failed.Groups loaded.Groups "Liste unverändert"

        testCase "eine neue Kategorie hat keinen Schalter Aktiv" <| fun () ->
            let created = run loaded [ NewCategory; ActiveToggled false ]
            match created.Form.Value.Editor with
            | EditingCategory editor -> Expect.isTrue editor.Active "bleibt aktiv"
            | other -> failtestf "Kategorie-Formular erwartet, bekam %A" other

        testCase "Pfeile: am Rand nichts, sonst neue Reihenfolge sofort und an BB, deaktivierte bleiben dahinter" <| fun () ->
            let a, b, c, off = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            let start =
                { init () with
                    Groups =
                        Success
                            [ { Id = alltag
                                Name = "Alltag"
                                Active = true
                                Categories =
                                  [ { Id = a; Name = "A"; Active = true }
                                    { Id = off; Name = "Aus"; Active = false }
                                    { Id = b; Name = "B"; Active = true }
                                    { Id = c; Name = "C"; Active = true } ] } ] }
            let order (m: Model) = match m.Groups with Success [ g ] -> g.Categories |> List.map (fun x -> x.Id) | _ -> []
            let top, topCmd, _ = update (MoveCategory (a, StepUp)) start
            Expect.isEmpty topCmd "oben hoch sendet nichts"
            Expect.equal top start "oben hoch ändert nichts"
            let bottom, bottomCmd, _ = update (MoveCategory (c, StepDown)) start
            Expect.isEmpty bottomCmd "unten runter sendet nichts"
            Expect.equal bottom start "unten runter ändert nichts"
            let moved, cmd, _ = update (MoveCategory (b, StepUp)) start
            Expect.isNonEmpty cmd "an BB"
            Expect.equal (order moved) [ b; a; c; off ] "B vor A, die deaktivierte am Ende"
            Expect.equal (movedOrder StepDown a (match start.Groups with Success [ g ] -> g | _ -> failwith "Gruppe")) (Some [ b; a; c; off ]) "Auftrag"
            let failed, reload, toast = update (OrderSaved (alltag, Error (SaveRefused "weg"))) moved
            Expect.isNonEmpty reload "lädt den Stand neu"
            Expect.equal toast NoOp "kein Toast"
            Expect.equal (failed.Mark, failed.MarkLit) (Some (OrderFailed (alltag, SaveRefused "weg")), false) "rot unter dem Kopf der Gruppe"
            Expect.equal (order failed) (order moved) "bis zum Neuladen bleibt die Liste"

        testCase "am PC verschiebt Alt mit Pfeil hoch oder runter, ohne Alt nicht" <| fun () ->
            Expect.equal (moveKey "ArrowUp" true) (Some StepUp) "hoch"
            Expect.equal (moveKey "ArrowDown" true) (Some StepDown) "runter"
            Expect.isNone (moveKey "ArrowUp" false) "ohne Alt"
            Expect.isNone (moveKey "Enter" true) "andere Taste"

        testCase "Aktivieren im Abschnitt Deaktiviert: sofort zurück in der Karte, an BB, Rückmeldung wie im Prototyp" <| fun () ->
            let withOff =
                { init () with Groups = Success [ { Id = alltag; Name = "Alltag"; Active = true; Categories = [ { Id = drogerie; Name = "Drogerie"; Active = false } ] } ] }
            let opened = model' (update ToggleInactive withOff)
            Expect.isTrue opened.InactiveOpen "aufgeklappt"
            let active, cmd, _ = update (Reactivate drogerie) opened
            Expect.isNonEmpty cmd "an BB"
            Expect.isEmpty (match active.Groups with Success gs -> inactiveCategories gs | _ -> []) "nicht mehr deaktiviert"
            let back, reload, toast = update (Reactivated (drogerie, Ok ())) active
            Expect.isNonEmpty reload "lädt still neu"
            Expect.equal toast NoOp "kein Toast"
            Expect.equal (back.Mark, back.MarkLit) (Some (CategoryLit drogerie), true) "die Zeile leuchtet in ihrer Gruppe"
            let failed, _, failedToast = update (Reactivated (drogerie, Error (SaveRefused "weg"))) active
            Expect.equal failedToast NoOp "kein Toast"
            Expect.equal failed.Mark (Some (ReactivateFailed (drogerie, SaveRefused "weg"))) "rot an der Zeile"
            Expect.equal (match failed.Groups with Success gs -> inactiveCategories gs |> List.map (fun (_, c) -> c.Id) | _ -> []) [ drogerie ] "wieder im Bereich Deaktiviert"
            Expect.isTrue failed.InactiveOpen "aufgeklappt"

        // Bug (Review 2026-11-08): "Aktiv" und Name geändert, Formular geschlossen, solange das Deaktivieren lief:
        // `ActiveSaved` fiel in den fremden Zweig, Name und Gruppe gingen nie hinaus, ohne Toast und Neuladen.
        testCase "Schließen ist gesperrt, solange gespeichert wird; nach dem Deaktivieren geht der Name hinaus" <| fun () ->
            let saving = run loaded [ EditCategory drogerie; ActiveToggled false; NameChanged "Bad"; Save ]
            let closed = run saving [ CloseForm ]
            Expect.equal closed.Form saving.Form "Formular bleibt offen und gesperrt"
            let _, cmd, _ = update (ActiveSaved (Ok ())) closed
            Expect.isNonEmpty cmd "Name nach YNAB"

        // Bug (Review 2026-11-08): eine Antwort auf Deaktivieren ohne eigenes Formular lud die Liste nicht neu.
        testCase "eine späte Antwort auf Deaktivieren ohne Formular lädt die Liste neu" <| fun () ->
            let left = run loaded [ EditCategory drogerie; ActiveToggled false; Save; Leave ]
            let after, cmd, _ = update (ActiveSaved (Ok ())) left
            Expect.isNonEmpty cmd "Neuladen"
            Expect.equal after.Generation (left.Generation + 1) "neue Generation"

        // Bug (Review 2026-11-08): ein Neuladen, das vor dem Pfeil oder dem Aktivieren lief, stellte den alten Stand
        // wieder her, weil `MoveCategory` und `Reactivate` die Generation nicht hochzählten.
        testCase "ein Neuladen von vor dem Pfeil oder dem Aktivieren ersetzt die neue Liste nicht" <| fun () ->
            let a, b = Guid.NewGuid(), Guid.NewGuid()
            let before =
                [ { Id = alltag; Name = "Alltag"; Active = true; Categories = [ { Id = a; Name = "A"; Active = true }; { Id = b; Name = "B"; Active = false } ] } ]
            // Generation 1: ein stilles Neuladen läuft noch.
            let start = { init () with Groups = Success before; Generation = 1 }
            let ids (m: Model) = match m.Groups with Success [ g ] -> g.Categories |> List.map (fun c -> c.Id, c.Active) | _ -> []
            let reactivated = model' (update (Reactivate b) start)
            let afterReactivate = model' (update (Reloaded (1, Ok before)) reactivated)
            Expect.equal (ids afterReactivate) [ a, true; b, true ] "B bleibt aktiv"
            let moved = model' (update (MoveCategory (b, StepUp)) afterReactivate)
            Expect.equal (ids moved) [ b, true; a, true ] "B vor A"
            let afterMove = model' (update (Reloaded (moved.Generation - 1, Ok before)) moved)
            Expect.equal (ids afterMove) [ b, true; a, true ] "die neue Reihenfolge bleibt"

        // Bug (Review 2026-11-08): schnelle Pfeile schickten je einen Aufruf, die Antworten konnten sich überholen.
        // Doktrin Punkt 20: alle Folgen aus Pfeilen, Antworten und einem Neuladen von vorher gegen ein eigenes Orakel.
        testCase "Pfeile in einer Gruppe: ein Aufruf zur Zeit, danach die zuletzt gewünschte Reihenfolge, in jeder Reihenfolge" <| fun () ->
            let a, b, c = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            let before = [ { Id = alltag; Name = "Alltag"; Active = true; Categories = [ for id, n in [ a, "A"; b, "B"; c, "C" ] -> { Id = id; Name = n; Active = true } ] } ]
            // Generation 1: ein stilles Neuladen von vor den Pfeilen läuft noch.
            let start = { init () with Groups = Success before; Generation = 1 }
            let ids (m: Model) = match m.Groups with Success [ g ] -> g.Categories |> List.map (fun x -> x.Id) | _ -> []
            let alphabet =
                [ MoveCategory (b, StepUp); MoveCategory (b, StepDown); MoveCategory (a, StepUp)
                  OrderSaved (alltag, Ok ()); OrderSaved (alltag, Error (SaveRefused "weg")); Reloaded (1, Ok before) ]
            for msgs in sequences alphabet 4 do
                // Orakel ohne den getesteten Code: die Liste selbst tauschen, Aufruf und Warteschlange mitzählen.
                let mutable order, running, waiting, moved = [ a; b; c ], false, None, false
                let mutable model = start
                for msg in msgs do
                    let mutable expectCmd = false
                    match msg with
                    | MoveCategory (id, step) ->
                        let i = List.findIndex ((=) id) order
                        let j = if step = StepUp then i - 1 else i + 1
                        if j >= 0 && j < order.Length then
                            order <- order |> List.permute (fun k -> if k = i then j elif k = j then i else k)
                            moved <- true
                            if running then waiting <- Some order
                            else
                                running <- true
                                expectCmd <- true
                    | OrderSaved (_, Ok ()) ->
                        match waiting with
                        | Some _ ->
                            waiting <- None
                            expectCmd <- true
                        | None -> running <- false
                    | OrderSaved (_, Error _) ->
                        running <- false
                        waiting <- None
                        expectCmd <- true // Neuladen
                    | Reloaded _ -> if not moved then order <- [ a; b; c ]
                    | _ -> ()
                    let next, cmd, _ = update msg model
                    model <- next
                    let way () = $"{msgs}, bei {msg}"
                    expectSame (not cmd.IsEmpty) expectCmd (fun () -> $"Aufruf: {way ()}")
                    expectSame (ids model) order (fun () -> $"Liste: {way ()}")
                    expectSame (Map.tryFind alltag model.OrderCalls) (if running then Some { Next = waiting } else None) (fun () -> $"Warteschlange: {way ()}")

        testCase "die Pfeile der ersten Zeile nach oben und der letzten nach unten haben keine Wirkung" <| fun () ->
            let a, b, off = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            let group =
                { Id = alltag; Name = "Alltag"; Active = true; Categories = [ { Id = a; Name = "A"; Active = true }; { Id = b; Name = "B"; Active = true }; { Id = off; Name = "Aus"; Active = false } ] }
            Expect.equal [ canMove StepUp a group; canMove StepDown a group ] [ false; true ] "erste Zeile"
            Expect.equal [ canMove StepUp b group; canMove StepDown b group ] [ true; false ] "letzte Zeile, die deaktivierte zählt nicht"
    ]

// budgeting-sx9v5 (Regel R3): jede Rückmeldung an ihrem Ort, am Handy und am PC gleich, ohne Toast.
[<Tests>]
let placeTests =
    testList "Kategorien verwalten: Rückmeldung am Ort" [
        testCase "Gruppe umbenannt: das Formular schließt, der Kopf der Gruppe leuchtet, kein Toast" <| fun () ->
            let renamed, cmd, external = update (GroupSaved ("Familie", Ok kinder)) (run loaded [ EditGroup kinder; NameChanged "Familie"; Save ])
            Expect.isNone renamed.Form "zu"
            Expect.isNonEmpty cmd "Neuladen und Zeitgeber"
            Expect.equal external NoOp "kein Toast"
            Expect.equal (renamed.Mark, renamed.MarkLit) (Some (GroupLit kinder), true) "der Kopf leuchtet"

        testCase "Die Rückmeldung bleibt bis zur nächsten Aktion; Aufklappen, die Auswahl der Gruppe und Antworten lassen sie stehen" <| fun () ->
            let lit = model' (update (CategorySaved (Ok drogerie)) (run loaded [ EditCategory drogerie; NameChanged "Bad"; Save ]))
            for msg in [ ToggleInactive; Reloaded (lit.Generation, Ok groups); Loaded (lit.Generation - 1, Ok []); MarkFlashEnded 0 ] do
                Expect.equal (model' (update msg lit)).Mark lit.Mark $"{msg} lässt sie stehen"
            for msg in [ NewCategory; EditCategory drogerie; NewGroup; EditGroup kinder; MoveCategory (drogerie, StepUp); Reactivate drogerie; Leave; Entered; RereadList ] do
                Expect.isNone (model' (update msg lit)).Mark $"{msg} beendet sie"
            let inForm = run loaded [ NewCategory; NameChanged "Haustier"; GroupChosen NewGroupChoice; NameChanged "Tiere"; Save ]
            let back = model' (update (GroupSaved ("Tiere", Ok tiere)) inForm)
            Expect.equal (model' (update OpenGroupChoice back)).Mark (Some GroupFieldLit) "die Auswahl öffnen lässt das Leuchten"
            Expect.isNone (model' (update (NameChanged "Hund") back)).Mark "eine Eingabe beendet es"

        testCase "Das Leuchten endet mit seinem Zeitgeber, das Ende eines älteren nimmt ein neueres nicht ab" <| fun () ->
            let first = model' (update (CategorySaved (Ok drogerie)) (run loaded [ EditCategory drogerie; NameChanged "Bad"; Save ]))
            let second = model' (update (Reactivated (drogerie, Ok ())) first)
            Expect.equal second.MarkCount (first.MarkCount + 1) "zählt"
            Expect.isTrue (model' (update (MarkFlashEnded first.MarkCount) second)).MarkLit "älteres Ende"
            let ended = model' (update (MarkFlashEnded second.MarkCount) second)
            Expect.isFalse ended.MarkLit "eigenes Ende"
            Expect.equal ended.Mark second.Mark "die Rückmeldung selbst bleibt"
            Expect.equal markFlashMs 900 "0,7 s Animation und ein Rest"

        testCase "Liste nicht neu geladen: Neu laden liest einmal still, gelungen ist der Hinweis weg, gescheitert bleibt er" <| fun () ->
            let failed = model' (update (Reloaded (loaded.Generation, Error "503")) loaded)
            let rereading, cmd, external = update RereadList failed
            Expect.isNonEmpty cmd "liest neu"
            Expect.equal external NoOp "kein Toast"
            Expect.equal rereading.Stale (Some { Reason = "503"; Rereading = true }) "läuft"
            Expect.equal rereading.Groups failed.Groups "die Liste bleibt stehen"
            let _, again, _ = update RereadList rereading
            Expect.isEmpty again "kein zweiter Aufruf"
            Expect.isNone (model' (update (Reloaded (rereading.Generation, Ok groups)) rereading)).Stale "gelungen"
            Expect.equal (model' (update (Reloaded (rereading.Generation, Error "504")) rereading)).Stale (Some { Reason = "504"; Rereading = false }) "gescheitert"
            let _, none, _ = update RereadList loaded
            Expect.isEmpty none "ohne Hinweis nichts"
            Expect.equal ListStaleText "Liste nicht neu geladen, sie kann veraltet sein." "Satz"

        testCase "Ein Fehler im Formular steht am Feld des abgelehnten Aufrufs: Name und Gruppe am Namen, Deaktivieren am Schalter" <| fun () ->
            let nameFailed = model' (update (CategorySaved (Error (SaveRefused "doppelt"))) (run loaded [ EditCategory drogerie; NameChanged "Bad"; Save ]))
            Expect.equal (nameFailed.Form.Value.Error, nameFailed.Form.Value.FailedCall) (Some (SaveRefused "doppelt"), Some SavingCategory) "am Namen"
            let groupFailed = model' (update (GroupSaved ("Kinder", Error (SaveRefused "doppelt"))) (run loaded [ EditGroup kinder; Save ]))
            Expect.equal groupFailed.Form.Value.FailedCall (Some SavingGroup) "Gruppe am Namen"
            let activeFailed = model' (update (ActiveSaved (Error (SaveRefused "Rest 24,50 €"))) (run loaded [ EditCategory drogerie; ActiveToggled false; Save ]))
            Expect.equal (activeFailed.Form.Value.Error, activeFailed.Form.Value.FailedCall) (Some (SaveRefused "Rest 24,50 €"), Some SavingActive) "am Schalter"
            Expect.isNone (model' (update (NameChanged "B") nameFailed)).Form.Value.Error "eine Eingabe nimmt ihn weg"

        testCase "Während gespeichert wird, öffnet kein anderes Formular: die Antwort bleibt bei ihrem" <| fun () ->
            let saving = run loaded [ EditCategory drogerie; NameChanged "Bad"; Save ]
            for msg in [ NewCategory; EditCategory drogerie; NewGroup; EditGroup kinder ] do
                Expect.equal (model' (update msg saving)).Form saving.Form $"{msg} ändert nichts"
            let failed, _, external = update (CategorySaved (Error (SaveRefused "doppelt"))) (run saving [ EditCategory drogerie ])
            Expect.equal external NoOp "kein Toast"
            Expect.equal failed.Form.Value.Error (Some (SaveRefused "doppelt")) "am eigenen Formular"
    ]

// design-system-gcpws (F5): ↑↓ öffnen die nächste Kategorie im Panel, Esc schließt es, auch aus dem Feld Name. Über die
// gemeinsame Regel (`ListKeysTests.oracle`); die Seite hat keine eigenen Tasten davor.
[<Tests>]
let keyTests =
    let wohnen = Guid.Parse "11111111-0000-0000-0000-000000000003"
    let miete = Guid.Parse "22222222-0000-0000-0000-000000000005"
    let strom = Guid.Parse "22222222-0000-0000-0000-000000000006"
    let alt = Guid.Parse "22222222-0000-0000-0000-000000000007"
    let three =
        { init () with
            Groups =
                Success
                    [ { Id = alltag; Name = "Alltag"; Active = true; Categories = [ { Id = drogerie; Name = "Drogerie"; Active = true }; { Id = alt; Name = "Alt"; Active = false } ] }
                      { Id = wohnen; Name = "Wohnen"; Active = true; Categories = [ { Id = miete; Name = "Miete"; Active = true }; { Id = strom; Name = "Strom"; Active = true } ] } ] }
    let editing id = run three [ EditCategory id ]
    let key k model = categoryKeyAction model Client.DesignSystem.ListKeys.Elsewhere false false false k
    testList "Kategorien: Tasten am PC" [
        testCase "↓ ohne offene Kategorie öffnet die erste, ↑ die letzte aktive, Gruppe für Gruppe" <| fun () ->
            Expect.equal (key "ArrowDown" three) (Some (EditCategory drogerie)) "erste"
            Expect.equal (key "ArrowUp" three) (Some (EditCategory strom)) "letzte"

        testCase "Danach ↑↓ die nächste bzw. vorige über die Gruppengrenze, die deaktivierte zählt nicht, am Rand nichts" <| fun () ->
            Expect.equal (key "ArrowDown" (editing drogerie)) (Some (EditCategory miete)) "über die Gruppe"
            Expect.equal (key "ArrowUp" (editing miete)) (Some (EditCategory drogerie)) "zurück"
            Expect.equal (key "ArrowDown" (editing strom)) None "Rand unten"
            Expect.equal (key "ArrowUp" (editing drogerie)) None "Rand oben"

        // Bug (Review nach design-system-gcpws): ↑↓ ersetzten das offene Formular ohne Prüfung. Ein geänderter Name
        // oder eine andere Gruppe gingen verloren, aus „Neue Kategorie“ und dem Gruppen-Formular öffnete ↓ die erste
        // Kategorie, und während des Speicherns wechselte es auch. ↑↓ gehen nur zur Liste, solange das Formular den
        // Stand einer Kategorie unverändert zeigt.
        testCase "↑↓ lassen ein geändertes, neues oder speicherndes Formular und das Gruppen-Formular stehen" <| fun () ->
            let saving =
                let m = editing miete
                { m with Form = m.Form |> Option.map (fun f -> { f with Saving = Some SavingCategory }) }
            for name, model in
                [ "Name geändert", run three [ EditCategory miete; NameChanged "Kaltmiete" ]
                  "Gruppe geändert", run three [ EditCategory miete; OpenGroupChoice; GroupChosen (string alltag) ]
                  "Aktiv geändert", run three [ EditCategory miete; ActiveToggled false ]
                  "Neue Kategorie", run three [ NewCategory ]
                  "Neue Gruppe", run three [ NewGroup ]
                  "Gruppe umbenennen", run three [ EditGroup wohnen ]
                  "Speichern läuft", saving ] do
                for k in [ "ArrowDown"; "ArrowUp" ] do
                    Expect.equal (key k model) None $"{name} {k}"
            Expect.equal (key "Escape" (run three [ EditCategory miete; NameChanged "Kaltmiete" ])) (Some CloseForm) "Esc gilt weiter"
            Expect.equal (key "ArrowDown" (run three [ EditCategory miete; NameChanged "Kaltmiete"; NameChanged "Miete" ])) (Some (EditCategory strom)) "zurück auf den Stand"

        testCase "Esc schließt das Panel, auch aus dem Feld Name, ohne Panel nichts" <| fun () ->
            Expect.equal (key "Escape" (editing miete)) (Some CloseForm) "Panel"
            Expect.equal (categoryKeyAction (editing miete) Client.DesignSystem.ListKeys.InTextField false false false "Escape") (Some CloseForm) "aus dem Feld"
            Expect.equal (key "Escape" three) None "nichts offen"
            Expect.isNone (model' (update (Option.get (key "Escape" (editing miete))) (editing miete))).Form "zu"

        testCase "Jede Taste folgt der gemeinsamen Regel" <| fun () ->
            for model, current in [ three, None; editing miete, Some 1 ] do
                for focus in ListKeysTests.focuses do
                    for command in [ false; true ] do
                        for shift in [ false; true ] do
                            for handled in [ false; true ] do
                                for k in ListKeysTests.keys do
                                    let expected =
                                        match
                                            ListKeysTests.oracle
                                                { MultiSelect = false; Tabs = false; Search = false; TypeToSearch = false }
                                                { Key = k; Focus = focus; Command = command; Shift = shift; Handled = handled; LayerOpen = false
                                                  RowSelected = current.IsSome; PanelOpen = model.Form.IsSome; SelectionActive = false }
                                        with
                                        | Client.DesignSystem.ListKeys.ClosePanel -> Some CloseForm
                                        | Client.DesignSystem.ListKeys.FirstRow -> Some (EditCategory drogerie)
                                        | Client.DesignSystem.ListKeys.LastRow -> Some (EditCategory strom)
                                        | Client.DesignSystem.ListKeys.StepRow Client.DesignSystem.ListKeys.Forward -> Some (EditCategory strom)
                                        | Client.DesignSystem.ListKeys.StepRow Client.DesignSystem.ListKeys.Backward -> Some (EditCategory drogerie)
                                        | _ -> None
                                    expectSame (categoryKeyAction model focus command shift handled k) expected (fun () -> $"{k} {focus} {command} {shift} {handled}")

        // G13 (design-system-gcpws): die Gruppe ist ein Feld mit Auswahl wie im Prototyp (`cegroup`). Offen ist sie die
        // oberste Ebene (§7.8 Punkt 6): Esc schließt nur sie, das Formular bleibt; die Pfeile gehören ihr, nicht der Liste.
        testCase "Offene Gruppenauswahl: Esc schließt nur sie, sonst reagiert die Seite auf keine Taste" <| fun () ->
            let choosing = run three [ EditCategory miete; OpenGroupChoice ]
            for focus in ListKeysTests.focuses do
                for command in [ false; true ] do
                    for shift in [ false; true ] do
                        for handled in [ false; true ] do
                            for k in ListKeysTests.keys do
                                let expected = if k = "Escape" && not handled then Some CloseGroupChoice else None
                                expectSame (categoryKeyAction choosing focus command shift handled k) expected (fun () -> $"{k} {focus} {command} {shift} {handled}")
            let closed = run choosing [ CloseGroupChoice ]
            Expect.isFalse (closed.Form |> Option.exists (fun f -> f.GroupChoiceOpen)) "Auswahl zu"
            Expect.isTrue closed.Form.IsSome "das Formular bleibt"
    ]

[<Tests>]
let groupChoiceTests =
    testList "Kategorien: Auswahl der Gruppe" [
        testCase "Öffnen geht nur aus dem Kategorie-Formular, nicht während des Speicherns" <| fun () ->
            let isOpen (m: Model) = m.Form |> Option.exists (fun f -> f.GroupChoiceOpen)
            Expect.isTrue (isOpen (run loaded [ EditCategory drogerie; OpenGroupChoice ])) "Kategorie bearbeiten"
            Expect.isTrue (isOpen (run loaded [ NewCategory; OpenGroupChoice ])) "Neue Kategorie"
            Expect.isFalse (isOpen (run loaded [ EditGroup kinder; OpenGroupChoice ])) "Gruppen-Formular hat keine Gruppe"
            Expect.isFalse (isOpen (run loaded [ OpenGroupChoice ])) "ohne Formular"
            Expect.isFalse (isOpen (run loaded [ EditCategory drogerie; NameChanged "Bad"; Save; OpenGroupChoice ])) "Speichern läuft"

        testCase "Eine Gruppe wählen setzt sie und schließt die Auswahl, das Formular bleibt" <| fun () ->
            let chosen = run loaded [ EditCategory drogerie; OpenGroupChoice; GroupChosen (string kinder) ]
            match chosen.Form with
            | Some { Editor = EditingCategory { GroupId = Some id }; GroupChoiceOpen = false } -> Expect.equal id kinder "Gruppe"
            | other -> failtestf "erwartet Kategorie-Formular mit Kinder, Auswahl zu: %A" other

        testCase "„Neue Gruppe“ aus der Auswahl öffnet das Gruppen-Formular, nach Abbrechen ist die Auswahl zu" <| fun () ->
            let inGroupForm = run loaded [ EditCategory drogerie; OpenGroupChoice; GroupChosen NewGroupChoice ]
            match inGroupForm.Form with
            | Some { Editor = EditingGroup { ReturnTo = Some _ }; GroupChoiceOpen = false } -> ()
            | other -> failtestf "erwartet Gruppen-Formular: %A" other
            match (run inGroupForm [ CloseForm ]).Form with
            | Some { Editor = EditingCategory _; GroupChoiceOpen = false } -> ()
            | other -> failtestf "erwartet Kategorie-Formular ohne Auswahl: %A" other

        testCase "Die Zeile nennt die Zahl der Kategorien der Gruppe, Einzahl und Mehrzahl" <| fun () ->
            Expect.equal (categoryCountText 0) "0 Kategorien" "keine"
            Expect.equal (categoryCountText 1) "1 Kategorie" "eine"
            Expect.equal (categoryCountText 4) "4 Kategorien" "vier"

        testCase "Die Zeile einer Gruppe zählt nur ihre aktiven Kategorien" <| fun () ->
            let mixed =
                { Id = alltag
                  Name = "Alltag"
                  Active = true
                  Categories =
                    [ { Id = drogerie; Name = "Drogerie"; Active = true }
                      { Id = Guid.Parse "22222222-0000-0000-0000-000000000009"; Name = "Alt"; Active = false } ] }
            Expect.equal (groupChoiceDetail mixed) "1 Kategorie" "die deaktivierte zählt nicht"
    ]

// budgeting-nyx75 (Nachtrag ADR 0088 vom 2026-11-20): Gruppe deaktivieren über den Schalter „Aktiv“ im Formular
// „Gruppe bearbeiten“, eine deaktivierte Gruppe als ein Eintrag im Abschnitt Deaktiviert.
let private wohnen = Guid.Parse "11111111-0000-0000-0000-000000000004"
let private miete = Guid.Parse "22222222-0000-0000-0000-000000000011"
let private strom = Guid.Parse "22222222-0000-0000-0000-000000000012"
let private zeitschrift = Guid.Parse "22222222-0000-0000-0000-000000000013"
let private archiv = Guid.Parse "11111111-0000-0000-0000-000000000005"

/// Alltag aktiv mit Drogerie und der einzeln deaktivierten Zeitschrift, Wohnen aktiv mit Miete und Strom.
let private withWohnen : Model =
    { init () with
        Groups =
            Success
                [ { Id = alltag
                    Name = "Alltag"
                    Active = true
                    Categories = [ { Id = drogerie; Name = "Drogerie"; Active = true }; { Id = zeitschrift; Name = "Zeitschrift"; Active = false } ] }
                  { Id = wohnen
                    Name = "Wohnen"
                    Active = true
                    Categories = [ { Id = miete; Name = "Miete"; Active = true }; { Id = strom; Name = "Strom"; Active = true } ] } ] }

let private groupActive (model: Model) (id: Guid) =
    match model.Groups with
    | Success gs -> (gs |> List.find (fun g -> g.Id = id)).Active
    | _ -> failtest "Liste erwartet"

[<Tests>]
let groupDeactivationTests =
    testList "Kategorien verwalten: Gruppe deaktivieren" [
        testCase "„Bearbeiten“ öffnet „Gruppe bearbeiten“ mit Schalter, eine neue Gruppe hat keinen" <| fun () ->
            let editing = run withWohnen [ EditGroup wohnen ]
            Expect.equal (formTitle editing.Form.Value.Editor) "Gruppe bearbeiten" "Titel"
            match (run withWohnen [ NewGroup; ActiveToggled false ]).Form.Value.Editor with
            | EditingGroup editor -> Expect.isTrue editor.Active "eine neue Gruppe bleibt aktiv"
            | other -> failtestf "Gruppen-Formular erwartet, bekam %A" other

        testCase "Deaktivieren: an BB, Formular zu, Eintrag im aufgeklappten Bereich leuchtet mit dem Satz zu YNAB, kein Toast" <| fun () ->
            let saving, cmd, _ = update Save (run withWohnen [ EditGroup wohnen; ActiveToggled false ])
            Expect.isNonEmpty cmd "an BB"
            Expect.equal saving.Form.Value.Saving (Some SavingGroupActive) "wartet auf das Deaktivieren"
            let done', reload, toast = update (GroupActiveSaved (Ok ())) saving
            Expect.isNone done'.Form "zu"
            Expect.isNonEmpty reload "lädt still neu"
            Expect.equal toast NoOp "kein Toast"
            Expect.equal (done'.Mark, done'.MarkLit, done'.InactiveOpen) (Some (Deactivated wohnen), true, true) "leuchtet im aufgeklappten Bereich"
            Expect.isFalse (groupActive done' wohnen) "Wohnen deaktiviert"

        testCase "abgelehntes Deaktivieren: die Meldung steht am Schalter, nichts ändert sich" <| fun () ->
            let saving = run withWohnen [ EditGroup wohnen; ActiveToggled false; Save ]
            let message = "Miete hat noch 24,50 €. Erst verschieben, dann deaktivieren."
            let failed, cmd, external = update (GroupActiveSaved (Error (SaveRefused message))) saving
            Expect.isEmpty cmd "kein weiterer Aufruf"
            Expect.equal external NoOp "kein Toast"
            Expect.equal (failed.Form.Value.Error, failed.Form.Value.FailedCall) (Some (SaveRefused message), Some SavingGroupActive) "am Schalter"
            Expect.isFalse failed.Form.Value.IsSaving "wieder bedienbar"
            Expect.equal failed.Groups withWohnen.Groups "Liste unverändert"

        testCase "Schalter und Name zugleich: erst der Schalter an BB, dann der Name nach YNAB, am Ende im Bereich Deaktiviert" <| fun () ->
            let saving = run withWohnen [ EditGroup wohnen; ActiveToggled false; NameChanged "Haus"; Save ]
            Expect.equal saving.Form.Value.Saving (Some SavingGroupActive) "zuerst der Schalter"
            let between, cmd, external = update (GroupActiveSaved (Ok ())) saving
            Expect.isNonEmpty cmd "jetzt der Name"
            Expect.equal external NoOp "kein Toast"
            Expect.equal between.Form.Value.Saving (Some SavingGroup) "wartet auf YNAB"
            let after, _, toast = update (GroupSaved ("Haus", Ok wohnen)) between
            Expect.equal toast NoOp "kein Toast"
            Expect.isNone after.Form "zu"
            Expect.equal (after.Mark, after.InactiveOpen) (Some (Deactivated wohnen), true) "im Bereich Deaktiviert mit dem Satz"

        testCase "Aktivieren aus dem Bereich Deaktiviert: sofort zurück, an BB, der Kopf leuchtet; ein Fehler steht rot am Eintrag" <| fun () ->
            let off = run withWohnen [ EditGroup wohnen; ActiveToggled false; Save; GroupActiveSaved (Ok ()) ]
            let active, cmd, _ = update (ReactivateGroup wohnen) off
            Expect.isNonEmpty cmd "an BB"
            Expect.isTrue (groupActive active wohnen) "wieder aktiv"
            let back, reload, toast = update (GroupReactivated (wohnen, Ok ())) active
            Expect.isNonEmpty reload "lädt still neu"
            Expect.equal toast NoOp "kein Toast"
            Expect.equal (back.Mark, back.MarkLit) (Some (GroupLit wohnen), true) "der Kopf leuchtet"
            let failed, _, failedToast = update (GroupReactivated (wohnen, Error (SaveRefused "weg"))) active
            Expect.equal failedToast NoOp "kein Toast"
            Expect.equal failed.Mark (Some (ReactivateFailed (wohnen, SaveRefused "weg"))) "rot am Eintrag"
            Expect.isFalse (groupActive failed wohnen) "wieder deaktiviert"
            Expect.isTrue failed.InactiveOpen "aufgeklappt"
            let _, ignoredCmd, _ = update (ReactivateGroup wohnen) withWohnen
            Expect.isEmpty ignoredCmd "eine aktive Gruppe wird nicht aktiviert"

        testCase "Aktivieren der Gruppe lässt die einzeln deaktivierte Kategorie im Bereich Deaktiviert" <| fun () ->
            let withAlltagOff = run withWohnen [ EditGroup alltag; ActiveToggled false; Save; GroupActiveSaved (Ok ()) ]
            Expect.equal (match withAlltagOff.Groups with Success gs -> inactiveCategories gs | _ -> []) [] "deaktiviert: Zeitschrift nicht einzeln"
            let back = run withAlltagOff [ ReactivateGroup alltag ]
            Expect.equal
                (match back.Groups with Success gs -> inactiveCategories gs |> List.map (fun (_, c) -> c.Id) | _ -> [])
                [ zeitschrift ]
                "Zeitschrift steht wieder einzeln da"

        testCase "Abschnitt Deaktiviert: Gruppe als ein Eintrag ohne ihre Kategorien, Gruppen vor Kategorien, n zählt Einträge" <| fun () ->
            let gs =
                [ { Id = alltag; Name = "Alltag"; Active = true; Categories = [ { Id = zeitschrift; Name = "Zeitschrift"; Active = false } ] }
                  { Id = wohnen; Name = "Wohnen"; Active = false; Categories = [ { Id = miete; Name = "Miete"; Active = true }; { Id = strom; Name = "Strom"; Active = false } ] }
                  { Id = archiv; Name = "Archiv 2024"; Active = false; Categories = [] } ]
            let entries = inactiveEntries gs
            let shape =
                entries
                |> List.map (function
                    | InactiveGroup g -> "Gruppe " + g.Name
                    | InactiveCategory (g, c) -> c.Name + " in " + g.Name)
            Expect.equal shape [ "Gruppe Wohnen"; "Gruppe Archiv 2024"; "Zeitschrift in Alltag" ] "Gruppen in YNABs Folge vor der Kategorie, Strom nicht einzeln"
            Expect.equal entries.Length 3 "n zählt die Einträge"
            Expect.equal (inactiveGroupDetail gs.[1]) "Gruppe · 2 Kategorien" "mit Kategorien"
            Expect.equal (inactiveGroupDetail gs.[2]) "Gruppe · keine Kategorien" "ohne Kategorien"
            Expect.equal (inactiveGroupDetail { gs.[1] with Categories = [ gs.[1].Categories.Head ] }) "Gruppe · 1 Kategorie" "eine"
            Expect.equal
                (entries |> List.map (fun e -> let row = inactiveRowOf e in row.Id, row.Detail, row.Label, row.Reactivate))
                [ wohnen, "Gruppe · 2 Kategorien", "Gruppe Wohnen aktivieren", ReactivateGroup wohnen
                  archiv, "Gruppe · keine Kategorien", "Gruppe Archiv 2024 aktivieren", ReactivateGroup archiv
                  zeitschrift, "Alltag", "Zeitschrift aktivieren", Reactivate zeitschrift ]
                "eine Gruppe aktiviert die Gruppe, eine Kategorie zeigt ihre Gruppe und aktiviert sich"

        testCase "die Gruppenauswahl und die Vorbelegung einer neuen Kategorie lassen eine deaktivierte Gruppe weg" <| fun () ->
            let gs =
                [ { Id = wohnen; Name = "Wohnen"; Active = false; Categories = [] }
                  { Id = alltag; Name = "Alltag"; Active = true; Categories = [] } ]
            Expect.equal (activeGroups gs |> List.map (fun g -> g.Id)) [ alltag ] "nur Alltag zur Wahl"
            match (run { init () with Groups = Success gs } [ NewCategory ]).Form.Value.Editor with
            | EditingCategory editor -> Expect.equal editor.GroupId (Some alltag) "vorbelegt mit der ersten aktiven"
            | other -> failtestf "Kategorie-Formular erwartet, bekam %A" other

        testCase "Tasten ↑↓ übergehen die Kategorien einer deaktivierten Gruppe" <| fun () ->
            let off = run withWohnen [ EditGroup wohnen; ActiveToggled false; Save; GroupActiveSaved (Ok ()) ]
            let key k model = categoryKeyAction model Client.DesignSystem.ListKeys.Elsewhere false false false k
            Expect.equal (key "ArrowUp" off) (Some (EditCategory drogerie)) "die letzte aktive ist Drogerie"

        testCase "Angepinnt (Block und Sheet) ohne Kategorien einer deaktivierten Gruppe" <| fun () ->
            let category id name activity : BudgetCategory =
                { Id = id; Name = name; Assigned = { Amount = 0m; Currency = "EUR" }; Activity = { Amount = activity; Currency = "EUR" }
                  Available = { Amount = 0m; Currency = "EUR" }; Underfunded = None; Target = None; Pause = None
                  Deactivated = None }
            let month : BudgetMonth =
                { Month = "2026-11-01"; ToBeBudgeted = { Amount = 0m; Currency = "EUR" }; MonthOverspent = None; PreviousMonthOverspent = None; MonthOverspentParts = None; PreviousMonthOverspentParts = None; OpenExpectedIncome = None; CopiedAt = None
                  Groups =
                    [ { Name = "Alltag"; Categories = [ category drogerie "Drogerie" 0m ] }
                      { Name = "Wohnen"; Categories = [ category miete "Miete" 0m; category strom "Strom" -30m ] } ] }
            // Wie der Server die Seite liest: das wirksame Set aus BBs Zustand und YNABs Zuordnung.
            let layout = { emptyCategoryLayout with DeactivatedGroups = Set.ofList [ wohnen ] }
            let shown = applyDeactivation (effectiveDeactivated layout [ alltag, drogerie; wohnen, miete; wohnen, strom ]) month
            let pins = [ miete; strom; drogerie ]
            Expect.equal
                (Components.Overview.Types.visiblePins pins shown |> List.map (fun c -> c.Id))
                [ drogerie ]
                "Block: nur Drogerie, auch Strom mit Aktivität nicht"
            Expect.equal
                (Components.Overview.Types.pinSheetRows None "" shown |> List.map (fun c -> c.Id))
                [ drogerie ]
                "Sheet: nur Drogerie"
    ]

[<Tests>]
let inputChangedTests =
    // factsheets-grmc9 (ADR 0057 Punkt 3): Ein geändertes oder speicherndes Formular unter „Kategorien verwalten“ zählt
    // als Eingabe, die ein Neuladen der App verlöre. Gemessen wird am Stand beim Öffnen, die Liste darf sich dazwischen
    // ändern (Review-Fund: verglichen wurde mit der aktuellen Liste).
    let changed msgs = inputChanged (run loaded msgs)
    let renamed : ManagedCategoryGroup list =
        [ { Id = alltag; Name = "Haushalt"; Active = false; Categories = [ { Id = drogerie; Name = "Bad"; Active = true } ] }
          { Id = kinder; Name = "Familie"; Active = true; Categories = [] } ]
    /// Die Liste liest still neu, während das Formular offen ist (nach Speichern, Deaktivieren, auf einem anderen Gerät).
    let reread (model: Model) = model' (update (Reloaded (model.Generation, Ok renamed)) model)
    testList "Kategorien verwalten: geändertes Formular" [
        testCase "Kategorie bearbeiten: unverändert nicht, geändert ja, zurückgetippt nicht" <| fun () ->
            Expect.isFalse (changed [ EditCategory drogerie ]) "offen, unverändert"
            Expect.isTrue (changed [ EditCategory drogerie; NameChanged "Bad" ]) "Name"
            Expect.isFalse (changed [ EditCategory drogerie; NameChanged "Bad"; NameChanged "Drogerie" ]) "zurückgetippt"
            Expect.isTrue (changed [ EditCategory drogerie; GroupChosen (string kinder) ]) "Gruppe"
            Expect.isTrue (changed [ EditCategory drogerie; ActiveToggled false ]) "Aktiv"

        testCase "Gruppen-Formular neu und bearbeiten" <| fun () ->
            Expect.isFalse (changed [ NewGroup ]) "neu, leer"
            Expect.isTrue (changed [ NewGroup; NameChanged "Tiere" ]) "neu, mit Namen"
            Expect.isFalse (changed [ EditGroup kinder ]) "bearbeiten, unverändert"
            Expect.isTrue (changed [ EditGroup kinder; NameChanged "Familie" ]) "bearbeiten, Name"
            Expect.isFalse (changed [ EditGroup kinder; NameChanged "Familie"; NameChanged "Kinder" ]) "zurückgetippt"
            Expect.isTrue (changed [ EditGroup kinder; ActiveToggled false ]) "bearbeiten, Aktiv"

        testCase "Gruppen-Formular aus „Neue Gruppe“ zählt samt dem Kategorie-Formular dahinter" <| fun () ->
            Expect.isFalse (changed [ EditCategory drogerie; GroupChosen NewGroupChoice ]) "beides unverändert"
            Expect.isTrue (changed [ EditCategory drogerie; GroupChosen NewGroupChoice; NameChanged "Tiere" ]) "Gruppe mit Namen"
            Expect.isTrue (changed [ EditCategory drogerie; NameChanged "Bad"; GroupChosen NewGroupChoice ]) "Kategorie dahinter geändert"
            Expect.isTrue (changed [ NewCategory; NameChanged "Hund"; GroupChosen NewGroupChoice ]) "neue Kategorie dahinter mit Namen"
            Expect.isTrue
                (changed [ EditCategory drogerie; NameChanged "Bad"; GroupChosen NewGroupChoice; CloseForm ])
                "zurück im Kategorie-Formular bleibt die Änderung"
            Expect.isTrue
                (changed [ EditCategory drogerie; GroupChosen NewGroupChoice; NameChanged "Tiere"; Save; GroupSaved ("Tiere", Ok tiere) ])
                "zurück mit der neuen Gruppe im Feld Gruppe"

        testCase "Liest die Liste neu, bleibt ein unverändertes Formular unverändert" <| fun () ->
            let open' msgs = reread (run loaded msgs)
            Expect.isFalse (inputChanged (open' [ EditCategory drogerie ])) "Kategorie bearbeiten"
            Expect.isFalse (inputChanged (open' [ NewCategory ])) "neue Kategorie, erste aktive Gruppe änderte sich"
            Expect.isFalse (inputChanged (open' [ EditGroup kinder ])) "Gruppe bearbeiten"
            Expect.isFalse (inputChanged (open' [ EditCategory drogerie; GroupChosen NewGroupChoice ])) "Neue Gruppe aus Kategorie"
            Expect.isTrue (inputChanged (open' [ EditCategory drogerie; NameChanged "Pflege" ])) "eine Änderung bleibt"
    ]
