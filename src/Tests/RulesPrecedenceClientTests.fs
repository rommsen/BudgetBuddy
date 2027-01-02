module Tests.RulesPrecedenceClientTests

// categorization-k57rh: Betrag, Vorrang, letzte Treffer und die Frage beim Speichern im Regel-Formular, über das echte `update`.
// Die Antworten des Servers folgen `Server.Rules.CommandHandlers` (RuleCommandHandlerTests): `PrecedenceUndecided` nennt
// nur die Paare, zu denen keine Antwort mitkam.

open System
open Expecto
open Shared.Domain
open Types
open Components.Rules.Types
open Components.Rules.State
open Components.Rules.View

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private categoryId (n: int) = YnabCategoryId (Guid($"10000000-0000-0000-0000-{n:D12}"))

let private rule (n: int) (name: string) (pattern: string) (inCategory: int) : Rule =
    { Id = RuleId (Guid($"00000000-0000-0000-0000-{n:D12}"))
      Name = name; Pattern = pattern; PatternType = Contains; TargetField = Combined
      CategoryId = categoryId inCategory; CategoryName = $"Alt {inCategory}"; PayeeOverride = None; Amount = None; Enabled = true
      CreatedAt = DateTime(2026, 1, 1); UpdatedAt = DateTime(2026, 1, 1) }

let private garden = rule 1 "Baumarkt" "baumarkt" 1
let private market = rule 2 "Markt" "markt" 2
let private cinema = rule 3 "Ärzte am Markt" "am markt" 3

let private collision (other: Rule) : RuleCollision =
    { RuleId = other.Id; RuleName = other.Name; CategoryId = other.CategoryId; CategoryName = other.CategoryName
      SharedEntries = 4; LatestPayee = Some "Baumarkt Nord"; LatestDate = DateTime(2026, 12, 12) }

let private page : Model =
    { fst (init ()) with
        Rules = Success [ garden; market; cinema ]
        LoadVersion = 1
        Categories =
            Success [ for n, name in [ 1, "Haus & Garten"; 2, "Essen"; 3, "Kultur" ] -> { Id = categoryId n; Name = name; GroupName = "Alltag"; Available = None } ]
        Hits = Success { CountedSince = None; Rules = [] } }

let private step (msg: Msg) (model: Model) : Model = let m, _, _ = update msg model in m
let private steps (msgs: Msg list) (model: Model) = msgs |> List.fold (fun m msg -> step msg m) model
let private panelOf (model: Model) = model.Panel |> Option.defaultWith (fun () -> failtest "kein Panel")
let private requestOf (model: Model) =
    match (panelOf model).Save with
    | Saving request -> request
    | other -> failtest $"kein Speichern läuft: %A{other}"
/// Die Zeilen „Vorrang“ im offenen Formular.
let private linesOf (model: Model) =
    precedenceLines model (panelOf model)
    |> List.map (fun line ->
        {| Against = line.Other.Id; RuleName = line.Other.Name; CategoryName = line.Other.CategoryName
           Wins = (line.Outcome = PrecedenceOutcome.Wins); ByAmount = line.ByAmount |})
let private undecided (others: Rule list) = Error (RulesError.PrecedenceUndecided (others |> List.map collision))
let private wins (other: Rule) = { Against = other.Id; Outcome = PrecedenceOutcome.Wins }
let private loses (other: Rule) = { Against = other.Id; Outcome = PrecedenceOutcome.Loses }

let private entryId = Guid.Parse "0195f700-0000-7000-8000-0000000000c1"
let private subject (amount: decimal) : RuleSubject = { Payee = "Appshop"; Memo = "Abo"; Amount = eur amount }
let private fromEntryOf (amount: decimal) = step (EntryRuleRequested (entryId, subject amount, Some (categoryId 1))) page
let private newDraft = [ NewRuleRequested; PatternEntered "baumarkt"; CategoryChosen (Some (categoryId 1)) ]

/// Was beim Speichern hinausgeht: das Argument von `createRule` bzw. `updateRule`. `None` ohne Aufruf.
let private sentBy (msg: Msg) (model: Model) : Choice<NewRule, RuleChange> option =
    let sent = new System.Collections.Concurrent.BlockingCollection<Choice<NewRule, RuleChange>>()
    let answer = RulesError.DatabaseError ("test", "weg")
    let mutable revealed = false
    let ports =
        { livePorts with
            RevealField = fun _ _ -> revealed <- true
            Create = fun rule -> async { sent.Add (Choice1Of2 rule); return Error answer }
            Change = fun change -> async { sent.Add (Choice2Of2 change); return Error answer } }
    let _, cmd, _ = updateWith ports msg model
    if List.isEmpty cmd then None
    else
        cmd |> List.iter (fun effect -> effect ignore)
        let mutable found = Unchecked.defaultof<_>
        // Ein abgelehntes Feld holt nur der Blick ins Bild, ein Aufruf geht nicht hinaus.
        if revealed then None
        elif sent.TryTake(&found, 5000) then Some found
        else failtest "Aufruf fehlt"

