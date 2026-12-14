module LedgerViewTests

// Reine Bausteine der Kassenbuch-Seite (ledger-b1xwe): Konto-Kuerzel, Datums-Gruppierung
// und die Kontostaende-Karten. Getestet wie in `SyncFlowViewTests.fs`: die reine Logik
// direkt, ohne DOM/React zu rendern — das ist unter `dotnet test` ohnehin nicht moeglich
// (Fable-only), die reine Logik aber schon.

open System
open System.IO
open System.Reflection
open System.Runtime.CompilerServices
open System.Text.RegularExpressions
open Expecto
open Shared.Domain
open Types
open Components.Ledger.Types
open Components.Ledger.View

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private accountId (n: int) = Guid.Parse $"0195cc00-0000-7000-8000-0000000000{n:D2}"

let private entryView (accId: Guid) (date: DateTime) (payee: string) : LedgerEntryView = {
    Id = Guid.NewGuid()
    AccountId = accId
    Date = date
    Amount = eur -10m
    Payee = Some payee
    Memo = None
    CategoryName = None
    CategoryId = None
    CategoryGroupName = None
    Reconciled = false
    SplitCategoryGroupNames = Map.empty
    Splits = []
    Origin = MirroredFromYnab
    Removal = None
    NeedsReview = false
    Flag = NoFlag
    IsTransfer = false
    TransferAccountId = None
    ReviewMarkWriteBackFailure = None
    CategorizationWriteBackFailure = None
    FlagWriteBackFailure = None
    MemoWriteBackFailure = None
    AmountWriteBackFailure = None
    AmountLockReason = None
    PayeeWriteBackFailure = None
    LinkedToYnab = false
    AwaitsYnab = true
    PushToYnabFailure = None
    SplitLocks = None
    ExternalLinks = []
    PossibleDuplicate = None; CategoryFromOrderId = false; ReplacedCounterpartDate = None
}

let private splitLine (amount: decimal) : TransactionSplit = {
    Target = ToCategory(YnabCategoryId(Guid.NewGuid()), "Egal")
    Amount = eur amount
    Memo = None
}

let private historyLineAt (sequence: int) : LedgerHistoryLine = {
    Sequence = sequence
    OccurredAt = DateTime(2026, 3, 1).AddDays(float sequence)
    Origin = MirroredFromYnab
    Description = $"Ereignis {sequence}"
    Amount = None
    Removes = false
}

let private accountView (n: int) (name: string) : LedgerAccountView = {
    Id = accountId n
    Name = name
    Kind = LedgerBankAccount
    YnabAccountId = None
    Closed = false
}

let private abbreviationTests =
    testList "accountAbbreviation" [

        test "Nimmt das erste Wort, bis zu vier Zeichen, gross geschrieben" {
            Expect.equal (accountAbbreviation "ING Extra") "ING" "Kurzes erstes Wort bleibt ganz"
            Expect.equal (accountAbbreviation "Girokonto Comdirect") "GIRO" "Langes erstes Wort wird auf vier Zeichen gekappt"
            Expect.equal (accountAbbreviation "Bar") "BAR" "Einzelnes Wort"
        }

        test "Leerer oder nur-Leerzeichen-Name ergibt ein Platzhalter-Kuerzel, keinen Crash" {
            Expect.equal (accountAbbreviation "   ") "?" "Kein IndexOutOfRange auf leerem Namen"
            Expect.equal (accountAbbreviation "") "?" "Auch der ganz leere String"
        }
    ]

