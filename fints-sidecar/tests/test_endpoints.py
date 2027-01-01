"""Endpunkte gegen eine Fake-Bank (Kriterien 1 bis 4 und 7)."""

import datetime
import threading
import time
import unittest
from decimal import Decimal

import app
from bank import BankDialogFailed, BankTimeout, BankUnreachable
from contract import AccountsResult, Balance, Feedback, HoldingsResult, StatementsResult
from tests.helpers import (
    DIALOG_OK, MT535_PART_1, MT535_PART_2, OTHER_DEPOT, REJECTED_9942, TEST_DEPOT, TEST_IBAN, TEST_PIN, TEST_TAN, TEST_USER,
    FakeBank, FakeFactory, RunningSidecar, accounts_body, b64decode, camt_document, holdings_body, load_contract,
    statements_body,
)


class AccountsTests(unittest.TestCase):
    def test_two_accounts_match_contract_file_field_by_field(self):
        factory = FakeFactory()
        with RunningSidecar(factory) as sidecar:
            status, body, _ = sidecar.post("/v1/accounts", accounts_body())
        self.assertEqual(status, 200)
        self.assertEqual(body, load_contract("accounts-ok.json"))
        self.assertEqual(factory.bank.calls, [("accounts", TEST_USER, TEST_PIN, None)])


class StatementsTests(unittest.TestCase):
    def test_documents_and_order_feedback_match_contract(self):
        factory = FakeFactory()
        with RunningSidecar(factory) as sidecar:
            status, body, _ = sidecar.post("/v1/statements", statements_body())
        self.assertEqual(status, 200)
        self.assertEqual(body, load_contract("statements-ok.json"))
        self.assertEqual(
            factory.bank.calls,
            [("statements", TEST_USER, TEST_PIN, TEST_IBAN, datetime.date(2026, 9, 1), datetime.date(2026, 11, 30))],
        )

    def test_balance_matches_contract_next_to_the_documents(self):
        result = StatementsResult(
            dialog=DIALOG_OK,
            order=(Feedback("0020", "Auftrag ausgeführt."),),
            account_found=True,
            documents=(camt_document(),),
            balance=Balance(amount=Decimal("-87.65"), currency="EUR", date=datetime.date(2026, 11, 30)),
        )
        fake = FakeBank(statements_result=result)
        with RunningSidecar(FakeFactory(fake)) as sidecar:
            status, body, _ = sidecar.post("/v1/statements", statements_body())
        self.assertEqual(status, 200)
        self.assertEqual(body, load_contract("statements-mit-saldo.json"))

    def test_3010_and_3997_next_to_data_are_200_with_unchanged_documents(self):
        document = camt_document()
        result = StatementsResult(
            dialog=DIALOG_OK,
            order=(
                Feedback("3010", "Umsätze nur für einen Teil des Zeitraums vorhanden."),
                Feedback("3997", "Der Auftrag wurde nur teilweise ausgeführt."),
            ),
            account_found=True,
            documents=(document,),
        )
        with RunningSidecar(FakeFactory(FakeBank(statements_result=result))) as sidecar:
            status, body, _ = sidecar.post("/v1/statements", statements_body())
        self.assertEqual(status, 200)
        self.assertEqual(body, load_contract("statements-3010-mit-daten.json"))
        self.assertEqual([item["code"] for item in body["order"]], ["3010", "3997"])
        self.assertEqual(b64decode(body["documents"][0]), document)


