"""Der Weg der ING auf der Leitung (ADR 0126 Punkt 9): was der Sidecar der ING schickt, bleibt Byte für Byte gleich.

`fixtures/ing-nachrichten.txt` ist mit dem Stand vor der Consorsbank aufgezeichnet (Commit 27fad881), Uhr und Zufall der
Signatur sind fest. Eine Abweichung hier heißt: die ING bekommt etwas anderes als bisher.
"""

import datetime
import unittest

import app
from tests.helpers import MT535_PART_1, MT535_PART_2, TEST_DEPOT, TEST_IBAN, TEST_PIN, TEST_PRODUCT_ID, TEST_USER, camt_document
from tests.wire import WireBank, fixture_text, frozen_signature, ing_answer, readable


def run_ing():
    """Je Endpunkt ein Aufruf gegen die erfundene ING. Zurück kommen die Ergebnisse und die gesendeten Nachrichten."""
    calls = {
        "accounts": lambda ing: ing.accounts(TEST_USER, TEST_PIN),
        "statements": lambda ing: ing.statements(
            TEST_USER, TEST_PIN, TEST_IBAN, datetime.date(2026, 9, 1), datetime.date(2026, 11, 30)),
        "holdings": lambda ing: ing.holdings(TEST_USER, TEST_PIN, TEST_DEPOT),
    }
    results, sent, urls = {}, [], set()
    for name, call in calls.items():
        wire = WireBank(ing_answer)
        with frozen_signature(), wire.connected():
            results[name] = call(app.make_bank("ing", TEST_PRODUCT_ID))
        urls.update(wire.urls)
        for index, raw in enumerate(wire.sent, start=1):
            sent.append(f"== {name} {index}\n{readable(raw)}\n")
    return results, "\n".join(sent), urls


class IngWireTests(unittest.TestCase):
    maxDiff = None

    def test_the_messages_to_the_ing_are_the_ones_from_before_consors(self):
        results, sent, urls = run_ing()
        # Die Aufrufe sind gelungen, sonst verglichen wir abgebrochene Dialoge.
        self.assertEqual([(a.account_number, a.operations) for a in results["accounts"].accounts],
                         [("0000202051", ("HKCAZ", "HKSAL")), (TEST_DEPOT, ("HKWPD",))])
        self.assertEqual(results["statements"].documents, (camt_document(),))
        self.assertIsNotNone(results["statements"].balance)
        self.assertEqual(results["holdings"].parts, (MT535_PART_1, MT535_PART_2))
        self.assertEqual(urls, {"https://fints.ing.de/fints/"})
        self.assertEqual(sent, fixture_text("ing-nachrichten.txt"))


if __name__ == "__main__":
    unittest.main()
