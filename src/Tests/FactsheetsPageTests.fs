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
      CancellationUrl = None; DocumentsUrl = None; Note = None; PersonId = None; CreatedAt = today; ChangedAt = today }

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
        DocumentsUrl = "https://paperless.example/documents?correspondent__id__in=16"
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
                  FactsheetDocumentsUrlInvalidText, DocumentsField
                  FactsheetDocumentsUrlTooLongText, DocumentsField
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
                    PortalUrl = "javascript:alert(1)"
                    DocumentsUrl = "paperless.example/documents" }
            match formToSave form with
            | Ok _ -> failtest "Fehler erwartet"
            | Error messages ->
                let checkedForm = withErrors messages form
                let fields = checkedForm.Errors |> Map.toList |> List.map fst |> Set.ofList
                Expect.equal
                    fields
                    (Set.ofList [ CategoryField; ProviderField; RunsUntilField; RenewsField; NoticeField; PortalField; DocumentsField ])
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
                  DocumentsUrl = save.DocumentsUrl
                  Note = save.Note; PersonId = save.PersonId; CreatedAt = today; ChangedAt = today }
            let again = formToSave (formOf stored) |> ok "wieder"
            Expect.equal again { save with Id = Some stored.Id } "Rundlauf über das Formular"
    ]

// ============================================
// update mit Ports
// ============================================

type private Calls = { mutable Saves: FactsheetSave list; mutable Deletes: Guid list; mutable Marks: Guid list; mutable Unmarks: Guid list; mutable Loads: int; mutable PersonLoads: int }

let private fakePorts (calls: Calls) (overview: unit -> FactsheetOverview) : Components.Factsheets.State.FactsheetPorts =
    { LoadOverview = fun () -> calls.Loads <- calls.Loads + 1; async { return Ok (overview ()) }
      LoadPersons = fun () -> calls.PersonLoads <- calls.PersonLoads + 1; async { return Ok [] }
      Save = fun save -> calls.Saves <- calls.Saves @ [ save ]; async { return Ok (Guid.NewGuid()) }
      Delete = fun id -> calls.Deletes <- calls.Deletes @ [ id ]; async { return Ok () }
      MarkNotNeeded = fun id -> calls.Marks <- calls.Marks @ [ id ]; async { return Ok () }
      UnmarkNotNeeded = fun id -> calls.Unmarks <- calls.Unmarks @ [ id ]; async { return Ok () } }

let private newCalls () = { Saves = []; Deletes = []; Marks = []; Unmarks = []; Loads = 0; PersonLoads = 0 }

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
            let shown = step ports entered (OverviewLoaded (entered.OverviewReadVersion, Ok inbox))
            Expect.equal shown.OpenInboxGroups (Set.singleton "Versicherungen") "erste Gruppe offen"
            let closed = step ports shown (ToggleInboxGroup "Versicherungen")
            let closed = step ports closed (Marked (Guid.NewGuid(), Ok ()))
            let reread = step ports closed (OverviewLoaded (closed.OverviewReadVersion, Ok inbox))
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


// ============================================
// Review-Lauf 16.12. (factsheets-rxszj): Lesenummer, Wiederbetreten, Fehlerorte, Sperren
// ============================================

let private cat (id: Guid) (name: string) : CategoryWithoutFactsheet = { CategoryId = id; CategoryName = name; GroupName = "G" }

let private state = Components.Factsheets.State.updateWith

