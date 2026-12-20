module Tests.ManualTransactionTests

// Die Bausteine einer manuell erfassten Buchung (Neue Buchung, Bobs Barbuchung), vorher Teil von
// QuickAddTests.fs; die Seite Quick Add ist mit ledger-ea70s entfallen, diese Bausteine bleiben:
// - Shared.Domain.manualTransactionMilliunits (Vorzeichen und Milliunits)
// - Server.Validation.validateManualTransaction (Prüfung an der API-Grenze, auch für Neue Buchung)
// - Types.parseAmountInput / formatAmountForInput (Betragsfelder im Client)

open System
open Expecto
open Shared.Domain
open Server.Validation
open Types

let private validRequest = {
    Amount = 4.50m
    IsOutflow = true
    PayeeName = "Bäcker"
    CategoryId = None
    Date = DateTime.Today
    Memo = None
}

let private berlinDayAtHalfPastMidnight =
    Ledger.Bot.Domain.berlinDayOf
        (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")
        (DateTime(2026, 11, 1, 23, 30, 0, DateTimeKind.Utc))

let milliunitTests =
    testList "manualTransactionMilliunits" [
        test "outflow becomes negative milliunits" {
            let result = manualTransactionMilliunits { validRequest with Amount = 4.50m; IsOutflow = true }
            Expect.equal result -4500 "4,50 € outflow should be -4500 milliunits"
        }

        test "inflow becomes positive milliunits" {
            let result = manualTransactionMilliunits { validRequest with Amount = 4.50m; IsOutflow = false }
            Expect.equal result 4500 "4,50 € inflow should be +4500 milliunits"
        }

        test "smallest cash amount converts exactly" {
            let result = manualTransactionMilliunits { validRequest with Amount = 0.01m }
            Expect.equal result -10 "1 cent outflow should be -10 milliunits"
        }

        test "large amount converts exactly" {
            let result = manualTransactionMilliunits { validRequest with Amount = 1234.56m }
            Expect.equal result -1234560 "1234,56 € outflow should be -1234560 milliunits"
        }
    ]

let validationTests =
    let today = validRequest.Date
    testList "validateManualTransaction" [
        test "accepts a valid request" {
            let result = validateManualTransaction today validRequest
            Expect.isOk result "Valid request should pass validation"
        }

        test "rejects zero amount" {
            let result = validateManualTransaction today { validRequest with Amount = 0m }
            Expect.isError result "Zero amount must be rejected"
        }

        test "rejects negative amount" {
            // The sign comes from IsOutflow; raw negative input indicates a client bug
            let result = validateManualTransaction today { validRequest with Amount = -5m }
            Expect.isError result "Negative amount must be rejected"
        }

        test "rejects unreasonably large amount" {
            let result = validateManualTransaction today { validRequest with Amount = 2_000_000m }
            Expect.isError result "Amounts above 1 million must be rejected"
        }

        test "accepts empty payee" {
            // Payee is optional — YNAB allows payee-less transactions
            let result = validateManualTransaction today { validRequest with PayeeName = "" }
            Expect.isOk result "Empty payee must be accepted"
        }

        test "accepts whitespace payee" {
            let result = validateManualTransaction today { validRequest with PayeeName = "   " }
            Expect.isOk result "Whitespace payee must be accepted (treated as no payee)"
        }

        test "rejects overlong payee" {
            let result = validateManualTransaction today { validRequest with PayeeName = String('x', 201) }
            Expect.isError result "Payee > 200 chars must be rejected"
        }

        test "rejects future date" {
            // YNAB rejects future-dated transactions; we catch this at the API boundary
            let result = validateManualTransaction today { validRequest with Date = today.AddDays(1.0) }
            Expect.isError result "Future date must be rejected"
        }

        test "accepts today" {
            let result = validateManualTransaction today { validRequest with Date = today }
            Expect.isOk result "Today must be accepted"
        }

        test "rejects date older than five years" {
            let result = validateManualTransaction today { validRequest with Date = today.AddYears(-6) }
            Expect.isError result "Very old dates must be rejected"
        }

        test "rejects memo longer than 500 characters" {
            let result = validateManualTransaction today { validRequest with Memo = Some (String('x', 501)) }
            Expect.isError result "Memo > 500 chars must be rejected"
        }

        test "accepts memo of exactly 500 characters" {
            let result = validateManualTransaction today { validRequest with Memo = Some (String('x', 500)) }
            Expect.isOk result "Memo of 500 chars must be accepted"
        }

        // Bestandsreview ledger 2026-12-05, Gruppe G3 (ledger-nt03p): „Neue Buchung“ zeigte englische Sätze des
        // Servers („Amount is unreasonably large“, „Date cannot be in the future“) und nahm über einen direkten
        // Aufruf von `/api` Beträge mit mehr als zwei Nachkommastellen an (im Kassenbuch stünde 12,3455).
        // Dieselben Fälle wie `validateAmountChange` (Doktrin Punkt 4).
        test "Betrag 0 und ein negativer Betrag werden mit dem deutschen Satz abgelehnt" {
            Expect.equal (validateManualTransaction today { validRequest with Amount = 0m }) (Error [ AmountNotPositiveText ]) "0"
            Expect.equal (validateManualTransaction today { validRequest with Amount = -5m }) (Error [ AmountNotPositiveText ]) "negativ"
        }

        test "ein negativer Betrag mit drei Nachkommastellen bekommt nur den Satz „größer als 0“" {
            // Ein Grund genügt: die Nachkommastellen prüft erst ein Betrag größer als 0 (ledger-nt03p).
            Expect.equal (validateManualTransaction today { validRequest with Amount = -5.001m }) (Error [ AmountNotPositiveText ]) "-5,001"
        }

        test "1.000.000,00 ist gültig, 1.000.000,01 wird als zu groß abgelehnt" {
            Expect.isOk (validateManualTransaction today { validRequest with Amount = 1_000_000.00m }) "Obergrenze geht"
            Expect.equal
                (validateManualTransaction today { validRequest with Amount = 1_000_000.01m })
                (Error [ AmountTooLargeText ])
                "ein Cent darüber"
        }

        test "12,34 ist gültig, 12,345 und 0,001 werden wegen der Nachkommastellen abgelehnt" {
            Expect.isOk (validateManualTransaction today { validRequest with Amount = 12.34m }) "zwei Stellen"
            Expect.equal (validateManualTransaction today { validRequest with Amount = 12.345m }) (Error [ AmountTooManyDecimalsText ]) "drei Stellen"
            Expect.equal (validateManualTransaction today { validRequest with Amount = 0.001m }) (Error [ AmountTooManyDecimalsText ]) "0,001"
        }

        test "zu viele Nachkommastellen werden mit einem Datumsfehler gesammelt" {
            let result = validateManualTransaction today { validRequest with Amount = 12.345m; Date = today.AddDays 1.0 }
            Expect.equal result (Error [ AmountTooManyDecimalsText; DateInFutureText ]) "beide Fehler in Reihenfolge"
        }

        test "collects multiple errors" {
            let result = validateManualTransaction today { validRequest with Amount = 0m; Memo = Some (String('x', 501)) }
            match result with
            | Error errors -> Expect.equal errors.Length 2 "Both amount and memo errors should be reported"
            | Ok _ -> failtest "Expected validation errors"
        }

        // Bug infrastructure-p747v: die Prüfung las `DateTime.Today`. Im UTC-Container war um
        // 00:30 Uhr Berliner Zeit noch der Vortag, eine Buchung von heute galt als Zukunft.
        test "kurz nach Mitternacht in Berlin gilt der Berliner Tag, auch wenn UTC noch im Vortag liegt" {
            let result =
                validateManualTransaction berlinDayAtHalfPastMidnight { validRequest with Date = DateTime(2026, 11, 2) }
            Expect.isOk result "Eine Buchung von heute ist keine Zukunft"
        }

        test "kurz nach Mitternacht in Berlin bleibt der Folgetag Zukunft" {
            let result =
                validateManualTransaction berlinDayAtHalfPastMidnight { validRequest with Date = DateTime(2026, 11, 3) }
            Expect.equal result (Error [ DateInFutureText ]) "Morgen bleibt abgelehnt"
        }

        test "die Grenze von fünf Jahren zählt ab dem Berliner Tag" {
            let boundary = DateTime(2021, 11, 2)
            Expect.isOk (validateManualTransaction berlinDayAtHalfPastMidnight { validRequest with Date = boundary }) "genau fünf Jahre"
            let result = validateManualTransaction berlinDayAtHalfPastMidnight { validRequest with Date = boundary.AddDays -1.0 }
            Expect.equal result (Error [ DateTooOldText ]) "ein Tag mehr"
        }
    ]

let parseAmountTests =
    testList "parseAmountInput" [
        test "parses German comma decimal" {
            Expect.equal (parseAmountInput "4,50") (Some 4.50m) "4,50 should parse"
        }

        test "parses dot decimal" {
            Expect.equal (parseAmountInput "4.50") (Some 4.50m) "4.50 should parse"
        }

        test "parses integer" {
            Expect.equal (parseAmountInput "12") (Some 12m) "12 should parse"
        }

        test "parses single decimal digit" {
            Expect.equal (parseAmountInput "7,5") (Some 7.50m) "7,5 should parse as 7.50"
        }

        test "tolerates surrounding whitespace" {
            Expect.equal (parseAmountInput " 7,50 ") (Some 7.50m) "Whitespace should be tolerated"
        }

        test "parses zero (rejected later by request builder)" {
            Expect.equal (parseAmountInput "0") (Some 0m) "0 parses; the request builder rejects it"
        }

        test "rejects empty input" {
            Expect.isNone (parseAmountInput "") "Empty input should not parse"
        }

        test "rejects non-numeric input" {
            Expect.isNone (parseAmountInput "abc") "Non-numeric input should not parse"
        }

        test "rejects more than two decimal places" {
            Expect.isNone (parseAmountInput "1,234") "Three decimals should not parse"
        }

        test "rejects negative input" {
            // Direction comes from the Ausgabe/Einnahme toggle, not from a sign
            Expect.isNone (parseAmountInput "-5") "Negative input should not parse"
        }

        test "rejects multiple separators" {
            Expect.isNone (parseAmountInput "1,2,3") "Multiple separators should not parse"
        }
    ]

let formatAmountTests =
    testList "formatAmountForInput" [
        test "formats two decimals with a comma" {
            Expect.equal (formatAmountForInput 4.50m) "4,50" "4.50 → 4,50"
        }
        test "pads whole amounts to two decimals" {
            Expect.equal (formatAmountForInput 12m) "12,00" "12 → 12,00"
        }
        test "keeps a leading zero for sub-euro amounts" {
            Expect.equal (formatAmountForInput 0.05m) "0,05" "0.05 → 0,05"
        }
        test "rundet einen genauen halben Cent kaufmännisch auf" {
            // Bug-Regression (Bestandsreviews budgeting Gruppe 3 und ledger Gruppe 3): `Math.Round`
            // ohne Modus rundete zur geraden Zahl, eine bestätigte Vorbelegung schickte 12,34 weiter.
            Expect.equal (formatAmountForInput 12.345m) "12,35" "12.345 → 12,35"
            Expect.equal (formatAmountForInput 0.005m) "0,01" "0.005 → 0,01"
        }
    ]

[<Tests>]
let tests =
    testList "Manuelle Buchung" [
        milliunitTests
        formatAmountTests
        validationTests
        parseAmountTests
    ]
