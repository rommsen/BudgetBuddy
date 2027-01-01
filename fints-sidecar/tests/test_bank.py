"""Adapter auf python-fints ohne Netz: Stub-Client statt echter Verbindung."""

import datetime
import unittest
from decimal import Decimal
from types import SimpleNamespace

import requests
from fints.client import NeedTANResponse
from fints.exceptions import FinTSClientError, FinTSClientPINError, FinTSConnectionError, FinTSUnsupportedOperation
from fints.formals import Response, SynchronizationMode
from fints.message import MessageDirection
from fints.models import SEPAAccount
from fints.segments.depot import HIWPD6
from fints.segments.dialog import HIRMG2, HIRMS2, HKEND1, HKSYN3
from fints.types import SegmentSequence
from mt940.models import Balance as Mt940Balance

import bank
from bank import BankDialogFailed, BankTimeout, BankUnreachable, FeedbackRecorder, FintsBank, RecordingPinTanClient
from contract import Balance, Feedback
from logsetup import LOGGER_NAME
from tests.helpers import (
    MT535_PART_1, MT535_PART_2, OTHER_DEPOT, SECOND_IBAN, TEST_DEPOT, TEST_IBAN, TEST_ISIN, TEST_PIN, TEST_PRODUCT_ID,
    TEST_USER, camt_document,
)


def response(code, text):
    return SimpleNamespace(code=code, text=text, parameters=None)


class FakeMessage:
    """Bankantwort mit Rückmeldungen auf Nachrichten- (HIRMG) und Segmentebene (HIRMS)."""

    def __init__(self, hirmg=(), hirms=(), hiwpd=()):
        self._segments = {HIRMG2: [SimpleNamespace(responses=list(hirmg))] if hirmg else [],
                          HIRMS2: [SimpleNamespace(responses=list(hirms))] if hirms else [],
                          "HIWPD": [SimpleNamespace(holdings=part) for part in hiwpd]}

    def find_segments(self, segment_type, *args, **kwargs):
        return self._segments.get(segment_type, [])

    def find_segment_first(self, *args, **kwargs):
        return None


INIT_OK = FakeMessage(hirmg=[response("0010", "Nachricht entgegengenommen.")],
                      hirms=[response("0020", "Dialoginitialisierung erfolgreich.")])
INIT_REJECTED = FakeMessage(hirmg=[response("9800", "Dialog abgebrochen.")],
                            hirms=[response("9942", "Log-in fehlgeschlagen. 3 Fehlversuche führen zur Sperrung.")])
CAZ_PARTIAL = FakeMessage(hirms=[response("3010", "Teilweise."), response("3997", "Teilweise ausgeführt.")])
END_OK = FakeMessage(hirmg=[response("0100", "Dialog beendet.")])
END_REJECTED = FakeMessage(hirmg=[response("9800", "Dialog abgebrochen.")],
                           hirms=[response("9942", "Log-in fehlgeschlagen, erfundener Testtext.")])
SAL_OK = FakeMessage(hirms=[response("0020", "Auftrag ausgeführt.")])
SAL_REJECTED = FakeMessage(hirms=[response("9210", "Auftrag abgelehnt, erfundener Testtext.")])
PENDING_DOCUMENT = b"<Document>erfundene Vormerkung</Document>"
# Antworten auf HKWPD: der erste Teil mit Aufsetzpunkt (3040), der zweite ohne.
WPD_PART_1 = FakeMessage(hirms=[response("3040", "Es liegen weitere Informationen vor.")], hiwpd=[MT535_PART_1])
WPD_PART_2 = FakeMessage(hirms=[response("0020", "Auftrag ausgeführt.")], hiwpd=[MT535_PART_2])
WPD_PART_2_REJECTED = FakeMessage(hirms=[response("9210", "Auftrag abgelehnt, erfundener Testtext.")],
                                  hiwpd=[MT535_PART_2])
WPD_REJECTED = FakeMessage(hirms=[response("9210", "Auftrag abgelehnt, erfundener Testtext.")])
WPD_EMPTY = FakeMessage(hirms=[response("0020", "Auftrag ausgeführt.")])
# Ein Depot hat keine IBAN; gewählt wird es über die Kontonummer.
DEPOT_ACCOUNT = SEPAAccount(None, "TESTDEXXXXX", TEST_DEPOT, None, "50010517")
# Erfundener Saldo, wie python-fints ihn aus HISAL baut (`Balance2.as_mt940_Balance`).
SALDO_DAY = datetime.date(2026, 11, 30)
BANK_BALANCE = Mt940Balance("D", "87.65", SALDO_DAY, currency="EUR")


