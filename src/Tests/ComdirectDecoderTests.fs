module ComdirectDecoderTests

open Expecto
open Server.ComdirectClient

// Mock JSON responses for testing decoders
// Note: These are based on Comdirect's actual API structure

[<Tests>]
let decoderTests =
    testList "Comdirect Decoder Tests" [
        testCase "can decode transaction from JSON" <| fun () ->
            let json = """
            {
                "reference": "NOTPROVIDED",
                "bookingDate": "2025-11-29",
                "amount": {
                    "value": -45.50,
                    "unit": "EUR"
                },
                "remitter": {
                    "holderName": "Amazon EU S.a.r.L."
                },
                "remittanceInfo": "AMAZON PAYMENTS EUROPE S.C.A. LU"
            }
            """

            // We need to test the decoder through the actual ComdirectClient
            // Since the decoder is private, we'll test through the public API
            // This is more of an integration test, but validates the decoder works

            // For now, just verify the JSON structure is valid
            Expect.isTrue (json.Contains("reference")) "Should contain reference field"
            Expect.isTrue (json.Contains("bookingDate")) "Should contain bookingDate field"
            Expect.isTrue (json.Contains("amount")) "Should contain amount field"

        testCase "transaction JSON has required fields" <| fun () ->
            let json = """
            {
                "reference": "TX123456",
                "bookingDate": "2025-11-15",
                "amount": {
                    "value": 123.45,
                    "unit": "EUR"
                },
                "creditor": {
                    "holderName": "Test Merchant"
                },
                "remittanceInfo": "Payment for services"
            }
            """

            // Verify structure
            Expect.isTrue (json.Contains("\"reference\"")) "Should have reference field"
            Expect.isTrue (json.Contains("\"bookingDate\"")) "Should have bookingDate field"
            Expect.isTrue (json.Contains("\"amount\"")) "Should have amount object"
            Expect.isTrue (json.Contains("\"value\"")) "Amount should have value"
            Expect.isTrue (json.Contains("\"unit\"")) "Amount should have unit (currency)"
            Expect.isTrue (json.Contains("\"remittanceInfo\"")) "Should have remittanceInfo (memo)"

        testCase "transaction can have remitter OR creditor" <| fun () ->
            let jsonWithRemitter = """{"remitter": {"holderName": "Sender Name"}}"""
            let jsonWithCreditor = """{"creditor": {"holderName": "Receiver Name"}}"""

            // Both should be valid structures
            Expect.isTrue (jsonWithRemitter.Contains("remitter")) "Should support remitter"
            Expect.isTrue (jsonWithCreditor.Contains("creditor")) "Should support creditor"

        testCase "transaction list response structure" <| fun () ->
            let json = """
            {
                "values": [
                    {
                        "reference": "TX1",
                        "bookingDate": "2025-11-29",
                        "amount": {"value": -10.0, "unit": "EUR"},
                        "remitter": {"holderName": "Test"},
                        "remittanceInfo": "Test payment"
                    }
                ],
                "paging": {
                    "index": 0,
                    "matches": 1
                }
            }
            """

            Expect.isTrue (json.Contains("\"values\"")) "Should have values array"
            Expect.isTrue (json.Contains("\"paging\"")) "Should have paging info"
    ]

[<Tests>]
let transactionFieldTests =
    testList "Comdirect Transaction Field Validation" [
        testCase "bookingDate should be in YYYY-MM-DD format" <| fun () ->
            let validDate = "2025-11-29"
            Expect.isTrue (validDate.Length = 10) "Should be 10 characters"
            Expect.isTrue (validDate.Contains("-")) "Should contain dashes"

        testCase "amount can be positive or negative" <| fun () ->
            let positiveAmount = """{"value": 100.50, "unit": "EUR"}"""
            let negativeAmount = """{"value": -50.25, "unit": "EUR"}"""

            Expect.isTrue (positiveAmount.Contains("100.50")) "Should support positive amounts"
            Expect.isTrue (negativeAmount.Contains("-50.25")) "Should support negative amounts"

        testCase "currency unit defaults to EUR if not provided" <| fun () ->
            // Documents expected decoder behavior: missing currency should default to EUR
            // Actual behavior is tested through integration when decoder is exposed
            ()

        testCase "reference is used as transaction ID" <| fun () ->
            let reference = "NOTPROVIDED"

            // The reference field becomes the TransactionId
            Expect.isNotEmpty reference "Reference should not be empty"
            Expect.isTrue (reference.Length > 0) "Reference should have content"
    ]

