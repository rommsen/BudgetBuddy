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
    { newForm (Guid.NewGuid()) (Some categoryId) with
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
                { newForm (Guid.NewGuid()) None with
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
            let id = Guid.NewGuid()
            let save = formToSave { newForm id (Some categoryId) with Kind = Free; Provider = "  " } |> ok "frei"
            Expect.equal save { newFactsheetSave (NewFactsheet id) categoryId Free with Provider = None } "leer"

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
            Expect.equal again { save with Target = ExistingFactsheet stored.Id } "Rundlauf über das Formular"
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
      UnmarkNotNeeded = fun id -> calls.Unmarks <- calls.Unmarks @ [ id ]; async { return Ok () }
      NewId = Guid.NewGuid
      RevealField = fun _ _ -> () }

let private newCalls () = { Saves = []; Deletes = []; Marks = []; Unmarks = []; Loads = 0; PersonLoads = 0 }

let private loaded (overview: FactsheetOverview) : Model =
    { initAt today with Overview = Types.Success overview; Persons = Types.Success [] }

let private step (ports: Components.Factsheets.State.FactsheetPorts) (model: Model) (msg: Msg) =
    Components.Factsheets.State.updateWith ports msg model |> fst

/// Die Id des offenen Formulars, an die seine Antworten gebunden sind.
let private formIdOf (model: Model) : Guid =
    match model.Panel with
    | Form form -> saveTargetId form.Target
    | other -> failtestf "Formular erwartet, bekam %A" other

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
                        [ { CategoryId = Guid.NewGuid(); CategoryName = "Hausrat"; GroupName = "Versicherungen"; Target = None }
                          { CategoryId = Guid.NewGuid(); CategoryName = "Friseur"; GroupName = "Alltag"; Target = None } ] }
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
            let answered = step ports saving (Saved (formIdOf saving, Error (Rejected [ FactsheetCategoryNotAnchorableText; "Etwas anderes." ])))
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
            Expect.equal (step ports deleting (Deleted (v.Factsheet.Id, Ok ()))).Panel Idle "danach die Übersicht"
    ]

/// Die Ports auf `FactsheetApi` einer eigenen Datenbank.
let private apiPorts (api: Shared.Api.FactsheetApi) : Components.Factsheets.State.FactsheetPorts =
    { LoadOverview = api.getFactsheetOverview
      LoadPersons = api.getPersons
      Save = api.saveFactsheet
      Delete = api.deleteFactsheet
      MarkNotNeeded = api.markNoFactsheetNeeded
      UnmarkNotNeeded = api.unmarkNoFactsheetNeeded
      NewId = Guid.NewGuid
      RevealField = fun _ _ -> () }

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

let private cat (id: Guid) (name: string) : CategoryWithoutFactsheet = { CategoryId = id; CategoryName = name; GroupName = "G"; Target = None }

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
            let m = step ports m (Saved (formIdOf m, Ok newId))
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
            Expect.equal answer (Deleted (v.Factsheet.Id, Error Components.Factsheets.State.deleteNoAnswerText)) "Löschen"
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
            let failed = step ports deleting (Deleted (v.Factsheet.Id, Error "abgelehnt"))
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
            let id = Guid.NewGuid()
            let baseForm = { newForm id (Some categoryId) with Provider = "Beispiel AG" }
            let baseSave = { newFactsheetSave (NewFactsheet id) categoryId Insurance with Provider = Some "Beispiel AG" }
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
                let server = Server.Validation.validateFactsheet (Set.singleton categoryId) (Set.singleton categoryId) Set.empty raw
                match formToSave form, server with
                | Ok save, Ok _ -> Expect.equal save raw $"{label}: dasselbe"
                | Error client, Error expected -> Expect.equal client expected $"{label}: dieselben Sätze"
                | client, _ -> failtestf "%s: Formular %A, Server %A" label client server
    ]

// ============================================
// Eingaben gehen nicht still verloren (factsheets-grmc9, Doktrin Punkt 20)
// ============================================

/// Ein Schritt eines Nutzers oder eine Antwort des Servers.
type private FormEvent =
    /// Tippt einen neuen Anbieter.
    | TypeNew
    /// Tippt den Anbieter beim Öffnen zurück.
    | TypeBack
    /// Klickt die andere Karte.
    | ClickOther
    /// „+ Steckbrief“.
    | PlusNew
    /// Sprung aus dem Budget zur anderen Karte.
    | JumpOther
    /// Seitenwechsel und zurück, ohne Sprungziel.
    | Reenter
    /// „Abbrechen“, ✕ oder Wischen.
    | Cancel
    | Esc
    /// „Verwerfen“ in der Rückfrage.
    | Discard
    /// „Abbrechen“ in der Rückfrage.
    | Keep
    | SaveForm
    /// „Löschen“ und die Rückfrage bestätigen.
    | DeleteForm
    | AnswerGood
    /// Ablehnung: beim Speichern mit einem Satz am Feld Anbieter, beim Löschen ohne Feld. Wartet kein Formular, kommt sie
    /// verspätet für das offene Formular (oder ein längst geschlossenes) und ändert nichts.
    | AnswerRejected
    | AnswerMissing

/// Das Orakel: was die Task verlangt, ohne den getesteten Code.
type private OStatus =
    | OEdit
    | OSave
    | ODel