def wrapped(cause):
    """Wie python-fints: `FinTSConnectionError` mit dem Fehler von requests als `__cause__`."""
    try:
        try:
            raise cause
        except requests.RequestException as error:
            raise FinTSConnectionError("Could not connect to FinTS endpoint: " + TEST_PIN) from error
    except FinTSConnectionError as error:
        return error


class FakeUpd:
    def __init__(self, segments):
        self._segments = segments

    def find_segments(self, name):
        return self._segments if name == "HIUPD" else []


def upd_segment(iban, number, product, transactions):
    return SimpleNamespace(
        iban=iban,
        account_information=SimpleNamespace(account_number=number),
        account_product_name=product,
        allowed_transactions=[SimpleNamespace(transaction=t) for t in transactions],
    )


class FakeBpd:
    def __init__(self, formats):
        self._formats = formats

    def find_segment_first(self, name):
        if name == "HICAZS" and self._formats is not None:
            return SimpleNamespace(parameter=SimpleNamespace(supported_camt_formats=self._formats))
        return None


class StubClient:
    """Verhält sich nach außen wie RecordingPinTanClient. Merkt sich die Konstruktorargumente."""

    instances = []
    scenario = {}

    def __init__(self, **kwargs):
        self.kwargs = kwargs
        self.recorder = kwargs["recorder"]
        self.upd = FakeUpd(self.scenario.get("upd", []))
        self.bpd = FakeBpd(self.scenario.get("formats", ["urn:iso:std:iso:20022:tech:xsd:camt.052.001.02"]))
        self.transactions_calls = []
        self.balance_calls = []
        self.holdings_calls = []
        self.order_of_calls = []
        StubClient.instances.append(self)

    def __enter__(self):
        error = self.scenario.get("enter_error")
        self.recorder.record(self.scenario.get("init", INIT_OK), internal_send=True, stage="sync")
        if "sync_end" in self.scenario:
            self.recorder.record(self.scenario["sync_end"], internal_send=True, stage="end")
        if error is not None:
            raise error
        return self

    def __exit__(self, exc_type, *exc):
        if exc_type is not None:
            return False
        self.recorder.record(self.scenario.get("end", END_OK), internal_send=True, stage="end")
        error = self.scenario.get("exit_error")
        if error is not None:
            raise error
        return False

    def get_sepa_accounts(self):
        return [SEPAAccount(TEST_IBAN, "TESTDEXXXXX", "0000202051", None, "50010517"), DEPOT_ACCOUNT]

    def get_holdings(self, account):
        """HKWPD wie python-fints: erst alle Aufsetzpunkte holen (jede Antwort geht an den Recorder), dann parsen.

        `wpd` sind die Antworten der Bank. `wpd_error` wirft nach dem Sammeln (Dekodieren, Miniparser),
        `wpd_fail_after` wirft nach so vielen Antworten (etwa die Verbindung bricht vor dem zweiten Teil).
        """
        self.holdings_calls.append(account.accountnumber)
        for index, answer in enumerate(self.scenario.get("wpd", (WPD_PART_1, WPD_PART_2))):
            if self.scenario.get("wpd_fail_after") == index:
                raise self.scenario["wpd_fail_error"]
            self.recorder.record(answer, internal_send=False)
        error = self.scenario.get("wpd_error")
        if error is not None:
            raise error
        return self.scenario.get("positions", [SimpleNamespace(ISIN="erfunden")])

    def get_transactions_xml(self, account, start_date, end_date, supported_camt_messages=None):
        self.transactions_calls.append((account.iban, start_date, end_date, supported_camt_messages))
        self.order_of_calls.append("HKCAZ")
        self.recorder.record(self.scenario.get("caz", CAZ_PARTIAL), internal_send=False)
        error = self.scenario.get("caz_error")
        if error is not None:
            raise error
        return [camt_document()], [PENDING_DOCUMENT]

    def get_balance(self, account):
        """HKSAL im offenen Dialog. Ohne Szenario antwortet die Bank mit 0020, aber ohne HISAL."""
        self.balance_calls.append(account.iban)
        self.order_of_calls.append("HKSAL")
        answer = self.scenario.get("sal", SAL_OK)
        if answer is not None:
            self.recorder.record(answer, internal_send=False)
        error = self.scenario.get("sal_error")
        if error is not None:
            raise error
        return self.scenario.get("balance")


def make_bank(**scenario):
    StubClient.instances = []
    StubClient.scenario = scenario
    return FintsBank(url=bank.ING_URL, blz=bank.ING_BLZ, product_id=TEST_PRODUCT_ID, client_class=StubClient)


