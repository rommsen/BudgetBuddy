module Tests.RulesListTests

// categorization-n3sxw: der Tab „Regeln“ im Kassenbuch. Liste, Formular, Muster-Test, Löschen mit Rückgängig und die
// Tastenlogik laufen über das echte `update` bzw. reine Funktionen; die Aufrufe liegen hinter Lambdas und werden hier
// nicht ausgeführt.

open System
open Expecto
open Shared.Domain
open Types
open Components.Rules.Types
open Components.Rules.State
open Components.Rules.View

let private time = DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)

let private rule (n: int) (enabled: bool) : Rule =
    { Id = RuleId (Guid($"00000000-0000-0000-0000-{n:D12}"))
      Name = $"Regel {n}"
      Pattern = $"muster{n}"
      PatternType = Contains
      TargetField = Payee
      CategoryId = YnabCategoryId (Guid($"10000000-0000-0000-0000-{n:D12}"))
      CategoryName = $"Kategorie {n}"
      PayeeOverride = (if n = 3 then Some "Ein Payee" else None)
      Priority = 10 - n
      Enabled = enabled
      CreatedAt = time
      UpdatedAt = time }

let private r1, r2, r3 = rule 1 true, rule 2 true, rule 3 false
let private shown = { fst (init ()) with Rules = Success [ r1; r2; r3 ]; LoadVersion = 1 }

let private step (msg: Msg) (model: Model) : Model = let m, _, _ = update msg model in m
let private stepExt (msg: Msg) (model: Model) : ExternalMsg = let _, _, e = update msg model in e
let private steps (msgs: Msg list) (model: Model) = msgs |> List.fold (fun m msg -> step msg m) model
let private ids (model: Model) =
    match model.Rules with
    | Success rules -> rules |> List.map (fun r -> r.Id)
    | other -> failtest $"keine Liste: %A{other}"
let private panelOf (model: Model) = model.Panel |> Option.defaultWith (fun () -> failtest "kein Panel")
/// Die Nummer der laufenden Anfrage zum Speichern im offenen Formular.
let private requestOf (model: Model) =
    match (panelOf model).Save with
    | Saving request -> request
    | other -> failtest $"kein Speichern läuft: %A{other}"

[<Tests>]
let textTests =
    testList "Regeln: Texte" [
        test "Untertitel nennt Zahl und aktive" {
            Expect.equal (summaryText [ r1; r2; r3 ]) "3 Regeln, 2 aktiv" "drei"
            Expect.equal (summaryText [ r1 ]) "1 Regel, 1 aktiv" "eine"
            Expect.equal (summaryText []) "" "keine"
        }
        test "Art am PC und Bedingung am Handy" {
            Expect.equal (kindText r1) "Enthält · Payee" "PC"
            Expect.equal (conditionText { r1 with Pattern = "rewe" }) "Enthält „rewe“ in Payee" "Handy"
            Expect.equal (conditionText { r1 with PatternType = PatternType.Regex; TargetField = Combined; Pattern = "a.*b" })
                         "Regex „a.*b“ in Payee & Memo" "Regex"
            Expect.equal (kindText { r1 with PatternType = Exact; TargetField = Memo }) "Exakt · Memo" "Exakt"
        }
        test "Ein leerer Name wird beim Speichern zum Muster" {
            let draft = { RuleDraft.empty with Name = "  "; Pattern = "rewe" }
            Expect.equal (buildNewRule draft r1.CategoryId).Name "rewe" "Anlegen"
            Expect.equal (buildRuleChange r1 draft r1.CategoryId).Name (Some "rewe") "Ändern"
            Expect.equal (buildNewRule { draft with Name = "Rewe" } r1.CategoryId).Name "Rewe" "gesetzter Name bleibt"
        }
        test "Der Schalter Regel aktiv geht beim Anlegen mit, vorbelegt an" {
            Expect.isTrue RuleDraft.empty.Enabled "an"
            Expect.isFalse (buildNewRule { RuleDraft.empty with Pattern = "x"; Enabled = false } r1.CategoryId).Enabled "aus"
        }
        test "Ohne Muster oder Kategorie nennt der Knopf, was fehlt" {
            Expect.equal (Client.DesignSystem.Form.getMissingFields (requiredFieldPairs RuleDraft.empty)) [ "Muster"; "Kategorie" ] "beides"
            let complete = { RuleDraft.empty with Pattern = "x"; CategoryId = Some r1.CategoryId }
            Expect.isEmpty (Client.DesignSystem.Form.getMissingFields (requiredFieldPairs complete)) "nichts"
        }
        test "Die Zeile unter Muster testen: Hinweis, Passt, Passt nicht, Grund, Netzfehler" {
            let request = { Pattern = "x"; PatternType = Contains; TargetField = Payee; Input = "y" }
            Expect.equal (testLine NothingToTest) (HintLine "Text eingeben, um das Muster zu prüfen.") "ohne Eingabe"
            Expect.equal (testLine (Tested (request, Matches))) (MatchLine "Passt") "passt"
            Expect.equal (testLine (Tested (request, NoMatch))) (NoMatchLine "Passt nicht") "passt nicht"
            Expect.equal (testLine (Tested (request, PatternFaulty "Ungültiges Muster"))) (FaultLine "Ungültiges Muster") "Grund"
            Expect.equal (testLine (Tested (request, Unreachable))) (FaultLine ruleTestLostText) "Netzfehler"
            Expect.equal (testLine (Tested (request, TestFailed "Datenbank weg"))) (FaultLine "Muster konnte nicht geprüft werden: Datenbank weg") "Serverfehler"
        }
    ]

[<Tests>]
let listTests =
    testList "Regeln: Liste" [
        test "Laden zeigt ohne Liste den Ladezustand, ein Fehler die Ursache, eine geladene Liste bleibt beim Neuladen" {
            let loading = step LoadRules (fst (init ()))
            Expect.equal loading.Rules Loading "lädt"
            Expect.equal (step (RulesLoaded (loading.LoadVersion, Error "weg")) loading).Rules (Failure "weg") "Fehler"
            Expect.equal (step (RulesLoaded (loading.LoadVersion, Ok [])) loading).Rules (Success []) "leer"
            Expect.equal (step LoadRules shown).Rules shown.Rules "kein Skeleton beim Neuladen"
        }
        test "Ein Pfeil ändert die Reihenfolge sofort, am Rand nichts" {
            Expect.equal (ids (step (MoveRequested (r2.Id, Up)) shown)) [ r2.Id; r1.Id; r3.Id ] "hoch"
            Expect.equal (ids (step (MoveRequested (r1.Id, Up)) shown)) (ids shown) "oberste nicht höher"
            Expect.equal (ids (step (MoveRequested (r3.Id, Down)) shown)) (ids shown) "unterste nicht tiefer"
        }
        // Ein Neuladen, das scheitert, lässt die geladene Liste stehen; der Grund steht als Hinweis über der Liste (ein
        // Zustand der Seite, R3, categorization-t6j00), bis ein Laden klappt. Ohne Liste steht der Fehler in der Liste
        // (mit „Erneut versuchen“). Eine überholte Antwort zählt nicht.
        test "Scheitert das Neuladen, bleibt die Liste stehen und der Hinweis über der Liste nennt es, bis ein Laden klappt" {
            let reloading = step LoadRules shown
            let after, _, ext = update (RulesLoaded (reloading.LoadVersion, Error "x")) reloading
            Expect.equal after.Rules shown.Rules "Liste bleibt"
            Expect.equal after.StaleLoad (Some "x") "Hinweis über der Liste"
            Expect.equal ext NoOp "keine Meldung"
            Expect.equal (staleLoadBadge, staleLoadReason "x") ("Regeln nicht neu geladen", "Die Liste kann veraltet sein: x") "Text"
            let stillStale = steps [ RuleChosen r1.Id; NewRuleRequested; MoveRequested (r2.Id, Up) ] after
            Expect.equal stillStale.StaleLoad (Some "x") "bleibt über Aktionen"
            let again = step LoadRules after
            Expect.equal (step (RulesLoaded (again.LoadVersion, Ok [ r1; r2; r3 ])) again).StaleLoad None "weg, wenn ein Laden klappt"
            let first = step LoadRules (fst (init ()))
            let failed, _, none = update (RulesLoaded (first.LoadVersion, Error "x")) first
            Expect.equal failed.Rules (Failure "x") "ohne Liste gilt der Fehler"
            Expect.equal failed.StaleLoad None "kein Hinweis"
            Expect.equal none NoOp "keine Meldung"
            let stale, _, ignored = update (RulesLoaded (reloading.LoadVersion - 1, Error "x")) reloading
            Expect.equal stale.Rules shown.Rules "überholt"
            Expect.equal stale.StaleLoad None "überholt setzt keinen Hinweis"
            Expect.equal ignored NoOp "überholt meldet nichts"
        }
        // GIVEN Roman schiebt Regel 2 nach oben WHEN `reorderRules` scheitert THEN lädt die Liste neu und unter Regel 2
        // steht rot „Reihenfolge nicht gespeichert: <Grund>“ bis zur nächsten Aktion; fehlt sie nach dem Laden, steht
        // der Satz über der Liste.
        test "Scheitert die Reihenfolge, steht der Fehler unter der verschobenen Regel bis zur nächsten Aktion" {
            let failed, _, ext = update (RulesReordered (Error "weg")) (step (MoveRequested (r2.Id, Up)) shown)
            Expect.equal ext NoOp "keine Meldung"
            Expect.equal failed.Fault (Some { RuleId = Some r2.Id; Text = "Reihenfolge nicht gespeichert: weg" }) "an Regel 2"
            Expect.equal (faultAt failed.Fault r2.Id) (Some "Reihenfolge nicht gespeichert: weg") "unter Regel 2"
            Expect.equal (faultAt failed.Fault r1.Id) None "nicht unter Regel 1"
            Expect.equal (faultAboveList [ r1; r2; r3 ] failed.Fault) None "nicht über der Liste"
            Expect.equal (faultAboveList [ r1; r3 ] failed.Fault) (Some "Reihenfolge nicht gespeichert: weg") "Regel fehlt: über der Liste"
            let reloaded = step (RulesLoaded (failed.LoadVersion, Ok [ r2; r1; r3 ])) failed
            Expect.isSome reloaded.Fault "Laden ist keine Aktion"
            Expect.isNone (step (RuleChosen r1.Id) reloaded).Fault "nächste Aktion"
        }
        // GIVEN Roman hat eine Regel verschoben WHEN eine ältere Ladeantwort danach ankommt THEN bleibt die neue
        // Reihenfolge stehen (Befund `State.fs:52` aus categorization-krscs). Alle Reihenfolgen von Laden, Pfeil
        // und Antwort mit dem Orakel: zählt die Antwort, kam sie nach dem letzten Pfeil.
        test "Eine ältere Ladeantwort überschreibt eine verschobene Reihenfolge nicht" {
            let answer version = RulesLoaded (version, Ok [ r1; r2; r3 ])
            let loaded = step LoadRules shown
            let v = loaded.LoadVersion
            for order, expected in
                [ [ MoveRequested (r2.Id, Up); answer v ], [ r2.Id; r1.Id; r3.Id ]
                  [ answer v; MoveRequested (r2.Id, Up) ], [ r2.Id; r1.Id; r3.Id ]
                  [ MoveRequested (r2.Id, Up); LoadRules; answer v ], [ r2.Id; r1.Id; r3.Id ]
                  [ MoveRequested (r2.Id, Up); LoadRules; answer (v + 2) ], [ r1.Id; r2.Id; r3.Id ] ] do
                Expect.equal (ids (steps order loaded)) expected $"%A{order}"
        }
    ]