type private OPanel =
    | OIdle
    | ORead of Guid
    /// Formular: bearbeitet `existing` (sonst neu unter `newId`), Anbieter beim Öffnen, Anbieter jetzt, Status.
    | OForm of existing: Guid option * newId: Guid option * opened: string * text: string * status: OStatus

type private OLeave =
    | OToCard
    | OToNew
    | OToJump
    | OToClosed

/// `Reveals`: wie oft nach einer Ablehnung ein Feld angesteuert wurde (`RevealField`, factsheets-n5b2z).
type private Oracle = { Panel: OPanel; Asking: OLeave option; Waiting: bool; Saves: int; Deletes: int; Loads: int; Error: bool; Reveals: int }

let private allFormEvents =
    [ TypeNew; TypeBack; ClickOther; PlusNew; JumpOther; Reenter; Cancel; Esc; Discard; Keep; SaveForm; DeleteForm
      AnswerGood; AnswerRejected; AnswerMissing ]

/// Prüft ohne teuren Text, solange alles stimmt; erst bei einem Fehler entsteht die Meldung.
let private expectSame (actual: 'T) (expected: 'T) (what: string) (label: unit -> string) =
    if actual <> expected then failtestf "%s: %A erwartet, bekam %A (%s)" what expected actual (label ())

let rec private formSequences (n: int) : FormEvent list list =
    if n = 0 then [ [] ]
    else [ for rest in formSequences (n - 1) do for e in allFormEvents -> e :: rest ]