class FintsBankTests(unittest.TestCase):
    def test_client_gets_constants_product_id_and_bb_product_version(self):
        make_bank().accounts(TEST_USER, TEST_PIN)
        kwargs = dict(StubClient.instances[0].kwargs)
        kwargs.pop("recorder")
        self.assertEqual(kwargs, {
            "bank_identifier": "50010517", "user_id": TEST_USER, "pin": TEST_PIN,
            "server": "https://fints.ing.de/fints/", "product_id": TEST_PRODUCT_ID, "product_version": "1.0",
        })

    def test_accounts_come_from_the_upd(self):
        upd = [upd_segment(TEST_IBAN, "0000202051", "Girokonto", ["HKSAL", "HKCAZ", "HKSAL"]),
               upd_segment(None, "4711", "Depot", ["HKWPD"])]
        result = make_bank(upd=upd).accounts(TEST_USER, TEST_PIN)
        self.assertEqual([(a.iban, a.account_number, a.product_name, a.operations) for a in result.accounts],
                         [(TEST_IBAN, "0000202051", "Girokonto", ("HKCAZ", "HKSAL")),
                          (None, "4711", "Depot", ("HKWPD",))])
        self.assertEqual([f.code for f in result.dialog], ["0010", "0020", "0100"])
        self.assertEqual(result.order, ())

    def test_statements_ask_only_for_camt_052_001_02_and_keep_order_feedback(self):
        formats = ["urn:iso:std:iso:20022:tech:xsd:camt.053.001.02", "urn:iso:std:iso:20022:tech:xsd:camt.052.001.02"]
        result = make_bank(formats=formats).statements(
            TEST_USER, TEST_PIN, TEST_IBAN, datetime.date(2026, 9, 1), datetime.date(2026, 11, 30))
        self.assertEqual(StubClient.instances[0].transactions_calls, [
            (TEST_IBAN, datetime.date(2026, 9, 1), datetime.date(2026, 11, 30),
             ["urn:iso:std:iso:20022:tech:xsd:camt.052.001.02"])])
        self.assertTrue(result.account_found)
        self.assertEqual(result.documents, (camt_document(),))
        self.assertEqual([f.code for f in result.order], ["3010", "3997"])
        self.assertEqual([(f.code, f.stage) for f in result.dialog], [("0010", "sync"), ("0020", "sync"), ("0100", "end")])

    def test_pending_documents_are_not_returned(self):
        # Die Stub-Bank liefert eine Vormerkung neben dem gebuchten Dokument; zurück geht nur das gebuchte.
        result = make_bank().statements(
            TEST_USER, TEST_PIN, TEST_IBAN, datetime.date(2026, 9, 1), datetime.date(2026, 11, 30))
        self.assertNotIn(PENDING_DOCUMENT, result.documents)
        self.assertEqual(result.documents, (camt_document(),))

    def test_unknown_iban_returns_no_documents_and_account_not_found(self):
        result = make_bank().statements(TEST_USER, TEST_PIN, SECOND_IBAN, datetime.date(2026, 9, 1),
                                        datetime.date(2026, 11, 30))
        self.assertFalse(result.account_found)
        self.assertEqual(result.documents, ())
        self.assertEqual(StubClient.instances[0].transactions_calls, [])
        self.assertEqual(StubClient.instances[0].balance_calls, [])
        self.assertIsNone(result.balance)

    def test_balance_comes_after_the_statements_in_the_same_dialog(self):
        result = make_bank(balance=BANK_BALANCE).statements(
            TEST_USER, TEST_PIN, TEST_IBAN, datetime.date(2026, 9, 1), datetime.date(2026, 11, 30))
        self.assertEqual(result.documents, (camt_document(),))
        self.assertEqual(result.balance, Balance(amount=Decimal("-87.65"), currency="EUR", date=SALDO_DAY))
        # Ein Client, ein Dialog, eine Anmeldung: HKSAL nach HKCAZ für dasselbe Konto.
        self.assertEqual(len(StubClient.instances), 1)
        self.assertEqual(StubClient.instances[0].order_of_calls, ["HKCAZ", "HKSAL"])
        self.assertEqual(StubClient.instances[0].balance_calls, [TEST_IBAN])
        self.assertEqual([(f.code, f.stage) for f in result.dialog], [("0010", "sync"), ("0020", "sync"), ("0100", "end")])

    def test_a_credit_balance_is_positive(self):
        credit = Mt940Balance("C", "1234.5", SALDO_DAY, currency="EUR")
        result = make_bank(balance=credit).statements(
            TEST_USER, TEST_PIN, TEST_IBAN, datetime.date(2026, 9, 1), datetime.date(2026, 11, 30))
        self.assertEqual(result.balance.amount, Decimal("1234.5"))

    def test_the_currency_comes_from_the_bank(self):
        result = make_bank(balance=Mt940Balance("C", "10.00", SALDO_DAY, currency="USD")).statements(
            TEST_USER, TEST_PIN, TEST_IBAN, datetime.date(2026, 9, 1), datetime.date(2026, 11, 30))
        self.assertEqual(result.balance, Balance(amount=Decimal("10.00"), currency="USD", date=SALDO_DAY))

    def test_a_broken_connection_during_hksal_keeps_the_statements(self):
        # Review banking-import-hgnck: brach die Verbindung beim Saldoabruf, scheiterte auch das Dialogende, und die
        # schon geholten Umsätze gingen als BankTimeout verloren.
        for name, error in (("Timeout", wrapped(requests.ReadTimeout("read timed out " + TEST_PIN))),
                            ("Verbindung", FinTSConnectionError("Could not connect " + TEST_PIN))):
            with self.subTest(name):
                with self.assertLogs(LOGGER_NAME, level="WARNING") as logs:
                    result = make_bank(sal=None, sal_error=error, exit_error=error).statements(
                        TEST_USER, TEST_PIN, TEST_IBAN, datetime.date(2026, 9, 1), datetime.date(2026, 11, 30))
                self.assertTrue(result.account_found)
                self.assertEqual(result.documents, (camt_document(),))
                self.assertIsNone(result.balance)
                self.assertEqual(len(StubClient.instances), 1)
                self.assertNotIn(TEST_PIN, "\n".join(logs.output))

    def test_a_timeout_at_dialog_end_without_balance_trouble_stays_bank_timeout(self):
        # Gegenstück: ohne Fehler beim Saldo bleibt ein Timeout am Dialogende, was er vorher war.
        with self.assertRaises(BankTimeout):
            make_bank(balance=BANK_BALANCE, exit_error=wrapped(requests.ReadTimeout("x"))).statements(
                TEST_USER, TEST_PIN, TEST_IBAN, datetime.date(2026, 9, 1), datetime.date(2026, 11, 30))

    def test_without_balance_the_log_names_type_and_codes_only(self):
        with self.assertLogs(LOGGER_NAME, level="WARNING") as logs:
            make_bank(sal=SAL_REJECTED, sal_error=FinTSClientError("abgelehnt " + TEST_PIN)).statements(
                TEST_USER, TEST_PIN, TEST_IBAN, datetime.date(2026, 9, 1), datetime.date(2026, 11, 30))
        line = "\n".join(logs.output)
        self.assertIn("failure=FinTSClientError", line)
        self.assertIn("codes=9210", line)
        self.assertNotIn(TEST_PIN, line)
        self.assertNotIn("abgelehnt", line)

    def test_hksal_feedback_stays_out_of_the_order_feedback(self):
        result = make_bank(balance=BANK_BALANCE).statements(
            TEST_USER, TEST_PIN, TEST_IBAN, datetime.date(2026, 9, 1), datetime.date(2026, 11, 30))
        self.assertEqual([f.code for f in result.order], ["3010", "3997"])

    def test_without_balance_the_statements_still_count_and_the_dialog_succeeds(self):
        cases = {
            # Die Bank bietet HKSAL nicht an (keine HISALS in der BPD): python-fints sendet nichts.
            "ohne HKSAL": {"sal": None, "sal_error": FinTSUnsupportedOperation("No supported HISALS version")},
            # Die Bank lehnt HKSAL ab.
            "abgelehnt": {"sal": SAL_REJECTED, "sal_error": FinTSClientError("abgelehnt")},
            # Die Bank antwortet ohne HISAL.
            "ohne HISAL": {"balance": None},
            # python-fints verlangt eine TAN (NeedTANResponse statt Saldo).
            "TAN verlangt": {"balance": SimpleNamespace(command_seg=None, challenge="TAN bitte")},
            # Der Saldo trägt keine Währung.
            "ohne Währung": {"balance": Mt940Balance("C", "1.00", SALDO_DAY)},
            # Der Saldo trägt kein Datum: sonst scheiterte `statements_response` an `None.isoformat()`.
            "ohne Datum": {"balance": SimpleNamespace(amount=SimpleNamespace(amount=Decimal("1.00"), currency="EUR"), date=None)},
        }
        for name, scenario in cases.items():
            with self.subTest(name):
                result = make_bank(**scenario).statements(
                    TEST_USER, TEST_PIN, TEST_IBAN, datetime.date(2026, 9, 1), datetime.date(2026, 11, 30))
                self.assertTrue(result.account_found)
                self.assertEqual(result.documents, (camt_document(),))
                self.assertIsNone(result.balance)
                self.assertEqual([f.code for f in result.order], ["3010", "3997"])
                self.assertEqual([f.code for f in result.dialog], ["0010", "0020", "0100"])

    def test_bank_without_camt_052_is_dialog_failure(self):
        with self.assertRaises(BankDialogFailed):
            make_bank(formats=["urn:iso:std:iso:20022:tech:xsd:camt.053.001.02"]).statements(
                TEST_USER, TEST_PIN, TEST_IBAN, datetime.date(2026, 9, 1), datetime.date(2026, 11, 30))

    def test_pin_rejection_returns_dialog_feedback_without_data_and_one_client(self):
        for call in ("accounts", "statements"):
            with self.subTest(call=call):
                fints_bank = make_bank(init=INIT_REJECTED, enter_error=FinTSClientPINError("PIN wrong?"))
                if call == "accounts":
                    result = fints_bank.accounts(TEST_USER, TEST_PIN)
                    self.assertEqual(result.accounts, ())
                else:
                    result = fints_bank.statements(TEST_USER, TEST_PIN, TEST_IBAN, datetime.date(2026, 9, 1),
                                                   datetime.date(2026, 11, 30))
                    self.assertEqual(result.documents, ())
                self.assertEqual([f.code for f in result.dialog], ["9800", "9942"])
                self.assertEqual(result.order, ())
                self.assertEqual(len(StubClient.instances), 1)

    def test_connection_error_is_unreachable_without_text(self):
        for error in (FinTSConnectionError("Could not connect https://fints.ing.de " + TEST_PIN), OSError("x")):
            with self.subTest(error=type(error).__name__):
                with self.assertRaises(BankUnreachable) as caught:
                    make_bank(enter_error=error).accounts(TEST_USER, TEST_PIN)
                self.assertEqual(str(caught.exception), "")
                self.assertTrue(caught.exception.__suppress_context__)
                self.assertEqual(len(StubClient.instances), 1)

    def test_read_timeout_is_bank_timeout_without_text(self):
        # Bug: eine Zeitüberschreitung nach dem Senden kam als BankUnreachable, obwohl die Anmeldung angekommen sein kann.
        for error in (wrapped(requests.ReadTimeout("read timed out " + TEST_PIN)), requests.ReadTimeout("x")):
            with self.subTest(error=type(error).__name__):
                with self.assertRaises(BankTimeout) as caught:
                    make_bank(enter_error=error).accounts(TEST_USER, TEST_PIN)
                self.assertEqual(str(caught.exception), "")
                self.assertTrue(caught.exception.__suppress_context__)
                self.assertEqual(len(StubClient.instances), 1)

    def test_connect_timeout_is_unreachable_because_nothing_was_sent(self):
        with self.assertRaises(BankUnreachable):
            make_bank(enter_error=wrapped(requests.ConnectTimeout("connect timed out"))).accounts(TEST_USER, TEST_PIN)

    def test_rejection_only_at_dialog_end_keeps_the_fetched_data(self):
        # Bug: lehnte die Bank erst das Dialogende ab, gingen die schon geholten Umsätze und Konten verloren.
        scenario = {"end": END_REJECTED, "exit_error": FinTSClientPINError("PIN wrong?"),
                    "upd": [upd_segment(TEST_IBAN, "0000202051", "Girokonto", ["HKCAZ"])]}
        statements = make_bank(**scenario).statements(
            TEST_USER, TEST_PIN, TEST_IBAN, datetime.date(2026, 9, 1), datetime.date(2026, 11, 30))
        self.assertTrue(statements.account_found)
        self.assertEqual(statements.documents, (camt_document(),))
        self.assertEqual([(f.code, f.stage) for f in statements.dialog][-2:], [("9800", "end"), ("9942", "end")])
        accounts = make_bank(**scenario).accounts(TEST_USER, TEST_PIN)
        self.assertEqual([a.iban for a in accounts.accounts], [TEST_IBAN])

    def test_connection_error_during_fetch_is_unreachable(self):
        with self.assertRaises(BankUnreachable):
            make_bank(caz_error=FinTSConnectionError("weg")).statements(
                TEST_USER, TEST_PIN, TEST_IBAN, datetime.date(2026, 9, 1), datetime.date(2026, 11, 30))

    def test_other_error_without_9xxx_is_dialog_failure_with_codes(self):
        with self.assertRaises(BankDialogFailed) as caught:
            make_bank(enter_error=ValueError("Could not find system_id")).accounts(TEST_USER, TEST_PIN)
        self.assertEqual(caught.exception.codes, ["0010", "0020"])
        self.assertEqual(str(caught.exception), "")