class HoldingsTests(unittest.TestCase):
    def test_two_raw_parts_match_contract_and_decode_unchanged(self):
        factory = FakeFactory()
        with RunningSidecar(factory) as sidecar:
            status, body, _ = sidecar.post("/v1/holdings", holdings_body())
        self.assertEqual(status, 200)
        self.assertEqual(body, load_contract("holdings-ok.json"))
        self.assertEqual([b64decode(part) for part in body["parts"]], [MT535_PART_1, MT535_PART_2])
        self.assertEqual(factory.bank.calls, [("holdings", TEST_USER, TEST_PIN, TEST_DEPOT, None)])

    def test_unknown_depot_matches_contract(self):
        fake = FakeBank(holdings_result=HoldingsResult(dialog=DIALOG_OK, order=(), depot_found=False))
        with RunningSidecar(FakeFactory(fake)) as sidecar:
            status, body, _ = sidecar.post("/v1/holdings", holdings_body(depotNumber=OTHER_DEPOT))
        self.assertEqual(status, 200)
        self.assertEqual(body, load_contract("holdings-depot-unbekannt.json"))
        self.assertEqual(fake.calls, [("holdings", TEST_USER, TEST_PIN, OTHER_DEPOT, None)])

    def test_an_answer_without_a_document_matches_contract(self):
        # Das Depot ist bekannt, die Bank schickt aber kein MT535. BB liest das als nicht geliefert, nie als leeres Depot.
        empty = HoldingsResult(dialog=DIALOG_OK, order=(Feedback("0020", "Auftrag ausgeführt."),), depot_found=True)
        with RunningSidecar(FakeFactory(FakeBank(holdings_result=empty))) as sidecar:
            status, body, _ = sidecar.post("/v1/holdings", holdings_body())
        self.assertEqual(status, 200)
        self.assertEqual(body, load_contract("holdings-ohne-dokument.json"))

    def test_rejected_hkwpd_matches_contract_as_rejection_not_unknown_depot(self):
        # `depotFound` ist `false` wie beim unbekannten Depot; die 9210 in `order` macht es zur Ablehnung.
        rejected = HoldingsResult(dialog=DIALOG_OK, order=(Feedback("9210", "Auftrag abgelehnt, erfundener Testtext."),))
        fake = FakeBank(holdings_result=rejected)
        with RunningSidecar(FakeFactory(fake)) as sidecar:
            status, body, _ = sidecar.post("/v1/holdings", holdings_body())
        self.assertEqual(status, 200)
        self.assertEqual(body, load_contract("holdings-abgelehnt.json"))
        self.assertEqual(fake.logins, 1)

    def test_login_rejection_matches_contract_with_one_login(self):
        fake = FakeBank(holdings_result=HoldingsResult(dialog=REJECTED_9942, order=()))
        with RunningSidecar(FakeFactory(fake)) as sidecar:
            status, body, _ = sidecar.post("/v1/holdings", holdings_body())
        self.assertEqual(status, 200)
        self.assertEqual(body, load_contract("holdings-login-rejected.json"))
        self.assertEqual(fake.logins, 1)

    def test_timeout_is_502_bank_timeout_matching_contract(self):
        fake = FakeBank(error=BankTimeout())
        with RunningSidecar(FakeFactory(fake)) as sidecar:
            status, body, _ = sidecar.post("/v1/holdings", holdings_body())
        self.assertEqual(status, 502)
        self.assertEqual(body, load_contract("holdings-timeout.json"))
        self.assertEqual(body, load_contract("error-502-timeout.json"))
        self.assertEqual(fake.logins, 1)


class LoginRejectedTests(unittest.TestCase):
    def test_accounts_9942_and_9800_in_dialog_level_without_data_and_one_login(self):
        fake = FakeBank(accounts_result=AccountsResult(dialog=REJECTED_9942, order=()))
        with RunningSidecar(FakeFactory(fake)) as sidecar:
            status, body, _ = sidecar.post("/v1/accounts", accounts_body())
        self.assertEqual(status, 200)
        self.assertEqual(body, load_contract("login-rejected-9942.json"))
        self.assertEqual(body["accounts"], [])
        self.assertEqual(fake.logins, 1)

    def test_statements_9942_and_9800_in_dialog_level_without_data_and_one_login(self):
        fake = FakeBank(statements_result=StatementsResult(dialog=REJECTED_9942, order=()))
        with RunningSidecar(FakeFactory(fake)) as sidecar:
            status, body, _ = sidecar.post("/v1/statements", statements_body())
        self.assertEqual(status, 200)
        self.assertEqual({item["code"] for item in body["dialog"]}, {"9942", "9800"})
        self.assertEqual(body["order"], [])
        self.assertEqual(body["documents"], [])
        self.assertFalse(body["accountFound"])
        self.assertEqual(fake.logins, 1)

    def test_other_9xxx_rejection_matches_contract(self):
        rejected = (Feedback("9800", "Dialog abgebrochen.", "init"),
                    Feedback("9070", "Anmeldung abgelehnt, erfundener Testtext.", "init"))
        fake = FakeBank(statements_result=StatementsResult(dialog=rejected, order=()))
        with RunningSidecar(FakeFactory(fake)) as sidecar:
            status, body, _ = sidecar.post("/v1/statements", statements_body())
        self.assertEqual(status, 200)
        self.assertEqual(body, load_contract("login-rejected-9xxx.json"))
        self.assertEqual(fake.logins, 1)


