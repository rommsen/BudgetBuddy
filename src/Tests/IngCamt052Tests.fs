/// CAMT-Leser und Importschlüssel ING (banking-import-pg8ba, ADR 0102 Punkt 3 und 4). Die
/// Beispieldokumente unter `Fixtures/camt052/` sind synthetisch: erfundene Namen, Test-IBANs.
module Tests.IngCamt052Tests

open System
open System.IO
open System.Text
open Expecto
open FsCheck
open Shared.Domain
open Server.Ing.Camt052
open Server.Ing.IngImportKey

let private fixtureDir = Path.Combine(__SOURCE_DIRECTORY__, "Fixtures", "camt052")

let private fixtureBytes (name: string) : byte[] = File.ReadAllBytes(Path.Combine(fixtureDir, name))

let private readFixture (name: string) : CamtEntry list =
    match readBytes (fixtureBytes name) with
    | Ok entries -> entries
    | Error e -> failtestf "Beispiel %s nicht lesbar: %s" name (describeError e)

let private keysOf (entries: CamtEntry list) : string list =
    keyEntries entries |> List.map (fun k -> k.Key)

let private accountA = "DE89370400440532013000"

/// Ein Eintrag als Grundlage für abgewandelte Fälle.
let private sampleEntry : CamtEntry = {
    AccountIban = accountA
    BookingDate = DateOnly(2026, 11, 29)
    ValueDate = Some(DateOnly(2026, 11, 29))
    AmountCents = -350L
    Currency = "EUR"
    BankTransactionCode = "///NMSC+005"
    CounterpartyName = "Kiosk Übermut"
    CounterpartyIban = ""
    RemittanceInfo = "Kartenzahlung Zeitung"
}

let private document (entries: string) : string =
    $"""<?xml version="1.0" encoding="UTF-8"?>
<Document xmlns="urn:iso:std:iso:20022:tech:xsd:camt.052.001.02"><BkToCstmrAcctRpt><Rpt>
<Acct><Id><IBAN>DE89370400440532013000</IBAN></Id></Acct>{entries}</Rpt></BkToCstmrAcctRpt></Document>"""

let private readError (xml: string) : string =
    match readString xml with
    | Ok _ -> failtest "Lesen sollte scheitern"
    | Error e -> describeError e

