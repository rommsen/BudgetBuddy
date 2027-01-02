module Tests.RuleCommandHandlerTests

// Regeln speichern, wiederherstellen und sortieren (categorization-msep5, categorization-n3sxw): Befehle gegen
// In-Memory-SQLite mit gefälschter Kategorien-Quelle, die ihre Aufrufe zählt. Seit budgeting-h5n8x kommen die Namen
// aus BBs Kategorienliste, ohne YNAB.
// Die In-Memory-DB ist geteilt: jeder Test sieht nur seine eigenen Regeln (eindeutige Ids
// und Namen) und schreibt keine kaputte Zeile, die `getAllRules` anderer Tests stören würde.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Thoth.Json.Net
open Shared.Domain
open Server.RulesEngine
open Server.Rules.CommandHandlers
open Components.Rules.Types
open Components.Rules.State

let private now = DateTime(2026, 10, 30, 12, 0, 0, DateTimeKind.Utc)

let private run (work: Async<'T>) : 'T = Async.RunSynchronously work

/// Eine gefälschte Kategorien-Quelle mit fester Antwort; der Zähler belegt, ob sie gefragt wurde.
let private portAnswering (answer: Result<RuleCategory list, string>) =
    let calls = ref 0
    let port = { LoadCategories = fun () -> async { calls.Value <- calls.Value + 1; return answer } }
    port, calls

let private category (id: YnabCategoryId) (name: string) : RuleCategory = { Id = id; Name = name }

let private savedRule (name: string) (priority: int) (payeeOverride: string option) : Rule =
    { Id = RuleId (Guid.NewGuid())
      Name = name
      Pattern = "REWE"
      PatternType = Contains
      TargetField = Combined
      CategoryId = YnabCategoryId (Guid.NewGuid())
      CategoryName = "Lebensmittel"
      PayeeOverride = payeeOverride
      Priority = priority
      Enabled = true
      CreatedAt = now
      UpdatedAt = now }

let private insert (rule: Rule) : Rule =
    Persistence.initializeDatabase ()
    Persistence.Rules.insertRule rule |> run
    rule

let private stored (rule: Rule) : Rule =
    Persistence.Rules.getRuleById rule.Id |> run |> Option.get

let private unchangedApart (id: RuleId) : RuleChange =
    { Id = id; Name = None; Pattern = None; PatternType = None; TargetField = None
      CategoryId = None; PayeeOverride = PayeeOverrideChange.Keep; Priority = None; Enabled = None }

let private newRule (name: string) (categoryId: YnabCategoryId) : NewRule =
    { Name = name; Pattern = "REWE"; PatternType = Contains; TargetField = Combined
      CategoryId = categoryId; PayeeOverride = None; Enabled = true }

let private rulesNamed (prefix: string) : Rule list =
    Persistence.Rules.getAllRules () |> run |> List.filter (fun rule -> rule.Name.StartsWith prefix)

let private uniquePrefix () = $"Test {Guid.NewGuid()}"

let private neverCalledPort () = portAnswering (Error "Die Liste darf nicht gefragt werden")

[<Tests>]
let payeeOverrideTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Regel ändern: PayeeOverride" [
        // categorization-n3sxw: das Feld Payee-Override fällt aus der Oberfläche. Wer einen trägt, behält ihn.
        testCase "eine Regel mit Payee-Override behält ihn, wenn sie im Panel geändert und gespeichert wird" <| fun () ->
            let rule = insert (savedRule (uniquePrefix ()) 1 (Some "REWE Markt"))
            let draft = { RuleDraft.fromRule rule with Name = rule.Name + " neu"; Pattern = "rewe markt"; Enabled = false }
            let port, _ = neverCalledPort ()

            let result = changeRule port now (buildRuleChange rule draft rule.CategoryId) |> run

            Expect.isOk result "gespeichert"
            Expect.equal (stored rule).PayeeOverride (Some "REWE Markt") "Override bleibt"
            Expect.equal (stored rule).Pattern "rewe markt" "Muster geändert"
            Expect.isFalse (stored rule).Enabled "ausgeschaltet"

        testCase "eine Änderung mit gesetztem Override ersetzt ihn, ein Entfernen löscht ihn" <| fun () ->
            let rule = insert (savedRule (uniquePrefix ()) 1 (Some "alt"))
            let port, _ = neverCalledPort ()

            changeRule port now { unchangedApart rule.Id with PayeeOverride = PayeeOverrideChange.Set "neu" } |> run |> ignore
            Expect.equal (stored rule).PayeeOverride (Some "neu") "neuer Override"
            changeRule port now { unchangedApart rule.Id with PayeeOverride = PayeeOverrideChange.Remove } |> run |> ignore
            Expect.isNone (stored rule).PayeeOverride "entfernt"
    ]