class BankFailureTests(unittest.TestCase):
    def test_unreachable_bank_is_502_with_fixed_sentence_on_both_endpoints(self):
        for path, body in (("/v1/accounts", accounts_body()), ("/v1/statements", statements_body()),
                           ("/v1/holdings", holdings_body())):
            with self.subTest(path=path):
                fake = FakeBank(error=BankUnreachable())
                with RunningSidecar(FakeFactory(fake)) as sidecar:
                    status, response, _ = sidecar.post(path, body)
                self.assertEqual(status, 502)
                self.assertEqual(response, load_contract("error-502.json"))
                self.assertEqual(fake.logins, 1)

    def test_bank_timeout_is_502_bank_timeout_on_both_endpoints(self):
        # Bug: eine Zeitüberschreitung kam als bank-unreachable zurück, obwohl die Anmeldung angekommen sein kann.
        for path, body in (("/v1/accounts", accounts_body()), ("/v1/statements", statements_body())):
            with self.subTest(path=path):
                fake = FakeBank(error=BankTimeout())
                with RunningSidecar(FakeFactory(fake)) as sidecar:
                    status, response, _ = sidecar.post(path, body)
                self.assertEqual(status, 502)
                self.assertEqual(response, load_contract("error-502-timeout.json"))
                self.assertEqual(fake.logins, 1)

    def test_aborted_dialog_is_502_with_codes_only(self):
        fake = FakeBank(error=BankDialogFailed(["0010", "3060"]))
        with RunningSidecar(FakeFactory(fake)) as sidecar:
            status, response, _ = sidecar.post("/v1/statements", statements_body())
        self.assertEqual(status, 502)
        self.assertEqual(response, load_contract("error-502-dialog.json"))

    def test_unexpected_error_is_500_without_exception_text(self):
        fake = FakeBank(error=RuntimeError("geheimer Ausnahmetext"))
        with RunningSidecar(FakeFactory(fake)) as sidecar:
            status, response, text = sidecar.post("/v1/accounts", accounts_body())
        self.assertEqual(status, 500)
        self.assertEqual(response, load_contract("error-500.json"))
        self.assertNotIn("geheim", text)


class InvalidRequestTests(unittest.TestCase):
    # Die Problem-Codes im Einzelnen prüft tests/test_contract.py; hier nur, dass eine ungültige Anfrage die Bank nie
    # erreicht.
    def test_invalid_requests_are_400_without_bank_contact(self):
        for path, body in (("/v1/accounts", accounts_body(pin="1234")), ("/v1/statements", statements_body(iban="")),
                           ("/v1/holdings", holdings_body(depotNumber=""))):
            with self.subTest(path=path):
                factory = FakeFactory()
                with RunningSidecar(factory) as sidecar:
                    status, response, _ = sidecar.post(path, body)
                self.assertEqual(status, 400)
                self.assertEqual(response["error"], "invalid-request")
                self.assertEqual(factory.calls, [])
                self.assertEqual(factory.bank.logins, 0)

    def test_short_pin_matches_contract_file(self):
        with RunningSidecar(FakeFactory()) as sidecar:
            status, response, _ = sidecar.post("/v1/accounts", accounts_body(pin="1234"))
        self.assertEqual(status, 400)
        self.assertEqual(response, load_contract("error-400.json"))

    def test_body_that_is_not_json_or_not_an_object_is_400(self):
        for raw, problem in ((b"{kaputt", "body-not-json"), (b"[1, 2]", "body-not-object")):
            with self.subTest(problem=problem):
                factory = FakeFactory()
                with RunningSidecar(factory) as sidecar:
                    status, response, _ = sidecar.post("/v1/accounts", raw=raw)
                self.assertEqual(status, 400)
                self.assertEqual(response["problems"], [problem])
                self.assertEqual(factory.calls, [])

    def test_body_over_the_limit_is_400_body_too_large(self):
        factory = FakeFactory()
        with RunningSidecar(factory) as sidecar:
            status, response, _ = sidecar.post_with_length("/v1/accounts", str(app.MAX_BODY_BYTES + 1))
        self.assertEqual(status, 400)
        self.assertEqual(response["problems"], ["body-too-large"])
        self.assertEqual(factory.calls, [])

    def test_invalid_content_length_is_400_body_length_invalid(self):
        # Bug: ein unlesbarer Content-Length-Kopf kam als body-not-json zurück, obwohl der Rumpf nie gelesen wurde.
        for length in ("zwölf", "-5"):
            with self.subTest(length=length):
                factory = FakeFactory()
                with RunningSidecar(factory) as sidecar:
                    status, response, _ = sidecar.post_with_length("/v1/accounts", length)
                self.assertEqual(status, 400)
                self.assertEqual(response["problems"], ["body-length-invalid"])
                self.assertEqual(factory.calls, [])

    def test_unknown_path_is_404(self):
        with RunningSidecar(FakeFactory()) as sidecar:
            status, response, _ = sidecar.post("/v1/transfer", accounts_body())
            get_status, get_response, _ = sidecar.get("/v1/accounts")
        self.assertEqual((status, response), (404, load_contract("error-404.json")))
        self.assertEqual((get_status, get_response), (404, load_contract("error-404.json")))