def fetch_holdings(depot=TEST_DEPOT, **scenario):
    return make_bank(**scenario).holdings(TEST_USER, TEST_PIN, depot)


class HoldingsTests(unittest.TestCase):
    def test_two_parts_come_back_raw_in_order_from_one_dialog(self):
        result = fetch_holdings()
        self.assertTrue(result.depot_found)
        self.assertEqual(result.parts, (MT535_PART_1, MT535_PART_2))
        self.assertEqual(len(StubClient.instances), 1)
        self.assertEqual(StubClient.instances[0].holdings_calls, [TEST_DEPOT])
        self.assertEqual([f.code for f in result.order], ["3040", "0020"])
        self.assertEqual([(f.code, f.stage) for f in result.dialog], [("0010", "sync"), ("0020", "sync"), ("0100", "end")])

    def test_unknown_depot_number_is_not_found_without_hkwpd(self):
        result = fetch_holdings(depot=OTHER_DEPOT)
        self.assertFalse(result.depot_found)
        self.assertEqual(result.parts, ())
        self.assertEqual(StubClient.instances[0].holdings_calls, [])

    def test_an_iban_is_no_depot_number(self):
        # Gewählt wird über die Kontonummer; die Kontonummer des Girokontos ist kein Depot, die IBAN erst recht nicht.
        self.assertFalse(fetch_holdings(depot="DE02120300000000202051").depot_found)

    def test_library_failing_after_collecting_keeps_the_raw_parts(self):
        # python-fints dekodiert das MT535 als UTF-8 und parst es mit dem Miniparser, beides nach dem Sammeln.
        for name, error in (("Dekodieren", UnicodeDecodeError("utf-8", MT535_PART_1, 0, 1, "invalid " + TEST_ISIN)),
                            ("Miniparser", IndexError("list index out of range " + TEST_DEPOT))):
            with self.subTest(name):
                with self.assertLogs(LOGGER_NAME, level="WARNING") as logs:
                    result = fetch_holdings(wpd_error=error)
                self.assertTrue(result.depot_found)
                self.assertEqual(result.parts, (MT535_PART_1, MT535_PART_2))
                line = "\n".join(logs.output)
                self.assertIn("failure=" + type(error).__name__, line)
                self.assertIn("parts=2", line)
                for secret in (TEST_ISIN, TEST_DEPOT, TEST_PIN, TEST_USER):
                    self.assertNotIn(secret, line)

    def test_a_rejected_end_of_the_synchronisation_does_not_cost_the_collected_parts(self):
        # Abgelehnt ist nur das Ende eines anderen Dialogs. Ohne die Teile läse BB „Depot nicht gefunden“.
        rejected = FakeMessage(hirmg=[response("9800", "Dialog abgebrochen, erfundener Testtext.")])
        with self.assertLogs(LOGGER_NAME, level="WARNING"):
            result = fetch_holdings(sync_end=rejected, wpd_error=UnicodeDecodeError("utf-8", MT535_PART_1, 0, 1, "invalid"))
        self.assertTrue(result.depot_found)
        self.assertEqual(result.parts, (MT535_PART_1, MT535_PART_2))

    def test_a_missing_part_is_no_holdings(self):
        # Nach dem ersten Teil steht noch ein Aufsetzpunkt aus; ein Fehler dann heißt, dass ein Teil fehlt.
        with self.assertRaises(BankDialogFailed) as caught:
            fetch_holdings(wpd=(WPD_PART_1,), wpd_error=ValueError("kaputt"))
        self.assertIn("3040", caught.exception.codes)

    def test_a_missing_part_is_no_holdings_even_if_the_library_ends_normally(self):
        # Bug (Review zu banking-import-k8j3r): nach dem Aufsetzpunkt kam eine Antwort ohne HIWPD, python-fints endete ohne
        # Fehler, und der erste Teil galt als ganzer Bestand. BB hätte das Depot um den Rest zu niedrig geführt.
        with self.assertRaises(BankDialogFailed) as caught:
            fetch_holdings(wpd=(WPD_PART_1, WPD_EMPTY))
        self.assertIn("3040", caught.exception.codes)

    def test_a_broken_connection_after_collecting_is_still_a_transport_failure(self):
        with self.assertRaises(BankTimeout):
            fetch_holdings(wpd_fail_after=1, wpd_fail_error=wrapped(requests.ReadTimeout("read timed out")))
        with self.assertRaises(BankUnreachable):
            fetch_holdings(wpd_error=FinTSConnectionError("weg"))

    def test_a_rejected_hkwpd_returns_feedback_without_parts(self):
        # python-fints wirft je nach Code oder gibt eine leere Liste zurück.
        for scenario in ({"wpd_error": FinTSClientError("abgelehnt")}, {"positions": []}):
            with self.subTest(**scenario):
                result = fetch_holdings(wpd=(WPD_REJECTED,), **scenario)
                self.assertFalse(result.depot_found)
                self.assertEqual(result.parts, ())
                self.assertEqual([f.code for f in result.order], ["9210"])

    def test_a_rejection_after_all_parts_is_a_rejection_not_holdings(self):
        # Alle Teile sind da, aber die Bank lehnt ab (9xxx). Das gilt, ob python-fints dabei wirft oder nicht.
        for scenario in ({"wpd_error": FinTSClientError("abgelehnt")}, {}):
            with self.subTest(**scenario):
                with self.assertNoLogs(LOGGER_NAME, level="WARNING"):
                    result = fetch_holdings(wpd=(WPD_PART_1, WPD_PART_2_REJECTED), **scenario)
                self.assertFalse(result.depot_found)
                self.assertEqual(result.parts, ())
                self.assertEqual([f.code for f in result.order], ["3040", "9210"])

    def test_an_answer_without_a_document_is_found_without_parts(self):
        result = fetch_holdings(wpd=(WPD_EMPTY,), positions=[])
        self.assertTrue(result.depot_found)
        self.assertEqual(result.parts, ())

    def test_a_tan_demand_is_a_failed_dialog(self):
        # Ohne Konstruktor: der parst eine echte TAN-Anforderung, hier zählt nur der Typ.
        tan = NeedTANResponse.__new__(NeedTANResponse)
        with self.assertRaises(BankDialogFailed):
            fetch_holdings(wpd=(), positions=tan)

    def test_login_rejection_returns_dialog_feedback_without_parts(self):
        result = fetch_holdings(init=INIT_REJECTED, enter_error=FinTSClientPINError("PIN wrong?"))
        self.assertFalse(result.depot_found)
        self.assertEqual([f.code for f in result.dialog], ["9800", "9942"])
        self.assertEqual(len(StubClient.instances), 1)

    def test_rejection_only_at_dialog_end_keeps_the_parts(self):
        result = fetch_holdings(end=END_REJECTED, exit_error=FinTSClientPINError("PIN wrong?"))
        self.assertTrue(result.depot_found)
        self.assertEqual(result.parts, (MT535_PART_1, MT535_PART_2))