[<Tests>]
let categoryChangeTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Regel ändern: Kategorie" [
        // Bug: bei einem YNAB-Fehler stand die neue Kategorie-Id neben dem alten Namen.
        testCase "YNAB-Fehler beim Kategoriewechsel: Fehler, die Regel ist unverändert" <| fun () ->
            let rule = insert (savedRule (uniquePrefix ()) 1 None)
            let before = stored rule
            let port, _ = portAnswering (Error "Netzwerkfehler: weg")
            let change =
                { unchangedApart rule.Id with CategoryId = Some (YnabCategoryId (Guid.NewGuid())) }

            let result = changeRule port now change |> run

            Expect.equal result (Error (RulesError.CategoryLookupFailed "Netzwerkfehler: weg")) "Grund genannt"
            Expect.equal (stored rule) before "unverändert"

        testCase "die neue Kategorie fehlt in YNAB: Fehler, die Regel ist unverändert" <| fun () ->
            let rule = insert (savedRule (uniquePrefix ()) 1 None)
            let before = stored rule
            let port, _ = portAnswering (Ok [])
            let missing = Guid.NewGuid()
            let change = { unchangedApart rule.Id with CategoryId = Some (YnabCategoryId missing) }

            let result = changeRule port now change |> run

            Expect.equal result (Error (RulesError.CategoryNotFound missing)) "Kategorie genannt"
            Expect.equal (stored rule) before "unverändert"

        testCase "ein gelungener Kategoriewechsel speichert Id und neuen Namen" <| fun () ->
            let rule = insert (savedRule (uniquePrefix ()) 1 None)
            let target = YnabCategoryId (Guid.NewGuid())
            let port, _ = portAnswering (Ok [ category target "Drogerie" ])

            changeRule port now { unchangedApart rule.Id with CategoryId = Some target } |> run |> ignore

            Expect.equal (stored rule).CategoryId target "neue Id"
            Expect.equal (stored rule).CategoryName "Drogerie" "neuer Name"

        // Der Dialog schickt die Kategorie immer mit, auch unverändert.
        testCase "YNAB nicht erreichbar, nur der Name ändert sich: gespeichert, YNAB nicht gefragt" <| fun () ->
            let rule = insert (savedRule (uniquePrefix ()) 1 None)
            let renamed = rule.Name + " neu"
            let draft = { RuleDraft.fromRule rule with Name = renamed }
            let port, calls = neverCalledPort ()

            let result = changeRule port now (buildRuleChange rule draft rule.CategoryId) |> run

            Expect.isOk result "gespeichert"
            Expect.equal (stored rule).Name renamed "neuer Name"
            Expect.equal (stored rule).CategoryName rule.CategoryName "Kategoriename bleibt"
            Expect.equal calls.Value 0 "YNAB nicht gefragt"

        testCase "ungültige Eingaben kommen als ValidationFailed" <| fun () ->
            let rule = insert (savedRule (uniquePrefix ()) 1 None)
            let port, _ = neverCalledPort ()

            let result = changeRule port now { unchangedApart rule.Id with Name = Some "" } |> run

            Expect.equal result (Error (RulesError.ValidationFailed [ "Regelname ist erforderlich" ])) "kein InvalidPattern"
    ]

