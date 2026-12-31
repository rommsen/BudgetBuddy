/// MT535-Leser für den Depotbestand der ING (banking-import-g8j9q, ADR 0117 Punkt 4 und 7). Alle Dokumente hier sind
/// synthetisch: erfundene Namen, ISINs mit Land XX und gültiger Prüfziffer, erfundene Stückzahlen und Beträge.
module Tests.IngMt535Tests

open System
open System.Text
open Expecto
open Shared.Domain
open Server.Ing.Mt535

let private isinA = "XX0000000010"
let private isinB = "XX0000000028"

/// Ein Teil wie aus dem Sidecar: Latin-1, Zeilen mit CRLF.
let private part (lines: string list) : byte[] =
    Encoding.Latin1.GetBytes(String.Join("\r\n", "" :: lines))

let private genl (page: string) (statement: string list) =
    [ ":16R:GENL"; $":28E:{page}"; ":13A::STAT//535" ] @ statement @ [ ":16S:GENL" ]

/// Ein `FIN`-Block aus den Feldern dazwischen.
let private fin (fields: string list) = [ ":16R:FIN" ] @ fields @ [ ":16S:FIN" ]

let private instrument (isin: string) = [ $":35B:ISIN {isin}"; "/XX/TEST01"; "ERFUNDENER FONDS" ]

let private document (blocks: string list) = part (genl "1/ONLY" [] @ blocks @ [ "-" ])

let private read (parts: byte[] list) : DepotHoldings =
    match readParts parts with
    | Ok holdings -> holdings
    | Error e -> failtestf "Depotbestand nicht lesbar: %s" (describeError ImportBank.Ing e)

let private onlyPosition (bytes: byte[]) : DepotPosition =
    match (read [ bytes ]).Positions with
    | [ position ] -> position
    | other -> failtestf "eine Position erwartet, war %A" other

let private readError (bytes: byte[]) : Mt535ReadError =
    match readParts [ bytes ] with
    | Ok holdings -> failtestf "Lesen sollte scheitern, war %A" holdings
    | Error e -> e