let private groupByDateTests =
    testList "groupByDate" [

        test "Aufeinanderfolgende Buchungen desselben Datums werden zu einer Gruppe" {
            let d1 = DateTime(2026, 3, 10)
            let d2 = DateTime(2026, 3, 9)
            let entries =
                [ entryView (accountId 1) d1 "Rewe"
                  entryView (accountId 1) d1 "Edeka"
                  entryView (accountId 1) d2 "Aldi" ]

            let groups = groupByDate SortDesc entries
            Expect.equal (groups |> List.map fst) [ d1; d2 ] "Zwei Gruppen, in Listenreihenfolge"
            Expect.equal (groups |> List.item 0 |> snd |> List.length) 2 "Erste Gruppe traegt beide Maerz-10-Buchungen"
            Expect.equal
                (groups |> List.item 0 |> snd |> List.map (fun e -> e.Payee))
                [ Some "Rewe"; Some "Edeka" ]
                "Reihenfolge innerhalb der Gruppe bleibt erhalten"
        }

        // Regression ledger-pnjz3 (Romans Blick 2026-11-14, Kassenbuch am Handy): über „Gestern“
        // standen Tagesköpfe ohne Zeile, aber mit Summe, und ein Tag zweimal. Die Spalte `date`
        // mischt Kinds (Spiegel `Utc`, Comdirect/Quick-Add ohne Kind, Kommentar in
        // `Server/Ledger/Persistence.fs`). Im Browser macht `DateTime.Parse` aus dem Wert mit `Z`
        // Kind Local (01:00 in Berlin), der Wert ohne Suffix bleibt auf 00:00, und Fable vergleicht
        // die Wanduhrzeit: derselbe Tag ergibt zwei ungleiche Werte.
        // Die alte Faltung trennte den Tag in zwei benachbarte Gruppen. Damals ließ React bei doppelten
        // Keys alte Tagesköpfe als verwaiste DOM-Knoten stehen; seit ledger-t7k2w (ohne Köpfe) trüge
        // derselbe Tag in der PC-Tabelle zweimal Datum und Tageslinie.
        // Unter .NET bilden zwei Uhrzeiten am selben Tag diese zwei Zeitpunkte nach.
        test "Kaputt: Buchungen eines Tages mit verschiedenem Zeitpunkt ergeben genau eine Tagesgruppe" {
            // GIVEN die Liste mit „Zu prüfen“ wie vom Server (Datum absteigend), der 10.11. aus Spiegel und Import
            let mirrored = DateTime(2026, 11, 10, 1, 0, 0)
            let imported = DateTime(2026, 11, 10, 0, 0, 0)
            let entries =
                [ entryView (accountId 1) (DateTime(2026, 11, 13)) "Gestern"
                  entryView (accountId 1) mirrored "Spiegel"
                  entryView (accountId 1) imported "Import 1"
                  entryView (accountId 1) imported "Import 2"
                  entryView (accountId 1) (DateTime(2026, 11, 5)) "Fünfter" ]
            // WHEN sie gruppiert wird (Handy-Liste und PC-Tabelle nutzen dieselbe Funktion)
            let groups = groupByDate SortDesc entries
            // THEN jeder Tag einmal, absteigend, kein leerer Kopf, jede Zeile genau einmal
            Expect.equal
                (groups |> List.map fst)
                [ DateTime(2026, 11, 13); DateTime(2026, 11, 10); DateTime(2026, 11, 5) ]
                "Der 10.11. steht einmal, absteigend nach Datum"
            Expect.isTrue (groups |> List.forall (snd >> List.isEmpty >> not)) "Keine Tagesgruppe ohne Zeile"
            Expect.equal
                (groups |> List.item 1 |> snd |> List.map (fun e -> e.Payee))
                [ Some "Spiegel"; Some "Import 1"; Some "Import 2" ]
                "Die Zeilen des Tages in Listenreihenfolge"
            Expect.equal (groups |> List.collect snd) entries "Jede Zeile genau einmal, in Listenreihenfolge"
        }

        test "Kaputt: derselbe Tag an nicht benachbarter Stelle steht einmal, in der Reihenfolge der Sortierung" {
            // Eine Liste, die nicht nach Tagen geordnet ankommt (Seiten, die sich überlappen,
            // stehen gebliebene Zeilen), darf keinen Tag zweimal zeigen (ledger-pnjz3).
            let d10, d9, d5 = DateTime(2026, 11, 10), DateTime(2026, 11, 9), DateTime(2026, 11, 5)
            let entries =
                [ entryView (accountId 1) d10 "A"
                  entryView (accountId 1) d5 "B"
                  entryView (accountId 1) d10 "C"
                  entryView (accountId 1) d9 "D" ]
            let desc = groupByDate SortDesc entries
            Expect.equal (desc |> List.map fst) [ d10; d9; d5 ] "Absteigend, jeder Tag einmal"
            Expect.equal (desc |> List.head |> snd |> List.map (fun e -> e.Payee)) [ Some "A"; Some "C" ] "Beide Zeilen des 10.11."
            let asc = groupByDate SortAsc entries
            Expect.equal (asc |> List.map fst) [ d5; d9; d10 ] "Aufsteigend, jeder Tag einmal"
        }

        test "Intakt: eine nach Datum geordnete Liste mit gelöschter Zeile gruppiert wie vorher" {
            // ledger-pnjz3, intakt-Szenario: die Ansicht reicht alle Zeilen der Liste weiter, auch
            // eine in YNAB gelöschte (bei „Gelöschte zeigen“). Sie bleibt unter ihrem Tag.
            let d10, d9 = DateTime(2026, 11, 10), DateTime(2026, 11, 9)
            let rewe = { entryView (accountId 1) d10 "Rewe" with Amount = eur -20m }
            let deleted = { entryView (accountId 1) d10 "Gelöscht" with Amount = eur -500m; Removal = Some RemovedInYnab }
            let ninth = { entryView (accountId 1) d9 "Edeka" with Amount = eur -7m }
            let groups = groupByDate SortDesc [ rewe; deleted; ninth ]
            Expect.equal (groups |> List.map fst) [ d10; d9 ] "Zwei Tage wie vorher"
            Expect.equal (groups |> List.map snd) [ [ rewe; deleted ]; [ ninth ] ] "Zeilen wie vorher, die gelöschte unter ihrem Tag"
        }

        test "Leere Liste ergibt keine Gruppen" {
            Expect.equal (groupByDate SortDesc []) [] "Nichts zu gruppieren"
        }

        // Review nach ledger-pnjz3: Handy-Liste und PC-Tabelle bekommen ihre Tagesgruppen nur über
        // `dayGroups`. Reichte eine Ansicht die Richtung nicht durch, stünden bei „Datum aufsteigend“
        // die Tage verkehrt herum.
        test "Nach Datum aufsteigend zeigen beide Ansichten die Tage aufsteigend, nach einem anderen Feld ohne Tagesgruppen" {
            let d10, d5 = DateTime(2026, 11, 10), DateTime(2026, 11, 5)
            let entries = [ entryView (accountId 1) d5 "A"; entryView (accountId 1) d10 "B" ]
            Expect.equal
                (dayGroups { Field = SortByDate; Direction = SortAsc } entries |> Option.map (List.map fst))
                (Some [ d5; d10 ])
                "aufsteigend"
            Expect.equal
                (dayGroups { Field = SortByDate; Direction = SortDesc } entries |> Option.map (List.map fst))
                (Some [ d10; d5 ])
                "absteigend"
            Expect.isNone (dayGroups { Field = SortByAmount; Direction = SortAsc } entries) "flache Liste"
        }
    ]

let private formatEntryDateTests =
    testList "formatEntryDate" [

        test "Dasselbe Datum wie heute ergibt 'Heute'" {
            let today = DateTime(2026, 9, 12)
            Expect.equal (formatEntryDate today today) "Heute" "Kalendertag-Vergleich, nicht Uhrzeit"
        }

        test "Heute mit einer Uhrzeit gt Null zaehlt trotzdem als 'Heute'" {
            // Regression: ein reiner Zeitstempel-Vergleich (statt .Date) wuerde hier
            // faelschlich einen Tagesunterschied sehen.
            let today = DateTime(2026, 9, 12)
            let withTime = DateTime(2026, 9, 12, 23, 59, 0)
            Expect.equal (formatEntryDate today withTime) "Heute" "Nur das Kalenderdatum zaehlt"
        }

        test "Ein Tag vor heute ergibt 'Gestern'" {
            let today = DateTime(2026, 9, 12)
            let yesterday = DateTime(2026, 9, 11)
            Expect.equal (formatEntryDate today yesterday) "Gestern" "Ein Tag Differenz"
        }

        test "Aeltere Daten stehen als TT.MM. ohne Jahr" {
            let today = DateTime(2026, 9, 12)
            let older = DateTime(2026, 9, 8)
            Expect.equal (formatEntryDate today older) "08.09." "Kein Jahr in der Liste"
        }

        test "Zukuenftige Daten sind ebenfalls TT.MM., kein 'Heute'/'Gestern'" {
            let today = DateTime(2026, 9, 12)
            let future = DateTime(2026, 9, 13)
            Expect.equal (formatEntryDate today future) "13.09." "Nur -1 und 0 Tage sind Sonderfaelle"
        }

        test "Jahreswechsel: 'Gestern' bleibt korrekt ueber den 1. Januar hinweg" {
            let today = DateTime(2027, 1, 1)
            let yesterday = DateTime(2026, 12, 31)
            Expect.equal (formatEntryDate today yesterday) "Gestern" "DateTime.Date-Differenz, kein Tag-des-Jahres-Vergleich"
        }
    ]

