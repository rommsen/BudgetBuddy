"""Dünner Adapter auf python-fints (ADR 0102 Punkt 1 und 2): die ING und was sie mit der Consorsbank (`consors.py`) teilt.

Das Bankziel steht je Bank als Konstante und kommt nie aus einer Anfrage. Ein Aufruf ist ein FinTS-Dialog und genau ein
Anmeldeversuch: python-fints sperrt die PIN nach einer Ablehnung selbst (`Password.block`), und dieser Adapter
wiederholt nichts.

Ausnahmen der Bibliothek tragen Text mit URL und Bankantwort. Sie verlassen dieses Modul nie als Text: eine
Zeitüberschreitung beim Lesen wird `BankTimeout`, ein anderer Verbindungsfehler `BankUnreachable`, alles andere eine
Ablehnung (9xxx unter den Rückmeldungen) oder `BankDialogFailed` mit den Codes.
"""

import contextlib
import datetime
import logging
import re
from decimal import Decimal

import requests
from fints.client import FinTS3PinTanClient, NeedTANResponse
from fints.exceptions import FinTSConnectionError
from fints.message import MessageDirection
from fints.segments.dialog import HIRMG2, HIRMS2, HKEND1, HKSYN3

from contract import Account, AccountsResult, Balance, Feedback, HoldingsResult, StatementsResult
from logsetup import LOGGER_NAME

ING_URL = "https://fints.ing.de/fints/"
ING_BLZ = "50010517"

# Produktversion ist BBs Version und kein Geheimnis (ADR 0102 Punkt 5). Die Produktnummer kommt aus FINTS_PRODUCT_ID.
PRODUCT_VERSION = "1.0"

CAMT_052_FORMAT = "camt.052.001.02"

HOLDINGS_SEGMENT = "HIWPD"
# Rückmeldung „Es liegen weitere Informationen vor“: die Bank schickt den Rest nach einem Aufsetzpunkt.
TOUCHDOWN_CODE = "3040"
# Rückmeldung „Auftrag empfangen, TAN erforderlich“ zum Abtippen.
TYPED_TAN_CODE = "0030"

# Ohne Zeitlimit hielte eine hängende Verbindung die Sperre in app.py für immer. requests nimmt das Tupel als
# (Verbindungsaufbau, Lesen). Die 60 Sekunden gelten je Lesevorgang auf dem Socket, nicht für die ganze Anfrage: eine
# Bank, die alle paar Sekunden ein paar Bytes schickt, kann länger brauchen.
CONNECT_TIMEOUT_SECONDS = 10
READ_TIMEOUT_SECONDS = 60
REQUEST_TIMEOUT = (CONNECT_TIMEOUT_SECONDS, READ_TIMEOUT_SECONDS)

STAGE_INIT = "init"
STAGE_SYNC = "sync"
STAGE_TAN = "tan"
STAGE_END = "end"


class BankUnreachable(Exception):
    """Die Bank war nicht erreichbar. Trägt bewusst keinen Text."""


class BankTimeout(Exception):
    """Die Bank hat nach dem Senden nicht rechtzeitig geantwortet. Ob die Anmeldung angekommen ist, ist offen.

    Trägt bewusst keinen Text.
    """


class BankDialogFailed(Exception):
    """Der Dialog brach ab, ohne dass die Bank ihn abgelehnt hat. Trägt nur die Rückmelde-Codes."""

    def __init__(self, codes):
        super().__init__()
        self.codes = list(codes)


def dialog_stage(sent_message) -> str:
    """Stufe einer Dialognachricht nach dem, was BB gesendet hat.

    `sync`: Dialogaufbau mit Synchronisierung (HKSYN). Der Sidecar speichert keine Kundensystem-ID, deshalb beginnt
    jeder Aufruf damit, und eine abgelehnte Anmeldung kommt bei der ING meist hier an. `end`: Dialogende (HKEND).
    `tan`: die TAN zum Login (HKTAN mit TAN-Prozess 2), nur bei der Consorsbank.
    `init`: jeder andere Dialogaufbau. Ist die gesendete Nachricht unbekannt, gilt `init`, damit eine 9xxx im
    Zweifel als abgelehnte Anmeldung zählt und BB nicht wiederholt.
    """
    if sent_message is None:
        return STAGE_INIT
    if sent_message.find_segment_first(HKEND1) is not None:
        return STAGE_END
    if sent_message.find_segment_first(HKSYN3) is not None:
        return STAGE_SYNC
    tan = sent_message.find_segment_first("HKTAN")
    if tan is not None and tan.tan_process == "2":
        return STAGE_TAN
    return STAGE_INIT


