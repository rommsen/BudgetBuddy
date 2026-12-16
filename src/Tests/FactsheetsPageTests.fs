module Tests.FactsheetsPageTests

// factsheets-rxszj: die Seite der Steckbriefe unter .NET. Reine Funktionen aus `Components.Factsheets.Types`
// (Reihenfolge, Filter, Sammeltopf, Termin, Formular, Links) und das echte `updateWith` mit Ports; für Anlegen,
// Bearbeiten, Löschen und „Keiner nötig“ hängen die Ports an `FactsheetApi` auf einer eigenen In-Memory-Datenbank.
// Anbieter, Nummern und Links sind ausgedacht.

open System
open Expecto
open Shared.Domain
open Shared.Budgeting
open Shared.Factsheets
open Client.DesignSystem
open Components.Factsheets.Types

let private today = DateTime(2026, 12, 15)

let private run (a: Async<'T>) = Async.RunSynchronously a

let private ok (label: string) (result: Result<'T, 'E>) : 'T =
    match result with
    | Ok value -> value
    | Error e -> failtestf "%s: Ok erwartet, bekam %A" label e

let private sheet (categoryId: Guid) (kind: FactsheetKind) (state: FactsheetState) (provider: string) : Factsheet =
    { Id = Guid.NewGuid(); CategoryId = categoryId; Kind = kind; State = state; Provider = Some provider
      CustomerNumber = None; RunsUntil = None; RenewsByMonths = None; NoticePeriod = None; PortalUrl = None
      CancellationUrl = None; Note = None; PersonId = None; CreatedAt = today; ChangedAt = today }

let private viewOf (group: string) (deadline: Deadline) (f: Factsheet) : FactsheetView =
    { Factsheet = f; CategoryName = Some "Kategorie"; GroupName = Some group; Anchor = Active; Target = None
      PersonName = None; Deadline = deadline; FactsheetsOnCategory = 1 }

let private overviewOf (views: FactsheetView list) : FactsheetOverview =
    { Factsheets = views; CategoriesWithoutFactsheet = []; NoFactsheetNeeded = [] }

let private names (views: FactsheetView list) = views |> List.map (fun v -> v.Factsheet.Provider.Value)

let private blockNames (blocks: CardBlock list) =
    blocks
    |> List.map (function
        | SingleCard v -> [ v.Factsheet.Provider.Value ]
        | Pot (_, members) -> names members)

[<Tests>]
let orderTests =
    testList "Steckbriefe: Reihenfolge und Filter" [
        testCase "Nach nächster Kündigung steht der früheste Termin zuerst, gekündigte nach endet am, ohne Termin am Ende" <| fun () ->
            let cat () = Guid.NewGuid()
            let views =
                [ viewOf "A" NoDeadline (sheet (cat ()) Free Running "Ohne")
                  viewOf "A" (CancelBy (DateTime(2027, 3, 31), DateTime(2027, 1, 17))) (sheet (cat ()) OtherContract Running "Strom")
                  viewOf "A" (EndsOn (DateTime(2027, 1, 16))) (sheet (cat ()) OtherContract Cancelled "Gekündigt")
                  viewOf "A" (CancelAnytime (DateTime(2027, 1, 15))) (sheet (cat ()) Subscription Running "Jederzeit")
                  viewOf "A" (CancelBy (DateTime(2027, 3, 31), DateTime(2026, 12, 31))) (sheet (cat ()) Insurance Running "Bald") ]
            Expect.equal (names (sortByDeadline views)) [ "Bald"; "Jederzeit"; "Gekündigt"; "Strom"; "Ohne" ] "Folge"

        testCase "Gleiche Tage bleiben in der Folge des Lesemodells" <| fun () ->
            let day = CancelAnytime (DateTime(2027, 1, 15))
            let views = [ "B"; "A"; "C" ] |> List.map (fun n -> viewOf "G" day (sheet (Guid.NewGuid()) Subscription Running n))
            Expect.equal (names (sortByDeadline views)) [ "B"; "A"; "C" ] "stabil"

        testCase "Nach Kategorie stehen die Gruppen in der Folge der Budget-Seite, nicht nach Alphabet" <| fun () ->
            // Die Folge kommt aus BBs Kategorienliste über das echte Lesemodell des Servers: erst „Wohnen“, dann „Alltag“.
            let wohnen : Server.Budgeting.CategoryList.ListedGroup = { Id = Guid.NewGuid(); Name = "Wohnen"; Position = 0; HiddenInYnab = false; DeletedInYnab = false }
            let alltag = { wohnen with Id = Guid.NewGuid(); Name = "Alltag"; Position = 1 }
            let listed (group: Guid) (name: string) : Server.Budgeting.CategoryList.ListedCategory =
                { Id = YnabCategoryId (Guid.NewGuid()); GroupId = Some group; Name = name; Kind = Server.Budgeting.CategoryList.Normal
                  Position = 0; HiddenInYnab = false; DeletedInYnab = false }
            let strom, handy = listed wohnen.Id "Strom", listed alltag.Id "Handy"
            let idOf (c: Server.Budgeting.CategoryList.ListedCategory) = (let (YnabCategoryId id) = c.Id in id)
            let overview =
                Server.Factsheets.QueryHandlers.overviewOf
                    today
                    { List = { Groups = [ { Group = wohnen; Categories = [ strom ] }; { Group = alltag; Categories = [ handy ] } ]; Ungrouped = [] }
                      Layout = { Deactivated = Set.empty; DeactivatedGroups = Set.empty; Orders = Map.empty }
                      Targets = Map.empty
                      Factsheets = [ sheet (idOf handy) OtherContract Running "Funk"; sheet (idOf strom) OtherContract Running "Werk" ]
                      Persons = []
                      NoFactsheetNeeded = Set.empty }
            let titles = sectionsOf ByCategory AllKinds overview |> List.map (fun s -> s.Title)
            Expect.equal titles [ Some "Wohnen"; Some "Alltag" ] "Gruppen"

        testCase "Der Filter nach Art zeigt nur Karten dieser Art, eine Art ohne Steckbrief hat keinen Chip" <| fun () ->
            let views =
                [ viewOf "G" NoDeadline (sheet (Guid.NewGuid()) Insurance Running "Haft")
                  viewOf "G" NoDeadline (sheet (Guid.NewGuid()) Subscription Running "Kino")
                  viewOf "G" NoDeadline (sheet (Guid.NewGuid()) Subscription Running "Ton")
                  viewOf "G" NoDeadline (sheet (Guid.NewGuid()) OtherContract Ended "Alt") ]
            let overview = overviewOf views
            let chips = kindChips overview |> List.map (fun c -> c.Label, c.Count)
            Expect.equal chips [ "Alle", 3; "Versicherung", 1; "Abo", 2 ] "ohne Chip mit 0, beendete zählen nicht"
            let shown = sectionsOf ByCategory (OnlyKind Subscription) overview |> List.collect (fun s -> blockNames s.Blocks) |> List.concat
            Expect.equal shown [ "Kino"; "Ton" ] "nur Abos"

        testCase "Zwei Steckbriefe an einer Kategorie stehen als ein Sammeltopf an der Stelle des ersten" <| fun () ->
            let handy = Guid.NewGuid()
            let views =
                [ viewOf "G" NoDeadline (sheet (Guid.NewGuid()) Subscription Running "Kino")
                  viewOf "G" NoDeadline (sheet handy OtherContract Running "Welle")
                  viewOf "G" NoDeadline (sheet (Guid.NewGuid()) Subscription Running "Ton")
                  viewOf "G" NoDeadline (sheet handy OtherContract Running "Funk") ]
            let blocks = blocksOf views
            Expect.equal (blockNames blocks) [ [ "Kino" ]; [ "Welle"; "Funk" ]; [ "Ton" ] ] "Topf an zweiter Stelle"
            Expect.isTrue (match blocks.[1] with Pot (id, _) -> id = handy | _ -> false) "ein Topf, keine zwei Karten"

        testCase "Die Zeile im Kopf zählt Steckbriefe, Kategorien und beendete" <| fun () ->
            let handy = Guid.NewGuid()
            let views =
                [ viewOf "G" NoDeadline (sheet handy OtherContract Running "Welle")
                  viewOf "G" NoDeadline (sheet handy OtherContract Running "Funk")
                  viewOf "G" NoDeadline (sheet (Guid.NewGuid()) Subscription Running "Kino")
                  viewOf "G" NoDeadline (sheet (Guid.NewGuid()) Subscription Ended "Alt") ]
            Expect.equal (countLine (overviewOf views)) "3 Steckbriefe an 2 Kategorien, 1 beendet" "Zeile"
            Expect.equal (countLine (overviewOf [ views.[2] ])) "1 Steckbrief an 1 Kategorie" "Einzahl"

        testCase "Nächste Termine nennt die drei frühesten ab heute, streng nach Datum" <| fun () ->
            let v provider deadline = viewOf "G" deadline (sheet (Guid.NewGuid()) Subscription Running provider)
            let views =
                [ v "Strom" (CancelBy (DateTime(2027, 2, 28), DateTime(2027, 1, 17)))
                  v "Kino" (CancelAnytime (DateTime(2027, 1, 15)))
                  v "Alt" (ExpiredOn (DateTime(2026, 11, 1)))
                  v "Haft" (CancelBy (DateTime(2027, 3, 31), DateTime(2026, 12, 31)))
                  v "Ton" (CancelBy (DateTime(2027, 6, 30), DateTime(2027, 5, 31))) ]
            let next = nextDeadlines today (overviewOf views) |> List.map (fun (view, _) -> view.Factsheet.Provider.Value)
            Expect.equal next [ "Haft"; "Kino"; "Strom" ] "drei, nach Datum"
    ]

[<Tests>]
let deadlineTextTests =
    testList "Steckbriefe: Termin als Text" [
        testCase "Ein Kündigungstag in 16 Tagen ist bald und nennt die Verlängerung" <| fun () ->
            let f = { sheet (Guid.NewGuid()) Insurance Running "Haft" with RenewsByMonths = Some 12 }
            let block = deadlineBlock today f (CancelBy (DateTime(2027, 3, 31), DateTime(2026, 12, 31)))
            Expect.equal block { Head = "Kündigen bis"; Big = "31.12.2026"; Sub = "in 16 Tagen · sonst verlängert bis 31.03.2028"; Soon = true } "bald"

        testCase "Ein Kündigungstag in 33 Tagen ist nicht bald und nennt das Ende der Periode" <| fun () ->
            let f = { sheet (Guid.NewGuid()) OtherContract Running "Strom" with RenewsByMonths = Some 12 }
            let block = deadlineBlock today f (CancelBy (DateTime(2027, 2, 28), DateTime(2027, 1, 17)))
            Expect.equal block { Head = "Kündigen bis"; Big = "17.01.2027"; Sub = "Periode endet 28.02.2027"; Soon = false } "nicht bald"

        testCase "Gekündigt endet am Tag, jederzeit kündbar nennt die Frist" <| fun () ->
            let cancelled = sheet (Guid.NewGuid()) OtherContract Cancelled "Glas"
            Expect.equal (deadlineBlock today cancelled (EndsOn (DateTime(2027, 1, 31)))).Head "Gekündigt, endet am" "gekündigt"
            let anytime = { sheet (Guid.NewGuid()) Subscription Running "Kino" with NoticePeriod = Some { Count = 1; Unit = NoticeMonths } }
            Expect.equal (deadlineBlock today anytime (CancelAnytime (DateTime(2027, 1, 15)))).Sub "heute plus 1 Monat Frist" "Frist"

        testCase "Auf der Karte trägt nur ein Kündigungstag Tage" <| fun () ->
            Expect.equal (cardDue today (CancelBy (DateTime(2027, 3, 31), DateTime(2026, 12, 31)))) ("Kündigung bis 31.12.2026", Some 16) "Kündigung"
            Expect.equal (cardDue today (EndsOn (DateTime(2027, 1, 10)))) ("endet am 10.01.2027", None) "endet"
            Expect.equal (cardDue today NoDeadline) ("kein Termin", None) "ohne"
    ]

[<Tests>]
let linkTests =
    testList "Steckbriefe: Links" [
        testCase "Nur http- und https-Adressen werden zu Links" <| fun () ->
            Expect.equal (safeLink (Some "https://portal.example.org/login")) (Some "https://portal.example.org/login") "https"
            Expect.equal (safeLink (Some "http://example.org")) (Some "http://example.org") "http"
            Expect.isNone (safeLink (Some "javascript:alert(1)")) "javascript"
            Expect.isNone (safeLink (Some "ftp://example.org")) "ftp"
            Expect.isNone (safeLink (Some "example.org")) "ohne Schema"
            Expect.isNone (safeLink None) "leer"
    ]

/// Ein Formular mit allen Feldern, an der Kategorie `categoryId`.
let private filledForm (categoryId: Guid) : FactsheetForm =
    { newForm (Some categoryId) with
        Provider = "Beispiel Versicherung AG"
        CustomerNumber = "KN-0000-1234"
        RunsUntil = DateField.ValidDate (DateTime(2027, 3, 31))
        RenewsByMonths = "12"
        NoticeCount = "3"
        NoticeUnit = NoticeMonths
        PortalUrl = "https://portal.example.org/login"
        CancellationUrl = "https://example.org/kuendigen"
        Note = "Selbstbeteiligung 150 €" }

[<Tests>]
let formTests =
    testList "Steckbriefe: Formular" [
        testCase "Jeder Satz der Prüfung im Server gehört zu einem Feld" <| fun () ->
            let texts =
                [ FactsheetCategoryUnknownText, CategoryField
                  FactsheetCategoryNotAnchorableText, CategoryField
                  FactsheetPersonUnknownText, PersonField
                  FactsheetProviderRequiredText, ProviderField
                  FactsheetProviderTooLongText, ProviderField
                  FactsheetCustomerNumberTooLongText, NumberField
                  FactsheetRunsUntilOutOfRangeText, RunsUntilField
                  FactsheetRenewsByMonthsText, RenewsField
                  FactsheetNoticeNotPositiveText, NoticeField
                  FactsheetNoticeTooLongText, NoticeField
                  FactsheetPortalUrlInvalidText, PortalField
                  FactsheetPortalUrlTooLongText, PortalField
                  FactsheetCancellationUrlInvalidText, CancellationField
                  FactsheetCancellationUrlTooLongText, CancellationField
                  FactsheetNoteTooLongText, NoteField ]
            for text, field in texts do
                Expect.equal (fieldOfError text) (Some field) text
            Expect.isNone (fieldOfError "Etwas anderes.") "fremder Satz"

        testCase "Alle Fehler stehen auf einmal am Feld, die Eingaben bleiben" <| fun () ->
            let form =
                { newForm None with
                    Kind = Subscription
                    RunsUntil = DateField.InvalidDate "31.13.2027"
                    RenewsByMonths = "-1"
                    NoticeCount = "drei"
                    PortalUrl = "javascript:alert(1)" }
            match formToSave form with
            | Ok _ -> failtest "Fehler erwartet"
            | Error messages ->
                let checkedForm = withErrors messages form
                let fields = checkedForm.Errors |> Map.toList |> List.map fst |> Set.ofList
                Expect.equal
                    fields
                    (Set.ofList [ CategoryField; ProviderField; RunsUntilField; RenewsField; NoticeField; PortalField ])
                    "jedes Feld mit Fehler"
                Expect.equal checkedForm.PortalUrl "javascript:alert(1)" "Eingabe bleibt"
                Expect.equal checkedForm.NoticeCount "drei" "Eingabe bleibt"
                Expect.isEmpty checkedForm.GeneralErrors "kein Satz ohne Feld"

        testCase "Ein freier Steckbrief braucht keinen Anbieter, leere Felder gehen als nicht gesetzt" <| fun () ->
            let categoryId = Guid.NewGuid()
            let save = formToSave { newForm (Some categoryId) with Kind = Free; Provider = "  " } |> ok "frei"
            Expect.equal save { newFactsheetSave categoryId Free with Provider = None } "leer"

        testCase "Die Zeile Ergibt zeigt beim Tippen denselben Termin wie das Lesemodell nach dem Speichern" <| fun () ->
            // Beide aus `Shared.Factsheets.deadlineFor`; der Tag ist der Berliner Tag des Servers (`FactsheetFixture.now`).
            let _anchor, connect = FactsheetFixture.isolated ()
            let api = FactsheetFixture.api connect
            let names = [ "Haft"; "Strom"; "Kino"; "Glas"; "Alt" ]
            let categories = names |> List.map (fun n -> ({ Id = Guid.NewGuid(); Name = n } : Server.YnabClient.YnabListedCategory))
            CategoryLayoutFixture.fillList connect [ { Id = Guid.NewGuid(); Name = "Verträge"; Categories = categories } ]
            let berlinToday = TimeZoneInfo.ConvertTimeFromUtc(FactsheetFixture.now, FactsheetFixture.berlin).Date
            let forms =
                [ filledForm categories.[0].Id
                  { filledForm categories.[1].Id with RunsUntil = DateField.ValidDate (DateTime(2026, 12, 20)); NoticeCount = "6"; NoticeUnit = NoticeWeeks }
                  { filledForm categories.[2].Id with RunsUntil = DateField.EmptyDate; RenewsByMonths = ""; NoticeCount = "1" }
                  { filledForm categories.[3].Id with State = Cancelled; RunsUntil = DateField.ValidDate (DateTime(2027, 1, 31)) }
                  { filledForm categories.[4].Id with RunsUntil = DateField.ValidDate (DateTime(2020, 1, 31)); RenewsByMonths = ""; NoticeCount = "" } ]
            for form in forms do
                let id = api.saveFactsheet (formToSave form |> ok "Formular") |> run |> ok "speichern"
                let stored = (api.getFactsheetOverview () |> run |> ok "Lesemodell").Factsheets |> List.find (fun v -> v.Factsheet.Id = id)
                Expect.equal (formPreview berlinToday form) stored.Deadline $"Ergibt für {form.CategoryId}"

        testCase "Ein gespeicherter Steckbrief kommt im Formular mit denselben Werten zurück" <| fun () ->
            let categoryId = Guid.NewGuid()
            let save = formToSave (filledForm categoryId) |> ok "Formular"
            let stored : Factsheet =
                { Id = Guid.NewGuid(); CategoryId = categoryId; Kind = save.Kind; State = save.State; Provider = save.Provider
                  CustomerNumber = save.CustomerNumber; RunsUntil = save.RunsUntil; RenewsByMonths = save.RenewsByMonths
                  NoticePeriod = save.NoticePeriod; PortalUrl = save.PortalUrl; CancellationUrl = save.CancellationUrl
                  Note = save.Note; PersonId = save.PersonId; CreatedAt = today; ChangedAt = today }
            let again = formToSave (formOf stored) |> ok "wieder"
            Expect.equal again { save with Id = Some stored.Id } "Rundlauf über das Formular"
    ]

// ============================================
// update mit Ports
// ============================================

type private Calls = { mutable Saves: FactsheetSave list; mutable Deletes: Guid list; mutable Marks: Guid list; mutable Unmarks: Guid list; mutable Loads: int }

let private fakePorts (calls: Calls) (overview: unit -> FactsheetOverview) : Components.Factsheets.State.FactsheetPorts =
    { LoadOverview = fun () -> calls.Loads <- calls.Loads + 1; async { return Ok (overview ()) }
      LoadPersons = fun () -> async { return Ok [] }
      Save = fun save -> calls.Saves <- calls.Saves @ [ save ]; async { return Ok (Guid.NewGuid()) }
      Delete = fun id -> calls.Deletes <- calls.Deletes @ [ id ]; async { return Ok () }
      MarkNotNeeded = fun id -> calls.Marks <- calls.Marks @ [ id ]; async { return Ok () }
      UnmarkNotNeeded = fun id -> calls.Unmarks <- calls.Unmarks @ [ id ]; async { return Ok () } }

let private newCalls () = { Saves = []; Deletes = []; Marks = []; Unmarks = []; Loads = 0 }

let private loaded (overview: FactsheetOverview) : Model =
    { initAt today with Overview = Types.Success overview; Persons = Types.Success [] }

let private step (ports: Components.Factsheets.State.FactsheetPorts) (model: Model) (msg: Msg) =
    Components.Factsheets.State.updateWith ports msg model |> fst

[<Tests>]
let updateTests =
    testList "Steckbriefe: update" [
        testCase "Ein zweiter Klick auf die gewählte Karte wählt ab, Esc ebenso" <| fun () ->
            let v = viewOf "G" NoDeadline (sheet (Guid.NewGuid()) Free Running "Topf")
            let ports = fakePorts (newCalls ()) (fun () -> overviewOf [ v ])
            let model = loaded (overviewOf [ v ])
            let chosen = step ports model (CardClicked v.Factsheet.Id)
            Expect.equal chosen.Panel (Reading v.Factsheet.Id) "gewählt"
            Expect.equal (step ports chosen (CardClicked v.Factsheet.Id)).Panel Idle "zweiter Klick"
            Expect.equal (step ports chosen CloseDetail).Panel Idle "Esc"

        testCase "Beim Betreten steht die erste Gruppe des Korbs offen, späteres Nachlesen ändert das Klappen nicht" <| fun () ->
            let inbox =
                { overviewOf [] with
                    CategoriesWithoutFactsheet =
                        [ { CategoryId = Guid.NewGuid(); CategoryName = "Hausrat"; GroupName = "Versicherungen" }
                          { CategoryId = Guid.NewGuid(); CategoryName = "Friseur"; GroupName = "Alltag" } ] }
            let ports = fakePorts (newCalls ()) (fun () -> inbox)
            let entered = step ports (initAt today) (Entered today)
            let shown = step ports entered (OverviewLoaded (Ok inbox))
            Expect.equal shown.OpenInboxGroups (Set.singleton "Versicherungen") "erste Gruppe offen"
            let closed = step ports shown (ToggleInboxGroup "Versicherungen")
            let reread = step ports closed (OverviewLoaded (Ok inbox))
            Expect.isEmpty reread.OpenInboxGroups "zugeklappt bleibt zu"

        testCase "Ein Formular mit Fehlern geht nicht an den Server" <| fun () ->
            let calls = newCalls ()
            let ports = fakePorts calls (fun () -> overviewOf [])
            let model = step ports (loaded (overviewOf [])) (StartNew None)
            let after = step ports model Save
            Expect.isEmpty calls.Saves "kein Aufruf"
            match after.Panel with
            | Form form -> Expect.isNonEmpty (errorsAt CategoryField form) "Kategorie fehlt am Feld"
            | other -> failtestf "Formular erwartet, bekam %A" other

        testCase "Eine Ablehnung des Servers steht am Feld, die Eingaben bleiben" <| fun () ->
            let calls = newCalls ()
            let ports = fakePorts calls (fun () -> overviewOf [])
            let categoryId = Guid.NewGuid()
            let model = step ports (loaded (overviewOf [])) (StartNew (Some categoryId))
            let model = step ports model (FormChanged (SetProvider "Beispiel AG"))
            let saving = step ports model Save
            Expect.equal calls.Saves.Length 1 "ein Aufruf"
            Expect.equal (step ports saving Save) saving "zweites Speichern wartet"
            let answered = step ports saving (Saved (Error [ FactsheetCategoryNotAnchorableText; "Etwas anderes." ]))
            match answered.Panel with
            | Form form ->
                Expect.equal (errorsAt CategoryField form) [ FactsheetCategoryNotAnchorableText ] "am Feld"
                Expect.equal form.GeneralErrors [ "Etwas anderes." ] "ohne Feld"
                Expect.equal form.Provider "Beispiel AG" "Eingabe bleibt"
                Expect.equal form.Status Editing "wieder bearbeitbar"
            | other -> failtestf "Formular erwartet, bekam %A" other

        testCase "Keiner nötig geht bei einem Doppeltipp nur einmal an den Server" <| fun () ->
            let calls = newCalls ()
            let ports = fakePorts calls (fun () -> overviewOf [])
            let categoryId = Guid.NewGuid()
            let model = step ports (loaded (overviewOf [])) (MarkNotNeeded categoryId)
            let model = step ports model (MarkNotNeeded categoryId)
            Expect.equal calls.Marks [ categoryId ] "einmal"
            let model = step ports model (Marked (categoryId, Ok ()))
            Expect.isFalse (model.Pending.Contains categoryId) "frei"
            Expect.equal calls.Loads 1 "liest neu"

        testCase "Löschen fragt erst nach und geht nach dem Bestätigen einmal an den Server" <| fun () ->
            let calls = newCalls ()
            let v = viewOf "G" NoDeadline (sheet (Guid.NewGuid()) Free Running "Topf")
            let ports = fakePorts calls (fun () -> overviewOf [])
            let model = step ports (loaded (overviewOf [ v ])) (CardClicked v.Factsheet.Id)
            let model = step ports model StartEdit
            let asked = step ports model AskDelete
            Expect.isEmpty calls.Deletes "erst die Rückfrage"
            let cancelled = step ports asked CancelDelete
            Expect.equal cancelled model "Abbrechen"
            let deleting = step ports asked ConfirmDelete
            let deleting = step ports deleting ConfirmDelete
            Expect.equal calls.Deletes [ v.Factsheet.Id ] "einmal"
            Expect.equal (step ports deleting (Deleted (Ok ()))).Panel Idle "danach die Übersicht"
    ]

/// Die Ports auf `FactsheetApi` einer eigenen Datenbank.
let private apiPorts (api: Shared.Api.FactsheetApi) : Components.Factsheets.State.FactsheetPorts =
    { LoadOverview = api.getFactsheetOverview
      LoadPersons = api.getPersons
      Save = api.saveFactsheet
      Delete = api.deleteFactsheet
      MarkNotNeeded = api.markNoFactsheetNeeded
      UnmarkNotNeeded = api.unmarkNoFactsheetNeeded }

/// Führt `msg` aus und danach jede Antwort der Cmds, bis keine mehr kommt (Remoting-Aufrufe laufen hier gegen die
/// In-Memory-Datenbank, nicht über `Client.Api`).
let rec private settle (ports: Components.Factsheets.State.FactsheetPorts) (model: Model) (msg: Msg) : Model =
    let model, cmd = Components.Factsheets.State.updateWith ports msg model
    let answers = System.Collections.Concurrent.BlockingCollection<Msg>()
    cmd |> List.iter (fun effect -> effect answers.Add)
    let mutable current = model
    for _ in 1 .. List.length cmd do
        let mutable answer = Unchecked.defaultof<Msg>
        if answers.TryTake(&answer, 5000) then current <- settle ports current answer
        else failtest "keine Antwort innerhalb von 5 s"
    current

let private overviewNow (model: Model) =
    match model.Overview with
    | Types.Success overview -> overview
    | other -> failtestf "Lesemodell erwartet, bekam %A" other

// Eigene In-Memory-Datenbank je Fall (`FactsheetFixture.isolated`), keine geteilte Tabelle.
[<Tests>]
let flowTests =
    testList "Steckbriefe: Anlegen aus dem Eingangskorb bis Löschen über FactsheetApi" [
        testCase "Anlegen, Bearbeiten und Löschen zeigen den neuen Stand ohne Neuladen, der Korb folgt" <| fun () ->
            let _anchor, connect = FactsheetFixture.isolated ()
            let api = FactsheetFixture.api connect
            let hausrat = ({ Id = Guid.NewGuid(); Name = "Hausrat" } : Server.YnabClient.YnabListedCategory)
            CategoryLayoutFixture.fillList connect [ { Id = Guid.NewGuid(); Name = "Versicherungen"; Categories = [ hausrat ] } ]
            let ports = apiPorts api
            let model = settle ports (initAt today) (Entered today)
            let inbox m = (overviewNow m).CategoriesWithoutFactsheet |> List.map (fun c -> c.CategoryId)
            Expect.equal (inbox model) [ hausrat.Id ] "im Korb"
            let model = settle ports model (StartNew (Some hausrat.Id))
            let model = settle ports model (FormChanged (SetProvider "Beispiel Hausrat AG"))
            let model = settle ports model Save
            let created = (overviewNow model).Factsheets |> List.exactlyOne
            Expect.equal model.Panel (Reading created.Factsheet.Id) "neuer Steckbrief gewählt"
            Expect.isEmpty (inbox model) "nicht mehr im Korb"
            let model = settle ports model StartEdit
            let model = settle ports model (FormChanged (SetCustomerNumber "KN-1"))
            let model = settle ports model Save
            Expect.equal ((overviewNow model).Factsheets |> List.exactlyOne).Factsheet.CustomerNumber (Some "KN-1") "bearbeitet"
            let model = settle ports model StartEdit
            let model = settle ports model AskDelete
            let model = settle ports model ConfirmDelete
            Expect.isEmpty (overviewNow model).Factsheets "gelöscht"
            Expect.equal (inbox model) [ hausrat.Id ] "wieder im Korb"
            Expect.equal model.Panel Idle "Übersicht"

        testCase "Keiner nötig nimmt die Kategorie aus dem Korb, Zurückholen bringt sie zurück" <| fun () ->
            let _anchor, connect = FactsheetFixture.isolated ()
            let api = FactsheetFixture.api connect
            let essen = ({ Id = Guid.NewGuid(); Name = "Essen" } : Server.YnabClient.YnabListedCategory)
            CategoryLayoutFixture.fillList connect [ { Id = Guid.NewGuid(); Name = "Alltag"; Categories = [ essen ] } ]
            let ports = apiPorts api
            let model = settle ports (initAt today) (Entered today)
            let model = settle ports model (MarkNotNeeded essen.Id)
            Expect.isEmpty (overviewNow model).CategoriesWithoutFactsheet "aus dem Korb"
            Expect.equal ((overviewNow model).NoFactsheetNeeded |> List.map (fun c -> c.CategoryId)) [ essen.Id ] "ausgeblendet"
            let model = settle ports model (Unmark essen.Id)
            Expect.equal ((overviewNow model).CategoriesWithoutFactsheet |> List.map (fun c -> c.CategoryId)) [ essen.Id ] "zurück"
            Expect.isEmpty (overviewNow model).NoFactsheetNeeded "nicht mehr ausgeblendet"
    ]