let private categoryLabelTests =
    testList "categoryLabel (ledger-w9skm, ledger-h6ptn)" [

        test "Eine Buchung mit Kategorie zeigt den Kategorienamen" {
            let entry = { entryView (accountId 1) (DateTime(2026, 9, 12)) "REWE" with CategoryName = Some "Lebensmittel" }
            Expect.equal (categoryLabel entry) "Lebensmittel" "Kategoriename direkt"
        }

        test "Eine aufgeteilte Buchung ohne eigene Kategorie zeigt die Anzahl der Split-Zeilen" {
            let entry =
                { entryView (accountId 1) (DateTime(2026, 9, 12)) "REWE" with
                    CategoryName = None
                    Splits = [ splitLine -5m; splitLine -3m ] }
            Expect.equal (categoryLabel entry) "2 Split-Zeilen" "Split-Zeilenanzahl statt Kategoriename"
        }

        // infrastructure-t5m2b, Iteration 2: vorher nur im Browser (ledger-category-qualified).
        test "Die PC-Tabelle zeigt 'Gruppe: Name', die Handy-Zeile den Blattnamen, ohne Gruppe beide den Namen" {
            let entry =
                { entryView (accountId 1) (DateTime(2026, 9, 12)) "REWE" with
                    CategoryName = Some "Lebensmittel"
                    CategoryGroupName = Some "Alltag" }
            Expect.equal (listCategoryLabel TableRow entry) "Alltag: Lebensmittel" "PC"
            Expect.equal (listCategoryLabel PhoneRow entry) "Lebensmittel" "Handy"
            let noGroup = { entry with CategoryName = Some "Bahn"; CategoryGroupName = None }
            Expect.equal (listCategoryLabel TableRow noGroup) "Bahn" "PC ohne Gruppe"
        }

        // ledger-gssdy: die Untergrenze 72 px gilt nur, wenn außer „zu prüfen“ kein Kennzeichen in Zeile 2 steht;
        // sonst passten Kennzeichen und „zu prüfen“ bei 320 px nicht mehr ins Bild.
        test "Die Kategorie am Handy hält ihre Untergrenze nur ohne Lena-Marke und ohne Zustandswort" {
            let entry = { entryView (accountId 1) (DateTime(2026, 9, 12)) "REWE" with LinkedToYnab = true; AwaitsYnab = false; NeedsReview = true }
            Expect.isTrue (phoneCategoryKeepsFloor entry) "nur „zu prüfen“"
            Expect.isFalse (phoneCategoryKeepsFloor { entry with Flag = AskLena }) "Lena-Marke"
            Expect.isFalse (phoneCategoryKeepsFloor { entry with AwaitsYnab = true }) "nicht in YNAB"
            Expect.isFalse (phoneCategoryKeepsFloor { entry with Removal = Some RemovedAsDuplicate }) "gelöscht"
        }

        test "Ohne Kategorie und ohne Splits steht 'ohne Kategorie'" {
            let entry = { entryView (accountId 1) (DateTime(2026, 9, 12)) "Amazon Marketplace" with CategoryName = None }
            Expect.equal (categoryLabel entry) "ohne Kategorie" "Platzhaltertext"
        }
    ]

/// Die PC-Tabelle qualifiziert die Kategorie voll (Handoff 1.9 Zeile 260,
/// "Alltag: Lebensmittel"), die Handy-Zeile bleibt beim Blattnamen (Handoff 1.1
/// Zeile 104-112). `categoryLabelQualified` ist eine eigene, reine Funktion über
/// derselben Quelle wie `categoryLabel`, kein zweiter Zweig in den Views
/// (ADR 0039, ledger-h6ptn).
let private qualifyTests =
    testList "qualify (ledger-b7qmx, ADR 0045)" [
        test "bekannte, nicht leere Gruppe ergibt Gruppe: Blatt" {
            Expect.equal (qualify (Some "Alltag") "Lebensmittel") "Alltag: Lebensmittel" "qualifiziert"
            Expect.equal (qualify (Some "  Alltag ") "Lebensmittel") "Alltag: Lebensmittel" "Gruppe wird getrimmt"
        }
        test "ohne Gruppe oder mit leerer Gruppe bleibt der Blattname" {
            Expect.equal (qualify None "Lebensmittel") "Lebensmittel" "keine Gruppe"
            Expect.equal (qualify (Some "") "Lebensmittel") "Lebensmittel" "leere Gruppe"
            Expect.equal (qualify (Some "   ") "Lebensmittel") "Lebensmittel" "Gruppe nur Leerzeichen"
        }
        test "ein leerer Blattname wird nie qualifiziert" {
            Expect.equal (qualify (Some "Alltag") "") "" "kein Gruppe: ohne Blatt"
            Expect.equal (qualify (Some "Alltag") "  ") "  " "auch nach Trim leer"
        }
    ]

let private categoryLabelQualifiedTests =
    testList "categoryLabelQualified (ledger-h6ptn, ADR 0039)" [

        test "Gruppe und Name vorhanden ergibt 'Gruppe: Name'" {
            let entry =
                { entryView (accountId 1) (DateTime(2026, 9, 12)) "REWE" with
                    CategoryName = Some "Lebensmittel"
                    CategoryGroupName = Some "Alltag" }
            Expect.equal (categoryLabelQualified entry) "Alltag: Lebensmittel" "Volle Qualifizierung wie im Handoff"
        }

        test "Gruppe None fällt auf den Blattnamen zurück" {
            let entry =
                { entryView (accountId 1) (DateTime(2026, 9, 12)) "REWE" with
                    CategoryName = Some "Lebensmittel"
                    CategoryGroupName = None }
            Expect.equal (categoryLabelQualified entry) "Lebensmittel" "Keine gespiegelte Kategorie, also nur der Blattname"
        }

        test "Gruppe leer oder nur Leerzeichen fällt auf den Blattnamen zurück, kein führendes ': '" {
            for leereGruppe in [ Some ""; Some "   " ] do
                let entry =
                    { entryView (accountId 1) (DateTime(2026, 9, 12)) "REWE" with
                        CategoryName = Some "Lebensmittel"
                        CategoryGroupName = leereGruppe }
                Expect.equal (categoryLabelQualified entry) "Lebensmittel" "Eine leere Gruppe zählt wie keine Gruppe"
        }

        test "Keine Kategorie, aber Splits zeigt weiterhin die Split-Zeilenanzahl" {
            let entry =
                { entryView (accountId 1) (DateTime(2026, 9, 12)) "REWE" with
                    CategoryName = None
                    CategoryGroupName = None
                    Splits = [ splitLine -5m; splitLine -3m ] }
            Expect.equal (categoryLabelQualified entry) "2 Split-Zeilen" "Keine Kategorie, also nichts zu qualifizieren"
        }

        test "Keine Kategorie und keine Splits zeigt 'ohne Kategorie'" {
            let entry =
                { entryView (accountId 1) (DateTime(2026, 9, 12)) "Amazon Marketplace" with
                    CategoryName = None
                    CategoryGroupName = None }
            Expect.equal (categoryLabelQualified entry) "ohne Kategorie" "Platzhaltertext, wie categoryLabel"
        }

        test "categoryLabel und categoryLabelQualified liefern bei gesetzter Gruppe unterschiedliche Ergebnisse" {
            let entry =
                { entryView (accountId 1) (DateTime(2026, 9, 12)) "REWE" with
                    CategoryName = Some "Lebensmittel"
                    CategoryGroupName = Some "Alltag" }
            Expect.equal (categoryLabel entry) "Lebensmittel" "Handy-Zeile bleibt beim Blattnamen"
            Expect.equal (categoryLabelQualified entry) "Alltag: Lebensmittel" "PC-Tabelle qualifiziert voll"
            Expect.notEqual (categoryLabel entry) (categoryLabelQualified entry)
                "Der Unterschied ist über zwei benannte Funktionen ausgedrückt, nicht über Zweige in den Views"
        }
    ]