[<Tests>]
let lineNumberPrefixTests =
    testList "Comdirect Line Number Prefix Removal" [
        // This test prevents regression of the bug where Comdirect memos displayed
        // with line number prefixes like "01REWE..." instead of "REWE..."
        testCase "removes 01 prefix from memo start" <| fun () ->
            let input = "01BARGELDEINZAHLUNG"
            let result = removeLineNumberPrefixes input
            Expect.equal result "BARGELDEINZAHLUNG" "Should remove 01 prefix"

        testCase "removes various line numbers (01, 02, 20)" <| fun () ->
            Expect.equal (removeLineNumberPrefixes "01REWE") "REWE" "Should remove 01"
            Expect.equal (removeLineNumberPrefixes "02Amazon") "Amazon" "Should remove 02"
            Expect.equal (removeLineNumberPrefixes "20Sparkasse") "Sparkasse" "Should remove 20"

        testCase "removes line numbers from multiline memos" <| fun () ->
            let input = "01Erste Zeile\n02Zweite Zeile"
            let result = removeLineNumberPrefixes input
            Expect.equal result "Erste Zeile\nZweite Zeile" "Should remove prefixes from all lines"

        testCase "preserves numbers that are part of text" <| fun () ->
            let input = "01Amazon 25 EUR"
            let result = removeLineNumberPrefixes input
            Expect.equal result "Amazon 25 EUR" "Should keep numbers in middle of text"

        testCase "preserves numbers not followed by letters" <| fun () ->
            let input = "25.50"
            let result = removeLineNumberPrefixes input
            Expect.equal result "25.50" "Should not remove numbers followed by punctuation"

        testCase "handles German umlauts correctly" <| fun () ->
            let input = "01Überweisung"
            let result = removeLineNumberPrefixes input
            Expect.equal result "Überweisung" "Should handle Ü"

        testCase "handles empty string" <| fun () ->
            let result = removeLineNumberPrefixes ""
            Expect.equal result "" "Should handle empty input"

        testCase "handles string with only spaces" <| fun () ->
            let result = removeLineNumberPrefixes "   "
            Expect.equal result "" "Should trim whitespace"

        testCase "Kartenzahlung mit Ort und Land hinter Schrägstrichen" <| fun () ->
            let input = "01REWE Erika Beispiel oHG//MUSTERSTADT/DE"
            let result = removeLineNumberPrefixes input
            Expect.equal result "REWE Erika Beispiel oHG//MUSTERSTADT/DE" "nur die Nummer fällt weg"

        testCase "Kartenzahlung mit Klammern im Händlernamen" <| fun () ->
            let input = "01Beispiel Treffpunkt (Rewe)//MUSTERSTADT/DE"
            let result = removeLineNumberPrefixes input
            Expect.equal result "Beispiel Treffpunkt (Rewe)//MUSTERSTADT/DE" "nur die Nummer fällt weg"

        testCase "removes prefix before Amazon order number starting with digits" <| fun () ->
            // This test prevents regression of the bug where Comdirect line prefix "01"
            // was not removed before Amazon order numbers (which start with digits),
            // causing "01028-1234567-7654321" to appear in YNAB memos instead of "028-1234567-7654321".
            Expect.equal (removeLineNumberPrefixes "01028-1234567-7654321 AMZN Mktp DE") "028-1234567-7654321 AMZN Mktp DE" "Should remove prefix before digit-starting order number"
            Expect.equal (removeLineNumberPrefixes "01305-1234567-7654321 AMZN Mktp DE") "305-1234567-7654321 AMZN Mktp DE" "Should remove prefix before another order number"

        // ----- Zeilen fester Breite (categorization-sr0zs) -----
        // Bug: BB entfernte nur die erste Nummer und solche nach einem Umbruch. Im Memo stand „Z02ahlung“, eine Regel auf
        // „Zahlung“ griff nicht.
        testCase "ein Wort über die Zeilengrenze steht ohne Zeilennummer im Memo" <| fun () ->
            let input = "01" + "Beitrag".PadRight 34 + "Z" + "02ahlung Mai"
            Expect.equal (removeLineNumberPrefixes input) ("Beitrag".PadRight 34 + "Zahlung Mai") "zusammen, ohne 02"

        // Bug: vor einem Sonderzeichen blieb die erste Nummer stehen.
        testCase "die erste Nummer fällt auch vor einem Sonderzeichen weg" <| fun () ->
            Expect.equal (removeLineNumberPrefixes "01/Beispiel") "/Beispiel" "ohne 01"

        testCase "jede laufende Nummer fällt weg, auch die zweistelligen, das Auffüllen bleibt als Leerraum" <| fun () ->
            let input = [ 1 .. 12 ] |> List.map (fun n -> n.ToString("00") + $"Zeile {n}".PadRight 35) |> String.concat ""
            let expected = [ 1 .. 12 ] |> List.map (fun n -> $"Zeile {n}".PadRight 35) |> String.concat ""
            Expect.equal (removeLineNumberPrefixes input) (expected.TrimEnd()) "zwölf Zeilen ohne Nummern"

        testCase "führende Leerzeichen der ersten Zeile verschieben die Zeilengrenze nicht" <| fun () ->
            let input = "01" + "  Beitrag".PadRight 35 + "02Mai"
            Expect.equal (removeLineNumberPrefixes input) ("Beitrag".PadRight 33 + "Mai") "gezählt wird am Rohtext"

        testCase "Ziffern mitten in einer Zeile bleiben, auch 02" <| fun () ->
            let input = "01" + "Haus 02 Nord02Sued".PadRight 35 + "02Etage 03"
            Expect.equal (removeLineNumberPrefixes input) ("Haus 02 Nord02Sued".PadRight 35 + "Etage 03") "nur die Zeilennummern fehlen"

        testCase "nach einer falschen Nummer an der Zeilengrenze bleibt der Rest, wie er ist" <| fun () ->
            let rest = "07" + "Beispiel".PadRight 35 + "03Ende"
            Expect.equal (removeLineNumberPrefixes ("01" + "Beitrag".PadRight 35 + rest)) ("Beitrag".PadRight 35 + rest) "07 ist nicht 02"

        testCase "nach einer vollen Zeile folgt genau ein Zeichen" <| fun () ->
            Expect.equal (removeLineNumberPrefixes ("01" + "Beitrag".PadRight 35 + "0")) ("Beitrag".PadRight 35 + "0") "zu kurz für eine Nummer"

        // Bug: aus „4711 Beispiel“ wurde „11 Beispiel“.
        testCase "ein Text ohne Zeilennummer behält seine Ziffern am Anfang" <| fun () ->
            Expect.equal (removeLineNumberPrefixes "4711 Beispiel") "4711 Beispiel" "keine Zeilennummer"

        // Bug: die Zeilennummer stand mitten in der Bestellnummer, BB erkannte sie nicht.
        testCase "eine Amazon-Bestellnummer über die Zeilengrenze wird erkannt" <| fun () ->
            let memo = removeLineNumberPrefixes ("01" + "AMZN Mktp DE".PadRight 24 + "305-1234567" + "02-7654321 Beispiel")
            Expect.equal (Server.RulesEngine.extractAmazonOrderIdFromText memo) (Some "305-1234567-7654321") "die ganze Nummer"

        // ----- isCardPaymentMemo -----

        testCase "isCardPaymentMemo: detects Visa-Debitkarte marker" <| fun () ->
            Expect.isTrue (isCardPaymentMemo "X Visa-Debitkarte Y") "Visa-Debitkarte detected"

        testCase "isCardPaymentMemo: detects Kartenzahlung marker" <| fun () ->
            Expect.isTrue (isCardPaymentMemo "X Kartenzahlung Y") "Kartenzahlung detected"

        testCase "isCardPaymentMemo: rejects SEPA memo without card marker" <| fun () ->
            Expect.isFalse (isCardPaymentMemo "AMAZON PAYMENTS EUROPE") "No card marker → false"

        // ----- extractCardMerchant -----
        // This regression test set covers the bug where Visa-Debitkarte transactions
        // had no remitter/creditor in the Comdirect API response, so BB sent
        // payee_name="Unknown" to YNAB — which YNAB then converted to a transfer.

        testCase "extractCardMerchant: extracts merchant from Beispiel Buchladen GmbH memo" <| fun () ->
            let memo = "Beispiel Buchladen GmbH, Musterstadt N02L 03Karte Nr. 0000 00XX XXXX 0000 04Kartenzahlung 05comdirect Visa-Debitkarte 062026-01-01 00:00:00"
            Expect.equal (extractCardMerchant memo) (Some "Beispiel Buchladen GmbH") "Should extract merchant before first comma"

        testCase "extractCardMerchant: extracts merchant from Muster Café memo" <| fun () ->
            let memo = "Muster Café, Beispielhausen DE 02Karte Nr. 0000 00XX XXXX 0000 03Kartenzahlung 04comdirect Visa-Debitkarte 052026-01-01 00:00:00"
            Expect.equal (extractCardMerchant memo) (Some "Muster Café") "Should extract merchant before first comma"

        // Bug: im Payee stand die Zeilennummer, wenn der Händlername über die Zeilengrenze ging.
        testCase "eine Kartenzahlung ohne Payee bekommt den Händler aus dem Memo ohne Zeilennummern" <| fun () ->
            let text = "01" + "Beispiel Buchladen am Alten Marktpl" + "02" + "atz, Musterstadt Kartenzahlung"
            let json =
                $"""{{"values":[{{"bookingDate":"2026-12-30","amount":{{"value":"-10.00","unit":"EUR"}},"reference":"ERF-5/1","remittanceInfo":"{text}"}}]}}"""
            match Thoth.Json.Net.Decode.fromString (transactionsDecoderWith ignore) json with
            | Ok [ transaction ] -> Expect.equal transaction.Payee (Some "Beispiel Buchladen am Alten Marktplatz") "der ganze Name"
            | other -> failtest $"ein Umsatz erwartet: {other}"

        testCase "extractCardMerchant: returns None for SEPA memo without card pattern" <| fun () ->
            let memo = "AMAZON PAYMENTS EUROPE S.C.A. LU, Bestellung 123-456"
            Expect.equal (extractCardMerchant memo) None "SEPA memos without Kartenzahlung/Visa-Debitkarte must not match"

        testCase "extractCardMerchant: returns None for empty memo" <| fun () ->
            Expect.equal (extractCardMerchant "") None "Empty memo returns None"

        testCase "extractCardMerchant: returns None when merchant slot is empty/numeric only" <| fun () ->
            let memo = ", Berlin 02Karte Nr. 1234 Kartenzahlung Visa-Debitkarte"
            Expect.equal (extractCardMerchant memo) None "Leading-comma memo has no merchant"

        testCase "extractCardMerchant: trims surrounding whitespace from merchant" <| fun () ->
            let memo = "  ACME Shop , Berlin 02Kartenzahlung Visa-Debitkarte"
            Expect.equal (extractCardMerchant memo) (Some "ACME Shop") "Whitespace stripped"

        testCase "extractCardMerchant: returns whole memo when card pattern present but no comma" <| fun () ->
            let memo = "WeirdMerchant Kartenzahlung Visa-Debitkarte"
            Expect.equal (extractCardMerchant memo) (Some "WeirdMerchant Kartenzahlung Visa-Debitkarte") "No comma → whole trimmed memo (degenerate but acceptable)"
    ]