[<Tests>]
let createTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Regel anlegen" [
        // Bug: alle drei Fälle speicherten den Platzhalter "Unknown".
        testCase "eine in YNAB unbekannte Kategorie: Fehler, keine Zeile" <| fun () ->
            Persistence.initializeDatabase ()
            let name = uniquePrefix ()
            let missing = Guid.NewGuid()
            let port, _ = portAnswering (Ok [])

            let result = createRule port now (newRule name (YnabCategoryId missing)) |> run

            Expect.equal result (Error (RulesError.CategoryNotFound missing)) "Kategorie genannt"
            Expect.isEmpty (rulesNamed name) "keine Zeile"

        testCase "YNAB-Fehler: Fehler mit Grund, keine Zeile" <| fun () ->
            Persistence.initializeDatabase ()
            let name = uniquePrefix ()
            let port, _ = portAnswering (Error "Rate-Limit")

            let result = createRule port now (newRule name (YnabCategoryId (Guid.NewGuid()))) |> run

            Expect.equal result (Error (RulesError.CategoryLookupFailed "Rate-Limit")) "Grund genannt"
            Expect.isEmpty (rulesNamed name) "keine Zeile"

        testCase "ist die Kategorienliste nicht lesbar, kommt ihr Satz als Grund, keine Zeile" <| fun () ->
            Persistence.initializeDatabase ()
            let name = uniquePrefix ()
            let source =
                categoryListSource (fun () -> async { return Error Server.Budgeting.CategoryList.CategoryListUnreadableText })

            let result = createRule source now (newRule name (YnabCategoryId (Guid.NewGuid()))) |> run

            Expect.equal
                result
                (Error (RulesError.CategoryLookupFailed "Kategorienliste nicht lesbar."))
                "Grund genannt"
            Expect.isEmpty (rulesNamed name) "keine Zeile"

        // Bug categorization-m47g8: seit categorization-msep5 vergab der Server `MAX(priority) + 1`, jede neue Regel
        // stand vorn und stach alle älteren aus. Entschieden (Roman, 2026-11-14): eine neue Regel steht am Ende.
        testCase "eine neue Regel bekommt eine kleinere Priorität als jede vorhandene und steht am Ende" <| fun () ->
            Persistence.initializeDatabase ()
            let prefix = uniquePrefix ()
            for priority in [ 3; 2; 1 ] do
                insert (savedRule $"{prefix} {priority}" priority None) |> ignore
            let before = Persistence.Rules.getAllRules () |> run
            let lowest = before |> List.fold (fun bottom rule -> min bottom rule.Priority) Int32.MaxValue
            let target = YnabCategoryId (Guid.NewGuid())
            let port, _ = portAnswering (Ok [ category target "Drogerie" ])

            let created =
                createRule port now (newRule (uniquePrefix ()) target) |> run
                |> Result.defaultWith (fun error -> failtest $"Anlegen scheiterte: {error}")

            Expect.isLessThan created.Priority lowest "kleiner als jede vorhandene"
            Expect.equal (stored created).Priority created.Priority "so gespeichert"
            Expect.equal created.CategoryName "Drogerie" "Name aus YNAB"
            // Hinter jeder Regel, die es vorher gab. `List.last` wäre nicht stabil: parallele Tests in der
            // geteilten DB legen Regeln an oder vergeben die Prioritäten neu (`restoreRule`).
            let order = Persistence.Rules.getAllRules () |> run |> List.map (fun rule -> rule.Id)
            let mine = order |> List.findIndex ((=) created.Id)
            for rule in before do
                // Eine Regel, die ein paralleler Test inzwischen gelöscht hat, fehlt und zählt nicht.
                order |> List.tryFindIndex ((=) rule.Id)
                |> Option.iter (fun other -> Expect.isGreaterThan mine other "steht hinter jeder älteren Regel")

        // categorization-m47g8: die Engine prüft von oben nach unten, eine neue Regel kommt nach allen älteren dran.
        testCase "passt eine ältere Regel auf denselben Payee, gewinnt sie gegen die neue" <| fun () ->
            Persistence.initializeDatabase ()
            let payee = $"Laden {Guid.NewGuid():N}"
            let older = insert { savedRule (uniquePrefix ()) 1 None with Pattern = payee }
            let target = YnabCategoryId (Guid.NewGuid())
            let port, _ = portAnswering (Ok [ category target "Drogerie" ])

            let created =
                createRule port now { newRule (uniquePrefix ()) target with Pattern = payee } |> run
                |> Result.defaultWith (fun error -> failtest $"Anlegen scheiterte: {error}")

            let rules = Persistence.Rules.getAllRules () |> run
            Expect.equal (ruleCategoryFor rules payee "") (Some older.CategoryId) "ruleCategoryFor: die ältere"
            let compiled = rules |> compileRules |> Result.defaultWith (fun _ -> failtest "Regeln übersetzen")
            let transaction =
                { Id = TransactionId "neu"; BookingDate = now; Amount = { Amount = -1m; Currency = "EUR" }
                  Payee = Some payee; Memo = ""; Reference = "neu"; RawData = "" }
            Expect.equal (classify compiled transaction |> Option.map (fun (rule, _) -> rule.Id)) (Some older.Id) "Import: die ältere"
            Expect.notEqual created.CategoryId older.CategoryId "verschiedene Kategorien"

        // Die erste Regel überhaupt bekommt eine ganze Zahl, ohne vorhandene Regel kein Fehler.
        testCase "ohne vorhandene Regel ist die Priorität 0, sonst eins unter der niedrigsten" <| fun () ->
            Expect.equal (Persistence.Rules.priorityBelow None) 0 "leere Tabelle"
            Expect.equal (Persistence.Rules.priorityBelow (Some 1)) 0 "unter 1"
            Expect.equal (Persistence.Rules.priorityBelow (Some -4)) -5 "auch negativ"

        // categorization-n3sxw: der Schalter „Regel aktiv“ gibt es auch beim Anlegen.
        testCase "eine neu angelegte Regel mit ausgeschaltetem Schalter ist inaktiv" <| fun () ->
            Persistence.initializeDatabase ()
            let target = YnabCategoryId (Guid.NewGuid())
            let port, _ = portAnswering (Ok [ category target "Drogerie" ])

            let created =
                createRule port now { newRule (uniquePrefix ()) target with Enabled = false } |> run
                |> Result.defaultWith (fun error -> failtest $"Anlegen scheiterte: {error}")

            Expect.isFalse created.Enabled "Antwort"
            Expect.isFalse (stored created).Enabled "gespeichert"

        testCase "ein leerer Payee-Override wird abgelehnt" <| fun () ->
            let port, calls = neverCalledPort ()
            let request =
                { newRule (uniquePrefix ()) (YnabCategoryId (Guid.NewGuid())) with PayeeOverride = Some "  " }

            let result = createRule port now request |> run

            Expect.equal result (Error (RulesError.ValidationFailed [ "Payee-Override darf nicht leer sein" ])) "Fehler"
            Expect.equal calls.Value 0 "YNAB nicht gefragt"

        testCase "ein nicht übersetzbares Muster wird vor YNAB abgelehnt" <| fun () ->
            let port, calls = neverCalledPort ()
            let request =
                { newRule (uniquePrefix ()) (YnabCategoryId (Guid.NewGuid())) with
                    Pattern = "("
                    PatternType = Regex }

            match createRule port now request |> run with
            | Error (RulesError.InvalidPattern ("(", _)) -> ()
            | other -> failtest $"Erwartet InvalidPattern, war {other}"
            Expect.equal calls.Value 0 "YNAB nicht gefragt"
    ]

