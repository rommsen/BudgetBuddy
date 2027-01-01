"""Die Consorsbank über python-fints (ADR 0126), gegen eine nachgestellte Bank auf der Leitung.

Was die Bank antwortet, stammt aus dem Live-Befund (README `banking-import`). Nicht gemessen und nur nach Literatur
nachgestellt ist die Antwort auf eine falsche TAN (9941).
"""

import unittest

import requests

import app
from bank import BankDialogFailed, BankTimeout, BankUnreachable
from logsetup import LOGGER_NAME
from consors import ConsorsBank
from tests.helpers import (
    MT535_PART_1, OTHER_DEPOT, TEST_DEPOT, TEST_IBAN, TEST_PIN, TEST_PRODUCT_ID, TEST_TAN, TEST_USER, RunningSidecar,
    accounts_body, holdings_body, load_contract,
)
from tests.wire import SYSTEM_ID, Consors, WireBank, message_name

# Je Aufruf: Bankparameter anonym, Synchronisierung, dann der Dialog mit den Daten.
BEFORE_LOGIN = ["anonym", "HKEND", "HKSYN", "HKEND"]


class ConsorsTestCase(unittest.TestCase):
    def call(self, answer, operation):
        """Ein Aufruf gegen die nachgestellte Bank; `self.wire` hält danach alles Gesendete."""
        self.wire = WireBank(answer)
        with self.wire.connected():
            return operation(ConsorsBank(TEST_PRODUCT_ID))

    def accounts(self, answer, tan=None):
        return self.call(answer, lambda consors: consors.accounts(TEST_USER, TEST_PIN, tan))

    def holdings(self, answer, tan=None, depot=TEST_DEPOT):
        return self.call(answer, lambda consors: consors.holdings(TEST_USER, TEST_PIN, depot, tan))

    def sent(self):
        return [message_name(request) for request in self.wire.requests()]

    def tans_sent(self):
        """Die TAN jeder gesendeten Nachricht, die eine trägt."""
        signatures = (request.find_segment_first("HNSHA") for request in self.wire.requests())
        return [str(s.user_defined_signature.tan) for s in signatures if s is not None and s.user_defined_signature.tan]


class WithoutTanTests(ConsorsTestCase):
    def test_accounts_come_from_the_upd_with_the_depot_that_has_no_iban(self):
        # `operations` trug früher je Konto auch "None": python-fints füllt die Liste mit leeren Einträgen auf.
        result = self.accounts(Consors(login="3076"))
        self.assertEqual([(a.iban, a.account_number, a.product_name, a.operations) for a in result.accounts],
                         [(TEST_IBAN, "0000202051", "Verrechnungskonto", ("HKKAZ", "HKSAL")),
                          (None, TEST_DEPOT, "Depot", ("HKWPD",)),
                          (None, OTHER_DEPOT, "Tagesgeld", ("HKSAL",))])
        self.assertFalse(result.tan_required)
        self.assertEqual(self.sent(), BEFORE_LOGIN + ["HKIDN", "HKEND"])
        self.assertEqual(set(self.wire.urls), {"https://brokerage-hbci.consorsbank.de/hbci"})

    def test_holdings_come_with_hkwpd_6_and_without_hktan(self):
        result = self.holdings(Consors(login="3076"))
        self.assertTrue(result.depot_found)
        self.assertEqual(result.parts, (MT535_PART_1,))
        self.assertEqual(self.sent(), BEFORE_LOGIN + ["HKIDN", "HKWPD", "HKEND"])
        request = self.wire.requests()[5]
        self.assertEqual(request.find_segment_first("HKWPD").header.version, 6)
        account = request.find_segment_first("HKWPD").account
        self.assertEqual((account.account_number, account.bank_identifier.country_identifier,
                          account.bank_identifier.bank_code), (TEST_DEPOT, "280", "76030080"))
        self.assertIsNone(request.find_segment_first("HKTAN"))
        self.assertEqual([f.code for f in result.order], ["0010", "0020"])

    def test_an_answer_without_a_document_is_found_without_parts(self):
        result = self.holdings(Consors(holdings="0020"))
        self.assertTrue(result.depot_found)
        self.assertEqual(result.parts, ())

    def test_a_number_without_hkwpd_is_no_depot(self):
        for number in (OTHER_DEPOT, "4711"):
            with self.subTest(number=number):
                result = self.holdings(Consors(login="3076"), depot=number)
                self.assertFalse(result.depot_found)
                self.assertNotIn("HKWPD", self.sent())

    def test_a_tan_the_bank_does_not_ask_for_is_never_sent(self):
        result = self.holdings(Consors(login="3076"), tan=TEST_TAN)
        self.assertEqual(result.parts, (MT535_PART_1,))
        self.assertEqual(self.tans_sent(), [])
        self.assertNotIn("HKTAN:2", self.sent())


