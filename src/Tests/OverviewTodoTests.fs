module OverviewTodoTests

// ledger-s1weh: „Zu tun“ auf der Übersicht. Welche Einträge in welcher Reihenfolge erscheinen, rechnet `todos` rein aus
// Budgetmonat, Kassenbuch-Zählern und Lena-Zahl; die Ziele laufen durch das echte Root-`update`, das Budget verbraucht
// den Eintrag beim Laden des Monats (`takeEntryAction`), „+ Buchung“ bleibt auf der Übersicht.

open System
open Expecto
open Shared.Domain
open Shared.Budgeting
open Types
open Components.Overview.Types

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private foodId = Guid.Parse "00000000-0000-0000-0000-0000000b1001"
let private drugstoreId = Guid.Parse "00000000-0000-0000-0000-0000000b1002"
let private clothesId = Guid.Parse "00000000-0000-0000-0000-0000000b1003"
let private entryId = Guid.Parse "00000000-0000-0000-0000-0000000b2001"

let private category (id: Guid) (name: string) (available: decimal) (underfunded: decimal option) : BudgetCategory =
    { Id = id; Name = name; Assigned = eur 0m; Activity = eur 0m; Available = eur available
      Underfunded = underfunded |> Option.map eur; Target = None; Pause = None; Deactivated = None }

let private monthOf (toBeBudgeted: decimal) (categories: BudgetCategory list) : BudgetMonth =
    { Month = "2026-11-01"; ToBeBudgeted = eur toBeBudgeted; MonthOverspent = None; PreviousMonthOverspent = None; MonthOverspentParts = None; PreviousMonthOverspentParts = None; OpenExpectedIncome = None; CopiedAt = None; Groups = [ { Name = "Laufend"; Categories = categories } ] }

/// Ein Monat ohne Aufgabe: nichts im Minus, kein Fehlbetrag, nichts zu verteilen.
let private quietMonth = monthOf 0m [ category clothesId "Kleidung" 143m None ]

let private inputs : TodoInputs =
    { Month = Some quietMonth; NeedsReview = 0; Questions = []; Me = withLena.Me; Today = DateTime(2026, 12, 20); ImportStand = Some "vor 2 Std."; IngLoginBlock = None; Consors = None }

/// Consors eingerichtet samt Depot, ohne Sperre und ohne „TAN nötig“ (banking-import-nqgt0).
let private consorsReady : ConsorsSettingsView =
    { HasUser = true; HasPin = true
      Depot = Some { DepotLabel = "Depot"; DepotKey = "4321"; DepotAccountName = "Consors-Depot" }
      LoginBlock = None; TanNeeded = false; SidecarConfigured = true }

/// `count` offene Fragen von `by` an `asked`.
let private asking (by: User) (asked: User) (count: int) : OpenQuestionView list =
    [ for _ in 1 .. count -> questionBetween by asked (Guid.NewGuid()) ]

/// Dasselbe als Buchungen, wie der Server sie nennt.
let private entriesOf (questions: OpenQuestionView list) : LedgerEntryView list =
    questions |> List.mapi (fun i question -> { questionEntry (i + 1) with OpenQuestion = Some question })

let private targetsOf (list: Todo list) = list |> List.map (fun t -> t.Target)

/// Zwei Kategorien im Minus, zusammen 22,54 €, bei 172,54 € Zu verteilen (budgeting-c6t9m).
let private twoOverdrawn =
    monthOf 172.54m [ category foodId "Lotto" -6.40m None; category drugstoreId "Geschenke" -16.14m None ]