[<Tests>]
let panelTests =
    testList "Regeln: Panel und Sheet" [
        test "Neue Regel öffnet ein leeres Formular, eine Regel ihr Formular, dieselbe noch einmal lässt die Eingaben" {
            Expect.equal (panelOf (step NewRuleRequested shown)).Editor NewRule "neu"
            // Review-Fund: ein zweiter Klick auf „+ Neue Regel“ verwarf den Entwurf.
            let drafted = steps [ NewRuleRequested; PatternEntered "rewe"; NewRuleRequested ] shown
            Expect.equal (panelOf drafted).Draft.Pattern "rewe" "Entwurf bleibt"
            let opened = step (RuleChosen r2.Id) shown
            Expect.equal (panelOf opened).Draft (RuleDraft.fromRule r2) "Felder der Regel"
            let typed = steps [ NameEntered "Anders"; RuleChosen r2.Id ] opened
            Expect.equal (panelOf typed).Draft.Name "Anders" "Eingabe bleibt"
            Expect.isNone (step PanelClosed opened).Panel "geschlossen"
        }
        test "Ohne Muster oder Kategorie geht nichts hinaus" {
            let opened = step NewRuleRequested shown
            let _, cmd, _ = update (CreateRequested InPanel) opened
            Expect.isEmpty cmd "kein Aufruf"
            Expect.equal (panelOf (step (CreateRequested InPanel) opened)).Save NotSaving "nichts läuft"
        }
        test "Anlegen und Ändern sind getrennte Nachrichten, das jeweils andere tut nichts" {
            let filled = steps [ NewRuleRequested; PatternEntered "x"; CategoryChosen (Some r1.CategoryId) ] shown
            Expect.equal (panelOf (step (ChangeRequested InPanel) filled)).Save NotSaving "Ändern auf neuer Regel"
            Expect.isTrue (SaveState.isSaving (panelOf (step (CreateRequested InPanel) filled)).Save) "Anlegen läuft"
            let editing = step (RuleChosen r1.Id) shown
            Expect.equal (panelOf (step (CreateRequested InPanel) editing)).Save NotSaving "Anlegen auf bestehender Regel"
            Expect.isTrue (SaveState.isSaving (panelOf (step (ChangeRequested InPanel) editing)).Save) "Ändern läuft"
        }
        // Bug categorization-m47g8: „Neue Regel“ setzte die angelegte Regel vorn in die Liste, der Server vergab ihr
        // die höchste Priorität. Sie steht am Ende.
        // categorization-t6j00: statt des Toasts „Regel angelegt“ leuchtet die Regel in der Liste kurz (R3).
        test "Nach dem Anlegen steht die Regel am Ende und leuchtet, das Panel zeigt sie, das Sheet schließt" {
            let created = { rule 9 true with Name = "Neu" }
            let saving = steps [ NewRuleRequested; PatternEntered "x"; CategoryChosen (Some r1.CategoryId); CreateRequested InPanel ] shown
            let inPanel, cmd, ext = update (RuleCreated (InPanel, FromRulesTab, requestOf saving, Ok created)) saving
            Expect.equal (ids inPanel) [ r1.Id; r2.Id; r3.Id; created.Id ] "am Ende"
            Expect.equal (panelOf inPanel).Editor (Editing created) "Panel zeigt sie"
            Expect.equal ext NoOp "kein Toast"
            Expect.equal inPanel.Flashed (Some created.Id) "leuchtet"
            Tests.CmdTiming.expectAfter flashDurationMs (FlashEnded created.Id) cmd
            Expect.isNone (step (FlashEnded created.Id) inPanel).Flashed "danach nicht mehr"
            Expect.isNone (step (RuleCreated (InSheet, FromRulesTab, requestOf saving, Ok created)) saving).Panel "Sheet zu"
        }
        test "Ein überholtes Ende des Leuchtens lässt eine andere leuchtende Regel stehen" {
            Expect.equal (step (FlashEnded r1.Id) { shown with Flashed = Some r2.Id }).Flashed (Some r2.Id) "bleibt"
        }
        // Bug (Review nach categorization-m47g8): Kam eine Ladeantwort nach dem Speichern auf dem Server,
        // aber vor `RuleCreated`, stand die Regel schon in der Liste und wurde ein zweites Mal angehängt
        // (doppelte Zeile, doppelter React-Key).
        test "Steht die neue Regel nach einem Neuladen schon in der Liste, steht sie danach genau einmal am Ende" {
            let created = { rule 9 true with Name = "Neu" }
            let saving = steps [ NewRuleRequested; PatternEntered "x"; CategoryChosen (Some r1.CategoryId); CreateRequested InPanel ] shown
            let reloaded = { saving with Rules = Success [ r1; created; r2; r3 ] }
            let after = step (RuleCreated (InPanel, FromRulesTab, requestOf saving, Ok created)) reloaded
            Expect.equal (ids after) [ r1.Id; r2.Id; r3.Id; created.Id ] "einmal, am Ende"
        }
        test "Ein ungültiges Regex steht als Feldfehler am Muster, eine Eingabe nimmt ihn weg" {
            let saving = steps [ RuleChosen r1.Id; ChangeRequested InPanel ] shown
            let failed, _, ext = update (RuleChanged (InPanel, r1.Id, requestOf saving, Error (RulesError.InvalidPattern ("(", "Klammer fehlt")))) saving
            Expect.equal (panelOf failed).Save (SaveFailed (PatternRejected "Klammer fehlt")) "am Muster"
            Expect.equal ext NoOp "kein Toast"
            Expect.equal (panelOf (step (PatternEntered "(a)") failed)).Save NotSaving "weg"
            let other = step (RuleChanged (InPanel, r1.Id, requestOf saving, Error (RulesError.CategoryLookupFailed "YNAB weg"))) saving
            Expect.equal (panelOf other).Save (SaveFailed (SaveRejected "Kategorie konnte nicht nachgeschlagen werden: YNAB weg")) "im Formular"
        }
        test "Nach dem Ändern steht die geänderte Regel an ihrer Stelle und leuchtet" {
            let changed = { r2 with Name = "Neu" }
            let saving = steps [ RuleChosen r2.Id; ChangeRequested InPanel ] shown
            let after, _, ext = update (RuleChanged (InPanel, r2.Id, requestOf saving, Ok changed)) saving
            Expect.equal after.Flashed (Some r2.Id) "leuchtet"
            Expect.equal ext NoOp "kein Toast"
            match after.Rules with
            | Success [ _; second; _ ] -> Expect.equal second changed "ersetzt"
            | other -> failtest $"%A{other}"
            Expect.equal (panelOf after).Editor (Editing changed) "Panel zeigt sie"
        }
        test "Die Auswahl der Kategorie schließt nach der Wahl" {
            let opened = steps [ NewRuleRequested; CategoryPickerOpened ] shown
            Expect.isTrue (panelOf opened).PickerOpen "offen"
            let chosen = step (CategoryChosen (Some r2.CategoryId)) opened
            Expect.isFalse (panelOf chosen).PickerOpen "zu"
            Expect.equal (panelOf chosen).Draft.CategoryId (Some r2.CategoryId) "gewählt"
        }
        test "Der Name der gewählten Kategorie, ohne geladene Kategorien der gespeicherte der Regel" {
            let panel = panelOf (step (RuleChosen r1.Id) shown)
            Expect.equal (categoryValue [] panel) (Some "Kategorie 1") "gespeichert"
            let category = { Id = r1.CategoryId; Name = "Lebensmittel"; GroupName = "Alltag"; Available = None; Hidden = false }
            Expect.equal (categoryValue [ category ] panel) (Some "Lebensmittel") "geladen"
            Expect.equal (categoryValue [] (panelOf (step NewRuleRequested shown))) None "keine"
        }
    ]

