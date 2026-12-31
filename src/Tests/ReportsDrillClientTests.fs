module Tests.ReportsDrillClientTests

// budgeting-rp097: die Buchungen zu einem Betrag im Report „Einnahmen und Ausgaben“. Zeile und Monat, Satz zum Ø,
// Balken je Monat, Buchungen aus `getCategoryMonthEntries` (Payee im Client gefiltert) und aus der Buchungsliste („Ohne
// Kategorie“), die Filter für „Im Kassenbuch zeigen“ samt Kassenbuch, Lade-Nummer und Esc. Die Aufrufe hinter `update`
// liegen in Lambdas und laufen hier nie. Alle Beträge, Namen und Ids sind erfunden.

open System
open Expecto
open Shared.Domain
open Shared.Budgeting
open Types
open Components.Reports.Types

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private m (year: int) (month: int) : MonthIndex = year * 12 + month - 1

let private food, dining = Guid.NewGuid(), Guid.NewGuid()
let private income = Guid.NewGuid()

/// Juli bis Dezember 2026, Dezember läuft. „Essen auswärts“ hat im November einen Ausreißer, wie der Server ihn rechnet.
let private report : IncomeExpenseReport =
    let day (month: int) = DateTime(2026, month, 1)
    let spent (pairs: (int * decimal) list) = pairs |> List.map (fun (month, amount) -> day month, eur -amount)
    Server.Budgeting.Domain.incomeExpenseReport
        { Months = Server.Budgeting.Domain.reportMonths (day 7) (day 12) (DateOnly(2026, 12, 10))
          FirstBooking = Some (DateTime(2024, 2, 13))
          Income = [ Some "Arbeitgeber", day 10, eur 1000m; Some "Arbeitgeber", day 11, eur 1000m; None, day 8, eur 12.40m ]
          Groups = [ "Alltag", [ food, "Lebensmittel"; dining, "Essen auswärts" ] ]
          Activity =
            Map.ofList
                [ food, spent [ 7, 100m; 8, 100m; 9, 100m; 10, 100m; 11, 100m; 12, 20m ]
                  dining, spent [ 7, 86m; 8, 142.50m; 9, 64.20m; 10, 98m; 11, 312.40m; 12, 31m ] ]
          Uncategorized = spent [ 11, 5m ] }

let private row (subject: DrillSubject) : DrillRow = drillRow report subject |> Option.get

let private drillOf (subject: DrillSubject) (incomeCategory: Guid option) (month: MonthIndex) : Drill =
    { Subject = subject; IncomeCategory = incomeCategory; Month = month; Entries = Loading }

let private monthEntry (day: int) (payee: string option) (amount: decimal) (split: bool) : CategoryMonthEntry =
    { EntryId = Guid.NewGuid()
      AccountId = Guid.NewGuid()
      AccountName = Some "Girokonto"
      Date = DateTime(2026, 11, day)
      Payee = payee
      Amount = eur amount
      IsSplitShare = split }