let private createdBy model =
    match sentBy (CreateRequested InPanel) model with
    | Some (Choice1Of2 rule) -> rule
    | other -> failtest $"kein Anlegen: %A{other}"
let private changedBy model =
    match sentBy (ChangeRequested InPanel) model with
    | Some (Choice2Of2 change) -> change
    | other -> failtest $"kein Ändern: %A{other}"

[<Tests>]
let amountTests =
    testList "Regeln: Betrag" [
        test "Leer heißt jeder, Komma und Punkt gelten, ein Komma am Ende stört nicht" {
            for text, expected in [ "", None; "  ", None; "8,99", Some 8.99m; "8.99", Some 8.99m; " 8 ", Some 8m; "8,", Some 8m; "1000000", Some 1000000m ] do
                Expect.equal (ruleAmountOf { RuleDraft.empty with AmountText = text }) (Ok (expected |> Option.map eur)) $"»{text}«"
        }
        test "Unlesbar, null und zu groß gelten nicht, mit Grund" {
            for text, reason in
                [ "abc", amountUnreadableText
                  "8,999", amountUnreadableText
                  ",", amountUnreadableText
                  "0", "Der Betrag der Regel muss größer als 0 sein"
                  "1000000,01", "Der Betrag der Regel geht höchstens bis 1.000.000,00 €" ] do
                Expect.equal (ruleAmountOf { RuleDraft.empty with AmountText = text }) (Error reason) $"»{text}«"
        }
        test "Das Feld nimmt kein Vorzeichen an" {
            Expect.equal (panelOf (steps [ NewRuleRequested; AmountEntered "-8,99" ] page)).Draft.AmountText "8,99" "minus"
            Expect.equal (panelOf (steps [ NewRuleRequested; AmountEntered "+8" ] page)).Draft.AmountText "8" "plus"
        }
        // GIVEN ein Betrag, den BB nicht liest WHEN Roman speichert THEN geht nichts hinaus, der Grund steht am Feld und
        // geht mit der nächsten Eingabe weg.
        test "Ein ungültiger Betrag steht beim Speichern am Feld, ohne Aufruf" {
            for save, opening in [ CreateRequested InPanel, newDraft; ChangeRequested InPanel, [ RuleChosen garden.Id ] ] do
                let filled = steps (opening @ [ AmountEntered "abc" ]) page
                Expect.isNone (sentBy save filled) "kein Aufruf"
                let rejected = step save filled
                Expect.equal (panelOf rejected).Save (SaveFailed (AmountRejected amountUnreadableText)) "am Feld"
                Expect.equal (panelOf (step (AmountEntered "8") rejected)).Save NotSaving "weg"
        }
        // Review zu categorization-k57rh: Der Knopf liegt am Handy fest im Fuß, der Fehler am Feld stand außerhalb des Bilds.
        test "Ein abgelehnter Betrag und ein abgelehntes Muster holen ihr Feld ins Bild, ein Fehler ohne Feld nicht" {
            let revealedBy (msg: Msg) (model: Model) =
                let mutable revealed = []
                let _, cmd, _ = updateWith { livePorts with RevealField = fun _ errorId -> revealed <- errorId :: revealed } msg model
                cmd |> List.iter (fun effect -> effect ignore)
                revealed
            Expect.equal (revealedBy (CreateRequested InSheet) (steps (newDraft @ [ AmountEntered "abc" ]) page)) [ "rule-amount-error" ] "Betrag"
            let saving = step (CreateRequested InSheet) (steps newDraft page)
            let answered error = RuleCreated (InSheet, FromRulesPage, requestOf saving, [], Error error)
            Expect.equal (revealedBy (answered (RulesError.InvalidPattern ("(", "Klammer"))) saving) [ "rule-pattern-error" ] "Muster"
            Expect.isEmpty (revealedBy (answered (RulesError.DatabaseError ("create", "weg"))) saving) "ohne Feld"
        }
        // GIVEN 8,99 € gespeichert WHEN Roman 9,49 speichert, die Antwort verloren geht und er auf 8,99 zurückgeht THEN geht 8,99
        // hinaus: der Server kann inzwischen 9,49 haben (Review zu categorization-k57rh).
        test "Der Betrag geht beim Anlegen mit, beim Ändern immer als gesetzt oder entfernt, auch unverändert" {
            Expect.equal (createdBy (steps (newDraft @ [ AmountEntered "8,99" ]) page)).Amount (Some (eur 8.99m)) "Anlegen"
            Expect.isNone (createdBy (steps newDraft page)).Amount "jeder"
            let paid = { garden with Amount = Some (eur 8.99m) }
            let editing (from: Rule) text = steps [ RuleChosen from.Id; AmountEntered text ] { page with Rules = Success [ from; market ] }
            Expect.equal (panelOf (step (RuleChosen paid.Id) { page with Rules = Success [ paid ] })).Draft.AmountText "8,99" "im Feld"
            for from, text, expected in
                [ paid, "8,99", RuleAmountChange.Set (eur 8.99m)
                  paid, "9,49", RuleAmountChange.Set (eur 9.49m)
                  paid, "", RuleAmountChange.Remove
                  garden, "", RuleAmountChange.Remove
                  garden, "9,49", RuleAmountChange.Set (eur 9.49m) ] do
                Expect.equal (changedBy (editing from text)).Amount expected $"von %A{from.Amount} auf »{text}«"
        }
    ]

