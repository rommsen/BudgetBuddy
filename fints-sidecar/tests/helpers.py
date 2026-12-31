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
from contract import Account, AccountsResult, Feedback, HoldingsResult, StatementsResult

HERE = os.path.dirname(os.path.abspath(__file__))
CONTRACT_DIR = os.path.join(os.path.dirname(HERE), "contract")

TEST_USER = "testkennung-4711"
TEST_PIN = "Test?Pin+4:2'@x"
TEST_TAN = "70815429"
TEST_PRODUCT_ID = "TESTPRODUKT0815XYZ"
TEST_IBAN = "DE02120300000000202051"
SECOND_IBAN = "DE02100100109307118603"
TEST_DEPOT = "9900012345"
OTHER_DEPOT = "9900054321"
TEST_ISIN = "XX0000000010"
SECOND_ISIN = "XX0000000028"
# Erfundene ISINs mit gültiger Prüfziffer (das Länderkürzel XX gibt es nicht). Erfundenes MT535 in zwei Teilen (zwei
# Aufsetzpunkte), Latin-1 wie in FinTS. Das Ä im Namen ist kein gültiges UTF-8: python-fints dekodiert mit `.decode()`
# und scheitert daran, der Sidecar gibt die Bytes unverändert weiter.
MT535_PART_1 = (
    b"\r\n:16R:GENL\r\n:28E:1/MORE\r\n:13A::STAT//535\r\n:98C::STAT//20261218120000\r\n:16S:GENL\r\n"
    b":16R:FIN\r\n:35B:ISIN " + TEST_ISIN.encode("ascii") + b"\r\n/XX/TEST01\r\nERFUNDENER GELDMARKTFONDS \xc4\r\n"
    b":90B::MRKT//ACTU/EUR101,23\r\n:98C::PRIC//20261218173000\r\n:93B::AGGR//UNIT/12,345\r\n"
    b":19A::HOLD//EUR1249,68\r\n:70E::HOLD//1STK++++20261201+\r\n2100,5+EUR\r\n:16S:FIN\r\n"
)
MT535_PART_2 = (
    b"\r\n:16R:GENL\r\n:28E:2/LAST\r\n:13A::STAT//535\r\n:16S:GENL\r\n"
    b":16R:FIN\r\n:35B:ISIN " + SECOND_ISIN.encode("ascii") + b"\r\n/XX/TEST02\r\nERFUNDENER WELTFONDS\r\n"
    b":90B::MRKT//ACTU/EUR98,76\r\n:98C::PRIC//20261218173000\r\n:93B::AGGR//UNIT/3\r\n"
    b":19A::HOLD//EUR296,28\r\n:16S:FIN\r\n:16R:ADDINFO\r\n:19A::HOLP//EUR1545,96\r\n:16S:ADDINFO\r\n-"
)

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

    def __init__(self, accounts_result=None, statements_result=None, error=None, release=None, entered=None,
                 holdings_result=None):
        self.accounts_result = accounts_result or AccountsResult(dialog=DIALOG_OK, order=(), accounts=two_accounts())
        self.statements_result = statements_result or StatementsResult(
            dialog=DIALOG_OK, order=(Feedback("0020", "Auftrag ausgeführt."),), account_found=True,
            documents=(camt_document(),),
        )
        self.holdings_result = holdings_result or HoldingsResult(
            dialog=DIALOG_OK,
            order=(Feedback("3040", "Es liegen weitere Informationen vor."), Feedback("0020", "Auftrag ausgeführt.")),
            depot_found=True,
            parts=(MT535_PART_1, MT535_PART_2),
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

    def accounts(self, user_id, pin, tan=None):
        self._login(("accounts", user_id, pin, tan))
        return self.accounts_result

    def statements(self, user_id, pin, iban, date_from, date_to):
        self._login(("statements", user_id, pin, iban, date_from, date_to))
        return self.statements_result

    def holdings(self, user_id, pin, depot_number, tan=None):
        self._login(("holdings", user_id, pin, depot_number, tan))
        return self.holdings_result


class FakeFactory:
    """Fabrik wie `app.make_bank`, merkt sich Bank und Produktnummer jedes Aufrufs."""

    def __init__(self, bank: FakeBank | None = None):
        self.bank = bank or FakeBank()
        self.calls = []

    def __call__(self, bank, product_id):
        self.calls.append({"bank": bank, "product_id": product_id})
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
    body = {"bank": "ing", "userId": TEST_USER, "pin": TEST_PIN}
    body.update(overrides)
    return body


def statements_body(**overrides):
    body = {"userId": TEST_USER, "pin": TEST_PIN, "iban": TEST_IBAN, "from": "2026-09-01", "to": "2026-11-30"}
    body.update(overrides)
    return body


def holdings_body(**overrides):
    body = {"bank": "ing", "userId": TEST_USER, "pin": TEST_PIN, "depotNumber": TEST_DEPOT}
    body.update(overrides)
    return body


def b64decode(text: str) -> bytes:
    return base64.b64decode(text.encode("ascii"), validate=True)
