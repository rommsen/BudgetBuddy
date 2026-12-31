"""Vertrag zwischen BudgetBuddy und dem FinTS-Sidecar (ADR 0102 Punkt 2, ADR 0126), rein und ohne Ein- und Ausgabe.

Hier wird eine Anfrage geprüft und eine Antwort gebaut. Die Beispieldateien unter `contract/` zeigen jede Antwortform
(jeder Fehlercode und beide Formen von `/health`); die Tests vergleichen jede Datei mit einer erzeugten Antwort.
BudgetBuddy prüft seine Decoder an denselben Dateien.

Rückmeldungen der Bank gehen als Liste aus Code und Text zurück, getrennt nach Ebene:
- `dialog`: Rückmeldungen auf die Nachrichten des Dialogs selbst, jede mit `stage`: `sync` (Aufbau mit
  Synchronisierung, damit beginnt jeder Aufruf), `init` (Aufbau des Arbeitsdialogs), `tan` (Antwort auf die TAN, nur
  Consors), `end` (Dialogende). Eine 9xxx bei `sync` oder `init` ist eine abgelehnte Anmeldung. Eine 9xxx nur bei
  `end` lehnt das Dialogende ab; die Daten davor gehen dann mit zurück.
- `order`: Rückmeldungen auf die Nachrichten mit Geschäftsvorfällen (Konten, Umsätze), etwa 3010 und 3997, ohne `stage`.
  Die Rückmeldungen auf den Saldoabruf (HKSAL) stehen nicht darin: eine Ablehnung des Saldos lehnt die Umsätze nicht ab.

`/v1/statements` trägt `balance` nur, wenn die Bank im selben Dialog einen Saldo geliefert hat (ADR 0114): Betrag mit
Vorzeichen als Text, Währung und Buchungsdatum des Saldos. Eine Antwort ohne `balance` bleibt gültig.

`/v1/holdings` (ADR 0117 Punkt 4) liefert den Depotbestand aus HKWPD als rohes MT535: je Antwortsegment HIWPD ein
Teil in `parts`, unverändert als Base64, in der Reihenfolge der Aufsetzpunkte. Das Depot hat keine IBAN, die Anfrage
nennt es per Depotnummer. `depotFound` ist `false` und `parts` leer, wenn die Bank kein Konto mit dieser Nummer kennt
oder den Abruf vor dem Dialogende ablehnt (wie `accountFound` bei `/v1/statements`). Beides unterscheidet erst der
Blick in die Rückmeldungen: eine 9xxx in `order` (etwa 9210 auf HKWPD) oder bei `sync`/`init` in `dialog` ist eine
Ablehnung, kein unbekanntes Depot.

`/v1/accounts` und `/v1/holdings` tragen `bank` (`ing` oder `consors`), bei Consors optional `tan`. Umsätze gibt es nur
bei der ING, `/v1/statements` hat deshalb kein Feld `bank`. Fehlt der Bank noch eine TAN, trägt die Antwort
`tanRequired` (immer `true`) und keine Datenfelder; steht daneben eine 9xxx bei `tan`, hat die Bank die mitgeschickte TAN
abgelehnt. Ohne `tanRequired` ist eine 9xxx bei `sync`, `init` oder `tan` eine abgelehnte Anmeldung.

Ein Fehlerrumpf trägt nur einen Code, einen festen Satz und Codes, nie Werte aus der Anfrage oder Text einer Ausnahme.
"""

import base64
import datetime
import re
from dataclasses import dataclass
from decimal import Decimal

BANK_ING = "ing"
BANK_CONSORS = "consors"
BANKS = (BANK_ING, BANK_CONSORS)

PIN_MIN_LENGTH = 5
PIN_MAX_LENGTH = 64
USER_MAX_LENGTH = 64

IBAN_PATTERN = re.compile(r"^[A-Z]{2}[0-9]{2}[A-Z0-9]{11,30}$")
# Kontonummer im FinTS-Sinn (Account2/Account3, höchstens 30 Zeichen).
DEPOT_NUMBER_PATTERN = re.compile(r"^[A-Za-z0-9]{1,30}$")
# Die Consorsbank-App zeigt eine Zahl. Die Länge steht nicht in den Bankparametern, 9 Stellen erlaubt ihr anderes
# Verfahren (900) höchstens.
TAN_PATTERN = re.compile(r"[0-9]{4,9}")
DATE_PATTERN = re.compile(r"^[0-9]{4}-[0-9]{2}-[0-9]{2}$")

ACCOUNTS_FIELDS = frozenset({"bank", "userId", "pin"})
STATEMENTS_FIELDS = frozenset({"userId", "pin", "iban", "from", "to"})
HOLDINGS_FIELDS = frozenset({"bank", "userId", "pin", "depotNumber"})

MESSAGE_INVALID_REQUEST = "Ungültige Anfrage."
MESSAGE_BANK_UNREACHABLE = "Die Bank ist nicht erreichbar."
MESSAGE_BANK_TIMEOUT = "Die Bank hat nicht rechtzeitig geantwortet. Ob die Anmeldung angekommen ist, ist unklar."
MESSAGE_BANK_DIALOG_FAILED = "Der Bankdialog ist fehlgeschlagen."
MESSAGE_PRODUCT_ID_MISSING = "Produktnummer fehlt."
MESSAGE_NOT_FOUND = "Unbekannter Pfad."
MESSAGE_INTERNAL = "Interner Fehler im Sidecar."