class LoginMessageTests(ConsorsTestCase):
    def test_every_call_synchronises_and_uses_the_new_system_id_only_in_its_own_messages(self):
        for _ in range(2):
            self.accounts(Consors(login="3076"))
            identifications = [r.find_segment_first("HKIDN") for r in self.wire.requests() if r.find_segment_first("HKIDN")]
            # Anonym und Synchronisierung ohne Kundensystem-ID, der Login mit der neuen.
            self.assertEqual([str(i.system_id) for i in identifications], ["0", "0", SYSTEM_ID])

    def test_the_signature_header_and_the_encryption_header_both_say_pin_2_in_the_working_dialog(self):
        # python-fints 5.0.1 schreibt dort PIN:2 in HNVSK, aber PIN:1 in HNSHK. Die Bank lehnt das mit 9010 und 9800 ab.
        self.holdings(Consors(login="0030"), tan=TEST_TAN)
        versions = {}
        for request in self.wire.requests():
            headers = [request.find_segment_first(name) for name in ("HNVSK", "HNSHK")]
            if None not in headers:
                versions.setdefault(message_name(request), []).append(
                    tuple(int(h.security_profile.security_method_version) for h in headers))
        # Die Synchronisierung läuft im Einschritt-Verfahren 999, dort ist PIN:1 richtig. Ihr HKEND trägt es auch.
        self.assertEqual(versions, {"HKSYN": [(1, 1)], "HKIDN": [(2, 2)], "HKTAN:2": [(2, 2)], "HKWPD": [(2, 2)],
                                    "HKEND": [(1, 1), (2, 2)]})

    def test_the_login_uses_method_901_with_hktan_for_the_login(self):
        self.accounts(Consors(login="3076"))
        login = self.wire.requests()[4]
        self.assertEqual(login.find_segment_first("HKIDN").bank_identifier.bank_code, "76030080")
        self.assertEqual(login.find_segment_first("HNSHK").security_function, "901")
        self.assertEqual((login.find_segment_first("HKTAN").tan_process, login.find_segment_first("HKTAN").segment_type),
                         ("4", "HKIDN"))

    def test_without_method_901_there_is_no_login(self):
        for methods in ("900", "999"):
            with self.subTest(methods=methods):
                with self.assertRaises(BankDialogFailed) as caught:
                    self.accounts(Consors(methods=methods))
                self.assertIn("3920", caught.exception.codes)
                self.assertEqual(self.sent(), BEFORE_LOGIN)