[<Tests>]
let patternTestTests =
    testList "Regeln: Muster testen" [
        let typedA = steps [ NewRuleRequested; PatternEntered "rewe"; TestInputEntered "REWE Markt" ] shown
        let requestA = { Pattern = "rewe"; PatternType = Contains; TargetField = Combined; Input = "REWE Markt" }

        test "Ohne Text oder Muster gibt es nichts zu prüfen, mit beiden läuft eine Anfrage" {
            Expect.equal (panelOf (steps [ NewRuleRequested; TestInputEntered "x" ] shown)).Test NothingToTest "ohne Muster"
            Expect.equal (panelOf typedA).Test (Testing requestA) "läuft"
            Expect.equal (panelOf (step (PatternTested (requestA, Ok true)) typedA)).Test (Tested (requestA, Matches)) "passt"
            Expect.equal (panelOf (step (PatternTested (requestA, Ok false)) typedA)).Test (Tested (requestA, NoMatch)) "passt nicht"
        }
        test "Ein ungültiges Muster und ein Netzfehler sind nie Passt nicht" {
            let invalid = step (PatternTested (requestA, Error (RulesError.InvalidPattern ("rewe", "kaputt")))) typedA
            Expect.equal (panelOf invalid).Test (Tested (requestA, PatternFaulty "Ungültiges Muster 'rewe': kaputt")) "Grund"
            Expect.equal (panelOf (step (PatternTestLost requestA) typedA)).Test (Tested (requestA, Unreachable)) "Netzfehler"
            // Review-Fund: jeder Fehler des Servers hieß „Muster ungültig“, auch ein Datenbankfehler.
            let failed = step (PatternTested (requestA, Error (RulesError.DatabaseError ("test", "weg")))) typedA
            Expect.equal (panelOf failed).Test (Tested (requestA, TestFailed "Datenbankfehler bei test: weg")) "Serverfehler"
        }
        // Review-Fund: nach einem Netz- oder Serverfehler stieß dieselbe Eingabe keinen neuen Test an. Ein Urteil
        // (Passt, Passt nicht, ungültig) bleibt dagegen für dieselbe Eingabe stehen.
        test "Nach einem Netz- oder Serverfehler prüft dieselbe Eingabe neu, nach einem Urteil nicht" {
            let again = TestInputEntered "REWE Markt"
            for answer in [ PatternTestLost requestA; PatternTested (requestA, Error (RulesError.DatabaseError ("test", "weg"))) ] do
                let _, cmd, _ = update again (step answer typedA)
                Expect.isNonEmpty cmd $"neu geprüft nach %A{answer}"
                Expect.equal (panelOf (step again (step answer typedA))).Test (Testing requestA) "läuft"
            for answer in [ PatternTested (requestA, Ok true); PatternTested (requestA, Ok false)
                            PatternTested (requestA, Error (RulesError.InvalidPattern ("rewe", "kaputt"))) ] do
                let _, cmd, _ = update again (step answer typedA)
                Expect.isEmpty cmd $"kein neuer Test nach %A{answer}"
        }
        // GIVEN eine Testanfrage für Eingabe A läuft WHEN Roman Muster, Art, Feld oder Text ändert und danach die
        // Antwort für A kommt THEN zeigt das Ergebnis nichts aus A.
        test "Eine Antwort für eine geänderte Eingabe zeigt nichts" {
            for change in [ PatternEntered "edeka"; PatternTypeChosen Exact; TargetFieldChosen Memo; TestInputEntered "EDEKA"; TestInputEntered "" ] do
                let changed = step change typedA
                for answer in [ PatternTested (requestA, Ok true); PatternTested (requestA, Ok false); PatternTestLost requestA ] do
                    let after = step answer changed
                    match (panelOf after).Test with
                    | Tested (request, _) | Testing request -> Expect.notEqual request requestA $"%A{change} / %A{answer}"
                    | NothingToTest -> ()
        }
    ]

[<Tests>]
let deleteTests =
    testList "Regeln: Löschen mit Rückgängig" [
        test "Regel löschen nimmt sie sofort aus der Liste und schließt das Panel" {
            let after = steps [ RuleChosen r2.Id; DeleteRequested ] shown
            Expect.equal (ids after) [ r1.Id; r3.Id ] "weg"
            Expect.isNone after.Panel "zu"
        }
        // categorization-t6j00 (R3): statt des Toasts „Regel gelöscht“ steht an ihrer Stelle die Zeile „gelöscht“.
        test "Löschen setzt die Zeile an die Stelle der Regel, erst „wird gelöscht“, nach der Antwort „gelöscht“" {
            let deleted = steps [ RuleChosen r2.Id; DeleteRequested ] shown
            Expect.equal deleted.Removed (Some { Rule = r2; Position = 1; Phase = Removing }) "läuft, an Stelle 1"
            let done', _, ext = update (RuleDeleted (r2, 1, Ok ())) deleted
            Expect.equal done'.Removed (Some { Rule = r2; Position = 1; Phase = Removed }) "gelöscht"
            Expect.equal ext NoOp "kein Toast"
        }
        test "Scheitert das Löschen, steht sie wieder an ihrer Stelle, darunter „Nicht gelöscht“, ohne Zeile" {
            let deleted = steps [ RuleChosen r2.Id; DeleteRequested ] shown
            let back, _, ext = update (RuleDeleted (r2, 1, Error (RulesError.DatabaseError ("delete", "weg")))) deleted
            Expect.equal (ids back) [ r1.Id; r2.Id; r3.Id ] "zurück"
            Expect.isNone back.Removed "keine Zeile"
            Expect.equal back.Fault (Some { RuleId = Some r2.Id; Text = "Nicht gelöscht: Datenbankfehler bei delete: weg" }) "an der Regel"
            Expect.equal ext NoOp "kein Toast"
        }
        // GIVEN eine gelöschte Regel an Stelle 3 WHEN Roman „Rückgängig“ wählt THEN steht sie wieder an Stelle 3,
        // aus der Antwort des Servers, und leuchtet kurz; scheitert der Aufruf, wird die Zeile rot mit Grund und „Erneut“.
        test "Rückgängig bringt die Regel zurück und sie leuchtet, ein Fehler macht die Zeile rot" {
            let deleted = steps [ RuleChosen r3.Id; DeleteRequested; RuleDeleted (r3, 2, Ok ()) ] shown
            let restoring, cmd, _ = update RestoreRequested deleted
            Expect.isNonEmpty cmd "restoreRule"
            Expect.equal (ids restoring) [ r1.Id; r2.Id ] "kein Zwischenstand"
            Expect.equal (restoring.Removed |> Option.map (fun r -> r.Phase)) (Some Restoring) "wird wiederhergestellt"
            let restored = step (RuleRestored (r3, Ok [ r1; r2; r3 ])) restoring
            Expect.equal (ids restored) [ r1.Id; r2.Id; r3.Id ] "an Stelle 3"
            Expect.isNone restored.Removed "Zeile weg"
            Expect.equal restored.Flashed (Some r3.Id) "leuchtet"
            let failed, _, ext = update (RuleRestored (r3, Error (RulesError.DatabaseError ("restore_rule", "weg")))) restoring
            Expect.equal (ids failed) [ r1.Id; r2.Id ] "fehlt"
            Expect.equal (failed.Removed |> Option.map (fun r -> r.Phase)) (Some (RestoreFailed "Datenbankfehler bei restore_rule: weg")) "rot mit Grund"
            Expect.equal ext NoOp "kein Toast"
            let retried, retryCmd, _ = update RestoreRequested failed
            Expect.equal (retried.Removed |> Option.map (fun r -> r.Phase)) (Some Restoring) "Erneut"
            Expect.isNonEmpty retryCmd "noch einmal restoreRule"
        }
        test "Solange das Löschen oder Wiederherstellen läuft, tut Rückgängig nichts" {
            let removing = steps [ RuleChosen r3.Id; DeleteRequested ] shown
            let same, cmd, _ = update RestoreRequested removing
            Expect.equal same removing "läuft noch"
            Expect.isEmpty cmd "kein Aufruf"
            let restoring = steps [ RuleDeleted (r3, 2, Ok ()); RestoreRequested ] removing
            let again, cmd2, _ = update RestoreRequested restoring
            Expect.equal again restoring "kein zweites Wiederherstellen"
            Expect.isEmpty cmd2 "kein Aufruf"
        }
        // GIVEN die Zeile „gelöscht“ und ein Fehler an einer Regel WHEN Roman eine Aktion auf dem Tab macht THEN sind
        // beide weg; kein Zeitlimit, das Laden oder Schließen des Formulars ist keine Aktion.
        test "Jede nächste Aktion nimmt Zeile und Fehler weg, ein zweites Löschen ersetzt die Zeile" {
            let deleted = steps [ RuleChosen r3.Id; DeleteRequested; RuleDeleted (r3, 2, Ok ()) ] shown
            let withFault = { deleted with Fault = Some { RuleId = Some r1.Id; Text = "Nicht gespeichert: x" } }
            let entryId = Guid.Parse "0195f700-0000-7000-8000-0000000000aa"
            for action in
                [ RuleChosen r1.Id; NewRuleRequested; MoveRequested (r2.Id, Up); EntryRuleRequested (entryId, "Rewe", "", None); RulesTabLeft ] do
                Expect.isTrue (isNextAction action) $"%A{action} ist eine Aktion"
                let after = step action withFault
                Expect.isNone after.Removed $"Zeile weg nach %A{action}"
                Expect.isNone after.Fault $"Fehler weg nach %A{action}"
            for other in [ PanelClosed; LoadRules; RulesLoaded (withFault.LoadVersion, Ok [ r1; r2 ]); FlashEnded r1.Id ] do
                Expect.isFalse (isNextAction other) $"%A{other} ist keine Aktion"
                Expect.isSome (step other withFault).Removed $"Zeile bleibt nach %A{other}"
            let second = steps [ RuleChosen r1.Id; DeleteRequested ] withFault
            Expect.equal second.Removed (Some { Rule = r1; Position = 0; Phase = Removing }) "ersetzt, höchstens eine"
            Expect.isNone second.Fault "Fehler weg"
            Expect.equal (step (RuleDeleted (r3, 2, Ok ())) second).Removed second.Removed "die Antwort des ersten Löschens ändert die neue Zeile nicht"
        }
        test "Scheitert das Wiederherstellen, nachdem die Zeile schon weg ist, meldet es die Seite" {
            let restoring = steps [ RuleChosen r3.Id; DeleteRequested; RuleDeleted (r3, 2, Ok ()); RestoreRequested; NewRuleRequested ] shown
            let _, _, ext = update (RuleRestored (r3, Error (RulesError.DatabaseError ("restore_rule", "weg")))) restoring
            Expect.equal ext (ShowFeedback (FeedbackError, "Regel nicht wiederhergestellt", Some "Datenbankfehler bei restore_rule: weg")) "Meldungsplatz"
        }
        // Die Nummern der Regeln ohne die Zeile „gelöscht“: die Regeln danach rücken auf (Skizze 33, „2 Regel vier“).
        test "Die Zeile „gelöscht“ steht an ihrer Stelle ohne Nummer, die Regeln danach rücken auf" {
            let removed = { Rule = r2; Position = 1; Phase = Removed }
            Expect.equal (listRows [ r1; r3 ] (Some removed)) [ RuleRow (1, r1); RemovedRow removed; RuleRow (2, r3) ] "Mitte"
            Expect.equal (listRows [ r1; r3 ] (Some { removed with Position = 0 })) [ RemovedRow { removed with Position = 0 }; RuleRow (1, r1); RuleRow (2, r3) ] "oben"
            Expect.equal (listRows [ r1 ] (Some { removed with Position = 5 })) [ RuleRow (1, r1); RemovedRow { removed with Position = 5 } ] "hinter dem Ende: am Ende"
            Expect.equal (listRows [] (Some removed)) [ RemovedRow removed ] "leere Liste: nur die Zeile"
            Expect.equal (listRows [ r1; r3 ] None) [ RuleRow (1, r1); RuleRow (2, r3) ] "ohne Zeile"
        }
    ]

