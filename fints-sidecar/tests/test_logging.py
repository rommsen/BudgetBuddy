"""Keine Geheimnisse in Logs und Fehlerrümpfen (Kriterium 6)."""

import contextlib
import io
import logging
import unittest

import app
import logsetup
from bank import BankDialogFailed, BankUnreachable
from contract import AccountsResult, StatementsResult
from contract import HoldingsResult
from tests.helpers import (
    REJECTED_9942, SECOND_ISIN, TEST_DEPOT, TEST_IBAN, TEST_ISIN, TEST_PIN, TEST_PRODUCT_ID, TEST_TAN, TEST_USER,
    FakeBank, FakeFactory, RunningSidecar, accounts_body, holdings_body, statements_body,
)
from tests.wire import CONSORS_TEXTS, SYSTEM_ID, Consors, WireBank

CAMT_SNIPPET = "Brötchen, erfundene Testbuchung"
# Bestand aus dem erfundenen MT535 (Stückzahl, Positionswert, Name) und die Depotnummer.
HOLDINGS_SNIPPETS = ("12,345", "EUR1249,68", "ERFUNDENER GELDMARKTFONDS", TEST_ISIN, SECOND_ISIN, TEST_DEPOT)
SECRETS = (TEST_USER, TEST_PIN, TEST_PRODUCT_ID, TEST_IBAN, CAMT_SNIPPET) + HOLDINGS_SNIPPETS
# Rückmeldetexte der Bank gehören nicht ins Log, nur ihre Codes.
FEEDBACK_TEXTS = ("Teilweise ausgeführt, erfundener Testtext", "Log-in fehlgeschlagen, erfundener Testtext")
FORBIDDEN = SECRETS + FEEDBACK_TEXTS
LIBRARY_LOGGERS = ("fints", "urllib3", "requests")


class _CaptureAll(logging.Handler):
    """Rendert jeden Record wie ein echter Handler, samt Traceback (`exc_text`) und `exc_info`."""

    def __init__(self):
        super().__init__(level=logging.DEBUG)
        self.records = []
        self.rendered = []
        self.formatter_for_check = logging.Formatter()

    def emit(self, record):
        self.records.append(record)
        self.rendered.append(self.formatter_for_check.format(record) + " " + record.name)


class LoggingStateMixin:
    """Sichert Wurzel-Handler und die Logger der Bibliotheken und stellt sie nach dem Test wieder her."""

    def save_logging_state(self):
        self.root = logging.getLogger()
        self.saved_root = (self.root.level, list(self.root.handlers))
        self.saved_libraries = {
            name: (logger.level, logger.propagate, list(logger.handlers))
            for name, logger in ((n, logging.getLogger(n)) for n in LIBRARY_LOGGERS)
        }

    def restore_logging_state(self):
        self.root.setLevel(self.saved_root[0])
        self.root.handlers = self.saved_root[1]
        for name, (level, propagate, handlers) in self.saved_libraries.items():
            logger = logging.getLogger(name)
            logger.setLevel(level)
            logger.propagate = propagate
            logger.handlers = handlers


class ChattyBank(FakeBank):
    """Schreibt wie python-fints ganze Nachrichten auf DEBUG und Bankrückmeldungen samt Text auf WARNING und ERROR."""

    def _login(self, call):
        logging.getLogger("fints.connection").debug("Sending %s", " ".join(SECRETS))
        logging.getLogger("fints.client").warning("Dialog response: 3997 - %s (%r)", FEEDBACK_TEXTS[0], [TEST_IBAN])
        logging.getLogger("fints.client").error("Dialog response: 9942 - %s (%r)", FEEDBACK_TEXTS[1], [TEST_USER])
        logging.getLogger("urllib3.connectionpool").debug("POST %s", TEST_PIN)
        logging.getLogger("requests").info("body %s", TEST_USER)
        super()._login(call)