@dataclass(frozen=True)
class Feedback:
    """Eine Rückmeldung der Bank: vierstelliger Code, Text und bei Dialog-Rückmeldungen die Stufe."""

    code: str
    text: str
    stage: str | None = None


@dataclass(frozen=True)
class Account:
    """Ein Konto aus der UPD."""

    iban: str | None
    account_number: str | None
    product_name: str | None
    operations: tuple[str, ...]


@dataclass(frozen=True)
class AccountsResult:
    """`tan_required`: der Bank fehlt für die Anmeldung noch eine TAN, oder sie hat die mitgeschickte abgelehnt."""

    dialog: tuple[Feedback, ...]
    order: tuple[Feedback, ...]
    accounts: tuple[Account, ...] = ()
    tan_required: bool = False


@dataclass(frozen=True)
class Balance:
    """Der gebuchte Saldo eines Kontos aus HKSAL: Betrag mit Vorzeichen, Währung und Buchungsdatum des Saldos."""

    amount: Decimal
    currency: str
    date: datetime.date


@dataclass(frozen=True)
class StatementsResult:
    dialog: tuple[Feedback, ...]
    order: tuple[Feedback, ...]
    account_found: bool = False
    documents: tuple[bytes, ...] = ()
    balance: Balance | None = None


@dataclass(frozen=True)
class HoldingsResult:
    """Depotbestand aus HKWPD: je HIWPD-Segment ein MT535-Teil, unverändert, über alle Aufsetzpunkte gesammelt.

    `tan_required` wie bei `AccountsResult`.
    """

    dialog: tuple[Feedback, ...]
    order: tuple[Feedback, ...]
    depot_found: bool = False
    parts: tuple[bytes, ...] = ()
    tan_required: bool = False


@dataclass(frozen=True)
class AccountsRequest:
    bank: str
    user_id: str
    pin: str
    tan: str | None = None


@dataclass(frozen=True)
class StatementsRequest:
    user_id: str
    pin: str
    iban: str
    date_from: datetime.date
    date_to: datetime.date


@dataclass(frozen=True)
class HoldingsRequest:
    bank: str
    user_id: str
    pin: str
    depot_number: str
    tan: str | None = None


@dataclass(frozen=True)
class Invalid:
    """Eine ungültige Anfrage mit den Codes ihrer Probleme, in fester Reihenfolge."""

    problems: tuple[str, ...] = ()


def _check_credentials(body: dict, problems: list[str]) -> None:
    user = body.get("userId")
    if user is None or user == "":
        problems.append("user-missing")
    elif not isinstance(user, str) or len(user) > USER_MAX_LENGTH or user.strip() != user:
        problems.append("user-invalid")

    pin = body.get("pin")
    if pin is None or pin == "":
        problems.append("pin-missing")
    elif not isinstance(pin, str):
        problems.append("pin-invalid")
    elif len(pin) < PIN_MIN_LENGTH:
        problems.append("pin-too-short")
    elif len(pin) > PIN_MAX_LENGTH:
        problems.append("pin-too-long")


def _check_unknown_fields(body: dict, allowed: frozenset, problems: list[str]) -> None:
    # Die Namen unbekannter Felder gehen nicht zurück, damit kein Wert aus der Anfrage im Fehlerrumpf steht.
    if any(key not in allowed for key in body):
        problems.append("unknown-field")


def _check_bank(body: dict, fields: frozenset, problems: list[str]) -> None:
    """Prüft `bank` und `tan` samt den unbekannten Feldern: `tan` kennt nur Consors, bei der ING ist sie unbekannt."""
    bank = body.get("bank")
    _check_unknown_fields(body, fields | {"tan"} if bank == BANK_CONSORS else fields, problems)
    if bank is None or bank == "":
        problems.append("bank-missing")
    elif bank not in BANKS:
        problems.append("bank-unknown")
    if bank == BANK_CONSORS:
        tan = body.get("tan")
        if tan is not None and (not isinstance(tan, str) or not TAN_PATTERN.fullmatch(tan)):
            problems.append("tan-invalid")


def _parse_date(value, name: str, problems: list[str]) -> datetime.date | None:
    if value is None or value == "":
        problems.append(f"{name}-missing")
        return None
    if not isinstance(value, str) or not DATE_PATTERN.match(value):
        problems.append(f"{name}-invalid")
        return None
    try:
        return datetime.date.fromisoformat(value)
    except ValueError:
        problems.append(f"{name}-invalid")
        return None


def parse_accounts_request(body) -> AccountsRequest | Invalid:
    if not isinstance(body, dict):
        return Invalid(("body-not-object",))
    problems: list[str] = []
    _check_bank(body, ACCOUNTS_FIELDS, problems)
    _check_credentials(body, problems)
    if problems:
        return Invalid(tuple(problems))
    return AccountsRequest(bank=body["bank"], user_id=body["userId"], pin=body["pin"], tan=body.get("tan"))