[<Tests>]
let entryAmountTests =
    testList "Regeln: Betrag aus einer Buchung" [
        test "Nur bei setzt den Betrag ohne Vorzeichen ein und verschwindet, solange etwas im Feld steht" {
            for amount in [ -8.99m; 8.99m ] do
                let opened = fromEntryOf amount
                Expect.equal (entryAmountOffer (panelOf opened)) (Some (eur 8.99m)) "angeboten"
                let taken = step EntryAmountTaken opened
                Expect.equal (panelOf taken).Draft.AmountText "8,99" "eingesetzt"
                Expect.isNone (entryAmountOffer (panelOf taken)) "weg"
                Expect.isSome (entryAmountOffer (panelOf (step (AmountEntered "") taken))) "leer: wieder da"
            Expect.isNone (entryAmountOffer (panelOf (fromEntryOf 0m))) "eine Buchung über 0 € hat nichts anzubieten"
            Expect.isNone (entryAmountOffer (panelOf (step NewRuleRequested page))) "auf der Seite nicht"
        }
        test "Greift auf diese Buchung prüft den Betrag mit und rechnet bei jeder Änderung neu" {
            let requested (model: Model) =
                match (panelOf model).EntryCheck with
                | CheckingEntry (request, _) | EntryChecked (request, _) -> Some request.RuleAmount
                | NoEntryCheck -> None
            let opened = fromEntryOf -8.99m
            Expect.equal (requested opened) (Some None) "jeder Betrag"
            Expect.equal (requested (step EntryAmountTaken opened)) (Some (Some (eur 8.99m))) "übernommen"
            let _, cmd, _ = update EntryAmountTaken opened
            Expect.isNonEmpty cmd "neue Anfrage"
            Expect.equal (requested (step (AmountEntered "7") opened)) (Some (Some (eur 7m))) "getippt"
            Expect.isNone (requested (step (AmountEntered "abc") opened)) "ohne gültigen Betrag kein Urteil"
        }
        test "Muster testen prüft weiter nur den Text" {
            let typed = steps [ NewRuleRequested; PatternEntered "app"; TestInputEntered "App" ] page
            Expect.equal (panelOf (step (AmountEntered "8") typed)).Test (panelOf typed).Test "dieselbe Anfrage"
        }
    ]

