module Tests.RulesByCategoryTests

// categorization-k57rh: die Liste der Regeln nach Kategorie. Was sie zeigt, rechnet `ByCategory.overview` rein aus dem Modell;
// Aufklappen, Suche und das Laden von Treffern und Vorrang laufen über das echte `update`.

open System
open Expecto
open Shared.Domain
open Types
open Components.Rules.Types
open Components.Rules.ByCategory
open Components.Rules.State
open Components.Rules.View

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private categoryId (n: int) = YnabCategoryId (Guid($"10000000-0000-0000-0000-{n:D12}"))
let private category (n: int) (name: string) (group: string) : YnabCategory =
    { Id = categoryId n; Name = name; GroupName = group; Available = None }

let private rule (n: int) (name: string) (pattern: string) (inCategory: int) : Rule =
    { Id = RuleId (Guid($"00000000-0000-0000-0000-{n:D12}"))
      Name = name; Pattern = pattern; PatternType = Contains; TargetField = Combined
      CategoryId = categoryId inCategory; CategoryName = $"Alter Name {inCategory}"; PayeeOverride = None; Amount = None; Enabled = true
      CreatedAt = DateTime(2026, 1, 1); UpdatedAt = DateTime(2026, 1, 1) }

// Die Reihenfolge der Kategorienliste ist die des Budgets, nicht die des Alphabets.
let private categories = [ category 1 "Essen" "Alltag"; category 2 "Drogerie" "Alltag"; category 9 "Bahn" "Alltag"; category 3 "Garten" "Wohnen" ]

let private shop = rule 1 "Musterkauf" "musterkauf" 1
let private market = rule 2 "Markt" "markt" 1
let private garden = rule 3 "Baumarkt" "baumarkt" 3
let private soap = rule 4 "Drogerie Sonnig" "sonnig" 2

let private day (n: int) = DateTime(2026, 12, n)

let private hitOn (n: int) (date: DateTime) (inCategory: RuleHitCategory) : RuleHit =
    { EntryId = Guid($"20000000-0000-0000-0000-{n:D12}"); Date = date; Payee = Some $"Händler {n}"; Amount = eur -10m; Category = inCategory; Changed = false }

let private today (n: int) = RuleHitCategory.Category (categoryId n, $"Kategorie {n}")

let private summary (rule: Rule) (count: int) (last: DateTime) (perCategory: RuleHit list) : RuleHitSummary =
    { RuleId = rule.Id; Count = count; ChangedCount = 0; LastDate = last; Latest = []; LatestPerCategory = perCategory }

let private page (rules: Rule list) (summaries: RuleHitSummary list) : Model =
    { fst (init ()) with
        Rules = Success rules
        LoadVersion = 1
        Categories = Success categories
        Hits = Success { CountedSince = Some (DateTime(2026, 10, 20)); Rules = summaries } }

let private show (model: Model) : Overview =
    match model.Rules with
    | Success rules -> overview model rules
    | other -> failtest $"keine Liste: %A{other}"

let private step (msg: Msg) (model: Model) : Model = let m, _, _ = update msg model in m
let private steps (msgs: Msg list) (model: Model) = msgs |> List.fold (fun m msg -> step msg m) model

let private blocks (shown: Overview) = shown.Groups |> List.collect (fun group -> group.Categories)
let private blockOf (n: int) (shown: Overview) =
    blocks shown |> List.tryFind (fun block -> block.Id = categoryId n) |> Option.defaultWith (fun () -> failtest $"Kategorie {n} fehlt")
let private lines (block: CategoryBlock) = block.Rows |> List.choose (function RuleRow line -> Some line | RemovedRow _ -> None)
let private names (block: CategoryBlock) = lines block |> List.map (fun line -> line.Rule.Name)
let private lineOf (rule: Rule) (shown: Overview) =
    blocks shown |> List.collect lines |> List.tryFind (fun line -> line.Rule.Id = rule.Id) |> Option.defaultWith (fun () -> failtest $"{rule.Name} fehlt")