[<Tests>]
let readOrderTests =
    testList "Steckbriefe: Lesen in der richtigen Folge" [
        // Bug: jede Antwort auf ein Lesen wurde übernommen, auch eine überholte. Zwei schnelle „Keiner nötig“ holten so
        // die zweite Kategorie zurück in den Korb (die erste Antwort kam nach der zweiten).
        testCase "Eine überholte Antwort auf das Lesen holt eine ausgeblendete Kategorie nicht zurück in den Korb" <| fun () ->
            let a, b = Guid.NewGuid(), Guid.NewGuid()
            let both = { overviewOf [] with CategoriesWithoutFactsheet = [ cat a "A"; cat b "B" ] }
            let onlyB = { overviewOf [] with CategoriesWithoutFactsheet = [ cat b "B" ]; NoFactsheetNeeded = [ cat a "A" ] }
            let none = { overviewOf [] with NoFactsheetNeeded = [ cat a "A"; cat b "B" ] }
            let ports = fakePorts (newCalls ()) (fun () -> both)
            let m = step ports (loaded both) (MarkNotNeeded a)
            let m = step ports m (Marked (a, Ok ()))
            let first = m.OverviewReadVersion
            let m = step ports m (MarkNotNeeded b)
            let m = step ports m (Marked (b, Ok ()))
            let m = step ports m (OverviewLoaded (m.OverviewReadVersion, Ok none))
            let m = step ports m (OverviewLoaded (first, Ok onlyB))
            Expect.isEmpty (overviewNow m).CategoriesWithoutFactsheet "B bleibt ausgeblendet"

        // Bug: eine alte Antwort nach `Saved (Ok id)` kannte den neuen Steckbrief nicht und setzte das Panel auf Idle.
        testCase "Eine überholte Antwort nach dem Speichern lässt den neuen Steckbrief gewählt" <| fun () ->
            let categoryId = Guid.NewGuid()
            let ports = fakePorts (newCalls ()) (fun () -> overviewOf [])
            let m = step ports (loaded (overviewOf [])) (MarkNotNeeded (Guid.NewGuid()))
            let m = step ports m (Marked (Guid.NewGuid(), Ok ()))
            let old = m.OverviewReadVersion
            let m = step ports m (StartNew (Some categoryId))
            let m = step ports m (FormChanged (SetProvider "Beispiel AG"))
            let m = step ports m Save
            let newId = Guid.NewGuid()
            let m = step ports m (Saved (Ok newId))
            let m = step ports m (OverviewLoaded (old, Ok (overviewOf [])))
            Expect.equal m.Panel (Reading newId) "bleibt gewählt"
            let created = viewOf "G" NoDeadline { sheet categoryId Insurance Running "Beispiel AG" with Id = newId }
            let m = step ports m (OverviewLoaded (m.OverviewReadVersion, Ok (overviewOf [ created ])))
            Expect.equal m.Panel (Reading newId) "nach der aktuellen Antwort gewählt"

        testCase "Ein Ladefehler zeigt den Fehler, Wiederholen liest neu und eine alte Antwort danach zählt nicht" <| fun () ->
            let calls = newCalls ()
            let v = viewOf "G" NoDeadline (sheet (Guid.NewGuid()) Free Running "Topf")
            let ports = fakePorts calls (fun () -> overviewOf [ v ])
            let entered = step ports (initAt today) (Entered today)
            let failed = step ports entered (OverviewLoaded (entered.OverviewReadVersion, Error "weg"))
            Expect.equal failed.Overview (Types.Failure "weg") "Fehler"
            let retried = step ports failed Reload
            Expect.equal retried.Overview Types.Loading "lädt"
            Expect.equal calls.Loads 2 "zweites Lesen"
            let stale = step ports retried (OverviewLoaded (entered.OverviewReadVersion, Ok (overviewOf [])))
            Expect.equal stale.Overview Types.Loading "alte Antwort verworfen"
            let shown = step ports stale (OverviewLoaded (retried.OverviewReadVersion, Ok (overviewOf [ v ])))
            Expect.equal (overviewNow shown).Factsheets [ v ] "neuer Stand"

        testCase "Nur die Antwort auf das Lesen beim Betreten klappt die erste Gruppe auf, Wiederholen nach einem Fehler nicht" <| fun () ->
            let inbox = { overviewOf [] with CategoriesWithoutFactsheet = [ cat (Guid.NewGuid()) "Hausrat" ] }
            let ports = fakePorts (newCalls ()) (fun () -> inbox)
            let entered = step ports (initAt today) (Entered today)
            let failed = step ports entered (OverviewLoaded (entered.OverviewReadVersion, Error "weg"))
            let retried = step ports failed Reload
            let shown = step ports retried (OverviewLoaded (retried.OverviewReadVersion, Ok inbox))
            Expect.isEmpty shown.OpenInboxGroups "nach Wiederholen zu"
            let again = step ports shown (Entered today)
            let opened = step ports again (OverviewLoaded (again.OverviewReadVersion, Ok inbox))
            Expect.equal opened.OpenInboxGroups (Set.singleton "G") "beim Betreten offen"
    ]