[<Tests>]
let precedenceTests =
    let withPairs pairs = { page with Precedences = pairs }
    testList "Regeln: Vorrang im Formular" [
        test "Je Gegenregel eine Zeile, gewinnt oder verliert, mit dem heutigen Namen der Kategorie, deutsch sortiert" {
            let model = step (RuleChosen garden.Id) (withPairs [ { Winner = garden.Id; Loser = market.Id }; { Winner = cinema.Id; Loser = garden.Id } ])
            Expect.equal
                (linesOf model)
                [ {| Against = cinema.Id; RuleName = "Ärzte am Markt"; CategoryName = "Kultur"; Wins = false; ByAmount = false |}
                  {| Against = market.Id; RuleName = "Markt"; CategoryName = "Essen"; Wins = true; ByAmount = false |} ]
                "beide"
            Expect.isEmpty (linesOf (step (RuleChosen garden.Id) page)) "ohne Gegenregel keine"
            Expect.isEmpty (linesOf (steps newDraft model)) "eine neue Regel hat noch keinen Vorrang"
        }
        test "Entscheidet der Betrag des Entwurfs, steht wegen Betrag da, schon beim Tippen" {
            let same = { market with Pattern = "BAUMARKT" }
            let model = step (RuleChosen garden.Id) { page with Rules = Success [ garden; same ] }
            Expect.isEmpty (linesOf model) "gleiches Muster ohne Betrag entscheidet nichts"
            let typed = step (AmountEntered "8,99") model
            Expect.equal (linesOf typed |> List.map (fun line -> line.Against, line.Wins, line.ByAmount)) [ same.Id, true, true ] "gewinnt"
            let paid = { same with Amount = Some (eur 5m) }
            let other = step (RuleChosen garden.Id) { page with Rules = Success [ garden; paid ] }
            Expect.equal (linesOf other |> List.map (fun line -> line.Against, line.Wins, line.ByAmount)) [ paid.Id, false, true ] "verliert"
            Expect.isEmpty (linesOf (step (PatternEntered "bau") typed)) "anderes Muster"
            Expect.isEmpty (linesOf (step (CategoryChosen (Some same.CategoryId)) typed)) "gleiche Kategorie"
            Expect.isEmpty (linesOf (step (PatternTypeChosen Exact) typed)) "andere Art"
            Expect.isEmpty (linesOf (step (TargetFieldChosen Memo) typed)) "anderes Suchen in"
            let saved = { garden with Amount = Some (eur 8.99m) }
            let unreadable = steps [ RuleChosen saved.Id; AmountEntered "abc" ] { page with Rules = Success [ saved; same ] }
            Expect.equal (linesOf unreadable |> List.map (fun line -> line.Wins, line.ByAmount)) [ true, true ] "ein ungültiger Betrag zählt wie der gespeicherte"
            Expect.equal (panelOf (step (PrecedenceReversed same.Id) typed)).Reversed [] "nichts umzukehren"
        }
        // GIVEN Baumarkt gewinnt gegen Markt WHEN Roman „Umkehren“ und „Speichern“ tippt THEN dreht sich erst der Entwurf, mit dem
        // Speichern geht die Antwort hinaus, und danach gilt sie.
        test "Umkehren ändert nur den Entwurf, gespeichert wird mit Speichern" {
            let start = withPairs [ { Winner = garden.Id; Loser = market.Id } ]
            let reversed = steps [ RuleChosen garden.Id; PrecedenceReversed market.Id ] start
            Expect.equal (linesOf reversed |> List.map (fun line -> line.Wins)) [ false ] "gedreht"
            Expect.equal reversed.Precedences start.Precedences "nicht gespeichert"
            Expect.equal (changedBy reversed).Precedence [ loses market ] "geht mit"
            let twice = step (PrecedenceReversed market.Id) reversed
            Expect.equal (linesOf twice |> List.map (fun line -> line.Wins)) [ true ] "zurück"
            Expect.equal (changedBy twice).Precedence [ wins market ] "die gewünschte Richtung geht mit, auch wenn sie schon gilt"
            let saving = step (ChangeRequested InPanel) reversed
            let saved = step (RuleChanged (InPanel, garden.Id, requestOf saving, [ loses market ], Ok garden)) saving
            Expect.equal saved.Precedences [ { Winner = market.Id; Loser = garden.Id } ] "gilt, nur eine Richtung"
            Expect.equal (linesOf saved |> List.map (fun line -> line.Wins)) [ false ] "im Formular"
            Expect.isEmpty (linesOf (steps [ PanelClosed; RuleChosen garden.Id ] reversed) |> List.filter (fun line -> not line.Wins)) "Schließen verwirft"
        }
        // Bug (Review zu categorization-k57rh): Nach einer verlorenen Antwort galt auf dem Server schon das Umgekehrte. Das zweite
        // „Umkehren“ schickte nichts mit, BB zeigte „Gewinnt gegen“, und in der Datenbank gewann weiter die andere.
        test "Nach einer verlorenen Antwort geht beim Zurückdrehen die gewünschte Richtung mit" {
            let reversed = steps [ RuleChosen garden.Id; PrecedenceReversed market.Id ] (withPairs [ { Winner = garden.Id; Loser = market.Id } ])
            let saving = step (ChangeRequested InPanel) reversed
            let lost = step (RuleChanged (InPanel, garden.Id, requestOf saving, [ loses market ], Error (RulesError.DatabaseError ("update", "keine Verbindung")))) saving
            let back = step (PrecedenceReversed market.Id) lost
            Expect.equal (linesOf back |> List.map (fun line -> line.Wins)) [ true ] "im Formular"
            Expect.equal (changedBy back).Precedence [ wins market ] "und im Aufruf"
        }
        test "Umkehren und eine Antwort nehmen den Fehler des letzten Speicherns weg, die Auswahl der Kategorie nicht" {
            let start = step (RuleChosen garden.Id) (withPairs [ { Winner = garden.Id; Loser = market.Id } ])
            let question = { Collision = collision cinema; Answer = Some PrecedenceOutcome.Wins }
            let failed = { start with Panel = Some { panelOf start with Save = SaveFailed (SaveRejected "weg"); Conflicts = [ question ] } }
            for msg, left in
                [ PrecedenceReversed market.Id, NotSaving
                  ConflictAnswered (cinema.Id, PrecedenceOutcome.Loses), NotSaving
                  CategoryPickerOpened, SaveFailed (SaveRejected "weg") ] do
                Expect.equal (panelOf (step msg failed)).Save left $"%A{msg}"
        }
        test "Eine Zeile Vorrang sagt, wer gewinnt, und warum es nichts umzukehren gibt" {
            for outcome, byAmount, expected in
                [ PrecedenceOutcome.Wins, false, ("Gewinnt gegen", None)
                  PrecedenceOutcome.Loses, false, ("Verliert gegen", None)
                  PrecedenceOutcome.Loses, true, ("Verliert gegen", Some "wegen Betrag") ] do
                Expect.equal (precedenceTexts { Other = market; Outcome = outcome; ByAmount = byAmount }) expected $"%A{outcome}"
        }
        // GIVEN Umkehren gegen Markt WHEN der Server beim Speichern Ärzte als offen meldet und Roman antwortet THEN gehen beide hinaus.
        test "Umkehren überlebt eine Frage zu einer anderen Regel, beide Richtungen gehen mit" {
            let reversed = steps [ RuleChosen garden.Id; PrecedenceReversed market.Id ] (withPairs [ { Winner = garden.Id; Loser = market.Id } ])
            let saving = step (ChangeRequested InPanel) reversed
            let asked = step (RuleChanged (InPanel, garden.Id, requestOf saving, [ loses market ], undecided [ cinema ])) saving
            let answered = step (ConflictAnswered (cinema.Id, PrecedenceOutcome.Wins)) asked
            Expect.equal (changedBy answered).Precedence [ wins cinema; loses market ] "Antwort und Umkehren"
        }
        // Die Antwort des Aufrufs läuft hier wirklich zurück ins `update`, mit den mitgeschickten Antworten.
        test "Nach dem Speichern steht der mitgeschickte Vorrang im Modell, beim Anlegen und beim Ändern" {
            let created = rule 9 "Neu" "baumarkt" 1
            let ports = { livePorts with Create = (fun _ -> async { return Ok created }); Change = (fun _ -> async { return Ok garden }) }
            let question = { Collision = collision market; Answer = Some PrecedenceOutcome.Loses }
            for label, opening, save, saved in
                [ "anlegen", newDraft, CreateRequested InPanel, created; "ändern", [ RuleChosen garden.Id ], ChangeRequested InPanel, garden ] do
                let opened = steps opening page
                let saving, cmd, _ = updateWith ports save { opened with Panel = Some { panelOf opened with Conflicts = [ question ] } }
                let answered = new System.Collections.Concurrent.BlockingCollection<Msg>()
                cmd |> List.iter (fun effect -> effect answered.Add)
                let mutable answer = Unchecked.defaultof<Msg>
                Expect.isTrue (answered.TryTake(&answer, 5000)) $"{label}: Antwort"
                Expect.equal (step answer saving).Precedences [ { Winner = market.Id; Loser = saved.Id } ] label
        }
        // Was im Formular nicht mehr zu sehen ist, speichert es auch nicht.
        test "Umkehren geht nicht mit, wenn danach der Betrag entscheidet oder die Kategorie gleich ist" {
            let twin = { garden with Pattern = market.Pattern }
            let start = { withPairs [ { Winner = garden.Id; Loser = market.Id } ] with Rules = Success [ twin; market; cinema ] }
            let reversed = steps [ RuleChosen garden.Id; PrecedenceReversed market.Id ] start
            Expect.equal (changedBy reversed).Precedence [ loses market ] "allein geht es mit"
            for label, msg in [ "Betrag", AmountEntered "8,99"; "Kategorie", CategoryChosen (Some market.CategoryId) ] do
                Expect.isEmpty (changedBy (step msg reversed)).Precedence label
            let undone = steps [ AmountEntered "8,99"; AmountEntered "" ] reversed
            Expect.equal (changedBy undone).Precedence [ loses market ] "ohne Betrag steht die Zeile wieder gedreht da"
        }
        test "Während des Speicherns dreht Umkehren nichts, scheitert es, bleibt der Entwurf gedreht" {
            let reversed = steps [ RuleChosen garden.Id; PrecedenceReversed market.Id ] (withPairs [ { Winner = garden.Id; Loser = market.Id } ])
            let saving = step (ChangeRequested InPanel) reversed
            Expect.equal (step (PrecedenceReversed market.Id) saving) saving "gesperrt"
            let lost = step (RuleChanged (InPanel, garden.Id, requestOf saving, [ loses market ], Error (RulesError.DatabaseError ("update", "keine Verbindung")))) saving
            Expect.equal lost.Precedences reversed.Precedences "nicht übernommen"
            Expect.equal (changedBy lost).Precedence [ loses market ] "geht beim nächsten Mal wieder mit"
        }
    ]