[<Tests>]
let keyTests =
    testList "Regeln: Tasten am PC" [
        let key k model = ruleKeyAction model Elsewhere false false k
        test "↓ ohne Auswahl öffnet die erste, ↑ die letzte Regel" {
            Expect.equal (key "ArrowDown" shown) (Some (ShowRule r1.Id)) "erste"
            Expect.equal (key "ArrowUp" shown) (Some (ShowRule r3.Id)) "letzte"
            Expect.equal (key "ArrowDown" (step NewRuleRequested shown)) (Some (ShowRule r1.Id)) "neue Regel zählt nicht als Auswahl"
        }
        test "Danach ↑↓ die nächste bzw. vorige, am Rand nichts" {
            let onSecond = step (RuleChosen r2.Id) shown
            Expect.equal (key "ArrowDown" onSecond) (Some (ShowRule r3.Id)) "nächste"
            Expect.equal (key "ArrowUp" onSecond) (Some (ShowRule r1.Id)) "vorige"
            Expect.equal (key "ArrowDown" (step (RuleChosen r3.Id) shown)) None "Rand unten"
            Expect.equal (key "ArrowUp" (step (RuleChosen r1.Id) shown)) None "Rand oben"
        }
        test "In einem Textfeld, mit Zusatztaste oder schon behandelt gehören die Pfeile nicht der Liste" {
            Expect.equal (ruleKeyAction shown InTextField false false "ArrowDown") None "Textfeld"
            Expect.equal (ruleKeyAction shown Elsewhere true false "ArrowDown") None "Zusatztaste"
            Expect.equal (ruleKeyAction shown Elsewhere false true "ArrowDown") None "behandelt"
        }
        test "Esc schließt zuerst die Auswahl der Kategorie, dann das Panel, ohne Panel nichts" {
            let opened = step (RuleChosen r1.Id) shown
            Expect.equal (key "Escape" (step CategoryPickerOpened opened)) (Some CloseRulePicker) "Picker"
            Expect.equal (ruleKeyAction opened InTextField false false "Escape") (Some CloseRulePanel) "Panel, auch aus dem Feld"
            Expect.equal (key "Escape" shown) None "nichts offen"
            Expect.equal (key "ArrowDown" (step CategoryPickerOpened opened)) None "Pfeile gehören dem Picker"
        }
        // design-system-gcpws (F10): die Tasten folgen der gemeinsamen Regel (`ListKeysTests.oracle`): ohne Mehrfachauswahl,
        // Tabs und Suche; Umschalt zählt wie bisher als Zusatztaste.
        test "Jede Taste folgt der gemeinsamen Regel" {
            let onSecond = step (RuleChosen r2.Id) shown
            for model, current in [ shown, None; onSecond, Some 1 ] do
                for focus in [ InTextField; Elsewhere ] do
                    for modifier in [ false; true ] do
                        for handled in [ false; true ] do
                            for k in ListKeysTests.keys do
                                let expected =
                                    match
                                        ListKeysTests.oracle
                                            { MultiSelect = false; Tabs = false; Search = false; TypeToSearch = false }
                                            { Key = k
                                              Focus = (if focus = InTextField then Client.DesignSystem.ListKeys.InTextField else Client.DesignSystem.ListKeys.Elsewhere)
                                              Command = modifier; Shift = false; Handled = handled; LayerOpen = false
                                              RowSelected = current.IsSome; PanelOpen = model.Panel.IsSome; SelectionActive = false }
                                    with
                                    | Client.DesignSystem.ListKeys.ClosePanel -> Some CloseRulePanel
                                    | Client.DesignSystem.ListKeys.FirstRow -> Some (ShowRule r1.Id)
                                    | Client.DesignSystem.ListKeys.LastRow -> Some (ShowRule r3.Id)
                                    | Client.DesignSystem.ListKeys.StepRow Client.DesignSystem.ListKeys.Forward -> Some (ShowRule r3.Id)
                                    | Client.DesignSystem.ListKeys.StepRow Client.DesignSystem.ListKeys.Backward -> Some (ShowRule r1.Id)
                                    | _ -> None
                                Expect.equal (ruleKeyAction model focus modifier handled k) expected $"{k} {focus} {modifier} {handled}"
        }
    ]

// ============================================
// Speichern: die Antwort gehört zu ihrem Formular (Review-Fund categorization-n3sxw)
// ============================================

/// Was im Formular offen ist, wie die Aufzählung es kennt: eine neue Regel oder eine bestehende.
type private OpenKind =
    | NewKind
    | EditKind of Rule

/// Eine laufende Anfrage: ihre Nummer, das Formular, das sie schickte (`Gen`), Hülle und die Regel, die der Server
/// zurückgibt.
type private Flight = { Request: int; Gen: int; Shell: Shell; Saved: Rule; IsCreate: bool }

/// Der eigene Merker der Aufzählung. Jedes neu geöffnete Formular bekommt eine neue `Gen`; dieselbe Regel noch
/// einmal oder „Neue Regel“ auf einem offenen Entwurf bleibt dasselbe Formular.
type private SaveWalk = { Open: (int * OpenKind) option; NextGen: int; Flights: Flight list }

let private saveCategory = r1.CategoryId