class TanTests(ConsorsTestCase):
    def test_a_demanded_tan_ends_the_dialog_and_asks_for_it(self):
        # Die Bank meldet die 0030 an HKIDN, andere Banken an HKTAN. Beides zählt.
        for at in ("HKIDN", "HKTAN"):
            for name, call in (("accounts", self.accounts), ("holdings", self.holdings)):
                with self.subTest(at=at, call=name):
                    result = call(Consors(login="0030", at=at))
                    self.assertTrue(result.tan_required)
                    self.assertEqual(self.sent(), BEFORE_LOGIN + ["HKIDN", "HKEND"])
                    self.assertEqual([(f.code, f.stage) for f in result.dialog][-3:],
                                     [("0010", "init"), ("0030", "init"), ("0100", "end")])

    def test_with_a_tan_the_data_comes_in_the_same_dialog(self):
        for at in ("HKIDN", "HKTAN"):
            with self.subTest(at=at):
                accounts = self.accounts(Consors(login="0030", at=at), tan=TEST_TAN)
                self.assertEqual(self.sent(), BEFORE_LOGIN + ["HKIDN", "HKTAN:2", "HKEND"])
                self.assertIn(TEST_DEPOT, [a.account_number for a in accounts.accounts])
                self.assertFalse(accounts.tan_required)

                holdings = self.holdings(Consors(login="0030", at=at), tan=TEST_TAN)
                self.assertEqual(self.sent(), BEFORE_LOGIN + ["HKIDN", "HKTAN:2", "HKWPD", "HKEND"])
                self.assertEqual(holdings.parts, (MT535_PART_1,))
                self.assertFalse(holdings.tan_required)
                self.assertEqual(self.tans_sent(), [TEST_TAN])
                self.assertEqual([(f.code, f.stage) for f in holdings.dialog][-3:],
                                 [("0010", "tan"), ("0020", "tan"), ("0100", "end")])
                self.assertEqual([f.code for f in holdings.order], ["0010", "0020"])

    def test_the_tan_answers_the_task_of_the_login(self):
        self.accounts(Consors(login="0030"), tan=TEST_TAN)
        self.assertEqual(self.wire.requests()[5].find_segment_first("HKTAN").task_reference, "TESTREFERENZ")

    def test_a_rejected_tan_asks_for_another_one_and_is_sent_once(self):
        for code in ("9941", "9800"):
            with self.subTest(code=code):
                result = self.holdings(Consors(login="0030", tan=code), tan=TEST_TAN)
                self.assertTrue(result.tan_required)
                self.assertIn((code, "tan"), [(f.code, f.stage) for f in result.dialog])
                self.assertEqual(self.tans_sent(), [TEST_TAN])
                self.assertNotIn("HKWPD", self.sent())
        # Nach einer 9800 ist der Dialog bei der Bank schon zu Ende, ein HKEND ginge ins Leere.
        self.assertEqual(self.sent()[-1], "HKTAN:2")

    def test_a_second_demand_after_the_tan_is_not_answered(self):
        result = self.accounts(Consors(login="0030", tan="0030"), tan=TEST_TAN)
        self.assertTrue(result.tan_required)
        self.assertEqual(self.tans_sent(), [TEST_TAN])

    def test_a_rejected_pin_is_no_missing_tan(self):
        # Beim Dialogaufbau und, falls die Bank die PIN erst mit der TAN prüft, in der Antwort darauf.
        for name, answer, stage in (("Aufbau", Consors(pin_ok=False), "sync"),
                                    ("mit der TAN", Consors(login="0030", tan="9942"), "tan")):
            with self.subTest(name):
                result = self.accounts(answer, tan=TEST_TAN)
                self.assertFalse(result.tan_required)
                self.assertEqual(result.accounts, ())
                self.assertIn(("9942", stage), [(f.code, f.stage) for f in result.dialog])
                self.assertNotEqual(self.sent()[-1], "HKEND")

    def test_an_app_approval_asks_for_a_tan_but_never_waits(self):
        # 3955 (Freigabe in der App) kam nie. Ohne TAN fragt BB danach nicht mehr von selbst an, mit TAN gibt es nichts,
        # worauf sie passt.
        result = self.accounts(Consors(login="3955"))
        self.assertTrue(result.tan_required)
        self.assertEqual(self.sent(), BEFORE_LOGIN + ["HKIDN", "HKEND"])
        with self.assertRaises(BankDialogFailed) as caught:
            self.accounts(Consors(login="3955"), tan=TEST_TAN)
        self.assertIn("3955", caught.exception.codes)
        self.assertEqual(self.tans_sent(), [])
        self.assertEqual(self.sent()[-1], "HKEND")


