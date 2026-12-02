"""Endpunkte gegen eine Fake-Bank (Kriterien 1 bis 4 und 7)."""

import datetime
import threading
import time
import unittest

import bank
from bank import BankDialogFailed, BankUnreachable
from contract import AccountsResult, Feedback, StatementsResult
from tests.helpers import (
    DIALOG_OK, REJECTED_9942, TEST_IBAN, TEST_PIN, TEST_USER, FakeBank, FakeFactory, RunningSidecar, accounts_body,
    b64decode, camt_document, load_contract, statements_body,
)


class AccountsTests(unittest.TestCase):
    def test_two_accounts_match_contract_file_field_by_field(self):
        factory = FakeFactory()
        with RunningSidecar(factory) as sidecar:
            status, body, _ = sidecar.post("/v1/accounts", accounts_body())
        self.assertEqual(status, 200)
        self.assertEqual(body, load_contract("accounts-ok.json"))
        self.assertEqual(factory.bank.calls, [("accounts", TEST_USER, TEST_PIN)])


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
        rejected = (Feedback("9800", "Dialog abgebrochen."), Feedback("9070", "Anmeldung abgelehnt, erfundener Testtext."))
        fake = FakeBank(statements_result=StatementsResult(dialog=rejected, order=()))
        with RunningSidecar(FakeFactory(fake)) as sidecar:
            status, body, _ = sidecar.post("/v1/statements", statements_body())
        self.assertEqual(status, 200)
        self.assertEqual(body, load_contract("login-rejected-9xxx.json"))
        self.assertEqual(fake.logins, 1)


class BankFailureTests(unittest.TestCase):
    def test_unreachable_bank_is_502_with_fixed_sentence_on_both_endpoints(self):
        for path, body in (("/v1/accounts", accounts_body()), ("/v1/statements", statements_body())):
            with self.subTest(path=path):
                fake = FakeBank(error=BankUnreachable())
                with RunningSidecar(FakeFactory(fake)) as sidecar:
                    status, response, _ = sidecar.post(path, body)
                self.assertEqual(status, 502)
                self.assertEqual(response, load_contract("error-502.json"))
                self.assertEqual(fake.logins, 1)

    def test_aborted_dialog_is_502_with_codes_only(self):
        fake = FakeBank(error=BankDialogFailed(["0010", "3060"]))
        with RunningSidecar(FakeFactory(fake)) as sidecar:
            status, response, _ = sidecar.post("/v1/statements", statements_body())
        self.assertEqual(status, 502)
        self.assertEqual(
            response,
            {"error": "bank-dialog-failed", "message": "Der Bankdialog ist fehlgeschlagen.", "codes": ["0010", "3060"]},
        )

    def test_unexpected_error_is_500_without_exception_text(self):
        fake = FakeBank(error=RuntimeError("geheimer Ausnahmetext"))
        with RunningSidecar(FakeFactory(fake)) as sidecar:
            status, response, text = sidecar.post("/v1/accounts", accounts_body())
        self.assertEqual(status, 500)
        self.assertEqual(response, {"error": "internal", "message": "Interner Fehler im Sidecar."})
        self.assertNotIn("geheim", text)


class InvalidRequestTests(unittest.TestCase):
    CASES = [
        ("/v1/accounts", {"userId": TEST_USER}, ["pin-missing"]),
        ("/v1/accounts", accounts_body(pin="1234"), ["pin-too-short"]),
        ("/v1/accounts", accounts_body(pin="x" * 65), ["pin-too-long"]),
        ("/v1/accounts", accounts_body(pin=12345), ["pin-invalid"]),
        ("/v1/accounts", {"pin": TEST_PIN}, ["user-missing"]),
        ("/v1/statements", {k: v for k, v in statements_body().items() if k != "iban"}, ["iban-missing"]),
        ("/v1/statements", statements_body(iban="kein-iban"), ["iban-invalid"]),
        ("/v1/statements", statements_body(**{"from": "2026-12-01", "to": "2026-11-30"}), ["from-after-to"]),
        ("/v1/statements", statements_body(**{"from": "2026-02-30"}), ["from-invalid"]),
        ("/v1/statements", statements_body(to=None), ["to-missing"]),
        ("/v1/statements", statements_body(pin="1234", iban=""), ["pin-too-short", "iban-missing"]),
    ]

    def test_invalid_requests_are_400_without_bank_contact(self):
        for path, body, problems in self.CASES:
            with self.subTest(path=path, problems=problems):
                factory = FakeFactory()
                with RunningSidecar(factory) as sidecar:
                    status, response, _ = sidecar.post(path, body)
                self.assertEqual(status, 400)
                self.assertEqual(response, {"error": "invalid-request", "message": "Ungültige Anfrage.", "problems": problems})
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

    def test_unknown_path_is_404(self):
        with RunningSidecar(FakeFactory()) as sidecar:
            status, response, _ = sidecar.post("/v1/transfer", accounts_body())
        self.assertEqual(status, 404)
        self.assertEqual(response["error"], "not-found")


class BankTargetTests(unittest.TestCase):
    def test_url_or_blz_fields_in_the_request_are_rejected(self):
        for extra in ({"url": "https://boese.example/fints"}, {"blz": "12345678"}, {"server": "https://x.example"}):
            with self.subTest(extra=list(extra)):
                factory = FakeFactory()
                with RunningSidecar(factory) as sidecar:
                    status, response, text = sidecar.post("/v1/statements", statements_body(**extra))
                self.assertEqual(status, 400)
                self.assertEqual(response["problems"], ["unknown-field"])
                self.assertNotIn("boese", text)
                self.assertEqual(factory.calls, [])

    def test_factory_always_gets_the_ing_constants(self):
        factory = FakeFactory()
        with RunningSidecar(factory) as sidecar:
            sidecar.post("/v1/accounts", accounts_body())
            sidecar.post("/v1/statements", statements_body())
        self.assertEqual(
            factory.calls,
            [{"url": "https://fints.ing.de/fints/", "blz": "50010517", "product_id": "TESTPRODUKT0815XYZ"}] * 2,
        )
        self.assertEqual((bank.ING_URL, bank.ING_BLZ), ("https://fints.ing.de/fints/", "50010517"))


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
        active, peak, lock = [0], [0], threading.Lock()

        class SlowBank(FakeBank):
            def accounts(self, user_id, pin):
                with lock:
                    active[0] += 1
                    peak[0] = max(peak[0], active[0])
                time.sleep(0.2)
                with lock:
                    active[0] -= 1
                return super().accounts(user_id, pin)

        with RunningSidecar(FakeFactory(SlowBank())) as sidecar:
            threads = [threading.Thread(target=lambda: sidecar.post("/v1/accounts", accounts_body())) for _ in range(3)]
            for thread in threads:
                thread.start()
            for thread in threads:
                thread.join(10)
        self.assertEqual(peak[0], 1)


if __name__ == "__main__":
    unittest.main()