class SecretsNotLoggedTests(LoggingStateMixin, unittest.TestCase):
    def setUp(self):
        self.save_logging_state()
        logsetup.quiet_libraries()
        self.root.setLevel(logging.DEBUG)
        self.capture = _CaptureAll()
        self.root.addHandler(self.capture)

    def tearDown(self):
        self.restore_logging_state()

    def _scenarios(self):
        yield "accounts-ok", 200, ChattyBank(), "/v1/accounts", accounts_body()
        yield "statements-ok", 200, ChattyBank(), "/v1/statements", statements_body()
        yield "rejected", 200, ChattyBank(accounts_result=AccountsResult(dialog=REJECTED_9942, order=())), "/v1/accounts", accounts_body()
        yield "rejected-statements", 200, ChattyBank(statements_result=StatementsResult(dialog=REJECTED_9942, order=())), "/v1/statements", statements_body()
        yield "502", 502, ChattyBank(error=BankUnreachable()), "/v1/statements", statements_body()
        yield "502-dialog", 502, ChattyBank(error=BankDialogFailed(["3060"])), "/v1/accounts", accounts_body()
        yield "500", 500, ChattyBank(error=RuntimeError(" ".join(SECRETS))), "/v1/statements", statements_body()
        yield "400", 400, ChattyBank(), "/v1/statements", statements_body(pin="1234", url=TEST_IBAN, extra=TEST_USER)
        yield "400-iban", 400, ChattyBank(), "/v1/statements", statements_body(iban=TEST_IBAN + "?" + TEST_PIN)
        yield "holdings-ok", 200, ChattyBank(), "/v1/holdings", holdings_body()
        yield "holdings-rejected", 200, ChattyBank(holdings_result=HoldingsResult(dialog=REJECTED_9942, order=())), "/v1/holdings", holdings_body()
        yield "holdings-502", 502, ChattyBank(error=BankUnreachable()), "/v1/holdings", holdings_body()
        yield "holdings-500", 500, ChattyBank(error=RuntimeError(" ".join(SECRETS))), "/v1/holdings", holdings_body()
        yield "holdings-400", 400, ChattyBank(), "/v1/holdings", holdings_body(depotNumber=TEST_DEPOT + "?" + TEST_ISIN, isin=TEST_ISIN)

    def test_no_secret_in_any_log_record_or_error_body(self):
        error_bodies = []
        stderr = io.StringIO()
        with contextlib.redirect_stderr(stderr):
            for name, expected, fake, path, body in self._scenarios():
                with self.subTest(name), RunningSidecar(FakeFactory(fake)) as sidecar:
                    status, _, text = sidecar.post(path + "?pin=" + TEST_PIN, body)
                    # Ein Fall, der schon an der Anfrage scheitert, käme nie bis zur Bank und prüfte nichts.
                    self.assertEqual(status, expected)
                    if status != 200:
                        error_bodies.append(text)
                    status, _, text = sidecar.post("/v1/accounts/" + TEST_IBAN, body)
                    error_bodies.append(text)
                    sidecar.request("GET", "/v1/statements/" + TEST_IBAN + "?pin=" + TEST_PIN)
                    sidecar.get("/health")

        self.assertTrue(any(r.name == "sidecar" for r in self.capture.records), "Zeile je Anfrage fehlt")
        for record, rendered in zip(self.capture.records, self.capture.rendered):
            with self.subTest(record=record.name):
                self.assertIsNone(record.exc_info)
            for secret in FORBIDDEN:
                with self.subTest(record=record.name, secret=secret):
                    self.assertNotIn(secret, rendered)
        for secret in FORBIDDEN:
            with self.subTest(stream="stderr", secret=secret):
                self.assertNotIn(secret, stderr.getvalue())
        for text in error_bodies:
            for secret in SECRETS:
                self.assertNotIn(secret, text)

    def test_holdings_line_counts_parts_without_their_content(self):
        with RunningSidecar(FakeFactory(FakeBank())) as sidecar:
            sidecar.post("/v1/holdings", holdings_body())
        lines = [r.getMessage() for r in self.capture.records if r.name == "sidecar"]
        self.assertEqual(len(lines), 1)
        self.assertIn("path=/v1/holdings", lines[0])
        self.assertIn("status=200", lines[0])
        self.assertIn("codes=0010,0020,0100,3040,0020", lines[0])
        self.assertIn("parts=2", lines[0])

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


