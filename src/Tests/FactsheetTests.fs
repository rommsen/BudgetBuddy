module Tests.FactsheetTests

// factsheets-bzan0 (ADR 0116): Steckbriefe und Personen über den Remoting-Vertrag `FactsheetApi` auf einer eigenen
// In-Memory-Datenbank (`FactsheetFixture.isolated`), dazu die Prüfregeln aus `Server.Validation` pur. Anbieter, Nummern
// und Links sind ausgedacht.

open System
open Expecto
open Dapper
open Shared.Domain
open Shared.Budgeting
open Shared.Factsheets
open Server.Validation
open Budgeting.Events

let private run (a: Async<'T>) = Async.RunSynchronously a

let private ok (label: string) (result: Result<'T, 'E>) : 'T =
    match result with
    | Ok value -> value
    | Error e -> failtestf "%s: Ok erwartet, bekam %A" label e

let private group = Guid.NewGuid()

/// Eine Gruppe „Verträge“ mit den Kategorien `names` in BBs Kategorienliste; liefert die Ids in derselben Folge.
let private withCategories (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection) (names: string list) : Guid list =
    let categories = names |> List.map (fun n -> ({ Id = Guid.NewGuid(); Name = n } : CategoryLayoutFixture.TestCategory))
    CategoryLayoutFixture.fillList connect [ { Id = group; Name = "Verträge"; Categories = categories } ]
    categories |> List.map (fun c -> c.Id)

let private overview (api: Shared.Api.FactsheetApi) = api.getFactsheetOverview () |> run |> ok "Lesemodell"

let private fullSave (categoryId: Guid) (personId: Guid option) : FactsheetSave =
    { Target = NewFactsheet (Guid.NewGuid())
      CategoryId = categoryId
      Kind = Insurance
      State = Cancelled
      Provider = Some "Beispiel Versicherung AG"
      CustomerNumber = Some "KN-0000-1234"
      RunsUntil = Some (DateTime(2027, 6, 30))
      RenewsByMonths = Some 12
      NoticePeriod = Some { Count = 3; Unit = NoticeMonths }
      PortalUrl = Some "https://portal.example.org/login"
      CancellationUrl = Some "https://example.org/kuendigen"
      DocumentsUrl = Some "https://paperless.example/documents?correspondent__id__in=16"
      Note = Some "Selbstbeteiligung 150 €"
      PersonId = personId }

let private countOf (anchor: Microsoft.Data.Sqlite.SqliteConnection) (table: string) : int64 =
    // Tabellenname aus der festen Liste des Tests, kein Nutzerwert.
    anchor.ExecuteScalar<int64>("SELECT COUNT(*) FROM " + table)

[<Tests>]
let validationTests =
    let category = Guid.NewGuid()
    let known = Set.ofList [ category ]
    let valid = { newFactsheetSave (NewFactsheet (Guid.NewGuid())) category Free with Provider = None }
    let errorsOf save =
        match validateFactsheet known known Set.empty save with
        | Ok _ -> []
        | Error errors -> errors
    testList "Prüfung eines Steckbriefs an der Grenze" [
        // factsheets-grmc9: Die Id kommt aus dem Client; eine leere wird an der Grenze abgelehnt.
        testCase "eine leere Id lehnt die Grenze ab, beim Anlegen wie beim Bearbeiten" <| fun () ->
            for target in [ NewFactsheet Guid.Empty; ExistingFactsheet Guid.Empty ] do
                Expect.equal (errorsOf { valid with Target = target }) [ FactsheetIdEmptyText ] $"{target}"
            Expect.isEmpty (errorsOf { valid with Target = ExistingFactsheet (Guid.NewGuid()) }) "eine Id beim Bearbeiten"

        testCase "ein freier Steckbrief ohne Anbieter ist gültig, ein vertragsartiger nicht" <| fun () ->
            Expect.isEmpty (errorsOf valid) "frei"
            for kind in [ Insurance; Subscription; OtherContract ] do
                Expect.equal (errorsOf { valid with Kind = kind }) [ FactsheetProviderRequiredText ] $"{kind}"
                Expect.equal (errorsOf { valid with Kind = kind; Provider = Some "   " }) [ FactsheetProviderRequiredText ] $"{kind} leer"
                Expect.isEmpty (errorsOf { valid with Kind = kind; Provider = Some "Beispiel GmbH" }) $"{kind} mit Anbieter"

        testCase "nur absolute http- und https-Adressen sind als Link erlaubt" <| fun () ->
            for good in [ "https://example.org"; "http://portal.example.org/a?b=c" ] do
                Expect.isEmpty (errorsOf { valid with PortalUrl = Some good; CancellationUrl = Some good; DocumentsUrl = Some good }) good
            for bad in [ "javascript:alert(1)"; "data:text/html,hallo"; "example.org"; "/relativ"; "ftp://example.org"; "mailto:a@example.org"; "https://" ] do
                Expect.equal (errorsOf { valid with PortalUrl = Some bad }) [ FactsheetPortalUrlInvalidText ] $"Portal {bad}"
                Expect.equal (errorsOf { valid with CancellationUrl = Some bad }) [ FactsheetCancellationUrlInvalidText ] $"Kündigung {bad}"
                Expect.equal (errorsOf { valid with DocumentsUrl = Some bad }) [ FactsheetDocumentsUrlInvalidText ] $"Unterlagen {bad}"

        testCase "„verlängert sich um“ liegt zwischen 1 und 120 Monaten" <| fun () ->
            for months in [ 1; 120 ] do
                Expect.isEmpty (errorsOf { valid with RenewsByMonths = Some months }) $"{months}"
            for months in [ 0; -1; 121 ] do
                Expect.equal (errorsOf { valid with RenewsByMonths = Some months }) [ FactsheetRenewsByMonthsText ] $"{months}"

        testCase "die Frist ist größer 0 und höchstens 24 Monate, 104 Wochen oder 730 Tage" <| fun () ->
            for unit, max in [ NoticeMonths, 24; NoticeWeeks, 104; NoticeDays, 730 ] do
                Expect.isEmpty (errorsOf { valid with NoticePeriod = Some { Count = max; Unit = unit } }) $"{unit} {max}"
                Expect.isEmpty (errorsOf { valid with NoticePeriod = Some { Count = 1; Unit = unit } }) $"{unit} 1"
                Expect.equal (errorsOf { valid with NoticePeriod = Some { Count = max + 1; Unit = unit } }) [ FactsheetNoticeTooLongText ] $"{unit} zu lang"
                Expect.equal (errorsOf { valid with NoticePeriod = Some { Count = 0; Unit = unit } }) [ FactsheetNoticeNotPositiveText ] $"{unit} 0"

        testCase "Anbieter, Nummer, Links und Notiz werden über ihrer Höchstlänge abgelehnt" <| fun () ->
            let url n = "https://example.org/" + String('a', n - 20)
            Expect.isEmpty (errorsOf { valid with Provider = Some (String('a', 200)); CustomerNumber = Some (String('1', 200)); PortalUrl = Some (url 2000); CancellationUrl = Some (url 2000); DocumentsUrl = Some (url 2000); Note = Some (String('n', 4000)) }) "an der Grenze"
            Expect.equal
                (errorsOf { valid with Provider = Some (String('a', 201)); CustomerNumber = Some (String('1', 201)); PortalUrl = Some (url 2001); CancellationUrl = Some (url 2001); DocumentsUrl = Some (url 2001); Note = Some (String('n', 4001)) })
                [ FactsheetProviderTooLongText; FactsheetCustomerNumberTooLongText; FactsheetPortalUrlTooLongText; FactsheetCancellationUrlTooLongText; FactsheetDocumentsUrlTooLongText; FactsheetNoteTooLongText ]
                "alle zu lang"

        testCase "unbekannte Kategorie und unbekannte Person werden gemeldet" <| fun () ->
            Expect.equal
                (errorsOf { valid with CategoryId = Guid.NewGuid(); PersonId = Some (Guid.NewGuid()) })
                [ FactsheetCategoryUnknownText; FactsheetPersonUnknownText ]
                "beide"

        testCase "„läuft bis“ liegt zwischen den Jahren 1900 und 2999" <| fun () ->
            Expect.equal (errorsOf { valid with RunsUntil = Some (DateTime(1899, 12, 31)) }) [ FactsheetRunsUntilOutOfRangeText ] "1899"
            Expect.isEmpty (errorsOf { valid with RunsUntil = Some (DateTime(1900, 1, 1)) }) "1900"
            Expect.isEmpty (errorsOf { valid with RunsUntil = Some (DateTime(2999, 12, 31)) }) "2999"
            Expect.equal (errorsOf { valid with RunsUntil = Some (DateTime(3000, 1, 1)) }) [ FactsheetRunsUntilOutOfRangeText ] "3000"

        // factsheets-n5b2z: Eine Kategorie aus BBs Liste, an die kein Steckbrief darf, hieß „gibt es nicht“.
        testCase "eine Kategorie aus BBs Liste ohne Steckbrief meldet „bekommt keinen Steckbrief“, nur eine unbekannte „gibt es nicht“" <| fun () ->
            let internalOne = Guid.NewGuid()
            let listedIds = Set.ofList [ category; internalOne ]
            let errorsAt categoryId =
                match validateFactsheet listedIds known Set.empty { valid with CategoryId = categoryId } with
                | Ok _ -> []
                | Error errors -> errors
            Expect.equal (errorsAt internalOne) [ FactsheetCategoryNotAnchorableText ] "in der Liste, aber nicht anheftbar"
            Expect.equal (errorsAt (Guid.NewGuid())) [ FactsheetCategoryUnknownText ] "unbekannt"
            Expect.isEmpty (errorsAt category) "anheftbar"

        testCase "die Prüfung liefert Texte ohne Rand und „läuft bis“ ohne Uhrzeit" <| fun () ->
            let raw =
                { valid with
                    Provider = Some "  Beispiel GmbH  "
                    CustomerNumber = Some " KN-1 "
                    RunsUntil = Some (DateTime(2027, 6, 30, 14, 30, 0))
                    PortalUrl = Some " https://example.org/a "
                    CancellationUrl = Some "https://example.org/b  "
                    DocumentsUrl = Some "  https://example.org/c "
                    Note = Some "  Notiz " }
            Expect.equal
                (validateFactsheet known known Set.empty raw)
                (Ok
                    { raw with
                        Provider = Some "Beispiel GmbH"
                        CustomerNumber = Some "KN-1"
                        RunsUntil = Some (DateTime(2027, 6, 30))
                        PortalUrl = Some "https://example.org/a"
                        CancellationUrl = Some "https://example.org/b"
                        DocumentsUrl = Some "https://example.org/c"
                        Note = Some "Notiz" })
                "normalisiert"

        testCase "der Name einer Person hat 1 bis 80 Zeichen und ist eindeutig ohne Rücksicht auf Groß- und Kleinschreibung" <| fun () ->
            Expect.equal (validatePersonName [] "  Kim  ") (Ok "Kim") "ohne Rand"
            Expect.equal (validatePersonName [] (String('k', 80))) (Ok (String('k', 80))) "80"
            Expect.equal (validatePersonName [] (String('k', 81))) (Error [ PersonNameLengthText ]) "81"
            Expect.equal (validatePersonName [] "   ") (Error [ PersonNameLengthText ]) "leer"
            Expect.equal (validatePersonName [ "Kim" ] "kim") (Error [ PersonNameTakenText ]) "doppelt"

        // factsheets-aa7y2: „Keiner nötig“ nur an einer Kategorie, an die ein Steckbrief dürfte.
        testCase "„Keiner nötig“ geht nur an einer anheftbaren Kategorie, sonst mit konkreter Meldung" <| fun () ->
            let internalOne = Guid.NewGuid()
            let listedIds = Set.ofList [ category; internalOne ]
            Expect.equal (validateNoFactsheetNeeded listedIds known category) (Ok category) "anheftbar"
            Expect.equal
                (validateNoFactsheetNeeded listedIds known internalOne)
                (Error [ FactsheetCategoryNotAnchorableText ])
                "in der Liste, aber nicht anheftbar"
            Expect.equal
                (validateNoFactsheetNeeded listedIds known (Guid.NewGuid()))
                (Error [ FactsheetCategoryUnknownText ])
                "unbekannt"
    ]

let private listed (group: Guid option) (name: string) : Server.Budgeting.CategoryList.ListedCategory =
    { Id = YnabCategoryId (Guid.NewGuid()); GroupId = group; Name = name; Kind = Server.Budgeting.CategoryList.Normal
      Position = 0; HiddenInYnab = false; DeletedInYnab = false }

let private listedGroup (name: string) : Server.Budgeting.CategoryList.ListedGroup =
    { Id = Guid.NewGuid(); Name = name; Position = 0; HiddenInYnab = false; DeletedInYnab = false }

let private idOf (c: Server.Budgeting.CategoryList.ListedCategory) =
    let (YnabCategoryId id) = c.Id
    id

let private sheetOn (categoryId: Guid) : Factsheet =
    { Id = Guid.NewGuid(); CategoryId = categoryId; Kind = Free; State = Running; Provider = None; CustomerNumber = None
      RunsUntil = None; RenewsByMonths = None; NoticePeriod = None; PortalUrl = None; CancellationUrl = None; DocumentsUrl = None
      Note = None; PersonId = None; CreatedAt = FactsheetFixture.now; ChangedAt = FactsheetFixture.now }

let private emptyLayout : CategoryLayout = { Deactivated = Set.empty; DeactivatedGroups = Set.empty; Orders = Map.empty }

let private overviewMarked
    (list: Server.Budgeting.CategoryList.CategoryList)
    (layout: CategoryLayout)
    (factsheets: Factsheet list)
    (marked: Set<Guid>)
    =
    Server.Factsheets.QueryHandlers.overviewOf
        (DateTime(2026, 12, 15))
        { List = list; Layout = layout; Targets = Map.empty; Factsheets = factsheets; Persons = []
          NoFactsheetNeeded = marked }

let private overviewOfList (list: Server.Budgeting.CategoryList.CategoryList) (layout: CategoryLayout) (factsheets: Factsheet list) =
    overviewMarked list layout factsheets Set.empty

/// Die Namen im Eingangskorb und in „Keiner nötig“.
let private inboxAndNotNeededNames (o: FactsheetOverview) =
    o.CategoriesWithoutFactsheet |> List.map (fun c -> c.CategoryName), o.NoFactsheetNeeded |> List.map (fun c -> c.CategoryName)

[<Tests>]
let pureOverviewTests =
    testList "Lesemodell pur" [
        testCase "ein Steckbrief trägt den Zustand seiner Kategorie, ohne Eintrag in der Liste auch ohne Namen" <| fun () ->
            let open', gone = listedGroup "Verträge", { listedGroup "Alt" with DeletedInYnab = true }
            let active = listed (Some open'.Id) "Strom"
            let off = listed (Some open'.Id) "Zeitung"
            let deleted = { listed (Some open'.Id) "Handy" with DeletedInYnab = true }
            let inDeletedGroup = listed (Some gone.Id) "Verein"
            // Gelöscht in YNAB geht vor deaktiviert in BB.
            let deletedAndOff = { listed (Some open'.Id) "Kabel" with DeletedInYnab = true }
            let list : Server.Budgeting.CategoryList.CategoryList =
                { Groups =
                    [ { Group = open'; Categories = [ active; off; deleted; deletedAndOff ] }
                      { Group = gone; Categories = [ inDeletedGroup ] } ]
                  Ungrouped = [] }
            let layout = { emptyLayout with Deactivated = Set.ofList [ idOf off; idOf deletedAndOff ] }
            let missing = Guid.NewGuid()
            let states =
                overviewOfList list layout (([ active; off; deleted; deletedAndOff; inDeletedGroup ] |> List.map (idOf >> sheetOn)) @ [ sheetOn missing ])
                |> fun o -> o.Factsheets |> List.map (fun v -> v.CategoryName, v.Anchor)
            Expect.equal
                states
                [ Some "Strom", Active
                  Some "Zeitung", DeactivatedInBb
                  Some "Handy", DeletedInYnab
                  Some "Kabel", DeletedInYnab
                  Some "Verein", DeletedInYnab
                  None, NotInCategoryList ]
                "Zustände in der Folge der Liste, die fehlende am Ende"

        testCase "der Eingangskorb lässt Kreditkarten-Zahlungen und interne Kategorien weg, in YNAB ausgeblendete nicht mehr (budgeting-tehy1)" <| fun () ->
            let visible = listedGroup "Verträge"
            let hiddenGroup = { listedGroup "Versteckt" with HiddenInYnab = true }
            let cards = listedGroup Server.Budgeting.CategoryList.CreditCardPaymentsGroupName
            let internalGroup = listedGroup internalMasterGroupName
            let shown = listed (Some visible.Id) "Internet"
            let hidden = { listed (Some visible.Id) "Ausgeblendet" with HiddenInYnab = true }
            let other = { listed (Some visible.Id) "Sonstiges intern" with Kind = Server.Budgeting.CategoryList.OtherInternal }
            let list : Server.Budgeting.CategoryList.CategoryList =
                { Groups =
                    [ { Group = visible; Categories = [ shown; hidden; other ] }
                      { Group = hiddenGroup; Categories = [ listed (Some hiddenGroup.Id) "In versteckter Gruppe" ] }
                      { Group = cards; Categories = [ listed (Some cards.Id) "Beispielkarte" ] }
                      { Group = internalGroup; Categories = [ listed (Some internalGroup.Id) "Inflow: Ready to Assign" ] } ]
                  Ungrouped = [] }
            Expect.equal
                ((overviewOfList list emptyLayout []).CategoriesWithoutFactsheet |> List.map (fun c -> c.CategoryName))
                [ "Internet"; "Ausgeblendet"; "In versteckter Gruppe" ]
                "die normalen Kategorien, auch die früher in YNAB ausgeblendeten"

        testCase "anheften darf man nur an Kategorien der Art Normal, die in YNAB nicht gelöscht sind" <| fun () ->
            let g = listedGroup "Verträge"
            let normal = listed (Some g.Id) "Strom"
            let internalOne = { listed (Some g.Id) "Intern" with Kind = Server.Budgeting.CategoryList.OtherInternal }
            let toAssign = { listed (Some g.Id) "Zuweisen" with Kind = Server.Budgeting.CategoryList.ReadyToAssign }
            let deleted = { listed (Some g.Id) "Gelöscht" with DeletedInYnab = true }
            let ungrouped = listed None "Ohne Gruppe"
            let list : Server.Budgeting.CategoryList.CategoryList =
                { Groups = [ { Group = g; Categories = [ normal; internalOne; toAssign; deleted ] } ]; Ungrouped = [ ungrouped ] }
            Expect.equal
                (Server.Factsheets.QueryHandlers.anchorCategoryIds list)
                (Set.ofList [ idOf normal; idOf ungrouped ])
                "Normal und nicht gelöscht"

        // factsheets-aa7y2, vom Worker entschieden: Deaktivieren geht vor der Markierung.
        testCase "eine markierte und deaktivierte Kategorie steht weder im Eingangskorb noch in „Keiner nötig“" <| fun () ->
            let g = listedGroup "Verträge"
            let off = listed (Some g.Id) "Zeitung"
            let list : Server.Budgeting.CategoryList.CategoryList =
                { Groups = [ { Group = g; Categories = [ off ] } ]; Ungrouped = [] }
            let layout = { emptyLayout with Deactivated = Set.ofList [ idOf off ] }
            Expect.equal (inboxAndNotNeededNames (overviewMarked list layout [] (Set.ofList [ idOf off ]))) ([], []) "in keiner Liste"

        // factsheets-aa7y2, vom Worker entschieden: ein Steckbrief geht vor der Markierung.
        testCase "eine markierte Kategorie mit Steckbrief steht in keiner der beiden Listen, ohne ihn in „Keiner nötig“" <| fun () ->
            let g = listedGroup "Verträge"
            let gym = listed (Some g.Id) "Sport"
            let list : Server.Budgeting.CategoryList.CategoryList =
                { Groups = [ { Group = g; Categories = [ gym ] } ]; Ungrouped = [] }
            let marked = Set.ofList [ idOf gym ]
            Expect.equal
                (inboxAndNotNeededNames (overviewMarked list emptyLayout [ sheetOn (idOf gym) ] marked))
                ([], [])
                "mit Steckbrief in keiner Liste"
            Expect.equal (inboxAndNotNeededNames (overviewMarked list emptyLayout [] marked)) ([], [ "Sport" ]) "ohne Steckbrief in „Keiner nötig“"

        testCase "eine markierte, aktive Kategorie ohne Steckbrief steht in „Keiner nötig“ und nicht im Eingangskorb" <| fun () ->
            let g = listedGroup "Verträge"
            let food = listed (Some g.Id) "Lebensmittel"
            let phone = listed (Some g.Id) "Handy"
            let list : Server.Budgeting.CategoryList.CategoryList =
                { Groups = [ { Group = g; Categories = [ food; phone ] } ]; Ungrouped = [] }
            Expect.equal
                (inboxAndNotNeededNames (overviewMarked list emptyLayout [] (Set.ofList [ idOf food ])))
                ([ "Handy" ], [ "Lebensmittel" ])
                "nur die markierte in „Keiner nötig“"
    ]

[<Tests>]
let factsheetTests =
    testList "Steckbriefe über FactsheetApi" [
        testCase "ein angelegter Steckbrief kommt mit allen Feldern unverändert aus dem Lesemodell zurück" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let api = FactsheetFixture.api connect
            let category = withCategories connect [ "Hausrat" ] |> List.head
            let person = api.addPerson "Kim" |> run |> ok "Person"
            let save = fullSave category (Some person)
            let id = api.saveFactsheet save |> run |> ok "anlegen"
            let view = (overview api).Factsheets |> List.exactlyOne
            Expect.equal
                view.Factsheet
                { Id = id
                  CategoryId = category
                  Kind = save.Kind
                  State = save.State
                  Provider = save.Provider
                  CustomerNumber = save.CustomerNumber
                  RunsUntil = save.RunsUntil
                  RenewsByMonths = save.RenewsByMonths
                  NoticePeriod = save.NoticePeriod
                  PortalUrl = save.PortalUrl
                  CancellationUrl = save.CancellationUrl
                  DocumentsUrl = save.DocumentsUrl
                  Note = save.Note
                  PersonId = save.PersonId
                  CreatedAt = FactsheetFixture.now
                  ChangedAt = FactsheetFixture.now }
                "alle Felder"
            Expect.equal view.CategoryName (Some "Hausrat") "Kategorie"
            Expect.equal view.GroupName (Some "Verträge") "Gruppe"
            Expect.equal view.PersonName (Some "Kim") "Person"
            Expect.equal view.Deadline (EndsOn (DateTime(2027, 6, 30))) "gekündigt: endet am"
            Expect.equal view.Anchor Active "aktiv"

        testCase "jede Art, jeder Zustand und jede Einheit der Frist kommen unverändert aus der Datenbank zurück" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let api = FactsheetFixture.api connect
            let category = withCategories connect [ "Sammeltopf" ] |> List.head
            let cases =
                [ Insurance, Running, NoticeDays
                  Subscription, Cancelled, NoticeWeeks
                  OtherContract, Ended, NoticeMonths
                  Free, Running, NoticeWeeks ]
            let saved =
                cases
                |> List.map (fun (kind, state, unit) ->
                    let save =
                        { newFactsheetSave (NewFactsheet (Guid.NewGuid())) category kind with
                            State = state
                            Provider = Some "Beispiel Anbieter"
                            NoticePeriod = Some { Count = 2; Unit = unit } }
                    api.saveFactsheet save |> run |> ok $"{kind}", (kind, state, unit))
                |> Map.ofList
            let read =
                (overview api).Factsheets
                |> List.map (fun v ->
                    v.Factsheet.Id, (v.Factsheet.Kind, v.Factsheet.State, (Option.get v.Factsheet.NoticePeriod).Unit))
                |> Map.ofList
            Expect.equal read saved "alle Fälle"

        testCase "Texte ohne Rand und „läuft bis“ ohne Uhrzeit sind das, was gespeichert wird" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let api = FactsheetFixture.api connect
            let category = withCategories connect [ "Bahn" ] |> List.head
            api.saveFactsheet
                { newFactsheetSave (NewFactsheet (Guid.NewGuid())) category Subscription with
                    Provider = Some "  Beispiel Bahn  "
                    Note = Some " Jahresabo "
                    RunsUntil = Some (DateTime(2027, 3, 31, 18, 45, 0)) }
            |> run |> ok "anlegen" |> ignore
            let stored = ((overview api).Factsheets |> List.exactlyOne).Factsheet
            Expect.equal (stored.Provider, stored.Note, stored.RunsUntil) (Some "Beispiel Bahn", Some "Jahresabo", Some (DateTime(2027, 3, 31))) "normalisiert gespeichert"

        testCase "ein Steckbrief mit jedem optionalen Feld leer kommt leer aus der Datenbank zurück" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let api = FactsheetFixture.api connect
            let category = withCategories connect [ "Notizen" ] |> List.head
            let id = api.saveFactsheet (newFactsheetSave (NewFactsheet (Guid.NewGuid())) category Free) |> run |> ok "anlegen"
            let view = (overview api).Factsheets |> List.exactlyOne
            Expect.equal
                view.Factsheet
                { Id = id; CategoryId = category; Kind = Free; State = Running; Provider = None; CustomerNumber = None
                  RunsUntil = None; RenewsByMonths = None; NoticePeriod = None; PortalUrl = None; CancellationUrl = None
                  DocumentsUrl = None; Note = None; PersonId = None; CreatedAt = FactsheetFixture.now; ChangedAt = FactsheetFixture.now }
                "alles leer"
            Expect.equal view.PersonName None "keine Person"
            Expect.equal view.Deadline NoDeadline "kein Termin"

        testCase "eine Datenbank von vor dem Unterlagen-Link bekommt die Spalte, ihr Steckbrief kommt ohne Unterlagen-Link zurück" <| fun () ->
            // factsheets-kc3gf: das Schema von factsheets-bzan0 ohne `documents_url`.
            let anchor, _ = CategoryLayoutFixture.isolated ()
            use _ = anchor
            anchor.Execute(
                """CREATE TABLE factsheets (
                       factsheet_id TEXT NOT NULL PRIMARY KEY, category_id TEXT NOT NULL, kind TEXT NOT NULL,
                       state TEXT NOT NULL, provider TEXT, customer_number TEXT, runs_until TEXT, renews_months INTEGER,
                       notice_count INTEGER, notice_unit TEXT, portal_url TEXT, cancellation_url TEXT, note TEXT,
                       person_id TEXT, created_at TEXT NOT NULL, changed_at TEXT NOT NULL)""")
            |> ignore
            let id = Guid.NewGuid()
            let category = Guid.NewGuid()
            anchor.Execute(
                """INSERT INTO factsheets (factsheet_id, category_id, kind, state, provider, portal_url, created_at, changed_at)
                   VALUES (@id, @category, 'free', 'running', 'Beispiel GmbH', 'https://portal.example.org',
                           '2026-12-15T09:00:00.0000000Z', '2026-12-15T09:00:00.0000000Z')""",
                {| id = string id; category = string category |})
            |> ignore
            Server.Factsheets.Persistence.createSchemaOn anchor
            Server.Factsheets.Persistence.createSchemaOn anchor
            let stored = Server.Factsheets.Persistence.loadFactsheetsOn anchor |> List.exactlyOne
            Expect.equal (stored.Id, stored.Provider, stored.PortalUrl) (id, Some "Beispiel GmbH", Some "https://portal.example.org") "Bestand"
            Expect.equal stored.DocumentsUrl None "ohne Unterlagen-Link"

        testCase "Bearbeiten ersetzt den ganzen Steckbrief und behält den Anlagezeitpunkt, Löschen entfernt ihn" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let later = FactsheetFixture.now.AddDays 3.
            let category = withCategories connect [ "Handy" ] |> List.head
            let id = (FactsheetFixture.api connect).saveFactsheet (fullSave category None) |> run |> ok "anlegen"
            let api = FactsheetFixture.apiAt connect (fun () -> later)
            let changed = { newFactsheetSave (NewFactsheet (Guid.NewGuid())) category Subscription with Target = ExistingFactsheet id; Provider = Some "Beispiel Mobil" }
            Expect.equal (api.saveFactsheet changed |> run) (Ok id) "bearbeitet"
            let stored = (overview api).Factsheets |> List.exactlyOne
            Expect.equal stored.Factsheet.Kind Subscription "Art"
            Expect.equal stored.Factsheet.State Running "Zustand"
            Expect.equal stored.Factsheet.Provider (Some "Beispiel Mobil") "Anbieter"
            Expect.equal stored.Factsheet.Note None "Notiz geleert, kein Feld-Patch"
            Expect.equal stored.Factsheet.RunsUntil None "Datum geleert"
            // Review factsheets-kc3gf: ohne diese Prüfung blieb jeder Test grün, wenn das UPDATE einen Link nicht schrieb.
            Expect.equal
                (stored.Factsheet.PortalUrl, stored.Factsheet.CancellationUrl, stored.Factsheet.DocumentsUrl)
                (None, None, None)
                "Links geleert"
            Expect.equal stored.Factsheet.CreatedAt FactsheetFixture.now "Anlage bleibt"
            Expect.equal stored.Factsheet.ChangedAt later "Änderung neu"
            Expect.equal (api.saveFactsheet { changed with Target = ExistingFactsheet (Guid.NewGuid()) } |> run) (Error [ Server.Factsheets.CommandHandlers.FactsheetUnknownText ]) "unbekannt"
            Expect.equal (api.deleteFactsheet id |> run) (Ok ()) "gelöscht"
            Expect.isEmpty (overview api).Factsheets "weg"
            Expect.equal (api.deleteFactsheet id |> run) (Error Server.Factsheets.CommandHandlers.FactsheetUnknownText) "zweimal löschen"

        // factsheets-grmc9: Ging nur die Antwort auf das Anlegen verloren, riet BB zum erneuten Speichern, und der Server
        // legte einen zweiten Steckbrief an. Die Id kommt jetzt aus dem Client; dasselbe Anlegen zweimal ergibt eine Zeile.
        testCase "denselben neuen Steckbrief zweimal speichern ergibt eine Zeile mit den Werten des zweiten Speicherns" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let later = FactsheetFixture.now.AddDays 1.
            let category = withCategories connect [ "Handy" ] |> List.head
            let id = Guid.NewGuid()
            let first = { newFactsheetSave (NewFactsheet id) category Subscription with Provider = Some "Beispiel Mobil" }
            Expect.equal ((FactsheetFixture.api connect).saveFactsheet first |> run) (Ok id) "erstes Speichern unter der Id des Clients"
            let api = FactsheetFixture.apiAt connect (fun () -> later)
            Expect.equal (api.saveFactsheet { first with Provider = Some "Beispiel Funk" } |> run) (Ok id) "zweites Speichern, dieselbe Id"
            Expect.equal (countOf anchor "factsheets") 1L "eine Zeile"
            let stored = (overview api).Factsheets |> List.exactlyOne
            Expect.equal stored.Factsheet.Provider (Some "Beispiel Funk") "der neue Anbieter"
            Expect.equal stored.Factsheet.CreatedAt FactsheetFixture.now "Anlage bleibt"
            Expect.equal stored.Factsheet.ChangedAt later "Änderung neu"

        testCase "Bearbeiten eines gelöschten Steckbriefs legt ihn nicht neu an" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let api = FactsheetFixture.api connect
            let category = withCategories connect [ "Handy" ] |> List.head
            let id = Guid.NewGuid()
            api.saveFactsheet (newFactsheetSave (NewFactsheet id) category Free) |> run |> ok "anlegen" |> ignore
            api.deleteFactsheet id |> run |> ok "löschen"
            Expect.equal
                (api.saveFactsheet (newFactsheetSave (ExistingFactsheet id) category Free) |> run)
                (Error [ Server.Factsheets.CommandHandlers.FactsheetUnknownText ])
                "unbekannt"
            Expect.equal (countOf anchor "factsheets") 0L "keine Zeile"

        testCase "zwei Steckbriefe an derselben Kategorie tragen beide die Zahl 2" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let api = FactsheetFixture.api connect
            let ai, single = match withCategories connect [ "AI"; "Strom" ] with [ a; b ] -> a, b | _ -> failwith "zwei"
            for provider in [ "Beispiel KI Eins"; "Beispiel KI Zwei" ] do
                api.saveFactsheet { newFactsheetSave (NewFactsheet (Guid.NewGuid())) ai Subscription with Provider = Some provider } |> run |> ok provider |> ignore
            api.saveFactsheet { newFactsheetSave (NewFactsheet (Guid.NewGuid())) single OtherContract with Provider = Some "Beispiel Strom" } |> run |> ok "Strom" |> ignore
            let counts = (overview api).Factsheets |> List.map (fun v -> v.Factsheet.Provider, v.FactsheetsOnCategory)
            Expect.equal
                counts
                [ Some "Beispiel KI Eins", 2; Some "Beispiel KI Zwei", 2; Some "Beispiel Strom", 1 ]
                "Sammeltopf mit 2, Folge der Liste"

        testCase "unbekannte Kategorie, javascript-Link und Frist 0 kommen als drei Meldungen, nichts ist gespeichert" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let api = FactsheetFixture.api connect
            withCategories connect [ "Kfz" ] |> ignore
            let bad =
                { fullSave (Guid.NewGuid()) None with
                    PortalUrl = Some "javascript:alert(1)"
                    NoticePeriod = Some { Count = 0; Unit = NoticeDays } }
            Expect.equal
                (api.saveFactsheet bad |> run)
                (Error [ FactsheetCategoryUnknownText; FactsheetNoticeNotPositiveText; FactsheetPortalUrlInvalidText ])
                "drei Meldungen"
            Expect.equal (countOf anchor "factsheets") 0L "nichts gespeichert"

        testCase "ein vertragsartiger Steckbrief ohne Anbieter wird abgelehnt, ein freier nicht" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let api = FactsheetFixture.api connect
            let category = withCategories connect [ "Verein" ] |> List.head
            Expect.equal (api.saveFactsheet (newFactsheetSave (NewFactsheet (Guid.NewGuid())) category Insurance) |> run) (Error [ FactsheetProviderRequiredText ]) "Versicherung"
            api.saveFactsheet (newFactsheetSave (NewFactsheet (Guid.NewGuid())) category Free) |> run |> ok "frei" |> ignore

        testCase "Personen anlegen, umbenennen und löschen; mit Steckbrief wird das Löschen mit der Zahl abgelehnt" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let api = FactsheetFixture.api connect
            let category = withCategories connect [ "Kita" ] |> List.head
            let kim = api.addPerson "Kim" |> run |> ok "Kim"
            let alex = api.addPerson "Alex" |> run |> ok "Alex"
            Expect.equal (api.addPerson "kim" |> run) (Error [ PersonNameTakenText ]) "doppelt"
            Expect.equal (api.renamePerson { Id = kim; Name = "KIM" } |> run) (Ok ()) "eigener Name in anderer Schreibung"
            Expect.equal (api.renamePerson { Id = kim; Name = "Kim B." } |> run) (Ok ()) "umbenannt"
            Expect.equal (api.renamePerson { Id = Guid.NewGuid(); Name = "" } |> run) (Error [ FactsheetPersonUnknownText; PersonNameLengthText ]) "unbekannt und leer"
            Expect.equal (api.renamePerson { Id = Guid.NewGuid(); Name = "Jo" } |> run) (Error [ FactsheetPersonUnknownText ]) "unbekannt"
            Expect.equal
                (api.getPersons () |> run |> ok "Personen" |> List.map (fun p -> p.Name, p.Position))
                [ "Kim B.", 0; "Alex", 1 ]
                "Reihenfolge der Anlage"
            let refusal person =
                match api.removePerson person |> run with
                | Error message -> message
                | Ok () -> failtest "Löschen abgelehnt erwartet"
            api.saveFactsheet { newFactsheetSave (NewFactsheet (Guid.NewGuid())) category Free with PersonId = Some kim } |> run |> ok "Steckbrief" |> ignore
            Expect.stringContains (refusal kim) "zeigt noch 1 Steckbrief." "nennt einen Steckbrief"
            api.saveFactsheet { newFactsheetSave (NewFactsheet (Guid.NewGuid())) category Free with PersonId = Some kim } |> run |> ok "Steckbrief" |> ignore
            Expect.stringContains (refusal kim) "zeigen noch 2 Steckbriefe" "nennt die Zahl"
            Expect.equal (api.removePerson alex |> run) (Ok ()) "ohne Steckbrief gelöscht"
            Expect.equal (api.removePerson alex |> run) (Error FactsheetPersonUnknownText) "zweimal löschen"
            Expect.equal (api.getPersons () |> run |> ok "Personen" |> List.map (fun p -> p.Id)) [ kim ] "Kim bleibt"

        testCase "ein Steckbrief mit einer gerade gelöschten Person wird abgelehnt, nichts ist gespeichert" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let api = FactsheetFixture.api connect
            let category = withCategories connect [ "Musikschule" ] |> List.head
            let gone = api.addPerson "Robin" |> run |> ok "Robin"
            api.removePerson gone |> run |> ok "Robin löschen"
            Expect.equal
                (api.saveFactsheet { newFactsheetSave (NewFactsheet (Guid.NewGuid())) category Free with PersonId = Some gone } |> run)
                (Error [ FactsheetPersonUnknownText ])
                "Person unbekannt"
            Expect.equal (countOf anchor "factsheets") 0L "nichts gespeichert"

        testCase "Kategorien ohne Steckbrief: aktive ja, deaktivierte nicht, mit Steckbrief verschwindet sie" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let api = FactsheetFixture.api connect
            let active, off = match withCategories connect [ "Internet"; "Alt-Abo" ] with [ a; b ] -> a, b | _ -> failwith "zwei"
            Budgeting.Persistence.setCategoryActiveOn anchor off false FactsheetFixture.now
            let inbox () = (overview api).CategoriesWithoutFactsheet |> List.map (fun c -> c.CategoryId, c.CategoryName, c.GroupName)
            Expect.equal (inbox ()) [ active, "Internet", "Verträge" ] "nur die aktive"
            api.saveFactsheet { newFactsheetSave (NewFactsheet (Guid.NewGuid())) active Subscription with Provider = Some "Beispiel Netz" } |> run |> ok "anlegen" |> ignore
            Expect.isEmpty (inbox ()) "verschwunden"

        testCase "Steckbriefe einer deaktivierten Kategorie bleiben lesbar und tragen das Merkmal" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let api = FactsheetFixture.api connect
            let category = withCategories connect [ "Zeitung" ] |> List.head
            api.saveFactsheet { newFactsheetSave (NewFactsheet (Guid.NewGuid())) category Subscription with Provider = Some "Beispiel Verlag" } |> run |> ok "anlegen" |> ignore
            Budgeting.Persistence.setCategoryGroupActiveOn anchor group false FactsheetFixture.now
            let view = (overview api).Factsheets |> List.exactlyOne
            Expect.equal view.Anchor DeactivatedInBb "über die Gruppe deaktiviert"
            Expect.equal view.CategoryName (Some "Zeitung") "lesbar"
            let edited = { newFactsheetSave (NewFactsheet (Guid.NewGuid())) view.Factsheet.CategoryId Free with Target = ExistingFactsheet view.Factsheet.Id }
            Expect.equal
                (api.saveFactsheet edited |> run)
                (Ok view.Factsheet.Id)
                "bleibt bearbeitbar"

        testCase "Betrag und Rhythmus kommen aus dem Target der Kategorie, ohne Target gibt es keinen Betrag" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let api = FactsheetFixture.api connect
            let withTarget, without = match withCategories connect [ "Kfz-Versicherung"; "Rechtsschutz" ] with [ a; b ] -> a, b | _ -> failwith "zwei"
            let rule : Target =
                { Goal = { Amount = 600m; Currency = "EUR" }; Rhythm = Years 1; Kind = Need; Date = None
                  NeedsWholeAmount = None; Day = None; CreatedIn = None }
            Budgeting.Persistence.appendOn anchor (Budgeting.Events.TargetStream withTarget) [ romanAt (DateTime(2026, 10, 1, 8, 0, 0, DateTimeKind.Utc)), BudgetEvent.TargetTakenOverFromYnab { CategoryName = "Kfz-Versicherung"; Rule = rule; YnabGoalType = goalTypeText Need } ] |> ignore
            for c in [ withTarget; without ] do
                api.saveFactsheet { newFactsheetSave (NewFactsheet (Guid.NewGuid())) c Insurance with Provider = Some "Beispiel Assekuranz" } |> run |> ok "anlegen" |> ignore
            let targets = (overview api).Factsheets |> List.map (fun v -> v.Factsheet.CategoryId, v.Target) |> Map.ofList
            Expect.equal
                targets[withTarget]
                (Some { Goal = { Amount = 600m; Currency = "EUR" }; Rhythm = Years 1; MonthlyValue = Some { Amount = 50m; Currency = "EUR" } })
                "aus dem Target"
            Expect.equal targets[without] None "ohne Target kein Betrag"

        // factsheets-n5b2z: Beim ersten Steckbrief einer Kategorie stand im Formular immer „Kategorie ohne Target“.
        testCase "Kategorien ohne Steckbrief und in „Keiner nötig“ tragen das Target der Kategorie" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let api = FactsheetFixture.api connect
            let inInbox, marked, without =
                match withCategories connect [ "Hausrat"; "Rundfunk"; "Rechtsschutz" ] with
                | [ a; b; c ] -> a, b, c
                | _ -> failwith "drei"
            let rule (amount: decimal) (rhythm: TargetRhythm) : Target =
                { Goal = { Amount = amount; Currency = "EUR" }; Rhythm = rhythm; Kind = Need; Date = None
                  NeedsWholeAmount = None; Day = None; CreatedIn = None }
            Budgeting.Persistence.appendOn anchor (Budgeting.Events.TargetStream inInbox) [ romanAt (DateTime(2026, 10, 1, 8, 0, 0, DateTimeKind.Utc)), BudgetEvent.TargetTakenOverFromYnab { CategoryName = "Hausrat"; Rule = rule 120m (Years 1); YnabGoalType = goalTypeText Need } ] |> ignore
            Budgeting.Persistence.appendOn anchor (Budgeting.Events.TargetStream marked) [ romanAt (DateTime(2026, 10, 1, 8, 0, 0, DateTimeKind.Utc)), BudgetEvent.TargetTakenOverFromYnab { CategoryName = "Rundfunk"; Rule = rule 55.08m (Months 3); YnabGoalType = goalTypeText Need } ] |> ignore
            api.markNoFactsheetNeeded marked |> run |> ok "markieren"
            let o = overview api
            let targetsOf (cs: CategoryWithoutFactsheet list) = cs |> List.map (fun c -> c.CategoryId, c.Target)
            Expect.equal
                (targetsOf o.CategoriesWithoutFactsheet)
                [ inInbox, Some { Goal = { Amount = 120m; Currency = "EUR" }; Rhythm = Years 1; MonthlyValue = Some { Amount = 10m; Currency = "EUR" } }
                  without, None ]
                "Eingangskorb"
            Expect.equal
                (targetsOf o.NoFactsheetNeeded)
                [ marked, Some { Goal = { Amount = 55.08m; Currency = "EUR" }; Rhythm = Months 3; MonthlyValue = Some { Amount = 18.36m; Currency = "EUR" } } ]
                "„Keiner nötig“"

        testCase "Anlegen, Bearbeiten und Löschen schreiben weder in events noch in Tabellen von budgeting oder ledger" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let api = FactsheetFixture.api connect
            let category = withCategories connect [ "Fitness" ] |> List.head
            let tables = [ "events"; "budget_category_list_categories"; "budget_category_list_groups"; "budget_category_layout"; "ledger_entries"; "ledger_categories" ]
            let snapshot () = tables |> List.map (fun t -> t, countOf anchor t)
            let before = snapshot ()
            let person = api.addPerson "Sam" |> run |> ok "Person"
            let id = api.saveFactsheet { newFactsheetSave (NewFactsheet (Guid.NewGuid())) category Subscription with Provider = Some "Beispiel Studio"; PersonId = Some person } |> run |> ok "anlegen"
            api.saveFactsheet { newFactsheetSave (NewFactsheet (Guid.NewGuid())) category Free with Target = ExistingFactsheet id } |> run |> ok "bearbeiten" |> ignore
            api.deleteFactsheet id |> run |> ok "löschen"
            api.removePerson person |> run |> ok "Person löschen"
            Expect.equal (snapshot ()) before "keine Zeile in fremden Tabellen und kein Ereignis"

        testCase "der Kündigungstermin im Lesemodell gilt für heute in Berlin" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            // 23:30 UTC am 14.12. ist in Berlin schon der 15.12.: der Stichtag 14.12. ist verpasst, der Termin rollt ins
            // nächste Jahr. Nach dem UTC-Tag wäre er noch offen.
            let api = FactsheetFixture.apiAt connect (fun () -> DateTime(2026, 12, 14, 23, 30, 0, DateTimeKind.Utc))
            let category = withCategories connect [ "Strom" ] |> List.head
            api.saveFactsheet
                { newFactsheetSave (NewFactsheet (Guid.NewGuid())) category OtherContract with
                    Provider = Some "Beispiel Energie"
                    RunsUntil = Some (DateTime(2026, 12, 15))
                    RenewsByMonths = Some 12
                    NoticePeriod = Some { Count = 1; Unit = NoticeDays } }
            |> run |> ok "anlegen" |> ignore
            Expect.equal
                ((overview api).Factsheets |> List.exactlyOne).Deadline
                (CancelBy (DateTime(2027, 12, 15), DateTime(2027, 12, 14)))
                "Berliner Tag"
    ]

/// Die Kategorien im Eingangskorb und in „Keiner nötig“ als (Id, Name, Gruppe).
let private inboxAndNotNeeded (api: Shared.Api.FactsheetApi) =
    let o = overview api
    let rows (cs: CategoryWithoutFactsheet list) = cs |> List.map (fun c -> c.CategoryId, c.CategoryName, c.GroupName)
    rows o.CategoriesWithoutFactsheet, rows o.NoFactsheetNeeded

// factsheets-aa7y2
[<Tests>]
let noFactsheetNeededTests =
    testList "„Keiner nötig“ über FactsheetApi" [
        testCase "eine markierte Kategorie verlässt den Eingangskorb und kommt nach dem Aufheben zurück" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let api = FactsheetFixture.api connect
            let food, phone = match withCategories connect [ "Lebensmittel"; "Handy" ] with [ a; b ] -> a, b | _ -> failwith "zwei"
            Expect.equal (api.markNoFactsheetNeeded food |> run) (Ok ()) "markiert"
            Expect.equal
                (inboxAndNotNeeded api)
                ([ phone, "Handy", "Verträge" ], [ food, "Lebensmittel", "Verträge" ])
                "nur noch in „Keiner nötig“"
            Expect.equal (api.unmarkNoFactsheetNeeded food |> run) (Ok ()) "aufgehoben"
            Expect.equal
                (inboxAndNotNeeded api)
                ([ food, "Lebensmittel", "Verträge"; phone, "Handy", "Verträge" ], [])
                "wieder im Eingangskorb"

        testCase "unbekannte und nicht anheftbare Kategorien werden mit konkreter Meldung abgelehnt, nichts gespeichert" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let api = FactsheetFixture.api connect
            withCategories connect [ "Strom" ] |> ignore
            let deleted : Server.Budgeting.CategoryList.ListedCategory =
                { Id = YnabCategoryId (Guid.NewGuid()); GroupId = Some group; Name = "Altvertrag"
                  Kind = Server.Budgeting.CategoryList.Normal; Position = 5; HiddenInYnab = false; DeletedInYnab = true }
            Server.Budgeting.CategoryList.upsertOn anchor ([], [ deleted ])
            Expect.equal (api.markNoFactsheetNeeded (Guid.NewGuid()) |> run) (Error [ FactsheetCategoryUnknownText ]) "unbekannt"
            Expect.equal
                (api.markNoFactsheetNeeded (idOf deleted) |> run)
                (Error [ FactsheetCategoryNotAnchorableText ])
                "in YNAB gelöscht"
            Expect.equal (countOf anchor "factsheet_not_needed") 0L "nichts gespeichert"

        // Der Handler muss `validateFactsheet` BBs ganze Kategorienliste geben: mit den anheftbaren Kategorien an ihrer
        // Stelle hieße eine in YNAB gelöschte Kategorie „gibt es nicht“ (factsheets-n5b2z).
        testCase "ein Steckbrief an einer in YNAB gelöschten Kategorie meldet „bekommt keinen Steckbrief“, nichts gespeichert" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let api = FactsheetFixture.api connect
            withCategories connect [ "Strom" ] |> ignore
            let deleted : Server.Budgeting.CategoryList.ListedCategory =
                { Id = YnabCategoryId (Guid.NewGuid()); GroupId = Some group; Name = "Altvertrag"
                  Kind = Server.Budgeting.CategoryList.Normal; Position = 5; HiddenInYnab = false; DeletedInYnab = true }
            Server.Budgeting.CategoryList.upsertOn anchor ([], [ deleted ])
            Expect.equal
                (api.saveFactsheet { newFactsheetSave (NewFactsheet (Guid.NewGuid())) (idOf deleted) Free with Note = Some "Karte" } |> run)
                (Error [ FactsheetCategoryNotAnchorableText ])
                "in YNAB gelöscht"
            Expect.equal (countOf anchor "factsheets") 0L "nichts gespeichert"

        testCase "zweimal markieren und aufheben ohne Markierung enden ohne Fehler" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let api = FactsheetFixture.api connect
            let hair, gym = match withCategories connect [ "Friseur"; "Sport" ] with [ a; b ] -> a, b | _ -> failwith "zwei"
            Expect.equal (api.markNoFactsheetNeeded hair |> run) (Ok ()) "erstes Mal"
            Expect.equal (api.markNoFactsheetNeeded hair |> run) (Ok ()) "zweites Mal"
            Expect.equal (countOf anchor "factsheet_not_needed") 1L "eine Markierung"
            Expect.equal (api.unmarkNoFactsheetNeeded gym |> run) (Ok ()) "nie markiert"
            Expect.equal (api.unmarkNoFactsheetNeeded (Guid.NewGuid()) |> run) (Ok ()) "unbekannt"
            Expect.equal
                (inboxAndNotNeeded api)
                ([ gym, "Sport", "Verträge" ], [ hair, "Friseur", "Verträge" ])
                "Zustand danach"

        testCase "ein Steckbrief an einer markierten Kategorie hebt die Markierung auf, ein abgelehnter nicht" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let api = FactsheetFixture.api connect
            let gym = withCategories connect [ "Sport" ] |> List.head
            api.markNoFactsheetNeeded gym |> run |> ok "markiert"
            Expect.equal
                (api.saveFactsheet { newFactsheetSave (NewFactsheet (Guid.NewGuid())) gym Free with PortalUrl = Some "ftp://example.org" } |> run)
                (Error [ FactsheetPortalUrlInvalidText ])
                "abgelehnt"
            Expect.equal (inboxAndNotNeeded api) ([], [ gym, "Sport", "Verträge" ]) "Markierung bleibt nach Ablehnung"
            api.saveFactsheet { newFactsheetSave (NewFactsheet (Guid.NewGuid())) gym Subscription with Provider = Some "Beispiel Studio" } |> run |> ok "anlegen" |> ignore
            Expect.equal (inboxAndNotNeeded api) ([], []) "weder im Eingangskorb noch in „Keiner nötig“"
            Expect.equal (countOf anchor "factsheet_not_needed") 0L "Markierung gelöscht"
            Expect.equal ((overview api).Factsheets |> List.map (fun v -> v.Factsheet.CategoryId)) [ gym ] "Steckbrief da"

        testCase "ein bestehender Steckbrief, an eine markierte Kategorie umgehängt, hebt deren Markierung auf" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let api = FactsheetFixture.api connect
            let gym, cinema = match withCategories connect [ "Sport"; "Kino" ] with [ a; b ] -> a, b | _ -> failwith "zwei"
            let id = api.saveFactsheet { newFactsheetSave (NewFactsheet (Guid.NewGuid())) gym Free with Note = Some "Karte" } |> run |> ok "anlegen"
            api.markNoFactsheetNeeded cinema |> run |> ok "markiert"
            api.saveFactsheet { newFactsheetSave (NewFactsheet (Guid.NewGuid())) cinema Free with Target = ExistingFactsheet id; Note = Some "Karte" } |> run |> ok "umhängen" |> ignore
            Expect.equal (inboxAndNotNeeded api) ([ gym, "Sport", "Verträge" ], []) "Kino in keiner Liste, Sport wieder im Eingangskorb"
            Expect.equal (countOf anchor "factsheet_not_needed") 0L "Markierung gelöscht"

        testCase "Markieren, Aufheben und Anlegen an einer markierten Kategorie schreiben weder in events noch in budgeting oder ledger" <| fun () ->
            let anchor, connect = FactsheetFixture.isolated ()
            use _ = anchor
            let api = FactsheetFixture.api connect
            let category = withCategories connect [ "Kino" ] |> List.head
            let tables = [ "events"; "budget_category_list_categories"; "budget_category_list_groups"; "budget_category_layout"; "ledger_entries"; "ledger_categories" ]
            let snapshot () = tables |> List.map (fun t -> t, countOf anchor t)
            let before = snapshot ()
            api.markNoFactsheetNeeded category |> run |> ok "markieren"
            api.unmarkNoFactsheetNeeded category |> run |> ok "aufheben"
            api.markNoFactsheetNeeded category |> run |> ok "wieder markieren"
            api.saveFactsheet { newFactsheetSave (NewFactsheet (Guid.NewGuid())) category Free with Note = Some "Kinokarte" } |> run |> ok "anlegen" |> ignore
            Expect.equal (snapshot ()) before "keine Zeile in fremden Tabellen und kein Ereignis"
    ]