[<Tests>]
let todoTests =
    testList "Zu tun der Übersicht" [
        testCase "Ohne Bedingung steht nichts da" <| fun () ->
            Expect.isEmpty (todos inputs) "leer"

        testCase "1: ungeprüfte Buchungen, Zeile 2 nennt den Import, eine in der Einzahl" <| fun () ->
            match todos { inputs with NeedsReview = 4 } with
            | [ todo ] ->
                Expect.equal todo.Target TodoReview "Ziel"
                Expect.equal todo.Title "4 neue Buchungen durchgehen" "Text"
                Expect.equal todo.Detail "Import vor 2 Std." "Zeile 2"
            | other -> failtestf "ein Eintrag erwartet: %A" other
            Expect.equal (todos { inputs with NeedsReview = 1 }).Head.Title "1 neue Buchung durchgehen" "Einzahl"
            Expect.equal (todos { inputs with NeedsReview = 1; ImportStand = None }).Head.Detail "Im Kassenbuch" "ohne bekannten Import"

        testCase "2: je Kategorie im Minus ein Eintrag mit dem Minus und Geld holen" <| fun () ->
            let month = monthOf 0m [ category foodId "Lebensmittel" -24.10m None; category drugstoreId "Drogerie" -0.10m None ]
            match todos { inputs with Month = Some month } |> List.filter (fun t -> t.Target <> TodoCoverAll) with
            | [ food; drugstore ] ->
                Expect.equal food.Target (TodoCover foodId) "Ziel Lebensmittel"
                Expect.equal food.Title "Lebensmittel ist überzogen" "Text"
                Expect.equal food.Detail "-24,10 € · Geld aus einer anderen Kategorie holen" "Zeile 2"
                Expect.equal drugstore.Target (TodoCover drugstoreId) "Ziel Drogerie"
            | other -> failtestf "zwei Einträge erwartet: %A" other

        // budgeting-c6t9m
        testCase "Zwei Kategorien im Minus: der Eintrag zum gemeinsamen Decken steht direkt vor den einzelnen" <| fun () ->
            let all = todos { inputs with Month = Some twoOverdrawn; NeedsReview = 1; Questions = asking romanUser lenaUser 1 }
            Expect.equal
                (all |> List.map (fun t -> t.Target, t.Title))
                [ TodoReview, "1 neue Buchung durchgehen"
                  TodoCoverAll, "2 Kategorien sind überzogen"
                  TodoCover foodId, "Lotto ist überzogen"
                  TodoCover drugstoreId, "Geschenke ist überzogen"
                  TodoDistribute, "172,54 € verteilen"
                  TodoQuestions lenaUser.Id, "1 Frage an Lena offen" ]
                "Reihenfolge und Zeile 1"
            Expect.equal all[1].Detail "22,54 € aus Zu verteilen decken" "Zeile 2 wie der Knopf in der Erklärung"
            Expect.equal (todoMark all[1].Target, todoActionLabel all[1].Target) (MarkError, "Zusammen decken") "Marke und Knopf"
            Expect.equal all[2].Detail "-6,40 € · Geld aus einer anderen Kategorie holen" "die einzelnen bleiben"

        testCase "Gemeinsam decken steht erst ab zwei Kategorien im Minus" <| fun () ->
            let one = monthOf 172.54m [ category foodId "Lotto" -6.40m None; category drugstoreId "Geschenke" 0m None ]
            Expect.equal (targetsOf (todos { inputs with Month = Some one })) [ TodoCover foodId; TodoDistribute ] "nur eine"
            let three = { twoOverdrawn with Groups = twoOverdrawn.Groups @ [ { Name = "Selten"; Categories = [ category clothesId "Kleidung" -1m None ] } ] }
            let all = todos { inputs with Month = Some three }
            Expect.equal (all.Head.Target, all.Head.Title, all.Head.Detail) (TodoCoverAll, "3 Kategorien sind überzogen", "23,54 € aus Zu verteilen decken") "drei über zwei Gruppen"

        // budgeting-xzcnk
        testCase "Gemeinsam decken steht bei jedem Stand von Zu verteilen direkt vor den einzelnen, bei nur einer Kategorie nie" <| fun () ->
            let one = monthOf 0m [ category foodId "Lotto" -6.40m None; category drugstoreId "Geschenke" 0m None ]
            for toBeBudgeted, first, last in
                [ 22.54m, [], [ TodoDistribute ]
                  10m, [], [ TodoDistribute ]
                  0m, [], []
                  -5m, [ TodoBalance (eur -5m, None) ], [] ] do
                let listed month = todos { inputs with Month = Some { month with ToBeBudgeted = eur toBeBudgeted } }
                let all = listed twoOverdrawn
                Expect.equal (targetsOf all) (first @ [ TodoCoverAll; TodoCover foodId; TodoCover drugstoreId ] @ last) $"{toBeBudgeted}: Reihenfolge"
                let coverAll = all |> List.find (fun t -> t.Target = TodoCoverAll)
                Expect.equal (coverAll.Title, coverAll.Detail) ("2 Kategorien sind überzogen", "22,54 € aus Zu verteilen decken") $"{toBeBudgeted}: Texte"
                Expect.equal (targetsOf (listed one)) (first @ [ TodoCover foodId ] @ last) $"{toBeBudgeted}: nur eine"

        testCase "2: Verfügbar genau null ist nicht im Minus" <| fun () ->
            let month = monthOf 0m [ category foodId "Lebensmittel" 0m None; category drugstoreId "Drogerie" -0.01m None ]
            Expect.equal (todos { inputs with Month = Some month } |> targetsOf) [ TodoCover drugstoreId ] "nur die unter null"

        testCase "3: Targets anwenden, wenn einer Kategorie Geld zum Target fehlt, Summe und 1 Kategorie" <| fun () ->
            let one = monthOf 0m [ category foodId "Lebensmittel" 10m (Some 60m); category clothesId "Kleidung" 143m (Some 0m) ]
            match todos { inputs with Month = Some one } with
            | [ todo ] ->
                Expect.equal todo.Target TodoApplyTargets "Ziel"
                Expect.equal todo.Title "Targets anwenden" "Text"
                Expect.equal todo.Detail "60,00 € für 1 Kategorie" "Einzahl"
            | other -> failtestf "ein Eintrag erwartet: %A" other
            let two = monthOf 0m [ category foodId "Lebensmittel" 10m (Some 60m); category clothesId "Kleidung" 1m (Some 40.5m) ]
            Expect.equal (todos { inputs with Month = Some two }).Head.Detail "100,50 € für 2 Kategorien" "Mehrzahl"

        testCase "3: ein pausiertes oder deaktiviertes Target zählt nicht" <| fun () ->
            let paused = { category foodId "Lebensmittel" 10m (Some 60m) with Pause = Some PausedInBb }
            let deactivated = { category clothesId "Kleidung" 10m (Some 60m) with Deactivated = Some true }
            Expect.isEmpty (todos { inputs with Month = Some (monthOf 0m [ paused; deactivated ]) }) "nichts"

        testCase "4: offene Fragen an Lena, eine in der Einzahl" <| fun () ->
            match todos { inputs with Questions = asking romanUser lenaUser 2 } with
            | [ todo ] ->
                Expect.equal todo.Target (TodoQuestions lenaUser.Id) "Ziel"
                Expect.equal todo.Title "2 Fragen an Lena offen" "Text"
                Expect.equal todo.Detail "Wartet auf Lena" "Zeile 2"
            | other -> failtestf "ein Eintrag erwartet: %A" other
            Expect.equal (todos { inputs with Questions = asking romanUser lenaUser 1 }).Head.Title "1 Frage an Lena offen" "Einzahl"

        // ledger-g6jy5
        testCase "Fragen an dich stehen zuerst, eigene Fragen an andere am Ende, jeder Nutzer sieht seine eigene Zahl" <| fun () ->
            let questions = asking lenaUser romanUser 2 @ asking romanUser lenaUser 1 @ asking romanUser maxUser 1 @ asking maxUser lenaUser 1
            let month = monthOf 120m [ category foodId "Lebensmittel" -1m None ]
            let seenBy (user: User) =
                todos { inputs with Month = Some month; NeedsReview = 1; Questions = questions; Me = Some user.Id }
                |> List.map (fun todo -> todo.Target, todo.Title)
            let between = [ TodoReview, "1 neue Buchung durchgehen"; TodoCover foodId, "Lebensmittel ist überzogen"; TodoDistribute, "120,00 € verteilen" ]
            Expect.equal
                (seenBy romanUser)
                ([ TodoMyQuestions, "2 Fragen an dich" ]
                 @ between
                 @ [ TodoQuestions lenaUser.Id, "1 Frage an Lena offen"; TodoQuestions maxUser.Id, "1 Frage an Max offen" ])
                "Roman"
            Expect.equal
                (seenBy lenaUser)
                ([ TodoMyQuestions, "2 Fragen an dich" ] @ between @ [ TodoQuestions romanUser.Id, "2 Fragen an Roman offen" ])
                "Lena"
            Expect.equal
                (seenBy maxUser)
                ([ TodoMyQuestions, "1 Frage an dich" ] @ between @ [ TodoQuestions lenaUser.Id, "1 Frage an Lena offen" ])
                "Max"

        testCase "Zeile 2 von Fragen an dich nennt, wer fragt und wann zuletzt" <| fun () ->
            let at (day: int) (hour: int) (question: OpenQuestionView) =
                { question with AskedAt = DateTime(2026, 12, day, hour, 14, 0, DateTimeKind.Local).ToUniversalTime() }
            let fromRoman, fromMax = questionBetween romanUser lenaUser (Guid.NewGuid()), questionBetween maxUser lenaUser (Guid.NewGuid())
            for questions, expected in
                [ [ at 20 20 fromRoman ], "Von Roman · heute 20:14"
                  [ at 19 8 fromRoman; at 20 20 fromRoman ], "Von Roman · zuletzt heute 20:14"
                  [ at 18 8 fromMax; at 19 20 fromRoman ], "Von Max und Roman · zuletzt gestern 20:14" ] do
                Expect.equal (askedByText (DateTime(2026, 12, 20)) questions) expected expected

        testCase "Bei drei Fragenden trennt Komma die ersten, und den letzten" <| fun () ->
            let by name = { questionBetween { romanUser with Name = name } lenaUser (Guid.NewGuid()) with AskedAt = DateTime(2026, 12, 1, 11, 0, 0, DateTimeKind.Utc) }
            Expect.stringStarts (askedByText (DateTime(2026, 12, 20)) [ by "Eva"; by "Max"; by "Roman" ]) "Von Eva, Max und Roman · zuletzt 01.12." "Aufzählung"

        testCase "Kennt BB den Nutzer des Geräts nicht, zählt jede offene Frage bei ihrem Gefragten" <| fun () ->
            let questions = asking lenaUser romanUser 1 @ asking romanUser lenaUser 2
            Expect.equal
                (todos { inputs with Questions = questions; Me = None } |> List.map (fun todo -> todo.Title))
                [ "1 Frage an Roman offen"; "2 Fragen an Lena offen" ]
                "Einträge"

        testCase "6: Zu verteilen über null ohne Eintrag 3" <| fun () ->
            match todos { inputs with Month = Some (monthOf 120m [ category clothesId "Kleidung" 143m None ]) } with
            | [ todo ] ->
                Expect.equal todo.Target TodoDistribute "Ziel"
                Expect.equal todo.Title "120,00 € verteilen" "Text"
                Expect.equal todo.Detail "Noch keiner Kategorie zugewiesen" "Zeile 2"
            | other -> failtestf "ein Eintrag erwartet: %A" other
            // Unter null steht statt 6 der Eintrag 0 (budgeting-q8m4z).
            Expect.equal (targetsOf (todos { inputs with Month = Some (monthOf -5m [ category clothesId "Kleidung" 143m None ]) })) [ TodoBalance (eur -5m, None) ] "unter null nicht"

        testCase "6 fehlt, solange Targets anwenden dasteht" <| fun () ->
            let month = monthOf 120m [ category foodId "Lebensmittel" 10m (Some 60m) ]
            Expect.equal (targetsOf (todos { inputs with Month = Some month })) [ TodoApplyTargets ] "nur 3"

        // ynab-sync-km6rx: Eintrag 5 (Buchung nicht in YNAB) entfällt, die Übersicht fragt `getEntriesNotInYnab` nicht mehr.
        testCase "Die Reihenfolge ist 1, 2, 3, 6, eigene Fragen an andere am Ende" <| fun () ->
            let month =
                monthOf 120m [ category foodId "Lebensmittel" -24.10m (Some 60m); category clothesId "Kleidung" 143m None ]
            let all = todos { inputs with Month = Some month; NeedsReview = 3; Questions = asking romanUser lenaUser 1 }
            Expect.equal (targetsOf all) [ TodoReview; TodoCover foodId; TodoApplyTargets; TodoQuestions lenaUser.Id ] "1 bis 3, dann 4"
            let withDistribute =
                todos { inputs with Month = Some (monthOf 120m [ category foodId "Lebensmittel" -1m None ]); NeedsReview = 1; Questions = asking romanUser lenaUser 1 }
            Expect.equal (targetsOf withDistribute) [ TodoReview; TodoCover foodId; TodoDistribute; TodoQuestions lenaUser.Id ] "4 am Ende"

        // budgeting-q8m4z: Zu verteilen im Minus steht direkt nach den Fragen an dich (ledger-g6jy5), vor dem Durchgehen und den
        // Kategorien im Minus; Eintrag 6 entfällt dann wie bisher.
        testCase "0: Zu verteilen unter null steht als Ausgleichen direkt nach den Fragen an dich, vor 1 und 2" <| fun () ->
            let month = monthOf -182.90m [ category foodId "Lebensmittel" -24.10m None; category clothesId "Kleidung" 143m None ]
            let all = todos { inputs with Month = Some month; NeedsReview = 3; Questions = asking romanUser lenaUser 1 }
            Expect.equal (targetsOf all) [ TodoBalance (eur -182.90m, None); TodoReview; TodoCover foodId; TodoQuestions lenaUser.Id ] "ohne Frage an dich zuerst, kein 6"
            let asked = todos { inputs with Month = Some month; NeedsReview = 3; Questions = asking lenaUser romanUser 1 }
            Expect.equal (targetsOf asked) [ TodoMyQuestions; TodoBalance (eur -182.90m, None); TodoReview; TodoCover foodId ] "nach der Frage an dich"
            let first = all.Head
            Expect.equal first.Title "Zu verteilen ist im Minus" "Text"
            Expect.equal first.Detail "-182,90 € · Geld aus Kategorien zurücknehmen" "Zeile 2"
            Expect.equal (all |> List.filter (fun t -> match t.Target with TodoBalance _ -> true | _ -> false) |> List.length) 1 "genau einer"

        // budgeting-wht0m
        testCase "Decken die erwarteten Einnahmen das Minus, steht es gelb als letzter Eintrag, überzogene Kategorien bleiben rot" <| fun () ->
            let month =
                { monthOf -182.90m [ category foodId "Lebensmittel" -24.10m None; category clothesId "Kleidung" 143m None ] with
                    OpenExpectedIncome = Some (eur 560m) }
            let all = todos { inputs with Month = Some month; NeedsReview = 3; Questions = asking romanUser lenaUser 1 }
            Expect.equal (targetsOf all) [ TodoReview; TodoCover foodId; TodoQuestions lenaUser.Id; TodoExpected ] "am Ende, kein Ausgleichen"
            Expect.equal (todoMark (TodoCover foodId)) MarkError "überzogen bleibt rot"
            let last = List.last all
            Expect.equal (last.Title, last.Detail) ("Erwartete Einnahmen decken das Minus", "-182,90 € · es kommen noch 560,00 €") "Texte"
            Expect.equal (todoMark last.Target) MarkAttention "gelb"

        // budgeting-wht0m
        testCase "Reichen die erwarteten Einnahmen nicht, bleibt Ausgleichen rot und nennt Summe und Rest" <| fun () ->
            let listed expected = todos { inputs with Month = Some { monthOf -182.90m [] with OpenExpectedIncome = expected } }
            match listed (Some (eur 150m)) with
            | [ todo ] ->
                Expect.equal todo.Target (TodoBalance (eur -182.90m, Some (eur 150m))) "Ausgleichen"
                Expect.equal todo.Detail "-182,90 € · 150,00 € erwartet, 32,90 € fehlen" "Zeile 2"
            | other -> failtestf "ein Eintrag erwartet: %A" other
            Expect.equal (targetsOf (listed (Some (eur 182.89m)))) [ TodoBalance (eur -182.90m, Some (eur 182.89m)) ] "ein Cent zu wenig"
            Expect.equal (targetsOf (listed (Some (eur 182.90m)))) [ TodoExpected ] "genau gedeckt"

        // budgeting-wht0m
        testCase "Ohne Minus steht zu den erwarteten Einnahmen nichts in Zu tun" <| fun () ->
            for amount in [ 0m; 120m ] do
                let listed = todos { inputs with Month = Some { monthOf amount [] with OpenExpectedIncome = Some (eur 560m) } }
                Expect.isFalse (targetsOf listed |> List.contains TodoExpected) $"{amount}"

        testCase "0: Zu verteilen genau null oder über null ergibt keinen Eintrag Ausgleichen" <| fun () ->
            for amount in [ 0m; 0.01m; 120m ] do
                let listed = todos { inputs with Month = Some (monthOf amount [ category clothesId "Kleidung" 143m None ]) }
                Expect.isFalse (listed |> List.exists (fun t -> match t.Target with TodoBalance _ -> true | _ -> false)) $"{amount}"

        testCase "0: Ausgleichen trägt die rote Marke, den Knopf Ausgleichen und einen eigenen Schlüssel" <| fun () ->
            let target = TodoBalance (eur -5m, None)
            Expect.equal (todoMark target) MarkError "rot"
            Expect.equal (todoActionLabel target) "Ausgleichen" "Knopf"
            let keys = [ target; TodoReview; TodoIngBlocked WrongPassword; TodoConsorsBlocked WrongPassword; TodoConsorsTan; TodoCoverAll; TodoCover foodId; TodoApplyTargets; TodoQuestions lenaUser.Id; TodoDistribute; TodoExpected ] |> List.map todoKey
            Expect.equal (List.distinct keys) keys "eindeutig"

        // banking-import-kxjj1, Skizze ING `Uebersicht`: eine Sperre der ING ist ein Eintrag mit gelbem Punkt nach
        // „neue Buchungen durchgehen“ und vor „Targets anwenden“.
        testCase "Eine Sperre der ING steht als Eintrag „ING-Abruf gesperrt“, ohne Sperre nicht" <| fun () ->
            let block kind = Some { Kind = kind; Codes = [ "9942" ]; RejectedAt = DateTime(2026, 12, 2) }
            let month = monthOf 0m [ category foodId "Lebensmittel" 10m (Some 60m) ]
            match todos { inputs with Month = Some month; NeedsReview = 2; IngLoginBlock = block WrongPassword } with
            | [ review; ing; targets ] ->
                Expect.equal review.Target TodoReview "zuerst die neuen Buchungen"
                Expect.equal ing.Target (TodoIngBlocked WrongPassword) "Ziel Karte ING"
                Expect.equal ing.Title "ING-Abruf gesperrt" "Titel"
                Expect.equal ing.Detail "Passwort abgelehnt · in den Einstellungen neu eingeben" "Detail bei falschem Passwort"
                Expect.equal targets.Target TodoApplyTargets "danach Targets"
            | other -> failtestf "drei Einträge erwartet: %A" other
            let refused = todos { inputs with IngLoginBlock = block LoginRefused }
            Expect.equal
                (refused |> List.map (fun t -> t.Detail))
                [ "Log-in in der ING-App fehlt · danach Verbindung testen" ]
                "Detail bei der anderen Ablehnung"
            Expect.isEmpty (todos { inputs with IngLoginBlock = None }) "ohne Sperre kein Eintrag"
            Expect.equal (todoMark (TodoIngBlocked LoginRefused)) MarkAttention "gelber Punkt"
            Expect.isTrue (todoDetailWraps (TodoIngBlocked WrongPassword)) "Zeile 2 bricht um, sie sagt, was zu tun ist"
            Expect.isFalse (todoDetailWraps TodoApplyTargets) "die übrigen kürzen"

        testCase "Die Sperre der ING kommt aus den gelesenen Einstellungen in Zu tun, ein Lesefehler lässt sie stehen" <| fun () ->
            let block = { Kind = LoginRefused; Codes = [ "9800" ]; RejectedAt = DateTime(2026, 12, 2) }
            let ing : IngSettingsView = { HasUser = true; HasPin = true; Accounts = []; LoginBlock = Some block; SidecarConfigured = true; Depots = [] }
            let settings : AppSettingsView =
                { Comdirect = None; DefaultAccountId = None; QuickAddAccountId = None; Ing = Some ing; Consors = None
                  Sync = { DaysToFetch = 30; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 360 } }
            let ready = { init with Month = Success quietMonth; Recent = Success []; Questions = Success [] }
            let blocked = Components.Overview.State.applyAnswer (BankSettingsLoaded (ready.TodoSourcesRequest, Ok settings)) ready
            Expect.equal (todoState blocked) (TodosShown [ { Target = TodoIngBlocked LoginRefused; Title = "ING-Abruf gesperrt"; Detail = ingBlockDetail LoginRefused } ]) "Eintrag"
            let failed = Components.Overview.State.applyAnswer (BankSettingsLoaded (blocked.TodoSourcesRequest, Error "weg")) blocked
            Expect.equal failed.IngLoginBlock (Some block) "Lesefehler: Stand bleibt"
            let lifted =
                Components.Overview.State.applyAnswer
                    (BankSettingsLoaded (blocked.TodoSourcesRequest, Ok { settings with Ing = Some { ing with LoginBlock = None } }))
                    blocked
            Expect.equal (todoState lifted) (TodosShown []) "Sperre aufgehoben"

        // banking-import-nqgt0: gebaut wie „ING-Abruf gesperrt“. Die Sperre von Consors fiele sonst nur im Sheet auf.
        testCase "„TAN nötig“ und eine Sperre bei Consors sind je ein Eintrag nach der ING, bei beidem nur die Sperre" <| fun () ->
            let block kind = Some { Kind = kind; Codes = [ "9942" ]; RejectedAt = DateTime(2026, 12, 2) }
            let month = monthOf 0m [ category foodId "Lebensmittel" 10m (Some 60m) ]
            let listed consors = todos { inputs with Month = Some month; NeedsReview = 2; IngLoginBlock = block LoginRefused; Consors = Some consors }
            for name, consors, expected in
                [ "TAN nötig", { consorsReady with TanNeeded = true },
                  Some { Target = TodoConsorsTan; Title = "Consors braucht eine TAN"; Detail = "In der Consorsbank-App erzeugen · in den Einstellungen eingeben" }
                  "Passwort falsch", { consorsReady with LoginBlock = block WrongPassword },
                  Some { Target = TodoConsorsBlocked WrongPassword; Title = "Consors-Abruf gesperrt"; Detail = "Passwort abgelehnt · in den Einstellungen neu eingeben" }
                  "andere Ablehnung", { consorsReady with LoginBlock = block LoginRefused },
                  Some { Target = TodoConsorsBlocked LoginRefused; Title = "Consors-Abruf gesperrt"; Detail = "Zugang im Online-Banking prüfen · danach Verbindung testen" }
                  "beides nach einem Schreibfehler", { consorsReady with TanNeeded = true; LoginBlock = block LoginRefused },
                  Some { Target = TodoConsorsBlocked LoginRefused; Title = "Consors-Abruf gesperrt"; Detail = "Zugang im Online-Banking prüfen · danach Verbindung testen" }
                  "nichts offen", consorsReady, None
                  // banking-import-ckk0h: nur die Karte sagt gelb „Nichts gewählt“.
                  "kein Depot gewählt", { consorsReady with Depot = None }, None
                  "nicht eingerichtet", { consorsReady with HasUser = false; HasPin = false }, None
                  // Die Karte sagt dann nur, dass Consors auf dem Server fehlt: der Eintrag führte ins Leere.
                  "ohne FinTS-Dienst", { consorsReady with TanNeeded = true; SidecarConfigured = false }, None ] do
                let list = listed consors
                Expect.equal (list |> List.map (fun t -> t.Target)) ([ TodoReview; TodoIngBlocked LoginRefused ] @ (expected |> Option.map (fun t -> t.Target) |> Option.toList) @ [ TodoApplyTargets ]) $"{name}: Folge"
                match expected with
                | Some todo -> Expect.contains list todo $"{name}: Text"
                | None -> ()

        testCase "Zeile 2 bricht nur bei den Einträgen zu einer Bank und bei den erwarteten Einnahmen um" <| fun () ->
            for target, wraps in
                [ TodoMyQuestions, false; TodoBalance (eur -5m, None), false; TodoReview, false; TodoIngBlocked WrongPassword, true
                  TodoConsorsBlocked WrongPassword, true; TodoConsorsTan, true; TodoCoverAll, false; TodoCover foodId, false
                  TodoApplyTargets, false; TodoDistribute, false; TodoQuestions lenaUser.Id, false; TodoExpected, true ] do
                Expect.equal (todoDetailWraps target) wraps $"{target}"

        testCase "Consors kommt aus den gelesenen Einstellungen in Zu tun, verschwindet nach der Anmeldung, ein Lesefehler lässt ihn stehen" <| fun () ->
            let settings consors : AppSettingsView =
                { Comdirect = None; DefaultAccountId = None; QuickAddAccountId = None; Ing = None; Consors = Some consors
                  Sync = { DaysToFetch = 30; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 360 } }
            let ready = { init with Month = Success quietMonth; Recent = Success []; Questions = Success [] }
            let read answer (model: Model) = Components.Overview.State.applyAnswer (BankSettingsLoaded (model.TodoSourcesRequest, answer)) model
            let shown (model: Model) = match todoState model with TodosShown list -> targetsOf list | other -> failtestf "Liste erwartet: %A" other
            let waiting = ready |> read (Ok (settings { consorsReady with TanNeeded = true }))
            Expect.equal (shown waiting) [ TodoConsorsTan ] "TAN nötig"
            Expect.equal (shown (waiting |> read (Error "weg"))) [ TodoConsorsTan ] "Lesefehler: Stand bleibt"
            Expect.equal (shown (waiting |> read (Ok (settings consorsReady)))) [] "angemeldet"

        testCase "Ohne Monat entfallen 2, 3 und 6, der Rest steht" <| fun () ->
            Expect.equal (targetsOf (todos { inputs with Month = None; NeedsReview = 1; Questions = asking romanUser lenaUser 1 })) [ TodoReview; TodoQuestions lenaUser.Id ] "1 und 4"

        testCase "Marken und Knöpfe: Gelb für 1, 3 und 6, Rot für 2, das Flag für 4" <| fun () ->
            for target, mark, label in
                [ TodoReview, MarkAttention, "Jetzt durchgehen"
                  TodoCover foodId, MarkError, "Geld holen"
                  TodoApplyTargets, MarkAttention, "Anwenden"
                  // banking-import-kqj13: der Knopf nennt das Ziel statt nur „Öffnen“.
                  TodoIngBlocked WrongPassword, MarkAttention, "Karte ING öffnen"
                  TodoConsorsBlocked WrongPassword, MarkAttention, "Karte Consors öffnen"
                  // Derselbe Knopf wie im Sheet „Abrufen“ (banking-import-nqgt0).
                  TodoConsorsTan, MarkAttention, "TAN eingeben"
                  TodoMyQuestions, MarkQuestion, "Ansehen"
                  TodoQuestions lenaUser.Id, MarkQuestion, "Öffnen"
                  TodoDistribute, MarkAttention, "Öffnen" ] do
                Expect.equal (todoMark target) mark $"Marke {target}"
                Expect.equal (todoActionLabel target) label $"Knopf {target}"
    ]