class BankTargetTests(unittest.TestCase):
    def test_url_or_blz_fields_in_the_request_are_rejected(self):
        extras = ({"url": "https://boese.example/fints"}, {"blz": "12345678"}, {"server": "https://x.example"})
        for path, make_body in (("/v1/statements", statements_body), ("/v1/holdings", holdings_body),
                                ("/v1/accounts", lambda **extra: accounts_body(bank="consors", **extra))):
            for extra in extras:
                with self.subTest(path=path, extra=list(extra)):
                    self._assert_rejected(path, make_body(**extra))

    def _assert_rejected(self, path, body):
        factory = FakeFactory()
        with RunningSidecar(factory) as sidecar:
            status, response, text = sidecar.post(path, body)
        self.assertEqual(status, 400)
        self.assertEqual(response["problems"], ["unknown-field"])
        self.assertNotIn("boese", text)
        self.assertEqual(factory.calls, [])

    def test_the_factory_gets_the_bank_of_the_request_and_statements_always_the_ing(self):
        factory = FakeFactory()
        with RunningSidecar(factory) as sidecar:
            sidecar.post("/v1/accounts", accounts_body())
            sidecar.post("/v1/holdings", holdings_body())
            sidecar.post("/v1/statements", statements_body())
            sidecar.post("/v1/accounts", accounts_body(bank="consors"))
            sidecar.post("/v1/holdings", holdings_body(bank="consors"))
        self.assertEqual([call["bank"] for call in factory.calls], ["ing", "ing", "ing", "consors", "consors"])
        self.assertEqual({call["product_id"] for call in factory.calls}, {"TESTPRODUKT0815XYZ"})

    def test_an_unknown_or_missing_bank_never_reaches_a_bank(self):
        for path, make_body in (("/v1/accounts", accounts_body), ("/v1/holdings", holdings_body)):
            for bank, problem in ((None, "bank-missing"), ("dkb", "bank-unknown")):
                with self.subTest(path=path, bank=bank):
                    factory = FakeFactory()
                    with RunningSidecar(factory) as sidecar:
                        status, response, _ = sidecar.post(path, make_body(bank=bank))
                    self.assertEqual((status, response["problems"]), (400, [problem]))
                    self.assertEqual(factory.calls, [])

    def test_the_tan_reaches_the_bank(self):
        factory = FakeFactory()
        with RunningSidecar(factory) as sidecar:
            sidecar.post("/v1/accounts", accounts_body(bank="consors", tan=TEST_TAN))
            sidecar.post("/v1/holdings", holdings_body(bank="consors", tan=TEST_TAN))
        self.assertEqual(factory.bank.calls, [("accounts", TEST_USER, TEST_PIN, TEST_TAN),
                                              ("holdings", TEST_USER, TEST_PIN, TEST_DEPOT, TEST_TAN)])


class ConcurrencyTests(unittest.TestCase):
    def test_long_statements_call_does_not_block_health(self):
        entered, release = threading.Event(), threading.Event()
        fake = FakeBank(entered=entered, release=release)
        with RunningSidecar(FakeFactory(fake)) as sidecar:
            results = {}
            worker = threading.Thread(
                target=lambda: results.update(statements=sidecar.post("/v1/statements", statements_body()))
            )
            worker.start()
            self.assertTrue(entered.wait(5))
            started = time.monotonic()
            status, body, _ = sidecar.get("/health")
            elapsed = time.monotonic() - started
            release.set()
            worker.join(10)
        self.assertEqual((status, body), (200, {"status": "ok"}))
        self.assertLess(elapsed, 2)
        self.assertEqual(results["statements"][0], 200)

    def test_bank_calls_run_one_after_another(self):
        first_entered, second_entered, release = threading.Event(), threading.Event(), threading.Event()
        entered = []

        class HoldingBank(FakeBank):
            """Der erste Aufruf hält die Bank fest, bis der Test ihn freigibt."""

            def accounts(self, user_id, pin, tan=None):
                entered.append(1)
                (first_entered if len(entered) == 1 else second_entered).set()
                release.wait(10)
                return super().accounts(user_id, pin, tan)

        fake = HoldingBank()
        with RunningSidecar(FakeFactory(fake)) as sidecar:
            threads = [threading.Thread(target=lambda: sidecar.post("/v1/accounts", accounts_body())) for _ in range(3)]
            for thread in threads:
                thread.start()
            self.assertTrue(first_entered.wait(5))
            # Solange der erste Aufruf läuft, darf kein zweiter in die Bank kommen.
            overlapped = second_entered.wait(0.5)
            release.set()
            for thread in threads:
                thread.join(10)
        self.assertFalse(overlapped)
        self.assertEqual(fake.logins, 3)


if __name__ == "__main__":
    unittest.main()