class FeedbackRecorderTests(unittest.TestCase):
    def test_dialog_and_order_level_are_separated_and_a_message_counts_once(self):
        recorder = FeedbackRecorder()
        recorder.record(INIT_OK, internal_send=True, stage="init")
        recorder.record(INIT_OK, internal_send=True, stage="end")
        recorder.record(CAZ_PARTIAL, internal_send=False, stage="init")
        self.assertEqual(recorder.dialog, [Feedback("0010", "Nachricht entgegengenommen.", "init"),
                                           Feedback("0020", "Dialoginitialisierung erfolgreich.", "init")])
        self.assertEqual([(f.code, f.stage) for f in recorder.order], [("3010", None), ("3997", None)])
        self.assertFalse(recorder.rejected())


def sent_dialog(*segments):
    """Dialog wie in python-fints, dessen letzte gesendete Nachricht diese Segmente trägt."""
    sent = {1: SegmentSequence([HKEND1("0")]), 2: SegmentSequence(list(segments))}
    return SimpleNamespace(open=True, messages={MessageDirection.FROM_CUSTOMER: sent})


class BalanceSectionTests(unittest.TestCase):
    def test_order_feedback_for_hksal_is_kept_apart_and_is_no_rejection(self):
        recorder = FeedbackRecorder()
        with recorder.balance_section():
            recorder.record(SAL_REJECTED, internal_send=False)
        recorder.record(END_OK, internal_send=True, stage="end")
        self.assertEqual(recorder.order, [])
        self.assertEqual([f.code for f in recorder.balance_feedback], ["9210"])
        self.assertEqual([f.code for f in recorder.dialog], ["0100"])
        self.assertFalse(recorder.rejected())
        self.assertEqual(recorder.codes(), ["0100"])

    def test_after_the_section_order_feedback_counts_again(self):
        # Sichert nur das Verhalten des Kontextmanagers (`finally`); `_fetch_balance` fängt jede Exception selbst.
        recorder = FeedbackRecorder()
        with self.assertRaises(FinTSClientError):
            with recorder.balance_section():
                raise FinTSClientError("abgelehnt")
        recorder.record(CAZ_PARTIAL, internal_send=False)
        self.assertEqual([f.code for f in recorder.order], ["3010", "3997"])