let private loaded : Model =
    { init with
        Month = Success quietMonth
        Recent = Success []
        Questions = Success []
        Me = withLena.Me
        Today = DateTime(2026, 12, 20) }

[<Tests>]
let todoStateTests =
    testList "Was der Block Zu tun zeigt" [
        testCase "Er wartet auf Monat, neueste Buchungen und offene Fragen" <| fun () ->
            for name, model in
                [ "Monat", { loaded with Month = Loading }
                  "Neueste", { loaded with Recent = NotAsked }
                  "Fragen", { loaded with Questions = Loading }
                  "Fragen nie angefragt", { loaded with Questions = NotAsked } ] do
                Expect.equal (todoState model) TodosLoading name

        testCase "Ohne Eintrag steht Alles erledigt, „+ Buchung“ ist dann gefüllt" <| fun () ->
            Expect.equal (todoState loaded) (TodosShown []) "leer"
            Expect.isFalse (Components.Overview.View.captureQuiet loaded) "gefüllt"

        // budgeting-c6t9m
        testCase "Nach dem Decken fehlen beim nächsten Betreten der gemeinsame und die einzelnen Einträge" <| fun () ->
            let listed (model: Model) = match todoState model with TodosShown list -> targetsOf list | other -> failtestf "Liste erwartet: %A" other
            let before = { loaded with Month = Success twoOverdrawn }
            Expect.equal (listed before) [ TodoCoverAll; TodoCover foodId; TodoCover drugstoreId; TodoDistribute ] "vorher"
            let entered, _ = Components.Overview.State.update (Entered (DateTime(2026, 11, 20))) before
            let covered = monthOf 150m [ category foodId "Lotto" 0m None; category drugstoreId "Geschenke" 0m None ]
            let after, _ = Components.Overview.State.update (MonthLoaded (entered.MonthRequest, Ok covered)) entered
            Expect.equal (after.Month, after.MonthRequest <> before.MonthRequest) (Success covered, true) "der Monat kommt beim Betreten neu"
            let settled = { after with Recent = loaded.Recent; Questions = loaded.Questions }
            Expect.equal (listed settled) [ TodoDistribute ] "nachher"
            // budgeting-xzcnk: gedeckt mit 10,00 € in Zu verteilen, danach steht der Weg zum Ausgleichen da.
            let minus = { settled with Month = Success { covered with ToBeBudgeted = eur -12.54m } }
            match todoState minus with
            | TodosShown [ todo ] ->
                Expect.equal (todo.Target, todo.Title) (TodoBalance (eur -12.54m, None), "Zu verteilen ist im Minus") "nur das Minus"
            | other -> failtestf "ein Eintrag erwartet: %A" other

        testCase "Mit Eintrag ist „+ Buchung“ ruhig, beim Laden auch" <| fun () ->
            let withReview = { loaded with NeedsReviewCount = 1 }
            Expect.equal (todoState withReview |> function TodosShown l -> targetsOf l | _ -> []) [ TodoReview ] "Eintrag"
            Expect.isTrue (Components.Overview.View.captureQuiet withReview) "ruhig"
            Expect.isTrue (Components.Overview.View.captureQuiet { loaded with Month = Loading }) "beim Laden"

        // budgeting-wht0m: nie groß, nie mit Hauptknopf; „+ Buchung“ ist dann die eine Hauptaktion, „Alles erledigt“ steht nicht da.
        testCase "Steht nur die Zeile zu den erwarteten Einnahmen da, hat Zu tun keinen Hauptknopf und „+ Buchung“ ist gefüllt" <| fun () ->
            let waiting = { loaded with Month = Success { monthOf -182.90m [] with OpenExpectedIncome = Some (eur 560m) } }
            let shown (model: Model) =
                match todoState model with
                | TodosShown todos ->
                    let first, rest = leadingTodo todos
                    first |> Option.map (fun todo -> todo.Target), targetsOf rest
                | other -> failtestf "Liste erwartet: %A" other
            Expect.equal (shown waiting) (None, [ TodoExpected ]) "nur die Zeile"
            Expect.isFalse (Components.Overview.View.captureQuiet waiting) "gefüllt"
            let withReview = { waiting with NeedsReviewCount = 1 }
            Expect.equal (shown withReview) (Some TodoReview, [ TodoExpected ]) "darunter, wenn es etwas zu tun gibt"
            Expect.isTrue (Components.Overview.View.captureQuiet withReview) "ruhig"

        testCase "Scheitern die Zähler, steht der Fehler statt eines falschen Alles erledigt" <| fun () ->
            Expect.equal (todoState { loaded with Recent = Failure "weg" }) (TodosFailed "weg") "Zähler"
            Expect.equal (todoState { loaded with Month = Failure "weg" }) (TodosFailed "weg") "Monat, sonst nichts"
            Expect.equal
                (todoState { loaded with Month = Failure "weg"; NeedsReviewCount = 2 } |> function TodosShown l -> targetsOf l | _ -> [])
                [ TodoReview ]
                "Monat fehlt, der Rest steht"

        // Bug aus dem Review zu ledger-p2hd0: ohne die Liste der Nutzer fielen Fragen an andere weg, die Übersicht zeigte
        // „Alles erledigt“. Seit ledger-g6jy5 kommen die Fragen mit Namen aus einer eigenen Antwort; scheitert sie, steht der
        // Fehler, auch wenn anderes zu tun ist: sonst fehlten die Fragen still.
        testCase "Scheitern die offenen Fragen, steht der Fehler statt Alles erledigt oder einer Liste ohne sie" <| fun () ->
            let failed = { loaded with Questions = Failure "weg" }
            Expect.equal (todoState failed) (TodosFailed "weg") "sonst nichts"
            Expect.equal (todoState { failed with NeedsReviewCount = 2 }) (TodosFailed "weg") "neben anderem"

        testCase "Scheitert ein späteres Laden der Fragen, bleibt der letzte Stand; eine überholte Antwort zählt nicht" <| fun () ->
            let apply msg model = Components.Overview.State.applyAnswer msg model
            let two = entriesOf (asking lenaUser romanUser 2)
            let entered = Components.Overview.State.beginEnter (DateTime(2026, 12, 20)) loaded
            let known = apply (QuestionsLoaded (entered.QuestionsRequest, Ok two)) entered
            let again = Components.Overview.State.beginReload known
            Expect.equal (apply (QuestionsLoaded (again.QuestionsRequest, Error "weg")) again).Questions (Success two) "der letzte Stand"
            Expect.equal (apply (QuestionsLoaded (entered.QuestionsRequest, Ok [])) again).Questions (Success two) "überholt"
            Expect.equal (apply (QuestionsLoaded (again.QuestionsRequest, Ok [])) again).Questions (Success []) "die jüngste gilt"

        testCase "Die Antwort der neuesten Buchungen bringt den Zähler mit, die Zahl an der Übersicht folgt" <| fun () ->
            let page : LedgerEntryPage =
                { Entries = []; TotalCount = 0; TotalAmount = eur 0m; DeletedCount = 0; NeedsReviewCount = 4; QuestionCounts = countsOf [ lenaUser.Id, 2 ]; WithoutCategoryCount = 0 }
            let answered = Components.Overview.State.applyAnswer (RecentLoaded (init.RecentRequest, Ok page)) init
            Expect.equal answered.NeedsReviewCount 4 "Zähler"
            Expect.equal (reviewCount answered) 4 "Zahl"
            Expect.equal (reviewCount init) 0 "unbekannt: keine Zahl"
            Expect.equal (Client.DesignSystem.Navigation.reviewCountLabel 4) "4 zu prüfen" "Wort zum Gelb"

        testCase "Der Zähler steht nur an der Übersicht und nur über null" <| fun () ->
            let navCount = Client.DesignSystem.Navigation.navCount
            Expect.equal (navCount 3 Client.DesignSystem.Navigation.Overview) (Some 3) "Übersicht"
            Expect.equal (navCount 1 Client.DesignSystem.Navigation.Overview) (Some 1) "eine"
            Expect.equal (navCount 0 Client.DesignSystem.Navigation.Overview) None "null: kein Zähler"
            for page in [ Client.DesignSystem.Navigation.Ledger; Client.DesignSystem.Navigation.Budget ] do
                Expect.equal (navCount 3 page) None (string page)

        // Review-Fund: Antworten waren nicht an ihre Anfrage gebunden. Überlappten Betreten und `CountsNeeded` (Start,
        // Import) oder `ReloadRequested` nach dem Erfassen, setzte eine langsame alte Antwort Zähler und Liste zurück.
        testCase "Eine Antwort auf eine überholte Anfrage setzt Zähler und Liste nicht zurück" <| fun () ->
            let page (needsReview: int) : LedgerEntryPage =
                { Entries = []; TotalCount = 0; TotalAmount = eur 0m; DeletedCount = 0; NeedsReviewCount = needsReview; QuestionCounts = Map.empty; WithoutCategoryCount = 0 }
            let apply msg model = Components.Overview.State.applyAnswer msg model
            let entered = Components.Overview.State.beginEnter (DateTime(2026, 11, 7)) init
            let counting = Components.Overview.State.beginCounts entered
            let afterNew = apply (RecentLoaded (counting.RecentRequest, Ok (page 5))) counting
            let afterOld = apply (RecentLoaded (entered.RecentRequest, Ok (page 2))) afterNew
            Expect.equal (reviewCount afterOld) 5 "die alte Antwort nach der neuen ändert nichts"
            let failedOld = apply (RecentLoaded (entered.RecentRequest, Error "weg")) counting
            Expect.equal failedOld.Recent counting.Recent "ein altes Scheitern auch nicht"

        // Review-Fund zu banking-import-kxjj1: Sync-Historie und Sperre der ING trugen keine Anfrage-Nummer. Kam die Antwort
        // eines älteren Ladens nach der eines neueren (zwei Abrufe kurz hintereinander), setzte sie den Stand des Imports
        // und die Sperre der ING zurück. Beide laden im selben Zug und tragen dieselbe Nummer (`TodoSourcesRequest`).
        testCase "Eine späte Antwort auf ein älteres Laden setzt Stand des Imports und Sperre der ING nicht zurück" <| fun () ->
            let apply msg model = Components.Overview.State.applyAnswer msg model
            let now = DateTime(2026, 11, 7, 12, 0, 0)
            let sessionAt (minutesAgo: float) : SyncSession =
                let at = now.AddMinutes(-minutesAgo)
                { Id = SyncSessionId (Guid.NewGuid()); StartedAt = at; CompletedAt = Some at; Status = SyncSessionStatus.Completed
                  Trigger = Manual; Counts = emptyFetchCounts
                  Banks = [ { Bank = ImportBank.Comdirect; Outcome = BankRan (emptyFetchCounts, None) } ] }
            let settings (block: BankLoginBlock option) : AppSettingsView =
                { Comdirect = None; DefaultAccountId = None; QuickAddAccountId = None
                  Ing = Some { HasUser = true; HasPin = true; Accounts = []; LoginBlock = block; SidecarConfigured = true; Depots = [] }
                  Consors = None
                  Sync = { DaysToFetch = 30; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 360 } }
            let older = Components.Overview.State.beginEnter (DateTime(2026, 11, 7)) init
            let newer = Components.Overview.State.beginReload older
            let fresh =
                newer
                |> apply (SyncHistoryLoaded (newer.TodoSourcesRequest, now, Ok [ sessionAt 5.0 ]))
                |> apply (BankSettingsLoaded (newer.TodoSourcesRequest, Ok (settings None)))
            let stale =
                fresh
                |> apply (SyncHistoryLoaded (older.TodoSourcesRequest, now, Ok [ sessionAt 300.0 ]))
                |> apply (BankSettingsLoaded (older.TodoSourcesRequest, Ok (settings (Some { Kind = LoginRefused; Codes = [ "9800" ]; RejectedAt = now }))))
            Expect.equal stale.ImportStands [ ImportBank.Comdirect, "vor 5 Min." ] "Stand je Bank bleibt der neuere"
            Expect.equal stale.ImportStand (Some "vor 5 Min.") "Stand in Eintrag 1 bleibt der neuere"
            Expect.equal stale.IngLoginBlock None "die alte Sperre kommt nicht zurück"

        // banking-import-kxjj1: die Antwort der Sync-Historie füllt beide Stände, je Bank für die Kopfzeile und den jüngsten
        // für Eintrag 1.
        testCase "Die Sync-Historie füllt den Stand je Bank und den jüngsten Stand für Eintrag 1" <| fun () ->
            let now = DateTime(2026, 11, 7, 12, 0, 0)
            let session (minutesAgo: float) (bank: ImportBank) : SyncSession =
                let at = now.AddMinutes(-minutesAgo)
                { Id = SyncSessionId (Guid.NewGuid()); StartedAt = at; CompletedAt = Some at; Status = SyncSessionStatus.Completed
                  Trigger = Manual; Counts = emptyFetchCounts; Banks = [ { Bank = bank; Outcome = BankRan (emptyFetchCounts, None) } ] }
            let entered = Components.Overview.State.beginEnter (DateTime(2026, 11, 7)) init
            let answered =
                Components.Overview.State.applyAnswer
                    (SyncHistoryLoaded (entered.TodoSourcesRequest, now, Ok [ session 4320.0 ImportBank.Comdirect; session 120.0 ImportBank.Ing ]))
                    entered
            Expect.equal answered.ImportStands [ ImportBank.Ing, "vor 2 Std."; ImportBank.Comdirect, "vor 3 Tagen" ] "je Bank, ING zuerst"
            Expect.equal answered.ImportStand (Some "vor 2 Std.") "der jüngste über beide Banken"

        testCase "Der Stand des Imports: je Bank die jüngste abgeschlossene Sitzung, in der sie ohne Problem lief" <| fun () ->
            let session (minutesAgo: float) (status: SyncSessionStatus) (banks: BankFetch list) : SyncSession =
                let at = DateTime(2026, 11, 7, 12, 0, 0).AddMinutes(-minutesAgo)
                { Id = SyncSessionId (Guid.NewGuid()); StartedAt = at.AddMinutes(-1.0); CompletedAt = Some at; Status = status
                  Trigger = Manual; Counts = emptyFetchCounts; Banks = banks }
            let ran bank = { Bank = bank; Outcome = BankRan (emptyFetchCounts, None) }
            let now = DateTime(2026, 11, 7, 12, 0, 0)
            let sessions =
                [ session 4320.0 SyncSessionStatus.Completed [ ran ImportBank.Ing; ran ImportBank.Comdirect ]
                  session 300.0 SyncSessionStatus.Completed [ ran ImportBank.Ing ]
                  session 60.0 SyncSessionStatus.Completed
                      [ { Bank = ImportBank.Ing; Outcome = BankRan (emptyFetchCounts, Some "abgelehnt") }; ran ImportBank.Comdirect ]
                  // Jünger als der letzte Lauf jeder Bank: zählte ein Überspringen als Import, stünde hier „vor 30 Min.“.
                  session 30.0 SyncSessionStatus.Completed
                      [ { Bank = ImportBank.Ing; Outcome = BankSkipped (LoginBlocked "gesperrt") }
                        { Bank = ImportBank.Comdirect; Outcome = BankSkipped NotConnected } ]
                  session 5.0 (SyncSessionStatus.Failed "x") [ ran ImportBank.Ing ] ]
            let stands = lastImportByBank sessions |> List.map (fun (bank, at) -> bank, importStandText now at)
            Expect.equal
                stands
                [ ImportBank.Ing, "vor 5 Std."; ImportBank.Comdirect, "vor 1 Std." ]
                "ING ohne Ablehnung und Sperre, Comdirect ohne das Überspringen, nie eine gescheiterte Sitzung; ING zuerst"
            Expect.equal (lastImportAt sessions |> Option.map (importStandText now)) (Some "vor 1 Std.") "jüngster Stand beider Banken"
            Expect.equal
                (lastImportByBank [ session 30.0 SyncSessionStatus.Completed [ ran ImportBank.Comdirect ] ] |> List.map fst)
                [ ImportBank.Comdirect ]
                "nur eine Bank bekannt: nur sie"
            // banking-import-nqgt0: Consors bucht nichts, die Zeile „Import: …“ und Eintrag 1 nennen es nicht.
            Expect.equal
                (lastImportByBank [ session 5.0 SyncSessionStatus.Completed [ ran ImportBank.Consors ]; session 60.0 SyncSessionStatus.Completed [ ran ImportBank.Ing ] ] |> List.map fst)
                [ ImportBank.Ing ]
                "ohne Consors"
            Expect.equal (lastImportAt [ session 5.0 SyncSessionStatus.Completed [ ran ImportBank.Consors ] ]) None "ein Lauf nur mit Consors ist kein Import"
            Expect.equal (lastImportAt []) None "ohne Sitzung"
            Expect.equal (importStandText now (now.AddSeconds -20.0)) "gerade eben" "Sekunden"
            Expect.equal (importStandText now (now.AddMinutes -5.0)) "vor 5 Min." "Minuten"
            Expect.equal (importStandText now (now.AddDays -1.5)) "vor 1 Tag" "ein Tag"
            Expect.equal (importStandText now (now.AddDays -3.0)) "vor 3 Tagen" "Tage"

        testCase "Die Zeile unter „Übersicht“ nennt den Stand je Bank, ohne bekannten Import fehlt sie" <| fun () ->
            Expect.equal
                (importLine [ ImportBank.Ing, "vor 2 Std."; ImportBank.Comdirect, "vor 3 Tagen" ])
                (Some "Import: ING vor 2 Std. · Comdirect vor 3 Tagen")
                "Skizze ING `Uebersicht`"
            Expect.equal (importLine [ ImportBank.Comdirect, "vor 3 Tagen" ]) (Some "Import: Comdirect vor 3 Tagen") "nur eine Bank"
            Expect.equal (importLine []) None "kein Import bekannt: keine Zeile, wie Eintrag 1 nichts behauptet"
    ]