[<Tests>]
let figureTests =
    testList "Buchungen zu einem Betrag: Zeile, Satz zum Ø, Monate" [
        testCase "die Zeile kommt aus dem Report mit Gruppe und Namen; Einnahmen und „Ohne Kategorie“ tragen ihren Abschnitt" <| fun () ->
            let dining' = row (CategorySubject dining)
            Expect.equal (dining'.Group, dining'.Name) ("Alltag", "Essen auswärts") "Kategorie"
            Expect.equal (row (PayeeSubject (Some "Arbeitgeber"))).Group "Einnahmen" "Payee"
            Expect.equal (row (PayeeSubject None)).Name "ohne Payee" "ohne Payee"
            Expect.equal ((row UncategorizedSubject).Group, (row UncategorizedSubject).Name) ("Ausgaben", "Ohne Kategorie") "ohne Kategorie"
            Expect.isNone (drillRow report (CategorySubject (Guid.NewGuid()))) "fremde Kategorie"

        testCase "der Kopf des Panels nennt Gruppe und Monat, der Betrag kommt aus der Zelle" <| fun () ->
            Expect.equal (panelOverline (row (CategorySubject dining)) (m 2026 11)) "Alltag · November 2026" "Kategorie"
            Expect.equal (panelOverline (row (PayeeSubject (Some "Arbeitgeber"))) (m 2026 11)) "Einnahmen · November 2026" "Payee"
            Expect.equal (amountIn report (row (CategorySubject dining)) (m 2026 11)) 312.40m "November"
            Expect.equal (amountIn report (row (CategorySubject dining)) (m 2025 1)) 0m "Monat außerhalb"

        testCase "der Satz zum Ø: über, unter, genau, im Panel mit dem Ø-Betrag; ohne Ø keiner" <| fun () ->
            let dining' = row (CategorySubject dining)
            let average = dining'.Figures.Average
            Expect.equal average (Some (eur 140.62m)) "Ø über fünf volle Monate"
            Expect.isTrue (isOutlierIn dining' (m 2026 11)) "November ist Ausreißer"
            Expect.isFalse (isOutlierIn dining' (m 2026 10)) "Oktober nicht"
            Expect.isFalse (isOutlierIn (row (CategorySubject food)) (m 2026 11)) "andere Zeile, derselbe Monat"
            Expect.equal (deviationText true 312.40m average true) (Some ("171,78 € über Ø 140,62 €", true)) "Panel, gelb"
            Expect.equal (deviationText false 312.40m average true) (Some ("171,78 € über Ø", true)) "Sheet ohne Ø-Betrag"
            Expect.equal (deviationText true 98m average false) (Some ("42,62 € unter Ø 140,62 €", false)) "unter, gedämpft"
            Expect.equal (deviationText true 140.62m average false) (Some ("genau Ø 140,62 €", false)) "genau"
            Expect.isNone (deviationText true 31m None false) "ohne Durchschnitt kein Satz"

        // Review-Bug zu budgeting-rp097: das `aria-label` von Zelle und Monatszeile ersetzte den Inhalt samt „deutlich über
        // dem Ø“; der Screenreader las den gelben Betrag ohne das Wort zum Gelb (Styleguide §2).
        testCase "Zelle und Monatszeile nennen dem Screenreader den Ausreißer, ein gewöhnlicher Betrag bleibt ohne Zusatz" <| fun () ->
            Expect.equal
                (cellLabel "Essen auswärts" (m 2026 11) "312,40" true)
                "Essen auswärts, November 2026, 312,40 €, deutlich über dem Ø, Buchungen zeigen"
                "Zelle, gelb"
            Expect.equal (cellLabel "Essen auswärts" (m 2026 10) "98,00" false) "Essen auswärts, Oktober 2026, 98,00 €, Buchungen zeigen" "Zelle"
            Expect.equal (monthLineLabel (m 2026 11) 312.40m true) "November 2026, 312,40 €, deutlich über dem Ø, Buchungen zeigen" "Monat, gelb"
            Expect.equal (monthLineLabel (m 2026 10) 98m false) "Oktober 2026, 98,00 €, Buchungen zeigen" "Monat"

        testCase "das Sheet beginnt mit dem neuesten vollen Monat, ohne vollen Monat mit dem letzten" <| fun () ->
            Expect.equal (startMonth report) (Some (m 2026 11)) "November"
            let onlyRunning = { report with Months = [ { Month = "2026-12-01"; Kind = CurrentMonth } ] }
            Expect.equal (startMonth onlyRunning) (Some (m 2026 12)) "nur der laufende"

        testCase "die Monate im Sheet: volle neueste zuerst, der laufende zuletzt; Balken relativ zum größten Monat" <| fun () ->
            let bars = monthBars report (row (CategorySubject dining))
            Expect.equal (bars |> List.map (fun b -> b.Label)) [ "Nov"; "Okt"; "Sep"; "Aug"; "Jul"; "Dez · läuft" ] "Folge"
            Expect.equal (bars |> List.map (fun b -> b.Running)) [ false; false; false; false; false; true ] "läuft"
            Expect.equal (bars.Head.Width, bars.Head.Outlier) (100.0, true) "größter, gelb"
            Expect.floatClose Accuracy.medium bars.[1].Width (98.0 / 312.4 * 100.0) "Oktober"
            Expect.isFalse (bars |> List.skip 1 |> List.exists (fun b -> b.Outlier)) "nur November gelb"
            let refund = { report with Expenses = [ { report.Expenses.Head with Categories = [ { report.Expenses.Head.Categories.Head with Figures = { report.Expenses.Head.Categories.Head.Figures with ByMonth = [ eur 10m; eur -5m; eur 0m; eur 0m; eur 0m; eur 0m ] } } ] } ] }
            let refundBars = monthBars refund (row (CategorySubject food) |> fun r -> { r with Figures = refund.Expenses.Head.Categories.Head.Figures })
            Expect.equal (refundBars |> List.map (fun b -> b.Width)) [ 0.0; 0.0; 0.0; 0.0; 100.0; 0.0 ] "Jul größter, die Erstattung im Aug ohne Balken"

        testCase "Kacheln und Kopf der Buchungen im Sheet" <| fun () ->
            Expect.equal (averageTileLabel 5) "Ø 5 volle Monate" "fünf"
            Expect.equal (averageTileLabel 1) "Ø 1 voller Monat" "einer"
            Expect.equal (averageTileLabel 0) "Ø" "keiner"
            Expect.equal (sumTileLabel (m 2026 7) (m 2026 12)) "Summe Jul – Dez" "ein Jahr"
            Expect.equal (sumTileLabel (m 2025 11) (m 2026 2)) "Summe Nov 2025 – Feb 2026" "Jahreswechsel"
            Expect.equal (sumTileLabel (m 2026 12) (m 2026 12)) "Summe Dez" "ein Monat"
            Expect.equal (monthEntriesText (m 2026 11) 6) "November · 6 Buchungen" "sechs"
            Expect.equal (monthEntriesText (m 2026 11) 1) "November · 1 Buchung" "eine"
            Expect.equal (sheetLedgerText (Some 6)) "Alle 6 im Kassenbuch zeigen →" "mit Zahl"
            Expect.equal (sheetLedgerText None) "Im Kassenbuch zeigen →" "beim Laden"
            Expect.equal (sheetLedgerText (Some 0)) "Im Kassenbuch zeigen →" "ohne Buchung"
            Expect.equal (entryDateText (DateTime(2026, 11, 3))) "03.11." "Datum"

        testCase "jede Kategorie- und Payee-Zeile trägt ihr Subjekt unter ihrem Schlüssel, Summen und Gruppen keines" <| fun () ->
            let rows = tableRows true { AllGroups = true; Toggled = Set.ofList [ IncomeSection ] } false report
            let subjects = rows |> List.choose (fun r -> r.Subject |> Option.map (fun s -> r.Key, s))
            Expect.equal
                (subjects |> List.map snd)
                [ PayeeSubject (Some "Arbeitgeber"); PayeeSubject None; CategorySubject food; CategorySubject dining; UncategorizedSubject ]
                "Zeilen mit Buchungen"
            for key, subject in subjects do
                Expect.equal key (rowKeyOf subject) $"Schlüssel %A{subject}"
            Expect.isTrue
                (rows |> List.filter (fun r -> r.Subject.IsSome) |> List.forall (fun r -> match r.Kind with ItemRow _ -> true | _ -> false))
                "nur Zeilen unter einer Gruppe oder einem Abschnitt"
    ]

[<Tests>]
let entryTests =
    testList "Buchungen zu einem Betrag: Buchungen und Anfragen" [
        testCase "eine Kategorie zeigt alle Buchungen des Monats, Ausgaben positiv, Splits mit ihrem Anteil, neueste zuerst" <| fun () ->
            let entries = [ monthEntry 3 (Some "Trattoria") -42.80m false; monthEntry 29 (Some "Pizzeria") -78.20m true; monthEntry 9 None 5m false ]
            let shown = (entriesOfMonth (CategorySubject dining) entries).Lines
            Expect.equal (shown |> List.map (fun e -> e.Date.Day)) [ 29; 9; 3 ] "neueste zuerst"
            Expect.equal (shown |> List.map (fun e -> e.Amount)) [ 78.20m; -5m; 42.80m ] "Vorzeichen des Reports, Split-Anteil"

        // ledger-gssdy: der Ton einer Zeile kommt aus der Buchung vor dem Umdrehen des Vorzeichens. Eine Erstattung
        // steht in einer Kategorie als Minus und ist doch ein Eingang (ADR 0049 Nachtrag 2026-12-14).
        testCase "in einer Kategorie ist eine Ausgabe nicht grün und eine Erstattung grün, beim Payee der Eingang grün" <| fun () ->
            let tones (lines: DrillEntry list) = lines |> List.map (fun e -> e.Amount, e.Tone)
            let category = (entriesOfMonth (CategorySubject dining) [ monthEntry 3 (Some "Trattoria") -42.80m false; monthEntry 9 None 12m false ]).Lines
            Expect.equal (tones category) [ -12m, Client.DesignSystem.Money.Incoming; 42.80m, Client.DesignSystem.Money.Outgoing ] "Kategorie"
            let payee = (entriesOfMonth (PayeeSubject (Some "Arbeitgeber")) [ monthEntry 1 (Some "Arbeitgeber") 1000m false ]).Lines
            Expect.equal (tones payee) [ 1000m, Client.DesignSystem.Money.Incoming ] "Payee der Einnahmen"
            let uncategorized = (entriesOfMonth UncategorizedSubject [ monthEntry 4 None -7m false ]).Lines
            Expect.equal (tones uncategorized) [ 7m, Client.DesignSystem.Money.Outgoing ] "Ohne Kategorie"

        testCase "ein Payee nimmt aus den Einnahmen nur seine Buchungen, „ohne Payee“ die ohne Namen" <| fun () ->
            let entries =
                [ monthEntry 1 (Some "Arbeitgeber") 1000m false
                  monthEntry 2 (Some " Arbeitgeber ") 50m false
                  monthEntry 3 (Some "Familienkasse") 255m false
                  monthEntry 4 None 12.40m false
                  monthEntry 5 (Some "  ") 1m false ]
            let employer = (entriesOfMonth (PayeeSubject (Some "Arbeitgeber")) entries).Lines
            Expect.equal (employer |> List.map (fun e -> e.Amount)) [ 50m; 1000m ] "getrimmt wie im Server, Einnahme positiv"
            let without = (entriesOfMonth (PayeeSubject None) entries).Lines
            Expect.equal (without |> List.map (fun e -> e.Amount)) [ 1m; 12.40m ] "ohne und leerer Payee"

        testCase "„Ohne Kategorie“ kommt aus der Buchungsliste, Ausgaben positiv, neueste zuerst" <| fun () ->
            let view (day: int) (amount: decimal) : LedgerEntryView =
                { LedgerSelectionTests.entryOf day amount false false with Date = DateTime(2026, 11, day); Payee = Some "Bäcker" }
            let page : LedgerEntryPage =
                { Entries = [ view 2 -3m; view 20 -2m ]
                  TotalCount = 2
                  TotalAmount = eur -5m
                  DeletedCount = 0
                  NeedsReviewCount = 0
                  QuestionCounts = Map.empty
                  WithoutCategoryCount = 2 }
            Expect.equal ((entriesOfPage page).Lines |> List.map (fun e -> e.Date.Day, e.Amount)) [ 20, 2m; 2, 3m ] "Liste"
            // ledger-gssdy: die Ausgabe steht positiv und bleibt neutral, eine Erstattung wäre grün. Eine verworfene
            // Erstattung ist nicht grün, auch wenn ihr Betrag ein Eingang ist.
            let removed = { view 9 7m with Removal = Some RemovedAsDuplicate }
            Expect.equal ((entriesOfPage { page with Entries = [ view 2 -3m; view 5 4m; removed ] }).Lines |> List.map (fun e -> e.Tone))
                [ Client.DesignSystem.Money.NeutralEntry; Client.DesignSystem.Money.Incoming; Client.DesignSystem.Money.Outgoing ]
                "Ton aus der Buchung"

        testCase "die Anfrage: Kategorie mit Monat, Payee über „Inflow: Ready to Assign“, ohne sie eine Meldung" <| fun () ->
            Expect.equal
                (drillRequest (drillOf (CategorySubject dining) None (m 2026 11)))
                (Ok (MonthEntriesRequest { CategoryId = dining; Month = "2026-11-01" }))
                "Kategorie"
            Expect.equal
                (drillRequest (drillOf (PayeeSubject (Some "Arbeitgeber")) (Some income) (m 2026 10)))
                (Ok (MonthEntriesRequest { CategoryId = income; Month = "2026-10-01" }))
                "Payee"
            Expect.equal (drillRequest (drillOf (PayeeSubject None) None (m 2026 10))) (Error NoIncomeCategoryText) "ohne Kategorie der Einnahmen"

        testCase "„Ohne Kategorie“ fragt die Buchungsliste über alle Konten mit Chip und Zeitraum des Monats" <| fun () ->
            match drillRequest (drillOf UncategorizedSubject None (m 2026 2)) with
            | Ok (UncategorizedRequest query) ->
                Expect.isTrue query.WithoutCategory "Chip"
                Expect.equal (query.DateFrom, query.DateTo) (Some (DateTime(2026, 2, 1)), Some (DateTime(2026, 2, 28))) "Februar"
                Expect.equal (query.AccountId, query.CategoryIds, query.Search) (None, [], None) "alle Konten, sonst nichts"
                Expect.equal query.Scope EveryAccount "ohne Umfang „nur Konten im Budget“"
                Expect.isFalse query.IncludeDeleted "ohne gelöschte"
                Expect.equal query.Page 0 "erste Seite"
            | other -> failtest $"Buchungsliste erwartet: %A{other}"

        testCase "„Im Kassenbuch zeigen“ setzt Kategorie und Zeitraum, beim Payee dazu die Suche, sonst nichts" <| fun () ->
            let november = Some ({ Quick = None; From = Some (DateTime(2026, 11, 1)); To = Some (DateTime(2026, 11, 30)) } : Components.Ledger.Types.DateRangeFilter)
            let none = Components.Ledger.Types.noFilters
            Expect.equal
                (ledgerFilters (drillOf (CategorySubject dining) None (m 2026 11)))
                (Some { none with CategoryIds = Set.singleton dining; DateRange = november })
                "Kategorie"
            Expect.equal
                (ledgerFilters (drillOf (PayeeSubject (Some "Arbeitgeber")) (Some income) (m 2026 11)))
                (Some { none with CategoryIds = Set.singleton income; DateRange = november; Search = Some "Arbeitgeber" })
                "Payee mit Suche"
            Expect.equal
                (ledgerFilters (drillOf (PayeeSubject None) (Some income) (m 2026 11)))
                (Some { none with CategoryIds = Set.singleton income; DateRange = november })
                "ohne Payee ohne Suche"
            Expect.equal
                (ledgerFilters (drillOf UncategorizedSubject None (m 2026 11)))
                (Some { none with WithoutCategory = true; DateRange = november })
                "Chip „Ohne Kategorie“"
            Expect.isNone (ledgerFilters (drillOf (PayeeSubject (Some "Arbeitgeber")) None (m 2026 11))) "ohne Kategorie der Einnahmen"

        testCase "„Im Kassenbuch zeigen“ steht nur mit Filtern fürs Kassenbuch da" <| fun () ->
            Expect.isTrue (canShowInLedger (drillOf (CategorySubject dining) None (m 2026 11))) "Kategorie"
            Expect.isTrue (canShowInLedger (drillOf UncategorizedSubject None (m 2026 11))) "ohne Kategorie"
            Expect.isTrue (canShowInLedger (drillOf (PayeeSubject None) (Some income) (m 2026 11))) "Payee mit Kategorie der Einnahmen"
            Expect.isFalse (canShowInLedger (drillOf (PayeeSubject (Some "Arbeitgeber")) None (m 2026 11))) "Payee ohne"

        testCase "das Panel zeigt alle Buchungen, das Sheet die ersten drei in derselben Folge" <| fun () ->
            let entries = [ for i in 1..6 -> { EntryId = Guid.NewGuid(); Date = DateTime(2026, 11, 30 - i); Payee = None; Amount = decimal i; Tone = Client.DesignSystem.Money.Incoming } ]
            Expect.equal (shownEntries DrillPanel entries) entries "Panel"
            Expect.equal (shownEntries DrillSheet entries |> List.map (fun e -> e.Amount)) [ 1m; 2m; 3m ] "Sheet"
            Expect.equal (shownEntries DrillSheet (List.take 2 entries)) (List.take 2 entries) "weniger als drei"

        testCase "nur die Monatsbeträge einer Zeile mit Buchungen öffnen, gewählt ist die Zelle im offenen Panel" <| fun () ->
            let slots = columnSlots true report
            let rows = tableRows true { AllGroups = true; Toggled = Set.ofList [ IncomeSection ] } false report
            let rowOf (label: string) = rows |> List.find (fun r -> r.Label = label)
            let drill = Some (drillOf (CategorySubject dining) None (m 2026 11))
            let targets = cellTargets (Some DrillPanel) drill slots (rowOf "Essen auswärts")
            Expect.equal
                (targets |> List.map (Option.map (fun t -> t.Subject, t.Month)))
                ([ for month in 7..12 -> Some (CategorySubject dining, m 2026 month) ] @ [ None; None ])
                "Jul bis Dez öffnen, Ø und Summe nicht"
            Expect.equal
                (targets |> List.choose id |> List.filter (fun t -> t.Selected) |> List.map (fun t -> t.Month))
                [ m 2026 11 ]
                "nur November gewählt"
            Expect.equal (targets |> List.choose id |> List.find (fun t -> t.Month = m 2026 11)).Label (cellLabel "Essen auswärts" (m 2026 11) "312,40" true) "Label mit Ausreißer"
            let sheet = cellTargets (Some DrillSheet) drill slots (rowOf "Essen auswärts")
            Expect.isFalse (sheet |> List.choose id |> List.exists (fun t -> t.Selected)) "im Sheet ist keine Zelle gewählt"
            let other = cellTargets (Some DrillPanel) drill slots (rowOf "Lebensmittel")
            Expect.isFalse (other |> List.choose id |> List.exists (fun t -> t.Selected)) "andere Zeile, derselbe Monat"
            for label in [ "Alltag"; "Summe Ausgaben"; "Netto" ] do
                Expect.isEmpty (cellTargets (Some DrillPanel) drill slots (rowOf label)) $"{label} öffnet nichts"

        testCase "die Id von „Inflow: Ready to Assign“ kommt aus der Kategorienliste" <| fun () ->
            let category (id: Guid) (name: string) (group: string) : YnabCategory =
                { Id = YnabCategoryId id; Name = name; GroupName = group; Available = None }
            Expect.equal
                (incomeCategoryOf [ category food "Lebensmittel" "Alltag"; category income readyToAssignCategoryName internalMasterGroupName ])
                (Some income)
                "gefunden"
            Expect.isNone (incomeCategoryOf [ category food "Lebensmittel" "Alltag" ]) "fehlt"
    ]

// ============================================
// Ablauf
// ============================================

let private update msg model = Components.Reports.State.update msg model |> fst

let private loaded =
    let entered = update (Entered (DateTime(2026, 12, 10))) (initAt (DateTime(2026, 12, 10)))
    update (Loaded (entered.Load, Ok report)) entered

let private openCell (subject: DrillSubject) (month: MonthIndex) (model: Model) =
    update (OpenDrill (subject, Some income, Some month)) model

let private answer (entries: DrillEntry list) : Result<DrillMonthEntries, string> = Ok { Lines = entries; TotalCount = entries.Length }

// ============================================
// Lade-Nummer als Aufzählung (Doktrin Punkt 20, Vorbild `moveWays`)
// ============================================

/// Was der Nutzer oder die Seite tut, während Buchungen laden.
type private DrillStep =
    | ClickDining
    | ClickFood
    | TapDiningRow
    | ChooseAugust
    | Retry
    | Close
    | Enter
    | ShiftPeriod
    | ReportArrives

let private drillSteps = [ ClickDining; ClickFood; TapDiningRow; ChooseAugust; Retry; Close; Enter; ShiftPeriod; ReportArrives ]

/// Die Nachricht eines Schritts. `Loaded` braucht die Nummer des laufenden Reports, das ist Verdrahtung, kein Urteil.
let private drillStepMsg (model: Model) (step: DrillStep) : Msg =
    match step with
    | ClickDining -> OpenDrill (CategorySubject dining, None, Some (m 2026 11))
    | ClickFood -> OpenDrill (CategorySubject food, None, Some (m 2026 10))
    | TapDiningRow -> OpenDrill (CategorySubject dining, None, None)
    | ChooseAugust -> ChooseDrillMonth (m 2026 8, None)
    | Retry -> RetryDrill None
    | Close -> CloseDrill
    | Enter -> Entered (DateTime(2026, 12, 11))
    | ShiftPeriod -> ShiftEarlier
    | ReportArrives -> Loaded (model.Load, Ok report)

/// Das Orakel, ohne `update`: ob ein Report da ist, welche Zelle offen ist, welche Anfrage zuletzt für sie ging und ob
/// ihre Antwort angekommen ist. Anfragen zählt es selbst (1, 2, …).
type private DrillOracle = { HasReport: bool; Open: (DrillSubject * MonthIndex) option; Requests: int; Last: int; Shown: bool }

let private request (cell: DrillSubject * MonthIndex) (oracle: DrillOracle) : DrillOracle =
    { oracle with Open = Some cell; Requests = oracle.Requests + 1; Last = oracle.Requests + 1; Shown = false }

/// Was ein Schritt nach den Regeln der Seite tut: eine Zelle (der Tipp auf die Zeile: ihr neuester voller Monat,
/// November) öffnet nur mit Report und lädt nicht neu, wenn sie schon offen ist; ein anderer Monat und „Erneut laden“
/// laden; Schließen, Betreten und ein anderer Zeitraum schließen, die beiden letzten bis zum nächsten Report.
let private oracleStep (step: DrillStep) (oracle: DrillOracle) : DrillOracle =
    let openCell (cell: DrillSubject * MonthIndex) =
        if not oracle.HasReport || oracle.Open = Some cell then oracle else request cell oracle
    match step with
    | ClickDining
    | TapDiningRow -> openCell (CategorySubject dining, m 2026 11)
    | ClickFood -> openCell (CategorySubject food, m 2026 10)
    | ChooseAugust ->
        match oracle.Open with
        | Some (subject, month) when month <> m 2026 8 -> request (subject, m 2026 8) oracle
        | _ -> oracle
    | Retry ->
        match oracle.Open with
        | Some cell -> request cell oracle
        | None -> oracle
    | Close -> { oracle with Open = None }
    | Enter
    | ShiftPeriod -> { oracle with Open = None; HasReport = false }
    | ReportArrives -> { oracle with HasReport = true }

/// Die Antwort auf Anfrage `k`: eine Buchung, die ihre Nummer trägt.
let private taggedAnswer (k: int) : DrillMonthEntries =
    { Lines = [ { EntryId = Guid(k, 0s, 0s, Array.zeroCreate 8); Date = DateTime(2026, 11, 3); Payee = Some (string k); Amount = 1m; Tone = Client.DesignSystem.Money.Incoming } ]
      TotalCount = 1 }

/// Jede Folge aus bis zu vier Schritten; nach jedem Schritt kommt keine Antwort oder die auf eine der bisherigen Anfragen
/// (auch eine veraltete). Gibt je Folge ihren Namen, das Modell und das Orakel zurück.
let private drillRuns : (string * Model * DrillOracle) list =
    let start = { HasReport = true; Open = None; Requests = 0; Last = 0; Shown = false }
    let rec go (depth: int) (name: string) (model: Model) (oracle: DrillOracle) (loads: Map<int, int>) =
        [ yield name, model, oracle
          if depth < 4 then
              for step in drillSteps do
                  let model' = update (drillStepMsg model step) model
                  let oracle' = oracleStep step oracle
                  // Die Nummer, die `update` der neuen Anfrage gab, damit die Antwort sie trägt (Verdrahtung).
                  let loads' = if oracle'.Requests > oracle.Requests then loads.Add (oracle'.Requests, model'.DrillLoad) else loads
                  let name' = $"{name} {step}"
                  for k in 0 .. oracle'.Requests do
                      if k = 0 then
                          yield! go (depth + 1) name' model' oracle' loads'
                      else
                          let answered = update (DrillLoaded (loads'.[k], Ok (taggedAnswer k))) model'
                          let shown = oracle'.Open.IsSome && k = oracle'.Last
                          yield! go (depth + 1) $"{name'} Antwort{k}" answered { oracle' with Shown = oracle'.Shown || shown } loads' ]
    go 0 "Start" loaded start Map.empty

[<Tests>]
let flowTests =
    testList "Buchungen zu einem Betrag: Ablauf" [
        // Ersetzt die Einzelfälle zu späten Antworten nach Zellwechsel, Monatswahl, Schließen, Zeitraumwechsel und Betreten.
        testCase "sichtbar sind nur die Buchungen der zuletzt angefragten Zelle und ihres Monats, nach Schließen oder Zeitraumwechsel keine" <| fun () ->
            let runs = drillRuns
            Expect.isGreaterThan runs.Length 4000 "alle Folgen"
            for name, model, oracle in runs do
                let expected =
                    oracle.Open
                    |> Option.map (fun (subject, month) -> subject, month, (if oracle.Shown then Success (taggedAnswer oracle.Last) else Loading))
                Expect.equal (model.Drill |> Option.map (fun d -> d.Subject, d.Month, d.Entries)) expected name
        testCase "ein Fehler zeigt die Meldung, „Erneut laden“ lädt mit neuer Nummer" <| fun () ->
            let opened = openCell (CategorySubject dining) (m 2026 11) loaded
            let failed = update (DrillLoaded (opened.DrillLoad, Error "nicht lesbar")) opened
            Expect.equal (failed.Drill |> Option.map (fun d -> d.Entries)) (Some (Failure "nicht lesbar")) "Meldung"
            let retried = update (RetryDrill None) failed
            Expect.equal (retried.Drill |> Option.map (fun d -> d.Entries), retried.DrillLoad) (Some Loading, failed.DrillLoad + 1) "lädt neu"

        testCase "ein Payee ohne bekannte Kategorie der Einnahmen zeigt gleich die Meldung" <| fun () ->
            let opened = update (OpenDrill (PayeeSubject (Some "Arbeitgeber"), None, Some (m 2026 11))) loaded
            Expect.equal (opened.Drill |> Option.map (fun d -> d.Entries)) (Some (Failure NoIncomeCategoryText)) "Meldung"

        // Review-Bug zu budgeting-rp097: ein Payee, geöffnet, bevor BBs Kategorienliste da war, blieb auf der Meldung
        // stehen. „Erneut laden“ und ein Monat im Sheet nahmen die beim Öffnen gemerkte Id (`None`), ein neuer Klick auf
        // dieselbe Zelle lud gar nicht, weil sie schon offen war.
        testCase "ist die Kategorie der Einnahmen nach dem Öffnen da, laden „Erneut laden“, ein Monat und derselbe Klick" <| fun () ->
            let arbeitgeber = PayeeSubject (Some "Arbeitgeber")
            let failed = update (OpenDrill (arbeitgeber, None, Some (m 2026 11))) loaded
            let loads (label: string) (model: Model, cmd: Elmish.Cmd<Msg>) =
                Expect.equal (model.Drill |> Option.map (fun d -> d.Entries)) (Some Loading) $"{label}: lädt"
                Expect.equal model.DrillLoad (failed.DrillLoad + 1) $"{label}: neue Nummer"
                Expect.isNonEmpty cmd $"{label}: eine Anfrage"
            loads "Erneut laden" (Components.Reports.State.update (RetryDrill (Some income)) failed)
            loads "Monat im Sheet" (Components.Reports.State.update (ChooseDrillMonth (m 2026 10, Some income)) failed)
            loads "derselbe Klick" (Components.Reports.State.update (OpenDrill (arbeitgeber, Some income, Some (m 2026 11))) failed)
            // intakt: ohne Id bleibt die Meldung, eine geladene Zelle lädt bei einem zweiten Klick nicht neu.
            let still, cmd = Components.Reports.State.update (RetryDrill None) failed
            Expect.equal (still.Drill |> Option.map (fun d -> d.Entries), cmd.Length) (Some (Failure NoIncomeCategoryText), 0) "ohne Id"
            let shown = update (DrillLoaded (failed.DrillLoad + 1, answer [])) (update (RetryDrill (Some income)) failed)
            Expect.equal (update (OpenDrill (arbeitgeber, Some income, Some (m 2026 11))) shown) shown "geladen bleibt"

        // Review-Bug zu budgeting-rp097: „Ohne Kategorie“ liest höchstens 500 Buchungen eines Monats
        // (`UncategorizedPageSize`); die Zahl im Sheet und „Alle <n> im Kassenbuch zeigen →“ zählten nur die gelesenen.
        testCase "„Ohne Kategorie“ zählt alle Buchungen des Monats, auch über die gelesene Seite hinaus" <| fun () ->
            let view (day: int) : LedgerEntryView =
                { LedgerSelectionTests.entryOf day -3m false false with Date = DateTime(2026, 11, day) }
            let page : LedgerEntryPage =
                { Entries = [ view 2; view 3; view 4 ]
                  TotalCount = 612
                  TotalAmount = eur -1836m
                  DeletedCount = 0
                  NeedsReviewCount = 0
                  QuestionCounts = Map.empty
                  WithoutCategoryCount = 612 }
            let opened = update (OpenDrill (UncategorizedSubject, None, Some (m 2026 11))) loaded
            let shown = update (DrillLoaded (opened.DrillLoad, Ok (entriesOfPage page))) opened
            Expect.equal (shown.Drill |> Option.bind drillEntryCount) (Some 612) "alle des Monats"
            // intakt: eine Kategorie zählt die Buchungen ihrer Antwort.
            let category = openCell (CategorySubject dining) (m 2026 11) loaded
            let entries = [ monthEntry 3 (Some "Trattoria") -42.80m false; monthEntry 9 None -5m false ]
            let shownCategory = update (DrillLoaded (category.DrillLoad, Ok (entriesOfMonth (CategorySubject dining) entries))) category
            Expect.equal (shownCategory.Drill |> Option.bind drillEntryCount) (Some 2) "Kategorie"
            Expect.isNone (category.Drill |> Option.bind drillEntryCount) "beim Laden keine Zahl"

        testCase "Esc bei offenem Panel geht an die Zelle zurück, ein offenes Menü nimmt Esc selbst" <| fun () ->
            let opened = openCell (CategorySubject dining) (m 2026 11) loaded
            Expect.equal (drillEscapeTarget opened) (Some (cellKey (string dining) (m 2026 11))) "Zelle"
            Expect.equal (cellKey (string dining) (m 2026 11)) $"{dining}|2026-11-01" "Schlüssel wie `data-report-cell`"
            Expect.isNone (drillEscapeTarget { opened with Menu = Some PeriodMenu }) "Menü zuerst"
            Expect.isNone (drillEscapeTarget loaded) "nichts offen"
            let withMenu = { opened with Menu = Some PeriodMenu }
            Expect.equal (update DrillDismissedByEscape withMenu) withMenu "bei offenem Menü schließt Esc das Panel nicht"
            Expect.isNone (update DrillDismissedByEscape opened).Drill "Esc schließt"
            Expect.equal (cellSelector "payee:Café \"Linde\"") "[data-report-cell=\"payee:Café \\\"Linde\\\"\"]" "Anführungszeichen maskiert"

        // Review-Bug zu budgeting-rp097: fiel das Fenster mit offenem Panel unter 1024 px (oder stieg es mit offenem Sheet
        // darüber), blieben die Buchungen offen, aber keine Hülle zeigte sie: das Panel nur ab 1024 px, das Sheet nur für
        // eine am Handy geöffnete Zeile.
        testCase "die Hülle folgt der Breite beim Darstellen, mit demselben Monat" <| fun () ->
            let panel = openCell (CategorySubject dining) (m 2026 10) loaded
            Expect.equal (drillShell 1024.0 panel) (Some DrillSheet) "Panel, dann schmal: Sheet"
            Expect.equal (drillShell 1440.0 panel) (Some DrillPanel) "Panel bleibt Panel"
            let sheet = update (OpenDrill (CategorySubject dining, None, None)) loaded
            Expect.equal (drillShell 1440.0 sheet) (Some DrillPanel) "Sheet, dann breit: Panel"
            Expect.equal (drillShell 412.0 sheet) (Some DrillSheet) "Sheet bleibt Sheet"
            Expect.isNone (drillShell 1440.0 loaded) "nichts offen"
            Expect.isNone (drillShell 412.0 loaded) "nichts offen, schmal"

        // Entscheidung Roman (Review zu budgeting-rp097): bei 1024 px blieb neben dem Panel kaum Platz für die Beträge.
        // Die Reports zeigen das Panel erst ab 1280 px, darunter das Sheet mit dem geklickten Monat.
        testCase "die Reports zeigen das Panel ab 1280 px, bei 1279 px und bei 1024 px das Sheet" <| fun () ->
            let opened = openCell (CategorySubject dining) (m 2026 10) loaded
            Expect.equal (drillShell 1279.0 opened) (Some DrillSheet) "1279 px"
            Expect.equal (drillShell 1280.0 opened) (Some DrillPanel) "1280 px"
            Expect.equal (drillShell 1024.0 opened) (Some DrillSheet) "1024 px wie die anderen Panels, hier noch Sheet"
            Expect.equal (opened.Drill |> Option.map (fun d -> d.Month)) (Some (m 2026 10)) "der geklickte Monat"
    ]

// ============================================
// Ins Kassenbuch (durch das Root-`update`)
// ============================================

let private rootModel (reports: Model) : State.Model =
    let settingsModel, _ = Components.Settings.State.init ()
    let rulesModel, _ = Components.Rules.State.init ()
    let ledgerModel, _ = Components.Ledger.State.init ()
    { CurrentPage = Reports
      Feedback = None
      Pwa = Pwa.initialState
      Settings = settingsModel
      Fetch = Components.Fetch.Types.init
      Rules = rulesModel
      Ledger = ledgerModel
      Budget = Components.Budget.Types.init ()
      Overview = Components.Overview.Types.init
      Reports = reports
      Wealth = Components.Reports.WealthTypes.initAt (System.DateTime(2026, 12, 1))
      Trend = Components.Reports.TrendTypes.initAt (System.DateTime(2026, 12, 1))
      Factsheets = Components.Factsheets.Types.initAt (System.DateTime(2026, 12, 1))
      SettingsReturn = Overview; Linking = State.noLinking; BudgetFace = BudgetFace.init }

let private dispatched (cmd: Elmish.Cmd<State.Msg>) : State.Msg list =
    let collected = ResizeArray<State.Msg>()
    cmd |> List.iter (fun effect -> effect collected.Add)
    List.ofSeq collected

[<Tests>]
let ledgerTests =
    testList "Buchungen zu einem Betrag: ins Kassenbuch" [
        testCase "„Im Kassenbuch zeigen“ ersetzt Konto, Filter und Chips des Kassenbuchs und öffnet es" <| fun () ->
            let start = rootModel (openCell (PayeeSubject (Some "Arbeitgeber")) (m 2026 11) loaded)
            let busy =
                { start with
                    Ledger =
                        { start.Ledger with
                            SelectedFilter = Some (Components.Ledger.Types.OneAccount (Guid.NewGuid()))
                            OnlyNeedsReview = true
                            SearchDraft = "Rewe"
                            Filters = { Components.Ledger.Types.noFilters with QuestionFor = Some lenaUser.Id; AmountMin = Some 5m; Search = Some "Rewe" } } }
            let model, cmd = State.update (State.ReportsMsg ShowDrillInLedger) busy
            Expect.equal model.Ledger.SelectedFilter (Some Components.Ledger.Types.AllAccounts) "Alle Konten"
            Expect.isFalse model.Ledger.OnlyNeedsReview "Chip „Zu prüfen“ aus"
            let november = Some ({ Quick = None; From = Some (DateTime(2026, 11, 1)); To = Some (DateTime(2026, 11, 30)) } : Components.Ledger.Types.DateRangeFilter)
            Expect.equal
                model.Ledger.Filters
                { Components.Ledger.Types.noFilters with CategoryIds = Set.singleton income; DateRange = november; Search = Some "Arbeitgeber" }
                "genau Kategorie, Zeitraum und Suche"
            Expect.equal model.Ledger.SearchDraft "Arbeitgeber" "das Suchfeld zeigt den Payee"
            Expect.equal model.Ledger.Entries Loading "die Liste lädt neu"
            Expect.contains (dispatched cmd) (State.NavigateTo Ledger) "ins Kassenbuch, ein neuer Eintrag im Verlauf"

        testCase "ohne Kategorie der Einnahmen bleibt die Seite stehen" <| fun () ->
            let start = rootModel (update (OpenDrill (PayeeSubject (Some "Arbeitgeber"), None, Some (m 2026 11))) loaded)
            let model, cmd = State.update (State.ReportsMsg ShowDrillInLedger) start
            Expect.equal model.Ledger.Filters start.Ledger.Filters "unverändert"
            Expect.isEmpty (dispatched cmd) "nichts"

        testCase "Betreten der Reports lädt BBs Kategorienliste, aus der die Id von „Inflow: Ready to Assign“ kommt" <| fun () ->
            let msgs = dispatched (State.pageLoadCmd Reports)
            Expect.contains msgs (State.LedgerMsg Components.Ledger.Types.EnsureCategoriesFresh) "Kategorienliste"

        testCase "eine Buchung öffnet sich im Kassenbuch" <| fun () ->
            let id = Guid.NewGuid()
            let _, cmd = State.update (State.ReportsMsg (OpenDrillEntry id)) (rootModel loaded)
            Expect.equal (dispatched cmd) [ State.NavigateTo (LedgerEntry id) ] "die Buchung"
    ]