/// ADR 0049 Punkt 4 (`ledger-n4vte`): die Kategorie steht in der sekundären Rolle,
/// nicht mehr violett (vorher `categoryColorClassName`, `ledger-w9skm`). Nur "ohne
/// Kategorie" ist Gelb (ADR 0087 Punkt 3); ein Übertrag (ADR 0048) trägt ein Ziel und bleibt
/// neutral. Handy-Zeile und PC-Tabelle teilen `categoryClassName`.
let private categoryColorTests =
    testList "categoryClassName (ledger-n4vte, ADR 0049)" [

        test "Eine Buchung mit Kategorie nutzt die sekundäre Rolle, ohne Farbe" {
            let entry = { entryView (accountId 1) (DateTime(2026, 3, 10)) "Rewe" with CategoryName = Some "Essen" }
            Expect.equal (categoryClassName entry) Client.DesignSystem.Tokens.ListRoles.secondary
                "Kategorie in text-secondary, 12px"
        }

        test "Ohne Kategorie ist Gelb (ADR 0087 Punkt 3)" {
            let entry = entryView (accountId 1) (DateTime(2026, 3, 10)) "Amazon"
            Expect.isTrue (isWithoutCategory entry) "Weder Kategorie noch Split noch Übertrag"
            Expect.stringContains (categoryClassName entry) Client.DesignSystem.Tokens.Colors.attention
                "Ein offener Fall ist Gelb: braucht dich"
        }

        test "Ein Übertrag ist nicht 'ohne Kategorie' (ADR 0048), in Label und Farbe" {
            let entry = { entryView (accountId 1) (DateTime(2026, 3, 10)) "Transfer : Tagesgeld ING" with IsTransfer = true }
            Expect.isFalse (isWithoutCategory entry) "Ein Übertrag trägt ein Ziel"
            Expect.notEqual (categoryLabel entry) "ohne Kategorie" "Handy-Label"
            Expect.notEqual (categoryLabelQualified entry) "ohne Kategorie" "PC-Label"
            Expect.equal (categoryClassName entry) Client.DesignSystem.Tokens.ListRoles.secondary
                "Neutral statt Gelb"
        }

        test "Eine Split-Buchung ist nicht 'ohne Kategorie'" {
            let entry = { entryView (accountId 1) (DateTime(2026, 3, 10)) "Rewe" with Splits = [ splitLine -5m; splitLine -5m ] }
            Expect.isFalse (isWithoutCategory entry) "Die Split-Zeilen sind das Ziel"
        }
    ]

// ============================================
// Token und styles.css (ledger-n3pqw, Lücke 8)
//
// Die einzige verbliebene Quelltext-Zusicherung dieser Datei (ledger-r8h19): die Bindung
// eines Farb-Tokens an seine CSS-Variable hat unter .NET keinen Verhaltenszugang.
// ============================================

let private repoRoot =
    let testDir = __SOURCE_DIRECTORY__
    Directory.GetParent(Directory.GetParent(testDir).FullName).FullName

let private stylesCssPath = Path.Combine(repoRoot, "src", "Client", "styles.css")

let private readStylesCss () = File.ReadAllText(stylesCssPath)

/// Leitet aus einem Farb-Token wie `"text-attention"` den Namen der zugehörigen
/// CSS-Variable ab (`"--color-attention"`). Bewusst aus dem Token abgeleitet statt
/// im Test hingeschrieben (Lücke 8): benennt jemand `Tokens.Colors.attention` um,
/// ohne `styles.css` mitzuziehen, wird der Test rot, statt sich selbst zu bestätigen.
let private cssVariableNameFromColorToken (token: string) : string =
    if not (token.StartsWith "text-") then
        failwithf "Erwartetes Präfix 'text-' fehlt im Farb-Token '%s' (Tokens.fs umgebaut?)" token
    let suffix = token.Substring("text-".Length)
    $"--color-{suffix}"

/// Regression für ledger-n3pqw, Lücke 8, fortgeführt für `ledger-n4vte`: nichts band
/// die Rolle von "ohne Kategorie" (heute Gelb, `--color-attention`) an ihre CSS-Variable. Benennt jemand die
/// CSS-Variable um, erzeugt Tailwind die Utility nicht mehr, und der offene Fall
/// fiele still in die Grundfarbe zurück.
let private categoryColorCssBindingTests =
    testList "Farbrolle 'ohne Kategorie' an --color-attention gebunden (ledger-n4vte)" [

        test "styles.css deklariert die CSS-Variable, auf die der Token zeigt" {
            let css = readStylesCss ()
            let variableName = cssVariableNameFromColorToken Client.DesignSystem.Tokens.Colors.attention

            let declares (text: string) = Regex.Match(text, Regex.Escape(variableName) + @"\s*:\s*([^;]+);").Success
            // Gegenbeweis: die Prüfung erkennt die Deklaration und meldet ihr Fehlen.
            Expect.isTrue (declares $"@theme {{ {variableName}: #ff8800; }}") "Gegenbeweis: Deklaration erkannt"
            Expect.isFalse (declares "@theme { --color-neon-other: #ff8800; }") "Gegenbeweis: andere Variable zählt nicht"

            Expect.isTrue (declares css)
                $"styles.css muss eine @theme-Deklaration für {variableName} enthalten, sonst fällt die Tailwind-Utility für 'ohne Kategorie' still aus."
        }
    ]

/// `payeeLabel` ist der eine Platzhalter für Buchungen ohne Payee, Handy-Zeile und PC-Tabelle
/// rufen ihn beide (ledger-n3pqw). ledger-r8h19: ersetzt die Zählung des Literals im Quelltext.
let private payeeLabelTests =
    testList "payeeLabel (ledger-n3pqw)" [

        test "Ohne Payee steht 'ohne Payee', sonst der Name" {
            let entry = entryView (accountId 1) (DateTime(2026, 3, 10)) "Rewe"
            Expect.equal (payeeLabel entry) "Rewe" "Name"
            Expect.equal (payeeLabel { entry with Payee = None }) "ohne Payee" "Platzhalter"
        }
    ]

/// Payee-Zelle der PC-Tabelle (ledger-cnaz3): die Kennzeichen der früheren Spalte Status stehen hinter dem Namen,
/// „zu prüfen“ nur noch als gelbe Kante. Ob nichts abgeschnitten wird, misst der Layout-Sweep (`kassenbuch`).
let private statusColumnTests =
    testList "Kennzeichen in der Payee-Zelle statt Spalte Status (ledger-cnaz3)" [

        let linked = { entryView (accountId 1) (DateTime(2026, 3, 10)) "Rewe" with LinkedToYnab = true; AwaitsYnab = false }

        test "eine verknüpfte Buchung ohne Flag trägt kein Kennzeichen, auch wenn sie zu prüfen ist" {
            Expect.isEmpty (payeeMarks { linked with NeedsReview = false }) "geprüft"
            Expect.isEmpty (payeeMarks { linked with NeedsReview = true }) "zu prüfen ist nur die Kante"
        }

        test "das Flag steht vor dem Zustand" {
            Expect.equal (payeeMarks { linked with Flag = AskLena }) [ PayeeFlag AskLena ] "Lena"
            Expect.equal (payeeMarks { linked with Flag = Marked; LinkedToYnab = false; AwaitsYnab = true }) [ PayeeFlag Marked; PayeeNotInYnab ] "Flag, dann nicht in YNAB"
        }

        test "gelöscht vor doppelt? vor nicht in YNAB" {
            let duplicate : PossibleDuplicateView =
                { Reason = "gleicher Betrag am selben Tag"
                  MatchDate = DateTime(2026, 3, 10)
                  MatchAmount = { Amount = -10m; Currency = "EUR" }
                  MatchPayee = Some "Rewe"
                  MatchCategoryName = None
                  MatchEntryId = None }
            let unsure = { linked with PossibleDuplicate = Some duplicate; LinkedToYnab = false; AwaitsYnab = true }
            Expect.equal (payeeMarks { unsure with Removal = Some RemovedInYnab }) [ PayeeRemoved RemovedInYnab ] "gelöscht vor doppelt?"
            Expect.equal (payeeMarks unsure) [ PayeePossibleDuplicate ] "doppelt? vor nicht in YNAB"
            Expect.equal (payeeMarks { linked with LinkedToYnab = false; AwaitsYnab = true }) [ PayeeNotInYnab ] "nicht in YNAB"
        }
    ]