[<Tests>]
let camtReaderTests =
    testList "CAMT-Leser" [
        testCase "Gutschrift und Lastschrift tragen Vorzeichen, Tage, Gegenseite und Verwendungszweck wie im Dokument" <| fun () ->
            let entries = readFixture "gutschrift-und-lastschrift.xml"
            let expected = [
                { AccountIban = accountA
                  BookingDate = DateOnly(2026, 11, 27)
                  ValueDate = Some(DateOnly(2026, 11, 28))
                  AmountCents = 123456L
                  Currency = "EUR"
                  BankTransactionCode = "PMNT/RCDT/ESCT/NTRF+166"
                  CounterpartyName = "Muster & Söhne GmbH"
                  CounterpartyIban = "DE02120300000000202051"
                  RemittanceInfo = "Gehalt November, Prämie inkl. Zuschlag 50%" }
                { AccountIban = accountA
                  BookingDate = DateOnly(2026, 11, 28)
                  ValueDate = Some(DateOnly(2026, 11, 28))
                  AmountCents = -4711L
                  Currency = "EUR"
                  BankTransactionCode = "PMNT/ICDT/ESDD/NDDT+105"
                  CounterpartyName = "Bäckerei Größe | Café"
                  CounterpartyIban = "DE02100100100006820101"
                  RemittanceInfo = "Brötchen <2x> & Kaffee  \"groß\"" }
            ]
            Expect.equal entries expected "Einträge wie im Dokument"

        testCase "Fehlende optionale Elemente werden leer" <| fun () ->
            let entries = readFixture "fehlende-elemente.xml"
            Expect.equal entries [
                { AccountIban = accountA
                  BookingDate = DateOnly(2026, 11, 30)
                  ValueDate = None
                  AmountCents = -2000L
                  Currency = "EUR"
                  BankTransactionCode = "///"
                  CounterpartyName = ""
                  CounterpartyIban = ""
                  RemittanceInfo = "" }
            ] "leere Werte"

        testCase "Die Übersetzung nimmt den Schlüssel als Id, lässt Reference und RawData leer und normalisiert Payee und Memo" <| fun () ->
            let transactions = readFixture "gutschrift-und-lastschrift.xml" |> bankTransactionsOf
            let debit = transactions.[1]
            let debitKey = (keysOf (readFixture "gutschrift-und-lastschrift.xml")).[1]
            Expect.equal debit.Id (TransactionId debitKey) "Id ist der Schlüssel"
            Expect.equal debit.BookingDate (DateTime(2026, 11, 28)) "Buchungstag"
            Expect.equal debit.Amount { Amount = -47.11m; Currency = "EUR" } "Betrag"
            Expect.equal debit.Payee (Some "Bäckerei Größe | Café") "Payee"
            Expect.equal debit.Memo "Brötchen <2x> & Kaffee \"groß\"" "Memo mit einfachem Leerzeichen"
            Expect.equal debit.Reference "" "keine Reference"
            Expect.equal debit.RawData "" "keine Rohdaten, keine Kontodaten im Log"
            let withoutParty = readFixture "fehlende-elemente.xml" |> bankTransactionsOf |> List.exactlyOne
            Expect.equal withoutParty.Payee None "ohne Gegenseite kein Payee"
            let messyName = bankTransactionsOf [ { sampleEntry with CounterpartyName = "  Kiosk  Übermut " } ] |> List.exactlyOne
            Expect.equal messyName.Payee (Some "Kiosk Übermut") "Payee mit einfachem Leerzeichen, außen getrimmt"

        testCase "Ein Abruf in zwei Teilen ergibt dasselbe wie derselbe Abruf in einem Teil" <| fun () ->
            let parts =
                match readParts [ fixtureBytes "zwei-teile-1.xml"; fixtureBytes "zwei-teile-2.xml" ] with
                | Ok entries -> entries
                | Error e -> failtest (describeError e)
            let whole = readFixture "ein-teil.xml"
            Expect.equal parts whole "Einträge gleich"
            Expect.equal (keysOf parts) (keysOf whole) "Schlüssel gleich, auch für die gleiche Buchung über beide Teile"
            Expect.equal (keyEntries parts |> List.map (fun k -> k.Number)) [ 1; 1; 2; 1 ] "Nummer zählt über die Teile"

        testCase "Ein Eintrag mit Status ungleich BOOK ist ein Fehler mit festem Satz" <| fun () ->
            let xml = document """<Ntry><Amt Ccy="EUR">1.00</Amt><CdtDbtInd>DBIT</CdtDbtInd><Sts>PDNG</Sts><BookgDt><Dt>2026-11-30</Dt></BookgDt></Ntry>"""
            Expect.equal (readError xml) "Der Kontoauszug der ING enthält eine Buchung, die nicht gebucht ist (Status nicht BOOK)." "Satz"

        testCase "Nicht lesbares XML ist ein Fehler mit festem Satz ohne Dokumentinhalt" <| fun () ->
            Expect.equal (readError "<Document><Rpt>DE89370400440532013000") "Der Kontoauszug der ING ist kein lesbares XML." "Satz"

        testCase "Ein Dokument ohne camt.052-Namensraum ist ein Fehler mit festem Satz" <| fun () ->
            Expect.equal (readError "<Document><BkToCstmrAcctRpt /></Document>") "Der Kontoauszug der ING ist kein camt.052-Dokument." "Satz"

        testCase "Ein Betrag ohne CdtDbtInd ist ein Fehler mit festem Satz" <| fun () ->
            let xml = document """<Ntry><Amt Ccy="EUR">1.00</Amt><Sts>BOOK</Sts><BookgDt><Dt>2026-11-30</Dt></BookgDt></Ntry>"""
            let message = readError xml
            Expect.equal message "Eine Buchung im Kontoauszug der ING hat keine Richtung (CdtDbtInd)." "Satz"

        testCase "Ein Betrag mit Bruchteil eines Cents ist ein Fehler mit festem Satz" <| fun () ->
            let xml = document """<Ntry><Amt Ccy="EUR">1.005</Amt><CdtDbtInd>DBIT</CdtDbtInd><Sts>BOOK</Sts><BookgDt><Dt>2026-11-30</Dt></BookgDt></Ntry>"""
            Expect.equal (readError xml) "Eine Buchung im Kontoauszug der ING hat keinen lesbaren Betrag." "Satz"

        // Spätere camt-Versionen schreiben den Status als `Sts/Cd` und den Buchungstag mitunter als `DtTm`.
        testCase "Status als Sts/Cd und Buchungstag als DtTm werden gelesen" <| fun () ->
            let xml = document """<Ntry><Amt Ccy="EUR">1.00</Amt><CdtDbtInd>DBIT</CdtDbtInd><Sts><Cd>BOOK</Cd></Sts><BookgDt><DtTm>2026-11-30T10:15:00</DtTm></BookgDt></Ntry>"""
            match readString xml with
            | Ok [ entry ] -> Expect.equal entry.BookingDate (DateOnly(2026, 11, 30)) "Buchungstag aus DtTm"
            | Ok other -> failtestf "ein Eintrag erwartet, %d gelesen" other.Length
            | Error e -> failtest (describeError e)

        testCase "Ein Betrag ohne Währung ist ein Fehler mit festem Satz" <| fun () ->
            let xml = document """<Ntry><Amt>1.00</Amt><CdtDbtInd>DBIT</CdtDbtInd><Sts>BOOK</Sts><BookgDt><Dt>2026-11-30</Dt></BookgDt></Ntry>"""
            Expect.equal (readError xml) "Eine Buchung im Kontoauszug der ING hat keine Währung (Ccy)." "Satz"

        // Ohne Grenze warf `amount * 100m` bzw. die Wandlung nach `int64` eine Ausnahme aus dem reinen Leser.
        testCase "Ein Betrag, dessen Cent nicht in int64 passen, ist ein Fehler mit festem Satz" <| fun () ->
            for amount in [ "92233720368547758.08"; "79228162514264337593543950335" ] do
                let xml = document ("<Ntry><Amt Ccy=\"EUR\">" + amount + "</Amt><CdtDbtInd>DBIT</CdtDbtInd><Sts>BOOK</Sts><BookgDt><Dt>2026-11-30</Dt></BookgDt></Ntry>")
                Expect.equal (readError xml) "Eine Buchung im Kontoauszug der ING hat keinen lesbaren Betrag." amount

        testCase "Der größte Betrag, dessen Cent in int64 passen, wird gelesen" <| fun () ->
            let xml = document """<Ntry><Amt Ccy="EUR">92233720368547758.07</Amt><CdtDbtInd>CRDT</CdtDbtInd><Sts>BOOK</Sts><BookgDt><Dt>2026-11-30</Dt></BookgDt></Ntry>"""
            match readString xml with
            | Ok [ entry ] -> Expect.equal entry.AmountCents Int64.MaxValue "Cent"
            | Ok other -> failtestf "ein Eintrag erwartet, %d gelesen" other.Length
            | Error e -> failtest (describeError e)

        // Nur die erste Transaktion zu lesen ergäbe einen Schlüssel aus unvollständigem Inhalt.
        testCase "Ein Eintrag mit mehr als einer Transaktion ist ein Fehler mit festem Satz" <| fun () ->
            let tx (name: string) = "<TxDtls><RltdPties><Cdtr><Nm>" + name + "</Nm></Cdtr></RltdPties></TxDtls>"
            let head = """<Amt Ccy="EUR">7.00</Amt><CdtDbtInd>DBIT</CdtDbtInd><Sts>BOOK</Sts><BookgDt><Dt>2026-11-30</Dt></BookgDt>"""
            let twoTx = document ("<Ntry>" + head + "<NtryDtls>" + tx "Kiosk Übermut" + tx "Bäckerei Größe" + "</NtryDtls></Ntry>")
            let twoDetails =
                document ("<Ntry>" + head + "<NtryDtls>" + tx "Kiosk Übermut" + "</NtryDtls><NtryDtls>" + tx "Bäckerei Größe" + "</NtryDtls></Ntry>")
            let expected = "Eine Buchung im Kontoauszug der ING enthält mehr als eine Transaktion (Sammelbuchung)."
            Expect.equal (readError twoTx) expected "zwei TxDtls"
            Expect.equal (readError twoDetails) expected "zwei NtryDtls"

        testCase "Ein Eintrag ohne Buchungstag ist ein Fehler mit festem Satz" <| fun () ->
            let xml = document """<Ntry><Amt Ccy="EUR">1.00</Amt><CdtDbtInd>DBIT</CdtDbtInd><Sts>BOOK</Sts></Ntry>"""
            Expect.equal (readError xml) "Eine Buchung im Kontoauszug der ING hat keinen lesbaren Buchungstag." "Satz"

        testCase "Ein Bericht ohne IBAN des Kontos ist ein Fehler mit festem Satz" <| fun () ->
            let xml = """<Document xmlns="urn:iso:std:iso:20022:tech:xsd:camt.052.001.02"><BkToCstmrAcctRpt><Rpt><Acct /></Rpt></BkToCstmrAcctRpt></Document>"""
            Expect.equal (readError xml) "Ein Bericht im Kontoauszug der ING nennt keine IBAN des Kontos." "Satz"

        testCase "Ein Fehler in einem Teil ist ein Fehler des ganzen Abrufs" <| fun () ->
            let broken = Encoding.UTF8.GetBytes "<kaputt"
            Expect.equal (readParts [ fixtureBytes "zwei-teile-1.xml"; broken ]) (Error NotReadableXml) "ganzer Abruf scheitert"
    ]