[<Tests>]
let hitTextTests =
    testList "Regeln: letzte Treffer im Formular" [
        let summary count changed : RuleHitSummary option =
            Some { RuleId = garden.Id; Count = count; ChangedCount = changed; LastDate = DateTime(2026, 12, 12); Latest = []; LatestPerCategory = [] }
        test "Der Satz nennt Zahl, letzten Tag und geänderte" {
            for count, changed, expected in
                [ 4, 1, "4 Treffer, zuletzt am 12.12. Einer davon geändert."
                  4, 0, "4 Treffer, zuletzt am 12.12."
                  4, 3, "4 Treffer, zuletzt am 12.12. 3 davon geändert."
                  1, 0, "1 Treffer, am 12.12."
                  1, 1, "1 Treffer, am 12.12. Geändert." ] do
                Expect.equal (hitSummaryText (summary count changed)) expected $"{count}, {changed}"
            Expect.equal (hitSummaryText None) "Noch kein Treffer." "ohne"
        }
        test "Das Formular zeigt die letzten Treffer der Regel, nicht die je Kategorie" {
            let hit n : RuleHit =
                { EntryId = Guid.NewGuid(); Date = DateTime(2026, 12, n); Payee = None; Amount = eur -1m; Category = RuleHitCategory.NoCategory; Changed = false }
            let latest, perCategory = [ hit 12; hit 11 ], [ hit 3 ]
            let hits = summary 4 0 |> Option.map (fun s -> { s with Latest = latest; LatestPerCategory = perCategory }) |> Option.toList
            let model = step (RuleChosen garden.Id) { page with Hits = Success { CountedSince = None; Rules = hits } }
            Expect.equal (ruleHitsOf model (panelOf model)) (Some ("4 Treffer, zuletzt am 12.12.", latest)) "die letzten"
        }
        test "Ein geänderter Treffer nennt seine heutige Kategorie" {
            let hit changed category : RuleHit =
                { EntryId = Guid.NewGuid(); Date = DateTime(2026, 12, 1); Payee = None; Amount = eur -1m; Category = category; Changed = changed }
            let essen = RuleHitCategory.Category (categoryId 2, "Essen auswärts")
            Expect.isNone (changedText (hit false essen)) "unverändert"
            Expect.equal (changedText (hit true essen)) (Some "geändert auf Essen auswärts") "andere Kategorie"
            Expect.equal (changedText (hit true RuleHitCategory.Split)) (Some "geändert, aufgeteilt") "aufgeteilt"
            Expect.equal (changedText (hit true RuleHitCategory.NoCategory)) (Some "geändert, ohne Kategorie") "geleert"
        }
    ]