def last_message(dialog, direction: MessageDirection):
    """Die letzte Nachricht eines python-fints-Dialogs in dieser Richtung, `None` ohne eine."""
    messages = getattr(dialog, "messages", {}).get(direction) or {}
    return messages[max(messages)] if messages else None


class FeedbackRecorder:
    """Sammelt die Rückmeldungen (HIRMG und HIRMS) jeder Bankantwort, getrennt nach Ebene.

    python-fints schickt Nachrichten des Dialogs selbst (Aufbau, Synchronisierung, Ende) mit `internal_send=True`,
    Geschäftsvorfälle mit `internal_send=False`. Eine Antwort kann zweimal ankommen (Synchronisierung), sie zählt
    einmal. Dialog-Rückmeldungen tragen die Stufe (`init`, `sync`, `tan`, `end`).

    Rückmeldungen auf Geschäftsvorfälle innerhalb von `balance_section` (der Saldoabruf) landen in `balance_feedback`.
    Sie zählen weder als Ablehnung noch als Code des Dialogs: ein abgelehnter Saldo lehnt die Umsätze nicht ab.

    Innerhalb von `holdings_section` (der Depotabruf, HKWPD) sammelt er aus jeder Antwort auf einen Geschäftsvorfall
    den rohen Inhalt jedes HIWPD-Segments (`holdings_parts`, Bytes unverändert). `holdings_complete` sagt, ob die
    letzte dieser Antworten ohne Aufsetzpunkt (3040) kam, also nichts mehr aussteht. Das ist der Haken für das rohe
    MT535: python-fints gibt aus `get_holdings` nur geparste Positionen zurück, ohne Kurszeitpunkt (ADR 0117 Punkt 4).
    """

    def __init__(self):
        self.dialog: list[Feedback] = []
        self.order: list[Feedback] = []
        self.balance_feedback: list[Feedback] = []
        self.holdings_parts: list[bytes] = []
        self.holdings_complete = False
        self._seen: list = []
        self._in_balance = False
        self._in_holdings = False

    @contextlib.contextmanager
    def balance_section(self):
        self._in_balance = True
        try:
            yield
        finally:
            self._in_balance = False

    @contextlib.contextmanager
    def holdings_section(self):
        self._in_holdings = True
        try:
            yield
        finally:
            self._in_holdings = False

    def record(self, message, internal_send: bool, stage: str = STAGE_INIT) -> None:
        if any(seen is message for seen in self._seen):
            return
        self._seen.append(message)
        if internal_send:
            target = self.dialog
        else:
            target = self.balance_feedback if self._in_balance else self.order
        item_stage = stage if internal_send else None
        codes = []
        for segment_type in (HIRMG2, HIRMS2):
            for segment in message.find_segments(segment_type):
                for response in segment.responses:
                    codes.append(str(response.code))
                    target.append(Feedback(code=str(response.code), text=str(response.text or ""), stage=item_stage))
        if self._in_holdings and not internal_send:
            self._record_holdings(message, codes)

    def _record_holdings(self, message, codes) -> None:
        segments = list(message.find_segments(HOLDINGS_SEGMENT))
        for segment in segments:
            self.holdings_parts.append(_raw_holdings(segment.holdings))
        if segments:
            self.holdings_complete = TOUCHDOWN_CODE not in codes

    def any_code(self) -> bool:
        return bool(self.dialog or self.order)

    def rejected(self) -> bool:
        return any(item.code.startswith("9") for item in self.dialog + self.order)

    def rejected_before_end(self) -> bool:
        """Es gibt eine 9xxx auf die Anmeldung, die TAN oder den Auftrag. Eine auf ein Dialogende zählt nicht: sie nimmt
        nichts zurück, auch nicht am Ende der Synchronisierung, die ein eigener Dialog ist."""
        return any(item.code.startswith("9") and item.stage != STAGE_END for item in self.dialog + self.order)

    def rejected_only_at_end(self) -> bool:
        """Es gibt eine 9xxx, und jede steht in einer Rückmeldung auf das Dialogende."""
        return self.rejected() and not self.rejected_before_end()

    def codes(self) -> list[str]:
        return [item.code for item in self.dialog] + [item.code for item in self.order]