def parse_statements_request(body) -> StatementsRequest | Invalid:
    if not isinstance(body, dict):
        return Invalid(("body-not-object",))
    problems: list[str] = []
    _check_unknown_fields(body, STATEMENTS_FIELDS, problems)
    _check_credentials(body, problems)

    iban = body.get("iban")
    if iban is None or iban == "":
        problems.append("iban-missing")
    elif not isinstance(iban, str) or not IBAN_PATTERN.match(iban):
        problems.append("iban-invalid")

    date_from = _parse_date(body.get("from"), "from", problems)
    date_to = _parse_date(body.get("to"), "to", problems)
    if date_from is not None and date_to is not None and date_from > date_to:
        problems.append("from-after-to")

    if problems:
        return Invalid(tuple(problems))
    return StatementsRequest(
        user_id=body["userId"], pin=body["pin"], iban=iban, date_from=date_from, date_to=date_to
    )


def parse_holdings_request(body) -> HoldingsRequest | Invalid:
    if not isinstance(body, dict):
        return Invalid(("body-not-object",))
    problems: list[str] = []
    _check_bank(body, HOLDINGS_FIELDS, problems)
    _check_credentials(body, problems)

    depot_number = body.get("depotNumber")
    if depot_number is None or depot_number == "":
        problems.append("depot-missing")
    elif not isinstance(depot_number, str) or not DEPOT_NUMBER_PATTERN.match(depot_number):
        problems.append("depot-invalid")

    if problems:
        return Invalid(tuple(problems))
    return HoldingsRequest(
        bank=body["bank"], user_id=body["userId"], pin=body["pin"], depot_number=depot_number, tan=body.get("tan")
    )


def _feedback_list(items) -> list[dict]:
    return [{"code": item.code, "text": item.text} for item in items]


def _dialog_list(items) -> list[dict]:
    return [{"code": item.code, "text": item.text, "stage": item.stage} for item in items]


def _tan_required_response(result) -> dict:
    """Ohne Datenfelder, damit niemand die Antwort für eine leere Kontenliste oder ein unbekanntes Depot hält."""
    return {"dialog": _dialog_list(result.dialog), "order": _feedback_list(result.order), "tanRequired": True}


def accounts_response(result: AccountsResult) -> dict:
    if result.tan_required:
        return _tan_required_response(result)
    return {
        "dialog": _dialog_list(result.dialog),
        "order": _feedback_list(result.order),
        "accounts": [
            {
                "iban": account.iban,
                "accountNumber": account.account_number,
                "productName": account.product_name,
                "operations": list(account.operations),
            }
            for account in result.accounts
        ],
    }


def statements_response(result: StatementsResult) -> dict:
    response = {
        "dialog": _dialog_list(result.dialog),
        "order": _feedback_list(result.order),
        "accountFound": result.account_found,
        "documents": [base64.b64encode(document).decode("ascii") for document in result.documents],
    }
    if result.balance is not None:
        # Als Text ohne Exponent, damit kein Leser den Betrag als Gleitkommazahl rundet.
        response["balance"] = {
            "amount": format(result.balance.amount, "f"),
            "currency": result.balance.currency,
            "date": result.balance.date.isoformat(),
        }
    return response


def holdings_response(result: HoldingsResult) -> dict:
    if result.tan_required:
        return _tan_required_response(result)
    return {
        "dialog": _dialog_list(result.dialog),
        "order": _feedback_list(result.order),
        "depotFound": result.depot_found,
        "parts": [base64.b64encode(part).decode("ascii") for part in result.parts],
    }


def invalid_request_response(invalid: Invalid) -> dict:
    return {"error": "invalid-request", "message": MESSAGE_INVALID_REQUEST, "problems": list(invalid.problems)}


def bank_unreachable_response() -> dict:
    return {"error": "bank-unreachable", "message": MESSAGE_BANK_UNREACHABLE}


def bank_timeout_response() -> dict:
    return {"error": "bank-timeout", "message": MESSAGE_BANK_TIMEOUT}


def bank_dialog_failed_response(codes) -> dict:
    return {"error": "bank-dialog-failed", "message": MESSAGE_BANK_DIALOG_FAILED, "codes": list(codes)}


def product_id_missing_response() -> dict:
    return {"error": "product-id-missing", "message": MESSAGE_PRODUCT_ID_MISSING}


def not_found_response() -> dict:
    return {"error": "not-found", "message": MESSAGE_NOT_FOUND}


def internal_error_response() -> dict:
    return {"error": "internal", "message": MESSAGE_INTERNAL}


def health_response(product_id_present: bool) -> tuple[int, dict]:
    if product_id_present:
        return 200, {"status": "ok"}
    return 503, {"status": "error", "message": MESSAGE_PRODUCT_ID_MISSING}


def feedback_codes(result) -> list[str]:
    """Alle Rückmelde-Codes einer Antwort, Dialog zuerst. Für das Log, ohne Text."""
    return [item.code for item in result.dialog] + [item.code for item in result.order]