/// Alle Ereignisse, die in diesem Zustand kommen können. Je Ereignis die Nachrichten und der Merker danach; die
/// Antworten prüft `checkAnswer`.
let private saveEvents (walk: SaveWalk) : (string * Msg list * (Model -> Model -> ExternalMsg -> SaveWalk)) list =
    let reopen (kind: OpenKind) =
        { walk with Open = Some (walk.NextGen, kind); NextGen = walk.NextGen + 1 }
    let choose (target: Rule) =
        match walk.Open with
        | Some (_, EditKind open') when open'.Id = target.Id -> walk
        | _ -> reopen (EditKind target)
    let unchanged = fun (_: Model) (_: Model) (_: ExternalMsg) -> walk
    [ "Regel 1 wählen", [ RuleChosen r1.Id ], (fun _ after _ ->
          let rule = after.Rules |> function Success rules -> rules |> List.find (fun r -> r.Id = r1.Id) | _ -> r1
          choose rule)
      "Regel 2 wählen", [ RuleChosen r2.Id ], (fun _ after _ ->
          let rule = after.Rules |> function Success rules -> rules |> List.find (fun r -> r.Id = r2.Id) | _ -> r2
          choose rule)
      "Neue Regel ausfüllen", [ NewRuleRequested; PatternEntered "neu"; CategoryChosen (Some saveCategory) ], (fun _ _ _ ->
          match walk.Open with
          | Some (_, NewKind) -> walk
          | _ -> reopen NewKind)
      "Tippen", [ NameEntered "Anders" ], unchanged
      "Esc", [ PanelClosed ], (fun _ _ _ -> { walk with Open = None })
      "Tab verlassen", [ RulesTabLeft ], (fun _ _ _ -> { walk with Open = None })
      for shell in [ InPanel; InSheet ] do
          let start =
              match walk.Open with
              | Some (_, EditKind _) -> ChangeRequested shell
              | _ -> CreateRequested shell
          $"Speichern %A{shell}", [ start ], (fun before after _ ->
              let busy = walk.Flights |> List.exists (fun f -> walk.Open |> Option.exists (fun (gen, _) -> gen = f.Gen))
              match walk.Open with
              | Some (gen, kind) when not busy ->
                  let request =
                      match after.Panel with
                      | Some { Save = Saving request } -> request
                      | other -> failtest $"Speichern startet nicht: %A{other}"
                  Expect.isFalse (walk.Flights |> List.exists (fun f -> f.Request = request)) "neue Nummer"
                  let saved, isCreate =
                      match kind with
                      | NewKind -> rule (100 + request) true, true
                      | EditKind rule -> { rule with Name = $"Gespeichert {request}" }, false
                  { walk with Flights = walk.Flights @ [ { Request = request; Gen = gen; Shell = shell; Saved = saved; IsCreate = isCreate } ] }
              | _ ->
                  Expect.equal after.Panel before.Panel "kein zweites Speichern"
                  walk) ]

/// Die Antwort auf `flight`, gelungen oder gescheitert, mit dem Orakel: sie gilt für das Formular nur, wenn es noch
/// dasselbe ist, das sie schickte.
let private checkAnswer (walk: SaveWalk) (flight: Flight) (ok: bool) (before: Model) (after: Model) (ext: ExternalMsg) : SaveWalk =
    let bound = walk.Open |> Option.exists (fun (gen, _) -> gen = flight.Gen)
    let rest = { walk with Flights = walk.Flights |> List.filter (fun f -> f.Request <> flight.Request) }
    if ok then
        match after.Rules with
        | Success rules -> Expect.contains rules flight.Saved "die gespeicherte Regel steht in der Liste"
        | other -> failtest $"%A{other}"
    match ok, bound with
    | true, true ->
        match flight.Shell with
        | InPanel ->
            Expect.equal (after.Panel |> Option.map (fun p -> p.Editor, p.Save)) (Some (Editing flight.Saved, NotSaving)) "Panel zeigt die Regel"
            { rest with Open = Some (rest.NextGen, EditKind flight.Saved); NextGen = rest.NextGen + 1 }
        | InSheet ->
            Expect.isNone after.Panel "Sheet zu"
            { rest with Open = None }
    | false, true ->
        let panel = after.Panel |> Option.defaultWith (fun () -> failtest "Formular weg")
        Expect.equal panel.Save (SaveFailed (SaveRejected "Kategorie konnte nicht nachgeschlagen werden: weg")) "Fehler am Formular"
        Expect.equal panel.Draft (panelOf before).Draft "Eingaben bleiben"
        Expect.equal ext NoOp "kein Toast"
        rest
    | _, false ->
        Expect.equal after.Panel before.Panel "ein anderes oder kein Formular bleibt, wie es ist"
        // categorization-t6j00 (R3): gelungen leuchtet die Regel; gescheitert steht der Fehler unter einer bestehenden
        // Regel, bei einer neuen am Meldungsplatz der Seite.
        match ok, flight.IsCreate with
        | true, _ ->
            Expect.equal after.Flashed (Some flight.Saved.Id) "leuchtet"
            Expect.equal ext NoOp "keine Meldung"
        | false, true ->
            Expect.equal ext (ShowFeedback (FeedbackError, "Regel nicht angelegt", Some "Kategorie konnte nicht nachgeschlagen werden: weg")) "Meldungsplatz"
        | false, false ->
            Expect.equal after.Fault (Some { RuleId = Some flight.Saved.Id; Text = "Nicht gespeichert: Kategorie konnte nicht nachgeschlagen werden: weg" }) "unter der Regel"
            Expect.equal ext NoOp "keine Meldung"
        rest

let private answerMsg (flight: Flight) (ok: bool) : Msg =
    let result = if ok then Ok flight.Saved else Error (RulesError.CategoryLookupFailed "weg")
    if flight.IsCreate then RuleCreated (flight.Shell, FromRulesTab, flight.Request, result)
    else RuleChanged (flight.Shell, flight.Saved.Id, flight.Request, result)

[<Tests>]
let saveOrderTests =
    testList "Regeln: Speichern in jeder Reihenfolge" [
        // GIVEN Regel A speichert WHEN Roman währenddessen eine andere Regel wählt, eine neue anlegt, Esc drückt oder
        // den Tab verlässt THEN trifft die Antwort für A nicht das Formular, das jetzt offen ist: Eingaben in B
        // bleiben, ein Fehler von A erscheint als Toast, ein geschlossenes Panel bleibt zu (Review-Fund, vorher
        // schrieb jede Antwort in das offene Formular). Alle Reihenfolgen bis Tiefe 5 durch das echte `update`.
        test "Eine Antwort auf das Speichern trifft nur das Formular, das sie schickte" {
            let mutable unboundAnswers = 0
            let mutable boundAnswers = 0
            let rec walkFrom (model: Model) (walk: SaveWalk) (depth: int) (path: string list) =
                if depth > 0 then
                    for name, msgs, next in saveEvents walk do
                        let after, ext = msgs |> List.fold (fun (m, _) msg -> let m', _, e = update msg m in m', e) (model, NoOp)
                        let walk' = next model after ext
                        walkFrom after walk' (depth - 1) (name :: path)
                    for flight in walk.Flights do
                        for ok in [ true; false ] do
                            let after, _, ext = update (answerMsg flight ok) model
                            let bound = walk.Open |> Option.exists (fun (gen, _) -> gen = flight.Gen)
                            if bound then boundAnswers <- boundAnswers + 1 else unboundAnswers <- unboundAnswers + 1
                            let name = $"Antwort {flight.Request} %b{ok}"
                            let walk' =
                                try checkAnswer walk flight ok model after ext
                                with e -> failtest $"{e.Message}\nWeg: %A{List.rev (name :: path)}"
                            walkFrom after walk' (depth - 1) (name :: path)
            walkFrom shown { Open = None; NextGen = 0; Flights = [] } 5 []
            Expect.isGreaterThan unboundAnswers 1000 "Antworten auf ein anderes Formular"
            Expect.isGreaterThan boundAnswers 1000 "Antworten auf dasselbe Formular"
        }
    ]

// ============================================
// Reihenfolge: eine Umordnung zugleich (Review-Fund categorization-n3sxw)
// ============================================

/// Ersatz für die Aufrufe: hält fest, was hinausgeht, und antwortet sofort.
let private recordingPorts (calls: System.Collections.Concurrent.ConcurrentQueue<string * RuleId list>) : RulesPorts =
    { livePorts with
        GetAll = fun () -> async { calls.Enqueue ("laden", []); return [ r1; r2; r3 ] }
        Reorder = fun ids -> async { calls.Enqueue ("ordnen", ids); return Ok () } }

/// Führt `update` mit dem Ersatz aus und gibt die Aufrufe zurück, die das Cmd macht (jeder antwortet genau einmal).
let private stepWithCalls (msg: Msg) (model: Model) : Model * ExternalMsg * (string * RuleId list) list =
    let calls = System.Collections.Concurrent.ConcurrentQueue<string * RuleId list>()
    let model', cmd, ext = updateWith (recordingPorts calls) msg model
    let answered = new System.Collections.Concurrent.BlockingCollection<Msg>()
    cmd |> List.iter (fun effect -> effect answered.Add)
    for _ in cmd do
        let mutable m = Unchecked.defaultof<Msg>
        if not (answered.TryTake(&m, 5000)) then failtest "Aufruf ohne Antwort"
    model', ext, (List.ofSeq calls |> List.sort)

/// Die Reihenfolge nach einem Pfeil, unabhängig von `reorderedIds` gerechnet.
let private swapped (order: RuleId list) (id: RuleId) (up: bool) : RuleId list =
    let arr = List.toArray order
    let i = Array.findIndex ((=) id) arr
    let j = if up then i - 1 else i + 1
    if j < 0 || j >= arr.Length then order
    else
        let copy = Array.copy arr
        copy.[i] <- arr.[j]
        copy.[j] <- arr.[i]
        List.ofArray copy

/// Der Merker der Aufzählung: was die Liste zeigt, was unterwegs ist, ob danach noch einmal geschickt wird.
type private ReorderWalk = { Shown: RuleId list; InFlight: RuleId list option; Again: bool }

[<Tests>]
let reorderOrderTests =
    testList "Regeln: Reihenfolge in jeder Reihenfolge" [
        // GIVEN eine Umordnung ist unterwegs WHEN Roman weitere Pfeile tippt und Antworten oder Fehler kommen THEN ist
        // höchstens eine `reorderRules` zugleich unterwegs, nach ihrer Antwort geht einmal der neueste Stand hinaus,
        // und ein Fehler lädt die Liste neu, statt einen gemerkten Stand zurückzuschreiben (Review-Fund: parallele
        // Aufrufe konnten vertauscht ankommen, ein Fehler setzte blind zurück). Alle Reihenfolgen bis Tiefe 5.
        test "Höchstens eine Umordnung ist unterwegs, danach geht der neueste Stand hinaus, ein Fehler lädt neu" {
            let moves = [ r2.Id, true; r1.Id, false; r3.Id, true; r1.Id, true ]
            let mutable answers = 0
            let rec walkFrom (model: Model) (walk: ReorderWalk) (depth: int) (path: string list) =
                if depth > 0 then
                    let events =
                        [ for id, up in moves do
                              yield $"Pfeil %A{id} %b{up}", MoveRequested (id, (if up then Up else Down))
                          if walk.InFlight.IsSome then
                              yield "Antwort", RulesReordered (Ok ())
                              yield "Fehler", RulesReordered (Error "weg") ]
                    for name, msg in events do
                        let path' = name :: path
                        let where = $"Weg: %A{List.rev path'}"
                        let after, ext, calls = stepWithCalls msg model
                        let walk', expected, toast =
                            match msg with
                            | MoveRequested (id, direction) ->
                                let order = swapped walk.Shown id (direction = Up)
                                if order = walk.Shown then walk, [], false
                                elif walk.InFlight.IsNone then { walk with Shown = order; InFlight = Some order }, [ "ordnen", order ], false
                                else { walk with Shown = order; Again = true }, [], false
                            | RulesReordered (Ok ()) when walk.Again ->
                                { walk with InFlight = Some walk.Shown; Again = false }, [ "ordnen", walk.Shown ], false
                            | RulesReordered (Ok ()) -> { walk with InFlight = None }, [], false
                            | _ -> { walk with InFlight = None; Again = false }, [ "laden", [] ], true
                        Expect.equal calls (List.sort expected) $"Aufrufe. {where}"
                        Expect.equal (ids after) walk'.Shown $"Liste. {where}"
                        Expect.equal ext NoOp $"keine Meldung. {where}"
                        Expect.equal after.Fault.IsSome toast $"Fehler an der Regel. {where}"
                        answers <- answers + 1
                        walkFrom after walk' (depth - 1) path'
            let start = [ r1.Id; r2.Id; r3.Id ]
            walkFrom shown { Shown = start; InFlight = None; Again = false } 5 []
            Expect.isGreaterThan answers 1000 "Schritte"
        }
    ]

// ============================================
// Kategorien für die Auswahl (Review-Fund categorization-n3sxw)
// ============================================

[<Tests>]
let categoryTests =
    testList "Regeln: Kategorien für die Auswahl" [
        // Vorher hieß eine leere Liste lädt, gescheitert und kein Budget zugleich: nach einem Fehler zeigte die
        // Auswahl ewig „Kategorien werden geladen“, „Erneut versuchen“ tat nichts.
        test "Ein Ladefehler steht als Fehler in der Auswahl, nicht als Laden" {
            let failed, _, ext = update (CategoriesLoaded (0, Error (YnabError.NetworkError "weg"))) { shown with Categories = Loading }
            Expect.isTrue (RemoteData.isFailure failed.Categories) "Fehler"
            // categorization-t6j00: der Toast entfällt, den Grund zeigt die Auswahl mit „Erneut versuchen“.
            Expect.equal ext NoOp "keine Meldung"
            match categoryLoadState failed.Categories with
            | Client.DesignSystem.CategoryPicker.PickerFailed (Some _) -> ()
            | other -> failtest $"%A{other}"
            Expect.equal (categoryLoadState Loading) Client.DesignSystem.CategoryPicker.PickerLoading "lädt"
            Expect.equal (categoryLoadState (Success [])) Client.DesignSystem.CategoryPicker.PickerReady "da"
        }
        test "Ein spätes Scheitern ersetzt geladene Kategorien nicht" {
            let kept, _, _ = update (CategoriesLoaded (0, Error (YnabError.NetworkError "weg"))) { shown with Categories = Success [] }
            Expect.equal kept.Categories (Success []) "bleiben"
        }
    ]

/// Ein Root-Modell ohne `State.init()` (das liest die URL über `Browser.Dom.window`).
let private rootModel (page: Page) : State.Model =
    let settingsModel, _ = Components.Settings.State.init ()
    let ledgerModel, _ = Components.Ledger.State.init ()
    { CurrentPage = page
      Feedback = None
      Pwa = Pwa.initialState
      Settings = settingsModel
      Fetch = Components.Fetch.Types.init
      Rules = shown
      Ledger = ledgerModel
      Budget = Components.Budget.State.init ()
      Overview = Components.Overview.Types.init
      Reports = Components.Reports.Types.initAt (System.DateTime(2026, 12, 1))
      Factsheets = Components.Factsheets.Types.initAt (System.DateTime(2026, 12, 1))
      SettingsReturn = Page.Overview; Linking = State.noLinking }

let private dispatched (cmd: Elmish.Cmd<'msg>) : 'msg list =
    let collected = ResizeArray<'msg>()
    cmd |> List.iter (fun effect -> effect collected.Add)
    List.ofSeq collected

let private entryOfForm = Guid.Parse "0195f700-0000-7000-8000-0000000000bb"
let private fromEntryForm = step (EntryRuleRequested (entryOfForm, "Rewe", "", Some r1.CategoryId)) shown

[<Tests>]
let rootTests =
    testList "Regeln: Tab im Kassenbuch" [
        // GIVEN Buchungen mit gewähltem Konto, gesetztem Filter und Auswahl WHEN Roman zu „Regeln“ und zurück zu
        // „Buchungen“ wechselt THEN stehen Konto, Filter und Auswahl wie vorher, die Liste lädt nicht neu (den
        // Scrollstand hält die Seite selbst).
        test "Der Wechsel zu Regeln und zurück lässt Konto, Filter, Auswahl und Liste stehen" {
            let account = Guid.NewGuid()
            let start = rootModel Page.Ledger
            let ledger =
                { start.Ledger with
                    Accounts = Success { Accounts = []; DefaultAccountId = None }
                    Entries = Success []
                    SelectedFilter = Some (Components.Ledger.Types.OneAccount account)
                    Selection = Components.Ledger.Types.Picked (Set.singleton account)
                    Filters = { start.Ledger.Filters with Search = Some "rewe" } }
            let onBookings = { start with Ledger = ledger }
            let onRules, toRules = State.update (State.UrlChanged [ "ledger"; "rules" ]) onBookings
            let back, toBookings = State.update (State.UrlChanged [ "ledger" ]) onRules
            Expect.equal onRules.CurrentPage LedgerRules "Tab Regeln"
            Expect.equal back.Ledger ledger "Kassenbuch unverändert"
            Expect.isEmpty (dispatched toBookings |> List.filter (function State.LedgerMsg _ -> true | _ -> false)) "kein Neuladen"
            Expect.contains (dispatched toRules) (State.RulesMsg LoadRules) "Regeln laden"
            Expect.contains (dispatched toBookings) (State.RulesMsg RulesTabLeft) "Formular zu"
        }
        test "Ohne geladene Liste lädt der Wechsel zu Buchungen das Kassenbuch" {
            let _, cmd = State.update (State.UrlChanged [ "ledger" ]) (rootModel LedgerRules)
            Expect.contains (dispatched cmd) (State.LedgerMsg Components.Ledger.Types.LoadAccounts) "lädt"
        }
        // Review-Fund: nach einem Fehler gab es kein Neuladen; „Erneut versuchen“ (dieselbe Nachricht) lädt neu.
        // ynab-sync-t62zr: ohne YNAB stand vorher ein Fehler mit Grund da, jetzt laden die Kategorien aus BB.
        // budgeting-rfa0h: jedes Laden liest neu, ein vorhandener Stand bleibt dabei stehen (statt einmal je Sitzung).
        test "Die Kategorien laden bei jedem Aufruf neu, ein vorhandener Stand bleibt stehen, auch ohne YNAB" {
            let withBudget =
                { HasToken = true; DefaultBudgetId = Some (YnabBudgetId "budget"); DefaultAccountId = None; QuickAddAccountId = None }
            let settingsOf ynab : AppSettingsView =
                { Comdirect = None; Ynab = ynab; Sync = { DaysToFetch = 30; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 360 }; Ing = None; WithoutYnabSince = None }
            let onRules (settings: RemoteData<AppSettingsView>) (categories: RemoteData<YnabCategory list>) =
                let root = rootModel LedgerRules
                { root with Settings = { root.Settings with Settings = settings }; Rules = { root.Rules with Categories = categories } }
            let load model = State.update (State.RulesMsg LoadCategories) model
            for categories in [ NotAsked; Failure "weg" ] do
                let loading, cmd = load (onRules (Success (settingsOf (Some withBudget))) categories)
                Expect.equal loading.Rules.Categories Loading $"lädt aus %A{categories}"
                Expect.isNonEmpty cmd "Aufruf"
            for categories, shownWhileLoading in [ Loading, Loading; Success [], Success [] ] do
                let model = onRules (Success (settingsOf (Some withBudget))) categories
                let again, cmd = load model
                Expect.equal again.Rules.Categories shownWhileLoading $"Anzeige beim Neu-Lesen aus %A{categories}"
                Expect.equal again.Rules.CategoriesGeneration (model.Rules.CategoriesGeneration + 1) "neuer Abruf"
                Expect.isNonEmpty cmd "Aufruf"
            let noYnab, cmd = load (onRules (Success (settingsOf None)) NotAsked)
            // Dass dabei getCategories genau einmal läuft, prüft LedgerCategoriesAwaitSettingsTests.
            Expect.equal noYnab.Rules.Categories Loading "ohne YNAB lädt es"
            let noSettings, cmd = load (onRules (Failure "x") NotAsked)
            Expect.isTrue (RemoteData.isFailure noSettings.Rules.Categories) "ohne Settings ein Fehler"
            Expect.contains (dispatched cmd) (State.SettingsMsg Components.Settings.Types.LoadSettings) "Settings neu"
        }
        // categorization-t6j00 (R3): eine gelöschte Regel meldet der Root nicht mehr, die Zeile steht im Tab.
        test "Eine gelöschte Regel meldet der Root nicht, die Zeile „gelöscht“ steht im Tab" {
            let model = { rootModel LedgerRules with Rules = steps [ RuleChosen r2.Id; DeleteRequested ] shown }
            let after, cmd = State.update (State.RulesMsg (RuleDeleted (r2, 1, Ok ()))) model
            Expect.isEmpty (dispatched cmd) "keine Meldung"
            Expect.isNone after.Feedback "Meldungsplatz leer"
            Expect.equal (after.Rules.Removed |> Option.map (fun r -> r.Phase)) (Some Removed) "Zeile im Tab"
        }
        test "Eine Meldung des Tabs geht als Aktion und Detail an den Meldungsplatz" {
            let model = { rootModel Page.Ledger with Rules = fromEntryForm }
            let saving, _ = State.update (State.RulesMsg (CreateRequested InSheet)) model
            let created = { rule 9 true with Name = "Rewe" }
            let _, cmd = State.update (State.RulesMsg (RuleCreated (InSheet, FromEntry entryOfForm, requestOf saving.Rules, Ok created))) saving
            match dispatched cmd with
            | [ State.ShowFeedback message ] ->
                Expect.equal (message.Tone, message.Action, message.Detail, message.Act) (FeedbackOk, "Regel angelegt", Some "Rewe", None) "Meldung"
                Expect.equal (FeedbackSlot.toastText message) "Regel angelegt · Rewe" "PC-Toast"
            | other -> failtest $"%A{other}"
        }
    ]

// ledger-hg5m5: das Formular aus einer Buchung. Es ist das Formular des Tabs, vorbelegt aus der Buchung, und führt nach
// Anlegen oder Abbrechen zur Buchung zurück.
[<Tests>]
let entryFormTests =
    let entryId = Guid.Parse "0195f700-0000-7000-8000-000000000001"
    let fromEntry = step (EntryRuleRequested (entryId, " Rewe ", "", Some r1.CategoryId)) shown
    testList "Regeln: Formular aus einer Buchung" [
        test "Die Vorbelegung ist Name und Muster Payee, Enthält, in Payee, Kategorie der Buchung" {
            let panel = panelOf fromEntry
            Expect.equal panel.Editor NewRule "neue Regel"
            Expect.equal panel.Origin (FromEntry entryId) "aus der Buchung"
            Expect.equal
                panel.Draft
                { RuleDraft.empty with Name = "Rewe"; Pattern = "Rewe"; PatternType = Contains; TargetField = Payee; CategoryId = Some r1.CategoryId }
                "vorbelegt"
            let withoutCategory = panelOf (step (EntryRuleRequested (entryId, "Rewe", "", None)) shown)
            Expect.isNone withoutCategory.Draft.CategoryId "Dann Kategorie leer"
        }
        test "Dieselbe Buchung noch einmal lässt den Entwurf stehen" {
            let typed = steps [ NameEntered "Rewe Markt"; EntryRuleRequested (entryId, "Rewe", "", Some r1.CategoryId) ] fromEntry
            Expect.equal (panelOf typed).Draft.Name "Rewe Markt" "Eingabe bleibt"
        }
        // GIVEN das vorbelegte Formular WHEN Roman „Regel anlegen“ drückt und der Server die Regel anlegt THEN meldet
        // der Toast „Regel angelegt“, die Regel steht am Ende, und das Formular schließt (zurück zur Buchung, auch am
        // PC). Bug categorization-m47g8: sie stand vorn.
        // categorization-t6j00: die Regel ist dort nicht zu sehen, also meldet es der Meldungsplatz der Seite mit dem
        // Namen der Regel; sie leuchtet nicht.
        test "Nach dem Anlegen steht die Regel am Ende, das Formular schließt in jeder Hülle, die Seite meldet es" {
            let created = { rule 9 true with Name = "Rewe" }
            for shell in [ InPanel; InSheet ] do
                let saving = step (CreateRequested shell) fromEntry
                let after, _, ext = update (RuleCreated (shell, FromEntry entryId, requestOf saving, Ok created)) saving
                Expect.equal (ids after) [ r1.Id; r2.Id; r3.Id; created.Id ] $"am Ende ({shell})"
                Expect.isNone after.Panel $"zurück zur Buchung ({shell})"
                Expect.equal ext (ShowFeedback (FeedbackOk, "Regel angelegt", Some "Rewe")) "Meldungsplatz"
                Expect.isNone after.Flashed "leuchtet nicht"
        }
        test "Das Anlegen trägt die Herkunft des Formulars mit" {
            let saving, cmd, _ = update (CreateRequested InSheet) fromEntry
            Expect.isNonEmpty cmd "createRule"
            Expect.isTrue (SaveState.isSaving (panelOf saving).Save) "läuft"
            Expect.equal (panelOf saving).Origin (FromEntry entryId) "aus der Buchung"
        }
        test "Abbrechen führt zur Buchung zurück, ohne Aufruf" {
            let closed, cmd, _ = update PanelClosed fromEntry
            Expect.isNone closed.Panel "zu"
            Expect.isEmpty cmd "kein Aufruf"
        }
        test "Das Formular folgt seiner Buchung: eine andere oder keine schließt es, das Formular des Tabs bleibt" {
            Expect.equal (followEntry (Some entryId) fromEntry) fromEntry "dieselbe Buchung"
            Expect.isNone (followEntry (Some (Guid.NewGuid())) fromEntry).Panel "andere Buchung"
            Expect.isNone (followEntry None fromEntry).Panel "keine"
            let inTab = step (RuleChosen r1.Id) shown
            Expect.equal (followEntry None inTab) inTab "Tab unberührt"
        }
        test "Der Root öffnet das Formular aus dem Kassenbuch und lädt die Kategorien" {
            let model = rootModel Page.Ledger
            let ledgerEntry : LedgerEntryView =
                { Id = entryId; AccountId = Guid.NewGuid(); Date = DateTime.Today; Amount = { Amount = -10m; Currency = "EUR" }
                  Payee = Some "Rewe"; Memo = Some "Kartenzahlung"; CategoryName = None; CategoryId = None; CategoryGroupName = None
                  Reconciled = false; SplitCategoryGroupNames = Map.empty; Splits = []; Origin = MirroredFromYnab
                  Removal = None; NeedsReview = false; Flag = NoFlag; IsTransfer = false; TransferAccountId = None
                  ReviewMarkWriteBackFailure = None; CategorizationWriteBackFailure = None; FlagWriteBackFailure = None
                  MemoWriteBackFailure = None; AmountWriteBackFailure = None; AmountLockReason = None
                  PayeeWriteBackFailure = None; LinkedToYnab = true; AwaitsYnab = false; PushToYnabFailure = None; SplitLocks = None
                  ExternalLinks = []; PossibleDuplicate = None; CategoryFromOrderId = false; ReplacedCounterpartDate = None }
            let withDetail = { model with Ledger = { model.Ledger with DetailFor = Some ledgerEntry } }
            let _, cmd = State.update (State.LedgerMsg (Components.Ledger.Types.RuleFromEntryRequested entryId)) withDetail
            let sent = dispatched cmd
            Expect.contains sent (State.RulesMsg (EntryRuleRequested (entryId, "Rewe", "Kartenzahlung", None))) "Formular"
            Expect.contains sent (State.RulesMsg LoadCategories) "Kategorien"
            // Schließt das Kassenbuch das Detail, schließt das Formular mit; ein Seitenwechsel ebenso.
            let opened = { withDetail with Rules = fromEntry }
            let closed, _ = State.update (State.LedgerMsg Components.Ledger.Types.CloseDetail) opened
            Expect.isNone closed.Rules.Panel "Detail zu"
            let kept, _ = State.update (State.LedgerMsg Components.Ledger.Types.RuleOfferDismissed) opened
            Expect.isSome kept.Rules.Panel "Detail offen: bleibt"
            let left, _ = State.update (State.UrlChanged [ "budget" ]) opened
            Expect.isNone left.Rules.Panel "Seite verlassen"
        }
        // Auf der Karte des Durchgehens ist das Detail zu (`DetailShown = false`), die Karte steht aber in `DetailFor`.
        // GIVEN die zweite Karte WHEN Roman „Regel anlegen“ tippt THEN öffnet das Formular und bleibt offen; nach
        // Anlegen oder Abbrechen ist es zu und dieselbe Karte steht da (Stelle, Schlange und Buchung unverändert).
        test "Auf der Karte des Durchgehens öffnet das Formular und führt danach zur selben Karte zurück" {
            let entryOf (n: int) : LedgerEntryView =
                { Id = Guid.Parse $"0195f710-0000-7000-8000-{n:D12}"; AccountId = Guid.NewGuid(); Date = DateTime.Today
                  Amount = { Amount = -10m; Currency = "EUR" }; Payee = Some $"Payee {n}"; Memo = None
                  CategoryName = Some "Kategorie 1"; CategoryId = Some (let (YnabCategoryId g) = r1.CategoryId in g)
                  CategoryGroupName = Some "Alltag"
                  Reconciled = false; SplitCategoryGroupNames = Map.empty; Splits = []; Origin = MirroredFromYnab
                  Removal = None; NeedsReview = true; Flag = NoFlag; IsTransfer = false; TransferAccountId = None
                  ReviewMarkWriteBackFailure = None; CategorizationWriteBackFailure = None; FlagWriteBackFailure = None
                  MemoWriteBackFailure = None; AmountWriteBackFailure = None; AmountLockReason = None
                  PayeeWriteBackFailure = None; LinkedToYnab = true; AwaitsYnab = false; PushToYnabFailure = None; SplitLocks = None
                  ExternalLinks = []; PossibleDuplicate = None; CategoryFromOrderId = false; ReplacedCounterpartDate = None }
            let ledgerStep msg model = let m, _, _ = Components.Ledger.State.update msg model in m
            let opened = ledgerStep Components.Ledger.Types.ReviewOpened (fst (Components.Ledger.State.init ()))
            let onSecondCard =
                opened
                |> ledgerStep (Components.Ledger.Types.ReviewQueueLoaded (opened.ReviewGeneration, Ok [ entryOf 1; entryOf 2; entryOf 3 ]))
                |> ledgerStep Components.Ledger.Types.ReviewSkip
            let card = Components.Ledger.Types.reviewCardOf onSecondCard |> Option.get
            Expect.equal card.Id (entryOf 2).Id "zweite Karte"
            Expect.isFalse onSecondCard.Review.Value.DetailShown "Detail zu"
            let root = { rootModel Page.Ledger with Ledger = onSecondCard }
            let requested, cmd = State.update (State.LedgerMsg (Components.Ledger.Types.RuleFromEntryRequested card.Id)) root
            let openMsg = State.RulesMsg (EntryRuleRequested (card.Id, "Payee 2", "", Some r1.CategoryId))
            Expect.contains (dispatched cmd) openMsg "Formular angefordert"
            let withForm, _ = State.update openMsg requested
            Expect.equal (entryFormFor withForm.Rules) (Some card.Id) "Formular offen über der Karte"
            let sameCard (model: State.Model) (label: string) =
                Expect.equal model.Ledger.Review.Value.Index onSecondCard.Review.Value.Index $"Stelle ({label})"
                Expect.equal model.Ledger.Review.Value.Queue onSecondCard.Review.Value.Queue $"Schlange ({label})"
                Expect.equal (model.Ledger.DetailFor |> Option.map (fun d -> d.Id)) (Some card.Id) $"Buchung ({label})"
            sameCard withForm "offen"
            // Jede Nachricht des Kassenbuchs prüft, ob das Formular seiner Buchung folgt; die Karte gilt als gezeigt.
            let afterLedgerMsg, _ = State.update (State.LedgerMsg Components.Ledger.Types.RuleOfferDismissed) withForm
            Expect.equal (entryFormFor afterLedgerMsg.Rules) (Some card.Id) "bleibt offen über der Karte"
            let saving, _ = State.update (State.RulesMsg (CreateRequested InSheet)) withForm
            let created = { rule 9 true with Name = "Payee 2" }
            let afterCreate, _ = State.update (State.RulesMsg (RuleCreated (InSheet, FromEntry card.Id, requestOf saving.Rules, Ok created))) saving
            Expect.isNone afterCreate.Rules.Panel "nach dem Anlegen zu"
            sameCard afterCreate "angelegt"
            let afterClose, _ = State.update (State.RulesMsg PanelClosed) withForm
            Expect.isNone afterClose.Rules.Panel "nach Abbrechen zu"
            sameCard afterClose "abgebrochen"
        }
        // Review-Fund ledger-hg5m5: die Bedingung stand als Logik im View (`content`).
        test "Der Tab Regeln zeigt ein Formular aus einer Buchung nicht, sein eigenes Formular schon" {
            Expect.isNone (forTab fromEntry).Panel "aus der Buchung"
            let inTab = step (RuleChosen r1.Id) shown
            Expect.equal (forTab inTab) inTab "Formular des Tabs"
        }
    ]

// categorization-enp54 (Bug): seit dem Umbau auf den Tab „Regeln“ (categorization-n3sxw, ledger-hg5m5) prüfte das
// Formular aus einer Buchung das Muster nicht mehr gegen diese Buchung, Roman sah erst beim nächsten Import, ob die
// Regel greift. Jetzt steht unter dem Feld „Muster“ eine eigene Zeile mit dem Urteil, Payee und Memo getrennt.
/// Führt `update` mit einem Ersatz für `testRuleOnEntry` aus, lässt das Cmd ablaufen und gibt die Argumente der Aufrufe
/// zurück (jeder antwortet sofort mit „greift“).
let private entryCallsOf (msg: Msg) (model: Model) =
    let calls = System.Collections.Concurrent.ConcurrentQueue<string * PatternType * TargetField * string * string>()
    let ports = { livePorts with TestOnEntry = fun args -> async { calls.Enqueue args; return Ok true } }
    let _, cmd, _ = updateWith ports msg model
    let answered = new System.Collections.Concurrent.BlockingCollection<Msg>()
    cmd |> List.iter (fun effect -> effect answered.Add)
    for _ in cmd do
        let mutable m = Unchecked.defaultof<Msg>
        if not (answered.TryTake(&m, 5000)) then failtest "Aufruf ohne Antwort"
    List.ofSeq calls

[<Tests>]
let entryCheckTests =
    let entryId = Guid.Parse "0195f700-0000-7000-8000-0000000000e1"
    let openMsg = EntryRuleRequested (entryId, " Rewe ", "Kartenzahlung Wochenmarkt", None)
    let opened = step openMsg shown
    let requestA = { Pattern = "Rewe"; PatternType = Contains; TargetField = Payee; Payee = "Rewe"; Memo = "Kartenzahlung Wochenmarkt" }
    let checkOf (model: Model) = (panelOf model).EntryCheck
    let viewOf (model: Model) = entryCheckLine (panelOf model).Draft.Enabled (checkOf model)
    let lineOf (model: Model) = viewOf model |> Option.map (fun view -> view.Line)
    testList "Regeln: Greift auf diese Buchung" [
        // GIVEN eine Buchung mit Payee und Memo WHEN Roman an ihr „Regel anlegen“ tippt THEN prüft das Formular ohne
        // weitere Eingabe das vorbelegte Muster gegen Payee und Memo und zeigt das Urteil (vor dem Fix: keine Zeile).
        test "Beim Öffnen aus einer Buchung läuft die Prüfung gegen Payee und Memo, ihr Urteil steht in der Zeile" {
            Expect.equal (checkOf opened) (CheckingEntry (requestA, None)) "läuft"
            Expect.equal (entryCallsOf openMsg shown) [ ("Rewe", Contains, Payee, "Rewe", "Kartenzahlung Wochenmarkt") ] "Anfrage geht hinaus"
            Expect.equal (lineOf opened) (Some (HintLine "Wird geprüft…")) "währenddessen"
            Expect.equal (lineOf (step (EntryTested (requestA, Ok true)) opened)) (Some (MatchLine "Greift auf diese Buchung")) "greift"
            Expect.equal (lineOf (step (EntryTested (requestA, Ok false)) opened)) (Some (NoMatchLine "Greift nicht auf diese Buchung")) "greift nicht"
        }
        test "Das Feld Muster testen bleibt beim Öffnen leer und prüft weiter nur seinen eigenen Text" {
            let panel = panelOf opened
            Expect.equal panel.Draft.TestInput "" "leer"
            Expect.equal panel.Test NothingToTest "kein Muster-Test"
            let typed = step (TestInputEntered "REWE Markt") opened
            Expect.equal (panelOf typed).Test (Testing { Pattern = "Rewe"; PatternType = Contains; TargetField = Payee; Input = "REWE Markt" }) "eigener Text"
            Expect.equal (checkOf typed) (CheckingEntry (requestA, None)) "die Zeile bleibt bei derselben Anfrage"
        }
        test "Nach jeder Änderung an Muster, Wenn oder Suchen in prüft die Zeile neu" {
            for change, expected in
                [ PatternEntered "Wochenmarkt", { requestA with Pattern = "Wochenmarkt" }
                  PatternTypeChosen Exact, { requestA with PatternType = Exact }
                  TargetFieldChosen Memo, { requestA with TargetField = Memo } ] do
                let answered = step (EntryTested (requestA, Ok true)) opened
                let changed, cmd, _ = update change answered
                Expect.equal (checkOf changed) (CheckingEntry (expected, Some Matches)) $"%A{change}"
                Expect.isNonEmpty cmd $"Anfrage nach %A{change}"
            let _, cmd, _ = update (NameEntered "Rewe Markt") (step (EntryTested (requestA, Ok true)) opened)
            Expect.isEmpty cmd "der Name prüft nicht"
        }
        // Zwei Anfragen, die Antworten kommen umgekehrt an: die ältere überschreibt das neuere Urteil nicht.
        test "Eine veraltete Antwort überschreibt nie ein neueres Urteil" {
            let requestB = { requestA with Pattern = "Wochenmarkt" }
            let changed = step (PatternEntered "Wochenmarkt") opened
            for late in [ EntryTested (requestA, Ok true); EntryTested (requestA, Error (RulesError.InvalidPattern ("Rewe", "x"))); EntryTestLost requestA ] do
                let after = steps [ EntryTested (requestB, Ok false); late ] changed
                Expect.equal (checkOf after) (EntryChecked (requestB, NoMatch)) $"neueres Urteil bleibt nach %A{late}"
                Expect.equal (checkOf (step late changed)) (CheckingEntry (requestB, None)) $"späte Antwort zählt nicht vor der neuen (%A{late})"
        }
        test "Ein ungültiges Muster und ein Netzfehler ergeben kein greift nicht, sondern die Texte des Muster-Tests" {
            let invalid = step (EntryTested (requestA, Error (RulesError.InvalidPattern ("Rewe", "kaputt")))) opened
            Expect.equal (lineOf invalid) (Some (FaultLine "Ungültiges Muster 'Rewe': kaputt")) "Grund"
            Expect.equal (lineOf (step (EntryTestLost requestA) opened)) (Some (FaultLine ruleTestLostText)) "Netzfehler"
            let failed = step (EntryTested (requestA, Error (RulesError.DatabaseError ("test", "weg")))) opened
            Expect.equal (lineOf failed) (Some (FaultLine "Muster konnte nicht geprüft werden: Datenbankfehler bei test: weg")) "Serverfehler"
            // Wie beim Muster-Test: nach einem Netzfehler prüft dieselbe Eingabe neu.
            let _, cmd, _ = update (PatternEntered "Rewe") (step (EntryTestLost requestA) opened)
            Expect.isNonEmpty cmd "neu geprüft"
        }
        // Schutz gegen doppelte Anfragen in `recheckEntry`: dieselbe Eingabe fragt nach einem Urteil und während einer
        // laufenden Prüfung nicht noch einmal, nach einem Serverfehler schon.
        test "Dieselbe Eingabe fragt nach einem Urteil nicht noch einmal" {
            for answer in [ EntryTested (requestA, Ok true); EntryTested (requestA, Ok false)
                            EntryTested (requestA, Error (RulesError.InvalidPattern ("Rewe", "kaputt"))) ] do
                let answered = step answer opened
                let after, cmd, _ = update (PatternEntered "Rewe") answered
                Expect.isEmpty cmd $"keine Anfrage nach %A{answer}"
                Expect.equal (checkOf after) (checkOf answered) "Urteil bleibt"
        }
        test "Dieselbe Eingabe prüft nach einem Serverfehler neu" {
            let failed = step (EntryTested (requestA, Error (RulesError.DatabaseError ("test", "weg")))) opened
            let after, cmd, _ = update (PatternEntered "Rewe") failed
            Expect.isNonEmpty cmd "neu geprüft"
            Expect.equal (checkOf after) (CheckingEntry (requestA, None)) "läuft"
        }
        test "Während einer Prüfung schickt dieselbe Eingabe keine zweite Anfrage" {
            let after, cmd, _ = update (PatternEntered "Rewe") opened
            Expect.isEmpty cmd "keine zweite Anfrage"
            Expect.equal (checkOf after) (CheckingEntry (requestA, None)) "läuft weiter"
        }
        // Review-Fund (categorization-enp54): ein zweites „Regel anlegen“ an derselben Buchung ließ nach einem Netz- oder
        // Serverfehler den Fehler stehen und prüfte nicht neu. Jetzt prüft es neu, der Entwurf bleibt; nach einem Urteil
        // über dieselbe Eingabe geht keine Anfrage hinaus.
        test "Erneutes Regel anlegen an derselben Buchung prüft nach einem Fehler neu, nach einem Urteil nicht" {
            let again = EntryRuleRequested (entryId, " Rewe ", "Kartenzahlung Wochenmarkt", None)
            for answer in [ EntryTestLost requestA; EntryTested (requestA, Error (RulesError.DatabaseError ("test", "weg"))) ] do
                let failed = steps [ answer; NameEntered "Rewe Markt" ] opened
                let after, cmd, _ = update again failed
                Expect.isNonEmpty cmd $"neu geprüft nach %A{answer}"
                Expect.equal (checkOf after) (CheckingEntry (requestA, None)) "läuft"
                Expect.equal (panelOf after).Draft.Name "Rewe Markt" "Entwurf bleibt"
            for answer in [ EntryTested (requestA, Ok true); EntryTested (requestA, Ok false)
                            EntryTested (requestA, Error (RulesError.InvalidPattern ("Rewe", "kaputt"))) ] do
                let _, cmd, _ = update again (step answer opened)
                Expect.isEmpty cmd $"keine Anfrage nach %A{answer}"
        }
        // Entscheidung Roman (2026-12-14): bei einer neuen Prüfung blinkte die Zeile auf „Wird geprüft…“ und zurück.
        // Jetzt bleibt das letzte Urteil gedämpft stehen.
        test "Während einer neuen Prüfung steht das letzte Urteil gedämpft, Wird geprüft nur ohne Urteil" {
            Expect.equal (viewOf opened) (Some { Line = HintLine "Wird geprüft…"; Dimmed = false }) "noch kein Urteil"
            for answer, expected in
                [ Ok true, MatchLine "Greift auf diese Buchung"
                  Ok false, NoMatchLine "Greift nicht auf diese Buchung" ] do
                let answered = step (EntryTested (requestA, answer)) opened
                Expect.equal (viewOf answered) (Some { Line = expected; Dimmed = false }) $"Urteil %A{answer}"
                let rechecking = steps [ PatternEntered "Wochenmarkt"; PatternEntered "Kartenzahlung" ] answered
                Expect.equal (viewOf rechecking) (Some { Line = expected; Dimmed = true }) $"gedämpft nach %A{answer}"
                let requestC = { requestA with Pattern = "Kartenzahlung" }
                Expect.equal (viewOf (step (EntryTested (requestC, Ok false)) rechecking))
                             (Some { Line = NoMatchLine "Greift nicht auf diese Buchung"; Dimmed = false }) "neues Urteil"
            // Ein Fehler ist kein Urteil: danach steht während der Prüfung „Wird geprüft…“.
            let afterFault = steps [ EntryTestLost requestA; PatternEntered "Wochenmarkt" ] opened
            Expect.equal (viewOf afterFault) (Some { Line = HintLine "Wird geprüft…"; Dimmed = false }) "nach Netzfehler"
        }
        // Entscheidung Roman (2026-12-14): ist „Regel aktiv“ aus, bleibt das Urteil mit Zusatz stehen. Grün nur, wenn die
        // Regel beim Import auch greift.
        test "Ist die Regel aus, steht das Urteil mit dem Zusatz Regel ist aus, ohne Grün und ohne neue Anfrage" {
            for answer, expected in
                [ Ok true, InactiveMatchLine "Greift auf diese Buchung, Regel ist aus"
                  Ok false, NoMatchLine "Greift nicht auf diese Buchung, Regel ist aus" ] do
                let answered = step (EntryTested (requestA, answer)) opened
                let off, cmd, _ = update (EnabledSwitched false) answered
                Expect.isEmpty cmd "der Schalter fragt nicht"
                Expect.equal (checkOf off) (checkOf answered) "Urteil bleibt"
                Expect.equal (lineOf off) (Some expected) $"%A{answer}"
                Expect.equal (lineOf (step (EnabledSwitched true) off)) (lineOf answered) "wieder an"
            let invalid = steps [ EntryTested (requestA, Error (RulesError.InvalidPattern ("Rewe", "kaputt"))); EnabledSwitched false ] opened
            Expect.equal (lineOf invalid) (Some (FaultLine "Ungültiges Muster 'Rewe': kaputt")) "ein Fehler bleibt ohne Zusatz"
        }
        test "Ohne Muster gibt es keine Zeile, ohne Payee und Memo auch nicht" {
            Expect.isNone (lineOf (step (PatternEntered " ") opened)) "kein Muster"
            let empty, cmd, _ = update (EntryRuleRequested (entryId, "", "", None)) shown
            Expect.equal (checkOf empty) NoEntryCheck "weder Payee noch Memo"
            Expect.isEmpty cmd "keine Anfrage"
            Expect.equal (checkOf (step (PatternEntered "x") empty)) NoEntryCheck "auch mit Muster nicht"
            let memoOnly = step (EntryRuleRequested (entryId, "", "Miete", None)) shown
            Expect.equal (checkOf (step (PatternEntered "miete") memoOnly))
                         (CheckingEntry ({ Pattern = "miete"; PatternType = Contains; TargetField = Payee; Payee = ""; Memo = "Miete" }, None))
                         "nur Memo"
        }
        test "Im Tab Regeln erscheint die Zeile nicht" {
            for opening in [ NewRuleRequested; RuleChosen r1.Id ] do
                let typed = steps [ opening; PatternEntered "rewe"; TargetFieldChosen Memo ] shown
                Expect.equal (checkOf typed) NoEntryCheck $"%A{opening}"
                Expect.isNone (lineOf typed) "keine Zeile"
        }
        test "Speichern geht auch, wenn die Regel die Buchung nicht trifft" {
            let notMatching =
                steps [ CategoryChosen (Some r1.CategoryId); EntryTested (requestA, Ok false) ] opened
            Expect.equal (checkOf notMatching) (EntryChecked (requestA, NoMatch)) "greift nicht"
            Expect.equal (panelOf (step (CreateRequested InSheet) notMatching)).Save (Saving 1) "speichert"
        }
    ]
