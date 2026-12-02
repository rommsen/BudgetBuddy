"""Dünner Adapter auf python-fints (ADR 0102 Punkt 1 und 2).

Das Bankziel steht hier als Konstante und kommt nie aus einer Anfrage. Ein Aufruf ist ein FinTS-Dialog und genau ein
Anmeldeversuch: python-fints sperrt die PIN nach einer Ablehnung selbst (`Password.block`), und dieser Adapter
wiederholt nichts.

Ausnahmen der Bibliothek tragen Text mit URL und Bankantwort. Sie verlassen dieses Modul nie als Text: ein
Verbindungsfehler wird `BankUnreachable`, alles andere eine Ablehnung (9xxx unter den Rückmeldungen) oder
`BankDialogFailed` mit den Codes.
"""

import requests
from fints.client import FinTS3PinTanClient
from fints.exceptions import FinTSConnectionError
from fints.segments.dialog import HIRMG2, HIRMS2

from contract import Account, AccountsResult, Feedback, StatementsResult

ING_URL = "https://fints.ing.de/fints/"
ING_BLZ = "50010517"

# Produktversion ist BBs Version und kein Geheimnis (ADR 0102 Punkt 5). Die Produktnummer kommt aus FINTS_PRODUCT_ID.
PRODUCT_VERSION = "1.0"

CAMT_052_FORMAT = "camt.052.001.02"

# Ohne Zeitlimit hielte eine hängende Verbindung die Sperre in app.py für immer.
REQUEST_TIMEOUT_SECONDS = 60


class BankUnreachable(Exception):
    """Die ING war nicht erreichbar. Trägt bewusst keinen Text."""


class BankDialogFailed(Exception):
    """Der Dialog brach ab, ohne dass die Bank ihn abgelehnt hat. Trägt nur die Rückmelde-Codes."""

    def __init__(self, codes):
        super().__init__()
        self.codes = list(codes)


class FeedbackRecorder:
    """Sammelt die Rückmeldungen (HIRMG und HIRMS) jeder Bankantwort, getrennt nach Ebene.

    python-fints schickt Nachrichten des Dialogs selbst (Aufbau, Synchronisierung, Ende) mit `internal_send=True`,
    Geschäftsvorfälle mit `internal_send=False`. Eine Antwort kann zweimal ankommen (Synchronisierung), sie zählt
    einmal.
    """

    def __init__(self):
        self.dialog: list[Feedback] = []
        self.order: list[Feedback] = []
        self._seen: list = []

    def record(self, message, internal_send: bool) -> None:
        if any(seen is message for seen in self._seen):
            return
        self._seen.append(message)
        target = self.dialog if internal_send else self.order
        for segment_type in (HIRMG2, HIRMS2):
            for segment in message.find_segments(segment_type):
                for response in segment.responses:
                    target.append(Feedback(code=str(response.code), text=str(response.text or "")))

    def any_code(self) -> bool:
        return bool(self.dialog or self.order)

    def rejected(self) -> bool:
        return any(item.code.startswith("9") for item in self.dialog + self.order)

    def codes(self) -> list[str]:
        return [item.code for item in self.dialog] + [item.code for item in self.order]


class _TimeoutSession(requests.Session):
    def request(self, *args, **kwargs):
        kwargs.setdefault("timeout", REQUEST_TIMEOUT_SECONDS)
        return super().request(*args, **kwargs)


class RecordingPinTanClient(FinTS3PinTanClient):
    """python-fints-Client, der jede Bankantwort an einen `FeedbackRecorder` gibt, bevor die Bibliothek sie auswertet.

    Die Bibliothek wirft bei einer Ablehnung schon während der Auswertung; deshalb wird vorher gesammelt.
    """

    def __init__(self, *args, recorder: FeedbackRecorder, **kwargs):
        self._recorder = recorder
        super().__init__(*args, **kwargs)
        self.connection.session = _TimeoutSession()

    def process_response_message(self, dialog, message, internal_send=True):
        self._recorder.record(message, internal_send)
        return super().process_response_message(dialog, message, internal_send=internal_send)