[<Tests>]
let tieBreakTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Gleiche Priorität" [
        let classifyFirst (rules: Rule list) (payee: string) =
            let compiled =
                rules |> compileRules |> Result.defaultWith (fun _ -> failtest "Regeln übersetzen")
            let transaction =
                { Id = TransactionId "tie"; BookingDate = now; Amount = { Amount = -1m; Currency = "EUR" }
                  Payee = Some payee; Memo = ""; Reference = "tie"; RawData = "" }
            classify compiled transaction |> Option.map fst

        // Bug: die Reihenfolge bei gleicher Priorität war offen. Beide Id-Reihenfolgen, damit
        // nicht zufällig die Id entscheidet.
        for label, firstId, secondId in
            [ "kleinere Id zuerst", Guid("00000000-0000-0000-0000-000000000001"), Guid("ffffffff-ffff-ffff-ffff-ffffffffffff")
              "größere Id zuerst", Guid("ffffffff-ffff-ffff-ffff-fffffffffffe"), Guid("00000000-0000-0000-0000-000000000002") ] do
            testCase $"die zuerst gespeicherte Regel steht vorn und gewinnt ({label})" <| fun () ->
                let prefix = uniquePrefix ()
                let unique = Guid.NewGuid()
                let withUniqueId (id: Guid) =
                    // Eindeutig je Lauf: die festen Anfangs- und Endstücke legen die Sortierung fest.
                    let bytes = id.ToByteArray()
                    let suffix = unique.ToByteArray()
                    Array.blit suffix 8 bytes 8 4
                    Guid(bytes)
                let first = insert { savedRule $"{prefix} A" 5 None with Id = RuleId (withUniqueId firstId) }
                let second = insert { savedRule $"{prefix} B" 5 None with Id = RuleId (withUniqueId secondId) }

                let rules = rulesNamed prefix

                Expect.equal (rules |> List.map (fun rule -> rule.Id)) [ first.Id; second.Id ] "Speicherreihenfolge"
                let winner = classifyFirst rules "REWE" |> Option.map (fun rule -> rule.Id)
                Expect.equal winner (Some first.Id) "die erste gewinnt"
    ]