let private euro (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

[<Tests>]
let mt535ReaderTests =
    testList "MT535-Leser" [
        testCase "Eine Position trägt ISIN, WKN, Name, Stückzahl, Kurs, Handelsplatz, Kurszeitpunkt, Wert und Einstand" <| fun () ->
            let position =
                document (
                    fin [ yield! instrument isinA
                          ":90B::MRKT//ACTU/EUR463,4"
                          ":94B::PRIC//LMAR/XGAT"
                          ":98C::PRIC//20261217173512"
                          ":93B::AGGR//UNIT/2,"
                          ":19A::HOLD//EUR926,8"
                          ":70E::HOLD//1STK"
                          "2400,25+EUR" ])
                |> onlyPosition
            Expect.equal
                position
                { Isin = isinA
                  Wkn = Some "TEST01"
                  Name = "ERFUNDENER FONDS"
                  Quantity = 2m
                  Price = Some(PriceAmount(euro 463.4m))
                  MarketPlace = Some "XGAT"
                  PriceTime = Some(PricedAt(DateTime(2026, 12, 17, 17, 35, 12)))
                  Value = Some(euro 926.8m)
                  CostPrice = Some(euro 400.25m) }
                "alle Felder"

        testCase "Bruchstücke werden mit allen Nachkommastellen gelesen" <| fun () ->
            let position =
                document (fin [ yield! instrument isinA; ":93B::AGGR//UNIT/429,75482" ]) |> onlyPosition
            Expect.equal position.Quantity 429.75482m "Bruchstück"

        testCase "Ein Kurs in Prozent aus :90A: wird als Prozentkurs gelesen" <| fun () ->
            let position =
                document (fin [ yield! instrument isinA; ":90A::MRKT//PRCT/101,5"; ":93B::AGGR//UNIT/10," ])
                |> onlyPosition
            Expect.equal position.Price (Some(PricePercent 101.5m)) "Prozent vom Nennwert"

        testCase "Ohne :98C::PRIC gilt der Tag aus :98A::PRIC, ohne beide fehlt der Kurszeitpunkt" <| fun () ->
            let withDay =
                document (fin [ yield! instrument isinA; ":98A::PRIC//20261216"; ":93B::AGGR//UNIT/1," ])
                |> onlyPosition
            Expect.equal withDay.PriceTime (Some(PricedOn(DateOnly(2026, 12, 16)))) "nur der Tag"
            let without = document (fin [ yield! instrument isinA; ":93B::AGGR//UNIT/1," ]) |> onlyPosition
            Expect.isNone without.PriceTime "kein Kurszeitpunkt"
            Expect.isNone without.Price "kein Kurs"
            Expect.isNone without.Value "kein Wert"
            Expect.isNone without.CostPrice "kein Einstand"

        testCase "Umlaute im Namen kommen aus Latin-1, ein Name über zwei Zeilen wird mit Leerzeichen verbunden" <| fun () ->
            let position =
                document (
                    fin [ $":35B:ISIN {isinA}"; "/XX/TEST01"; "ÄRGERFREIE ÖKO-FONDS"; "MÜNZE GROß Ü"; ":93B::AGGR//UNIT/1," ])
                |> onlyPosition
            Expect.equal position.Name "ÄRGERFREIE ÖKO-FONDS MÜNZE GROß Ü" "Latin-1"

        testCase "Ohne Zeile /Land/WKN ist die WKN leer und alle übrigen Zeilen sind der Name" <| fun () ->
            let position =
                document (fin [ $":35B:ISIN {isinA}"; "ERFUNDENE AKTIE"; ":93B::AGGR//UNIT/1," ]) |> onlyPosition
            Expect.isNone position.Wkn "keine WKN"
            Expect.equal position.Name "ERFUNDENE AKTIE" "Name"

        testCase "Zwei Teile ergeben die Positionen in Reihenfolge, Stichtag aus dem ersten, Gesamtwert aus dem letzten" <| fun () ->
            let first =
                part (
                    genl "1/MORE" [ ":98C::STAT//20261218120000" ]
                    @ fin [ yield! instrument isinA; ":93B::AGGR//UNIT/1,"; ":19A::HOLD//EUR10," ])
            let second =
                part (
                    genl "2/LAST" []
                    @ fin [ yield! instrument isinB; ":93B::AGGR//UNIT/2,"; ":19A::HOLD//EUR20,5" ]
                    @ [ ":16R:ADDINFO"; ":19A::HOLP//EUR30,5"; ":16S:ADDINFO"; "-" ])
            let holdings = read [ first; second ]
            Expect.equal (holdings.Positions |> List.map (fun p -> p.Isin)) [ isinA; isinB ] "Reihenfolge der Teile"
            Expect.equal holdings.StatementTime (Some(PricedAt(DateTime(2026, 12, 18, 12, 0, 0)))) "Stichtag"
            Expect.equal holdings.Total (Some(euro 30.5m)) "Gesamtwert"

        testCase "Ohne Teile ist der Bestand leer" <| fun () ->
            Expect.equal (read []) { StatementTime = None; Positions = []; Total = None } "leer"

        testCase "Felder in einem Unterblock (SUBBAL) gehören nicht zur Position" <| fun () ->
            let position =
                document (
                    fin [ yield! instrument isinA
                          ":16R:SUBBAL"
                          ":93C::TAVI//UNIT/AVAI/5,"
                          ":19A::HOLD//EUR1,"
                          ":16S:SUBBAL"
                          ":93B::AGGR//UNIT/7,"
                          ":19A::HOLD//EUR70," ])
                |> onlyPosition
            Expect.equal position.Quantity 7m "Stückzahl aus :93B::AGGR"
            Expect.equal position.Value (Some(euro 70m)) "Wert der Position, nicht des Unterbestands"

        // Format von `:70E::HOLD` bei der ING (Depot-Sonde 2026-12-18, anonymisiert): erste Zeile Stückart, zweite Zeile
        // eine Kennziffer (hier 2), direkt danach der Einstandskurs je Stück, `+` und die Währung.
        testCase "Der Einstandskurs steht in der zweiten Zeile von :70E::HOLD hinter einer Kennziffer" <| fun () ->
            let position =
                document (
                    fin [ yield! instrument isinA; ":93B::AGGR//UNIT/1,"; ":70E::HOLD//1STK"; "2150,271504+EUR" ])
                |> onlyPosition
            Expect.equal position.CostPrice (Some(euro 150.271504m)) "Kennziffer 2, Kurs 150,271504"
            let oneLine =
                document (fin [ yield! instrument isinA; ":93B::AGGR//UNIT/1,"; ":70E::HOLD//1STK" ]) |> onlyPosition
            Expect.isNone oneLine.CostPrice "ohne zweite Zeile kein Einstand und kein Fehler"

        testCase "Fehlt die ISIN, ist das ganze Dokument unlesbar mit festem Satz" <| fun () ->
            let bytes =
                document (
                    fin [ yield! instrument isinA; ":93B::AGGR//UNIT/1," ]
                    @ fin [ ":35B:/XX/TEST02"; "ERFUNDENE AKTIE"; ":93B::AGGR//UNIT/3," ])
            let error = readError bytes
            Expect.equal error MissingIsin "ISIN fehlt"
            Expect.equal (describeError ImportBank.Ing error) "Eine Position im Depotbestand der ING nennt keine ISIN." "fester Satz"

        // banking-import-khyrs: das Dokument kommt von der ING oder von der Consorsbank.
        testCase "Jeder Satz zu einem Lesefehler und zur Summe nennt die Bank, von der das Dokument kommt" <| fun () ->
            let errors = [ NotMt535; UnclosedBlock; MissingIsin; InvalidIsin; MissingQuantity; UnreadableValue ":90B::MRKT" ]
            for error in errors do
                let ing, consors = describeError ImportBank.Ing error, describeError ImportBank.Consors error
                Expect.stringContains ing "Depotbestand der ING" $"%A{error}: ING"
                Expect.equal consors (ing.Replace("der ING", "der Consorsbank")) $"%A{error}: Consors"
            let mismatched =
                read [ document (fin [ yield! instrument isinA; ":93B::AGGR//UNIT/1,"; ":19A::HOLD//EUR1," ] @ [ ":16R:ADDINFO"; ":19A::HOLP//EUR2,"; ":16S:ADDINFO" ]) ]
            Expect.stringStarts (Expect.wantSome (consistencyLogLine ImportBank.Consors mismatched) "Zeile") "Consors: " "Logzeile"

        testCase "Eine ISIN mit falscher Prüfziffer ist keine ISIN" <| fun () ->
            let error = readError (document (fin [ yield! instrument "XX0000000011"; ":93B::AGGR//UNIT/1," ]))
            Expect.equal error InvalidIsin "Prüfziffer"
            Expect.isFalse ((describeError ImportBank.Ing error).Contains "XX0000000011") "ohne ISIN im Satz"

        testCase "Fehlt die Stückzahl, ist das ganze Dokument unlesbar mit festem Satz ohne Inhalt" <| fun () ->
            let missing = readError (document (fin (instrument isinA @ [ ":19A::HOLD//EUR12,34" ])))
            Expect.equal missing MissingQuantity "ohne :93B:"
            Expect.equal (describeError ImportBank.Ing missing) "Eine Position im Depotbestand der ING nennt keine Stückzahl." "fester Satz"
            let nominal = readError (document (fin (instrument isinA @ [ ":93B::AGGR//FAMT/1000," ])))
            Expect.equal nominal MissingQuantity "Nennwert ist keine Stückzahl"

        testCase "Ein unlesbarer Wert in einem gelesenen Feld macht das Dokument unlesbar und nennt nur das Feld" <| fun () ->
            let error =
                readError (document (fin [ yield! instrument isinA; ":90B::MRKT//ACTU/EURabc"; ":93B::AGGR//UNIT/1," ]))
            Expect.equal error (UnreadableValue ":90B::MRKT") "Kurs unlesbar"
            Expect.equal
                (describeError ImportBank.Ing error)
                "Der Depotbestand der ING hat einen unlesbaren Wert im Feld :90B::MRKT."
                "nur das Kennzeichen"

        testCase "Ein nicht geschlossener Block heißt, der Teil ist abgeschnitten" <| fun () ->
            let bytes = part (genl "1/ONLY" [] @ [ ":16R:FIN"; yield! instrument isinA; ":93B::AGGR//UNIT/1," ])
            Expect.equal (readError bytes) UnclosedBlock "FIN offen"

        testCase "Ein Teil ohne GENL ist kein MT535" <| fun () ->
            Expect.equal (readError (Encoding.Latin1.GetBytes "kein Depotbestand")) NotMt535 "kein MT535"

        testCase "Weicht die Summe der Positionswerte vom Gesamtwert ab, gibt es eine Logzeile ohne Werte" <| fun () ->
            let withTotal (total: string) =
                document (
                    fin [ yield! instrument isinA; ":93B::AGGR//UNIT/1,"; ":19A::HOLD//EUR10," ]
                    @ fin [ yield! instrument isinB; ":93B::AGGR//UNIT/1,"; ":19A::HOLD//EUR20,5" ]
                    @ [ ":16R:ADDINFO"; $":19A::HOLP//EUR{total}"; ":16S:ADDINFO" ])
                |> fun bytes -> read [ bytes ]
            Expect.isNone (consistencyLogLine ImportBank.Ing (withTotal "30,5")) "Summe passt"
            match consistencyLogLine ImportBank.Ing (withTotal "31,5") with
            | Some line ->
                Expect.equal
                    line
                    "ING: Depotbestand gelesen, die Summe der Positionswerte weicht vom Gesamtwert ab."
                    "fester Satz"
                Expect.isFalse (line |> Seq.exists Char.IsDigit) "keine Werte in der Logzeile"
            | None -> failtest "Abweichung erwartet"
            Expect.isNone (consistencyLogLine ImportBank.Ing (read [ document (fin [ yield! instrument isinA; ":93B::AGGR//UNIT/1," ]) ])) "ohne Gesamtwert nichts zu vergleichen"
    ]
