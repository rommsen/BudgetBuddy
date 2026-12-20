module CategoryAdminTests

// Kategorien verwalten (budgeting-pscgb, ADR 0088 Punkt 1, budgeting-w6s2a, budgeting-tehy1): Encoder und Decoder des
// YNAB-Clients, die Prüfung gegen BBs Kategorienliste und die Schreibwege auf eigener Datenbank. Die Schreibwege
// schreiben nur in BB; die Liste und `ledger_categories` liegen in `CategoryLayoutFixture.isolated`.

open System
open System.Threading
open System.Threading.Tasks
open Expecto
open Thoth.Json.Net
open Shared.Domain
open Shared.Budgeting
open Server.Validation
open Server.Budgeting.Categories

module CL = Server.Budgeting.CategoryList

let private alltag = Guid.Parse "11111111-0000-0000-0000-000000000001"
let private kinder = Guid.Parse "11111111-0000-0000-0000-000000000002"
let private lebensmittel = Guid.Parse "22222222-0000-0000-0000-000000000001"
let private drogerie = Guid.Parse "22222222-0000-0000-0000-000000000002"
let private kinderkram = Guid.Parse "22222222-0000-0000-0000-000000000003"

/// Die Gruppen der Seite (Alltag mit Lebensmittel und Drogerie, Kinder mit Kinderkram).
let private ynabGroupsFixture : Server.YnabClient.YnabCategoryGroup list =
    [ { Id = alltag
        Name = "Alltag"
        Categories = [ { Id = lebensmittel; Name = "Lebensmittel" }; { Id = drogerie; Name = "Drogerie" } ] }
      { Id = kinder; Name = "Kinder"; Categories = [ { Id = kinderkram; Name = "Kinderkram" } ] } ]