[<Tests>]
let reenterAndErrorTests =
    testList "Steckbriefe: Wiederbetreten und Fehlerorte" [
        // Bug: `Entered` setzte das ganze Modell zurück, ein halb ausgefülltes Formular war nach einem Seitenwechsel weg.
        testCase "Ein offenes Formular bleibt beim Wiederbetreten mit seinen Eingaben stehen, eine Auswahl nicht" <| fun () ->
            let v = viewOf "G" NoDeadline (sheet (Guid.NewGuid()) Free Running "Topf")
            let ports = fakePorts (newCalls ()) (fun () -> overviewOf [ v ])
            let m = step ports (loaded (overviewOf [ v ])) (StartNew None)
            let m = step ports m (FormChanged (SetProvider "Halb getippt"))
            let back = step ports m (Entered today)
            match back.Panel with
            | Form form -> Expect.equal form.Provider "Halb getippt" "Eingabe bleibt"
            | other -> failtestf "Formular erwartet, bekam %A" other
            let chosen = step ports (loaded (overviewOf [ v ])) (CardClicked v.Factsheet.Id)
            Expect.equal (step ports chosen (Entered today)).Panel Idle "Auswahl beginnt von vorn"

        // Bug: ein gescheitertes Nachlesen nach dem Speichern stand nur im Korb, also bei offenem Panel nirgends.
        testCase "Ein gescheitertes Nachlesen steht seitenweit, der Stand bleibt, Wiederholen liest still neu" <| fun () ->
            let calls = newCalls ()
            let v = viewOf "G" NoDeadline (sheet (Guid.NewGuid()) Free Running "Topf")
            let ports = fakePorts calls (fun () -> overviewOf [ v ])
            let m = step ports (loaded (overviewOf [ v ])) (Marked (Guid.NewGuid(), Ok ()))
            let m = step ports m (OverviewLoaded (m.OverviewReadVersion, Error "weg"))
            Expect.equal m.RereadError (Some "Der neue Stand ließ sich nicht laden. weg") "seitenweit"
            Expect.isNone m.ActionError "nicht im Korb"
            Expect.equal (overviewNow m).Factsheets [ v ] "Stand bleibt"
            let retried = step ports m Reload
            Expect.equal (overviewNow retried).Factsheets [ v ] "kein Skelett"
            Expect.isNone retried.RereadError "Satz weg"
            Expect.equal calls.Loads 2 "liest neu"

        testCase "Ohne geladene Personen ist „läuft auf“ gesperrt, Nochmal laden liest sie einmal neu" <| fun () ->
            let calls = newCalls ()
            let ports = fakePorts calls (fun () -> overviewOf [])
            let m = { loaded (overviewOf []) with Persons = Types.Failure "weg" }
            Expect.equal (personFieldState m.Persons) (PersonsFailed "Die Personen ließen sich nicht laden. weg") "Fehler am Feld"
            let m = step ports m ReloadPersons
            let m = step ports m ReloadPersons
            Expect.equal calls.PersonLoads 1 "einmal"
            Expect.equal (personFieldState m.Persons) PersonsPending "gesperrt, solange sie laden"
            let m = step ports m (PersonsLoaded (Ok []))
            Expect.equal (personFieldState m.Persons) (PersonsReady []) "wählbar"

        testCase "Die Kategorie-Auswahl setzt das Feld und schließt, Esc schließt erst die Auswahl" <| fun () ->
            let categoryId = Guid.NewGuid()
            let ports = fakePorts (newCalls ()) (fun () -> overviewOf [])
            let m = step ports (loaded (overviewOf [])) (StartNew None)
            let m = step ports m OpenCategoryPicker
            Expect.isTrue m.CategoryPickerOpen "offen"
            let escaped = step ports m CloseDetail
            Expect.isFalse escaped.CategoryPickerOpen "Esc schließt die Auswahl"
            Expect.isTrue (match escaped.Panel with Form _ -> true | _ -> false) "Formular bleibt"
            let picked = step ports m (CategoryPicked categoryId)
            Expect.isFalse picked.CategoryPickerOpen "zu"
            Expect.isTrue (match picked.Panel with Form f -> f.CategoryId = Some categoryId | _ -> false) "gesetzt"
    ]

