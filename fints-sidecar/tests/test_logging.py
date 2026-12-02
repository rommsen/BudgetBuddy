"""Keine Geheimnisse in Logs und Fehlerrümpfen (Kriterium 6)."""

import logging
import unittest

import logsetup
from bank import BankDialogFailed, BankUnreachable
from contract import AccountsResult, StatementsResult
from tests.helpers import (
    REJECTED_9942, TEST_IBAN, TEST_PIN, TEST_PRODUCT_ID, TEST_USER, FakeBank, FakeFactory, RunningSidecar,
    accounts_body, statements_body,
)

CAMT_SNIPPET = "Brötchen, erfundene Testbuchung"
SECRETS = (TEST_USER, TEST_PIN, TEST_PRODUCT_ID, TEST_IBAN, CAMT_SNIPPET)


class _CaptureAll(logging.Handler):
    def __init__(self):
        super().__init__(level=logging.DEBUG)
        self.records = []

    def emit(self, record):
        self.records.append(record)


class ChattyBank(FakeBank):
    """Schreibt wie python-fints auf DEBUG ganze Nachrichten, hier mit allen Geheimnissen."""

    def _login(self, call):
        logging.getLogger("fints.connection").debug("Sending %s", " ".join(SECRETS))
        logging.getLogger("urllib3.connectionpool").debug("POST %s", TEST_PIN)
        logging.getLogger("requests").info("body %s", TEST_USER)
        super()._login(call)


class SecretsNotLoggedTests(unittest.TestCase):
    def setUp(self):
        logsetup.quiet_libraries()
        self.root = logging.getLogger()
        self.previous_level = self.root.level
        self.root.setLevel(logging.DEBUG)
        self.capture = _CaptureAll()
        self.root.addHandler(self.capture)

    def tearDown(self):
        self.root.removeHandler(self.capture)
        self.root.setLevel(self.previous_level)

    def _scenarios(self):
        yield "accounts-ok", ChattyBank(), "/v1/accounts", accounts_body()
        yield "statements-ok", ChattyBank(), "/v1/statements", statements_body()
        yield "rejected", ChattyBank(accounts_result=AccountsResult(dialog=REJECTED_9942, order=())), "/v1/accounts", accounts_body()
        yield "rejected-statements", ChattyBank(statements_result=StatementsResult(dialog=REJECTED_9942, order=())), "/v1/statements", statements_body()
        yield "502", ChattyBank(error=BankUnreachable()), "/v1/statements", statements_body()
        yield "502-dialog", ChattyBank(error=BankDialogFailed(["3060"])), "/v1/accounts", accounts_body()
        yield "500", ChattyBank(error=RuntimeError(" ".join(SECRETS))), "/v1/statements", statements_body()
        yield "400", ChattyBank(), "/v1/statements", statements_body(pin="1234", url=TEST_IBAN, extra=TEST_USER)
        yield "400-iban", ChattyBank(), "/v1/statements", statements_body(iban=TEST_IBAN + "?" + TEST_PIN)

    def test_no_secret_in_any_log_record_or_error_body(self):
        error_bodies = []
        for name, fake, path, body in self._scenarios():
            with RunningSidecar(FakeFactory(fake)) as sidecar:
                status, _, text = sidecar.post(path + "?pin=" + "x", body)
                if status != 200:
                    error_bodies.append(text)
                sidecar.get("/health")

        self.assertGreaterEqual(len(error_bodies), 5)
        self.assertTrue(any(r.name == "sidecar" for r in self.capture.records), "Zeile je Anfrage fehlt")
        for record in self.capture.records:
            rendered = record.getMessage() + " " + (record.exc_text or "") + " " + record.name
            for secret in SECRETS:
                with self.subTest(record=record.name, secret=secret):
                    self.assertNotIn(secret, rendered)
        for text in error_bodies:
            for secret in SECRETS:
                self.assertNotIn(secret, text)

    def test_request_line_has_path_status_codes_and_counts(self):
        fake = FakeBank(accounts_result=AccountsResult(dialog=REJECTED_9942, order=()))
        with RunningSidecar(FakeFactory(fake)) as sidecar:
            sidecar.post("/v1/accounts", accounts_body())
        lines = [r.getMessage() for r in self.capture.records if r.name == "sidecar"]
        self.assertEqual(len(lines), 1)
        self.assertIn("path=/v1/accounts", lines[0])
        self.assertIn("status=200", lines[0])
        self.assertIn("codes=9800,9942", lines[0])
        self.assertIn("accounts=0", lines[0])
        self.assertIn("duration_ms=", lines[0])


class LibraryLevelTests(unittest.TestCase):
    def test_fints_urllib3_and_requests_are_fixed_at_warning(self):
        for name in logsetup.QUIET_LOGGERS:
            logging.getLogger(name).setLevel(logging.DEBUG)
        logsetup.configure()
        self.assertEqual(logsetup.QUIET_LOGGERS, ("fints", "urllib3", "requests"))
        for name in ("fints", "urllib3", "requests"):
            with self.subTest(logger=name):
                self.assertEqual(logging.getLogger(name).level, logging.WARNING)
                self.assertFalse(logging.getLogger(name).isEnabledFor(logging.INFO))


if __name__ == "__main__":
    unittest.main()