// ============================================
// Ziele der Einträge und „+ Buchung“ durch das Root-`update`
// ============================================

let private rootModel (page: Page) : State.Model =
    let settingsModel, _ = Components.Settings.State.init ()
    let rulesModel, _ = Components.Rules.State.init ()
    let ledgerModel, _ = Components.Ledger.State.init ()
    { CurrentPage = page
      Feedback = None
      Pwa = Pwa.initialState
      Settings = settingsModel
      Fetch = Components.Fetch.Types.init
      Rules = rulesModel
      Ledger = ledgerModel
      Budget = Components.Budget.Types.init ()
      Overview = Components.Overview.Types.init
      Reports = Components.Reports.Types.initAt (System.DateTime(2026, 12, 1))
      Wealth = Components.Reports.WealthTypes.initAt (System.DateTime(2026, 12, 1))
      Trend = Components.Reports.TrendTypes.initAt (System.DateTime(2026, 12, 1))
      Factsheets = Components.Factsheets.Types.initAt (System.DateTime(2026, 12, 1))
      SettingsReturn = Overview; Linking = State.noLinking; BudgetFace = BudgetFace.init }

let private dispatched (cmd: Elmish.Cmd<State.Msg>) : State.Msg list =
    let collected = ResizeArray<State.Msg>()
    cmd |> List.iter (fun effect -> effect collected.Add)
    List.ofSeq collected