/// Führt das Cmd aus und gibt die erste Antwort zurück (der Port wirft, also kommt der Zweig ohne Antwort).
let private firstAnswer (cmd: Elmish.Cmd<Msg>) : Msg =
    let answers = System.Collections.Concurrent.BlockingCollection<Msg>()
    cmd |> List.iter (fun effect -> effect answers.Add)
    let mutable answer = Unchecked.defaultof<Msg>
    if answers.TryTake(&answer, 5000) then answer else failtest "keine Antwort innerhalb von 5 s"

[<Tests>]
let noAnswerTests =
    testList "Steckbriefe: keine Antwort vom Server" [
        // Bug: nach Löschen, „Keiner nötig“ und „Zurückholen“ ohne Antwort stand „bitte noch einmal speichern“, und nach
        // einem gescheiterten Löschen las die Seite nicht neu.
        testCase "Jeder Aufruf ohne Antwort nennt seinen eigenen offenen Ausgang und liest danach neu" <| fun () ->
            let calls = newCalls ()
            let v = viewOf "G" NoDeadline (sheet (Guid.NewGuid()) Free Running "Topf")
            let throwing : Components.Factsheets.State.FactsheetPorts =
                { fakePorts calls (fun () -> overviewOf [ v ]) with
                    Delete = fun _ -> async { return failwith "Netz weg" }
                    MarkNotNeeded = fun _ -> async { return failwith "Netz weg" }
                    UnmarkNotNeeded = fun _ -> async { return failwith "Netz weg" } }
            let m = step throwing (loaded (overviewOf [ v ])) (CardClicked v.Factsheet.Id)
            let m = step throwing m StartEdit
            let m = step throwing m AskDelete
            let m, cmd = state throwing ConfirmDelete m
            let answer = firstAnswer cmd
            Expect.equal answer (Deleted (Error Components.Factsheets.State.deleteNoAnswerText)) "Löschen"
            let loads = calls.Loads
            let m = step throwing m answer
            Expect.equal calls.Loads (loads + 1) "liest nach dem Löschen neu"
            Expect.isTrue (match m.Panel with Form f -> f.Status = Editing | _ -> false) "wieder bearbeitbar"
            let c = Guid.NewGuid()
            let _, cmd = state throwing (MarkNotNeeded c) (loaded (overviewOf []))
            let answer = firstAnswer cmd
            Expect.equal answer (Marked (c, Error [ Components.Factsheets.State.markNoAnswerText ])) "Keiner nötig"
            let _, cmd = state throwing (Unmark c) (loaded (overviewOf []))
            let answer = firstAnswer cmd
            Expect.equal answer (Unmarked (c, Error Components.Factsheets.State.unmarkNoAnswerText)) "Zurückholen"
            let afterUnmark = step throwing (step throwing (loaded (overviewOf [])) (Unmark c)) answer
            Expect.equal afterUnmark.ActionError (Some Components.Factsheets.State.unmarkNoAnswerText) "im Korb"
    ]

// ============================================
// Sperren über mehrere Nachrichten (Doktrin Punkt 20)
// ============================================

type private InboxEvent =
    | Tap
    | AnswerOk
    | AnswerError

/// Alle Folgen der Länge `n` über die Ereignisse.
let rec private sequencesOf (n: int) : InboxEvent list list =
    if n = 0 then [ [] ]
    else [ for rest in sequencesOf (n - 1) do for e in [ Tap; AnswerOk; AnswerError ] -> e :: rest ]