/// Regression fuer ledger-w9skm: die Handy-Zeile war eine Karte (`rounded-lg`,
/// umlaufender `border`), der Entwurf sieht aber eine flache Listenzeile mit nur
/// einer Unterkante vor (Handoff 1.1: `padding:13px 16px`, Unterkante
/// `1px solid #1c1c38`). `dotnet test` kann das gerenderte `Html.button` nicht
/// pruefen (kein Fable/React-Laufzeitkontext, siehe Modulkopf), wohl aber den
/// Klassen-String, den `entryRow` unveraendert als `prop.className` setzt.
let private entryRowClassNameTests =
    testList "entryRowClassName (ledger-w9skm)" [

        test "Kein Eckenradius mehr (vorher rounded-lg, die Karte aus dem Befund)" {
            Expect.isFalse (entryRowClassName.Contains "rounded") "Eine flache Zeile hat keinen Radius"
        }

        test "Kein umlaufender Rahmen mehr, nur eine Unterkante" {
            Expect.isFalse (entryRowClassName.Contains "border ") "border (alle Seiten) war die Karte"
            Expect.stringContains entryRowClassName "border-b" "Unterkante als Trenner"
            Expect.stringContains entryRowClassName Client.DesignSystem.Tokens.Borders.subtle
                "Dieselbe gedaempfte Trennfarbe wie sonst im Design-System"
        }
    ]

// ============================================
// Ruhige Listen (ledger-n4vte, ADR 0049)
// ============================================

let private tableDayRowsTests =
    testList "tableDayRows: Datum einmal je Tag und Tageslinie (ledger-t7k2w, ADR 0049 Punkt 8)" [

        let d17, d15 = DateTime(2026, 2, 17), DateTime(2026, 2, 15)
        let fiveOn17 = [ for i in 1..5 -> entryView (accountId 1) d17 $"Tag17-{i}" ]
        let singleOn15 = entryView (accountId 1) d15 "Tag15"
        let marks (rows: (LedgerEntryView * DayRowMark) list) =
            rows |> List.map (fun (e, m) -> e.Payee |> Option.defaultValue "", m.ShowsDate, m.DayLine)

        test "Datum absteigend: Tag mit fünf Zeilen, danach ein Einzeltag" {
            let rows = tableDayRows { Field = SortByDate; Direction = SortDesc } (fiveOn17 @ [ singleOn15 ])
            Expect.equal
                (marks rows)
                [ "Tag17-1", true, false
                  "Tag17-2", false, false
                  "Tag17-3", false, false
                  "Tag17-4", false, false
                  "Tag17-5", false, false
                  "Tag15", true, true ]
                "Datum nur in der ersten Zeile je Tag, Linie über dem Einzeltag, oberste Zeile ohne Linie"
        }

        test "Datum aufsteigend: Einzeltag oben ohne Linie, der Tag mit fünf Zeilen danach mit Linie" {
            let rows = tableDayRows { Field = SortByDate; Direction = SortAsc } (singleOn15 :: fiveOn17)
            Expect.equal
                (marks rows)
                [ "Tag15", true, false
                  "Tag17-1", true, true
                  "Tag17-2", false, false
                  "Tag17-3", false, false
                  "Tag17-4", false, false
                  "Tag17-5", false, false ]
                "oberste Zeile ohne Linie, erste Zeile des nächsten Tages mit Linie"
        }

        test "Jede andere Sortierung: Datum in jeder Zeile, keine Linie, Reihenfolge wie geliefert" {
            let entries = [ singleOn15; fiveOn17.[0]; fiveOn17.[1] ]
            for field in [ SortByAmount; SortByPayee; SortByCategory; SortByAccount ] do
                for dir in [ SortAsc; SortDesc ] do
                    let rows = tableDayRows { Field = field; Direction = dir } entries
                    Expect.equal (rows |> List.map fst) entries $"{field} {dir}: Reihenfolge"
                    Expect.all rows (fun (_, m) -> m.ShowsDate && not m.DayLine) $"{field} {dir}: Datum überall, keine Linie"
        }

        test "Leere Liste ergibt keine Zeilen" {
            Expect.isEmpty (tableDayRows { Field = SortByDate; Direction = SortDesc } []) "nichts"
        }

        // ledger-pnjz3 im neuen Verbraucher: Spiegel-Datum (in Berlin 01:00) und Import-Datum (00:00)
        // desselben Tages, dazu ein Tag an zwei Stellen der gelieferten Liste. Verglich `tableDayRows`
        // Zeile für Zeile über `e.Date` statt über `dayGroups`/`entryDay`, trüge derselbe Tag zweimal
        // Datum und Linie.
        test "Zwei Uhrzeiten am selben Tag und ein Tag an zwei Stellen: je Tag genau einmal Datum und Linie" {
            let d10a, d10b, d9 = DateTime(2026, 11, 10, 1, 0, 0), DateTime(2026, 11, 10, 0, 0, 0), DateTime(2026, 11, 9)
            let entries =
                [ entryView (accountId 1) d10a "Spiegel10"
                  entryView (accountId 1) d9 "Tag9"
                  entryView (accountId 1) d10b "Import10" ]
            let rows = tableDayRows { Field = SortByDate; Direction = SortDesc } entries
            Expect.equal
                (marks rows)
                [ "Spiegel10", true, false
                  "Import10", false, false
                  "Tag9", true, true ]
                "der 10.11. steht zusammen, mit einem Datum und ohne Linie innerhalb des Tages"
        }
    ]

