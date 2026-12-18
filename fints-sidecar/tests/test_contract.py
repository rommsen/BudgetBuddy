"""Anfragen prüfen auf der reinen Ebene (`contract.parse_*`), ohne Server und ohne Bank."""

import datetime
import unittest
from decimal import Decimal

import contract
from contract import AccountsRequest, Balance, HoldingsRequest, Invalid, StatementsRequest, StatementsResult
from tests.helpers import TEST_DEPOT, TEST_IBAN, TEST_PIN, TEST_USER, accounts_body, holdings_body, statements_body

parse_accounts = contract.parse_accounts_request
parse_statements = contract.parse_statements_request
parse_holdings = contract.parse_holdings_request


def without(body: dict, key: str) -> dict:
    return {k: v for k, v in body.items() if k != key}


class ProblemCodeTests(unittest.TestCase):
    CASES = [
        (parse_accounts, {"userId": TEST_USER}, ("pin-missing",)),
        (parse_accounts, accounts_body(pin="1234"), ("pin-too-short",)),
        (parse_accounts, accounts_body(pin="x" * 65), ("pin-too-long",)),
        (parse_accounts, accounts_body(pin=12345), ("pin-invalid",)),
        (parse_accounts, {"pin": TEST_PIN}, ("user-missing",)),
        (parse_accounts, accounts_body(userId=" " + TEST_USER), ("user-invalid",)),
        (parse_accounts, accounts_body(userId="u" * 65), ("user-invalid",)),
        (parse_accounts, accounts_body(userId=4711), ("user-invalid",)),
        (parse_accounts, accounts_body(url="https://boese.example/fints"), ("unknown-field",)),
        (parse_accounts, [1, 2], ("body-not-object",)),
        (parse_statements, without(statements_body(), "iban"), ("iban-missing",)),
        (parse_statements, statements_body(iban="kein-iban"), ("iban-invalid",)),
        (parse_statements, statements_body(**{"from": "2026-12-01", "to": "2026-11-30"}), ("from-after-to",)),
        (parse_statements, statements_body(**{"from": "2026-02-30"}), ("from-invalid",)),
        (parse_statements, without(statements_body(), "from"), ("from-missing",)),
        (parse_statements, statements_body(to=None), ("to-missing",)),
        (parse_statements, statements_body(to="30.11.2026"), ("to-invalid",)),
        (parse_statements, statements_body(pin="1234", iban=""), ("pin-too-short", "iban-missing")),
        (parse_statements, "kein Objekt", ("body-not-object",)),
        (parse_holdings, without(holdings_body(), "depotNumber"), ("depot-missing",)),
        (parse_holdings, holdings_body(depotNumber=""), ("depot-missing",)),
        (parse_holdings, holdings_body(depotNumber=9900012345), ("depot-invalid",)),
        (parse_holdings, holdings_body(depotNumber="99 000"), ("depot-invalid",)),
        (parse_holdings, holdings_body(depotNumber="9" * 31), ("depot-invalid",)),
        (parse_holdings, holdings_body(iban=TEST_IBAN), ("unknown-field",)),
        (parse_holdings, holdings_body(blz="12345678"), ("unknown-field",)),
        (parse_holdings, holdings_body(pin="1234", depotNumber=None), ("pin-too-short", "depot-missing")),
        (parse_holdings, None, ("body-not-object",)),
    ]

    def test_each_invalid_request_names_its_problems_in_order(self):
        for parse, body, problems in self.CASES:
            with self.subTest(parse=parse.__name__, problems=problems):
                self.assertEqual(parse(body), Invalid(problems))


class PinLengthTests(unittest.TestCase):
    def test_pin_with_5_and_64_characters_is_valid(self):
        for pin in ("x" * 5, "x" * 64):
            with self.subTest(length=len(pin)):
                self.assertEqual(parse_accounts(accounts_body(pin=pin)), AccountsRequest(TEST_USER, pin))

    def test_pin_with_4_and_65_characters_is_invalid(self):
        for pin, problem in (("x" * 4, "pin-too-short"), ("x" * 65, "pin-too-long")):
            with self.subTest(length=len(pin)):
                self.assertEqual(parse_accounts(accounts_body(pin=pin)), Invalid((problem,)))


class ValidRequestTests(unittest.TestCase):
    def test_statements_request_carries_parsed_dates(self):
        self.assertEqual(
            parse_statements(statements_body()),
            StatementsRequest(TEST_USER, TEST_PIN, TEST_IBAN, datetime.date(2026, 9, 1), datetime.date(2026, 11, 30)),
        )


    def test_holdings_request_carries_the_depot_number(self):
        self.assertEqual(parse_holdings(holdings_body()), HoldingsRequest(TEST_USER, TEST_PIN, TEST_DEPOT))
        self.assertEqual(parse_holdings(holdings_body(depotNumber="9" * 30)),
                         HoldingsRequest(TEST_USER, TEST_PIN, "9" * 30))


class StatementsResponseTests(unittest.TestCase):
    """Der Saldo ist ein optionales Feld: ohne Saldo fehlt es, mit Saldo steht der Betrag als Text ohne Exponent."""

    def test_without_balance_there_is_no_balance_field(self):
        response = contract.statements_response(StatementsResult(dialog=(), order=(), account_found=True))
        self.assertNotIn("balance", response)

    def test_balance_amount_is_plain_text_with_sign_currency_and_day(self):
        cases = ((Decimal("-87.65"), "-87.65"), (Decimal("1E+3"), "1000"), (Decimal("0.5"), "0.5"))
        for amount, text in cases:
            with self.subTest(text):
                result = StatementsResult(dialog=(), order=(), account_found=True,
                                          balance=Balance(amount, "EUR", datetime.date(2026, 11, 30)))
                self.assertEqual(contract.statements_response(result)["balance"],
                                 {"amount": text, "currency": "EUR", "date": "2026-11-30"})


if __name__ == "__main__":
    unittest.main()