[<Tests>]
let lockTests =
    testList "Steckbriefe: Sperren über mehrere Nachrichten" [
        testCase "„Keiner nötig“ und „Zurückholen“ gehen in jeder Folge von Tipps und Antworten nur einmal gleichzeitig an den Server" <| fun () ->
            for unmark in [ false; true ] do
                for events in sequencesOf 5 do
                    let calls = newCalls ()
                    let ports = fakePorts calls (fun () -> overviewOf [])
                    let c = Guid.NewGuid()
                    // Orakel ohne den getesteten Code: ein Aufruf zur Zeit, eine Antwort nur auf einen laufenden Aufruf.
                    let mutable outstanding = false
                    let mutable expectedCalls = 0
                    let mutable expectedLoads = 0
                    let mutable expectedError = false
                    let mutable model = loaded (overviewOf [])
                    for e in events do
                        match e with
                        | Tap ->
                            if not outstanding then
                                outstanding <- true
                                expectedCalls <- expectedCalls + 1
                                expectedError <- false
                            model <- step ports model (if unmark then Unmark c else MarkNotNeeded c)
                        | AnswerOk
                        | AnswerError when outstanding ->
                            outstanding <- false
                            expectedLoads <- expectedLoads + 1
                            expectedError <- (e = AnswerError)
                            let msg =
                                match unmark, e with
                                | false, AnswerOk -> Marked (c, Ok ())
                                | false, _ -> Marked (c, Error [ "abgelehnt" ])
                                | true, AnswerOk -> Unmarked (c, Ok ())
                                | true, _ -> Unmarked (c, Error "abgelehnt")
                            model <- step ports model msg
                        | _ -> ()
                    let label = $"%A{events} (Zurückholen: {unmark})"
                    let sent = if unmark then calls.Unmarks.Length else calls.Marks.Length
                    Expect.equal sent expectedCalls $"Aufrufe {label}"
                    Expect.equal calls.Loads expectedLoads $"Nachlesen {label}"
                    Expect.equal (model.Pending.Contains c) outstanding $"Sperre {label}"
                    Expect.equal model.ActionError (if expectedError then Some "abgelehnt" else None) $"Satz {label}"

        testCase "Schließen und Abbrechen während des Speicherns wirken nicht, erst die Antwort entscheidet" <| fun () ->
            let order (xs: 'a list) =
                let rec perms = function
                    | [] -> [ [] ]
                    | items -> [ for x in items do for rest in perms (List.filter ((<>) x) items) -> x :: rest ]
                perms xs
            for answerOk in [ true; false ] do
                let newId = Guid.NewGuid()
                let answer = if answerOk then Saved (Ok newId) else Saved (Error [ "abgelehnt" ])
                for events in order [ CancelForm; CloseDetail; answer ] do
                    let calls = newCalls ()
                    let ports = fakePorts calls (fun () -> overviewOf [])
                    let m = step ports (loaded (overviewOf [])) (StartNew (Some (Guid.NewGuid())))
                    let m = step ports m (FormChanged (SetProvider "Beispiel AG"))
                    let m = step ports m Save
                    // Orakel: vor der Antwort bleibt das Formular beim Speichern; danach wählt Ok den neuen Steckbrief,
                    // ein Fehler macht das Formular wieder bearbeitbar; jedes Schließen danach führt zur Übersicht.
                    let mutable expected = "saving"
                    let mutable model = m
                    for e in events do
                        model <- step ports model e
                        expected <-
                            match expected, e with
                            | "saving", Saved (Ok _) -> "reading"
                            | "saving", Saved (Error _) -> "editing"
                            | "saving", _ -> "saving"
                            | ("reading" | "editing"), (CancelForm | CloseDetail) -> "idle"
                            | other, _ -> other
                    let actual =
                        match model.Panel with
                        | Form { Status = Saving } -> "saving"
                        | Form { Status = Editing } -> "editing"
                        | Reading id when id = newId -> "reading"
                        | Idle -> "idle"
                        | other -> $"%A{other}"
                    Expect.equal actual expected $"%A{events}"
                    Expect.equal calls.Saves.Length 1 "einmal gespeichert"

        testCase "Löschen bleibt gesperrt, bis die Antwort da ist, und ist danach wieder frei" <| fun () ->
            let calls = newCalls ()
            let v = viewOf "G" NoDeadline (sheet (Guid.NewGuid()) Free Running "Topf")
            let ports = fakePorts calls (fun () -> overviewOf [ v ])
            let m = step ports (loaded (overviewOf [ v ])) (CardClicked v.Factsheet.Id)
            let m = step ports m StartEdit
            let m = step ports m AskDelete
            let deleting = step ports m ConfirmDelete
            for msg in [ AskDelete; ConfirmDelete; CancelForm; CloseDetail; Save ] do
                Expect.equal (step ports deleting msg).Panel deleting.Panel $"%A{msg} während des Löschens"
            let failed = step ports deleting (Deleted (Error "abgelehnt"))
            Expect.isTrue (match failed.Panel with Form f -> f.Status = Editing && f.GeneralErrors = [ "abgelehnt" ] | _ -> false) "frei mit Satz"
            let again = step ports (step ports failed AskDelete) ConfirmDelete
            Expect.equal calls.Deletes [ v.Factsheet.Id; v.Factsheet.Id ] "zweiter Versuch geht"
            ignore again
    ]

// ============================================
// Formular gegen die Prüfung des Servers (Grenzen)
// ============================================

[<Tests>]
let boundaryTests =
    testList "Steckbriefe: Formular und Server sind sich an den Grenzen einig" [
        testCase "Jede Grenze ist im Formular so gültig oder ungültig wie in Server.Validation.validateFactsheet" <| fun () ->
            let categoryId = Guid.NewGuid()
            let baseForm = { newForm (Some categoryId) with Provider = "Beispiel AG" }
            let baseSave = { newFactsheetSave categoryId Insurance with Provider = Some "Beispiel AG" }
            let notice count unit =
                { baseForm with NoticeCount = string count; NoticeUnit = unit },
                { baseSave with NoticePeriod = Some { Count = count; Unit = unit } }
            let renews months =
                { baseForm with RenewsByMonths = string months }, { baseSave with RenewsByMonths = Some months }
            let year y =
                let day = DateTime(y, 6, 30)
                { baseForm with RunsUntil = DateField.ValidDate day }, { baseSave with RunsUntil = Some day }
            let text n = String('x', n)
            let url n = "https://example.org/" + String('a', n - 20)
            let rows =
                [ "24 Monate", notice 24 NoticeMonths
                  "25 Monate", notice 25 NoticeMonths
                  "104 Wochen", notice 104 NoticeWeeks
                  "105 Wochen", notice 105 NoticeWeeks
                  "730 Tage", notice 730 NoticeDays
                  "731 Tage", notice 731 NoticeDays
                  "0 Tage", notice 0 NoticeDays
                  "verlängert 1", renews 1
                  "verlängert 0", renews 0
                  "verlängert 120", renews 120
                  "verlängert 121", renews 121
                  "Jahr 1900", year 1900
                  "Jahr 1899", year 1899
                  "Jahr 2999", year 2999
                  "Jahr 3000", year 3000
                  "Anbieter 200", ({ baseForm with Provider = text 200 }, { baseSave with Provider = Some (text 200) })
                  "Anbieter 201", ({ baseForm with Provider = text 201 }, { baseSave with Provider = Some (text 201) })
                  "Nummer 200", ({ baseForm with CustomerNumber = text 200 }, { baseSave with CustomerNumber = Some (text 200) })
                  "Nummer 201", ({ baseForm with CustomerNumber = text 201 }, { baseSave with CustomerNumber = Some (text 201) })
                  "Notiz 4000", ({ baseForm with Note = text 4000 }, { baseSave with Note = Some (text 4000) })
                  "Notiz 4001", ({ baseForm with Note = text 4001 }, { baseSave with Note = Some (text 4001) })
                  "Portal 2000", ({ baseForm with PortalUrl = url 2000 }, { baseSave with PortalUrl = Some (url 2000) })
                  "Portal 2001", ({ baseForm with PortalUrl = url 2001 }, { baseSave with PortalUrl = Some (url 2001) })
                  "Kündigen 2000", ({ baseForm with CancellationUrl = url 2000 }, { baseSave with CancellationUrl = Some (url 2000) })
                  "Kündigen 2001", ({ baseForm with CancellationUrl = url 2001 }, { baseSave with CancellationUrl = Some (url 2001) })
                  "Unterlagen 2000", ({ baseForm with DocumentsUrl = url 2000 }, { baseSave with DocumentsUrl = Some (url 2000) })
                  "Unterlagen 2001", ({ baseForm with DocumentsUrl = url 2001 }, { baseSave with DocumentsUrl = Some (url 2001) })
                  "Unterlagen ohne Schema", ({ baseForm with DocumentsUrl = "paperless.example" }, { baseSave with DocumentsUrl = Some "paperless.example" }) ]
            for label, (form, raw) in rows do
                let server = Server.Validation.validateFactsheet (Set.singleton categoryId) Set.empty raw
                match formToSave form, server with
                | Ok save, Ok _ -> Expect.equal save raw $"{label}: dasselbe"
                | Error client, Error expected -> Expect.equal client expected $"{label}: dieselben Sätze"
                | client, _ -> failtestf "%s: Formular %A, Server %A" label client server
    ]