class FailureTests(ConsorsTestCase):
    def test_a_login_rejected_by_another_code_stops_there(self):
        for code in ("9010", "9210"):
            with self.subTest(code=code):
                result = self.holdings(Consors(login=code), tan=TEST_TAN)
                self.assertFalse(result.tan_required)
                self.assertFalse(result.depot_found)
                self.assertIn((code, "init"), [(f.code, f.stage) for f in result.dialog])
                self.assertEqual(self.sent(), BEFORE_LOGIN + ["HKIDN"])

    def test_a_rejected_holdings_order_is_no_empty_depot(self):
        # python-fints wirft bei 9210 nicht und lieferte ein gefundenes Depot ohne Bestand.
        result = self.holdings(Consors(holdings="9210"))
        self.assertFalse(result.depot_found)
        self.assertEqual(result.parts, ())
        self.assertIn("9210", [f.code for f in result.order])

    def test_a_tan_demanded_for_the_holdings_is_no_empty_depot(self):
        with self.assertRaises(BankDialogFailed) as caught:
            self.holdings(Consors(holdings="0030"))
        self.assertIn("0030", caught.exception.codes)

    def test_a_rejected_dialog_end_keeps_the_data(self):
        # Auf 9010 und 9942 wirft python-fints, auf 9800 nicht.
        for code in ("9800", "9010", "9942"):
            with self.subTest(code=code):
                accounts = self.accounts(Consors(data_end=code))
                self.assertEqual(len(accounts.accounts), 3)
                self.assertIn((code, "end"), [(f.code, f.stage) for f in accounts.dialog])
                holdings = self.holdings(Consors(data_end=code))
                self.assertTrue(holdings.depot_found)
                self.assertEqual(holdings.parts, (MT535_PART_1,))

    def test_a_connection_lost_at_the_dialog_end_keeps_the_data(self):
        # Alles ist da, nur das Abmelden scheitert. Ein Fehler kostete Roman eine neue TAN.
        for error in (requests.ReadTimeout("read timed out " + TEST_PIN), ConnectionError("weg " + TEST_TAN)):
            for name, call in (("accounts", self.accounts), ("holdings", self.holdings)):
                def breaks_at_the_last_end(request):
                    if message_name(request) == "HKEND" and self.tans_sent():
                        raise error
                    return Consors(login="0030")(request)

                with self.subTest(error=type(error).__name__, call=name):
                    with self.assertLogs(LOGGER_NAME, level="WARNING") as logs:
                        result = call(breaks_at_the_last_end, tan=TEST_TAN)
                    self.assertFalse(result.tan_required)
                    self.assertTrue(result.accounts if name == "accounts" else result.parts)
                    for secret in (TEST_PIN, TEST_TAN, TEST_USER, TEST_DEPOT):
                        self.assertNotIn(secret, "\n".join(logs.output))

    def test_a_rejected_end_of_the_anonymous_dialog_keeps_the_bank_parameters(self):
        def rejects_the_first_end(request):
            if len(self.wire.sent) == 2:
                return [b"HIRMG:%d:2+9800::Erfundener Testtext.'"]
            return Consors()(request)

        self.assertTrue(self.accounts(rejects_the_first_end).accounts)

    def test_a_rejected_end_of_the_synchronisation_leaves_the_login_alone(self):
        # Die Synchronisierung ist ein eigener Dialog. Zählte die Ablehnung seines Endes als abgelehnter Login, läse BB
        # eine leere Kontenliste oder ein unbekanntes Depot als Erfolg.
        cases = ((Consors(login="3076", sync_end="9800"), None, False, ["HKIDN", "HKWPD", "HKEND"]),
                 (Consors(login="0030", sync_end="9800"), None, True, ["HKIDN", "HKEND"]),
                 (Consors(login="0030", sync_end="9800"), TEST_TAN, False, ["HKIDN", "HKTAN:2", "HKWPD", "HKEND"]))
        for answer, tan, tan_required, sent in cases:
            with self.subTest(login=answer.login, tan=tan):
                result = self.holdings(answer, tan=tan)
                self.assertIn(("9800", "end"), [(f.code, f.stage) for f in result.dialog])
                self.assertEqual(result.tan_required, tan_required)
                self.assertEqual(result.parts, () if tan_required else (MT535_PART_1,))
                self.assertEqual(self.sent(), BEFORE_LOGIN + sent)

    def test_a_dialog_that_breaks_after_only_a_rejected_end_is_no_empty_answer(self):
        # Auf eine 9010 wirft python-fints schon in der Synchronisierung, der Login geht nie raus.
        for name, call in (("accounts", self.accounts), ("holdings", self.holdings)):
            with self.subTest(call=name):
                with self.assertRaises(BankDialogFailed) as caught:
                    call(Consors(sync_end="9010"))
                self.assertIn("9010", caught.exception.codes)
                self.assertEqual(self.sent(), BEFORE_LOGIN)

    def test_the_demand_for_a_tan_survives_a_broken_dialog_end(self):
        # Ohne diese Regel hielte BB die Bank für nicht erreichbar und fragte im nächsten Lauf wieder an.
        def breaks_at_the_last_end(request):
            if len(self.wire.sent) == 6:
                raise ConnectionError("weg")
            return Consors(login="0030")(request)

        self.assertTrue(self.accounts(breaks_at_the_last_end).tan_required)

    def test_trouble_before_the_login_is_no_rejected_and_no_unclear_login(self):
        # Der anonyme Dialog trägt weder Kennung noch PIN. Eine Ablehnung dort sperrt nichts, ein Timeout lässt nichts offen.
        with self.assertRaises(BankUnreachable):
            self.accounts(Consors(fail=("anonym",)))
        with self.assertRaises(BankDialogFailed) as caught:
            self.accounts(Consors(anonymous_ok=False))
        self.assertIn("9800", caught.exception.codes)
        self.assertNotIn("HKSYN", self.sent())

    def test_a_timeout_after_the_login_or_the_tan_leaves_it_open(self):
        for message in ("HKSYN", "HKIDN", "HKTAN:2", "HKWPD"):
            with self.subTest(message=message):
                with self.assertRaises(BankTimeout):
                    self.holdings(Consors(login="0030", fail=(message,)), tan=TEST_TAN)
                self.assertLessEqual(len(self.tans_sent()), 1)