[<Tests>]
let conflictTests =
    testList "Regeln: Frage beim Speichern" [
        let conflictsOf (model: Model) = (panelOf model).Conflicts |> List.map (fun q -> q.Collision.RuleId, q.Answer)
        let answerTo (shell: Shell) (model: Model) result =
            match (panelOf model).Editor with
            | NewRule -> RuleCreated (shell, (panelOf model).Origin, requestOf model, [], result)
            | Editing rule -> RuleChanged (shell, rule.Id, requestOf model, [], result)
        let saveOf (model: Model) =
            match (panelOf model).Editor with
            | NewRule -> CreateRequested InPanel
            | Editing _ -> ChangeRequested InPanel
        /// Speichern und die Antwort des Servers mit diesen offenen Paaren.
        let refused (others: Rule list) (model: Model) =
            let saving = step (saveOf model) model
            step (answerTo InPanel saving (undecided others)) saving

        // GIVEN der Server meldet einen offenen Konflikt WHEN gespeichert wird, als neue Regel, als Änderung oder aus einer
        // Buchung THEN steht die Frage da, nichts ist vorgewählt, und bis zur Antwort geht kein Speichern hinaus.
        test "Ein offener Konflikt wird zur Frage ohne Vorwahl und sperrt das Speichern, in jedem Formular" {
            for name, start in
                [ "neu", steps newDraft page
                  "ändern", step (RuleChosen garden.Id) page
                  "aus einer Buchung", fromEntryOf -8.99m ] do
                let asked = refused [ market ] start
                Expect.equal (conflictsOf asked) [ market.Id, None ] $"Frage, {name}"
                Expect.equal (panelOf asked).Save NotSaving $"kein Fehlersatz, {name}"
                Expect.isTrue (hasOpenConflict (panelOf asked)) $"gesperrt, {name}"
                Expect.isNone (sentBy (saveOf asked) asked) $"kein Aufruf, {name}"
                let answered = step (ConflictAnswered (market.Id, PrecedenceOutcome.Loses)) asked
                Expect.isFalse (hasOpenConflict (panelOf answered)) $"frei, {name}"
                match sentBy (saveOf answered) answered with
                | Some (Choice1Of2 { Precedence = precedence })
                | Some (Choice2Of2 { Precedence = precedence }) -> Expect.equal precedence [ loses market ] $"Antwort geht mit, {name}"
                | None -> failtest $"kein Aufruf, {name}"
        }
        // GIVEN zwei offene Paare WHEN nur eins beantwortet ist THEN bleibt das Speichern gesperrt. Meldet der Server nach
        // dem nächsten Speichern ein drittes, gehen die früheren Antworten wieder mit (er nennt nur die offenen).
        test "Mehrere Fragen stehen untereinander, teilweise beantwortet bleibt es gesperrt, spätere Fragen behalten die früheren Antworten" {
            let asked = refused [ market; cinema ] (steps newDraft page)
            let one = step (ConflictAnswered (cinema.Id, PrecedenceOutcome.Wins)) asked
            Expect.equal (conflictsOf one) [ market.Id, None; cinema.Id, Some PrecedenceOutcome.Wins ] "eine beantwortet"
            Expect.isNone (sentBy (CreateRequested InPanel) one) "gesperrt"
            let both = steps [ ConflictAnswered (market.Id, PrecedenceOutcome.Loses); ConflictAnswered (market.Id, PrecedenceOutcome.Wins) ] one
            Expect.equal (createdBy both).Precedence [ wins market; wins cinema ] "die letzte Antwort je Paar"
            let third = rule 4 "Später" "später" 4
            let more = refused [ third ] both
            Expect.equal
                (conflictsOf more)
                [ market.Id, Some PrecedenceOutcome.Wins; cinema.Id, Some PrecedenceOutcome.Wins; third.Id, None ]
                "die neue kommt dazu"
            let all = step (ConflictAnswered (third.Id, PrecedenceOutcome.Loses)) more
            Expect.equal (createdBy all).Precedence [ wins market; wins cinema; loses third ] "alle drei"
            Expect.equal (conflictsOf (refused [ market ] both)) [ cinema.Id, Some PrecedenceOutcome.Wins; market.Id, None ] "noch einmal gemeldet: noch einmal gefragt"
        }
        test "Ändert sich Muster, Art, Suchen in, Betrag oder Kategorie, verschwinden Fragen und Antworten" {
            let asked = step (ConflictAnswered (market.Id, PrecedenceOutcome.Wins)) (refused [ market; cinema ] (fromEntryOf -8.99m))
            for change in
                [ PatternEntered "bau"; PatternTypeChosen Exact; TargetFieldChosen Memo; AmountEntered "8"; EntryAmountTaken
                  CategoryChosen (Some (categoryId 9)); EnabledSwitched false ] do
                Expect.isEmpty (conflictsOf (step change asked)) $"%A{change}"
            let current = (panelOf asked).Draft
            for same in
                [ NameEntered "Anders"; TestInputEntered "x"; CategoryPickerOpened; CategoryPickerClosed
                  PatternEntered current.Pattern; PatternTypeChosen current.PatternType; TargetFieldChosen current.TargetField
                  AmountEntered ""; CategoryChosen current.CategoryId ] do
                Expect.equal (conflictsOf (step same asked)) (conflictsOf asked) $"bleibt nach %A{same}"
        }
        // GIVEN beantwortete Fragen WHEN die Antwort des Servers verloren geht oder er aus anderem Grund ablehnt THEN steht der
        // Fehler da, die Antworten bleiben und gehen beim nächsten Speichern wieder mit.
        test "Geht das Speichern schief, bleiben die Antworten" {
            let answered = step (ConflictAnswered (market.Id, PrecedenceOutcome.Wins)) (refused [ market ] (steps newDraft page))
            let saving = step (CreateRequested InPanel) answered
            for error in [ RulesError.DatabaseError ("create", "keine Verbindung"); RulesError.InvalidPattern ("(", "Klammer") ] do
                let failed = step (answerTo InPanel saving (Error error)) saving
                Expect.equal (conflictsOf failed) [ market.Id, Some PrecedenceOutcome.Wins ] $"%A{error}"
                Expect.equal (createdBy failed).Precedence [ wins market ] "geht wieder mit"
        }
        // Weitertippen während des Speicherns: die Frage gehört zum gesendeten Stand, ein anderes Muster passte nicht zu ihr.
        test "Während des Speicherns ändert sich der Entwurf nicht, und ein zweites Speichern startet nicht" {
            let saving = step (ChangeRequested InPanel) (step (RuleChosen garden.Id) page)
            for change in
                [ NameEntered "Anders"; PatternEntered "x"; PatternTypeChosen Exact; TargetFieldChosen Memo; AmountEntered "8"
                  CategoryChosen (Some (categoryId 3)); EnabledSwitched false; CategoryPickerOpened ] do
                Expect.equal (step change saving) saving $"%A{change}"
            Expect.isNone (sentBy (ChangeRequested InPanel) saving) "kein zweites"
            let testing = step (TestInputEntered "x") saving
            Expect.equal (panelOf testing).Draft.TestInput "x" "Muster testen speichert nichts und bleibt frei"
            let asked = refused [ market ] (step (RuleChosen garden.Id) page)
            let again = step (ChangeRequested InPanel) (step (ConflictAnswered (market.Id, PrecedenceOutcome.Wins)) asked)
            Expect.equal (step (ConflictAnswered (market.Id, PrecedenceOutcome.Loses)) again) again "auch die Antworten sind gesperrt"
        }
        // Die Frage gehört zu ihrem Formular: ist es zu oder ein anderes, steht der Konflikt als Satz an der Regel oder am
        // Meldungsplatz der Seite.
        test "Kommt der Konflikt erst nach dem Schließen, fragt kein anderes Formular" {
            let changing = step (ChangeRequested InPanel) (step (RuleChosen garden.Id) page)
            let elsewhere = steps [ PanelClosed; RuleChosen market.Id ] changing
            let after = step (answerTo InPanel changing (undecided [ market ])) elsewhere
            Expect.equal after.Panel elsewhere.Panel "das offene Formular bleibt"
            Expect.equal
                (faultAt after.Fault garden.Id)
                (Some "Nicht gespeichert: Noch offen, welche Regel gewinnt: „Markt“ (Alt 2) passt auch auf 4 Buchungen.")
                "an der Regel"
            let creating = step (CreateRequested InPanel) (steps newDraft page)
            let _, _, ext = update (answerTo InPanel creating (undecided [ market ])) (step PanelClosed creating)
            match ext with
            | ShowFeedback (FeedbackError, "Regel nicht angelegt", Some reason) -> Expect.stringContains reason "„Markt“" "am Meldungsplatz"
            | other -> failtest $"%A{other}"
        }
        test "Nach dem Speichern gilt die Antwort, das Panel fragt nicht mehr" {
            let answered = step (ConflictAnswered (market.Id, PrecedenceOutcome.Loses)) (refused [ market ] (steps newDraft page))
            let saving = step (CreateRequested InPanel) answered
            let created = rule 9 "Neu" "baumarkt" 1
            let saved = step (RuleCreated (InPanel, FromRulesPage, requestOf saving, [ loses market ], Ok created)) saving
            Expect.isEmpty (conflictsOf saved) "keine Frage"
            Expect.equal saved.Precedences [ { Winner = market.Id; Loser = created.Id } ] "gespeichert"
            Expect.equal (linesOf saved |> List.map (fun line -> line.RuleName, line.Wins)) [ "Markt", false ] "im Formular"
        }
        test "Die erste Antwort steht für die Regel im Formular, die zweite für die andere, mit dem heutigen Namen der Kategorie" {
            let asked = refused [ market ] (steps newDraft page)
            let shown = shownConflicts asked (panelOf asked) |> List.map (fun question -> question.Collision)
            Expect.equal
                (shown |> List.collect (conflictAnswers "Haus & Garten" "„baumarkt“, die neue Regel"))
                [ "Haus & Garten", "„baumarkt“, die neue Regel", PrecedenceOutcome.Wins; "Essen", "„Markt“", PrecedenceOutcome.Loses ]
                "Titel, Regel und Ausgang"
        }
        test "Die Frage nennt die andere Regel, die gemeinsamen Buchungen und die jüngste" {
            let texts change = conflictTexts (change (collision market))
            Expect.equal
                (texts id)
                ("„Markt“ passt auch", "4 Buchungen passen auf beide Regeln, zuletzt Baumarkt Nord am 12.12. Welche Regel gewinnt?")
                "mehrere"
            Expect.equal
                (snd (texts (fun c -> { c with SharedEntries = 1 })))
                "1 Buchung passt auf beide Regeln, Baumarkt Nord am 12.12. Welche Regel gewinnt?"
                "eine"
            Expect.equal
                (snd (texts (fun c -> { c with LatestPayee = None })))
                "4 Buchungen passen auf beide Regeln, zuletzt am 12.12. Welche Regel gewinnt?"
                "ohne Payee"
        }
        // Alle Reihenfolgen bis Tiefe 6 durch das echte `update`, mit einem nachgebauten Server: er hält Markt und Ärzte für
        // offen, bis beide Antworten in einer Anfrage stehen, und nennt je Runde nur ein Paar. Das Orakel führt die Antworten seit der letzten Änderung selbst.
        test "In jeder Reihenfolge geht ein Speichern nur ohne offene Frage hinaus, mit allen Antworten seit der letzten Änderung" {
            let rivals = [ market; cinema ]
            let mutable saves = 0
            let mutable accepted = 0
            // given: Antworten, die das Orakel kennt; known: die gefragten Paare.
            let rec walk (model: Model) (known: RuleId list) (given: Map<RuleId, PrecedenceOutcome>) (depth: int) =
                let openPairs = known |> List.filter (given.ContainsKey >> not)
                Expect.equal (hasOpenConflict (panelOf model)) (not openPairs.IsEmpty) "Sperre"
                if depth > 0 then
                    for rival in rivals do
                        for outcome in [ PrecedenceOutcome.Wins; PrecedenceOutcome.Loses ] do
                            let asked = known |> List.contains rival.Id
                            walk (step (ConflictAnswered (rival.Id, outcome)) model) known (if asked then given.Add (rival.Id, outcome) else given) (depth - 1)
                    walk (step (NameEntered $"Name {depth}") model) known given (depth - 1)
                    walk (step (PatternEntered $"muster {depth}") model) [] Map.empty (depth - 1)
                    let saving = step (ChangeRequested InPanel) model
                    if not openPairs.IsEmpty then
                        Expect.equal saving model "gesperrt"
                    else
                        saves <- saves + 1
                        let sent = (changedBy model).Precedence
                        Expect.equal (sent |> List.map (fun a -> a.Against, a.Outcome) |> Map.ofList) given "alle Antworten"
                        let stillOpen = rivals |> List.filter (fun rival -> sent |> List.forall (fun a -> a.Against <> rival.Id)) |> List.truncate 1
                        if stillOpen.IsEmpty then accepted <- accepted + 1
                        else
                            let answer = RuleChanged (InPanel, garden.Id, requestOf saving, sent, undecided stillOpen)
                            walk (step answer saving) (known @ (stillOpen |> List.map (fun r -> r.Id)) |> List.distinct) given (depth - 1)
                        let lost = RuleChanged (InPanel, garden.Id, requestOf saving, sent, Error (RulesError.DatabaseError ("update", "weg")))
                        walk (step lost saving) known given (depth - 1)
            walk (step (RuleChosen garden.Id) page) [] Map.empty 6
            Expect.isGreaterThan saves 1000 "Speichern"
            Expect.isGreaterThan accepted 50 "mit beiden Antworten angenommen"
        }
    ]