let private mirrorRunSubtitleTests =
    testList "mirrorRunSubtitle (ledger-n4vte)" [

        let today = DateTime(2026, 10, 18, 9, 0, 0, DateTimeKind.Local)
        let ranAt (date: DateTime) = DateTime(date.Year, date.Month, date.Day, 22, 24, 0, DateTimeKind.Local)
        let ok =
            MirrorRunSucceeded { NewEntries = 1; ChangedEntries = 0; DeletedEntries = 0; ServerKnowledge = 1L }

        test "Ein Lauf von heute heißt 'Gespiegelt heute 22:24'" {
            Expect.equal (mirrorRunSubtitle today { RanAt = ranAt today; Outcome = ok }) "Gespiegelt heute 22:24" "Heute"
        }

        test "Ein Lauf von gestern nennt 'gestern'" {
            Expect.equal
                (mirrorRunSubtitle today { RanAt = ranAt (today.AddDays -1.0); Outcome = ok })
                "Gespiegelt gestern 22:24"
                "Gestern"
        }

        test "Ein älterer Lauf nennt das Datum ohne Jahr" {
            Expect.equal
                (mirrorRunSubtitle today { RanAt = ranAt (DateTime(2026, 10, 3)); Outcome = ok })
                "Gespiegelt 03.10. 22:24"
                "Datum"
        }

        test "Ein gescheiterter Lauf steht genauso sichtbar da (ADR 0014)" {
            let text = mirrorRunSubtitle today { RanAt = ranAt today; Outcome = MirrorRunFailed "Token abgelaufen" }
            Expect.stringContains text "gescheitert" "Fehler benannt"
            Expect.stringContains text "Token abgelaufen" "Grund genannt"
        }
    ]

/// Quelltext-Zusicherungen zur Umstellung (`ledger-n4vte`). `dotnet test` kann die
/// Seite nicht rendern (kein Fable/React-Kontext, siehe Modulkopf); der Quelltext ist
/// das Prüfobjekt, wie bei den Wächtern oben. Das gerenderte Ergebnis belegen die
/// Screenshots unter `docs/ux/kassenbuch/screenshots/`.
let private calmListSourceTests =
    testList "Kassenbuch als ruhige Liste (ledger-n4vte, ADR 0049)" [

        test "Negativer Kontostand ist Rot, positiver neutral" {
            Expect.stringContains (Client.DesignSystem.Money.accountBalanceClass false -173.28m) Client.DesignSystem.Tokens.Colors.error "negativ"
            Expect.isFalse
                ((Client.DesignSystem.Money.accountBalanceClass false 5040.62m).Contains Client.DesignSystem.Tokens.Colors.error)
                "positiv nicht Rot"
        }
    ]

let private accountCardsTests =
    testList "buildAccountCards" [

        test "'Alle Konten' steht zuerst und traegt die Summe aller Kontostaende" {
            let accounts = [ accountView 1 "Konto A"; accountView 2 "Konto B" ]
            let balances =
                [ { AccountId = accountId 1; Balance = eur 100m }
                  { AccountId = accountId 2; Balance = eur -20m } ]

            let cards = buildAccountCards accounts (Success balances)
            Expect.equal (cards |> List.map (fun c -> c.Filter)) [ AllAccounts; OneAccount (accountId 1); OneAccount (accountId 2) ]
                "Alle Konten zuerst, danach die Konten in ihrer Reihenfolge"
            Expect.equal (cards |> List.map (fun c -> c.Balance)) [ BalanceShown (eur 80m); BalanceShown (eur 100m); BalanceShown (eur -20m) ]
                "Summe 100 - 20, danach jeder eigene Stand"
        }

        test "Ein Konto ohne Eintrag in einer erfolgreichen Antwort hat keine Buchungen und zeigt Null" {
            let cards = buildAccountCards [ accountView 1 "Konto A"; accountView 2 "Konto B" ] (Success [ { AccountId = accountId 1; Balance = eur 5m } ])
            Expect.equal (cards |> List.item 2).Balance (BalanceShown (eur 0m)) "Stand Null"
        }

        // Regression ledger-vq2g8 (Bestandsreview 2026-11-06): brach der Abruf der Kontostände
        // ab, zeigte die Leiste für jedes Konto und für "Alle Konten" 0,00 €, was wie ein
        // echter Stand aussah. Jetzt trägt jede Karte den Zustand "gescheitert".
        test "Scheitert der Abruf der Kontostände, trägt keine Karte einen Betrag, sondern den Zustand gescheitert" {
            let cards = buildAccountCards [ accountView 1 "Konto A"; accountView 2 "Konto B" ] (Failure "Http error (0)")
            Expect.equal (cards |> List.map (fun c -> c.Filter)) [ AllAccounts; OneAccount (accountId 1); OneAccount (accountId 2) ]
                "die Karten bleiben als Kontofilter stehen"
            Expect.all cards (fun c -> c.Balance = BalanceUnavailable) "jede Karte gescheitert, kein 0,00 €"
        }

        // Regression ledger-vq2g8: auch beim Laden stand 0,00 € statt eines Platzhalters.
        test "Solange die Kontostände laden oder noch nicht angefragt sind, zeigt jede Karte den Zustand lädt" {
            for balances in [ Loading; NotAsked ] do
                let cards = buildAccountCards [ accountView 1 "Konto A" ] balances
                Expect.hasLength cards 2 "Alle Konten und das Konto"
                Expect.all cards (fun c -> c.Balance = BalancePending) $"{balances}: lädt, kein Betrag"
        }

        test "Nur ein gescheiterter Abruf bringt die Zeile mit Erneut laden, die LoadBalances schickt" {
            match balancesNotice (Failure "x") None with
            | Some notice ->
                Expect.equal notice.Text "Kontostände konnten nicht geladen werden" "Text"
                Expect.equal notice.RetryLabel "Erneut laden" "Knopf"
                Expect.equal notice.Retry LoadBalances "Erneut laden lädt die Kontostände"
            | None -> failtest "Hinweis erwartet"
            for balances in [ Success []; Loading; NotAsked ] do
                Expect.isNone (balancesNotice balances None) $"{balances}: kein Hinweis"
        }
    ]

/// Entscheidung Roman, 2026-09-18 (`ledger-d4kx8`, Variante 2): eingeblendet zählen
/// gelöschte Buchungen in Trefferzahl UND Summe (Code bleibt, nur der Entwurf wird
/// angepasst). Die Zeile über der Liste sagt das jetzt explizit, im Stil "13
/// Buchungen, davon 1 in YNAB gelöscht". Ausgeblendet bleibt der Satz aus
/// `ledger-p3n8k` unverändert.
let private deletedCountTextTests =
    testList "deletedCountText" [

        test "Ausgeblendet nennt Zahl und Zustand, Singular bei genau einer Buchung" {
            Expect.equal (deletedCountText 0 1 false) "1 gelöschte Buchung ausgeblendet" "Singular"
            Expect.equal (deletedCountText 0 3 false) "3 gelöschte Buchungen ausgeblendet" "Plural"
        }

        test "Eingeblendet nennt die Trefferzahl und wie viele davon gelöscht sind" {
            Expect.equal
                (deletedCountText 13 1 true)
                "13 Buchungen, davon 1 gelöscht"
                "Beispiel aus der Entscheidung"
        }

        test "Eingeblendet: Singular bei genau einer Buchung insgesamt" {
            Expect.equal
                (deletedCountText 1 1 true)
                "1 Buchung, davon 1 gelöscht"
                "Die Trefferzahl bekommt Singular, nicht die Zahl der gelöschten"
        }
    ]