// NFD-Zerlegung für den Test, unabhängig vom Produktionscode (der Testlauf hat kein ICU).
let private toNfd (text: string) : string =
    text
        .Replace("ä", "ä").Replace("ö", "ö").Replace("ü", "ü")
        .Replace("Ä", "Ä").Replace("Ö", "Ö").Replace("Ü", "Ü")
        .Replace("é", "é")

[<Tests>]
let importKeyTests =
    testList "Importschlüssel ING" [
        // Regressionstest mit festen Werten (ADR 0102 Punkt 4). Schlägt er fehl, hat sich kanonische
        // Zeile, Normalisierung, Nummerierung oder Hash geändert: Das bringt schon gebuchte Umsätze
        // doppelt nach YNAB. Nicht die Literale anpassen, sondern eine neue Version (`v2`) mit eigenem
        // ADR einführen. Das gilt für jedes Literal hier. Die Schlüssel sind unabhängig vom
        // Produktionscode gerechnet: `printf '%s' '<Zeile>|<Nummer>' | shasum -a 256`, erste 28 Zeichen.
        testCase "Kanonische Zeile, Nummer und Schlüssel bleiben fest" <| fun () ->
            let keyed = keyEntries (readFixture "ein-teil.xml" @ readFixture "fehlende-elemente.xml")
            let actual = keyed |> List.map (fun k -> k.Line, k.Number, k.Key)
            Expect.equal actual [
                "v1|DE89370400440532013000|2026-11-27|2026-11-28|123456|EUR|PMNT/RCDT/ESCT/NTRF+166|Muster & Söhne GmbH|DE02120300000000202051|Gehalt November, Prämie inkl. Zuschlag 50%",
                1,
                "ING:035f214e02353cf021f6c488dfd9"
                "v1|DE89370400440532013000|2026-11-29|2026-11-29|-350|EUR|///NMSC+005|Kiosk Übermut||Kartenzahlung Zeitung",
                1,
                "ING:c24f336616004ef70568a4f851cf"
                "v1|DE89370400440532013000|2026-11-29|2026-11-29|-350|EUR|///NMSC+005|Kiosk Übermut||Kartenzahlung Zeitung",
                2,
                "ING:627602b6f9fde94c00108229a75c"
                // Trenner im Namen maskiert, doppelter Leerraum im Verwendungszweck zusammengezogen.
                "v1|DE89370400440532013000|2026-11-28|2026-11-28|-4711|EUR|PMNT/ICDT/ESDD/NDDT+105|Bäckerei Größe \\| Café|DE02100100100006820101|Brötchen <2x> & Kaffee \"groß\"",
                1,
                "ING:04983a1adc4f5e53637cc323a876"
                // Ohne Valuta und ohne Details: leere Felder an ihrem Platz.
                "v1|DE89370400440532013000|2026-11-30||-2000|EUR|///|||",
                1,
                "ING:da1ce15b9fac94c86bfd45ffbba6"
            ] "feste Werte"

        // Feste Zeile wie im Regressionstest oben: Nicht das Literal anpassen, sondern eine neue Version
        // (`v2`) mit eigenem ADR einführen.
        testCase "Maskiert den Trenner in Texten, damit Feldgrenzen eindeutig bleiben" <| fun () ->
            let line = canonicalLine { sampleEntry with CounterpartyName = "A|B\\C" }
            Expect.equal line "v1|DE89370400440532013000|2026-11-29|2026-11-29|-350|EUR|///NMSC+005|A\\|B\\\\C||Kartenzahlung Zeitung" "maskiert"

        testCase "Zwei inhaltsgleiche Buchungen bekommen Nummer 1 und 2 und verschiedene Schlüssel" <| fun () ->
            let keyed = keyEntries (readFixture "zwei-gleiche-buchungen.xml")
            Expect.equal (keyed |> List.map (fun k -> k.Number)) [ 1; 2 ] "Nummern"
            Expect.notEqual keyed.[0].Key keyed.[1].Key "verschiedene Schlüssel"

        testCase "Eine später gekommene dritte gleiche Buchung bekommt Nummer 3, die ersten behalten ihre Schlüssel" <| fun () ->
            let first = readFixture "zwei-gleiche-buchungen.xml"
            let earlier = keyEntries first
            let later = keyEntries (first @ [ first.[0] ])
            Expect.equal (later |> List.take 2 |> List.map (fun k -> k.Key)) (earlier |> List.map (fun k -> k.Key)) "erste zwei gleich"
            Expect.equal later.[2].Number 3 "Nummer 3"
            Expect.equal (later |> List.map (fun k -> k.Key) |> List.distinct |> List.length) 3 "drei Schlüssel"

        testCase "Dieselben Zeilen in anderer Reihenfolge ergeben dieselbe Menge Schlüssel" <| fun () ->
            let entries = readFixture "ein-teil.xml"
            Expect.equal (keysOf (List.rev entries) |> Set.ofList) (keysOf entries |> Set.ofList) "gleiche Menge"

        testCase "Zwei Konten mit sonst gleicher Buchung bekommen verschiedene Schlüssel" <| fun () ->
            let other = { sampleEntry with AccountIban = "DE02120300000000202051" }
            let keyed = keyEntries [ sampleEntry; other ]
            Expect.equal (keyed |> List.map (fun k -> k.Number)) [ 1; 1 ] "je Konto eigene Zählung"
            Expect.notEqual keyed.[0].Key keyed.[1].Key "IBAN in der Zeile"

        testCase "Jeder Schlüssel hat 32 Zeichen, beginnt mit ING: und der Rest ist kleines Hex" <| fun () ->
            for key in keysOf (readFixture "ein-teil.xml") do
                Expect.equal key.Length 32 "Länge"
                Expect.stringStarts key "ING:" "Präfix"
                Expect.all (key.Substring 4) (fun c -> Char.IsDigit c || (c >= 'a' && c <= 'f')) "Hex klein"

        // ADR 0102 Punkt 4 und AC 6 der Task sagen „ab :r10 kürzt es“. Gerechnet passt `:r10` mit 4 Zeichen
        // noch in 36 (32 + 4); `replacementImportId` kürzt einen ING-Schlüssel erst ab `:r100`. Der Test hält
        // das tatsächliche Verhalten fest.
        testCase "Der Ersatz eines ING-Schlüssels hängt :r1 bis :r99 ungekürzt an und kürzt ab :r100" <| fun () ->
            let key = keysOf (readFixture "ein-teil.xml") |> List.head
            let replacement = Ledger.CommandHandlers.replacementImportId
            Expect.equal (replacement (Some key)) (Some(key + ":r1")) ":r1 ungekürzt"
            Expect.equal (replacement (Some(key + ":r8"))) (Some(key + ":r9")) ":r9 ungekürzt"
            Expect.equal (replacement (Some(key + ":r9"))) (Some(key + ":r10")) ":r10 passt noch ungekürzt"
            Expect.equal (replacement (Some(key + ":r98"))) (Some(key + ":r99")) ":r99 ungekürzt"
            Expect.equal (replacement (Some(key + ":r99"))) (Some(key.Substring(0, 31) + ":r100")) ":r100 kürzt den Stamm"

        testCase "Normalisierung: NFD-Umlaute, mehrfacher und äußerer Leerraum ergeben denselben Schlüssel wie NFC einfach" <| fun () ->
            let plain = { sampleEntry with CounterpartyName = "Bäckerei Größe"; RemittanceInfo = "Brötchen für Café" }
            let messy = {
                plain with
                    CounterpartyName = toNfd "  Bäckerei \t Größe\n"
                    RemittanceInfo = toNfd "Brötchen  für   Café " }
            Expect.equal (keysOf [ messy ]) (keysOf [ plain ]) "gleicher Schlüssel"

        // Die Kompositionstabelle ist Teil von `v1` (ADR 0105): 161 Paare, je diakritischem Zeichen eine
        // Stichprobe. Die erwarteten Zeichen sind aus der Unicode-Komposition (NFC) gerechnet, nicht aus der
        // Tabelle übernommen. Nicht anpassen, sondern `v2` mit eigenem ADR einführen.
        testCase "Die Kompositionstabelle v1 hat 161 Paare und setzt je diakritischem Zeichen richtig zusammen" <| fun () ->
            Expect.equal compositions.Count 161 "Größe der Tabelle"
            let samples = [
                "è", "è"
                "Ź", "Ź"
                "ŵ", "ŵ"
                "ũ", "ũ"
                "Ō", "Ō"
                "ğ", "ğ"
                "İ", "İ"
                "Ÿ", "Ÿ"
                "ů", "ů"
                "Ő", "Ő"
                "ď", "ď"
                "Ķ", "Ķ"
                "į", "į"
            ]
            for decomposed, composed in samples do
                Expect.equal (normalizeText decomposed) composed (sprintf "U+%04X" (int decomposed.[1]))

        // Invariante (Punkt 18 der Test-Doktrin): Normalisierung ändert den Schlüssel nicht.
        testProperty "Zerlegte Umlaute und beliebiger Leerraum zwischen Wörtern ändern den Schlüssel nicht" <|
            fun (picks: NonEmptyArray<PositiveInt * PositiveInt>) ->
                let words = [| "Bäckerei"; "Größe"; "Müller"; "Straße"; "Café"; "Ärger"; "Übel"; "Öl"; "50%"; "a|b" |]
                let gaps = [| " "; "  "; "\t"; " \n "; " "; "\r\n" |]
                let chosen = picks.Get |> Array.map (fun (w, g) -> words.[w.Get % words.Length], gaps.[g.Get % gaps.Length])
                let plain = chosen |> Array.map fst |> String.concat " "
                let messy = gaps.[0] + (chosen |> Array.map (fun (w, g) -> toNfd w + g) |> String.concat "")
                keysOf [ { sampleEntry with RemittanceInfo = messy } ] = keysOf [ { sampleEntry with RemittanceInfo = plain } ]
    ]