[<Tests>]
let restoreTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Gelöschte Regel wiederherstellen" [
        /// Drei Regeln ganz oben (höchste Prioritäten): die Stelle 1 ist dann die mittlere von ihnen.
        let topThree (prefix: string) =
            let highest =
                Persistence.Rules.getAllRules () |> run
                |> List.fold (fun top rule -> max top rule.Priority) 0
            [ insert (savedRule $"{prefix} A" (highest + 3) None)
              insert { savedRule $"{prefix} B" (highest + 2) (Some "Ein Payee") with
                         Enabled = false; PatternType = Exact; TargetField = Memo }
              insert (savedRule $"{prefix} C" (highest + 1) None) ]

        // categorization-n3sxw: „Rückgängig“ nach dem Löschen bringt die Regel mit allen Feldern an ihre Stelle.
        testCase "die gelöschte Regel an Stelle 1 steht danach wieder dort, mit Payee-Override und inaktiv" <| fun () ->
            Persistence.initializeDatabase ()
            let prefix = uniquePrefix ()
            let rules = topThree prefix
            let deleted = rules[1]
            let position =
                Persistence.Rules.getAllRules () |> run |> List.findIndex (fun rule -> rule.Id = deleted.Id)
            Persistence.Rules.deleteRule deleted.Id |> run

            let result = restoreRule { Rule = deleted; Position = position } |> run

            match result with
            | Ok all ->
                Expect.equal (all |> List.findIndex (fun rule -> rule.Id = deleted.Id)) position "Stelle in der Antwort"
            | Error error -> failtest $"Wiederherstellen scheiterte: {error}"
            Expect.equal (rulesNamed prefix |> List.map (fun rule -> rule.Name)) [ $"{prefix} A"; $"{prefix} B"; $"{prefix} C" ] "Reihenfolge"
            let back = stored deleted
            Expect.equal back.PayeeOverride (Some "Ein Payee") "Override"
            Expect.isFalse back.Enabled "inaktiv"
            Expect.equal (back.PatternType, back.TargetField, back.CategoryId, back.CategoryName)
                         (Exact, Memo, deleted.CategoryId, deleted.CategoryName) "übrige Felder"

        testCase "die Antwort ist die ganze Liste in Prüfreihenfolge" <| fun () ->
            Persistence.initializeDatabase ()
            let prefix = uniquePrefix ()
            let rules = topThree prefix
            Persistence.Rules.deleteRule rules[2].Id |> run

            let result = restoreRule { Rule = rules[2]; Position = 2 } |> run

            match result with
            | Ok all -> Expect.equal all (Persistence.Rules.getAllRules () |> run) "wie gespeichert"
            | Error error -> failtest $"Wiederherstellen scheiterte: {error}"

        testCase "eine Stelle hinter dem Ende hängt die Regel unten an" <| fun () ->
            Persistence.initializeDatabase ()
            let prefix = uniquePrefix ()
            let rules = topThree prefix
            Persistence.Rules.deleteRule rules[0].Id |> run

            match restoreRule { Rule = rules[0]; Position = Int32.MaxValue } |> run with
            | Ok all -> Expect.equal (List.last all).Id rules[0].Id "ganz unten"
            | Error error -> failtest $"Wiederherstellen scheiterte: {error}"

        testCase "eine ungültige Regel wird abgelehnt, keine Zeile" <| fun () ->
            let prefix = uniquePrefix ()
            let broken = { savedRule $"{prefix} kaputt" 1 None with Pattern = "("; PatternType = Regex }

            match restoreRule { Rule = broken; Position = 0 } |> run with
            | Error (RulesError.InvalidPattern ("(", _)) -> ()
            | other -> failtest $"Erwartet InvalidPattern, war {other}"
            Expect.isEmpty (rulesNamed prefix) "keine neue Zeile"

        testCase "eine negative Stelle und ein leerer Name kommen gesammelt als ValidationFailed" <| fun () ->
            let broken = { savedRule "" 1 None with Pattern = "REWE" }

            let result = restoreRule { Rule = broken; Position = -1 } |> run

            Expect.equal result (Error (RulesError.ValidationFailed [ "Regelname ist erforderlich"; "Die Stelle darf nicht negativ sein" ])) "Meldung"

        // Kein Zwischenstand: eine Regel, die es noch gibt, wird nicht doppelt angelegt und die Reihenfolge bleibt.
        testCase "eine Regel, die es noch gibt, wird nicht doppelt angelegt" <| fun () ->
            Persistence.initializeDatabase ()
            let prefix = uniquePrefix ()
            let rules = topThree prefix
            let before = Persistence.Rules.getAllRules () |> run

            match restoreRule { Rule = rules[2]; Position = 0 } |> run with
            | Error (RulesError.DatabaseError ("restore_rule", _)) -> ()
            | other -> failtest $"Erwartet DatabaseError, war {other}"
            Expect.equal (Persistence.Rules.getAllRules () |> run |> List.map (fun rule -> rule.Id, rule.Priority))
                         (before |> List.map (fun rule -> rule.Id, rule.Priority)) "unverändert"
    ]

[<Tests>]
let converterTests =
    let row (patternType: string) (targetField: string) : Persistence.Rules.RuleRow =
        { id = Guid.NewGuid().ToString()
          name = "Regel"
          pattern = "x"
          pattern_type = patternType
          target_field = targetField
          category_id = Guid.NewGuid().ToString()
          category_name = "Kategorie"
          payee_override = None
          priority = 1
          enabled = 1
          created_at = now.ToString "O"
          updated_at = now.ToString "O" }

    let failsNaming (value: string) (work: unit -> Rule) =
        let thrown = Expect.throwsC (work >> ignore) id
        Expect.stringContains thrown.Message value "Meldung nennt den Wert"

    testList "Regel aus der Datenbank lesen" [
        // Bug: unbekannte Werte wurden still zu Regex bzw. Combined, Buchungen falsch kategorisiert.
        testCase "ein unbekannter pattern_type lässt das Lesen scheitern" <| fun () ->
            failsNaming "Fuzzy" (fun () -> Persistence.Rules.rowToRule (row "Fuzzy" "Payee"))

        testCase "ein unbekanntes target_field lässt das Lesen scheitern" <| fun () ->
            failsNaming "Betrag" (fun () -> Persistence.Rules.rowToRule (row "Regex" "Betrag"))

        testCase "die bekannten Werte laufen durch" <| fun () ->
            for name, patternType in [ "Regex", Regex; "Contains", Contains; "Exact", Exact ] do
                Expect.equal (Persistence.Rules.rowToRule (row name "Payee")).PatternType patternType name
            for name, targetField in [ "Payee", Payee; "Memo", Memo; "Combined", Combined ] do
                Expect.equal (Persistence.Rules.rowToRule (row "Regex" name)).TargetField targetField name
    ]