/// Das Budget beim Betreten: Rahmen da, der laufende Monat wird mit Generation 3 geholt.
let private budgetEntering : Components.Budget.Types.Model =
    { Components.Budget.Types.init () with
        OnPage = Components.Budget.Types.BudgetPageShown
        Frame =
            Success
                { CurrentMonth = "2026-11-01"; Months = [ "2026-11-01" ]; CategoryOrder = [ foodId; clothesId ]
                  MonthStartHidden = [] }
        Month = Loading
        MonthGeneration = 3 }

let private budgetMonth = monthOf 0m [ category foodId "Lebensmittel" -24.10m (Some 60m); category clothesId "Kleidung" 143m None ]

let private december = "2026-12-01"

let private monthFor (month: string) : BudgetMonth = { budgetMonth with Month = month }

/// Der Rahmen mit November als laufendem Monat und Dezember als Folgemonat.
let private twoMonthFrame : RemoteData<BudgetFrame> =
    Success
        { CurrentMonth = "2026-11-01"; Months = [ "2026-11-01"; december ]; CategoryOrder = [ foodId; clothesId ]
          MonthStartHidden = [] }

/// Betritt die Budget-Seite; beim frischen Betreten antwortet der Rahmen.
let private enterBudget (budget: Components.Budget.Types.Model) : Components.Budget.Types.Model =
    let update msg model =
        let next, _, _ = Components.Budget.State.update msg model
        next
    let fresh = snd (Components.Budget.Inspector.enterPage budget) = Components.Budget.Inspector.FreshEntry
    let entered = update Components.Budget.Types.PageEntered budget
    match entered.Frame with
    | Success frame when fresh -> update (Components.Budget.Types.FrameLoaded (Ok frame)) entered
    | _ -> entered

