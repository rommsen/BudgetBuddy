"""HTTP-Rahmen des FinTS-Sidecars (ADR 0102 Punkt 2, ADR 0126).

Standardbibliothek statt Web-Framework. `ThreadingHTTPServer`, damit `/health` antwortet, während ein langer Abruf
läuft; die Bankaufrufe selbst laufen hinter einer Sperre nacheinander.

`build_server` bekommt eine Fabrik `bank_factory(bank=..., product_id=...)`, die zu einem Schlüssel aus dem Vertrag
(`ing` oder `consors`) eine Bank mit `accounts` und `holdings` liefert, die ING dazu mit `statements`. Die Produktion
setzt `make_bank` ein, Tests eine Fake-Bank. URL, BLZ und Verfahren stehen je Bank in `bank.py` und `consors.py` und
kommen nie aus der Anfrage.
"""

import json
import os
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import urlsplit

import contract
import logsetup
from bank import BankDialogFailed, BankTimeout, BankUnreachable, make_ing_bank
from consors import ConsorsBank

MAX_BODY_BYTES = 16 * 1024
DEFAULT_PORT = 8080

PATH_HEALTH = "/health"
PATH_ACCOUNTS = "/v1/accounts"
PATH_STATEMENTS = "/v1/statements"
PATH_HOLDINGS = "/v1/holdings"
KNOWN_PATHS = (PATH_HEALTH, PATH_ACCOUNTS, PATH_STATEMENTS, PATH_HOLDINGS)


def read_product_id(environ) -> str | None:
    value = (environ.get("FINTS_PRODUCT_ID") or "").strip()
    return value or None


BANK_FACTORIES = {contract.BANK_ING: make_ing_bank, contract.BANK_CONSORS: ConsorsBank}


def make_bank(bank: str, product_id: str):
    return BANK_FACTORIES[bank](product_id)


def build_server(product_id: str | None, bank_factory, host: str = "0.0.0.0", port: int = DEFAULT_PORT):
    """Baut den Server. Das Bankziel steht je Bank fest, es gibt keinen Parameter dafür."""
    # Eine Sperre für alle Banken: python-fints 5.0.1 schützt PINs im Log über einen Schalter an der Klasse
    # (`Password.protected`). Eine Nachricht, die ein zweiter Aufruf in dem Moment baut, trüge `***` statt der PIN.
    bank_lock = threading.Lock()

    def call_bank(bank_key, operation):
        with bank_lock:
            return operation(bank_factory(bank=bank_key, product_id=product_id))

    class Handler(BaseHTTPRequestHandler):
        server_version = "fints-sidecar"
        sys_version = ""

        # Die Standardausgaben von http.server schreiben die Anfragezeile nach stderr; das Log läuft über logsetup.
        def log_message(self, format, *args):  # noqa: A002 - Signatur der Standardbibliothek
            pass

        def log_error(self, format, *args):  # noqa: A002
            pass

        def _send(self, status: int, body: dict) -> None:
            payload = json.dumps(body, ensure_ascii=False).encode("utf-8")
            self.send_response(status)
            self.send_header("Content-Type", "application/json; charset=utf-8")
            self.send_header("Content-Length", str(len(payload)))
            self.end_headers()
            self.wfile.write(payload)

        def _log_path(self) -> str:
            path = urlsplit(self.path).path
            return path if path in KNOWN_PATHS else "unknown"

        def _finish(self, started: float, status: int, body: dict, codes=(), counts=None) -> None:
            self._send(status, body)
            logsetup.log_request(self._log_path(), status, int((time.monotonic() - started) * 1000), codes, counts)

        def do_GET(self):  # noqa: N802
            started = time.monotonic()
            if urlsplit(self.path).path == PATH_HEALTH:
                status, body = contract.health_response(product_id is not None)
                self._finish(started, status, body)
            else:
                self._finish(started, 404, contract.not_found_response())

        def do_POST(self):  # noqa: N802
            started = time.monotonic()
            path = urlsplit(self.path).path
            try:
                if path == PATH_ACCOUNTS:
                    self._handle(started, contract.parse_accounts_request, self._accounts)
                elif path == PATH_STATEMENTS:
                    self._handle(started, contract.parse_statements_request, self._statements)
                elif path == PATH_HOLDINGS:
                    self._handle(started, contract.parse_holdings_request, self._holdings)
                else:
                    self._finish(started, 404, contract.not_found_response())
            except Exception as error:  # noqa: BLE001 - nie Ausnahmetext nach außen
                logsetup.log_failure(self._log_path(), error)
                self._finish(started, 500, contract.internal_error_response())

        def _read_body(self):
            try:
                length = int(self.headers.get("Content-Length") or "0")
            except ValueError:
                return contract.Invalid(("body-length-invalid",))
            if length < 0:
                return contract.Invalid(("body-length-invalid",))
            if length > MAX_BODY_BYTES:
                return contract.Invalid(("body-too-large",))
            raw = self.rfile.read(length) if length > 0 else b""
            try:
                return json.loads(raw.decode("utf-8"))
            except (UnicodeDecodeError, json.JSONDecodeError):
                return contract.Invalid(("body-not-json",))

        def _handle(self, started, parse, run):
            body = self._read_body()
            request = body if isinstance(body, contract.Invalid) else parse(body)
            if isinstance(request, contract.Invalid):
                response = contract.invalid_request_response(request)
                self._finish(started, 400, response, counts={"problems": len(request.problems)})
                return
            if product_id is None:
                self._finish(started, 503, contract.product_id_missing_response())
                return
            try:
                status, response, codes, counts = run(request)
            except BankUnreachable:
                self._finish(started, 502, contract.bank_unreachable_response())
                return
            except BankTimeout:
                self._finish(started, 502, contract.bank_timeout_response())
                return
            except BankDialogFailed as failure:
                self._finish(started, 502, contract.bank_dialog_failed_response(failure.codes), codes=failure.codes)
                return
            self._finish(started, status, response, codes=codes, counts=counts)

        def _accounts(self, request: contract.AccountsRequest):
            result = call_bank(
                request.bank, lambda bank: bank.accounts(request.user_id, request.pin, request.tan)
            )
            return 200, contract.accounts_response(result), contract.feedback_codes(result), {
                "accounts": len(result.accounts)
            }

        def _statements(self, request: contract.StatementsRequest):
            result = call_bank(
                contract.BANK_ING,
                lambda bank: bank.statements(
                    request.user_id, request.pin, request.iban, request.date_from, request.date_to
                ),
            )
            return 200, contract.statements_response(result), contract.feedback_codes(result), {
                "documents": len(result.documents)
            }

        def _holdings(self, request: contract.HoldingsRequest):
            result = call_bank(
                request.bank,
                lambda bank: bank.holdings(request.user_id, request.pin, request.depot_number, request.tan),
            )
            return 200, contract.holdings_response(result), contract.feedback_codes(result), {
                "parts": len(result.parts)
            }

    class Server(ThreadingHTTPServer):
        daemon_threads = True

        def handle_error(self, request, client_address):
            # Standard schreibt den Traceback samt Ausnahmetext nach stderr.
            pass

    return Server((host, port), Handler)


def main() -> None:
    logsetup.configure()
    product_id = read_product_id(os.environ)
    if product_id is None:
        logsetup.log_product_id_missing()
    server = build_server(product_id, make_bank)
    server.serve_forever()


if __name__ == "__main__":
    main()