def _accounts_from_upd(upd) -> tuple[Account, ...]:
    accounts = []
    for segment in upd.find_segments("HIUPD"):
        info = segment.account_information
        operations = tuple(
            sorted({str(allowed.transaction) for allowed in (segment.allowed_transactions or []) if allowed})
        )
        accounts.append(
            Account(
                iban=segment.iban or None,
                account_number=(info.account_number if info else None) or None,
                product_name=segment.account_product_name or None,
                operations=operations,
            )
        )
    return tuple(accounts)


def _camt_052_formats(bpd) -> list[str]:
    parameters = bpd.find_segment_first("HICAZS")
    if not parameters:
        return []
    return [str(f) for f in parameters.parameter.supported_camt_formats if CAMT_052_FORMAT in str(f)]


class FintsBank:
    """Die ING über python-fints. `client_class` ist für Tests austauschbar."""

    def __init__(self, url: str, blz: str, product_id: str, client_class=RecordingPinTanClient):
        if not product_id:
            # python-fints hat seit Version 4 keine Standardnummer mehr; BB benutzt nie eine fremde.
            raise ValueError("Produktnummer fehlt.")
        self._url = url
        self._blz = blz
        self._product_id = product_id
        self._client_class = client_class

    def _client(self, user_id: str, pin: str, recorder: FeedbackRecorder):
        return self._client_class(
            bank_identifier=self._blz,
            user_id=user_id,
            pin=pin,
            server=self._url,
            product_id=self._product_id,
            product_version=PRODUCT_VERSION,
            recorder=recorder,
        )

    def accounts(self, user_id: str, pin: str) -> AccountsResult:
        recorder = FeedbackRecorder()
        try:
            client = self._client(user_id, pin, recorder)
            with client:
                accounts = _accounts_from_upd(client.upd)
        except Exception as error:  # noqa: BLE001 - jede Ausnahme wird ohne Text übersetzt
            _raise_or_reject(error, recorder)
            return AccountsResult(dialog=tuple(recorder.dialog), order=tuple(recorder.order))
        return AccountsResult(dialog=tuple(recorder.dialog), order=tuple(recorder.order), accounts=accounts)

    def statements(self, user_id: str, pin: str, iban: str, date_from, date_to) -> StatementsResult:
        recorder = FeedbackRecorder()
        try:
            client = self._client(user_id, pin, recorder)
            with client:
                sepa_accounts = client.get_sepa_accounts()
                account = next((a for a in sepa_accounts if a.iban == iban), None)
                if account is None:
                    documents = None
                else:
                    formats = _camt_052_formats(client.bpd)
                    if not formats:
                        raise BankDialogFailed(recorder.codes())
                    booked, _pending = client.get_transactions_xml(
                        account, date_from, date_to, supported_camt_messages=formats
                    )
                    # Die ING liefert keine Vormerkungen (Befund y7m4r), es zählen nur die gebuchten Dokumente.
                    documents = tuple(bytes(doc) for doc in booked)
        except Exception as error:  # noqa: BLE001 - jede Ausnahme wird ohne Text übersetzt
            _raise_or_reject(error, recorder)
            return StatementsResult(dialog=tuple(recorder.dialog), order=tuple(recorder.order))
        return StatementsResult(
            dialog=tuple(recorder.dialog),
            order=tuple(recorder.order),
            account_found=documents is not None,
            documents=documents or (),
        )


def _raise_or_reject(error: Exception, recorder: FeedbackRecorder) -> None:
    """Übersetzt eine Ausnahme. Kehrt nur zurück, wenn die Bank abgelehnt hat (9xxx); dann ist es eine Antwort."""
    if isinstance(error, (FinTSConnectionError, requests.RequestException, OSError)):
        raise BankUnreachable() from None
    if isinstance(error, BankDialogFailed):
        raise BankDialogFailed(error.codes) from None
    if recorder.rejected():
        return
    raise BankDialogFailed(recorder.codes()) from None


def make_ing_bank(url: str, blz: str, product_id: str) -> FintsBank:
    return FintsBank(url=url, blz=blz, product_id=product_id)