let private run (a: Async<'T>) = Async.RunSynchronously a

let private listedGroup (id: Guid) (name: string) (position: int) : CL.ListedGroup =
    { Id = id; Name = name; Position = position; HiddenInYnab = false; DeletedInYnab = false }

let private listedCategory (groupId: Guid) (position: int) (id: Guid) (name: string) : CL.ListedCategory =
    { Id = YnabCategoryId id
      GroupId = Some groupId
      Name = name
      Kind = CL.Normal
      Position = position
      HiddenInYnab = false
      DeletedInYnab = false }

/// Die Liste der Seite als reiner Wert, wie `CategoryLayoutFixture.fillList` sie schreibt.
let private listOf (groups: Server.YnabClient.YnabCategoryGroup list) (extra: CL.ListedCategory list) : CL.CategoryList =
    { Groups =
        groups
        |> List.mapi (fun i g ->
            ({ Group = listedGroup g.Id g.Name i
               Categories =
                 (g.Categories |> List.mapi (fun j c -> listedCategory g.Id j c.Id c.Name))
                 @ (extra |> List.filter (fun c -> c.GroupId = Some g.Id)) }
            : CL.CategoryListGroup))
      Ungrouped = [] }

/// Die Prüfsicht der Seite ohne BBs Zustand.
let private viewOf (list: CL.CategoryList) = checkView emptyCategoryLayout list

let private newId = Guid.Parse "33333333-0000-0000-0000-000000000001"
let private now = DateTime(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc)

/// Eine eigene Datenbank mit den Gruppen der Seite in BBs Liste.
let private filledDb () =
    let anchor, connect = CategoryLayoutFixture.isolated ()
    CategoryLayoutFixture.fillList connect ynabGroupsFixture
    anchor, connect

/// BBs Liste neu gelesen.
let private storedList (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection) : CL.CategoryList =
    use conn = connect ()
    CL.loadOn conn

/// `ledger_categories` als (Id, Name, Gruppenname), nach Id sortiert.
let private ledgerRows (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection) : (Guid * string * string) list =
    use conn = connect ()
    Dapper.SqlMapper.Query<string>(
        conn,
        "SELECT ynab_category_id || '|' || name || '|' || group_name FROM ledger_categories ORDER BY ynab_category_id")
    |> Seq.map (fun row ->
        match row.Split '|' with
        | [| id; name; group |] -> Guid.Parse id, name, group
        | _ -> failwith $"Zeile {row}")
    |> List.ofSeq

let private ledgerRowOf connect (id: Guid) = ledgerRows connect |> List.tryFind (fun (i, _, _) -> i = id)

let private storedCategory connect (id: Guid) =
    let list = storedList connect
    (list.Groups |> List.collect (fun g -> g.Categories)) @ list.Ungrouped |> List.find (fun c -> c.Id = YnabCategoryId id)

/// Die Seite Kategorien auf `connect` mit `ids` als Folge neuer Ids.
let private apiWith (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection) (ids: Guid list) =
    let pending = Collections.Generic.Queue<Guid>(ids)
    Server.Api.categoryApiWith
        connect
        { LoadMonthlyActivity = (fun _ _ -> async { return Map.empty }); LoadFirstEntryDate = (fun () -> async { return None }) }
        (fun () -> pending.Dequeue())
        (fun () -> now)
        TimeZoneInfo.Utc

[<Tests>]
let encoderTests =
    testList "Kategorien verwalten: Rümpfe und Pfade nach YNAB" [
        testCase "Kategorie anlegen schickt Name und Gruppe unter category" <| fun () ->
            let body = Server.YnabClient.buildCreateCategoryBody alltag "Haustier"
            Expect.equal body $"""{{"category":{{"name":"Haustier","category_group_id":"{alltag}"}}}}""" "Rumpf"

        testCase "Bearbeiten schickt nur die geänderten Felder" <| fun () ->
            let only patch = Server.YnabClient.buildPatchCategoryBody patch
            Expect.equal (only { Name = Some "Essen"; GroupId = None }) """{"category":{"name":"Essen"}}""" "nur Name"
            Expect.equal (only { Name = None; GroupId = Some kinder }) $"""{{"category":{{"category_group_id":"{kinder}"}}}}""" "nur Gruppe"
            Expect.equal
                (only { Name = Some "Essen"; GroupId = Some kinder })
                $"""{{"category":{{"name":"Essen","category_group_id":"{kinder}"}}}}"""
                "beides"

        testCase "Gruppe anlegen und umbenennen schicken den Namen unter category_group" <| fun () ->
            Expect.equal (Server.YnabClient.buildCategoryGroupBody "Freizeit") """{"category_group":{"name":"Freizeit"}}""" "Rumpf"

        testCase "die Pfade liegen wie der übrige Client unter budgets" <| fun () ->
            // Nur das Ende des Pfads: der Host steht als Text nicht in Tests (Netz-Wächter).
            Expect.stringEnds (Server.YnabClient.categoriesUrl "bud" None) "/v1/budgets/bud/categories" "anlegen"
            Expect.stringEnds (Server.YnabClient.categoriesUrl "bud" (Some drogerie)) $"/v1/budgets/bud/categories/{drogerie}" "bearbeiten"
            Expect.stringEnds (Server.YnabClient.categoryGroupsUrl "bud" None) "/v1/budgets/bud/category_groups" "Gruppe anlegen"
            Expect.stringEnds (Server.YnabClient.categoryGroupsUrl "bud" (Some kinder)) $"/v1/budgets/bud/category_groups/{kinder}" "Gruppe umbenennen"

        testCase "die Schreibwege senden Methode, Pfad und Rumpf und lesen die Id der Antwort" <| fun () ->
            let sent = Collections.Generic.List<string * string * string>()
            let send status field (m: string) (url: string) (body: string) =
                async {
                    sent.Add((m, url, body))
                    return status, $"""{{"data":{{"{field}":{{"id":"{newId}"}}}}}}"""
                }
            let created = Server.YnabClient.createCategoryWith (send 201 "category") "bud" alltag "Haustier" |> run
            let patched = Server.YnabClient.patchCategoryWith (send 200 "category") "bud" drogerie { Name = Some "Essen"; GroupId = None } |> run
            let group = Server.YnabClient.createCategoryGroupWith (send 201 "category_group") "bud" "Freizeit" |> run
            let renamed = Server.YnabClient.updateCategoryGroupWith (send 200 "category_group") "bud" kinder "Familie" |> run
            for r in [ created; patched; group; renamed ] do
                Expect.equal r (Ok newId) "Id aus data"
            Expect.equal (sent |> Seq.map (fun (m, _, _) -> m) |> List.ofSeq) [ "POST"; "PATCH"; "POST"; "PATCH" ] "Methoden"
            Expect.stringEnds (let (_, url, _) = sent.[1] in url) $"/categories/{drogerie}" "PATCH auf die Kategorie"
            Expect.stringEnds (let (_, url, _) = sent.[3] in url) $"/category_groups/{kinder}" "PATCH auf die Gruppe"

        testCase "400, 429 und ein Netzfehler werden zu Fehlern mit deutscher Meldung" <| fun () ->
            let answer status = fun _ _ _ -> async { return status, """{"error":{"detail":"x"}}""" }
            let create send = Server.YnabClient.createCategoryWith send "bud" alltag "Haustier" |> run
            match create (answer 400) with
            | Error e -> Expect.equal (ynabErrorText e) "YNAB hat abgelehnt: Kategorie ungültig (HTTP 400)" "400"
            | Ok _ -> failtest "400 ist ein Fehler"
            Expect.equal (create (answer 429)) (Error (RateLimitExceeded 60)) "429"
            match create (fun _ _ _ -> async { return failwith "Verbindung weg" }) with
            | Error e -> Expect.equal (ynabErrorText e) "Netzwerkfehler: YNAB nicht erreichbar" "Netz"
            | Ok _ -> failtest "Netzfehler ist ein Fehler"
    ]

[<Tests>]
let validationTests =
    testList "Kategorien verwalten: Validierung" [
        testCase "leerer Name wird abgelehnt, für Kategorie und Gruppe" <| fun () ->
            Expect.equal (validateCategoryName "  ") (Error [ CategoryNameMissingText ]) "Kategorie"
            Expect.equal (validateCategoryGroupName "") (Error [ CategoryNameMissingText ]) "Gruppe"

        testCase "ein Gruppenname hat höchstens 50 Zeichen" <| fun () ->
            Expect.equal (validateCategoryGroupName (String('a', 50))) (Ok (String('a', 50))) "50 geht"
            Expect.equal (validateCategoryGroupName (String('a', 51))) (Error [ GroupNameTooLongText ]) "51 nicht"

        testCase "ein Name, den die Gruppe schon hat, wird abgelehnt, auch in anderer Schreibweise" <| fun () ->
            let save = { CategoryId = None; Name = " drogerie "; GroupId = alltag }
            Expect.equal
                (validateCategorySave (viewOf (listOf ynabGroupsFixture [])) save)
                (Error [ "In der Gruppe Alltag gibt es schon eine Kategorie drogerie." ])
                "Duplikat"
            Expect.equal
                (validateCategorySave (viewOf (listOf ynabGroupsFixture [])) { save with GroupId = kinder })
                (Ok (CreateCategoryIn (kinder, "drogerie")))
                "in einer anderen Gruppe geht es"

        testCase "unbekannte Gruppe und unbekannte Kategorie werden zusammen gemeldet" <| fun () ->
            let save = { CategoryId = Some (Guid.NewGuid()); Name = ""; GroupId = Guid.NewGuid() }
            Expect.equal
                (validateCategorySave (viewOf (listOf ynabGroupsFixture [])) save)
                (Error [ CategoryNameMissingText; "Die Kategorie und die Gruppe gibt es nicht mehr. Seite neu laden." ])
                "alle Gründe"

        testCase "Bearbeiten nennt nur, was sich geändert hat" <| fun () ->
            let edit name group = validateCategorySave (viewOf (listOf ynabGroupsFixture [])) { CategoryId = Some drogerie; Name = name; GroupId = group }
            Expect.equal (edit "Drogerie" alltag) (Ok (CategoryUnchanged drogerie)) "nichts"
            Expect.equal (edit "Bad" alltag) (Ok (PatchCategory (drogerie, Some "Bad", None))) "nur Name"
            Expect.equal (edit "Drogerie" kinder) (Ok (PatchCategory (drogerie, None, Some kinder))) "nur Gruppe"
            Expect.equal (edit "drogerie" alltag) (Ok (PatchCategory (drogerie, Some "drogerie", None))) "eigene Schreibweise ist kein Duplikat"

        testCase "Gruppen: Duplikat, unbekannte Gruppe und Länge" <| fun () ->
            Expect.equal
                (validateCategoryGroupSave (viewOf (listOf ynabGroupsFixture [])) { GroupId = None; Name = "kinder" })
                (Error [ "Eine Gruppe kinder gibt es schon." ])
                "Duplikat"
            Expect.equal
                (validateCategoryGroupSave (viewOf (listOf ynabGroupsFixture [])) { GroupId = Some (Guid.NewGuid()); Name = String('a', 51) })
                (Error [ GroupNameTooLongText; UnknownGroupText ])
                "alle Gründe"
            Expect.equal (validateCategoryGroupSave (viewOf (listOf ynabGroupsFixture [])) { GroupId = Some kinder; Name = "Kinder" }) (Ok (GroupUnchanged kinder)) "unverändert"
            Expect.equal (validateCategoryGroupSave (viewOf (listOf ynabGroupsFixture [])) { GroupId = None; Name = " Freizeit " }) (Ok (CreateGroup "Freizeit")) "anlegen"

        // budgeting-w6s2a: BB prüft die Länge des Kategorienamens selbst, dieselbe Grenze wie bei Gruppen.
        testCase "ein Kategoriename hat höchstens 50 Zeichen" <| fun () ->
            Expect.equal (validateCategoryName (String('a', 50))) (Ok (String('a', 50))) "50 geht"
            Expect.equal (validateCategoryName (String('a', 51))) (Error [ "Der Name einer Kategorie hat höchstens 50 Zeichen." ]) "51 nicht"

        // budgeting-w6s2a, ADR 0111 Punkt 8: eine in YNAB ausgeblendete Kategorie sperrt ihren Namen, eine in YNAB gelöschte nicht.
        testCase "ein ausgeblendeter Name sperrt in seiner Gruppe, ein gelöschter nicht" <| fun () ->
            let urlaub = Guid.NewGuid()
            let hidden = { listedCategory alltag 5 urlaub "Urlaub" with HiddenInYnab = true }
            let deleted = { listedCategory alltag 5 urlaub "Urlaub" with DeletedInYnab = true }
            let create = { CategoryId = None; Name = "urlaub"; GroupId = alltag }
            Expect.equal
                (validateCategorySave (viewOf (listOf ynabGroupsFixture [ hidden ])) create)
                (Error [ "In der Gruppe Alltag gibt es schon eine Kategorie urlaub." ])
                "ausgeblendet sperrt"
            Expect.equal
                (validateCategorySave (viewOf (listOf ynabGroupsFixture [ deleted ])) create)
                (Ok (CreateCategoryIn (alltag, "urlaub")))
                "gelöscht sperrt nicht"
            Expect.equal
                (validateCategorySave (viewOf (listOf ynabGroupsFixture [ hidden ])) { create with GroupId = kinder })
                (Ok (CreateCategoryIn (kinder, "urlaub")))
                "in einer anderen Gruppe erlaubt"

        testCase "ausgeblendete und interne Gruppen sperren einen Gruppennamen, eine gelöschte nicht" <| fun () ->
            let withGroups (extra: CL.ListedGroup list) : CL.CategoryList =
                let list = listOf ynabGroupsFixture []
                { list with Groups = list.Groups @ (extra |> List.map (fun g -> ({ Group = g; Categories = [] } : CL.CategoryListGroup))) }
            let hidden = { listedGroup (Guid.NewGuid()) "Urlaub" 7 with HiddenInYnab = true }
            let deleted = { listedGroup (Guid.NewGuid()) "Urlaub" 7 with DeletedInYnab = true }
            let internalGroup = listedGroup (Guid.NewGuid()) "Internal Master Category" 8
            let create name = { GroupId = None; Name = name }
            Expect.equal (validateCategoryGroupSave (viewOf (withGroups [ hidden ])) (create "urlaub")) (Error [ "Eine Gruppe urlaub gibt es schon." ]) "ausgeblendet"
            Expect.equal (validateCategoryGroupSave (viewOf (withGroups [ deleted ])) (create "urlaub")) (Ok (CreateGroup "urlaub")) "gelöscht"
            Expect.equal
                (validateCategoryGroupSave (viewOf (withGroups [ internalGroup ])) (create "Internal Master Category"))
                (Error [ "Eine Gruppe Internal Master Category gibt es schon." ])
                "intern"
            Expect.equal
                (validateCategoryGroupSave (viewOf (withGroups [ internalGroup ])) { GroupId = Some internalGroup.Id; Name = "Neu" })
                (Error [ UnknownGroupText ])
                "die interne Gruppe ist nicht änderbar"

        // budgeting-tehy1: das Merkmal „ausgeblendet“ aus YNAB zählt nicht mehr, eine solche Kategorie ist änderbar.
        testCase "nicht änderbar gilt wie unbekannt: interne Kategorie, Kreditkarten-Gruppe; eine in YNAB ausgeblendete ist änderbar" <| fun () ->
            let internalGroup, cards = Guid.NewGuid(), Guid.NewGuid()
            let rta, visa, hiddenOne = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            let list =
                let page = listOf ynabGroupsFixture [ { listedCategory alltag 5 hiddenOne "Alt" with HiddenInYnab = true } ]
                { page with
                    Groups =
                        page.Groups
                        @ [ { Group = listedGroup internalGroup "Internal Master Category" 2
                              Categories = [ { listedCategory internalGroup 0 rta "Inflow: Ready to Assign" with Kind = CL.ReadyToAssign } ] }
                            { Group = listedGroup cards "Credit Card Payments" 3; Categories = [ listedCategory cards 0 visa "Visa" ] } ] }
            let check save = validateCategorySave (viewOf list) save
            Expect.equal (check { CategoryId = Some rta; Name = "Geld"; GroupId = alltag }) (Error [ UnknownCategoryText ]) "interne Kategorie"
            Expect.equal (check { CategoryId = None; Name = "Karte"; GroupId = cards }) (Error [ UnknownGroupText ]) "Kreditkarten als Ziel"
            Expect.equal (check { CategoryId = Some visa; Name = "Visa"; GroupId = cards }) (Error [ UnknownCategoryAndGroupText ]) "Kreditkarte selbst"
            Expect.equal
                (check { CategoryId = Some hiddenOne; Name = "Neu"; GroupId = alltag })
                (Ok (PatchCategory (hiddenOne, Some "Neu", None)))
                "in YNAB ausgeblendete Kategorie"

        testCase "mehrere Gründe einer Anfrage kommen zusammen" <| fun () ->
            Expect.equal
                (validateCategorySave (viewOf (listOf ynabGroupsFixture [])) { CategoryId = Some (Guid.NewGuid()); Name = String('x', 51); GroupId = Guid.NewGuid() })
                (Error [ CategoryNameTooLongText; UnknownCategoryAndGroupText ])
                "Länge, Kategorie und Gruppe"
    ]

/// Die Antwort eines Schreibwegs als Satz.
let private message (result: Result<'a, string>) : string =
    match result with
    | Error message -> message
    | Ok value -> failtestf "Ablehnung erwartet, bekam %A" value

[<Tests>]
let handlerTests =
    testList "Kategorien verwalten: Schreibwege in BBs Kategorienliste" [
        testCase "eine neue Kategorie steht mit BBs Id am Ende ihrer Gruppe in Liste, ledger_categories und auf der Seite" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            let api = apiWith connect [ newId ]
            Expect.equal (api.saveCategory { CategoryId = None; Name = " Haustier "; GroupId = kinder } |> run) (Ok newId) "Id von BB"
            Expect.equal
                (storedCategory connect newId)
                (listedCategory kinder 1 newId "Haustier")
                "Gruppe, Art Normal, nach Kinderkram, nicht ausgeblendet, nicht gelöscht"
            Expect.equal (ledgerRowOf connect newId) (Some (newId, "Haustier", "Kinder")) "Name und Gruppenname im Kassenbuch"
            match api.getCategoryGroups () |> run with
            | Ok groups ->
                Expect.equal
                    ((groups |> List.find (fun g -> g.Id = kinder)).Categories |> List.map (fun c -> c.Name))
                    [ "Kinderkram"; "Haustier" ]
                    "die Seite zeigt sie sofort"
            | Error message -> failtest message

        testCase "Kategorie und Gruppe bekommen eine Guid von BB und stehen am Ende" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            let category, group = Guid.NewGuid(), Guid.NewGuid()
            let api = apiWith connect [ category; group ]
            Expect.equal (api.saveCategory { CategoryId = None; Name = "Haustier"; GroupId = alltag } |> run) (Ok category) "Kategorie"
            Expect.equal (api.saveCategoryGroup { GroupId = None; Name = "Freizeit" } |> run) (Ok group) "Gruppe"
            Expect.equal (storedCategory connect category) (listedCategory alltag 2 category "Haustier") "am Ende von Alltag"
            Expect.equal (ledgerRowOf connect category) (Some (category, "Haustier", "Alltag")) "Kassenbuch"
            Expect.equal (storedList connect).Groups.[2].Group (listedGroup group "Freizeit" 2) "die neue Gruppe am Ende der Gruppen"

        testCase "Liste und ledger_categories tragen nach Umbenennen und Verschieben den neuen Stand" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            let api = apiWith connect []
            Expect.equal (api.saveCategory { CategoryId = Some lebensmittel; Name = "Essen"; GroupId = alltag } |> run) (Ok lebensmittel) "umbenannt"
            Expect.equal (api.saveCategory { CategoryId = Some drogerie; Name = "Bad"; GroupId = kinder } |> run) (Ok drogerie) "umbenannt und verschoben"
            Expect.equal (storedCategory connect lebensmittel) (listedCategory alltag 0 lebensmittel "Essen") "Name neu, Stelle bleibt"
            Expect.equal (storedCategory connect drogerie) (listedCategory kinder 1 drogerie "Bad") "am Ende der neuen Gruppe"
            Expect.equal (ledgerRowOf connect lebensmittel) (Some (lebensmittel, "Essen", "Alltag")) "Name im Kassenbuch"
            Expect.equal (ledgerRowOf connect drogerie) (Some (drogerie, "Bad", "Kinder")) "Name und Gruppenname im Kassenbuch"

        testCase "eine umbenannte Gruppe zieht den Gruppennamen aller ihrer Kategorien in ledger_categories nach" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            let api = apiWith connect []
            Expect.equal (api.saveCategoryGroup { GroupId = Some alltag; Name = "Haushalt" } |> run) (Ok alltag) "umbenannt"
            Expect.equal (storedList connect).Groups.[0].Group (listedGroup alltag "Haushalt" 0) "Name in der Liste, Stelle bleibt"
            Expect.equal
                (ledgerRows connect |> List.filter (fun (_, _, group) -> group = "Haushalt") |> List.map (fun (id, _, _) -> id) |> List.sort)
                (List.sort [ lebensmittel; drogerie ])
                "beide Kategorien mit neuem Gruppennamen"
            Expect.equal (ledgerRowOf connect kinderkram) None "Kategorien anderer Gruppen unberührt"

        testCase "nichts geändert: nichts geschrieben" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            let api = apiWith connect []
            Expect.equal (api.saveCategory { CategoryId = Some drogerie; Name = "Drogerie"; GroupId = alltag } |> run) (Ok drogerie) "Kategorie"
            Expect.equal (api.saveCategoryGroup { GroupId = Some kinder; Name = "Kinder" } |> run) (Ok kinder) "Gruppe"
            Expect.isEmpty (ledgerRows connect) "nichts geschrieben"

        // budgeting-w6s2a: BB prüft gegen seine Liste; ein in YNAB ausgeblendeter Name sperrt.
        testCase "BB lehnt doppelte Namen, leere und zu lange Namen, deaktivierte Ziele und nicht änderbare Kategorien ab und schreibt nichts" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            let urlaub, alt, rta, internalGroup, cards = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            let hiddenUrlaub = Guid.NewGuid()
            do
                use conn = connect ()
                CL.upsertOn
                    conn
                    ([ listedGroup internalGroup "Internal Master Category" 2; listedGroup cards "Credit Card Payments" 3 ],
                     [ listedCategory alltag 2 urlaub "Urlaub"
                       { listedCategory kinder 1 hiddenUrlaub "Urlaub" with HiddenInYnab = true }
                       { listedCategory kinder 2 alt "Alt" with DeletedInYnab = true }
                       { listedCategory internalGroup 0 rta "Inflow: Ready to Assign" with Kind = CL.ReadyToAssign } ])
                Budgeting.Persistence.setCategoryGroupActiveOn conn kinder false now
            let api = apiWith connect [ newId ]
            let listBefore = storedList connect
            let cases =
                [ api.saveCategory { CategoryId = None; Name = "urlaub"; GroupId = alltag }, "In der Gruppe Alltag gibt es schon eine Kategorie urlaub."
                  api.saveCategory { CategoryId = Some drogerie; Name = "urlaub"; GroupId = alltag }, "In der Gruppe Alltag gibt es schon eine Kategorie urlaub."
                  api.saveCategory { CategoryId = Some kinderkram; Name = "urlaub"; GroupId = kinder }, "In der Gruppe Kinder gibt es schon eine Kategorie urlaub."
                  api.saveCategory { CategoryId = None; Name = " "; GroupId = alltag }, CategoryNameMissingText
                  api.saveCategory { CategoryId = None; Name = String('x', 51); GroupId = alltag }, CategoryNameTooLongText
                  api.saveCategoryGroup { GroupId = None; Name = String('x', 51) }, GroupNameTooLongText
                  api.saveCategory { CategoryId = Some drogerie; Name = "Drogerie"; GroupId = kinder }, "Gruppe Kinder ist in BB deaktiviert."
                  api.saveCategory { CategoryId = Some rta; Name = "Geld"; GroupId = alltag }, UnknownCategoryText
                  api.saveCategory { CategoryId = None; Name = "Visa"; GroupId = cards }, UnknownGroupText
                  api.saveCategory { CategoryId = None; Name = ""; GroupId = cards }, $"{CategoryNameMissingText} {UnknownGroupText}" ]
            for attempt, expected in cases do
                Expect.equal (attempt |> run) (Error expected) expected
            Expect.equal (storedList connect) listBefore "nichts geschrieben"
            // Derselbe Name in einer anderen Gruppe ist erlaubt.
            Expect.equal (api.saveCategory { CategoryId = None; Name = "Alt"; GroupId = alltag } |> run) (Ok newId) "in einer anderen Gruppe erlaubt"

        // budgeting-w6s2a: scheitert das Schreiben der Liste, meldet BB es ohne Text der Ausnahme.
        testCase "ein Wurf beim Schreiben der Liste kommt als Satz ohne Text der Ausnahme" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            Dapper.SqlMapper.Execute(
                anchor,
                "CREATE TRIGGER no_list_write BEFORE UPDATE ON budget_category_list_categories BEGIN SELECT RAISE(ABORT, 'Geheimer Grund'); END;
                 CREATE TRIGGER no_list_insert BEFORE INSERT ON budget_category_list_categories BEGIN SELECT RAISE(ABORT, 'Geheimer Grund'); END")
            |> ignore
            let ledgerBefore = ledgerRows connect
            let api = apiWith connect [ Guid.NewGuid() ]
            let created = api.saveCategory { CategoryId = None; Name = "Haustier"; GroupId = kinder } |> run
            Expect.equal created (Error CategoryListNotSavedText) "der Satz beim Anlegen"
            Expect.isFalse ((message created).Contains "Geheimer") "kein Text der Ausnahme"
            Expect.equal (api.saveCategory { CategoryId = Some drogerie; Name = "Bad"; GroupId = alltag } |> run) (Error CategoryListNotSavedText) "der Satz beim Umbenennen"
            Expect.equal (ledgerRows connect) ledgerBefore "ledger_categories unverändert"

        // Review budgeting-w6s2a: Liste und `ledger_categories` gehen in einer Transaktion. Scheitert erst das zweite
        // Schreiben, bleibt auch die schon geschriebene Liste unverändert.
        testCase "scheitert ledger_categories, bleibt auch BBs Liste unverändert" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            Dapper.SqlMapper.Execute(
                anchor,
                "CREATE TRIGGER no_ledger_write BEFORE UPDATE ON ledger_categories BEGIN SELECT RAISE(ABORT, 'Geheimer Grund'); END;
                 CREATE TRIGGER no_ledger_insert BEFORE INSERT ON ledger_categories BEGIN SELECT RAISE(ABORT, 'Geheimer Grund'); END")
            |> ignore
            let api = apiWith connect [ newId ]
            let notSaved = Error CategoryListNotSavedText
            Expect.equal (api.saveCategory { CategoryId = None; Name = "Haustier"; GroupId = kinder } |> run) notSaved "anlegen"
            Expect.equal (api.saveCategory { CategoryId = Some drogerie; Name = "Bad"; GroupId = alltag } |> run) notSaved "umbenennen"
            Expect.equal
                ((storedList connect).Groups |> List.map (fun g -> g.Group.Name, g.Categories |> List.map (fun c -> c.Name)))
                [ "Alltag", [ "Lebensmittel"; "Drogerie" ]; "Kinder", [ "Kinderkram" ] ]
                "keine neue Kategorie, kein neuer Name in der Liste"

        // Review budgeting-w6s2a: ohne Sperre bestanden zwei gleichzeitige Anlagen desselben Namens in derselben Gruppe
        // beide die Prüfung (Doppelklick auf „Speichern“) und standen an derselben Stelle der Liste. Der erste Befehl hält
        // hier beim Vergeben der Id an, also nach der Prüfung und vor dem Schreiben.
        testCase "zwei gleichzeitige Anlagen desselben Namens in derselben Gruppe: eine entsteht, die zweite wird abgelehnt" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            let entered = TaskCompletionSource<unit>(TaskCreationOptions.RunContinuationsAsynchronously)
            let release = TaskCompletionSource<unit>(TaskCreationOptions.RunContinuationsAsynchronously)
            let calls = ref 0
            let first, second = Guid.NewGuid(), Guid.NewGuid()
            let nextId () =
                if Interlocked.Increment(&calls.contents) = 1 then
                    entered.SetResult()
                    release.Task.Wait()
                    first
                else
                    second
            let save () =
                saveCategory connect nextId now { CategoryId = None; Name = "Haustier"; GroupId = kinder }
                |> Async.StartAsTask
            let one = save ()
            Expect.isTrue (entered.Task.Wait(TimeSpan.FromSeconds 10.)) "der erste Befehl vergibt gerade seine Id"
            let two = save ()
            // Auf eine Bedingung warten: der zweite Befehl steht an der Sperre oder ist (ohne Sperre) schon durch.
            Expect.isTrue
                (SpinWait.SpinUntil((fun () -> two.IsCompleted || CategoryCommandGuard.waitingCount () > 0), TimeSpan.FromSeconds 10.))
                "der zweite Befehl wartet oder ist fertig"
            release.SetResult()
            Expect.equal one.Result (Ok first) "die erste Anlage"
            Expect.equal two.Result (Error (RefusedByBb "In der Gruppe Kinder gibt es schon eine Kategorie Haustier.")) "die zweite abgelehnt"
            Expect.equal calls.Value 1 "nur eine Id vergeben"
            let inKinder = (storedList connect).Groups |> List.find (fun g -> g.Group.Id = kinder)
            Expect.equal
                (inKinder.Categories |> List.map (fun c -> c.Name, c.Position))
                [ "Kinderkram", 0; "Haustier", 1 ]
                "genau eine Haustier am Ende von Kinder"

        testCase "nach einem Wurf im Befehl ist die Sperre wieder frei und der nächste Befehl läuft durch" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            let save (nextId: unit -> Guid) =
                saveCategory connect nextId now { CategoryId = None; Name = "Haustier"; GroupId = kinder }
                |> Async.StartAsTask
            Expect.throws (fun () -> (save (fun () -> failwith "Id-Quelle weg")).Wait()) "der Wurf kommt durch"
            let next = save (fun () -> newId)
            Expect.isTrue (next.Wait(TimeSpan.FromSeconds 10.)) "der nächste Befehl wartet nicht ewig"
            Expect.equal next.Result (Ok newId) "angelegt"
    ]

[<Tests>]
let apiTests =
    testList "Kategorien verwalten: Endpoint" [
        // budgeting-h5n8x: die Seite liest BBs Kategorienliste mit BBs Zustand und Reihenfolge. Seit budgeting-tehy1
        // zeigt sie auch in YNAB ausgeblendete Gruppen und Kategorien.
        testCase "die Seite zeigt die Gruppen aus BBs Liste mit BBs Zustand und Reihenfolge, auch in YNAB ausgeblendete" <| fun () ->
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            let internalGroup, creditCards, hiddenGroup, deletedGroup = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            let hidden, deleted, rta, visa, inHiddenGroup = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            do
                use conn = connect ()
                CL.upsertOn
                    conn
                    ([ listedGroup internalGroup "Internal Master Category" 0
                       listedGroup alltag "Alltag" 1
                       listedGroup kinder "Kinder" 2
                       listedGroup creditCards "Credit Card Payments" 3
                       { listedGroup hiddenGroup "Ausgeblendete Gruppe" 4 with HiddenInYnab = true }
                       { listedGroup deletedGroup "Gelöschte Gruppe" 5 with DeletedInYnab = true } ],
                     [ { listedCategory internalGroup 0 rta "Inflow: Ready to Assign" with Kind = CL.ReadyToAssign }
                       listedCategory alltag 0 lebensmittel "Lebensmittel"
                       listedCategory alltag 1 drogerie "Drogerie"
                       { listedCategory alltag 2 hidden "Ausgeblendet" with HiddenInYnab = true }
                       { listedCategory alltag 3 deleted "Gelöscht" with DeletedInYnab = true }
                       listedCategory kinder 0 kinderkram "Kinderkram"
                       listedCategory creditCards 0 visa "Visa"
                       listedCategory hiddenGroup 0 inHiddenGroup "In ausgeblendeter Gruppe"
                       listedCategory deletedGroup 0 (Guid.NewGuid()) "In gelöschter Gruppe" ])
                Budgeting.Persistence.saveCategoryOrderOn conn alltag [ drogerie; lebensmittel ] DateTime.UtcNow
                Budgeting.Persistence.setCategoryActiveOn conn kinderkram false DateTime.UtcNow
            let api = apiWith connect []
            Expect.equal
                (api.getCategoryGroups () |> run)
                (Ok
                    [ { Id = alltag
                        Name = "Alltag"
                        Active = true
                        Categories =
                          [ { Id = drogerie; Name = "Drogerie"; Active = true }
                            { Id = lebensmittel; Name = "Lebensmittel"; Active = true }
                            { Id = hidden; Name = "Ausgeblendet"; Active = true } ] }
                      { Id = kinder; Name = "Kinder"; Active = true; Categories = [ { Id = kinderkram; Name = "Kinderkram"; Active = false } ] }
                      { Id = hiddenGroup
                        Name = "Ausgeblendete Gruppe"
                        Active = true
                        Categories = [ { Id = inHiddenGroup; Name = "In ausgeblendeter Gruppe"; Active = true } ] } ])
                "Alltag in BBs Reihenfolge, Kinderkram deaktiviert, ausgeblendete dabei, intern, Kreditkarten und gelöschte fehlen"

        testCase "die Seite ohne lesbare Liste: Satz statt Ausnahme" <| fun () ->
            let api =
                Server.Api.categoryApiWith
                    (fun () -> failwith "keine Datenbank")
                    { LoadMonthlyActivity = (fun _ _ -> failwith "kein Kassenbuch"); LoadFirstEntryDate = (fun () -> failwith "kein Kassenbuch") }
                    (fun () -> failwith "keine Id")
                    (fun () -> now)
                    TimeZoneInfo.Utc
            Expect.equal (api.getCategoryGroups () |> run) (Error "BB-Daten nicht lesbar: Kategorienliste nicht lesbar.") "Satz"
    ]

/// Die Zeilen in BBs Zustand der Kategorien (`budget_category_layout`).
let private layoutRows (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection) : int64 =
    use conn = connect ()
    Dapper.SqlMapper.ExecuteScalar<int64>(conn, "SELECT COUNT(*) FROM budget_category_layout")

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

/// Ein gespeicherter Stand des Monats: Drogerie mit `drogerieAvailable` Vortrag und damit verfügbar, der Rest leer.
let private storedMonth (month: string) (drogerieAvailable: decimal) : YnabMonth =
    let category (id: Guid) (name: string) (groupId: Guid) (group: string) (available: decimal) : YnabMonthCategory =
        { Id = id; Name = name; GroupName = group; GroupId = Some groupId
          Assigned = eur 0m; Activity = eur 0m; Available = eur available
          Target = None; Hidden = false; Deleted = false; Internal = false }
    { Month = month
      ToBeBudgeted = eur 0m
      Categories =
        [ category lebensmittel "Lebensmittel" alltag "Alltag" 0m
          category drogerie "Drogerie" alltag "Alltag" drogerieAvailable
          category kinderkram "Kinderkram" kinder "Kinder" 0m ] }

/// Hält `month` als gespeicherten Stand auf der Datenbank hinter `connect` fest, ohne Ereignis.
let private holdStand (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection) (month: YnabMonth) =
    use conn = connect ()
    if conn.State <> Data.ConnectionState.Open then conn.Open()
    use tx = conn.BeginTransaction()
    Budgeting.Persistence.writeYnabMonthSnapshotOn
        conn
        tx
        { Raw = month; FetchedAt = now; Validity = Server.Budgeting.Domain.SnapshotValidity.Current }
    tx.Commit()

[<Tests>]
let activeTests =
    testList "Kategorien verwalten: Aktivieren und Deaktivieren" [
        // Bug budgeting-wyhhr: Deaktivieren einer unbekannten Kategorie ging durch, mit dem Namen „Die Kategorie“ und 0 €
        // Verfügbar; es entstand eine Layout-Zeile für eine unbekannte Id. Seit budgeting-w6s2a gilt BBs Liste.
        testCase "eine Kategorie, die nicht änderbar in BBs Liste steht, wird nicht deaktiviert und nichts gespeichert" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            let rta = Guid.NewGuid()
            do
                use conn = connect ()
                CL.upsertOn
                    conn
                    ([ listedGroup (Guid.NewGuid()) "Internal Master Category" 2 ],
                     [ { listedCategory alltag 3 rta "Inflow: Ready to Assign" with Kind = CL.ReadyToAssign } ])
            let figuresAsked = ref 0
            let figures () = async { figuresAsked.Value <- figuresAsked.Value + 1; return None }
            for id in [ Guid.NewGuid(); rta ] do
                Expect.equal
                    (setCategoryActiveWith connect figures "2026-12-01" now { CategoryId = id; Active = false } |> run)
                    (Error (RefusedByBb "Kategorie nicht gefunden."))
                    "abgelehnt"
            Expect.equal figuresAsked.Value 0 "kein Stand gelesen"
            Expect.equal (layoutRows connect) 0L "keine Layout-Zeile"

        testCase "Aktivieren liest nichts" <| fun () ->
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            let result =
                setCategoryActiveWith connect (fun () -> failwith "kein Stand") "2026-12-01" now { CategoryId = Guid.NewGuid(); Active = true } |> run
            Expect.equal result (Ok ()) "aktiviert"
    ]

// budgeting-w6s2a: Deaktivieren liest Verfügbar aus dem gespeicherten Stand des laufenden Monats als BBs Zahl.
[<Tests>]
let storedStateTests =
    testList "Kategorien verwalten: Deaktivieren aus dem gespeicherten Stand" [
        testCase "mit gespeichertem Stand: 0 verfügbar geht, Verfügbares lehnt mit Betrag ab, auch für die Gruppe" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            holdStand connect (storedMonth "2026-12-01" 30m)
            let api = apiWith connect []
            Expect.equal (api.setCategoryActive { CategoryId = lebensmittel; Active = false } |> run) (Ok ()) "Lebensmittel ohne Geld"
            Expect.equal
                (api.setCategoryActive { CategoryId = drogerie; Active = false } |> run)
                (Error "Drogerie hat noch 30,00 €. Erst verschieben, dann deaktivieren.")
                "Drogerie mit Geld"
            Expect.equal
                (api.setCategoryGroupActive { GroupId = alltag; Active = false } |> run)
                (Error "Drogerie hat noch 30,00 €. Erst verschieben, dann deaktivieren.")
                "Gruppe mit Drogerie"
            Expect.equal (api.setCategoryGroupActive { GroupId = kinder; Active = false } |> run) (Ok ()) "Gruppe ohne Geld"
            match Budgeting.Persistence.loadCategoryLayoutWith connect |> run with
            | Ok layout ->
                Expect.equal layout.Deactivated (Set.ofList [ lebensmittel ]) "nur Lebensmittel"
                Expect.equal layout.DeactivatedGroups (Set.ofList [ kinder ]) "nur Kinder"
            | Error message -> failtest message

        testCase "eine heute angelegte Kategorie fehlt im Stand und hat Verfügbar 0" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            holdStand connect (storedMonth "2026-12-01" 30m)
            let api = apiWith connect [ newId ]
            Expect.equal (api.saveCategory { CategoryId = None; Name = "Neu"; GroupId = kinder } |> run) (Ok newId) "angelegt"
            Expect.equal (api.setCategoryActive { CategoryId = newId; Active = false } |> run) (Ok ()) "deaktiviert"

        testCase "ohne Stand des laufenden Monats lehnt BB Deaktivieren ab und schreibt nichts, Aktivieren geht" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            // Nur der November hat einen Stand, laufend ist der Dezember.
            holdStand connect (storedMonth "2026-11-01" 0m)
            let api = apiWith connect []
            let expected = Error "Der laufende Monat hat in BB noch keinen Stand, nicht deaktiviert. Die Budget-Seite einmal öffnen."
            Expect.equal (api.setCategoryActive { CategoryId = lebensmittel; Active = false } |> run) expected "Kategorie"
            Expect.equal (api.setCategoryGroupActive { GroupId = kinder; Active = false } |> run) expected "Gruppe"
            match Budgeting.Persistence.loadCategoryLayoutWith connect |> run with
            | Ok layout -> Expect.isTrue (layout.Deactivated.IsEmpty && layout.DeactivatedGroups.IsEmpty) "nichts geschrieben"
            | Error message -> failtest message
            Expect.equal (api.setCategoryActive { CategoryId = lebensmittel; Active = true } |> run) (Ok ()) "Aktivieren"
            Expect.equal (api.setCategoryGroupActive { GroupId = kinder; Active = true } |> run) (Ok ()) "Gruppe aktivieren"
    ]

/// Eine eigene Datenbank mit Haushalt und Drogerie in BBs Liste und dem Anker im November 2026, ohne YNAB-Stand.
let private chainDb () =
    let household, shop = Guid.NewGuid(), Guid.NewGuid()
    let anchorConn, connect = CategoryLayoutFixture.isolated ()
    Budgeting.Persistence.createYnabReferenceSchemaOn anchorConn
    CategoryLayoutFixture.fillList connect [ { Id = household; Name = "Haushalt"; Categories = [ { Id = shop; Name = "Drogerie" } ] } ]
    Budgeting.Persistence.appendAnchorOn
        anchorConn
        { Month = "2026-11-01"
          ReadAt = now
          InflowCategoryId = Guid.NewGuid()
          EndOfMonthToBeBudgeted = 100000L
          Derivation = { ChainEnd = "2026-12-01"; ChainEndToBeBudgeted = 100000L; Inflow = 0L; Assigned = 0L; Overspent = 0L }
          Categories = [ { Id = shop; Name = "Drogerie"; Available = 0L } ]
          Uncategorized = 0L
          Totals = Server.Budgeting.Domain.noAnchorTotals }
    anchorConn, connect, household, shop

/// BB weist Drogerie in `month` etwas zu, ohne Übernahme aus YNAB.
let private assignIn connect (month: string) (shop: Guid) (newAssigned: int64) =
    let line : Budgeting.Persistence.PlannedLine = { CategoryId = shop; CategoryName = "Drogerie"; OldAssigned = 0L; NewAssigned = newAssigned }
    Budgeting.Persistence.recordDecisionWith connect None now month MoneyAssigned [ line ] [] [] |> run |> BudgetEventsFixture.recordedOrFail |> ignore

let private expectRefused connect household shop (reason: string) =
    let api = apiWith connect []
    Expect.equal (api.setCategoryActive { CategoryId = shop; Active = false } |> run) (Error reason) "Kategorie"
    Expect.equal (api.setCategoryGroupActive { GroupId = household; Active = false } |> run) (Error reason) "Gruppe"
    match Budgeting.Persistence.loadCategoryLayoutWith connect |> run with
    | Ok layout -> Expect.isTrue (layout.Deactivated.IsEmpty && layout.DeactivatedGroups.IsEmpty) "nichts geschrieben"
    | Error message -> failtest message

// budgeting-wjcqg: Ohne YNAB hat ein neuer Monat keine Übernahme und keinen YNAB-Stand, der laufende Monat kommt aus BBs
// Kette ab dem Anker.
[<Tests>]
let withoutTakeoverTests =
    // Geteilt: die In-Memory-DB, weil `categoryApiWith` die Kette über `liveLedgerInputPort` aus dem Kassenbuch der
    // Anwendung speist. Isolation über neue Kategorie-Ids, Liste, Anker und Ereignisse liegen auf einer eigenen Datenbank.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Kategorien verwalten: Deaktivieren mit Anker und ohne YNAB-Stand" [
        let january, february = "2027-01-01", "2027-02-01"
        // Bug budgeting-wjcqg: Geprüft wurden nur die Monate mit Übernahme aus YNAB, eine Kategorie mit Geld in einem neuen
        // künftigen Monat ließ sich deaktivieren.
        testCase "Geld in einem künftigen Monat ohne Übernahme hindert Kategorie und Gruppe am Deaktivieren" <| fun () ->
            Ledger.Persistence.initializeLedgerSchema ()
            let anchorConn, connect, household, shop = chainDb ()
            use _ = anchorConn
            assignIn connect january shop 30000L
            expectRefused connect household shop "Drogerie hat im Januar 2027 30,00 € zugewiesen. Erst zurücknehmen, dann deaktivieren."

        testCase "Ein künftiger Monat mit Übernahme zählt neben einem ohne Übernahme weiter" <| fun () ->
            Ledger.Persistence.initializeLedgerSchema ()
            let anchorConn, connect, household, shop = chainDb ()
            use _ = anchorConn
            let taken month assigned =
                let id = match Budgeting.Events.monthIdOf month with Ok id -> id | Error e -> failtest e
                Budgeting.Persistence.appendOn
                    anchorConn
                    (Budgeting.Events.MonthStream id)
                    [ now, Budgeting.Events.BudgetEvent.BudgetTakenOverFromYnab { Month = id; Categories = [ { CategoryId = shop; CategoryName = "Drogerie"; Assigned = assigned } ] } ]
                |> ignore
            taken january 20000L
            assignIn connect february shop 30000L
            expectRefused
                connect
                household
                shop
                "Drogerie hat im Januar 2027 20,00 € zugewiesen. Erst zurücknehmen, dann deaktivieren. Drogerie hat im Februar 2027 30,00 € zugewiesen. Erst zurücknehmen, dann deaktivieren."

        // Review budgeting-wjcqg: Die Grenze zu den künftigen Monaten liegt nach dem laufenden Monat. Sein Zugewiesen zählt
        // nicht als künftiges Geld, für ihn gilt nur Verfügbar. Drogerie hat im Dezember 30 € zugewiesen und 30 € ausgegeben.
        testCase "Zugewiesen im laufenden Monat bei Verfügbar 0 hindert das Deaktivieren nicht" <| fun () ->
            Ledger.Persistence.initializeLedgerSchema ()
            let anchorConn, connect, household, shop = chainDb ()
            use _ = anchorConn
            assignIn connect "2026-12-01" shop 30000L
            let spent : Server.Budgeting.CommandHandlers.LedgerActivityPort =
                { LoadMonthlyActivity =
                    fun ids months ->
                        async {
                            let december = DateTime(2026, 12, 1)
                            return
                                if List.contains shop ids && List.contains december months then
                                    Map.ofList [ shop, [ december, { Amount = -30m; Currency = "EUR" } ] ]
                                else
                                    Map.empty
                        }
                  LoadFirstEntryDate = fun () -> async { return Some (DateTime(2026, 1, 1)) } }
            let api =
                Server.Api.categoryApiWith
                    connect
                    spent
                    Guid.NewGuid
                    (fun () -> now)
                    TimeZoneInfo.Utc
            Expect.equal (api.setCategoryActive { CategoryId = shop; Active = false } |> run) (Ok ()) "Kategorie"
            Expect.equal (api.setCategoryGroupActive { GroupId = household; Active = false } |> run) (Ok ()) "Gruppe"

        testCase "Ohne Geld in künftigen Monaten lassen sich Kategorie und Gruppe deaktivieren, auch nach Zurücknehmen" <| fun () ->
            Ledger.Persistence.initializeLedgerSchema ()
            let anchorConn, connect, household, shop = chainDb ()
            use _ = anchorConn
            assignIn connect january shop 30000L
            assignIn connect january shop 0L
            let api = apiWith connect []
            Expect.equal (api.setCategoryActive { CategoryId = shop; Active = false } |> run) (Ok ()) "Kategorie"
            Expect.equal (api.setCategoryGroupActive { GroupId = household; Active = false } |> run) (Ok ()) "Gruppe"
            match Budgeting.Persistence.loadCategoryLayoutWith connect |> run with
            | Ok layout -> Expect.equal (layout.Deactivated, layout.DeactivatedGroups) (Set.ofList [ shop ], Set.ofList [ household ]) "beide festgehalten"
            | Error message -> failtest message
    ]