class ConsorsSecretsTests(LoggingStateMixin, unittest.TestCase):
    """Wie oben, aber mit echtem python-fints: dort entstehen Kundensystem-ID, Signatur mit TAN und Bankantworten."""

    TAN = {"bank": "consors", "tan": TEST_TAN}
    # Name, Bank, Anfrage, Status. Die Fehlerrümpfe und die Logs aller Fälle sind frei von `SECRETS`.
    SCENARIOS = (
        ("Bestand mit TAN", Consors(login="0030"), holdings_body(**TAN), 200),
        ("TAN nötig", Consors(login="0030"), holdings_body(bank="consors"), 200),
        ("TAN abgelehnt", Consors(login="0030", tan="9941"), holdings_body(**TAN), 200),
        ("PIN abgelehnt", Consors(pin_ok=False), holdings_body(**TAN), 200),
        ("PIN mit der TAN abgelehnt", Consors(login="0030", tan="9942"), holdings_body(**TAN), 200),
        ("Freigabe in der App", Consors(login="3955"), holdings_body(**TAN), 502),
        ("Zeitlimit nach der TAN", Consors(login="0030", fail=("HKTAN:2",)), holdings_body(**TAN), 502),
        ("unlesbare TAN", Consors(), holdings_body(bank="consors", tan=TEST_TAN + "x" + TEST_PIN), 400),
        ("TAN für die ING", Consors(), holdings_body(tan=TEST_TAN), 400),
    )
    SECRETS = (TEST_USER, TEST_PIN, TEST_TAN, SYSTEM_ID, TEST_PRODUCT_ID, TEST_IBAN, TEST_DEPOT, TEST_ISIN, "TESTREFERENZ")

    def setUp(self):
        self.save_logging_state()
        logsetup.quiet_libraries()
        self.root.setLevel(logging.DEBUG)
        self.capture = _CaptureAll()
        self.root.addHandler(self.capture)

    def tearDown(self):
        self.restore_logging_state()

    def test_no_secret_in_any_log_line_or_error_body_and_no_system_id_in_any_answer(self):
        stderr = io.StringIO()
        for name, answer, body, expected in self.SCENARIOS:
            with self.subTest(name), contextlib.redirect_stderr(stderr):
                self.capture.rendered.clear()
                with WireBank(answer).connected(), RunningSidecar(app.make_bank) as sidecar:
                    status, _, text = sidecar.post("/v1/holdings", body)
                self.assertEqual(status, expected)
                self.assertNotIn(SYSTEM_ID, text)
                self.assertNotIn(TEST_TAN, text)
                self.assertTrue(any(" sidecar" in line for line in self.capture.rendered), "Zeile je Anfrage fehlt")
                for secret in self.SECRETS + tuple(CONSORS_TEXTS.values()):
                    self.assertNotIn(secret, "\n".join(self.capture.rendered))
                    if status != 200:
                        self.assertNotIn(secret, text)
        self.assertEqual(stderr.getvalue(), "")


class LibraryLevelTests(LoggingStateMixin, unittest.TestCase):
    def setUp(self):
        self.save_logging_state()

    def tearDown(self):
        self.restore_logging_state()

    def test_urllib3_and_requests_are_fixed_at_warning(self):
        for name in ("urllib3", "requests"):
            logging.getLogger(name).setLevel(logging.DEBUG)
        logsetup.configure()
        for name in ("urllib3", "requests"):
            with self.subTest(logger=name):
                self.assertEqual(logging.getLogger(name).level, logging.WARNING)
                self.assertFalse(logging.getLogger(name).isEnabledFor(logging.INFO))

    def test_fints_records_never_reach_the_root_handlers(self):
        # Bug: python-fints schrieb Bankrückmeldungen samt Text auf WARNING und ERROR ins Log.
        logging.getLogger("fints").setLevel(logging.DEBUG)
        logsetup.configure()
        capture = _CaptureAll()
        self.root.addHandler(capture)
        for level in (logging.DEBUG, logging.WARNING, logging.ERROR, logging.CRITICAL):
            logging.getLogger("fints.client").log(level, "Dialog response: 9942 - %s", FEEDBACK_TEXTS[1])
        self.assertEqual(capture.records, [])


if __name__ == "__main__":
    unittest.main()