let private needsReviewChipLabelTests =
    testList "needsReviewChipLabel" [

        test "Zeigt die Zahl in Klammern, auch bei Null (ADR 0032)" {
            Expect.equal (needsReviewChipLabel 0) "Zu prüfen (0)" "Kein Sonderfall für Null"
            Expect.equal (needsReviewChipLabel 7) "Zu prüfen (7)" "Die Zahl aus dem Server-Wert"
        }
    ]

let private historyLinesForDisplayTests =
    testList "historyLinesForDisplay" [

        test "Zeigt die neueste Zeile oben, der Lesepfad liefert aber aufsteigend" {
            // ledger-h9tq2, Entscheidung Roman 2026-09-18: die Drehung sitzt in der
            // Anzeige. Ohne `List.rev` in `historyLinesForDisplay` bliebe die Liste
            // aufsteigend und dieser Test scheiterte: [1; 2; 3] statt [3; 2; 1].
            let ascending = [ historyLineAt 1; historyLineAt 2; historyLineAt 3 ]
            let displayed = historyLinesForDisplay ascending
            Expect.equal
                (displayed |> List.map (fun l -> l.Sequence))
                [ 3; 2; 1 ]
                "Neueste Zeile (höchste Sequenznummer) zuerst"
        }

        test "Die laufende Nummer je Zeile bleibt die aus dem Ereignis-Log, sie wird nicht neu vergeben" {
            let ascending = [ historyLineAt 1; historyLineAt 2; historyLineAt 3 ]
            let displayed = historyLinesForDisplay ascending
            Expect.equal
                (displayed |> List.map (fun l -> l.Sequence))
                (ascending |> List.map (fun l -> l.Sequence) |> List.rev)
                "Dieselben Sequenznummern wie im Log, nur die Reihenfolge dreht sich"
        }

        test "Eine leere Historie bleibt leer" {
            Expect.equal (historyLinesForDisplay []) [] "Nichts zu drehen"
        }
    ]

let private moduleStartupTests =
    testList "Modul-Startup (design-system-bq4tz)" [

        test "Der CLR-Typinitialisierer von Components.Ledger.View wirft keine TypeInitializationException" {
            // Regression: `deletedBadge` war ein parameterloser Top-Level-`let`-Wert, also
            // ein Feld. Ein Feldzugriff löst unter .NET F#s Modul-Startup-Code aus, der
            // ALLE Top-Level-Werte des Moduls initialisiert - hier `Badge.view { Badge.defaultProps
            // with ... }`, was unter echtem .NET (kein Fable/Feliz-Laufzeitkontext) eine
            // InvalidCastException wirft (ein Tuple lässt sich nicht auf Feliz.IReactProperty
            // casten). `deletedBadge` ist privat, deshalb erzwingt dieser Test den
            // Typinitialisierer direkt per Reflection (RunClassConstructor) statt ihn
            // über einen öffentlichen Aufruf indirekt zu triggern. Das bleibt auch nach dem
            // Fix ein sinnvoller Wächter: er scheitert wieder, sollte je ein neuer eager
            // ausgewerteter Top-Level-Wert in dieses Modul einziehen, unabhängig davon, ob es
            // wieder `deletedBadge` heißt oder anders.
            let startupType =
                Assembly.GetAssembly(typeof<Model>).GetType("<StartupCode$Client>.$Components.Ledger.View")
            RuntimeHelpers.RunClassConstructor(startupType.TypeHandle)
            Expect.isTrue true "Der Modul-Start lief durch, ohne dass ein Feld eager eine Feliz-Komponente gerendert hat"
        }
    ]

// ============================================
// Filterleiste und Summenzeile: reine Bausteine (ledger-j8xq4)
// ============================================
// Neue testList am Dateiende (Konvention dieses Batches): kein Eingriff in
// bestehende Listen, die ein paralleler Task (ledger-nnn47) in dieser Datei anfasst.

let private quickDateRangeTests =
    testList "Zeitraum-Schnellwahl: Von/Bis (Handoff 2.5: 'Die Schnellwahl füllt Von/Bis mit')" [

        let today = DateTime(2026, 9, 25)

        test "Dieser Monat: vom Monatsersten bis heute" {
            Expect.equal (quickDateRange today ThisMonth) (DateTime(2026, 9, 1), DateTime(2026, 9, 25)) "1.9. bis 25.9."
        }

        test "Letzter Monat: ganzer Vormonat" {
            Expect.equal (quickDateRange today LastMonth) (DateTime(2026, 8, 1), DateTime(2026, 8, 31)) "1.8. bis 31.8."
        }

        test "Letzter Monat über einen Jahreswechsel hinweg" {
            let januar = DateTime(2026, 1, 15)
            Expect.equal (quickDateRange januar LastMonth) (DateTime(2025, 12, 1), DateTime(2025, 12, 31)) "Dezember des Vorjahres"
        }

        test "Dieses Jahr: vom 1. Januar bis heute" {
            Expect.equal (quickDateRange today ThisYear) (DateTime(2026, 1, 1), DateTime(2026, 9, 25)) "1.1. bis 25.9."
        }

        test "Letzte 12 Monate: heute minus 12 Monate bis heute" {
            Expect.equal (quickDateRange today Last12Months) (DateTime(2025, 9, 25), DateTime(2026, 9, 25)) "Rollierendes Jahr"
        }

        test "dateQuickLabel liefert die Chip-Kurzform" {
            Expect.equal (dateQuickLabel Last12Months) "12 Monate" "Handoff-Kurzform für den Chip"
        }
    ]