[<Tests>]
let overviewTests =
    testList "Regeln nach Kategorie: Liste" [
        // GIVEN Kategorien in der Reihenfolge des Budgets, eine davon ohne Regel WHEN die Liste steht THEN eine Zeile je
        // Kategorie mit Regeln, in ihren Gruppen, der Name aus der Kategorienliste.
        test "Gruppen und Kategorien stehen in der Reihenfolge des Budgets, eine Kategorie ohne Regel fehlt" {
            let shown = show (page [ garden; soap; market; shop ] [])
            Expect.equal
                (shown.Groups |> List.map (fun g -> g.Name, g.Categories |> List.map (fun c -> c.Name)))
                [ "Alltag", [ "Essen"; "Drogerie" ]; "Wohnen", [ "Garten" ] ]
                "wie im Budget"
            Expect.equal (shown.RuleCount, shown.CategoryCount) (4, 3) "gezählt"
        }
        test "Fehlt die Kategorie in der Liste, steht der Name aus der Regel unter Ohne Gruppe am Ende, deutsch sortiert" {
            let lost name n = { rule (40 + n) name name (40 + n) with CategoryName = name }
            let shown = show (page [ lost "Zoo" 1; lost "Ärzte" 2; shop; lost "Bücher" 3 ] [])
            Expect.equal
                (shown.Groups |> List.map (fun g -> g.Name, g.Categories |> List.map (fun c -> c.Name)))
                [ "Alltag", [ "Essen" ]; "Ohne Gruppe", [ "Ärzte"; "Bücher"; "Zoo" ] ]
                "am Ende"
            let failed = { page [ shop ] [] with Categories = Failure "weg" }
            Expect.equal ((show failed).Groups |> List.map (fun g -> g.Name)) [ "Ohne Gruppe" ] "ohne Kategorienliste alle"
        }
        test "Die Zeile der Kategorie nennt die Muster mit Betrag, den letzten Treffer und die Summe" {
            let paid = { rule 5 "Videoabo" "appshop" 1 with Amount = Some (eur 1234.5m) }
            let shown = show (page [ shop; market; paid ] [ summary shop 61 (day 30) []; summary market 23 (day 27) [] ])
            let essen = blockOf 1 shown
            Expect.equal essen.Patterns "musterkauf, markt, appshop 1.234,50 €" "in der Reihenfolge der Regeln"
            Expect.equal essen.Figures (Some { Count = 84; Last = Some (day 30) }) "Summe und jüngster"
        }
        test "Ohne Treffer steht 0 und kein Datum, die Regel ist gedämpft, eine inaktive auch mit Treffern" {
            let off = { market with Enabled = false }
            let shown = show (page [ shop; off; soap ] [ summary off 3 (day 1) []; summary soap 2 (day 2) [] ])
            Expect.equal (lineOf shop shown).Figures (Some { Count = 0; Last = None }) "keiner"
            Expect.equal (blockOf 3 (show (page [ garden ] []))).Figures (Some { Count = 0; Last = None }) "Kategorie ohne Treffer"
            Expect.equal
                ([ shop; off; soap ] |> List.map (fun r -> (lineOf r shown).IsMuted))
                [ true; true; false ]
                "ohne Treffer, inaktiv, mit Treffern"
        }
        test "In der Kategorie steht die Regel mit dem jüngsten Treffer oben, ohne Treffer nach Name, Umlaute wie ihr Grundbuchstabe" {
            let named n name = rule n name name 1
            let arzt, bar, zoo, late, early = named 10 "Ärzte", named 11 "bar", named 12 "Zoo", named 13 "Spät", named 14 "Früh"
            let tie = named 15 "Auch spät"
            let shown =
                show (page [ zoo; early; bar; late; arzt; tie ] [ summary early 9 (day 1) []; summary late 1 (day 9) []; summary tie 1 (day 9) [] ])
            Expect.equal (names (blockOf 1 shown)) [ "Auch spät"; "Spät"; "Früh"; "Ärzte"; "bar"; "Zoo" ] "jüngster, dann Name"
            let german = [ "Osten"; "Österreich"; "Pass"; "Paß B"; "Uhr"; "Übung"; "Vase" ]
            let named = german |> List.mapi (fun i name -> rule (20 + i) name name 1) |> List.rev
            Expect.equal (names (blockOf 1 (show (page named [])))) [ "Osten"; "Österreich"; "Pass"; "Paß B"; "Übung"; "Uhr"; "Vase" ] "ö, ü und ß"
        }
        test "Datum und Anzahl einer Zeile: ohne Treffer keiner und 0, ohne gelesene Treffer nichts" {
            for figures, expected in
                [ Some { Count = 1204; Last = Some (day 9) }, ("09.12.", "1.204"); Some { Count = 0; Last = None }, ("keiner", "0"); None, ("", "") ] do
                Expect.equal (figureTexts figures) expected $"%A{figures}"
        }
        // GIVEN Treffer, die nicht gelesen sind WHEN die Liste steht THEN ohne Zahlen, nach Name, und niemand gilt als ohne Treffer.
        test "Ohne gelesene Treffer steht die Liste ohne Zahlen" {
            for hits in [ Failure "weg"; Loading; NotAsked ] do
                let shown = show { page [ shop; market ] [] with Hits = hits }
                let essen = blockOf 1 shown
                Expect.isNone essen.Figures $"Kategorie, %A{hits}"
                Expect.equal (names essen) [ "Markt"; "Musterkauf" ] "nach Name"
                Expect.isTrue (lines essen |> List.forall (fun line -> line.Figures.IsNone && not line.IsMuted)) "Regeln"
                Expect.isEmpty essen.Recent "keine Buchungen"
        }
        test "Hinter dem Muster stehen nur Abweichungen, in fester Reihenfolge" {
            let plain = lineOf shop (show (page [ shop ] []))
            Expect.isEmpty plain.Notes "Enthält in Payee & Memo, jeder Betrag, aktiv"
            let all =
                { market with Amount = Some (eur 8.99m); TargetField = Payee; PatternType = Exact; Enabled = false }
            let model =
                { page [ all; garden; soap ] [] with
                    Precedences = [ { Winner = all.Id; Loser = soap.Id }; { Winner = garden.Id; Loser = all.Id } ] }
            Expect.equal
                (lineOf all (show model)).Notes
                [ "nur 8,99 €"; "nur Payee"; "Exakt"; "vor „Drogerie Sonnig“"; "nach „Baumarkt“"; "inaktiv" ]
                "alle"
            let memo = { market with TargetField = Memo; PatternType = PatternType.Regex }
            Expect.equal (lineOf memo (show (page [ memo ] []))).Notes [ "nur Memo"; "Regex" ] "Memo und Regex"
        }
        // Skizze: „Videoabo“ zeigt nur „nur 8,99 €“, die Gegenregel „nach „Videoabo““.
        test "Entscheidet der Betrag, steht nur bei der Regel ohne Betrag nach" {
            let app = rule 20 "Appshop" "appshop  zahlung" 1
            let video = { rule 21 "Videoabo" "Appshop Zahlung" 2 with Amount = Some (eur 8.99m) }
            // Ein gespeicherter Vorrang in Gegenrichtung zählt nicht, der Betrag schlägt ihn (ADR 0128 Punkt 3).
            let model = { page [ app; video ] [] with Precedences = [ { Winner = app.Id; Loser = video.Id } ] }
            Expect.equal (lineOf video (show model)).Notes [ "nur 8,99 €" ] "Gewinner"
            Expect.equal (lineOf app (show model)).Notes [ "nach „Videoabo“" ] "Verlierer"
        }
        test "Eine inaktive Gegenregel steht nicht da, weder mit Vorrang noch mit Betrag" {
            let exact = { garden with Pattern = market.Pattern; Amount = Some (eur 8.99m) }
            for label, other, precedences in
                [ "Vorrang", garden, [ { Winner = garden.Id; Loser = market.Id } ]
                  "Betrag", exact, [] ] do
                let notesWith enabled =
                    (lineOf market (show { page [ market; { other with Enabled = enabled } ] [] with Precedences = precedences })).Notes
                Expect.equal (notesWith true) [ "nach „Baumarkt“" ] $"{label}: aktiv"
                Expect.isEmpty (notesWith false) $"{label}: inaktiv, sie greift nirgends"
        }
        test "Ein Vorrang gegen eine Regel derselben Kategorie oder eine gelöschte zählt nicht" {
            let model =
                { page [ shop; market ] [] with
                    Precedences = [ { Winner = shop.Id; Loser = market.Id }; { Winner = shop.Id; Loser = garden.Id } ] }
            Expect.isEmpty (lineOf shop (show model)).Notes "nichts"
        }
        // GIVEN Treffer mehrerer Regeln, einer davon heute in einer anderen Kategorie, eine Buchung über zwei Regeln WHEN die
        // Kategorie steht THEN die letzten drei, die noch sie tragen, jede Buchung einmal.
        test "Die letzten Buchungen sind die letzten drei über alle Regeln, die noch diese Kategorie tragen" {
            let twice = hitOn 2 (day 20) (today 1)
            let shown =
                show (
                    page [ shop; market; soap ]
                        [ summary shop 4 (day 30) [ hitOn 1 (day 30) (today 2); twice; hitOn 3 (day 10) (today 1); hitOn 4 (day 9) (today 1) ]
                          summary market 2 (day 25) [ hitOn 5 (day 25) (today 1); twice ]
                          summary soap 1 (day 28) [ hitOn 6 (day 28) (today 1) ] ])
            Expect.equal ((blockOf 1 shown).Recent |> List.map (fun hit -> hit.Date)) [ day 25; day 20; day 10 ] "Essen"
            Expect.isEmpty (blockOf 2 shown).Recent "über die Regeln von Drogerie trägt keine mehr Drogerie"
        }
        test "Die gelöschte Regel hinterlässt ihre Zeile an ihrer Stelle, auch als letzte ihrer Kategorie" {
            let removedRow (r: Rule) = { Rule = r; Phase = Removed }
            let hits = [ summary shop 5 (day 9) []; summary market 2 (day 20) [] ]
            let third = rule 30 "Anker" "anker" 1
            let isRemoved = function RemovedRow _ -> true | RuleRow _ -> false
            let positions (rules: Rule list) (gone: Rule) =
                (blockOf 1 (show { page rules hits with Removed = Some (removedRow gone) })).Rows |> List.map isRemoved
            Expect.equal (positions [ shop; third ] market) [ true; false; false ] "jüngster Treffer: oben"
            Expect.equal (positions [ market; third ] shop) [ false; true; false ] "Mitte"
            Expect.equal (positions [ market; shop ] third) [ false; false; true ] "ohne Treffer: unten"
            let alone = show { page [ shop ] [] with Removed = Some (removedRow garden) }
            let block = blockOf 3 alone
            Expect.equal (block.Name, block.Patterns, block.Rows) ("Garten", "", [ RemovedRow (removedRow garden) ]) "ihre Kategorie bleibt"
            Expect.equal (alone.RuleCount, alone.CategoryCount) (1, 1) "sie zählt nicht mit"
        }
        test "Der Satz über der Liste nennt den Tag des Servers, ohne ein Ereignis fehlt er" {
            let model = page [ shop ] []
            Expect.equal (hintText model (show model)) (Some "Treffer zählen ab dem 20.10.2026.") "Datum"
            let never = { model with Hits = Success { CountedSince = None; Rules = [] } }
            Expect.isNone (hintText never (show never)) "kein Ereignis"
            let failed = { model with Hits = Failure "weg" }
            Expect.isNone (hintText failed (show failed)) "nicht gelesen: dort steht der Grund"
            let loading = { model with Hits = Loading }
            Expect.equal (hintText loading (show loading)) (Some "Treffer werden geladen…") "hält den Platz frei"
        }
    ]