class HoldingsSectionTests(unittest.TestCase):
    """Der Haken für das rohe MT535 an echten Segmenten von python-fints."""

    @staticmethod
    def _message(code, *parts):
        return SegmentSequence([HIRMS2(responses=[Response(code=code, text="erfunden")])]
                               + [HIWPD6(holdings=part) for part in parts])

    def test_hiwpd_is_collected_only_inside_the_section_and_only_from_order_answers(self):
        recorder = FeedbackRecorder()
        recorder.record(self._message("0020", b"vorher"), internal_send=False)
        with recorder.holdings_section():
            recorder.record(self._message("0020", b"dialog"), internal_send=True)
            first = self._message("3040", MT535_PART_1)
            recorder.record(first, internal_send=False)
            recorder.record(first, internal_send=False)
            self.assertFalse(recorder.holdings_complete)
            recorder.record(self._message("0020", MT535_PART_2), internal_send=False)
        recorder.record(self._message("0020", b"nachher"), internal_send=False)
        self.assertEqual(recorder.holdings_parts, [MT535_PART_1, MT535_PART_2])
        self.assertTrue(recorder.holdings_complete)

    def test_an_answer_without_hiwpd_leaves_completeness_unchanged(self):
        # Nach einem Teil mit Aufsetzpunkt steht noch etwas aus; eine Antwort ohne HIWPD ändert daran nichts.
        recorder = FeedbackRecorder()
        with recorder.holdings_section():
            recorder.record(self._message("3040", MT535_PART_1), internal_send=False)
            recorder.record(self._message("0020"), internal_send=False)
        self.assertEqual(recorder.holdings_parts, [MT535_PART_1])
        self.assertFalse(recorder.holdings_complete)

    def test_the_recording_client_hands_hiwpd_to_the_recorder(self):
        recorder = FeedbackRecorder()
        client = RecordingPinTanClient(bank_identifier=bank.ING_BLZ, user_id=TEST_USER, pin=TEST_PIN,
                                       server=bank.ING_URL, product_id=TEST_PRODUCT_ID, recorder=recorder)
        with recorder.holdings_section():
            client.process_response_message(sent_dialog(), self._message("0020", MT535_PART_1), internal_send=False)
        self.assertEqual(recorder.holdings_parts, [MT535_PART_1])