class _TimeoutSession(requests.Session):
    def request(self, *args, **kwargs):
        kwargs.setdefault("timeout", REQUEST_TIMEOUT)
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
        stage = dialog_stage(last_message(dialog, MessageDirection.FROM_CUSTOMER))
        # python-fints schickt die TAN zum Login wie einen Geschäftsvorfall, sie gehört aber zum Dialogaufbau.
        self._recorder.record(message, internal_send or stage == STAGE_TAN, stage)
        return super().process_response_message(dialog, message, internal_send=internal_send)


def accounts_from_upd(upd) -> tuple[Account, ...]:
    accounts = []
    for segment in upd.find_segments("HIUPD"):
        info = segment.account_information
        operations = tuple(
            # python-fints füllt die Liste mit leeren Einträgen auf 999 auf.
            sorted({str(a.transaction) for a in (segment.allowed_transactions or []) if a and a.transaction})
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


CURRENCY_PATTERN = re.compile(r"^[A-Z]{3}$")


def _balance_of(answer) -> Balance | None:
    """Der Saldo aus der Antwort von python-fints (`mt940.models.Balance`, Vorzeichen schon nach Soll und Haben).

    Alles andere ergibt keinen Saldo: `None` (die Bank schickte kein HISAL), eine verlangte TAN (`NeedTANResponse`)
    oder ein Saldo ohne Betrag, Währung oder Datum.
    """
    amount = getattr(answer, "amount", None)
    value = getattr(amount, "amount", None)
    currency = getattr(amount, "currency", None)
    day = getattr(answer, "date", None)
    if not isinstance(value, Decimal) or not value.is_finite():
        return None
    if not isinstance(currency, str) or not CURRENCY_PATTERN.match(currency):
        return None
    if not isinstance(day, datetime.date):
        return None
    return Balance(amount=value, currency=currency, date=datetime.date(day.year, day.month, day.day))


def is_transport_error(error: BaseException) -> bool:
    """Verbindungsfehler oder Zeitüberschreitung, auch eingepackt in `FinTSConnectionError`."""
    return _is_read_timeout(error) or isinstance(error, (FinTSConnectionError, requests.RequestException, OSError))


def _fetch_balance(client, account, recorder: "FeedbackRecorder") -> tuple[Balance | None, bool]:
    """HKSAL im schon offenen Dialog, also ohne zweite Anmeldung. Scheitert der Saldoabruf (die Bank bietet HKSAL nicht
    an, lehnt ab oder verlangt eine TAN), gibt es keinen Saldo; die Umsätze davor gelten.

    Zurück kommt der Saldo und ob der Saldoabruf an der Verbindung scheiterte. Dann ist der Dialog vermutlich gebrochen
    und das Dialogende scheitert auch; die Umsätze sind aber schon da (`statements` gibt sie dann ohne Saldo zurück).
    Ohne Saldo steht im Log nur der Typ der Ausnahme und die Codes der Bank auf HKSAL, nie ein Text oder Wert.
    """
    with recorder.balance_section():
        try:
            balance = _balance_of(client.get_balance(account))
            failure = None if balance is not None else "kein Saldo in der Antwort"
            transport_failed = False
        except Exception as error:  # noqa: BLE001 - ohne Saldo laufen die Umsätze normal
            balance = None
            failure = type(error).__name__
            transport_failed = is_transport_error(error)
    if balance is None:
        logging.getLogger(LOGGER_NAME).warning(
            "Saldoabruf ohne Saldo: failure=%s codes=%s", failure, ",".join(f.code for f in recorder.balance_feedback)
        )
    return balance, transport_failed


def _raw_holdings(value) -> bytes:
    """Das Binärfeld eines HIWPD-Segments als Bytes. In python-fints 5.0.1 ist `holdings` ein `BinaryField`
    (`type='bin'`), das jeden Wert per `bytes(value)` setzt; Text kommt dort nie an, ein `str` scheitert schon beim
    Setzen. Ein leeres Feld (`None`) gibt einen leeren Teil."""
    return bytes(value or b"")


def fetch_holdings(client, account, recorder: "FeedbackRecorder") -> tuple[bytes, ...] | None:
    """HKWPD im offenen Dialog, die rohen MT535-Teile über alle Aufsetzpunkte, `None` nach einer Ablehnung.

    `get_holdings` ist die öffentliche API von python-fints 5.0.1. Sie holt alle Aufsetzpunkte und parst danach mit
    `MT535_Miniparser`, vorher dekodiert sie die Bytes als UTF-8. Die rohen Teile sammelt der Recorder schon beim
    Eintreffen (`holdings_section`). Wirft die Bibliothek erst danach (Dekodieren, Miniparser) und sind alle Teile da,
    gilt der Bestand; BB liest das MT535 selbst. Ein Fehler der Verbindung, eine Ablehnung oder ein fehlender Teil
    geht weiter an `raise_or_reject`. Auf eine 9xxx wirft python-fints nur bei manchen Codes, sonst käme eine leere oder
    unvollständige Liste zurück. Verlangt die Bank eine TAN, ist das ein abgebrochener Dialog.
    """
    with recorder.holdings_section():
        try:
            answer = client.get_holdings(account)
        except Exception as error:  # noqa: BLE001 - nur nach vollständigem Sammeln geschluckt
            # Bewusst breit: nach dem Sammeln wirft python-fints 5.0.1 je nach Inhalt ganz verschiedene Klassen,
            # `.decode()` einen UnicodeDecodeError (Latin-1 als UTF-8), `del mt535_lines[0]` einen IndexError,
            # der MT535_Miniparser ValueError (`float`, `strptime`) oder UnboundLocalError (`total_value` ohne
            # `:19A:`). Eine engere Liste würde bei einer nicht bedachten Klasse den ganzen Bestand kosten. Die
            # Grenze zieht der Recorder: geschluckt wird nur bei allen Teilen, ohne Verbindungsfehler und ohne 9xxx.
            collected = recorder.holdings_parts and recorder.holdings_complete
            if not collected or is_transport_error(error) or recorder.rejected_before_end():
                raise
            logging.getLogger(LOGGER_NAME).warning(
                "Depotabruf: python-fints scheiterte nach dem Sammeln, rohe Teile gelten: failure=%s parts=%d",
                type(error).__name__,
                len(recorder.holdings_parts),
            )
            answer = None
    if recorder.rejected_before_end():
        return None
    # Ohne HKTAN im Auftrag (Consorsbank) erkennt python-fints die Forderung nicht, sie steht nur in den Codes.
    if isinstance(answer, NeedTANResponse) or TYPED_TAN_CODE in [item.code for item in recorder.order]:
        raise BankDialogFailed(recorder.codes())
    # Auch ohne Ausnahme kann ein Teil fehlen: nach einem Aufsetzpunkt kam kein HIWPD mehr.
    if recorder.holdings_parts and not recorder.holdings_complete:
        raise BankDialogFailed(recorder.codes())
    # Ohne HIWPD gibt es keinen Teil. Ob das Depot leer ist, sagt das nicht, BB meldet es als nicht geliefert.
    return tuple(recorder.holdings_parts)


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

    def accounts(self, user_id: str, pin: str, tan: None = None) -> AccountsResult:
        """`tan` ist bei der ING immer `None`, `contract` lehnt eine ab. Dasselbe gilt für `holdings`."""
        recorder = FeedbackRecorder()
        accounts = None
        try:
            client = self._client(user_id, pin, recorder)
            with client:
                accounts = accounts_from_upd(client.upd)
        except Exception as error:  # noqa: BLE001 - jede Ausnahme wird ohne Text übersetzt
            raise_or_reject(error, recorder)
            if accounts is None or not recorder.rejected_only_at_end():
                return AccountsResult(dialog=tuple(recorder.dialog), order=tuple(recorder.order))
        return AccountsResult(dialog=tuple(recorder.dialog), order=tuple(recorder.order), accounts=accounts)

    def statements(self, user_id: str, pin: str, iban: str, date_from, date_to) -> StatementsResult:
        recorder = FeedbackRecorder()
        documents = None
        balance = None
        balance_transport_failed = False
        fetched = False
        try:
            client = self._client(user_id, pin, recorder)
            with client:
                sepa_accounts = client.get_sepa_accounts()
                account = next((a for a in sepa_accounts if a.iban == iban), None)
                if account is not None:
                    formats = _camt_052_formats(client.bpd)
                    if not formats:
                        raise BankDialogFailed(recorder.codes())
                    booked, _pending = client.get_transactions_xml(
                        account, date_from, date_to, supported_camt_messages=formats
                    )
                    # Die ING liefert keine Vormerkungen (Befund y7m4r), es zählen nur die gebuchten Dokumente.
                    documents = tuple(bytes(doc) for doc in booked)
                    balance, balance_transport_failed = _fetch_balance(client, account, recorder)
                fetched = True
        except Exception as error:  # noqa: BLE001 - jede Ausnahme wird ohne Text übersetzt
            # Brach die Verbindung beim Saldoabruf, scheitert auch das Dialogende. Die Umsätze sind schon da und gehen
            # ohne Saldo zurück: ein Saldo, der nur mitkommen soll, darf den Umsatzabruf nicht kosten.
            if balance_transport_failed and documents is not None and is_transport_error(error):
                return StatementsResult(
                    dialog=tuple(recorder.dialog),
                    order=tuple(recorder.order),
                    account_found=True,
                    documents=documents,
                    balance=None,
                )
            raise_or_reject(error, recorder)
            # Lehnt die Bank erst das Dialogende ab, sind die Umsätze davor schon da und gehen zurück.
            if not fetched or not recorder.rejected_only_at_end():
                return StatementsResult(dialog=tuple(recorder.dialog), order=tuple(recorder.order))
        return StatementsResult(
            dialog=tuple(recorder.dialog),
            order=tuple(recorder.order),
            account_found=documents is not None,
            documents=documents or (),
            balance=balance,
        )

    def holdings(self, user_id: str, pin: str, depot_number: str, tan: None = None) -> HoldingsResult:
        """Depotbestand per HKWPD. Ein Depot hat keine IBAN: es wird über die Kontonummer aus HISPA gewählt
        (`SEPAAccount.accountnumber`); die ING führt ihre Depots dort (Depot-Sonde 2026-12-18)."""
        recorder = FeedbackRecorder()
        parts = None
        fetched = False
        try:
            client = self._client(user_id, pin, recorder)
            with client:
                sepa_accounts = client.get_sepa_accounts()
                account = next((a for a in sepa_accounts if a.accountnumber == depot_number), None)
                if account is not None:
                    parts = fetch_holdings(client, account, recorder)
                fetched = True
        except Exception as error:  # noqa: BLE001 - jede Ausnahme wird ohne Text übersetzt
            raise_or_reject(error, recorder)
            if not fetched or not recorder.rejected_only_at_end():
                return HoldingsResult(dialog=tuple(recorder.dialog), order=tuple(recorder.order))
        return HoldingsResult(
            dialog=tuple(recorder.dialog),
            order=tuple(recorder.order),
            depot_found=parts is not None,
            parts=parts or (),
        )


def raise_or_reject(error: Exception, recorder: FeedbackRecorder) -> None:
    """Übersetzt eine Ausnahme. Kehrt nur zurück, wenn die Bank abgelehnt hat (9xxx); dann ist es eine Antwort."""
    if _is_read_timeout(error):
        raise BankTimeout() from None
    if isinstance(error, (FinTSConnectionError, requests.RequestException, OSError)):
        raise BankUnreachable() from None
    if isinstance(error, BankDialogFailed):
        raise BankDialogFailed(error.codes) from None
    if recorder.rejected():
        return
    raise BankDialogFailed(recorder.codes()) from None


def _is_read_timeout(error: BaseException) -> bool:
    """Zeitüberschreitung nach dem Senden, auch eingepackt in `FinTSConnectionError` (python-fints setzt `__cause__`).

    Ein Timeout beim Verbindungsaufbau zählt nicht: dann ist sicher nichts angekommen, das ist `BankUnreachable`.
    """
    seen = 0
    while error is not None and seen < 10:
        if isinstance(error, requests.Timeout) and not isinstance(error, requests.ConnectTimeout):
            return True
        error = error.__cause__ or error.__context__
        seen += 1
    return False


def make_ing_bank(product_id: str) -> FintsBank:
    return FintsBank(url=ING_URL, blz=ING_BLZ, product_id=product_id)