/// Die Antwort des Servers mit dem gezeigten Monat auf dem Weg, den die Abfrage nimmt (`Reloaded` beim stillen
/// Neu-Lesen, sonst `Loaded`).
let private monthAnswer (monthOfKey: string -> BudgetMonth) (entered: Components.Budget.Types.Model) : Components.Budget.Types.Msg =
    let answer = Ok (monthOfKey (Components.Budget.Month.shownMonth entered |> Option.get))
    let quiet =
        match entered.Month with
        | Success _ -> not (Components.Budget.Month.monthChanging entered)
        | _ -> false
    if quiet then Components.Budget.Types.Reloaded (entered.MonthGeneration, answer)
    else Components.Budget.Types.Loaded (entered.MonthGeneration, answer)

/// Betritt die Budget-Seite und liest den gezeigten Monat.
let private enterAndAnswer (budget: Components.Budget.Types.Model) : Components.Budget.Types.Model =
    let entered = enterBudget budget
    let answered, _, _ = Components.Budget.State.update (monthAnswer monthFor entered) entered
    answered

/// Der laufende Monat mit zwei Kategorien im Minus samt Überziehung, wie ihn der Server liefert (budgeting-c6t9m).
let private overspentMonth = { twoOverdrawn with MonthOverspent = Some (eur -22.54m) }