class RecordingClientTests(unittest.TestCase):
    def _client(self, recorder):
        return RecordingPinTanClient(bank_identifier=bank.ING_BLZ, user_id=TEST_USER, pin=TEST_PIN,
                                     server=bank.ING_URL, product_id=TEST_PRODUCT_ID, recorder=recorder)

    def test_feedback_is_recorded_before_python_fints_raises_on_9942(self):
        recorder = FeedbackRecorder()
        with self.assertRaises(FinTSClientPINError):
            self._client(recorder).process_response_message(
                sent_dialog(HKSYN3(SynchronizationMode.NEW_SYSTEM_ID)), INIT_REJECTED, internal_send=True)
        self.assertEqual([(f.code, f.stage) for f in recorder.dialog], [("9800", "sync"), ("9942", "sync")])
        self.assertTrue(recorder.rejected())

    def test_dialog_feedback_gets_the_stage_of_the_last_sent_message(self):
        cases = (
            (sent_dialog(HKSYN3(SynchronizationMode.NEW_SYSTEM_ID)), "sync"),
            (sent_dialog(HKEND1("4711")), "end"),
            (sent_dialog(), "init"),
            (SimpleNamespace(open=True), "init"),
        )
        for dialog, stage in cases:
            with self.subTest(stage=stage):
                recorder = FeedbackRecorder()
                self._client(recorder).process_response_message(dialog, INIT_OK, internal_send=True)
                self.assertEqual({f.stage for f in recorder.dialog}, {stage})

    def test_requests_get_a_timeout(self):
        client = self._client(FeedbackRecorder())
        seen = {}

        class Adapter:
            def send(self, request, **kwargs):
                seen.update(kwargs)
                raise OSError("kein Netz im Test")

            def close(self):
                pass

        client.connection.session.mount("https://", Adapter())
        with self.assertRaises(OSError):
            client.connection.session.post(bank.ING_URL, data=b"")
        # 10 Sekunden für den Verbindungsaufbau, 60 je Lesevorgang.
        self.assertEqual(seen.get("timeout"), (10, 60))


if __name__ == "__main__":
    unittest.main()