[<Tests>]
let testRuleTests =
    testList "Regel testen" [
        // Bug: ein ungültiger Regex kam als "kein Treffer" zurück.
        testCase "ein ungültiger Regex ist InvalidPattern" <| fun () ->
            match Server.Api.rulesApi.testRule ("(", Regex, Payee, "(irgendwas") |> run with
            | Error (RulesError.InvalidPattern ("(", _)) -> ()
            | other -> failtest $"Erwartet InvalidPattern, war {other}"

        testCase "Treffer" <| fun () ->
            Expect.equal
                (Server.Api.rulesApi.testRule ("rewe", Contains, Payee, "REWE Markt") |> run)
                (Ok true)
                "trifft"

        testCase "kein Treffer" <| fun () ->
            Expect.equal
                (Server.Api.rulesApi.testRule ("edeka", Contains, Payee, "REWE Markt") |> run)
                (Ok false)
                "trifft nicht"

        // Bug (categorization-sr0zs): `testRule` las den Text roh und meldete für ein aus BB kopiertes Memo „passt nicht“.
        testCase "der Text wird bereinigt wie beim Abruf: ein Leerzeichen, ohne den Zusatz , Ref: …" <| fun () ->
            for text in [ "Beispiel   4711"; "Beispiel 4711, Ref: ERF-1/1" ] do
                Expect.equal (Server.Api.rulesApi.testRule ("Beispiel 4711", Exact, Memo, text) |> run) (Ok true) text
    ]

// categorization-enp54: das Urteil „Greift auf diese Buchung“ im Formular aus einer Buchung. Payee und Memo gehen
// getrennt hinein und werden wie beim Import gelesen; `testRule` setzt beide auf denselben Text und wäre hier falsch.
[<Tests>]
let testRuleOnEntryTests =
    let onEntry (pattern, patternType, field) =
        Server.Api.rulesApi.testRuleOnEntry (pattern, patternType, field, "REWE Markt", "Kartenzahlung Wochenmarkt") |> run
    testList "Regel an einer Buchung testen" [
        testCase "ein Muster nur im Memo greift bei Payee nicht, bei Memo und bei Payee & Memo schon" <| fun () ->
            Expect.equal (onEntry ("wochenmarkt", Contains, Payee)) (Ok false) "Payee"
            Expect.equal (onEntry ("wochenmarkt", Contains, Memo)) (Ok true) "Memo"
            Expect.equal (onEntry ("wochenmarkt", Contains, Combined)) (Ok true) "Payee & Memo"

        testCase "Exakt über den ganzen Payee greift bei Payee, bei Payee & Memo nicht" <| fun () ->
            Expect.equal (onEntry ("rewe markt", Exact, Payee)) (Ok true) "Payee"
            Expect.equal (onEntry ("REWE Markt", Exact, Combined)) (Ok false) "Payee & Memo ist der längere Text"
            Expect.equal (onEntry ("REWE Markt Kartenzahlung Wochenmarkt", Exact, Combined)) (Ok true) "beide, ein Leerzeichen"

        testCase "ein ungültiger Regex ist InvalidPattern, kein greift nicht" <| fun () ->
            match onEntry ("(", Regex, Payee) with
            | Error (RulesError.InvalidPattern ("(", _)) -> ()
            | other -> failtest $"Erwartet InvalidPattern, war {other}"

        testCase "ein Memo null gilt als leer" <| fun () ->
            Expect.equal
                (Server.Api.rulesApi.testRuleOnEntry ("x", Contains, Memo, "REWE", null) |> run)
                (Ok false)
                "kein Absturz"

        // Keine eigene Textauswahl: das Urteil ist das von `classify` mit genau dieser einen Regel.
        testCase "das Urteil ist das der Engine beim Import" <| fun () ->
            let payee, memo = "REWE Markt", "Kartenzahlung Wochenmarkt"
            let probe : BankTransaction =
                { Id = TransactionId "probe"; BookingDate = DateTime(2026, 12, 1); Amount = { Amount = -12m; Currency = "EUR" }
                  Payee = Some payee; Memo = memo; Reference = "probe"; RawData = "" }
            for pattern in [ "rewe"; "markt"; "rewe markt"; "markt kartenzahlung"; "REWE Markt Kartenzahlung Wochenmarkt"; "^REWE"; "Wochenmarkt$" ] do
                for patternType in [ Contains; Exact; Regex ] do
                    for field in [ Payee; Memo; Combined ] do
                        let rule =
                            { Id = RuleId (Guid.NewGuid()); Name = "Probe"; Pattern = pattern; PatternType = patternType
                              TargetField = field; CategoryId = YnabCategoryId (Guid.NewGuid()); CategoryName = "K"
                              PayeeOverride = None; Priority = 1; Enabled = true; CreatedAt = DateTime.UtcNow; UpdatedAt = DateTime.UtcNow }
                        let engine =
                            match compileRule rule with
                            | Ok compiled -> (classify [ compiled ] probe).IsSome
                            | Error reason -> failtest reason
                        Expect.equal
                            (Server.Api.rulesApi.testRuleOnEntry (pattern, patternType, field, payee, memo) |> run)
                            (Ok engine)
                            $"{pattern} / %A{patternType} / %A{field}"
    ]