[<Tests>]
let todoTargetTests =
    testList "Ziele aus Zu tun" [
        testCase "1 öffnet das Durchgehen, der Filter des Kassenbuchs bleibt" <| fun () ->
            let start = rootModel Overview
            let model, cmd = State.update (State.OpenOverviewTodo TodoReview) start
            Expect.equal (dispatched cmd) [ State.NavigateTo Review ] "ins Durchgehen"
            Expect.equal model.Ledger.OnlyNeedsReview start.Ledger.OnlyNeedsReview "kein Filter Zu prüfen"
            Expect.equal model.Ledger.SelectedFilter start.Ledger.SelectedFilter "Konto unverändert"

        testCase "Die Sperre der ING öffnet die Einstellungen, die Karte ING rollt ins Bild" <| fun () ->
            let model, cmd = State.update (State.OpenOverviewTodo (TodoIngBlocked WrongPassword)) (rootModel Overview)
            Expect.isTrue model.Settings.RevealIngCard "Karte ING ins Bild"
            Expect.contains (dispatched cmd) (State.NavigateTo Settings) "in die Einstellungen"
            let settings, _ = Components.Settings.State.update Components.Settings.Types.IngCardRevealed model.Settings
            Expect.isFalse settings.RevealIngCard "einmal gerollt"

        // banking-import-nqgt0: „TAN eingeben“ und beide Einträge zu Consors gehen denselben Weg. Stehen die Einstellungen
        // schon offen, liest die Seite die Sicht nach, damit das TAN-Feld dasteht.
        testCase "Die Einträge zu Consors öffnen die Einstellungen an der Karte Consors, auf den Einstellungen liest die Karte nach" <| fun () ->
            for target in [ TodoConsorsTan; TodoConsorsBlocked WrongPassword ] do
                let model, cmd = State.update (State.OpenOverviewTodo target) (rootModel Overview)
                Expect.isTrue model.Settings.RevealConsorsCard $"{target}: Karte Consors ins Bild"
                Expect.isFalse model.Settings.RevealIngCard $"{target}: nicht die Karte ING"
                Expect.equal (dispatched cmd) [ State.NavigateTo Settings ] $"{target}: in die Einstellungen"
                let there, reread = State.update (State.OpenOverviewTodo target) (rootModel Settings)
                Expect.isTrue there.Settings.RevealConsorsCard $"{target}: schon dort, ins Bild"
                Expect.equal (dispatched reread) [ State.SettingsMsg Components.Settings.Types.RereadBankViews ] $"{target}: still nachlesen"

        testCase "TAN eingeben im Sheet Abrufen schließt es und führt zur Karte Consors" <| fun () ->
            let model, cmd = State.update (State.FetchMsg Components.Fetch.Types.TanEntryRequested) { rootModel Overview with Fetch = { Components.Fetch.Types.init with IsOpen = true } }
            Expect.isFalse model.Fetch.IsOpen "zu"
            Expect.equal (dispatched cmd) [ State.OpenOverviewTodo TodoConsorsTan ] "wie der Eintrag in Zu tun"

        testCase "Jetzt durchgehen im Sheet Abrufen führt ins Durchgehen" <| fun () ->
            let model, cmd = State.update (State.FetchMsg Components.Fetch.Types.ReviewRequested) (rootModel Overview)
            let follow = dispatched cmd |> List.filter (function State.OpenOverviewTodo _ -> true | _ -> false)
            Expect.equal follow [ State.OpenOverviewTodo TodoReview ] "über Eintrag 1"
            let _, next = State.update follow.Head model
            Expect.equal (dispatched next) [ State.NavigateTo Review ] "ins Durchgehen"

        testCase "4 öffnet das Kassenbuch mit Filter An Lena, die übrigen Filter leer" <| fun () ->
            let start = rootModel Overview
            let filtered =
                { start with
                    Ledger =
                        { start.Ledger with
                            OnlyNeedsReview = true
                            Filters = { start.Ledger.Filters with Search = Some "Rewe" } } }
            let model, cmd = State.update (State.OpenOverviewTodo (TodoQuestions lenaUser.Id)) filtered
            Expect.equal model.Ledger.Filters.QuestionFor (Some lenaUser.Id) "An Lena"
            Expect.isFalse model.Ledger.OnlyNeedsReview "nicht Zu prüfen"
            Expect.equal model.Ledger.Filters.Search None "Suche leer"
            Expect.contains (dispatched cmd) (State.NavigateTo Ledger) "ins Kassenbuch"

        testCase "Fragen an dich öffnet die Seite mit der eigenen Schlange" <| fun () ->
            let _, cmd = State.update (State.OpenOverviewTodo TodoMyQuestions) (rootModel Overview)
            Expect.equal (dispatched cmd) [ State.NavigateTo Questions ] "Seite"

        testCase "6 öffnet das Budget" <| fun () ->
            let _, cmd = State.update (State.OpenOverviewTodo TodoDistribute) (rootModel Overview)
            Expect.contains (dispatched cmd) (State.NavigateTo Budget) "Budget"

        testCase "2 öffnet nach dem Laden die Kategorie im Tab Geld mit Holen, vorbelegt mit dem Minus" <| fun () ->
            let model, cmd = State.update (State.OpenOverviewTodo (TodoCover foodId)) (rootModel Overview)
            Expect.contains (dispatched cmd) (State.NavigateTo Budget) "Budget"
            let budget = { model.Budget with Frame = budgetEntering.Frame; Month = Loading; MonthGeneration = 3 }
            let loaded, _, _ = Components.Budget.State.update (Components.Budget.Types.Loaded (3, Ok budgetMonth)) budget
            Expect.equal (loaded.Selected |> Option.map (fun s -> s.CategoryId)) (Some foodId) "die Kategorie"
            Expect.equal loaded.Tab Components.Budget.Types.MoneyTab "Tab Geld"
            match loaded.TabMoney, loaded.Month with
            | Some tab, Success month ->
                Expect.equal tab.Mode Components.Budget.Types.TakeMode "Holen"
                Expect.equal (Components.Budget.Moves.transferAmount month tab) (Some 24.10m) "das Minus vorbelegt"
            | _ -> failtest "Tab Geld erwartet"
            Expect.isNone loaded.EntryAction "verbraucht"
            let again, _, _ = Components.Budget.State.update (Components.Budget.Types.Reloaded (3, Ok budgetMonth)) { loaded with Selected = None }
            Expect.isNone again.Selected "das nächste Laden wählt nichts"

        // budgeting-q8m4z
        testCase "0 öffnet nach dem Laden des laufenden Monats das Sheet Minus ausgleichen" <| fun () ->
            // Auch die gelbe Zeile zu den erwarteten Einnahmen (budgeting-wht0m).
            for target, expected in [ TodoBalance (eur -5m, None), None; TodoExpected, Some (eur 560m) ] do
                let model, cmd = State.update (State.OpenOverviewTodo target) (rootModel Overview)
                Expect.contains (dispatched cmd) (State.NavigateTo Budget) "Budget"
                let budget = { model.Budget with Frame = budgetEntering.Frame; Month = Loading; MonthGeneration = 3 }
                let minus = { budgetMonth with ToBeBudgeted = eur -5m; OpenExpectedIncome = expected }
                let loaded, _, _ = Components.Budget.State.update (Components.Budget.Types.Loaded (3, Ok minus)) budget
                Expect.equal (loaded.Balance |> Option.map (fun s -> s.Month)) (Some "2026-11-01") "Sheet offen"
                Expect.isNone loaded.EntryAction "verbraucht"

        // budgeting-c6t9m
        testCase "Zusammen decken öffnet die Erklärung im laufenden Monat, auch wenn das Budget den Dezember zeigte, und deckt nichts" <| fun () ->
            let onDecember =
                { budgetEntering with
                    Frame = twoMonthFrame
                    ChosenMonth = Some december
                    Month = Success (monthFor december)
                    Freshness = Components.Budget.Types.MonthRead }
            let waitingForReturn = onDecember |> Components.Budget.Inspector.selectCategory foodId |> Components.Budget.Inspector.leaveForEntry
            for name, budget in [ "Dezember gewählt", onDecember; "Rückkehr in den Dezember steht an", waitingForReturn ] do
                let model, cmd = State.update (State.OpenOverviewTodo TodoCoverAll) { rootModel Overview with Budget = budget }
                Expect.equal (dispatched cmd) [ State.NavigateTo Budget ] $"{name}: nur der Weg zum Budget"
                let entered = enterBudget model.Budget
                Expect.isNone entered.Explanation $"{name}: vor der Antwort zu"
                let opened, answerCmd, _ = Components.Budget.State.update (monthAnswer (fun key -> { overspentMonth with Month = key }) entered) entered
                Expect.equal (Components.Budget.Month.shownMonth opened) (Some "2026-11-01") $"{name}: der laufende Monat"
                Expect.equal (opened.Explanation |> Option.map (fun e -> e.Month, e.Call)) (Some ("2026-11-01", Components.Budget.Overspent.CoverIdle)) $"{name}: offen, nichts gesendet"
                Expect.isEmpty answerCmd $"{name}: kein Aufruf nach dem frischen Lesen"
                Expect.equal (opened.CoverCalls, opened.CoverPending) (0, None) $"{name}: kein assignMany"
                Expect.isNone opened.EntryAction $"{name}: verbraucht"
                Expect.equal
                    (Components.Budget.Month.explanationCoverMonth opened |> Option.bind Components.Budget.Overspent.coverPlan |> Option.map Components.Budget.Overspent.coverButtonText)
                    (Some "22,54 € aus Zu verteilen decken")
                    $"{name}: der Knopf steht und ist frei"

        testCase "3 öffnet nach dem Laden den Dialog Targets anwenden" <| fun () ->
            let model, _ = State.update (State.OpenOverviewTodo TodoApplyTargets) (rootModel Overview)
            let budget = { model.Budget with Frame = budgetEntering.Frame; Month = Loading; MonthGeneration = 3 }
            Expect.equal budget.Targets Components.Budget.Types.TargetsClosed "vor dem Laden zu"
            let loaded, cmd, _ = Components.Budget.State.update (Components.Budget.Types.Loaded (3, Ok budgetMonth)) budget
            Expect.notEqual loaded.Targets Components.Budget.Types.TargetsClosed "Dialog offen"
            Expect.isNonEmpty cmd "die Vorschau wird geholt"
            Expect.isNone loaded.EntryAction "verbraucht"

        testCase "Solange der Monat veraltet ist, wartet der Eintrag" <| fun () ->
            let stale =
                { budgetEntering with
                    Month = Success budgetMonth
                    Freshness = Components.Budget.Types.MonthStale
                    EntryAction = Some (Components.Budget.Types.CoverFromOverview foodId) }
            let waited, _ = Components.Budget.State.takeEntryAction stale
            Expect.isSome waited.EntryAction "wartet"
            Expect.isNone waited.Selected "noch nichts gewählt"

        // Bug (Review ledger-s1weh): stand eine Rückkehr an (Buchung aus dem Budget angetippt), nahm das Betreten den Weg
        // `KeptPage` und behielt den gewählten Folgemonat; „Targets anwenden“ aus „Zu tun“ öffnete den Dialog im Dezember.
        testCase "3 aus Zu tun öffnet den Dialog im laufenden Monat, auch wenn das Budget auf eine Rückkehr in den Dezember wartet" <| fun () ->
            let waiting =
                { budgetEntering with
                    Frame = twoMonthFrame
                    ChosenMonth = Some december
                    Month = Success (monthFor december)
                    Freshness = Components.Budget.Types.MonthRead }
                |> Components.Budget.Inspector.selectCategory foodId
                |> Components.Budget.Inspector.leaveForEntry
            let start = { rootModel Overview with Budget = waiting }
            let model, _ = State.update (State.OpenOverviewTodo TodoApplyTargets) start
            let opened = enterAndAnswer model.Budget
            Expect.equal (Components.Budget.Month.shownMonth opened) (Some "2026-11-01") "der laufende Monat"
            Expect.equal opened.Targets Components.Budget.Types.PreviewLoading "Dialog offen"
            Expect.isNone opened.EntryAction "verbraucht"

        // Bug (Review ledger-s1weh): `takeEntryAction` handelte in jedem gezeigten Monat.
        testCase "Zeigt das Budget einen anderen als den laufenden Monat, verfällt der Eintrag ohne Wirkung" <| fun () ->
            let december' =
                { budgetEntering with
                    Frame = twoMonthFrame
                    ChosenMonth = Some december
                    Month = Success (monthFor december)
                    Freshness = Components.Budget.Types.MonthRead
                    EntryAction = Some Components.Budget.Types.ApplyTargetsFromOverview }
            let taken, _ = Components.Budget.State.takeEntryAction december'
            Expect.equal taken.Targets Components.Budget.Types.TargetsClosed "kein Dialog im Dezember"
            Expect.isNone taken.EntryAction "verbraucht"

        // Bug (Review ledger-s1weh): scheiterte der Monat, blieb der Eintrag liegen und sprang beim nächsten Laden auf.
        testCase "Scheitert der Monat, verfällt der Eintrag, das nächste Laden öffnet nichts" <| fun () ->
            let entering = { budgetEntering with EntryAction = Some Components.Budget.Types.ApplyTargetsFromOverview }
            let failed, _, _ = Components.Budget.State.update (Components.Budget.Types.Loaded (3, Error "YNAB antwortet nicht")) entering
            Expect.isNone failed.EntryAction "verbraucht"
            let retried = { failed with Month = Loading; MonthGeneration = 4 }
            let loaded, _, _ = Components.Budget.State.update (Components.Budget.Types.Loaded (4, Ok budgetMonth)) retried
            Expect.equal loaded.Targets Components.Budget.Types.TargetsClosed "kein Dialog"

        // Bug (Review ledger-s1weh): scheiterte das stille Neu-Lesen, blieb der Eintrag liegen.
        testCase "Scheitert das stille Neu-Lesen, verfällt der Eintrag" <| fun () ->
            let quiet =
                { budgetEntering with
                    Month = Success budgetMonth
                    Freshness = Components.Budget.Types.MonthStale
                    EntryAction = Some (Components.Budget.Types.CoverFromOverview foodId) }
            let failed, _, _ = Components.Budget.State.update (Components.Budget.Types.Reloaded (3, Error "YNAB antwortet nicht")) quiet
            Expect.isNone failed.EntryAction "verbraucht"
            Expect.isNone failed.Selected "nichts gewählt"

        // Bug (Review ledger-s1weh): scheiterte schon der Rahmen, kam nie ein Monat, der Eintrag blieb liegen.
        testCase "Scheitert der Rahmen, verfällt der Eintrag" <| fun () ->
            let entering =
                { budgetEntering with Frame = Loading; EntryAction = Some Components.Budget.Types.ApplyTargetsFromOverview }
            let failed, _, _ = Components.Budget.State.update (Components.Budget.Types.FrameLoaded (Error "YNAB antwortet nicht")) entering
            Expect.isNone failed.EntryAction "verbraucht"

        // Bug (Review ledger-s1weh): verließ Roman die Seite vor der Antwort, sprang der Eintrag beim nächsten Betreten auf.
        testCase "Wer die Seite vor der Antwort verlässt, findet den Eintrag beim nächsten Betreten nicht mehr" <| fun () ->
            let entering = { budgetEntering with EntryAction = Some Components.Budget.Types.ApplyTargetsFromOverview }
            let left, _, _ = Components.Budget.State.update Components.Budget.Types.PageLeft entering
            Expect.isNone left.EntryAction "gelöscht"

        // Bug (Review ledger-s1weh): eine Antwort, die vor dem Tipp auf „Zu tun“ angefragt war, verbrauchte den Eintrag.
        testCase "Eine vor dem Tipp angefragte Antwort verbraucht den Eintrag nicht, eine verworfene auch nicht" <| fun () ->
            let model, _ = State.update (State.OpenOverviewTodo TodoApplyTargets) { rootModel Overview with Budget = budgetEntering }
            let older, _, _ = Components.Budget.State.update (Components.Budget.Types.Loaded (3, Ok budgetMonth)) model.Budget
            Expect.equal older.Targets Components.Budget.Types.TargetsClosed "kein Dialog aus der alten Antwort"
            Expect.isSome older.EntryAction "wartet"
            let discarded, _, _ =
                Components.Budget.State.update (Components.Budget.Types.Loaded (older.MonthGeneration - 1, Error "alt")) older
            Expect.isSome discarded.EntryAction "wartet weiter"

        // Gewinnt `Reloaded` den Lauf gegen `Loaded`, ist der `Reloaded`-Zweig die einzige Stelle, die den Eintrag nimmt.
        testCase "2 öffnet die Kategorie auch, wenn Reloaded vor Loaded ankommt" <| fun () ->
            let entering = { budgetEntering with EntryAction = Some (Components.Budget.Types.CoverFromOverview foodId) }
            let loaded, _, _ = Components.Budget.State.update (Components.Budget.Types.Reloaded (3, Ok budgetMonth)) entering
            Expect.equal (loaded.Selected |> Option.map (fun s -> s.CategoryId)) (Some foodId) "die Kategorie"
            Expect.equal (loaded.TabMoney |> Option.map (fun t -> t.Mode)) (Some Components.Budget.Types.TakeMode) "Holen"
            Expect.isNone loaded.EntryAction "verbraucht"

        testCase "3 öffnet den Dialog auch, wenn Reloaded vor Loaded ankommt" <| fun () ->
            let entering = { budgetEntering with EntryAction = Some Components.Budget.Types.ApplyTargetsFromOverview }
            let loaded, cmd, _ = Components.Budget.State.update (Components.Budget.Types.Reloaded (3, Ok budgetMonth)) entering
            Expect.equal loaded.Targets Components.Budget.Types.PreviewLoading "Dialog offen"
            Expect.isNonEmpty cmd "die Vorschau wird geholt"
            Expect.isNone loaded.EntryAction "verbraucht"
    ]