class ContractTests(unittest.TestCase):
    """Von der HTTP-Anfrage bis zur nachgestellten Bank: die Antworten, an denen BB Consors unterscheidet."""

    def post(self, path, answer, body):
        with WireBank(answer).connected(), RunningSidecar(app.make_bank) as sidecar:
            status, response, _ = sidecar.post(path, body)
        self.assertEqual(status, 200)
        return response

    def test_each_consors_answer_matches_its_contract_file(self):
        tan = {"bank": "consors", "tan": TEST_TAN}
        cases = (
            ("consors-accounts-ok.json", "/v1/accounts", Consors(login="0030"), accounts_body(**tan)),
            ("consors-tan-noetig.json", "/v1/accounts", Consors(login="0030"), accounts_body(bank="consors")),
            ("consors-tan-noetig.json", "/v1/holdings", Consors(login="0030"), holdings_body(bank="consors")),
            ("consors-tan-abgelehnt.json", "/v1/accounts", Consors(login="0030", tan="9941"), accounts_body(**tan)),
            ("consors-tan-abgelehnt.json", "/v1/holdings", Consors(login="0030", tan="9941"), holdings_body(**tan)),
        )
        for name, path, answer, body in cases:
            with self.subTest(name, path=path):
                self.assertEqual(self.post(path, answer, body), load_contract(name))


if __name__ == "__main__":
    unittest.main()