[<Tests>]
let ruleCategoryForEndpointTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Endpoint ruleCategoryFor" [
        // ledger-hg5m5: der Endpoint liest die gespeicherten Regeln und gibt Payee und Memo in
        // dieser Reihenfolge an `RulesEngine.ruleCategoryFor` weiter. Gespeichert wird über die
        // Persistenz: `rulesApi.createRule` fragt YNAB nach dem Kategorienamen.
        testCase "eine gespeicherte Regel auf den Payee gibt ihre Kategorie" <| fun () ->
            Persistence.initializeDatabase ()
            let highest =
                Persistence.Rules.getAllRules () |> run
                |> List.fold (fun top rule -> max top rule.Priority) 0
            let marker = $"hg5m5-{Guid.NewGuid():N}"
            let target = YnabCategoryId (Guid.NewGuid())
            insert
                { savedRule (uniquePrefix ()) (highest + 1) None with
                    Pattern = marker
                    TargetField = Payee
                    CategoryId = target }
            |> ignore

            Expect.equal
                (Server.Api.rulesApi.ruleCategoryFor ($"Kiosk {marker}", "") |> run)
                (Some target)
                "Kategorie der gespeicherten Regel"
    ]

[<Tests>]
let errorMessageTests =
    testList "Meldungen zu RulesError" [
        let id = Guid("11111111-2222-3333-4444-555555555555")
        for error, expected in
            [ RulesError.RuleNotFound id, $"Regel nicht gefunden: {id}"
              RulesError.InvalidPattern ("(", "Klammer fehlt"), "Ungültiges Muster '(': Klammer fehlt"
              RulesError.CategoryNotFound id, $"Kategorie nicht gefunden: {id}"
              RulesError.CategoryLookupFailed "Rate-Limit", "Kategorie konnte nicht nachgeschlagen werden: Rate-Limit"
              RulesError.ValidationFailed [ "a"; "b" ], "a; b"
              RulesError.DatabaseError ("create_rule", "Die Datenbank ist voll."), "Die Datenbank ist voll." ] do
            testCase expected <| fun () -> Expect.equal (rulesErrorToString error) expected "Meldung"
    ]

