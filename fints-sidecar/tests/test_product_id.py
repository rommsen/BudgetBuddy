"""Produktnummer fehlt (Kriterium 5)."""

import unittest

import app
import bank
from consors import ConsorsBank
from tests.helpers import FakeFactory, RunningSidecar, accounts_body, load_contract, statements_body


class ProductIdMissingTests(unittest.TestCase):
    def test_bank_endpoints_answer_503_and_factory_is_never_called(self):
        factory = FakeFactory()
        with RunningSidecar(factory, product_id=None) as sidecar:
            for path, body in (("/v1/accounts", accounts_body()), ("/v1/statements", statements_body())):
                with self.subTest(path=path):
                    status, response, _ = sidecar.post(path, body)
                    self.assertEqual(status, 503)
                    self.assertEqual(response, load_contract("error-503.json"))
        self.assertEqual(factory.calls, [])
        self.assertEqual(factory.bank.logins, 0)

    def test_health_reports_missing_product_id_without_a_value(self):
        with RunningSidecar(FakeFactory(), product_id=None) as sidecar:
            status, body, _ = sidecar.get("/health")
        self.assertEqual(status, 503)
        self.assertEqual(body, load_contract("health-503.json"))

    def test_health_is_ok_with_product_id_and_does_not_touch_the_bank(self):
        factory = FakeFactory()
        with RunningSidecar(factory) as sidecar:
            status, body, text = sidecar.get("/health")
        self.assertEqual((status, body), (200, load_contract("health-ok.json")))
        self.assertNotIn("TESTPRODUKT", text)
        self.assertEqual(factory.calls, [])

    def test_product_id_is_read_from_the_environment_and_blank_counts_as_missing(self):
        self.assertIsNone(app.read_product_id({}))
        self.assertIsNone(app.read_product_id({"FINTS_PRODUCT_ID": ""}))
        self.assertIsNone(app.read_product_id({"FINTS_PRODUCT_ID": "   "}))
        self.assertEqual(app.read_product_id({"FINTS_PRODUCT_ID": "TESTPRODUKT0815XYZ"}), "TESTPRODUKT0815XYZ")

    def test_adapter_refuses_to_run_without_product_id(self):
        for missing in (None, ""):
            with self.subTest(missing=missing), self.assertRaises(ValueError):
                bank.FintsBank(url=bank.ING_URL, blz=bank.ING_BLZ, product_id=missing)
            with self.subTest(consors=missing), self.assertRaises(ValueError):
                ConsorsBank(missing)


if __name__ == "__main__":
    unittest.main()