let private amountFilterTextTests =
    testList "Betrags-Suchfeld: parseAmountFilterText / formatAmountDraft" [

        test "Leerer Text ist kein Filter" {
            Expect.equal (parseAmountFilterText "") AmountTextEmpty "Leer heißt: kein Wert"
            Expect.equal (parseAmountFilterText "   ") AmountTextEmpty "Nur Leerzeichen zählt auch als leer"
        }

        test "Punkt und Komma werden beide als Dezimaltrennzeichen gelesen" {
            Expect.equal (parseAmountFilterText "12.50") (AmountTextValue 12.50m) "Punkt (Invariant Culture)"
            Expect.equal (parseAmountFilterText "12,50") (AmountTextValue 12.50m) "Komma (Roman tippt deutsch)"
        }

        // ADR 0095: der Filter vergleicht die Höhe, ein Vorzeichen ist im Feld nicht lesbar.
        test "Ein Vorzeichen ist unlesbar, die Richtung kommt aus dem Umschalter" {
            Expect.equal (parseAmountFilterText "-9,80") AmountTextUnreadable "Minus wird nicht angenommen"
            Expect.equal (parseAmountFilterText "+9,80") AmountTextUnreadable "Plus wird nicht angenommen"
        }

        // ledger-dn4vy: unlesbar und leer waren beide `None`, ein „abc“ nahm so einen aktiven Filter weg.
        test "Unlesbarer Text ist eigens unlesbar, nicht leer, und wirft keine Ausnahme" {
            Expect.equal (parseAmountFilterText "abc") AmountTextUnreadable "Kein Absturz, aber auch kein leeres Feld"
            Expect.equal (parseAmountFilterText "5,,0") AmountTextUnreadable "Zwei Trennzeichen sind unlesbar"
        }

        test "Eine Filtergrenze: leer nimmt sie weg, lesbar setzt sie, unlesbar lässt die bisherige stehen" {
            Expect.equal (amountFilterValue (Some 5m) "") None "leer"
            Expect.equal (amountFilterValue (Some 5m) "7,5") (Some 7.5m) "lesbar"
            Expect.equal (amountFilterValue (Some 5m) "abc") (Some 5m) "unlesbar mit Filter"
            Expect.equal (amountFilterValue None "abc") None "unlesbar ohne Filter"
        }

        // ledger-awf5b: der Entwurf entspricht der Grenze als Wert, nicht als Text.
        test "amountDraftMatches: leer entspricht keiner Grenze" {
            Expect.isTrue (amountDraftMatches None "") "leer ohne Grenze"
            Expect.isTrue (amountDraftMatches None "   ") "Leerzeichen ohne Grenze"
            Expect.isFalse (amountDraftMatches (Some 12.5m) "") "leer bei gesetzter Grenze"
        }

        test "amountDraftMatches: gleicher Wert mit Komma und Punkt entspricht" {
            Expect.isTrue (amountDraftMatches (Some 12.5m) "12,50") "Komma"
            Expect.isTrue (amountDraftMatches (Some 12.5m) "12.50") "Punkt"
            Expect.isTrue (amountDraftMatches (Some 12.5m) "12,5") "ohne Nachkommanull"
            Expect.isTrue (amountDraftMatches (Some 12.5m) " 12,50 ") "mit Leerzeichen"
        }

        test "amountDraftMatches: anderer Wert entspricht nicht" {
            Expect.isFalse (amountDraftMatches (Some 12.5m) "5") "anderer Wert"
            Expect.isFalse (amountDraftMatches None "5") "Wert ohne Grenze"
        }

        test "amountDraftMatches: unlesbarer Text entspricht nie" {
            Expect.isFalse (amountDraftMatches (Some 12.5m) "abc") "unlesbar bei Grenze"
            Expect.isFalse (amountDraftMatches None "abc") "unlesbar ohne Grenze"
        }

        test "Das Feld gilt nur bei unlesbarem Text als ungültig" {
            Expect.isTrue (amountFilterTextInvalid "abc") "unlesbar"
            Expect.isFalse (amountFilterTextInvalid "") "leer"
            Expect.isFalse (amountFilterTextInvalid "12,50") "lesbar"
        }

        test "formatAmountDraft schreibt mit Punkt (Invariant Culture), die Rückrichtung von parseAmountFilterText" {
            Expect.equal (formatAmountDraft 12.5m) "12.5" "Punkt, kein Komma"
        }
    ]

let private filtersTests =
    testList "Filters: hasAnyFilter und die einzelnen Kriterien" [

        test "noFilters hat keinen aktiven Filter" {
            Expect.isFalse (hasAnyFilter noFilters) "Frisch: nichts aktiv"
        }

        test "Ein gesetzter Kategorie-Filter zählt als aktiv" {
            let filters = { noFilters with CategoryIds = Set.ofList [ Guid.NewGuid() ] }
            Expect.isTrue (hasCategoryFilter filters) "Kategorie ist gesetzt"
            Expect.isTrue (hasAnyFilter filters) "Und zählt zu 'irgendein Filter aktiv'"
        }

        test "Ein gesetzter Zeitraum zählt als aktiv" {
            let filters = { noFilters with DateRange = Some { Quick = Some ThisYear; From = Some DateTime.Today; To = Some DateTime.Today } }
            Expect.isTrue (hasAnyFilter filters) "Zeitraum ist gesetzt"
        }

        test "Suche und Betrag zählen je einzeln als aktiv" {
            Expect.isTrue (hasAnyFilter { noFilters with Search = Some "Kuchen" }) "Suche"
            Expect.isTrue (hasAnyFilter { noFilters with AmountMin = Some 5m }) "Betrag von"
            Expect.isTrue (hasAnyFilter { noFilters with AmountMax = Some 5m }) "Betrag bis"
        }
    ]

// ---------------------------------------------------------------------------
// Filterleiste und Summenzeile nach ADR 0049 (ledger-m23nz)
// ---------------------------------------------------------------------------

let private filterBarModel () : Model = fst (Components.Ledger.State.init ())

let private filteredModel (entries: RemoteData<LedgerEntryView list>) : Model =
    let m = filterBarModel ()
    { m with Filters = { m.Filters with CategoryIds = Set.ofList [ Guid.NewGuid() ] }; Entries = entries }

let private filterBarRuhigTests =
    testList "Filterleiste und Summenzeile (ledger-m23nz)" [

        test "popoverWidth: Kategorie hat eine eigene Breite, sonst die Standardbreite" {
            // ledger-r8h19: ohne Tailwind-Größe als Klassenstring; die Breiten selbst stehen im
            // Design-System (FilterPopover), die Wahl je Chip ist die Aussage.
            Expect.equal (popoverWidth CategoryChip) Client.DesignSystem.FilterPopover.categoryWidthClass "Kategorie"
            for chip in [ DateChip; AmountChip ] do
                Expect.equal (popoverWidth chip) Client.DesignSystem.FilterPopover.defaultWidthClass $"{chip}"
        }

        test "summaryState: ohne Filter Hidden, auch während des Ladens" {
            let m = { filterBarModel () with Entries = Loading }
            Expect.equal (summaryState m) SummaryState.Hidden "ohne Filter"
        }

        test "summaryState: gefiltert und Loading ist Loading" {
            Expect.equal (summaryState (filteredModel Loading)) SummaryState.Loading "Laden"
        }

        test "summaryState: gefiltert und Success ist Ready, auch bei 0 Treffern" {
            Expect.equal (summaryState (filteredModel (Success []))) SummaryState.Ready "0 Treffer"
        }

        test "summaryState: gefiltert und Failure zeigt keine Zeile" {
            Expect.equal (summaryState (filteredModel (Failure "x"))) SummaryState.Hidden "Fehler"
        }

        test "summaryCountText: 0, 1 und 12116" {
            Expect.equal (summaryCountText 0) "0 Buchungen" "0"
            Expect.equal (summaryCountText 1) "1 Buchung" "1"
            Expect.equal (summaryCountText 12116) "12.116 Buchungen" "12.116"
        }
    ]

[<Tests>]
let ledgerViewTests =
    testList
        "Kassenbuch-Seite: View-Bausteine"
        [ abbreviationTests
          groupByDateTests
          formatEntryDateTests
          categoryLabelTests
          qualifyTests
          categoryLabelQualifiedTests
          categoryColorTests
          categoryColorCssBindingTests
          payeeLabelTests
          statusColumnTests
          entryRowClassNameTests
          tableDayRowsTests
          mirrorRunSubtitleTests
          calmListSourceTests
          accountCardsTests
          deletedCountTextTests
          needsReviewChipLabelTests
          historyLinesForDisplayTests
          moduleStartupTests
          quickDateRangeTests
          amountFilterTextTests
          filtersTests
          filterBarRuhigTests ]