/// Führt `work` aus, während die Datenbank jede Änderung `event` an Regeln mit diesem Namensanfang abbricht. Andere
/// Regeln und Tests merken davon nichts.
let private whileBroken (event: string) (row: string) (prefix: string) (secret: string) (work: unit -> 'a) : 'a =
    let execute (sql: string) = Dapper.SqlMapper.Execute(Persistence.getConnection (), sql) |> ignore
    execute $"CREATE TRIGGER rules_broken BEFORE {event} ON rules WHEN {row}.name LIKE '{prefix}%%' BEGIN SELECT RAISE(ABORT, '{secret}'); END"
    try work () finally execute "DROP TRIGGER rules_broken"

[<Tests>]
let databaseFailureTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Scheitert die Datenbank, bekommt der Client nur einen festen Satz" [
        // infrastructure-wk8wp. Bug: Der Text der SQLite-Ausnahme ging an den Client, im Server-Log stand nichts.
        let secret = "geheimer Text der Datenbank"
        let api = Server.Api.rulesApi
        let answerOf (result: RulesResult<'T>) = result |> Result.map ignore
        for operation, event, row, call in
            [ "create_rule", "INSERT", "NEW", (fun (rule: Rule) ->
                  let source, _ = portAnswering (Ok [ category rule.CategoryId "Lebensmittel" ])
                  createRule source now (newRule rule.Name rule.CategoryId) |> run |> answerOf)
              "update_rule", "UPDATE", "OLD", (fun rule ->
                  let source, _ = neverCalledPort ()
                  changeRule source now { unchangedApart rule.Id with Enabled = Some false } |> run |> answerOf)
              "restore_rule", "INSERT", "NEW", (fun rule ->
                  restoreRule { Rule = { rule with Id = RuleId (Guid.NewGuid()) }; Position = 0 } |> run |> answerOf)
              "delete_rule", "DELETE", "OLD", (fun rule -> api.deleteRule rule.Id |> run |> answerOf)
              "reorder_rules", "UPDATE", "OLD", (fun rule -> api.reorderRules [ rule.Id ] |> run |> answerOf) ] do
            testCase $"{operation}: fester Satz an den Client, die Ausnahme mit Stack im Server-Log" <| fun () ->
                let prefix = uniquePrefix ()
                let rule = insert (savedRule prefix 1 None)
                let before = rulesNamed prefix

                let answer, log = Tests.ServerLog.capture (fun () -> whileBroken event row prefix secret (fun () -> call rule))

                Expect.equal answer (Error (RulesError.DatabaseError (operation, "BB konnte die Regeln nicht speichern. Der Grund steht im Server-Log."))) "nur der feste Satz"
                Expect.stringContains log $"[Regeln] {operation} fehlgeschlagen" "Vorgang im Log"
                Expect.stringContains log secret "Text der Ausnahme im Log"
                Expect.stringContains log "ThrowExceptionForRC" "mit dem Stack bis zu SQLite"
                Expect.equal (rulesNamed prefix) before "die Regel steht unverändert da"
    ]

[<Tests>]
let categoryListTests =
    // Geteilt: die In-Memory-DB (Regeln, BBs Kategorienliste, BBs Zustand der Kategorien). Die DB-Listen laufen
    // nacheinander in dieser Gruppe, parallel zum Rest (`TestGroups.InMemoryDb`). Jeder Fall schreibt seine Zeilen der
    // Liste mit eigenen Ids direkt vor dem Aufruf: ein Spiegel-Lauf eines anderen Tests markiert fremde Zeilen als
    // in YNAB gelöscht.
    testSequencedGroup TestGroups.InMemoryDb <| testList "Regeln: Kategorie aus BBs Kategorienliste (budgeting-h5n8x)" [
        // Belegt zugleich den Anschluss in `Api.rulesApi` (`liveRuleCategories` auf der Datenbank der Anwendung): ohne Token
        // in den Einstellungen und ohne YNAB.
        testCase "ohne Token gelingen Anlegen und Ändern mit einer Kategorie der Liste, auch ausgeblendet oder deaktiviert; fremde, gelöschte und Uncategorized werden abgelehnt" <| fun () ->
            Persistence.initializeDatabase ()
            Budgeting.Persistence.initializeBudgetingSchema ()
            Expect.isNone (Persistence.Settings.getSetting "ynab_token" |> run) "kein Token in der Test-Datenbank"
            let groupId = Guid.NewGuid()
            let normal, hidden, deactivated, deleted, uncategorized, changed =
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            let listed (position: int) (id: Guid) (name: string) : Server.Budgeting.CategoryList.ListedCategory =
                { Id = YnabCategoryId id
                  GroupId = Some groupId
                  Name = name
                  Kind = Server.Budgeting.CategoryList.Normal
                  Position = position
                  HiddenInYnab = false
                  DeletedInYnab = false }
            do
                use conn = Persistence.getConnection ()
                Server.Budgeting.CategoryList.upsertOn
                    conn
                    ([ { Id = groupId; Name = "Gruppe erfunden"; Position = 0; HiddenInYnab = false; DeletedInYnab = false } ],
                     [ listed 0 normal "Lebensmittel erfunden"
                       { listed 1 hidden "Ausgeblendet erfunden" with HiddenInYnab = true }
                       listed 2 deactivated "Deaktiviert erfunden"
                       { listed 3 deleted "Gelöscht erfunden" with DeletedInYnab = true }
                       { listed 4 uncategorized "Uncategorized" with Kind = Server.Budgeting.CategoryList.Uncategorized }
                       listed 5 changed "Drogerie erfunden" ])
                Budgeting.Persistence.setCategoryActiveOn conn deactivated false now
            let create (categoryId: Guid) =
                Server.Api.rulesApi.createRule (newRule (uniquePrefix ()) (YnabCategoryId categoryId)) |> run

            for categoryId, name in [ normal, "Lebensmittel erfunden"; hidden, "Ausgeblendet erfunden"; deactivated, "Deaktiviert erfunden" ] do
                match create categoryId with
                | Ok rule -> Expect.equal rule.CategoryName name $"angelegt mit dem Namen aus der Liste: {name}"
                | Error error -> failtest $"{name}: {error}"
            for categoryId in [ Guid.NewGuid(); deleted; uncategorized ] do
                Expect.equal (create categoryId) (Error (RulesError.CategoryNotFound categoryId)) "abgelehnt wie heute"

            let rule = insert (savedRule (uniquePrefix ()) 1 None)
            let changedRule =
                Server.Api.rulesApi.updateRule { unchangedApart rule.Id with CategoryId = Some (YnabCategoryId changed) } |> run
            Expect.equal (changedRule |> Result.map (fun r -> r.CategoryName)) (Ok "Drogerie erfunden") "geändert mit dem Namen aus der Liste"
            Expect.equal
                (Server.Api.rulesApi.updateRule { unchangedApart rule.Id with CategoryId = Some (YnabCategoryId deleted) } |> run)
                (Error (RulesError.CategoryNotFound deleted))
                "Ändern auf eine gelöschte abgelehnt"
    ]