[<Tests>]
let discardTests =
    testList "Steckbriefe: Eingaben gehen nicht still verloren" [
        // Bug factsheets-grmc9: Eine andere Karte, „+ Steckbrief“ und der Sprung aus dem Budget ersetzten ein geändertes
        // Formular ohne Nachfrage; eine Antwort nach einem Wechsel fand ihr Formular nicht mehr (kein Neu-Lesen, Fehler weg
        // oder im neuen Formular).
        testCase "In jeder Folge verschwindet eine Eingabe nur nach „Verwerfen“ oder nach gelungenem Speichern oder Löschen" <| fun () ->
            let a = { sheet (Guid.NewGuid()) Free Running "Anbieter A" with Id = Guid.NewGuid() }
            let b = sheet (Guid.NewGuid()) Free Running "Anbieter B"
            let overview = overviewOf [ viewOf "G" NoDeadline a; viewOf "G" NoDeadline b ]
            let starts = [ "A unverändert", false, false; "A getippt", false, true; "neu getippt", true, true ]
            for name, startNew, typed in starts do
                for events in formSequences 4 do
                    let calls = newCalls ()
                    let revealed = ResizeArray<string>()
                    let ports = { fakePorts calls (fun () -> overview) with RevealField = fun selector _ -> revealed.Add selector }
                    // Wie `step`, führt aber die Cmds aus, damit `RevealField` ankommt (die übrigen Ports laufen schon beim
                    // Bauen des Cmd).
                    let step (ports: Components.Factsheets.State.FactsheetPorts) (model: Model) (msg: Msg) =
                        let next, cmd = Components.Factsheets.State.updateWith ports msg model
                        cmd |> List.iter (fun effect -> effect ignore)
                        next
                    let mutable model =
                        let m = loaded overview
                        if startNew then step ports m (StartNew (Some a.CategoryId))
                        else step ports (step ports m (CardClicked a.Id)) StartEdit
                    let startId = formIdOf model
                    let mutable oracle =
                        { Panel =
                            if startNew then OForm (None, Some startId, "", "", OEdit)
                            else OForm (Some a.Id, None, "Anbieter A", "Anbieter A", OEdit)
                          Asking = None; Waiting = false; Saves = 0; Deletes = 0; Loads = 0; Error = false; Reveals = 0 }
                    if typed then
                        model <- step ports model (FormChanged (SetProvider "Start"))
                        oracle <- { oracle with Panel = (match oracle.Panel with OForm (e, n, o, _, s) -> OForm (e, n, o, "Start", s) | p -> p) }
                    let formChangedNow () =
                        match oracle.Panel with
                        | OForm (_, _, opened, text, _) -> opened <> text
                        | _ -> false
                    let busy () =
                        match oracle.Panel with
                        | OForm (_, _, _, _, (OSave | ODel)) -> true
                        | _ -> false
                    let closedPanel () =
                        match oracle.Panel with
                        | OForm (Some id, _, _, _, _) -> ORead id
                        | _ -> OIdle
                    // Ein Weg aus dem Formular: gesperrt beim Schreiben, Rückfrage bei Änderung, sonst sofort.
                    let tryLeave (way: OLeave) (go: unit -> OPanel) =
                        match oracle.Panel with
                        | OForm _ when busy () -> ()
                        | OForm _ when formChangedNow () -> oracle <- { oracle with Asking = Some way }
                        | _ -> oracle <- { oracle with Panel = go (); Asking = None; Error = false }
                    // Welches Formular gerade offen ist: 0 das erste, jedes neue aus „+ Steckbrief“ die nächste Nummer. Je
                    // gesendetem Speichern steht hier, aus welchem Formular es kam.
                    let mutable newForms = 0
                    let mutable currentForm = 0
                    let mutable sentFrom : int list = []
                    let openNew () =
                        newForms <- newForms + 1
                        currentForm <- newForms
                        OForm (None, None, "", "", OEdit)
                    for i, e in List.indexed events do
                        let label () = $"{name}, %A{events}, Schritt {i}"
                        match e with
                        | TypeNew | TypeBack ->
                            match oracle.Panel with
                            | OForm (ex, n, opened, _, OEdit) ->
                                let text = if e = TypeNew then $"Getippt {i}" else opened
                                oracle <- { oracle with Panel = OForm (ex, n, opened, text, OEdit) }
                            | _ -> ()
                            let text = match oracle.Panel with OForm (_, _, opened, _, _) when e = TypeBack -> opened | _ -> $"Getippt {i}"
                            model <- step ports model (FormChanged (SetProvider text))
                        | ClickOther ->
                            match oracle.Panel with
                            | ORead id when id = b.Id -> oracle <- { oracle with Panel = OIdle }
                            | _ -> tryLeave OToCard (fun () -> ORead b.Id)
                            model <- step ports model (CardClicked b.Id)
                        | PlusNew ->
                            tryLeave OToNew openNew
                            model <- step ports model (StartNew None)
                        | JumpOther ->
                            oracle <- { oracle with Loads = oracle.Loads + 1; Asking = None }
                            if busy () then oracle <- { oracle with Waiting = true }
                            else tryLeave OToJump (fun () -> ORead b.Id)
                            model <- step ports (step ports model (EnterWith (OpenFactsheet b.Id))) (Entered today)
                        | Reenter ->
                            oracle <-
                                { oracle with
                                    Loads = oracle.Loads + 1
                                    Asking = None
                                    Panel = (match oracle.Panel with OForm _ as f -> f | _ -> OIdle) }
                            model <- step ports model (Entered today)
                        | Cancel ->
                            match oracle.Panel with
                            | OForm _ -> tryLeave OToClosed closedPanel
                            | _ -> oracle <- { oracle with Panel = OIdle }
                            model <- step ports model CancelForm
                        | Esc ->
                            match oracle.Panel, oracle.Asking with
                            | OForm _, Some _ -> oracle <- { oracle with Asking = None }
                            | OForm _, None -> tryLeave OToClosed closedPanel
                            | _ -> oracle <- { oracle with Panel = OIdle }
                            model <- step ports model CloseDetail
                        | Discard ->
                            match oracle.Asking with
                            | Some OToCard -> oracle <- { oracle with Panel = ORead b.Id; Asking = None; Error = false }
                            | Some OToNew -> oracle <- { oracle with Panel = openNew (); Asking = None; Error = false }
                            | Some OToJump -> oracle <- { oracle with Panel = ORead b.Id; Asking = None; Error = false }
                            | Some OToClosed -> oracle <- { oracle with Panel = closedPanel (); Asking = None; Error = false }
                            | None -> ()
                            model <- step ports model DiscardChanges
                        | Keep ->
                            oracle <- { oracle with Asking = None }
                            model <- step ports model KeepChanges
                        | SaveForm ->
                            match oracle.Panel with
                            | OForm (ex, n, opened, text, OEdit) ->
                                // Gültig: der bearbeitete freie Steckbrief immer, ein neuer (Versicherung) nur mit Anbieter
                                // und Kategorie; das neue Formular aus „+ Steckbrief“ im Kopf hat keine.
                                let valid = ex.IsSome || (n.IsSome && text.Trim() <> "")
                                oracle <- { oracle with Asking = None }
                                if valid then
                                    oracle <- { oracle with Panel = OForm (ex, n, opened, text, OSave); Saves = oracle.Saves + 1; Error = false }
                                    sentFrom <- sentFrom @ [ currentForm ]
                                else
                                    // Der Client lehnt ab: Anbieter oder Kategorie fehlt, das Feld wird angesteuert.
                                    oracle <- { oracle with Reveals = oracle.Reveals + 1 }
                            | _ -> ()
                            model <- step ports model Save
                        | DeleteForm ->
                            match oracle.Panel with
                            | OForm (Some id, n, opened, text, OEdit) ->
                                // Anders als Speichern nimmt Löschen einen stehenden Fehler nicht weg; die Antwort ersetzt ihn.
                                oracle <- { oracle with Panel = OForm (Some id, n, opened, text, ODel); Asking = None; Deletes = oracle.Deletes + 1 }
                            | _ -> ()
                            model <- step ports (step ports model AskDelete) ConfirmDelete
                        | AnswerGood | AnswerRejected | AnswerMissing ->
                            match oracle.Panel with
                            | OForm (ex, n, opened, text, OSave) ->
                                let formId = formIdOf model
                                let msg =
                                    match e with
                                    | AnswerGood -> Saved (formId, Ok formId)
                                    | AnswerRejected -> Saved (formId, Error (Rejected [ FactsheetProviderRequiredText ]))
                                    | _ -> Saved (formId, Error NoAnswer)
                                oracle <-
                                    match e with
                                    | AnswerGood ->
                                        { oracle with Panel = (if oracle.Waiting then ORead b.Id else ORead formId); Waiting = false; Loads = oracle.Loads + 1 }
                                    | AnswerRejected ->
                                        { oracle with
                                            Panel = OForm (ex, n, opened, text, OEdit)
                                            Waiting = false
                                            Error = true
                                            Reveals = oracle.Reveals + 1 }
                                    | _ -> { oracle with Panel = OForm (ex, n, opened, text, OEdit); Waiting = false; Error = true; Loads = oracle.Loads + 1 }
                                model <- step ports model msg
                            | OForm (Some id, n, opened, text, ODel) ->
                                let msg =
                                    match e with
                                    | AnswerGood -> Deleted (id, Ok ())
                                    | AnswerRejected -> Deleted (id, Error "abgelehnt")
                                    | _ -> Deleted (id, Error Components.Factsheets.State.deleteNoAnswerText)
                                oracle <-
                                    match e with
                                    | AnswerGood -> { oracle with Panel = (if oracle.Waiting then ORead b.Id else OIdle); Waiting = false; Loads = oracle.Loads + 1 }
                                    | _ -> { oracle with Panel = OForm (Some id, n, opened, text, OEdit); Waiting = false; Error = true; Loads = oracle.Loads + 1 }
                                model <- step ports model msg
                            | _ when e = AnswerRejected ->
                                // Verspätet: gehört zu keinem wartenden Formular, ändert nichts und steuert nichts an.
                                let formId = match model.Panel with Form form -> saveTargetId form.Target | _ -> Guid.NewGuid()
                                model <- step ports model (Saved (formId, Error (Rejected [ FactsheetProviderRequiredText ])))
                            | _ -> ()
                        // Nach jedem Schritt: Panel, Eingabe, Rückfrage, Aufrufe und Neu-Lesen wie im Orakel.
                        match oracle.Panel, model.Panel with
                        | OIdle, Idle -> ()
                        | ORead expected, Reading actual -> expectSame actual expected "gewählt" label
                        | OForm (ex, n, _, text, status), Form form ->
                            expectSame form.Provider text "Eingabe" label
                            expectSame (existingId form) ex "bearbeitet" label
                            n |> Option.iter (fun id -> expectSame (saveTargetId form.Target) id "Id des neuen Formulars" label)
                            let actualStatus =
                                match form.Status with
                                | Saving -> OSave
                                | Deleting -> ODel
                                | Editing
                                | ConfirmingDelete -> OEdit
                            expectSame actualStatus status "Status" label
                            if oracle.Error && List.isEmpty form.GeneralErrors && Map.isEmpty form.Errors then
                                failtestf "Fehler im Formular erwartet (%s)" (label ())
                            if not oracle.Error && not (List.isEmpty form.GeneralErrors) then
                                failtestf "kein Fehler im Formular erwartet, bekam %A (%s)" form.GeneralErrors (label ())
                        | expected, actual -> failtestf "Panel %A erwartet, bekam %A: %s" expected actual (label ())
                        expectSame model.Leaving.IsSome oracle.Asking.IsSome "Rückfrage" label
                        expectSame calls.Saves.Length oracle.Saves "Speichern" label
                        expectSame calls.Deletes.Length oracle.Deletes "Löschen" label
                        expectSame calls.Loads oracle.Loads "Neu-Lesen" label
                        expectSame revealed.Count oracle.Reveals "Feld angesteuert" label
                    // Jedes Speichern desselben neuen Formulars schickt dieselbe Id, zwei neue Formulare schicken verschiedene;
                    // ein bearbeiteter Steckbrief speichert unter seiner Id.
                    let label () = $"{name}, %A{events}"
                    let sent = List.zip sentFrom calls.Saves
                    for formNo, save in sent do
                        match save.Target with
                        | ExistingFactsheet id ->
                            if formNo <> 0 || startNew then failtestf "nur das erste Formular bearbeitet (%s)" (label ())
                            expectSame id a.Id "bearbeiteter Steckbrief" label
                        | NewFactsheet id ->
                            if formNo = 0 && not startNew then failtestf "das bearbeitete Formular speichert nicht als neu (%s)" (label ())
                            for otherNo, other in sent do
                                match other.Target with
                                | NewFactsheet otherId when otherNo = formNo -> expectSame otherId id "Id desselben neuen Formulars" label
                                | NewFactsheet otherId when otherId = id ->
                                    failtestf "zwei neue Formulare mit derselben Id (%s)" (label ())
                                | _ -> ()

        testCase "Ein geändertes Formular fragt vor jedem Weg, ein unverändertes nie" <| fun () ->
            let a = sheet (Guid.NewGuid()) Free Running "Anbieter A"
            let b = sheet (Guid.NewGuid()) Free Running "Anbieter B"
            let overview = overviewOf [ viewOf "G" NoDeadline a; viewOf "G" NoDeadline b ]
            let ports = fakePorts (newCalls ()) (fun () -> overview)
            let editing = step ports (step ports (loaded overview) (CardClicked a.Id)) StartEdit
            let changed = step ports editing (FormChanged (SetNote "neu"))
            let jump target m = step ports (step ports m (EnterWith target)) (Entered today)
            let ways =
                [ "Karte", CardClicked b.Id
                  "Plus", StartNew None
                  "Plus im Korb", StartNew (Some b.CategoryId)
                  "Abbrechen", CancelForm
                  "Esc", CloseDetail ]
            for name, msg in ways do
                Expect.isSome (step ports changed msg).Leaving $"{name}: fragt"
                Expect.isNone (step ports editing msg).Leaving $"{name}: ohne Änderung keine Frage"
            for name, target in [ "Steckbrief", OpenFactsheet b.Id; "Sammeltopf", ShowPot b.CategoryId; "Anlegen", NewFactsheetFor b.CategoryId ] do
                let asked = jump target changed
                Expect.equal asked.Leaving (Some (ToEntry target)) $"{name}: fragt"
                Expect.isNone asked.HighlightPot $"{name}: noch nicht hervorgehoben"
                let discarded = step ports asked DiscardChanges
                match target, discarded.Panel with
                | OpenFactsheet id, Reading shown -> Expect.equal shown id name
                | ShowPot c, Idle -> Expect.equal discarded.HighlightPot (Some c) name
                | NewFactsheetFor c, Form form -> Expect.equal form.CategoryId (Some c) name
                | _, other -> failtestf "%s: %A" name other
                Expect.isNone (jump target editing).Leaving $"{name}: ohne Änderung keine Frage"
            // Zurückgetippt zählt nicht als Änderung.
            let back = step ports changed (FormChanged (SetNote ""))
            Expect.isFalse (match back.Panel with Form f -> formChanged f | _ -> true) "zurückgetippt"
            Expect.isNone (step ports back CancelForm).Leaving "zurückgetippt fragt nicht"

        testCase "Während Speichern oder Löschen ändert update kein Feld" <| fun () ->
            let a = sheet (Guid.NewGuid()) Free Running "Anbieter A"
            let overview = overviewOf [ viewOf "G" NoDeadline a ]
            let ports = fakePorts (newCalls ()) (fun () -> overview)
            let editing = step ports (step ports (loaded overview) (CardClicked a.Id)) StartEdit
            let saving = step ports editing Save
            let deleting = step ports (step ports editing AskDelete) ConfirmDelete
            for busy in [ saving; deleting ] do
                for msg in [ FormChanged (SetProvider "x"); FormChanged (SetKind Insurance); FormChanged (SetNote "x"); CategoryPicked (Guid.NewGuid()) ] do
                    Expect.equal (step ports busy msg).Panel busy.Panel $"%A{msg}"

        // Review zu factsheets-grmc9: Eine Antwort gehört nur zu dem Formular, dessen Id sie trägt (`isWaiting`). Eine
        // Antwort mit fremder Id ändert das wartende Formular nicht; geschrieben oder offen heißt nur neu lesen.
        testCase "Eine Antwort auf Speichern oder Löschen mit fremder Formular-Id ändert das Panel nicht und liest nur neu" <| fun () ->
            let a = sheet (Guid.NewGuid()) Free Running "Anbieter A"
            let overview = overviewOf [ viewOf "G" NoDeadline a ]
            let calls = newCalls ()
            let ports = fakePorts calls (fun () -> overview)
            let editing = step ports (step ports (loaded overview) (CardClicked a.Id)) StartEdit
            let saving = step ports editing Save
            let deleting = step ports (step ports editing AskDelete) ConfirmDelete
            let other = Guid.NewGuid()
            let answers =
                [ "gespeichert", saving, Saved (other, Ok other), 1
                  "abgelehnt", saving, Saved (other, Error (Rejected [ "abgelehnt" ])), 0
                  "ohne Antwort", saving, Saved (other, Error NoAnswer), 1
                  "gelöscht", deleting, Deleted (other, Ok ()), 1
                  "Löschen abgelehnt", deleting, Deleted (other, Error "abgelehnt"), 1 ]
            for name, waiting, answer, reads in answers do
                let loads = calls.Loads
                let after = step ports waiting answer
                Expect.equal after.Panel waiting.Panel $"{name}: Panel bleibt"
                Expect.equal after.AfterWrite waiting.AfterWrite $"{name}: Sprungziel bleibt"
                Expect.equal calls.Loads (loads + reads) $"{name}: Neu-Lesen"

        // Review zu factsheets-grmc9: Ein Sprung aus dem Budget während des Speicherns wartet auf die Antwort und öffnet
        // danach sein Ziel, für jedes Ziel.
        testCase "Ein Sprung aus dem Budget während des Speicherns öffnet nach gelungenem Speichern sein Ziel" <| fun () ->
            let a = sheet (Guid.NewGuid()) Free Running "Anbieter A"
            let b = sheet (Guid.NewGuid()) Free Running "Anbieter B"
            let overview = overviewOf [ viewOf "G" NoDeadline a; viewOf "G" NoDeadline b ]
            let ports = fakePorts (newCalls ()) (fun () -> overview)
            let editing = step ports (step ports (loaded overview) (CardClicked a.Id)) StartEdit
            let saving = step ports (step ports editing (FormChanged (SetNote "neu"))) Save
            for name, target in [ "Steckbrief", OpenFactsheet b.Id; "Sammeltopf", ShowPot b.CategoryId; "Anlegen", NewFactsheetFor b.CategoryId ] do
                let jumped = step ports (step ports saving (EnterWith target)) (Entered today)
                Expect.equal jumped.Panel saving.Panel $"{name}: das Formular wartet"
                Expect.isNone jumped.Leaving $"{name}: keine Rückfrage"
                Expect.isNone jumped.HighlightPot $"{name}: noch nicht hervorgehoben"
                let saved = step ports jumped (Saved (formIdOf jumped, Ok a.Id))
                match target, saved.Panel with
                | OpenFactsheet id, Reading shown -> Expect.equal shown id name
                | ShowPot c, Idle -> Expect.equal saved.HighlightPot (Some c) name
                | NewFactsheetFor c, Form form ->
                    Expect.equal form.CategoryId (Some c) name
                    Expect.isNone (existingId form) $"{name}: ein neues Formular"
                | _, other -> failtestf "%s: %A" name other
                Expect.isNone saved.AfterWrite $"{name}: Sprungziel verbraucht"
    ]