[<Tests>]
let searchTests =
    testList "Regeln nach Kategorie: Suche" [
        let bar = rule 7 "Kiosk" "ecke am MARKT" 2
        let base' = page [ shop; market; garden; soap; bar ] [ summary shop 61 (day 30) [ hitOn 1 (day 30) (today 1) ]; summary market 23 (day 27) [] ]
        let search text = step (SearchEntered text) base'

        test "Sie findet Name und Muster ohne Groß- und Kleinschreibung, Treffer stehen offen mit ihren eigenen Zahlen" {
            let shown = show (search " MarKt ")
            Expect.equal (blocks shown |> List.map (fun b -> b.Name, names b)) [ "Essen", [ "Markt" ]; "Drogerie", [ "Kiosk" ]; "Garten", [ "Baumarkt" ] ] "gefunden"
            Expect.isTrue (blocks shown |> List.forall (fun b -> b.IsOpen)) "offen"
            let essen = blockOf 1 shown
            Expect.equal (essen.Patterns, essen.Figures) ("markt", Some { Count = 23; Last = Some (day 27) }) "nur die gefundenen"
            Expect.isEmpty essen.Recent "ohne letzte Buchungen"
            Expect.equal (hintText (search " MarKt ") shown) (Some "3 Regeln in 3 Kategorien") "gezählt"
            let one = search "sonnig"
            Expect.equal (hintText one (show one)) (Some "1 Regel in 1 Kategorie") "Einzahl"
        }
        test "Passt der Name der Kategorie, stehen alle ihre Regeln da" {
            Expect.equal (blocks (show (search "drog")) |> List.map (fun b -> b.Name, names b)) [ "Drogerie", [ "Drogerie Sonnig"; "Kiosk" ] ] "alle"
            Expect.isEmpty (blocks (show (search "alter name"))) "der alte Name aus der Regel zählt nicht"
        }
        test "Ohne Treffer ist die Liste leer, geleert steht sie wieder zu da" {
            let nothing = search "xyz"
            Expect.isEmpty (show nothing).Groups "leer"
            Expect.isNone (hintText nothing (show nothing)) "kein Satz über dem leeren Zustand"
            let cleared = step (SearchEntered "") nothing
            Expect.equal (blocks (show cleared) |> List.map (fun b -> b.IsOpen)) [ false; false; false ] "zu"
            Expect.isTrue (blocks (show (step (SearchEntered "  ") base')) |> List.forall (fun b -> not b.IsOpen)) "nur Leerzeichen ist keine Suche"
        }
        test "In der Suche klappt ein Tipp zu und wieder auf, eine neue Suche beginnt offen, der Stand ohne Suche bleibt" {
            let withOpen = step (CategoryToggled (categoryId 3)) base'
            let searching = steps [ SearchEntered "markt"; CategoryToggled (categoryId 1) ] withOpen
            let isOpen n model = (blockOf n (show model)).IsOpen
            Expect.isFalse (isOpen 1 searching) "zugeklappt"
            Expect.isTrue (isOpen 1 (step (CategoryToggled (categoryId 1)) searching)) "wieder auf"
            Expect.isTrue (isOpen 1 (step (SearchEntered "mark") searching)) "neue Suche"
            let cleared = step (SearchEntered "") searching
            Expect.equal (isOpen 1 cleared, isOpen 3 cleared) (false, true) "wie vor der Suche"
        }
        // Bug (Verifier, categorization-k57rh): Zeigte die Suche die gelöschte Regel nicht, fehlten Zeile und „Rückgängig“, und die
        // nächste Aktion nahm beides weg.
        test "Die Zeile „gelöscht“ steht auch da, wenn die Suche die Regel nicht zeigt, gezählt wird sie nicht" {
            let start = page [ soap; garden ] []
            let searchedBefore = steps [ RuleChosen soap.Id; SearchEntered "baumarkt"; DeleteRequested ] start
            let searchedAfter = steps [ RuleChosen soap.Id; DeleteRequested; SearchEntered "baumarkt" ] start
            for label, model in [ "vor dem Löschen gesucht", searchedBefore; "danach gesucht", searchedAfter ] do
                let shown = show model
                let block = blockOf 2 shown
                Expect.isTrue block.IsOpen $"{label}: offen"
                Expect.equal block.Rows [ RemovedRow { Rule = soap; Phase = Removing } ] $"{label}: nur die Zeile"
                Expect.equal (shown.RuleCount, shown.CategoryCount) (1, 1) $"{label}: gefunden ist der Baumarkt"
            let nothingFound = step (SearchEntered "kino") searchedBefore
            Expect.equal (hintText nothingFound (show nothingFound)) (Some "Keine Regel passt zur Suche.") "ohne Treffer"
        }
        test "Ein Fehler an einer Regel, die gerade nicht zu sehen ist, steht über der Liste" {
            let failed = { page [ shop; soap ] [] with Fault = Some { RuleId = shop.Id; Text = "Nicht gespeichert: weg" } }
            let opened = step (CategoryToggled shop.CategoryId) failed
            for label, model, expected in
                [ "zu sehen", opened, None
                  "zugeklappt", failed, Some "Nicht gespeichert: weg"
                  "nicht in der Suche", step (SearchEntered "sonnig") opened, Some "Nicht gespeichert: weg" ] do
                Expect.equal (faultAboveList model) expected label
        }
    ]

[<Tests>]
let openTests =
    testList "Regeln nach Kategorie: Aufklappen" [
        let base' = page [ shop; market; garden; soap ] []
        let openIds (model: Model) = blocks (show model) |> List.filter (fun b -> b.IsOpen) |> List.map (fun b -> b.Name)
        let requestOf (model: Model) =
            match model.Panel with
            | Some { Save = Saving request } -> request
            | other -> failtest $"kein Speichern läuft: %A{other}"

        test "Beim Betreten sind alle zu, mehrere können offen sein, erneutes Betreten schließt sie und leert die Suche" {
            Expect.isEmpty (openIds base') "zu"
            let two = steps [ CategoryToggled (categoryId 1); CategoryToggled (categoryId 3) ] base'
            Expect.equal (openIds two) [ "Essen"; "Garten" ] "zwei"
            Expect.equal (openIds (step (CategoryToggled (categoryId 1)) two)) [ "Garten" ] "eine zu"
            let again = step RulesEntered { two with Search = "markt" }
            Expect.equal (again.OpenCategories, again.Search) (Set.empty, "") "neu betreten"
            Expect.isTrue (RemoteData.isSuccess again.Rules) "die Liste bleibt stehen"
        }
        test "Gezeigt werden nur Regeln offener Kategorien, in der Reihenfolge der Liste" {
            let model = steps [ CategoryToggled (categoryId 3); CategoryToggled (categoryId 1) ] base'
            Expect.equal (visibleRules model |> List.map (fun r -> r.Name)) [ "Markt"; "Musterkauf"; "Baumarkt" ] "sichtbar"
        }
        // GIVEN die Kategorie der Regel ist zu WHEN eine Regel angelegt, geändert, gelöscht oder wiederhergestellt ist oder ein
        // Fehler zu ihr kommt THEN geht ihre Kategorie auf, damit Leuchten, Zeile und Fehler zu sehen sind.
        test "Die Kategorie der Regel geht auf, wenn sie leuchtet, gelöscht ist oder einen Fehler hat" {
            let created = rule 9 "Neu" "neu" 3
            let creating = steps [ NewRuleRequested; PatternEntered "neu"; CategoryChosen (Some (categoryId 3)); CreateRequested InSheet ] base'
            Expect.equal (openIds (step (RuleCreated (InSheet, FromRulesPage, requestOf creating, [], Ok created)) creating)) [ "Garten" ] "angelegt"
            let changing = steps [ RuleChosen shop.Id; ChangeRequested InPanel ] base'
            let moved = { shop with CategoryId = categoryId 3 }
            Expect.equal (openIds (step (RuleChanged (InPanel, shop.Id, requestOf changing, [], Ok moved)) changing)) [ "Garten" ] "die neue Kategorie"
            let late = steps [ PanelClosed; RuleChanged (InPanel, shop.Id, requestOf changing, [], Error (RulesError.DatabaseError ("update", "weg"))) ] changing
            Expect.equal (openIds late) [ "Essen" ] "Fehler unter der Regel"
            let deleted = steps [ RuleChosen soap.Id; DeleteRequested ] base'
            Expect.equal (openIds deleted) [ "Drogerie" ] "gelöscht"
            let closed = step (CategoryToggled (categoryId 2)) deleted
            Expect.equal (openIds (step (RuleDeleted (soap, Error (RulesError.DatabaseError ("delete", "weg")))) closed)) [ "Drogerie" ] "nicht gelöscht"
            let restoring = steps [ RuleDeleted (soap, Ok ()); RestoreRequested ] closed
            Expect.equal (openIds (step (RuleRestored (soap, Ok [ shop; market; garden; soap ])) restoring)) [ "Drogerie" ] "wiederhergestellt"
            let entryId = Guid.NewGuid()
            let fromEntry =
                steps [ EntryRuleRequested (entryId, { Payee = "Neu"; Memo = ""; Amount = eur -1m }, Some (categoryId 3)); CreateRequested InSheet ] base'
            Expect.isEmpty (openIds (step (RuleCreated (InSheet, FromEntry entryId, requestOf fromEntry, [], Ok created)) fromEntry)) "aus einer Buchung bleibt sie zu"
        }
        // Bug (Verifier, categorization-k57rh): In einer zugeklappten Kategorie blieb die rote Zeile mit „Erneut“ verborgen.
        test "Scheitert Rückgängig, geht die Kategorie auf, auch wenn sie inzwischen zu ist" {
            let failure = RuleRestored (soap, Error (RulesError.DatabaseError ("restore_rule", "weg")))
            let restoring = steps [ RuleChosen soap.Id; DeleteRequested; RuleDeleted (soap, Ok ()); RestoreRequested ] (page [ soap; garden ] [])
            for label, before in [ "zugeklappt", [ CategoryToggled (categoryId 2) ]; "in der Suche zugeklappt", [ SearchEntered "baumarkt"; CategoryToggled (categoryId 2) ] ] do
                let closed = steps before restoring
                Expect.isFalse (blockOf 2 (show closed)).IsOpen $"{label}: zu"
                let block = blockOf 2 (show (step failure closed))
                Expect.isTrue block.IsOpen $"{label}: offen"
                Expect.equal block.Rows [ RemovedRow { Rule = soap; Phase = RestoreFailed "weg" } ] $"{label}: mit Grund"
        }
        // GIVEN eine Suche, die die gespeicherte Regel nicht zeigt WHEN sie angelegt ist THEN ist die Suche leer und die Regel zu
        // sehen. Kommt die Antwort erst nach dem Schließen, bleibt, was Roman gerade sucht.
        test "Zeigt die Suche die gespeicherte Regel nicht, leert sie sich, sonst bleibt sie" {
            let creating =
                steps [ SearchEntered "sonnig"; NewRuleRequested; PatternEntered "neu"; CategoryChosen (Some (categoryId 3)); CreateRequested InSheet ] base'
            let answer = RuleCreated (InSheet, FromRulesPage, requestOf creating, [], Ok (rule 9 "Neu" "neu" 3))
            Expect.equal (step answer creating).Search "" "geleert"
            Expect.equal (steps [ PanelClosed; answer ] creating).Search "sonnig" "nach dem Schließen bleibt sie"
            let found = RuleCreated (InSheet, FromRulesPage, requestOf creating, [], Ok (rule 9 "Sonnig zwei" "neu" 3))
            Expect.equal (step found creating).Search "sonnig" "gefunden: bleibt"
            let collapsed = steps [ CategoryToggled (categoryId 2); CategoryToggled (categoryId 3) ] creating
            Expect.equal (openIds (step found collapsed)) [ "Garten" ] "in der Suche zugeklappt: geht auf"
        }
    ]

/// Wartet die Antworten aller Effekte ab.
let private answersOf (cmd: Elmish.Cmd<Msg>) : Msg list =
    let answered = new System.Collections.Concurrent.BlockingCollection<Msg>()
    cmd |> List.iter (fun effect -> effect answered.Add)
    [ for _ in cmd do
          let mutable m = Unchecked.defaultof<Msg>
          if not (answered.TryTake(&m, 5000)) then failtest "Aufruf ohne Antwort"
          m ]

[<Tests>]
let loadTests =
    testList "Regeln nach Kategorie: Laden" [
        let pair = { Winner = garden.Id; Loser = market.Id }
        let hits = { CountedSince = Some (day 1); Rules = [ summary shop 1 (day 2) [] ] }
        let ports =
            { livePorts with
                GetAll = fun () -> async { return [ shop; market; garden ] }
                GetPrecedences = fun () -> async { return [ pair ] }
                GetHits = fun () -> async { return hits } }
        let loadWith ports model =
            let loading, cmd, _ = updateWith ports RulesEntered model
            loading, steps (answersOf cmd) loading

        test "Das Betreten lädt Regeln mit Vorrang und die Treffer" {
            let loading, loaded = loadWith ports (fst (init ()))
            Expect.equal (loading.Rules, loading.Hits) (Loading, Loading) "lädt"
            Expect.equal (loaded.Rules, loaded.Precedences, loaded.Hits) (Success [ shop; market; garden ], [ pair ], Success hits) "da"
        }
        test "Scheitert nur das Lesen der Treffer, steht die Liste trotzdem, mit dem Grund; ein Neuladen holt sie nach" {
            let _, failed = loadWith { ports with GetHits = fun () -> async { return failwith "weg" } } (page [ shop ] [])
            Expect.isTrue (RemoteData.isSuccess failed.Rules) "Liste"
            Expect.isNone failed.StaleLoad "die Regeln sind neu geladen"
            Expect.isTrue (RemoteData.isFailure failed.Hits) "Grund statt alter Zahlen"
            let _, healed = loadWith ports failed
            Expect.equal healed.Hits (Success hits) "nachgeholt"
        }
        // Ohne den Vorrang zeigte das Formular „keine Gegenregel“, obwohl es welche gibt.
        test "Scheitert das Lesen des Vorrangs, gilt das ganze Laden als gescheitert" {
            let _, failed = loadWith { ports with GetPrecedences = fun () -> async { return failwith "weg" } } (fst (init ()))
            Expect.isTrue (RemoteData.isFailure failed.Rules) "kein halber Stand"
        }
        test "Beim Neuladen bleiben die Zahlen stehen, eine überholte Antwort zählt nicht" {
            let first = step RulesEntered (page [ shop ] [ summary shop 1 (day 1) [] ])
            Expect.isTrue (RemoteData.isSuccess first.Hits) "bleiben"
            let second = step LoadRules first
            Expect.equal (step (HitsLoaded (first.HitsRequest, Ok hits)) second).Hits second.Hits "überholt"
            Expect.equal (step (HitsLoaded (second.HitsRequest, Ok hits)) second).Hits (Success hits) "die neuere zählt"
            // Eine Änderung an der Liste überholt das Laden der Regeln, nicht das der Treffer.
            let deleting = steps [ RuleChosen shop.Id; DeleteRequested ] second
            Expect.equal (step (HitsLoaded (second.HitsRequest, Ok hits)) deleting).Hits (Success hits) "nach dem Löschen"
        }
        // GIVEN eine gelöschte Regel mit Vorrang WHEN die Liste neu lädt und Roman „Rückgängig“ wählt THEN gilt ihr Vorrang wieder:
        // der Server nennt ihn nicht, solange die Regel fehlt (ADR 0128 Punkt 5).
        test "Nach Löschen, Neuladen und Rückgängig steht der Vorrang der Regel wieder da" {
            let start = { page [ shop; market; garden ] [] with Precedences = [ pair ] }
            let reloading = steps [ RuleChosen market.Id; DeleteRequested; RuleDeleted (market, Ok ()); LoadRules ] start
            let back =
                steps [ RulesLoaded (reloading.LoadVersion, Ok ([ shop; garden ], [])); RestoreRequested; RuleRestored (market, Ok [ shop; garden; market ]) ] reloading
            Expect.equal (lineOf market (show back)).Notes [ "nach „Baumarkt“" ] "wieder da"
            // Ein anderer Vorrang, den der Server nicht mehr nennt, bleibt weg.
            let other = { Winner = shop.Id; Loser = garden.Id }
            let reloaded = step (RulesLoaded (reloading.LoadVersion, Ok ([ shop; garden ], []))) { reloading with Precedences = [ pair; other ] }
            Expect.equal reloaded.Precedences [ pair ] "nur der der gelöschten Regel"
        }
        test "Die Liste wartet auf die Kategorien, gescheitert zeigt sie die Regeln ohne Gruppe" {
            for categories, settled in [ NotAsked, false; Loading, false; Failure "weg", true; Success [], true ] do
                Expect.equal (categoriesSettled { page [ shop ] [] with Categories = categories }) settled $"%A{categories}"
        }
    ]
