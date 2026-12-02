"""Gemeinsame Testhilfen: Fake-Bank, Fake-Fabrik und ein Sidecar auf einem freien Port.

Alle Werte sind erfunden. Kein Test spricht mit einer echten Bank.
"""

import base64
import http.client
import json
import os
import threading
import urllib.error
import urllib.request

import app
from contract import Account, AccountsResult, Feedback, StatementsResult

HERE = os.path.dirname(os.path.abspath(__file__))
CONTRACT_DIR = os.path.join(os.path.dirname(HERE), "contract")

TEST_USER = "testkennung-4711"
TEST_PIN = "Test?Pin+4:2'@x"
TEST_PRODUCT_ID = "TESTPRODUKT0815XYZ"
TEST_IBAN = "DE02120300000000202051"
SECOND_IBAN = "DE02100100109307118603"

DIALOG_OK = (
    Feedback("0010", "Nachricht entgegengenommen.", "init"),
    Feedback("0020", "Dialoginitialisierung erfolgreich.", "init"),
    Feedback("0100", "Dialog beendet.", "end"),
)
# Der Sidecar speichert keine Kundensystem-ID, die Anmeldung scheitert deshalb schon beim Aufbau mit Synchronisierung.
REJECTED_9942 = (
    Feedback("9800", "Dialog abgebrochen.", "sync"),
    Feedback("9942", "Log-in fehlgeschlagen. 3 Fehlversuche führen zur Sperrung.", "sync"),
)


def camt_document() -> bytes:
    with open(os.path.join(HERE, "fixtures", "camt-beispiel.xml"), "rb") as handle:
        return handle.read()


def load_contract(name: str):
    with open(os.path.join(CONTRACT_DIR, name), encoding="utf-8") as handle:
        return json.load(handle)


def two_accounts() -> tuple[Account, ...]:
    return (
        Account(TEST_IBAN, "0000202051", "Girokonto", ("HKCAZ", "HKKAZ", "HKSAL", "HKSPA")),
        Account(SECOND_IBAN, "9307118603", "Extra-Konto", ("HKCAZ", "HKKAZ", "HKSAL")),
    )


class FakeBank:
    """Zählt Anmeldungen. Ein Aufruf von `accounts` oder `statements` ist eine Anmeldung."""

    def __init__(self, accounts_result=None, statements_result=None, error=None, release=None, entered=None):
        self.accounts_result = accounts_result or AccountsResult(dialog=DIALOG_OK, order=(), accounts=two_accounts())
        self.statements_result = statements_result or StatementsResult(
            dialog=DIALOG_OK, order=(Feedback("0020", "Auftrag ausgeführt."),), account_found=True,
            documents=(camt_document(),),
        )
        self.error = error
        self.release = release
        self.entered = entered
        self.logins = 0
        self.calls = []

    def _login(self, call):
        self.logins += 1
        self.calls.append(call)
        if self.entered is not None:
            self.entered.set()
        if self.release is not None:
            self.release.wait(10)
        if self.error is not None:
            raise self.error

    def accounts(self, user_id, pin):
        self._login(("accounts", user_id, pin))
        return self.accounts_result

    def statements(self, user_id, pin, iban, date_from, date_to):
        self._login(("statements", user_id, pin, iban, date_from, date_to))
        return self.statements_result


class FakeFactory:
    """Fabrik wie `bank.make_ing_bank`, merkt sich URL, BLZ und Produktnummer jedes Aufrufs."""

    def __init__(self, bank: FakeBank | None = None):
        self.bank = bank or FakeBank()
        self.calls = []

    def __call__(self, url, blz, product_id):
        self.calls.append({"url": url, "blz": blz, "product_id": product_id})
        return self.bank


class RunningSidecar:
    """Startet den Sidecar auf 127.0.0.1 mit freiem Port in einem Thread."""

    def __init__(self, factory, product_id=TEST_PRODUCT_ID):
        self.server = app.build_server(product_id, factory, host="127.0.0.1", port=0)
        self.thread = threading.Thread(target=self.server.serve_forever, kwargs={"poll_interval": 0.05}, daemon=True)

    def __enter__(self):
        self.thread.start()
        return self

    def __exit__(self, *exc):
        self.server.shutdown()
        self.server.server_close()

    @property
    def base(self) -> str:
        host, port = self.server.server_address[:2]
        return f"http://{host}:{port}"

    def request(self, method: str, path: str, body=None, raw: bytes | None = None, timeout=10):
        data = raw if raw is not None else (None if body is None else json.dumps(body).encode("utf-8"))
        req = urllib.request.Request(self.base + path, data=data, method=method)
        if data is not None:
            req.add_header("Content-Type", "application/json")
        try:
            with urllib.request.urlopen(req, timeout=timeout) as response:
                return response.status, response.read().decode("utf-8")
        except urllib.error.HTTPError as error:
            return error.code, error.read().decode("utf-8")

    def post(self, path, body=None, raw=None):
        status, text = self.request("POST", path, body=body, raw=raw)
        return status, json.loads(text), text

    def get(self, path):
        status, text = self.request("GET", path)
        return status, json.loads(text), text

    def post_with_length(self, path: str, content_length: str, raw: bytes = b""):
        """POST mit frei gesetztem Content-Length-Kopf, den urllib sonst selbst berechnet."""
        host, port = self.server.server_address[:2]
        connection = http.client.HTTPConnection(host, port, timeout=10)
        try:
            connection.putrequest("POST", path)
            connection.putheader("Content-Type", "application/json")
            connection.putheader("Content-Length", content_length)
            connection.endheaders()
            if raw:
                connection.send(raw)
            response = connection.getresponse()
            text = response.read().decode("utf-8")
            return response.status, json.loads(text), text
        finally:
            connection.close()


def accounts_body(**overrides):
    body = {"userId": TEST_USER, "pin": TEST_PIN}
    body.update(overrides)
    return body


def statements_body(**overrides):
    body = {"userId": TEST_USER, "pin": TEST_PIN, "iban": TEST_IBAN, "from": "2026-09-01", "to": "2026-11-30"}
    body.update(overrides)
    return body


def b64decode(text: str) -> bytes:
    return base64.b64decode(text.encode("ascii"), validate=True)