// ============================================
// factsheets-n5b2z: Formular und Termin zeigen Falsches oder verstecken Fehler
// ============================================

/// Ports, die jedes Ansteuern eines Felds nach einer Ablehnung festhalten (Selektor, Id der Meldung).
let private revealingPorts (revealed: ResizeArray<string * string>) (overview: FactsheetOverview) =
    { fakePorts (newCalls ()) (fun () -> overview) with RevealField = fun selector revealId -> revealed.Add((selector, revealId)) }

/// Führt die Cmds aus, ohne auf Antworten zu warten (die Effekte rufen die Ports sofort).
let private runEffects (cmd: Elmish.Cmd<Msg>) = cmd |> List.iter (fun effect -> effect ignore)

[<Tests>]
let wrongOrHiddenTests =
    testList "Steckbriefe: Formular und Termin zeigen Richtiges" [
        // Bug: Das Formular gab dem Datumsfeld bei einer ungültigen Eingabe `Invalid = false` und keinen Wert; über
        // `syncedText` leerte das Feld sich nach einem gelöschten Zeichen.
        testCase "Ein gelöschtes Zeichen in „läuft bis“ lässt den getippten Text stehen" <| fun () ->
            let form = { newForm (Guid.NewGuid()) None with RunsUntil = DateField.classifyDateText "31.12.202" }
            let input = runsUntilInput form
            Expect.equal (DateField.syncedText input.Value input.Invalid "31.12.202") "31.12.202" "Text bleibt"
            Expect.equal input.Text (Some "31.12.202") "Text für das neue Zeichnen"
            Expect.equal (DateField.initialText input.Value input.Text) "31.12.202" "neu gezeichnet mit dem getippten Text"
            Expect.isNone input.GroupError "kein zweiter Hinweis"

        testCase "Nach „Speichern“ steht „Datum als TT.MM.JJJJ“ nur im Datumsfeld, ein Jahr außerhalb nur mit seinem Satz" <| fun () ->
            let checkedForm (entry: DateField.DateEntry) =
                let form = { newForm (Guid.NewGuid()) (Some (Guid.NewGuid())) with Kind = Free; RunsUntil = entry }
                match formToSave form with
                | Error messages -> withErrors messages form
                | Ok _ -> failtest "Fehler erwartet"
            let invalid = runsUntilInput (checkedForm (DateField.InvalidDate "31.12.202"))
            Expect.isTrue invalid.Invalid "das Datumsfeld zeigt den Hinweis"
            Expect.isNone invalid.GroupError "die Gruppe nicht noch einmal"
            let outOfRange = runsUntilInput (checkedForm (DateField.ValidDate (DateTime(1899, 12, 31))))
            Expect.isFalse outOfRange.Invalid "kein Hinweis „Datum als TT.MM.JJJJ“"
            Expect.equal outOfRange.GroupError (Some FactsheetRunsUntilOutOfRangeText) "nur sein Satz"
            Expect.isNone outOfRange.Text "ein gültiges Datum braucht keinen getippten Text"

        // Bug: Ein Jahr außerhalb 1900 bis 2999 zeigte die rote Meldung an der Gruppe, das Feld „läuft bis“ blieb ohne roten
        // Rand, ohne `aria-invalid` und ohne `aria-describedby` auf die Meldung.
        testCase "Eine Meldung an der Gruppe färbt „läuft bis“ rot und hängt an seinem aria-describedby" <| fun () ->
            let checkedForm (entry: DateField.DateEntry) =
                let form = { newForm (Guid.NewGuid()) (Some (Guid.NewGuid())) with Kind = Free; RunsUntil = entry }
                match formToSave form with
                | Error messages -> withErrors messages form
                | Ok _ -> failtest "Fehler erwartet"
            let outOfRange = runsUntilInput (checkedForm (DateField.ValidDate (DateTime(3000, 1, 1))))
            Expect.isTrue outOfRange.Flagged "rot ohne eigenen Hinweis"
            Expect.equal outOfRange.DescribedBy (Some (Input.fieldErrorId (formFieldId RunsUntilField))) "verweist auf die Meldung der Gruppe"
            let marks = DateField.fieldMarks (Some "datum") outOfRange.Invalid outOfRange.Flagged outOfRange.DescribedBy
            Expect.equal
                marks
                { Error = true; ShowsHint = false; DescribedBy = Some "factsheet-field-runs-until-error" }
                "roter Rand und aria-invalid, kein Hinweis „Datum als TT.MM.JJJJ“"
            let invalid = runsUntilInput (checkedForm (DateField.InvalidDate "31.12.202"))
            Expect.isFalse invalid.Flagged "ohne Meldung an der Gruppe"
            Expect.isNone invalid.DescribedBy "keine Meldung der Gruppe"
            Expect.equal
                (DateField.fieldMarks (Some "datum") invalid.Invalid invalid.Flagged invalid.DescribedBy)
                { Error = true; ShowsHint = true; DescribedBy = Some (DateField.hintId "datum") }
                "der eigene Hinweis genau einmal, mit Id am Feld"
            let fine = runsUntilInput { newForm (Guid.NewGuid()) None with RunsUntil = DateField.ValidDate (DateTime(2027, 1, 31)) }
            Expect.equal
                (DateField.fieldMarks (Some "datum") fine.Invalid fine.Flagged fine.DescribedBy)
                { Error = false; ShowsHint = false; DescribedBy = None }
                "ohne Fehler nichts"

        // Bug: Der Satz las das Target nur aus vorhandenen Steckbriefen.
        testCase "Der Satz zum Target nennt Betrag und Rhythmus auch bei einer Kategorie ohne Steckbrief" <| fun () ->
            let categoryId = Guid.NewGuid()
            let target = { Goal = { Amount = 120m; Currency = "EUR" }; Rhythm = Years 1; MonthlyValue = Some { Amount = 10m; Currency = "EUR" } }
            let marked = Guid.NewGuid()
            let overview =
                { overviewOf [] with
                    CategoriesWithoutFactsheet =
                        [ { CategoryId = categoryId; CategoryName = "Hausrat"; GroupName = "Versicherungen"; Target = Some target }
                          { CategoryId = Guid.NewGuid(); CategoryName = "Rechtsschutz"; GroupName = "Versicherungen"; Target = None } ]
                    NoFactsheetNeeded = [ { CategoryId = marked; CategoryName = "Rundfunk"; GroupName = "Wohnen"; Target = Some target } ] }
            let ports = fakePorts (newCalls ()) (fun () -> overview)
            let model = step ports (loaded overview) (StartNew (Some categoryId))
            match model.Panel with
            | Form form ->
                match targetSentence (categoryChoices overview) overview form with
                | CategoryTarget t ->
                    Expect.equal (amountText t.Goal) "120,00 €" "Betrag"
                    Expect.equal (rhythmText t.Rhythm) "im Jahr" "Rhythmus"
                | other -> failtestf "Target erwartet, bekam %A" other
                Expect.equal (targetSentence (categoryChoices overview) overview { form with CategoryId = Some marked }) (CategoryTarget target) "„Keiner nötig“"
                Expect.equal
                    (targetSentence (categoryChoices overview) overview { form with CategoryId = Some overview.CategoriesWithoutFactsheet.[1].CategoryId })
                    CategoryWithoutTarget
                    "ohne Target"
                Expect.equal (targetSentence (categoryChoices overview) overview { form with CategoryId = None }) NoCategoryChosen "ohne Kategorie kein Satz"
            | other -> failtestf "Formular erwartet, bekam %A" other

        testCase "Der Satz zum Target kommt für eine Kategorie mit Steckbrief aus der Auswahl, sonst aus dem Steckbrief" <| fun () ->
            let target = { Goal = { Amount = 60m; Currency = "EUR" }; Rhythm = Months 1; MonthlyValue = Some { Amount = 60m; Currency = "EUR" } }
            let listedId, goneId = Guid.NewGuid(), Guid.NewGuid()
            let listed = { viewOf "G" NoDeadline (sheet listedId Subscription Running "Kino") with Target = Some target }
            let gone =
                { viewOf "G" NoDeadline (sheet goneId Subscription Running "Altvertrag") with
                    Anchor = NotInCategoryList
                    CategoryName = None
                    Target = Some target }
            let overview = overviewOf [ listed; gone ]
            let categories = categoryChoices overview
            let form id = { newForm (Guid.NewGuid()) (Some id) with Kind = Subscription }
            // Fall a: die Kategorie steht in der Auswahl und trägt das Target ihres Steckbriefs.
            Expect.equal
                (categories |> List.tryFind (fun c -> c.CategoryId = listedId) |> Option.bind (fun c -> c.Target))
                (Some target)
                "die Auswahl trägt das Target"
            Expect.equal (targetSentence categories overview (form listedId)) (CategoryTarget target) "Kategorie mit Steckbrief"
            // Fall b: nicht mehr in BBs Liste, also nicht in der Auswahl; der Satz liest das Target aus dem Steckbrief.
            Expect.isFalse (categories |> List.exists (fun c -> c.CategoryId = goneId)) "nicht in der Auswahl"
            Expect.equal (targetSentence categories overview (form goneId)) (CategoryTarget target) "Kategorie nicht mehr in BBs Liste"

        // Bug: Nach einer Ablehnung passierte am Handy sichtbar nichts, wenn das Feld außerhalb des Bilds lag.
        testCase "Lehnt der Client ab, kommt das erste Feld mit Fehler in den Fokus" <| fun () ->
            let revealed = ResizeArray()
            let overview = overviewOf []
            let ports = revealingPorts revealed overview
            let opened = step ports (loaded overview) (StartNew (Some (Guid.NewGuid())))
            let model, cmd = Components.Factsheets.State.updateWith ports Save opened
            runEffects cmd
            Expect.equal (List.ofSeq revealed) [ "#factsheet-field-provider", "factsheet-field-provider-error" ] "Anbieter fehlt"
            match model.Panel with
            | Form form -> Expect.equal (firstErrorField form) (Some ProviderField) "Anbieter"
            | other -> failtestf "Formular erwartet, bekam %A" other

        testCase "Lehnt der Server ab, zählt die Folge des Formulars, nicht die der Meldungen" <| fun () ->
            let revealed = ResizeArray()
            let overview = overviewOf []
            let ports = revealingPorts revealed overview
            let opened = step ports (loaded overview) (StartNew (Some (Guid.NewGuid())))
            let saving = step ports (step ports opened (FormChanged (SetProvider "Beispiel AG"))) Save
            let rejected = Rejected [ FactsheetPortalUrlInvalidText; FactsheetCategoryNotAnchorableText ]
            let model, cmd = Components.Factsheets.State.updateWith ports (Saved (formIdOf saving, Error rejected)) saving
            runEffects cmd
            Expect.equal (List.ofSeq revealed) [ "#factsheet-field-category", "factsheet-field-category-error" ] "Kategorie vor Portal-Link"
            match model.Panel with
            | Form form -> Expect.equal (firstErrorField form) (Some CategoryField) "Kategorie"
            | other -> failtestf "Formular erwartet, bekam %A" other

        testCase "Nur eine Meldung ohne Feld steuert kein Feld an, eine Meldung mit Feld behält den Fokus beim Feld" <| fun () ->
            let revealed = ResizeArray()
            let overview = overviewOf []
            let ports = revealingPorts revealed overview
            let opened = step ports (loaded overview) (StartNew (Some (Guid.NewGuid())))
            let saving = step ports (step ports opened (FormChanged (SetProvider "Beispiel AG"))) Save
            let _, noAnswer = Components.Factsheets.State.updateWith ports (Saved (formIdOf saving, Error NoAnswer)) saving
            runEffects noAnswer
            let general, generalCmd =
                Components.Factsheets.State.updateWith ports (Saved (formIdOf saving, Error (Rejected [ "Etwas anderes." ]))) saving
            runEffects generalCmd
            Expect.isEmpty revealed "keine Meldung am Feld, kein Fokus"
            match general.Panel with
            | Form form ->
                Expect.isNone (firstErrorField form) "kein Feld"
                Expect.equal form.GeneralErrors [ "Etwas anderes." ] "allgemeine Meldung"
            | other -> failtestf "Formular erwartet, bekam %A" other
            let _, bothCmd =
                Components.Factsheets.State.updateWith
                    ports
                    (Saved (formIdOf saving, Error (Rejected [ "Etwas anderes."; FactsheetProviderTooLongText ])))
                    saving
            runEffects bothCmd
            Expect.equal (List.ofSeq revealed) [ "#factsheet-field-provider", "factsheet-field-provider-error" ] "Fokus beim Feld"

        // Der Hinweis „Datum als TT.MM.JJJJ“ steht im Datumsfeld, nicht an der Gruppe: angesteuert wird die Hülle darum.
        testCase "Bei ungültigem „läuft bis“ wird die Hülle statt der Meldung angesteuert" <| fun () ->
            let revealed = ResizeArray()
            let overview = overviewOf []
            let ports = revealingPorts revealed overview
            let opened = step ports (loaded overview) (StartNew (Some (Guid.NewGuid())))
            let typed =
                [ FormChanged (SetKind Free); FormChanged (SetRunsUntil (DateField.classifyDateText "31.12.202")) ]
                |> List.fold (step ports) opened
            let model, cmd = Components.Factsheets.State.updateWith ports Save typed
            runEffects cmd
            Expect.equal (List.ofSeq revealed) [ "#factsheet-field-runs-until", runsUntilBoxId ] "Fokus ins Feld, die Hülle ins Bild"
            match model.Panel with
            | Form form -> Expect.equal (firstErrorField form) (Some RunsUntilField) "läuft bis"
            | other -> failtestf "Formular erwartet, bekam %A" other

        // Bug: „sonst verlängert bis“ rechnete vom Ende der laufenden Periode weiter, nicht vom gespeicherten Datum.
        testCase "„sonst verlängert bis“ rechnet vom gespeicherten „läuft bis“ aus" <| fun () ->
            let f =
                { sheet (Guid.NewGuid()) OtherContract Running "Strom" with
                    RunsUntil = Some (DateTime(2027, 1, 31))
                    RenewsByMonths = Some 1 }
            let day = DateTime(2027, 2, 10)
            let deadline = deadlineOf day f
            Expect.equal deadline (CancelBy (DateTime(2027, 2, 28), DateTime(2027, 2, 28))) "Periode bis 28.02.2027"
            Expect.equal (deadlineBlock day f deadline).Sub "in 18 Tagen · sonst verlängert bis 31.03.2027" "nächste Periode nach der Terminregel"

        testCase "„sonst verlängert bis“ zählt die Perioden vom gespeicherten „läuft bis“ auch über mehrere Verlängerungen" <| fun () ->
            let f =
                { sheet (Guid.NewGuid()) OtherContract Running "Strom" with
                    RunsUntil = Some (DateTime(2025, 1, 31))
                    RenewsByMonths = Some 3 }
            let day = DateTime(2027, 1, 10)
            let deadline = deadlineOf day f
            Expect.equal deadline (CancelBy (DateTime(2027, 1, 31), DateTime(2027, 1, 31))) "aktuelle Periode bis 31.01.2027"
            Expect.equal (deadlineBlock day f deadline).Sub "in 21 Tagen · sonst verlängert bis 30.04.2027" "neun Verlängerungen ab 31.01.2025"
    ]