[<Tests>]
let captureTests =
    testList "+ Buchung auf der Übersicht" [
        testCase "Öffnet das Formular des Kassenbuchs und lädt Konten und Stände, die noch fehlen" <| fun () ->
            let model, cmd = State.update State.CaptureFromOverview (rootModel Overview)
            let messages = dispatched cmd
            Expect.isSome model.Ledger.Capture "Formular offen"
            Expect.contains messages (State.LedgerMsg Components.Ledger.Types.LoadAccounts) "Konten laden"
            Expect.contains messages (State.LedgerMsg Components.Ledger.Types.LoadBalances) "Stände laden"
            Expect.equal model.CurrentPage Overview "bleibt auf der Übersicht"
            Expect.isFalse (messages |> List.exists (function State.NavigateTo _ -> true | _ -> false)) "kein Seitenwechsel"
            let loaded = { rootModel Overview with Ledger = { (rootModel Overview).Ledger with Accounts = Success { Accounts = []; DefaultAccountId = None } } }
            let _, again = State.update State.CaptureFromOverview loaded
            Expect.isFalse (dispatched again |> List.contains (State.LedgerMsg Components.Ledger.Types.LoadAccounts)) "geladene Konten nicht noch einmal"

        // ledger-ea70s: die Übersicht hat keinen Kontofilter; ein Filter aus dem Kassenbuch zählt dort nicht.
        testCase "Auf der Übersicht öffnet das Formular ohne den Kontofilter des Kassenbuchs" <| fun () ->
            let root = rootModel Overview
            let filtered = { root with Ledger = { root.Ledger with SelectedFilter = Some (Components.Ledger.Types.OneAccount entryId) } }
            let model, _ = State.update State.CaptureFromOverview filtered
            Expect.equal (model.Ledger.Capture |> Option.map (fun c -> c.FilterAccount)) (Some None) "ohne Filter"

        // ledger-ea70s: Quick Add ist kein Ort mehr, ein altes Lesezeichen geht nicht ins Leere.
        testCase "Der alte Pfad von Quick Add öffnet die Übersicht mit offener Neuen Buchung" <| fun () ->
            let root = rootModel Ledger
            let filtered = { root with Ledger = { root.Ledger with SelectedFilter = Some (Components.Ledger.Types.OneAccount entryId) } }
            let model, _ = State.update (State.UrlChanged [ "quickadd" ]) filtered
            Expect.equal model.CurrentPage Overview "Übersicht"
            Expect.equal (model.Ledger.Capture |> Option.map (fun c -> c.FilterAccount)) (Some None) "Neue Buchung offen, ohne Filter"

        testCase "Der alte Pfad von Quick Add beim Start auf der Übersicht öffnet die Neue Buchung" <| fun () ->
            let model, _ = State.update (State.UrlChanged [ "quickadd" ]) (rootModel Overview)
            Expect.equal model.CurrentPage Overview "Übersicht"
            Expect.isSome model.Ledger.Capture "Neue Buchung offen"

        testCase "Nach dem Anlegen bleibt man auf der Übersicht, auch am PC; die Rückmeldung nennt Konto und Betrag" <| fun () ->
            let opened, _ = State.update State.CaptureFromOverview (rootModel Overview)
            let capture = opened.Ledger.Capture.Value
            let filled =
                { opened with
                    Ledger =
                        { opened.Ledger with
                            DetailForm = Components.Ledger.Types.DetailPanel
                            Capture = Some { capture with Form = { capture.Form with AmountText = "8,60"; AccountId = Some (Guid.NewGuid()) } } } }
            let created : LedgerBookingCreated = { EntryId = entryId; AccountName = "Bar" }
            let model, cmd = State.update (State.LedgerMsg (Components.Ledger.Types.CaptureSubmitted (Ok created))) filled
            let messages = dispatched cmd
            Expect.isNone model.Ledger.Capture "Formular zu"
            Expect.isFalse
                (messages |> List.contains (State.LedgerMsg (Components.Ledger.Types.OpenRouteEntry entryId)))
                "kein Detail der neuen Buchung"
            Expect.contains messages (State.OverviewMsg ReloadRequested) "Zu tun zieht nach"
            let feedback =
                messages
                |> List.tryPick (function
                    | State.ShowFeedback message -> Some (message.Action, message.Detail)
                    | _ -> None)
            Expect.equal feedback (Some ("Angelegt", Some "Bar · -8,60 €")) "Konto und Betrag (ledger-gwr9j)"

        // Bug (Review ledger-h5d5q): nach einem Fehlschlag lud die Übersicht nicht neu. Ging nur die Antwort verloren, fehlte
        // die angelegte Buchung dort.
        testCase "Nach einem gescheiterten Anlegen lädt die Übersicht neu, im Kassenbuch nicht" <| fun () ->
            let reloads (page: Page) =
                let opened, _ = State.update State.CaptureFromOverview (rootModel page)
                let failed = State.LedgerMsg (Components.Ledger.Types.CaptureSubmitted (Error (Client.CallRefused "Zeitüberschreitung")))
                State.update failed opened |> snd |> dispatched |> List.contains (State.OverviewMsg ReloadRequested)
            Expect.isTrue (reloads Overview) "auf der Übersicht"
            Expect.isFalse (reloads Ledger) "im Kassenbuch"

        // Bug (Review zu ledger-g6jy5): scheiterte die Liste der Nutzer und kannte das Gerät eine Id, die in keiner Frage
        // vorkommt, stand „Alles erledigt“ da, obwohl Fragen offen sind.
        testCase "Scheitert die Liste der Nutzer und nennt keine Frage den Nutzer des Geräts, zählt jede offene Frage" <| fun () ->
            let titles (device: User) (answer: Result<User list, string>) =
                let root = rootModel Overview
                let users = Components.Settings.Users.initFor (Some device.Id)
                let start =
                    { root with
                        Settings = { root.Settings with Users = users }
                        Overview = { loaded with Questions = Success (entriesOf (asking romanUser lenaUser 1)) } }
                let msg = Components.Settings.Types.UsersMsg (Components.Settings.Users.Loaded (users.ReadVersion, answer))
                let model, _ = State.update (State.SettingsMsg msg) start
                match todoState model.Overview with
                | TodosShown list -> list |> List.map (fun todo -> todo.Title)
                | other -> failtestf "Liste erwartet: %A" other
            let everyone = [ romanUser; lenaUser; maxUser ]
            Expect.equal (titles maxUser (Error "weg")) [ "1 Frage an Lena offen" ] "unbekannt: die Frage zählt"
            Expect.equal (titles lenaUser (Error "weg")) [ "1 Frage an dich" ] "gefragt: bekannt"
            Expect.equal (titles romanUser (Error "weg")) [ "1 Frage an Lena offen" ] "hat gefragt: bekannt"
            Expect.equal (titles maxUser (Ok everyone)) [] "mit Liste ist Max bekannt, die Frage geht ihn nichts an"

        // Bug (Review zu ledger-g6jy5): antwortete der Server erst nach der Rückkehr zur Übersicht, blieb „1 Frage an dich“ stehen.
        testCase "Eine Antwort zur Frage lädt die offene Übersicht neu, auch eine gescheiterte, auf anderen Seiten nicht" <| fun () ->
            let id = (questionEntry 1).Id
            let outcome = lenaAsked id
            let undo = undoLenaAsked id
            let answers =
                [ Components.Ledger.Types.QuestionAnswered (id, Components.Ledger.Types.AskUser lenaUser, Ok outcome)
                  Components.Ledger.Types.QuestionAnswered (id, Components.Ledger.Types.AskUser lenaUser, Error (Client.CallBroken "Netz"))
                  Components.Ledger.Types.QuestionUndone (undo, Ok outcome)
                  Components.Ledger.Types.QuestionUndone (undo, Error (Client.CallRefused "Grund"))
                  Components.Ledger.Types.QuestionBatchDone (Components.Ledger.Types.BatchAsk lenaUser, Error (Client.CallBroken "Netz"))
                  Components.Ledger.Types.QuestionBatchUndone (Error (Client.CallBroken "Netz")) ]
            for answer in answers do
                let reloads (page: Page) =
                    State.update (State.LedgerMsg answer) (rootModel page) |> snd |> dispatched |> List.contains (State.OverviewMsg ReloadRequested)
                Expect.isTrue (reloads Overview) $"Übersicht: {answer}"
                Expect.isFalse (reloads Questions) $"Fragen an dich: {answer}"

        testCase "Wer das Durchgehen oder Fragen an dich verlässt, schließt die Karte im Kassenbuch" <| fun () ->
            for page, path in [ Review, "review"; Questions, "fragen" ] do
                let leaving (target: string list) = State.update (State.UrlChanged target) (rootModel page) |> snd |> dispatched
                Expect.contains (leaving []) (State.LedgerMsg Components.Ledger.Types.ReviewLeft) $"{page} zur Übersicht"
                Expect.isFalse (leaving [ path ] |> List.contains (State.LedgerMsg Components.Ledger.Types.ReviewLeft)) $"{page} bleibt"

        // Bug (Review ledger-s1weh): das Formular trug beim Öffnen fest, ob nach dem Anlegen das Detail kommt. Am PC im
        // Kassenbuch begonnen und auf der Übersicht gespeichert, lud es das Detail im Kassenbuch; aus der Übersicht
        // begonnen und im Kassenbuch gespeichert, fehlte es. Es entscheidet die Seite, auf der gespeichert wird.
        testCase "Nach dem Anlegen entscheidet die Seite, auf der gespeichert wird, ob das Detail der Buchung kommt" <| fun () ->
            let created : LedgerBookingCreated = { EntryId = entryId; AccountName = "Bar" }
            let savedOn (opening: State.Model -> State.Model) (page: Page) =
                let opened = opening (rootModel page)
                let capture = opened.Ledger.Capture.Value
                let filled =
                    { opened with
                        CurrentPage = page
                        Ledger =
                            { opened.Ledger with
                                DetailForm = Components.Ledger.Types.DetailPanel
                                Capture = Some { capture with Form = { capture.Form with AmountText = "8,60"; AccountId = Some (Guid.NewGuid()) } } } }
                let _, cmd = State.update (State.LedgerMsg (Components.Ledger.Types.CaptureSubmitted (Ok created))) filled
                dispatched cmd |> List.contains (State.LedgerMsg (Components.Ledger.Types.OpenRouteEntry entryId))
            let inLedger (model: State.Model) =
                fst (State.update (State.LedgerMsg Components.Ledger.Types.OpenCapture) { model with CurrentPage = Ledger })
            let fromOverview (model: State.Model) =
                fst (State.update State.CaptureFromOverview { model with CurrentPage = Overview })
            Expect.isFalse (savedOn inLedger Overview) "im Kassenbuch begonnen, auf der Übersicht gespeichert: kein Detail"
            Expect.isTrue (savedOn fromOverview Ledger) "auf der Übersicht begonnen, im Kassenbuch gespeichert: Detail"
            Expect.isTrue (savedOn inLedger Ledger) "im Kassenbuch begonnen und gespeichert: Detail"
    ]
